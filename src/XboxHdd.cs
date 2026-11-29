using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// 初代 Xbox 的硬盘镜像（xbox_hdd.qcow2）管理（2026-11-30 存储整理）。
    ///
    /// 位置：<c>saves\MICROSOFT_XBOX\hdd\xbox_hdd.qcow2</c>（**不再放在 cores\ 下面**）。
    /// xemu 只在 system 目录里找同名的 HDD，所以由前端通过核心选项
    /// <c>xemu_hdd_path</c> 把绝对路径直接下发，**不再复制**到核心目录。
    ///
    /// 生成：xemu 核心自带一份“官方 Dashboard”镜像，HDD 路径不存在时核心会自己写出来
    /// （实测 8 GB 虚拟容量、实际 1.6 MB、DoA3 真机 59.9fps 可启动）。
    /// 生成动作放在 <c>tools\bin\XboxHddGen.exe</c> 子进程里做：
    ///   - 设置页可能在游戏运行中打开，本进程 LoadLibrary xemu 有风险（和 RPCS3 同类问题）；
    ///   - 生成/压缩要跑几秒，放子进程不卡主界面。
    /// 压缩：核心的 `xemu_hdd_trim` 会在关游戏时清掉缓存分区 X/Y/Z 并重写镜像
    /// （实测 985 MB → 5.4 MB，Dashboard 和 C/E 存档保留）。
    /// </summary>
    internal static class XboxHdd
    {
        public const string FileName = "xbox_hdd.qcow2";

        /// <summary>新位置：saves\MICROSOFT_XBOX\hdd\。</summary>
        public static string Dir
        {
            get { return Path.Combine(StorageLayout.PlatformSaveRoot(RetroPlatform.Xbox), "hdd"); }
        }

        public static string DefaultPath
        {
            get { return Path.Combine(Dir, FileName); }
        }

        /// <summary>旧位置：cores\MICROSOFT_XBOX\bios\xemu\（只会被搬走，不再回写）。</summary>
        public static string LegacyPath
        {
            get { return Path.Combine(StorageLayout.BiosDir("xbox"), "xemu", FileName); }
        }

        /// <summary>当前应使用的镜像路径：新位置优先，旧位置只作为迁移来源/回退。</summary>
        public static string Resolve()
        {
            if (File.Exists(DefaultPath)) return DefaultPath;
            if (File.Exists(LegacyPath)) return LegacyPath;
            return DefaultPath;
        }

        /// <summary>把旧位置 cores\...\bios\xemu\xbox_hdd.qcow2 搬到 saves\...\hdd\（同盘改名，不复制）。</summary>
        public static bool MigrateLegacy(out string message)
        {
            message = null;
            try
            {
                if (!File.Exists(LegacyPath)) return false;
                if (File.Exists(DefaultPath))
                {
                    message = "旧位置和新的 saves\\MICROSOFT_XBOX\\hdd\\ 都有一份硬盘镜像；已优先使用新位置，" +
                        "旧文件请自行确认后删除：\r\n" + LegacyPath;
                    return false;
                }
                Directory.CreateDirectory(Dir);
                File.Move(LegacyPath, DefaultPath);
                message = "硬盘镜像已从 cores\\MICROSOFT_XBOX\\bios\\xemu\\ 移动到 saves\\MICROSOFT_XBOX\\hdd\\（改名，不复制）。";
                return true;
            }
            catch (Exception ex)
            {
                message = "迁移旧硬盘镜像失败：" + ex.Message + "\r\n旧文件仍在 " + LegacyPath;
                return false;
            }
        }

        public static bool Exists
        {
            get { return File.Exists(DefaultPath) || File.Exists(LegacyPath); }
        }

        /// <summary>镜像是否正被别的进程（xemu 核心）打开。生成/压缩前必须为 false。</summary>
        public static bool InUse(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    fs.ReadByte();
                }
                return false;
            }
            catch
            {
                return true;
            }
        }

        /// <summary>设置页/主窗口共用的一行状态描述。</summary>
        public static string StatusText()
        {
            string path = Resolve();
            var sb = new StringBuilder();
            sb.Append("硬盘镜像：");
            if (!File.Exists(path))
            {
                sb.Append("✘ 尚未生成（" + path + "）");
                if (File.Exists(LegacyPath)) sb.Append("\r\n注意：旧位置还有一份 " + LegacyPath);
                return sb.ToString();
            }
            Qcow2Info info = Qcow2Image.Inspect(path);
            sb.Append("✔ " + path);
            if (info.Valid)
            {
                sb.Append("\r\n  虚拟容量 " + Qcow2Image.FormatSize(info.VirtualSize) +
                    " · 实际占用 " + Qcow2Image.FormatSize(info.FileSize));
                if (info.VirtualSize <= 0 || info.FileSize <= 0) sb.Append("（镜像头异常）");
            }
            else
            {
                sb.Append("\r\n  不是有效的 qcow2 文件（" + Qcow2Image.FormatSize(info.FileSize) + "）");
            }
            if (InUse(path)) sb.Append(" · 正在被 xemu 使用");
            return sb.ToString();
        }

        /// <summary>把现有镜像改名成 .bak_时间戳（同盘改名，瞬间完成，可回滚）。返回备份路径。</summary>
        public static string Backup(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            string bak = path + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
            File.Move(path, bak);
            return bak;
        }

        public static void RestoreBackup(string backupPath, string targetPath)
        {
            try
            {
                if (!string.IsNullOrEmpty(backupPath) && File.Exists(backupPath) && !File.Exists(targetPath))
                {
                    File.Move(backupPath, targetPath);
                }
            }
            catch { }
        }

        /// <summary>生成 xemu 自带的官方 Dashboard 镜像（8 GB 虚拟容量，实际约 1.6 MB）。</summary>
        public static bool GenerateDashboard(string target, out string log)
        {
            return RunTool("dashboard", target, 90000, out log);
        }

        /// <summary>压缩现有镜像：清空缓存分区 X/Y/Z 并重写（保留 Dashboard 和 C/E 存档）。</summary>
        public static bool Trim(string target, out string log)
        {
            return RunTool("trim", target, 180000, out log);
        }

        /// <summary>写入空白 qcow2（未格式化；要自备 Dashboard 才能启动）。</summary>
        public static bool CreateBlank(string target, long virtualSize, out string log)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                Qcow2Image.CreateBlank(target, virtualSize);
                Qcow2Info info = Qcow2Image.Inspect(target);
                log = "[blank] ok " + target + " virtual=" + Qcow2Image.FormatSize(info.VirtualSize);
                return File.Exists(target) && info.Valid;
            }
            catch (Exception ex)
            {
                log = "[blank] fail: " + ex.Message;
                return false;
            }
        }

        /// <summary>生成/压缩前置条件：得有两个引导文件（根目录或 xemu\ 里都算），xemu 才能启动起来写镜像。</summary>
        public static bool CheckBiosReady(out string message)
        {
            message = null;
            string biosRoot = StorageLayout.BiosDir("xbox");
            string dir = Path.Combine(biosRoot, "xemu");
            string mcpx = FindIn(biosRoot, dir, "mcpx_1.0.bin");
            string flash = FindIn(biosRoot, dir, "Complex_4627v1.03.bin");
            if (mcpx == null || flash == null)
            {
                message = "生成硬盘镜像需要 xemu 能启动，先补齐两个引导文件（设置页“添加 BIOS…”）：\r\n" +
                    Path.Combine(dir, "mcpx_1.0.bin") + (mcpx != null ? " ✔" : " ✘") + "\r\n" +
                    Path.Combine(dir, "Complex_4627v1.03.bin") + (flash != null ? " ✔" : " ✘");
                return false;
            }
            return true;
        }

        private static string FindIn(string root, string sub, string name)
        {
            string a = Path.Combine(sub, name);
            if (File.Exists(a)) return a;
            string b = Path.Combine(root, name);
            return File.Exists(b) ? b : null;
        }

        public static string ToolPath
        {
            get
            {
                /* 正式 exe：<base>\tools\bin\XboxHddGen.exe；测试 exe 自己就在 tools\bin 里。 */
                string beside = Path.Combine(StorageLayout.BaseDir, "XboxHddGen.exe");
                if (File.Exists(beside)) return beside;
                return Path.Combine(StorageLayout.BaseDir, "tools", "bin", "XboxHddGen.exe");
            }
        }

        private static bool RunTool(string mode, string target, int timeoutMs, out string log)
        {
            log = "";
            try
            {
                if (!File.Exists(ToolPath))
                {
                    log = "缺少生成器：" + ToolPath;
                    return false;
                }
                string core = CoreRegistry.CorePath("xbox");
                if (core == null || !File.Exists(core))
                {
                    log = "找不到 xemu 核心（cores\\MICROSOFT_XBOX\\core\\xemu_libretro.dll）";
                    return false;
                }
                /* xemu 只在 system 目录（这里 = bios\xemu）找 mcpx/flash；先镜像一份。 */
                BiosMirror.Mirror("xbox");
                string systemDir = Path.Combine(StorageLayout.BiosDir("xbox"), "xemu");

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = ToolPath;
                psi.Arguments = Quote(core) + " " + Quote(systemDir) + " " + Quote(target) + " " + mode;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.WorkingDirectory = StorageLayout.BaseDir;

                var output = new StringBuilder();
                using (Process p = new Process())
                {
                    p.StartInfo = psi;
                    p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) lock (output) output.AppendLine(e.Data);
                    };
                    p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) lock (output) output.AppendLine(e.Data);
                    };
                    p.Start();
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        log = "生成器超时（" + (timeoutMs / 1000) + " 秒）";
                        return false;
                    }
                    p.WaitForExit();
                    lock (output) log = output.ToString();
                }

                bool ok = mode == "trim"
                    ? File.Exists(target)
                    : (File.Exists(target) && Qcow2Image.IsQcow2(target));
                if (!ok && string.IsNullOrEmpty(log)) log = "生成器没有产出镜像";
                return ok;
            }
            catch (Exception ex)
            {
                log = "调用生成器失败：" + ex.Message;
                return false;
            }
        }

        private static string Quote(string s)
        {
            return "\"" + (s ?? "") + "\"";
        }
    }
}
