using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// CIA → CCI 转换（给 Azahar/Citra 用）。流程：
    ///   1) 先用 makerom -ciatocci 直接转（已解密的 CIA，几秒钟）；
    ///   2) 若产物里的 NCCH 仍是加密的，就 decrypt.exe 解出 NCCH 再用 makerom 打包 CCI；
    ///   3) 校验产物是 NCSD 且主 NCCH 的加密位已清（0x18F &amp; 0x04）。
    /// 工具放在 tools\3dsdec\bin（ctrtool/decrypt/makerom/seeddb），只在临时目录里跑，
    /// 输入会复制成 ASCII 文件名，避免批处理/工具对中文路径的兼容问题。
    /// </summary>
    internal static class CiaConverter
    {
        public static string ToolDirectory
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "3dsdec", "bin"); }
        }

        public static string ConverterScriptPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "3dsdec",
                "Batch CIA 3DS Decryptor Redux.bat"); }
        }

        /// <summary>转换；失败抛异常（带可读原因）。log 用于进度输出，cancel 返回 true 则中止。</summary>
        public static string Convert(string input, string output, Action<string> log, Func<bool> cancel)
        {
            if (string.IsNullOrEmpty(input) || !File.Exists(input)) throw new IOException("找不到输入的 CIA 文件");
            if (string.IsNullOrEmpty(output)) throw new IOException("没有指定输出路径");

            string bin = ToolDirectory;
            string[] needed = { "makerom.exe", "decrypt.exe", "ctrtool.exe", "seeddb.bin" };
            foreach (string f in needed)
            {
                if (!File.Exists(Path.Combine(bin, f)))
                {
                    throw new IOException("缺少转换工具：" + Path.Combine(bin, f) +
                        "\r\n（应从 tools\\3dsdec\\bin 提供 ctrtool/decrypt/makerom/seeddb）");
                }
            }

            /* 支持两种输入：
               .cia  —— 偏移 0 是 header_size（0x2020），没有“CIA ”魔数；
               .3ds  —— NCSD 容器（0x100 = NCSD），零售卡带是加密的。 */
            string ext = Path.GetExtension(input).ToLowerInvariant();
            if (ext == ".3ds" || ext == ".cci")
            {
                if (!IsNcsd(input))
                {
                    throw new IOException("不是有效的 3DS ROM（0x100 处没有 NCSD 头）。");
                }
            }
            else
            {
                using (FileStream fs = File.OpenRead(input))
                {
                    if (fs.Length < 0x2021) throw new IOException("文件太小，不是 CIA");
                    byte[] h = new byte[4];
                    fs.Read(h, 0, 4);
                    uint headerSize = BitConverter.ToUInt32(h, 0);
                    if (headerSize != 0x2020)
                    {
                        throw new IOException("不是有效的 CIA（header_size=0x" + headerSize.ToString("X") +
                            "，应为 0x2020）。");
                    }
                }
            }

            string work = Path.Combine(Path.GetTempPath(), "RetroTool-cia-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            try
            {
                foreach (string f in needed)
                {
                    File.Copy(Path.Combine(bin, f), Path.Combine(work, f), true);
                }
                string inExt = (ext == ".3ds" || ext == ".cci") ? ".3ds" : ".cia";
                string inFile = Path.Combine(work, "in" + inExt);
                File.Copy(input, inFile, true);
                log("工作目录：" + work);
                log("输入：" + input + "（" + (new FileInfo(input).Length / 1024 / 1024) + " MB）");

                string out1 = Path.Combine(work, "out.cci");
                if (inExt != ".cia")
                {
                    log("输入是 .3ds/.cci：跳过 ciatocci，直接解密 + 重新打包。");
                }
                else
                {
                log("步骤 1/2：makerom -ciatocci ...");
                int rc = Run(Path.Combine(work, "makerom.exe"),
                    "-ciatocci \"in.cia\" -o \"out.cci\"", work, log, cancel);
                if (rc == 0 && File.Exists(out1) && IsDecryptedNcsd(out1))
                {
                    log("直接转换成功（CIA 已是解密状态）。");
                    return Finish(out1, output, log);
                }
                if (File.Exists(out1))
                {
                    log("直接转换的产物不是解密 CCI（或格式不对），改走解密+打包。");
                    TryDelete(out1);
                }
                else
                {
                    log("makerom -ciatocci 未产出文件（exit=" + rc + "），改走解密+打包。");
                }
                }

                log("解密：decrypt.exe 解出 NCCH ...");
                int rc2 = Run(Path.Combine(work, "decrypt.exe"), "\"" + Path.GetFileName(inFile) + "\"", work, log, cancel, true);
                List<string> ncchs = new List<string>(Directory.GetFiles(work, "*.ncch"));
                ncchs.Sort(StringComparer.OrdinalIgnoreCase);
                if (ncchs.Count == 0)
                {
                    throw new IOException("解密失败：没有产生 NCCH 文件（exit=" + rc2 +
                        "）。该 CIA 可能已损坏，或需要对应的密钥。");
                }
                log("解出 " + ncchs.Count + " 个 NCCH。");

                StringBuilder args = new StringBuilder("-f cci -ignoresign -target p -o \"out.cci\"");
                for (int i = 0; i < ncchs.Count; i++)
                {
                    args.Append(" -i \"").Append(Path.GetFileName(ncchs[i])).Append(':')
                        .Append(i).Append(':').Append(i).Append('"');
                }
                log("打包 CCI ...");
                int rc3 = Run(Path.Combine(work, "makerom.exe"), args.ToString(), work, log, cancel);
                string out2 = Path.Combine(work, "out.cci");
                if (rc3 != 0 || !File.Exists(out2))
                {
                    throw new IOException("打包 CCI 失败（makerom exit=" + rc3 + "）。");
                }
                if (!IsNcsd(out2))
                {
                    throw new IOException("产物不是 NCSD/CCI，转换失败。");
                }
                if (!IsDecryptedNcsd(out2))
                {
                    throw new IOException("产物里的 NCCH 仍是加密的（缺密钥），Azahar 无法运行。");
                }
                return Finish(out2, output, log);
            }
            finally
            {
                try { Directory.Delete(work, true); } catch { }
            }
        }

        private static string Finish(string produced, string output, Action<string> log)
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(output));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.Copy(produced, output, true);
            log("完成：" + output + "（" + (new FileInfo(output).Length / 1024 / 1024) + " MB）");
            return output;
        }

        private static void TryDelete(string path)
        {
            try { File.Delete(path); } catch { }
        }

        /// <summary>NCSD 头在 0x100，分区表在 0x120（8 项 × 8 字节，单位 512）。</summary>
        public static bool IsNcsd(string path)
        {
            try
            {
                using (FileStream fs = File.OpenRead(path))
                {
                    if (fs.Length < 0x200) return false;
                    fs.Position = 0x100;
                    byte[] m = new byte[4];
                    fs.Read(m, 0, 4);
                    return Encoding.ASCII.GetString(m) == "NCSD";
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>找第一个 NCCH 分区，返回文件偏移；找不到返回 -1。</summary>
        public static long FirstNcchOffset(string path)
        {
            try
            {
                using (FileStream fs = File.OpenRead(path))
                {
                    if (fs.Length < 0x200) return -1;
                    fs.Position = 0x120;
                    byte[] t = new byte[8 * 8];
                    fs.Read(t, 0, t.Length);
                    for (int i = 0; i < 8; i++)
                    {
                        uint off = BitConverter.ToUInt32(t, i * 8);
                        if (off == 0) continue;
                        long pos = (long)off * 512;
                        if (pos + 0x200 > fs.Length) continue;
                        fs.Position = pos + 0x100;
                        byte[] m = new byte[4];
                        fs.Read(m, 0, 4);
                        if (Encoding.ASCII.GetString(m) == "NCCH") return pos;
                    }
                }
            }
            catch
            {
            }
            return -1;
        }

        /// <summary>NCCH 的 0x18F 位 0x04 = 未加密。</summary>
        public static bool IsDecryptedNcsd(string path)
        {
            long pos = FirstNcchOffset(path);
            if (pos < 0) return false;
            try
            {
                using (FileStream fs = File.OpenRead(path))
                {
                    fs.Position = pos + 0x18F;
                    int b = fs.ReadByte();
                    return b >= 0 && (b & 0x04) != 0;
                }
            }
            catch
            {
                return false;
            }
        }

        private static int Run(string exe, string args, string workDir, Action<string> log,
            Func<bool> cancel, bool feedNewline = false)
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = exe;
            psi.Arguments = args;
            psi.WorkingDirectory = workDir;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.RedirectStandardInput = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;

            using (Process p = new Process())
            {
                p.StartInfo = psi;
                StringBuilder tail = new StringBuilder();
                p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    tail.AppendLine(e.Data);
                    if (tail.Length > 4000) tail.Remove(0, tail.Length - 4000);
                };
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    if (e.Data.Trim().Length > 0) log("  " + e.Data.Trim());
                };
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                try
                {
                    if (feedNewline) p.StandardInput.WriteLine();
                    p.StandardInput.Close();
                }
                catch { }

                while (!p.WaitForExit(200))
                {
                    if (cancel != null && cancel())
                    {
                        try { p.Kill(); } catch { }
                        throw new OperationCanceledException("已取消");
                    }
                }
                p.WaitForExit();

                string text = tail.ToString().Trim();
                if (text.Length > 0)
                {
                    foreach (string line in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (line.Trim().Length > 0) log("  " + line.Trim());
                    }
                }
                return p.ExitCode;
            }
        }
    }
}
