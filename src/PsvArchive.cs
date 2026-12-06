using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// PSV 压缩包（.zip/.7z/.rar）→ 解压到本地缓存，返回包含 sce_sys/param.sfo + eboot.bin 的标题目录。
    /// 不是 PSV 内容时返回 false 且 error 为空，由调用方走原来的路径。
    /// </summary>
    internal static class PsvArchive
    {
        /// <summary>解包缓存的根目录；为空时退回 config\psv-cache（兼容旧版）。</summary>
        internal static string CacheRoot;

        internal static bool IsArchive(string path)
        {
            string ext = Path.GetExtension(path ?? "").ToLowerInvariant();
            return ext == ".zip" || ext == ".7z" || ext == ".rar";
        }

        /// <summary>解压并找标题目录；找不到返回 false（error=null 表示“不是 PSV 压缩包”）。</summary>
        internal static bool TryPrepare(string archivePath, out string titleDir, out string error)
        {
            titleDir = null;
            error = null;
            try
            {
                string cacheRoot = string.IsNullOrEmpty(CacheRoot)
                    ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config", "psv-cache")
                    : CacheRoot;
                string cache = Path.Combine(cacheRoot, CacheKey(archivePath));
                string found = FindTitle(cache);
                if (found != null)
                {
                    titleDir = found;
                    return true;
                }

                string seven = Find7Zip();
                if (seven == null)
                {
                    error = "找不到 7za.exe，无法解压 " + Path.GetExtension(archivePath);
                    return false;
                }
                if (!LooksLikePsvArchive(seven, archivePath)) return false;

                Directory.CreateDirectory(cache);
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = seven;
                psi.Arguments = "x \"" + archivePath + "\" -o\"" + cache + "\" -y";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd();
                    string stderr = p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    if (p.ExitCode != 0)
                    {
                        error = ("解压失败：" + (stderr + " " + stdout)).Trim();
                        return false;
                    }
                }
                found = FindTitle(cache);
                if (found == null)
                {
                    try { Directory.Delete(cache, true); } catch { }
                    return false;
                }
                titleDir = found;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>先看压缩包目录里有没有 Vita 的 sce_sys/param.sfo + eboot.bin，避免给别的 zip 白解压。</summary>
        private static bool LooksLikePsvArchive(string seven, string archive)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = seven;
                psi.Arguments = "l \"" + archive + "\"";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                using (Process p = Process.Start(psi))
                {
                    string text = p.StandardOutput.ReadToEnd();
                    p.WaitForExit();
                    return text.IndexOf("sce_sys", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        text.IndexOf("eboot.bin", StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch
            {
                return false;
            }
        }

        private static string CacheKey(string archive)
        {
            try
            {
                FileInfo fi = new FileInfo(archive);
                string s = fi.FullName + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks;
                using (SHA1 sha = SHA1.Create())
                {
                    byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(s));
                    StringBuilder sb = new StringBuilder();
                    for (int i = 0; i < 8; i++) sb.Append(h[i].ToString("x2"));
                    string baseName = Path.GetFileNameWithoutExtension(archive);
                    foreach (char c in Path.GetInvalidFileNameChars()) baseName = baseName.Replace(c, '_');
                    if (baseName.Length > 40) baseName = baseName.Substring(0, 40);
                    return baseName + "-" + sb.ToString();
                }
            }
            catch
            {
                return "unknown";
            }
        }

        private static string FindTitle(string dir)
        {
            if (!Directory.Exists(dir)) return null;
            if (File.Exists(Path.Combine(dir, "sce_sys", "param.sfo")) &&
                File.Exists(Path.Combine(dir, "eboot.bin")))
            {
                return dir;
            }
            try
            {
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    string found = FindTitle(sub);
                    if (found != null) return found;
                }
            }
            catch { }
            return null;
        }

        private static string Find7Zip()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates =
            {
                Path.Combine(baseDir, "tools", "bin", "7za.exe"),
                Path.Combine(baseDir, "7za.exe"),
                Path.Combine(baseDir, "7z.exe"),
            };
            foreach (string p in candidates) if (File.Exists(p)) return p;
            return null;
        }
    }
}
