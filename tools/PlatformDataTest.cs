using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// PlatformData（机种解包/安装数据目录）回归：
    ///   · 默认位置 = 程序目录\game\&lt;机种&gt;；
    ///   · 首次 Apply 把旧数据迁到默认位置并建 junction；
    ///   · 再 Apply 幂等（不重复迁移）；
    ///   · 改成自定义目录会把旧数据一起搬走；
    ///   · 恢复默认会把数据搬回程序目录\game\&lt;机种&gt;；
    ///   · 源/目标都有数据时拒绝覆盖，两边都保留；
    ///   · PSV 解包缓存、3DS CCI、WiiU WUA 输出目录。
    /// 全程在 %TEMP% 下的沙箱里跑，不碰真实 cores/saves。
    /// </summary>
    internal static class PlatformDataTest
    {
        private static int _checks;
        private static readonly List<string> Fails = new List<string>();

        private static void Check(bool ok, string name)
        {
            _checks++;
            if (ok)
            {
                Console.WriteLine("[ok]   " + name);
            }
            else
            {
                Fails.Add(name);
                Console.WriteLine("[FAIL] " + name);
            }
        }

        private static bool Same(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'),
                StringComparison.OrdinalIgnoreCase);
        }

        private static void WriteFile(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, text);
        }

        private static int Run(string exe, string args)
        {
            ProcessStartInfo psi = new ProcessStartInfo(exe, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (Process p = Process.Start(psi))
            {
                p.StandardOutput.ReadToEnd();
                p.StandardError.ReadToEnd();
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        private static void RemoveJunction(string path)
        {
            if (Directory.Exists(path) || File.Exists(path))
            {
                Run(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"),
                    "/c rmdir \"" + path + "\"");
            }
        }

        [STAThread]
        private static void Main()
        {
            string temp = Path.Combine(Path.GetTempPath(), "RetroTool-datadir-" + Guid.NewGuid().ToString("N"));
            string baseDir = Path.Combine(temp, "app");
            string gameRoot = Path.Combine(baseDir, "game");
            Directory.CreateDirectory(baseDir);
            try
            {
                PlatformData.BaseDirOverride = baseDir;
                PlatformData.DefaultRootOverride = null;
                PlatformData.Reset();

                Check(Same(PlatformData.Root(PlatformData.Ps3Id), Path.Combine(gameRoot, "PS3")),
                    "PS3 默认目录 = 程序目录\\game\\PS3");
                Check(Same(PlatformData.Root(PlatformData.PsvId), Path.Combine(gameRoot, "PSV")),
                    "PSV 默认目录 = 程序目录\\game\\PSV");
                Check(Same(PlatformData.Root(PlatformData.ThreeDsId), Path.Combine(gameRoot, "3DS")),
                    "3DS 默认目录 = 程序目录\\game\\3DS");
                Check(Same(PlatformData.Root(PlatformData.WiiUId), Path.Combine(gameRoot, "WiiU")),
                    "WiiU 默认目录 = 程序目录\\game\\WiiU");
                Check(Same(PlatformData.Root(PlatformData.Ps1Id), Path.Combine(gameRoot, "PS1")),
                    "PS1 默认目录 = 程序目录\\game\\PS1");

                /* 用户把数据目录选到盘符根时不能变成 "C:xxx" 这种驱动器相对路径。 */
                string driveRoot = Path.GetPathRoot(Path.GetFullPath(temp));
                PlatformData.Set(PlatformData.Ps3Id, driveRoot);
                Check(Same(PlatformData.Root(PlatformData.Ps3Id), driveRoot), "盘符根路径保持 C:\\");
                Check(PlatformData.LinkTarget(PlatformData.Ps3Id, 0).StartsWith(driveRoot, StringComparison.OrdinalIgnoreCase),
                    "盘符根下拼接目标子目录正确");
                PlatformData.Set(PlatformData.Ps3Id, "");

                /* ---- PS3：旧 dev_hdd0 迁移 + junction ---- */
                string rpcs3 = Path.Combine(baseDir, @"cores\SONY_PLAYSTATION_3\bios\rpcs3");
                WriteFile(Path.Combine(rpcs3, @"dev_hdd0\savedata\slot1.bin"), "save-data");
                WriteFile(Path.Combine(rpcs3, @"dev_hdd1\tmp.bin"), "hdd1");
                WriteFile(Path.Combine(rpcs3, @"cache\shader.bin"), "cache");
                /* 核心自己会在数据里建目录联接（例如 Vita3K 的 app/pkg 缓存）；迁移必须保真。 */
                string nestedTarget = Path.Combine(temp, "nested-target");
                Directory.CreateDirectory(nestedTarget);
                WriteFile(Path.Combine(nestedTarget, "keep.txt"), "nested");
                string nestedLink = Path.Combine(rpcs3, @"dev_hdd0\nested");
                Run(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"),
                    "/c mklink /J \"" + nestedLink + "\" \"" + nestedTarget + "\"");

                string msg;
                Check(PlatformData.Apply(PlatformData.Ps3Id, out msg), "PS3 首次 Apply 成功");
                string hdd0Link = PlatformData.LinkPath(PlatformData.Ps3Id, 0);
                string hdd0Target = Path.Combine(gameRoot, "PS3", "dev_hdd0");
                Check(Same(PlatformData.ResolveLinkTarget(hdd0Link), hdd0Target), "dev_hdd0 是指向默认目录的 junction");
                Check(File.Exists(Path.Combine(hdd0Target, @"savedata\slot1.bin")), "旧 dev_hdd0 数据已迁到 game\\PS3");
                Check((File.GetAttributes(Path.Combine(hdd0Target, "nested")) & FileAttributes.ReparsePoint) != 0,
                    "迁移后内部 junction 仍保真");
                Check(File.Exists(Path.Combine(hdd0Target, @"nested\keep.txt")), "内部 junction 指向的数据仍可读");
                Check(File.Exists(Path.Combine(gameRoot, "PS3", "dev_hdd1", "tmp.bin")), "旧 dev_hdd1 数据已迁到 game\\PS3");
                Check(File.Exists(Path.Combine(gameRoot, "PS3", "cache", "shader.bin")), "旧 PS3 cache 数据已迁到 game\\PS3");
                Check(Directory.Exists(PlatformData.LinkPath(PlatformData.Ps3Id, 2)), "savestates junction 已创建");

                Check(PlatformData.Apply(PlatformData.Ps3Id, out msg), "PS3 再次 Apply 成功（幂等）");
                Check(File.Exists(Path.Combine(hdd0Target, @"savedata\slot1.bin")), "幂等 Apply 后数据仍在");

                /* ---- 改成自定义目录：旧数据要一起走 ---- */
                string custom = Path.Combine(temp, "custom-ps3");
                PlatformData.Set(PlatformData.Ps3Id, custom);
                Check(PlatformData.Apply(PlatformData.Ps3Id, out msg), "PS3 切到自定义目录成功");
                Check(Same(PlatformData.ResolveLinkTarget(hdd0Link), Path.Combine(custom, "dev_hdd0")),
                    "dev_hdd0 junction 已指向自定义目录");
                Check(File.Exists(Path.Combine(custom, @"dev_hdd0\savedata\slot1.bin")), "旧数据跟着迁到自定义目录");
                Check(!File.Exists(Path.Combine(hdd0Target, @"savedata\slot1.bin")), "旧目标不再保留数据（避免失联）");

                /* ---- 恢复默认：再搬回 game\\PS3 ---- */
                PlatformData.Set(PlatformData.Ps3Id, "");
                Check(PlatformData.Apply(PlatformData.Ps3Id, out msg), "PS3 恢复默认目录成功");
                Check(File.Exists(Path.Combine(hdd0Target, @"savedata\slot1.bin")), "数据已搬回 game\\PS3");
                Check(Same(PlatformData.ResolveLinkTarget(hdd0Link), hdd0Target), "junction 已指回默认目录");

                /* ---- 冲突：源和目标都有数据 -> 拒绝并保留两边 ---- */
                RemoveJunction(hdd0Link);
                WriteFile(Path.Combine(hdd0Link, "source-only.txt"), "src");
                WriteFile(Path.Combine(hdd0Target, "target-only.txt"), "dst");
                Check(!PlatformData.Apply(PlatformData.Ps3Id, out msg), "源/目标都有数据时 Apply 返回失败");
                Check(File.Exists(Path.Combine(hdd0Link, "source-only.txt")), "冲突时源数据保留");
                Check(File.Exists(Path.Combine(hdd0Target, "target-only.txt")), "冲突时目标数据保留");
                Check(msg.IndexOf("避免覆盖", StringComparison.Ordinal) >= 0, "冲突提示写明“避免覆盖”");

                /* ---- PSV 解包缓存 ---- */
                string psvRoot = Path.Combine(temp, "psv-custom");
                PlatformData.Set(PlatformData.PsvId, psvRoot);
                Check(PlatformData.Apply(PlatformData.PsvId, out msg), "PSV Apply 成功");
                Check(Same(PsvArchive.CacheRoot, Path.Combine(psvRoot, "cache")), "PsvArchive.CacheRoot 指向数据目录\\cache");
                Check(Same(PlatformData.ResolveLinkTarget(PlatformData.LinkPath(PlatformData.PsvId, 0)),
                    Path.Combine(psvRoot, "ux0")), "ux0 junction 指向数据目录\\ux0");

                /* ---- 3DS / WiiU 转换输出 ---- */
                Check(Same(PlatformData.OutputDir(PlatformData.ThreeDsId), Path.Combine(gameRoot, "3DS", "CCI")),
                    "3DS 转换输出默认 = game\\3DS\\CCI");
                Check(Same(PlatformData.OutputDir(PlatformData.WiiUId), Path.Combine(gameRoot, "WiiU", "WUA")),
                    "WiiU 转换输出默认 = game\\WiiU\\WUA");

                /* ---- 3DS / WiiU / PS1 junction ---- */
                Check(PlatformData.Apply(PlatformData.ThreeDsId, out msg), "3DS Apply 成功");
                Check(Same(PlatformData.ResolveLinkTarget(PlatformData.LinkPath(PlatformData.ThreeDsId, 0)),
                    Path.Combine(gameRoot, "3DS", "user")), "3DS user junction 指向 game\\3DS\\user");
                Check(PlatformData.Apply(PlatformData.WiiUId, out msg), "WiiU Apply 成功");
                Check(Same(PlatformData.ResolveLinkTarget(PlatformData.LinkPath(PlatformData.WiiUId, 0)),
                    Path.Combine(gameRoot, "WiiU", "data")), "WiiU saves junction 指向 game\\WiiU\\data");
                Check(PlatformData.Apply(PlatformData.Ps1Id, out msg), "PS1 Apply 成功");
                Check(Same(PlatformData.ResolveLinkTarget(PlatformData.LinkPath(PlatformData.Ps1Id, 0)),
                    Path.Combine(gameRoot, "PS1", "cache")), "PS1 2352 缓存 junction 指向 game\\PS1\\cache");

                /* ---- settings.txt 键 ---- */
                StringBuilder sb = new StringBuilder();
                PlatformData.AppendSettings(sb);
                string settings = sb.ToString();
                Check(settings.IndexOf("psvdata=" + psvRoot, StringComparison.OrdinalIgnoreCase) >= 0, "settings 写回 psvdata");
                Check(settings.IndexOf("ps3data=", StringComparison.OrdinalIgnoreCase) >= 0, "settings 写回 ps3data");
                Check(settings.IndexOf("3dsdata=", StringComparison.OrdinalIgnoreCase) >= 0, "settings 写回 3dsdata");
                Check(settings.IndexOf("wiiudata=", StringComparison.OrdinalIgnoreCase) >= 0, "settings 写回 wiiudata");
                Check(settings.IndexOf("ps1data=", StringComparison.OrdinalIgnoreCase) >= 0, "settings 写回 ps1data");

                /* 清理：先拆掉所有 junction，再删沙箱 */
                RemoveJunction(Path.Combine(gameRoot, "PS3", "dev_hdd0", "nested"));
                foreach (PlatformDataDef def in PlatformData.Defs)
                {
                    for (int i = 0; i < def.LinkSources.Length; i++)
                    {
                        RemoveJunction(PlatformData.LinkPath(def.Id, i));
                    }
                }
            }
            catch (Exception ex)
            {
                Fails.Add("异常：" + ex);
                Console.WriteLine("[FAIL] 异常：" + ex);
            }
            finally
            {
                PlatformData.BaseDirOverride = null;
                PlatformData.DefaultRootOverride = null;
                PlatformData.Reset();
                try { Directory.Delete(temp, true); } catch { }
            }

            Console.WriteLine();
            Console.WriteLine("checks=" + _checks + "  fails=" + Fails.Count);
            if (Fails.Count > 0)
            {
                foreach (string f in Fails) Console.WriteLine("  - " + f);
                Console.WriteLine("RESULT: FAIL");
                Environment.Exit(1);
            }
            Console.WriteLine("RESULT: PASS");
        }
    }
}
