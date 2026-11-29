using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// Dreamcast VMU（128 KB）记忆卡工具封装。
    /// 前端把“全局卡文件” saves\SEGA_DREAMCAST\memorycard1.vmu 同步到 Flycast 认的
    /// cores\SEGA_DREAMCAST\bios\dc\vmu_save_A1.bin；格式化/查看用随附的 dcvmu-tool.exe。
    /// </summary>
    internal static class DcVmuTool
    {
        public const int CardSize = 128 * 1024;

        public static string ToolPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "dcvmu-tool.exe"); }
        }

        public static string BlankTemplatePath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "vmu-blank.bin"); }
        }

        /// <summary>VMU 根块（0x1FE00）以 0x55 开头即“已格式化”。</summary>
        public static bool IsFormatted(string path)
        {
            try
            {
                if (!File.Exists(path) || new FileInfo(path).Length != CardSize) return false;
                using (FileStream fs = File.OpenRead(path))
                {
                    fs.Seek(0x1FE00, SeekOrigin.Begin);
                    int b = fs.ReadByte();
                    return b == 0x55;
                }
            }
            catch
            {
                return false;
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
                if (File.Exists(ToolPath))
                {
                    Run(p, "--mc-create");
                    return IsFormatted(p);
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
