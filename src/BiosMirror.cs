using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace RetroTool
{
    /// <summary>
    /// BIOS 镜像：把 <c>cores\&lt;机种&gt;\bios\</c> 根目录的 BIOS 复制到核心强制要求的子目录
    /// （DC → dc\、PS2 → pcsx2\bios\、X68000 → keropi\、Xbox → xemu\）。
    /// 子目录按**临时目录**对待：镜像前先按清单删除上一次的镜像；退出程序/换游戏时清空；
    /// 程序崩溃/断电时清单留在磁盘上，下次启动先清。
    ///
    /// 多开：每个进程一份清单 <c>cores\.bios-mirror-&lt;pid&gt;.txt</c>，头部记录 PID + 进程启动时间
    /// （防 PID 复用误判）。启动时只清“进程已经不在”的清单；退出时只清自己的；
    /// 删除前还会检查文件是否被**其他活着的实例**引用，避免把另一个窗口正在用的镜像删掉。
    /// 清单只记录“本程序复制过去的文件”，所以用户在子目录里自己放的文件不会被删。
    /// </summary>
    internal static class BiosMirror
    {
        private sealed class Spec
        {
            public string PlatformId;
            public string SubDir;
            public string[] Names;
        }

        private static readonly Spec[] Specs = new Spec[]
        {
            new Spec { PlatformId = "dc", SubDir = "dc",
                Names = new[] { "dc_boot.bin", "dc_flash.bin", "dc_flash_wb.bin" } },
            new Spec { PlatformId = "ps2", SubDir = Path.Combine("pcsx2", "bios"),
                Names = new[] { "scph39001.bin", "scph50003.bin", "scph10000.bin" } },
            new Spec { PlatformId = "x68000", SubDir = "keropi",
                Names = new[] { "iplrom.dat", "iplrom30.dat", "iplromco.dat", "iplromxv.dat",
                    "iplromxvi.dat", "cgrom.dat", "rom30.dat", "scsiexrom.dat", "scsiinrom.dat" } },
            new Spec { PlatformId = "xbox", SubDir = "xemu",
                Names = new[] { "mcpx_1.0.bin", "Complex_4627v1.03.bin" } },
            /* 2026-12-15：N-Gage 的 EKA2L1 libretro 核心强制把数据根放到 <system>\eka2l1，
               retro_init 只在 eka2l1\firmware 里扫描固件；根目录 SYM.ROM 镜像过去（临时）。
               注意：eka2l1\devices.yml、drives\、config.yml 是设备长期数据，不在 Names 里，不会被清理。 */
            new Spec { PlatformId = "ngage", SubDir = Path.Combine("eka2l1", "firmware"),
                Names = new[] { "SYM.ROM" } },
        };

        private static readonly object Lock = new object();
        private static string _ownManifest;
        private const string LegacyManifestName = ".bios-mirror.txt";
        private const string ManifestPrefix = ".bios-mirror-";

        private sealed class InstanceInfo
        {
            public int Pid;
            public long StartTicks;
        }

        private static string CoresRoot
        {
            get { return StorageLayout.CoresRoot; }
        }

        /// <summary>当前进程自己的清单（每进程一份，支持多开）。</summary>
        private static string OwnManifest
        {
            get
            {
                if (_ownManifest == null)
                {
                    Process p = Process.GetCurrentProcess();
                    _ownManifest = Path.Combine(CoresRoot, ManifestPrefix + p.Id + ".txt");
                }
                return _ownManifest;
            }
        }

        /// <summary>把某机种的根 BIOS 复制到核心子目录（先清理自己的上一次镜像）。</summary>
        public static void Mirror(string platformId)
        {
            lock (Lock)
            {
                CleanAllLocked();
                Spec spec = Find(platformId);
                if (spec == null) return;
                string root = StorageLayout.BiosDir(platformId);
                string sub = Path.Combine(root, spec.SubDir);
                try { Directory.CreateDirectory(sub); } catch { return; }

                var pairs = new List<KeyValuePair<string, string>>();
                foreach (string name in spec.Names)
                {
                    string src = FindFile(root, name);
                    if (src == null || !File.Exists(src))
                    {
                        /* 根目录没有、但用户按核心文档直接放在子目录里：迁到根目录一次，
                           这样设置页状态可见，后续也以根目录为准（不删用户这份）。 */
                        string existing = FindFile(sub, name);
                        if (existing != null && File.Exists(existing))
                        {
                            try
                            {
                                string dest = Path.Combine(root, name);
                                if (!File.Exists(dest)) File.Copy(existing, dest, true);
                                src = dest;
                            }
                            catch { }
                        }
                    }
                    if (src == null || !File.Exists(src)) continue;
                    pairs.Add(new KeyValuePair<string, string>(src, Path.Combine(sub, name)));
                }
                if (pairs.Count == 0) return;

                WriteManifest(pairs);
                foreach (KeyValuePair<string, string> pair in pairs)
                {
                    try { File.Copy(pair.Key, pair.Value, true); } catch { }
                }
            }
        }

        /// <summary>删除自己清单里的镜像文件（退出/换游戏）。</summary>
        public static void CleanAll()
        {
            lock (Lock)
            {
                CleanAllLocked();
            }
        }

        /// <summary>启动时清理“进程已经不在了”的清单（崩溃/断电/旧版本留下的）。</summary>
        public static void CleanStale()
        {
            lock (Lock)
            {
                string own = OwnManifest;
                List<string> manifests = ListManifests();
                /* 先收集所有“活着的其他实例”引用的文件，清理时跳过。 */
                var liveRefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string m in manifests)
                {
                    if (string.Equals(m, own, StringComparison.OrdinalIgnoreCase)) continue;
                    InstanceInfo info;
                    List<string> paths = ReadManifest(m, out info);
                    if (info == null || !IsLive(info)) continue;
                    foreach (string p in paths) liveRefs.Add(p);
                }
                foreach (string m in manifests)
                {
                    bool isOwn = string.Equals(m, own, StringComparison.OrdinalIgnoreCase);
                    InstanceInfo info;
                    List<string> paths = ReadManifest(m, out info);
                    bool liveOther = !isOwn && info != null && IsLive(info);
                    if (liveOther) continue;
                    foreach (string p in paths)
                    {
                        if (liveRefs.Contains(p)) continue;
                        try { if (File.Exists(p)) File.Delete(p); } catch { }
                    }
                    try { File.Delete(m); } catch { }
                }
            }
        }

        private static void CleanAllLocked()
        {
            try
            {
                string own = OwnManifest;
                if (!File.Exists(own)) return;
                InstanceInfo info;
                List<string> paths = ReadManifest(own, out info);
                var liveRefs = CollectOtherLiveRefs(own);
                var remain = new List<string>();
                foreach (string p in paths)
                {
                    if (liveRefs.Contains(p)) continue;   // 另一个活着的实例也在用这份镜像，留给它清
                    try
                    {
                        if (File.Exists(p)) File.Delete(p);
                    }
                    catch
                    {
                        /* 文件还被核心占着：留到下次清理。 */
                        remain.Add(p);
                    }
                }
                if (remain.Count == 0)
                {
                    try { File.Delete(own); } catch { }
                }
                else
                {
                    WriteManifestLines(own, remain);
                }
            }
            catch { }
        }

        private static HashSet<string> CollectOtherLiveRefs(string exclude)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string m in ListManifests())
            {
                if (string.Equals(m, exclude, StringComparison.OrdinalIgnoreCase)) continue;
                InstanceInfo info;
                List<string> paths = ReadManifest(m, out info);
                if (info == null || !IsLive(info)) continue;
                foreach (string p in paths) set.Add(p);
            }
            return set;
        }

        private static List<string> ListManifests()
        {
            var list = new List<string>();
            try
            {
                if (!Directory.Exists(CoresRoot)) return list;
                foreach (string f in Directory.GetFiles(CoresRoot, ManifestPrefix + "*.txt")) list.Add(f);
                /* 旧版本的单文件清单：视为上次运行留下的，按过期处理。 */
                string legacy = Path.Combine(CoresRoot, LegacyManifestName);
                if (File.Exists(legacy)) list.Add(legacy);
            }
            catch { }
            return list;
        }

        private static void WriteManifest(List<KeyValuePair<string, string>> pairs)
        {
            var paths = new List<string>();
            foreach (KeyValuePair<string, string> pair in pairs) paths.Add(pair.Value);
            WriteManifestLines(OwnManifest, paths);
        }

        private static void WriteManifestLines(string path, List<string> paths)
        {
            try
            {
                Process p = Process.GetCurrentProcess();
                var lines = new List<string>();
                lines.Add("# RetroTool BIOS mirror manifest");
                lines.Add("# pid=" + p.Id);
                lines.Add("# start=" + p.StartTime.ToUniversalTime().Ticks);
                lines.AddRange(paths);
                File.WriteAllLines(path, lines);
            }
            catch
            {
                /* 清单写不出来：仍然复制，但这次的文件下次可能清不掉（会被覆盖）。 */
            }
        }

        /// <summary>读清单；info 为 null 表示旧格式/没有头部（无法判断存活）。</summary>
        private static List<string> ReadManifest(string path, out InstanceInfo info)
        {
            info = null;
            var list = new List<string>();
            try
            {
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = (raw ?? "").Trim();
                    if (line.Length == 0) continue;
                    if (line.StartsWith("#"))
                    {
                        if (line.StartsWith("# pid="))
                        {
                            int pid;
                            if (int.TryParse(line.Substring(6).Trim(), out pid))
                            {
                                if (info == null) info = new InstanceInfo();
                                info.Pid = pid;
                            }
                        }
                        else if (line.StartsWith("# start="))
                        {
                            long t;
                            if (long.TryParse(line.Substring(8).Trim(), out t))
                            {
                                if (info == null) info = new InstanceInfo();
                                info.StartTicks = t;
                            }
                        }
                        continue;
                    }
                    list.Add(line);
                }
            }
            catch { }
            if (info != null && (info.Pid <= 0 || info.StartTicks <= 0)) info = null;
            return list;
        }

        private static bool IsLive(InstanceInfo info)
        {
            if (info == null || info.Pid <= 0) return false;
            try
            {
                Process p = Process.GetProcessById(info.Pid);
                if (p.HasExited) return false;
                long start = p.StartTime.ToUniversalTime().Ticks;
                /* 同 PID 但启动时间差太多 = PID 被复用，旧清单已失效。 */
                return Math.Abs(start - info.StartTicks) <= TimeSpan.FromSeconds(5).Ticks;
            }
            catch
            {
                return false;
            }
        }

        private static Spec Find(string platformId)
        {
            foreach (Spec s in Specs)
            {
                if (string.Equals(s.PlatformId, platformId, StringComparison.OrdinalIgnoreCase)) return s;
            }
            return null;
        }

        /// <summary>大小写不敏感地找文件（Windows 上 File.Exists 已不敏感，这里兼容列出目录的情况）。</summary>
        private static string FindFile(string dir, string name)
        {
            string direct = Path.Combine(dir, name);
            if (File.Exists(direct)) return direct;
            try
            {
                if (!Directory.Exists(dir)) return null;
                foreach (string f in Directory.GetFiles(dir))
                {
                    if (string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase)) return f;
                }
            }
            catch { }
            return null;
        }
    }
}
