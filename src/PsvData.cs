using System;
using System.Diagnostics;
using System.IO;

namespace RetroTool
{
    /// <summary>
    /// PSV（Vita3K）的用户数据/解包位置。
    ///
    /// Vita3K 以 cores\SONY_PLAYSTATION_VITA\bios\vita3k 为 storage root，
    /// 其中 ux0 会随 VPK 安装/解包不断变大。这里把 ux0 做成目录联接（junction）
    /// 指向用户选择的目录，并让 PsvArchive 的 cache 也落在同一个目录；
    /// 固件 os0/vs0 仍留在程序目录，不随游戏数据搬迁。
    /// </summary>
    internal static class PsvData
    {
        /// <summary>PsvArchive 解包缓存的根目录；由 Apply() 设置。</summary>
        internal static string CacheRoot;

        internal static string Root(string configured)
        {
            if (!string.IsNullOrWhiteSpace(configured))
            {
                return Path.GetFullPath(configured.Trim());
            }
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (!string.IsNullOrEmpty(docs))
            {
                return Path.Combine(docs, "TT-Emulator", "PSV");
            }
            return Path.Combine(StorageLayout.SavesRoot, "PSV-Data");
        }

        internal static string Ux0Link
        {
            get { return Path.Combine(StorageLayout.BiosDir("psv"), "vita3k", "ux0"); }
        }

        internal static bool Apply(string configured, out string message)
        {
            message = "";
            try
            {
                string root = Root(configured);
                string target = Path.Combine(root, "ux0");
                string cache = Path.Combine(root, "cache");
                Directory.CreateDirectory(root);
                Directory.CreateDirectory(target);
                Directory.CreateDirectory(cache);
                CacheRoot = cache;

                string vita3k = Path.Combine(StorageLayout.BiosDir("psv"), "vita3k");
                Directory.CreateDirectory(vita3k);
                string link = Ux0Link;

                if (IsReparsePoint(link))
                {
                    Run(CmdPath, "/c rmdir \"" + link + "\"", out _);
                }
                if (Directory.Exists(link))
                {
                    if (CountEntries(link) == 0)
                    {
                        Directory.Delete(link, true);
                    }
                    else
                    {
                        if (CountEntries(target) > 0)
                        {
                            message = "目标目录已经有 ux0 数据，源目录也还有旧数据；为避免覆盖，未自动迁移。\r\n"
                                + "请先把旧数据合并到：\r\n" + target + "\r\n再重新选择。";
                            return false;
                        }
                        string output;
                        int rc = Run(RobocopyPath,
                            "\"" + link + "\" \"" + target + "\" /E /MOVE /R:1 /W:1 /NFL /NDL /NJH /NJS /NP",
                            out output);
                        if (rc >= 8)
                        {
                            message = "旧 ux0 数据迁移失败（robocopy=" + rc + "）：\r\n" + output;
                            return false;
                        }
                        if (Directory.Exists(link) && CountEntries(link) == 0)
                        {
                            try { Directory.Delete(link, false); } catch { }
                        }
                    }
                }

                string mklinkOut;
                int linkRc = Run(CmdPath, "/c mklink /J \"" + link + "\" \"" + target + "\"", out mklinkOut);
                if (linkRc != 0 || !Directory.Exists(link))
                {
                    /* 上一次的联接可能是坏的（目标目录被删/移动）；先清掉再试一次。 */
                    if (IsReparsePoint(link))
                    {
                        Run(CmdPath, "/c rmdir \"" + link + "\"", out _);
                        linkRc = Run(CmdPath, "/c mklink /J \"" + link + "\" \"" + target + "\"", out mklinkOut);
                    }
                }
                if (linkRc != 0 || !Directory.Exists(link))
                {
                    message = "无法创建 ux0 目录联接（mklink=" + linkRc + "）：\r\n" + mklinkOut
                        + "\r\n请确认目标目录在本机磁盘上，且程序有写权限。";
                    return false;
                }

                message = "PSV 游戏数据目录已设为：\r\n" + root
                    + "\r\n\r\nux0 → " + target + "\r\ncache → " + cache
                    + "\r\n固件 os0/vs0 仍在程序目录，不会搬走。";
                return true;
            }
            catch (Exception ex)
            {
                message = "设置 PSV 数据目录失败：\r\n" + ex.Message;
                return false;
            }
        }

        private static string CmdPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"); }
        }

        private static string RobocopyPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "robocopy.exe"); }
        }

        private static bool IsReparsePoint(string path)
        {
            try
            {
                return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
            }
            catch
            {
                return false;
            }
        }

        private static int CountEntries(string dir)
        {
            try
            {
                return Directory.GetFileSystemEntries(dir).Length;
            }
            catch
            {
                return 0;
            }
        }

        private static int Run(string exe, string args, out string output)
        {
            output = "";
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd();
                    string stderr = p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    output = (stdout + "\r\n" + stderr).Trim();
                    return p.ExitCode;
                }
            }
            catch (Exception ex)
            {
                output = ex.Message;
                return -1;
            }
        }
    }
}
