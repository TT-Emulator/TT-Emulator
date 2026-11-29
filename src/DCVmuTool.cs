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

        public static string ToolPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "dcvmu-tool.exe"); }
        }

        public static string BlankTemplatePath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "vmu-blank.bin"); }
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
