using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// Dreamcast VMU（128 KB）记忆卡工具封装。
    /// 前端把“全局卡文件” saves\SEGA_DREAMCAST\memorycard1.vmu 同步到 Flycast 认的
    /// cores\SEGA_DREAMCAST\bios\dc\vmu_save_A1.bin（Flycast 的 system\dc 目录，已用 12a7f18 源码确认）。
    /// 注意：VMU 设备能否出现还取决于端口初始化——见 LibretroCore.SetupControllerPorts 的 4 端口说明。
    /// </summary>
    internal static class DcVmuTool
    {
        public const int CardSize = 128 * 1024;

        /* Flycast 自带 vmu_default（zlib 压缩的合法空白卡）的等价数据，274 B。
           模板文件丢失时仍能生成“格式化通”的卡：根块 0x55 标记 + 0x1FE40 的 u16 == 0x00FF。 */
        private const string BlankZlibBase64 =
            "eNrt0ztOQlEQBuCfBC1ILCgpjCVbYBdWFnYULIQFUJhYSGnBUizYDg95XJDjzU1sLKwokHzf5C9mpjuZ85FZ8vgWAAAAAADg/Np17ie3ecmsySCvTTKcJu8dDwQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAFysY1HXXVVZZJlV1vnMJtvssk+VQ46p6t3TL61SyuiPe+lNu/3kuf3TlyantPKVu9xknod6Mvax/olvdxkG7w==";

        /// <summary>工具目录；测试探针可用 RETROTOOL_TOOLS_DIR 覆盖（正常运行时就是 &lt;exe&gt;\tools）。</summary>
        private static string ToolsDir
        {
            get
            {
                string env = Environment.GetEnvironmentVariable("RETROTOOL_TOOLS_DIR");
                if (!string.IsNullOrEmpty(env)) return env;
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools");
            }
        }

        public static string ToolPath
        {
            get { return Path.Combine(ToolsDir, "dcvmu-tool.exe"); }
        }

        public static string BlankTemplatePath
        {
            get { return Path.Combine(ToolsDir, "vmu-blank.bin"); }
        }

        /// <summary>
        /// 已格式化：根块（0x1FE00）以 0x55 开头，且根块媒体信息 0x1FE40 的 u16 == 0x00FF
        /// （Flycast 的“未格式化”判定就是这一处；只有 0x55 而没有这 24 字节的卡会被游戏当成坏卡）。
        /// </summary>
        public static bool IsFormatted(string path)
        {
            try
            {
                if (!File.Exists(path) || new FileInfo(path).Length != CardSize) return false;
                using (FileStream fs = File.OpenRead(path))
                {
                    fs.Seek(0x1FE00, SeekOrigin.Begin);
                    if (fs.ReadByte() != 0x55) return false;
                    fs.Seek(0x1FE40, SeekOrigin.Begin);
                    int lo = fs.ReadByte();
                    int hi = fs.ReadByte();
                    return lo == 0xFF && hi == 0x00;
                }
            }
            catch
            {
                return false;
            }
        }

        private static byte[] EmbeddedBlank()
        {
            try
            {
                byte[] z = Convert.FromBase64String(BlankZlibBase64);
                using (MemoryStream input = new MemoryStream(z, 2, z.Length - 6))
                using (DeflateStream ds = new DeflateStream(input, CompressionMode.Decompress))
                using (MemoryStream output = new MemoryStream())
                {
                    ds.CopyTo(output);
                    byte[] data = output.ToArray();
                    return data.Length == CardSize ? data : null;
                }
            }
            catch
            {
                return null;
            }
        }

        /// <summary>新建一张格式化好的空卡（优先用随附的空白模板）。</summary>
        public static bool CreateBlank(string path)
        {
            try
            {
                string p = Path.GetFullPath(path);
                Directory.CreateDirectory(Path.GetDirectoryName(p));
                if (File.Exists(BlankTemplatePath) && new FileInfo(BlankTemplatePath).Length == CardSize)
                {
                    File.Copy(BlankTemplatePath, p, true);
                    return true;
                }
                byte[] blank = EmbeddedBlank();
                if (blank != null)
                {
                    File.WriteAllBytes(p, blank);
                    return true;
                }
                File.WriteAllBytes(p, new byte[CardSize]);
                return false;
            }
            catch
            {
                return false;
            }
        }

        public static string Info(string path)
        {
            return Run(path, "-i");
        }

        public static string List(string path)
        {
            return Run(path, "-ls");
        }

        /// <summary>VMU 里的一个文件（dcvmu-tool -ls 的一行）。</summary>
        internal sealed class DcSave
        {
            public string Name;
            public string Type;
            public int Blocks;
            public string DateText;
            public string Description;
        }

        public static System.Collections.Generic.List<DcSave> ListSaves(string path)
        {
            var list = new System.Collections.Generic.List<DcSave>();
            string output = Run(path, "-ls");
            foreach (string raw in output.Replace("\r", "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("DCVMU-TOOL") || line.StartsWith("Filename")) continue;
                if (line.StartsWith("*")) continue;
                string[] parts = line.Split('|');
                if (parts.Length < 4) continue;
                var s = new DcSave
                {
                    Name = parts[0].Trim(),
                    Type = parts[1].Trim(),
                    DateText = parts[3].Trim(),
                    Description = parts.Length > 4 ? parts[4].Trim() : "",
                };
                int blocks;
                if (int.TryParse(parts[2].Trim(), out blocks)) s.Blocks = blocks;
                if (s.Name.Length > 0) list.Add(s);
            }
            return list;
        }

        /// <summary>导出 DCI（单文件，PC/模拟器通用）。</summary>
        public static bool ExportDci(string card, string name, string outPath)
        {
            RunOk(card, "--dci-export", name, outPath);
            return File.Exists(outPath) && new FileInfo(outPath).Length > 0;
        }

        /// <summary>导出 VMI + VMS（basename 不带扩展名）。</summary>
        public static bool ExportVmi(string card, string name, string baseName)
        {
            RunOk(card, "--vmi-export", name, baseName);
            return File.Exists(baseName + ".VMS") || File.Exists(baseName + ".vms");
        }

        public static bool ImportFile(string card, string file)
        {
            return RunOk(card, "--import", file);
        }

        public static bool Remove(string card, string name)
        {
            return RunOk(card, "--remove", name);
        }

        /// <summary>导出文件图标（工具在临时目录写 PNG），失败返回 null。</summary>
        public static System.Drawing.Bitmap Icon(string card, string name)
        {
            string dir = null;
            try
            {
                dir = Path.Combine(Path.GetTempPath(), "retrotool-vmu-icon-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                ProcessStartInfo psi = new ProcessStartInfo(ToolPath,
                    "\"" + card + "\" --icons " + name);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.WorkingDirectory = dir;
                using (Process p = Process.Start(psi))
                {
                    p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    p.WaitForExit(8000);
                }
                string[] pngs = Directory.GetFiles(dir, "*.png");
                if (pngs.Length == 0) return null;
                using (System.Drawing.Image img = System.Drawing.Image.FromFile(pngs[0]))
                {
                    return new System.Drawing.Bitmap(img);
                }
            }
            catch
            {
                return null;
            }
            finally
            {
                try { if (dir != null && Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }
        }

        private static bool RunOk(string card, string command, string arg1, string arg2 = null)
        {
            try
            {
                string args = "\"" + card + "\" " + command + " \"" + arg1 + "\"";
                if (arg2 != null) args += " \"" + arg2 + "\"";
                ProcessStartInfo psi = new ProcessStartInfo(ToolPath, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                using (Process p = Process.Start(psi))
                {
                    p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    p.WaitForExit(15000);
                    return p.ExitCode == 0;
                }
            }
            catch
            {
                return false;
            }
        }

        private static string Run(string card, string args)
        {
            try
            {
                if (!File.Exists(ToolPath)) return "（缺少 tools\\dcvmu-tool.exe）";
                ProcessStartInfo psi = new ProcessStartInfo(ToolPath, "\"" + card + "\" " + args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                using (Process p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(5000);
                    return output ?? "";
                }
            }
            catch (Exception ex)
            {
                return "（VMU 工具执行失败：" + ex.Message + "）";
            }
        }
    }
}
