using System;
using System.Collections.Generic;
using System.IO;

namespace RetroTool
{
    /// <summary>
    /// BIOS 镜像：把 <c>cores\&lt;机种&gt;\bios\</c> 根目录的 BIOS 复制到核心强制要求的子目录
    /// （DC → dc\、PS2 → pcsx2\bios\、X68000 → keropi\、Xbox → xemu\）。
    /// 子目录按**临时目录**对待：镜像前先按清单删除上一次的镜像文件；退出程序/换游戏时清空；
    /// 程序崩溃/断电时清单会留在磁盘上，下次启动先清一次。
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
        };

        private static readonly object Lock = new object();

        /// <summary>镜像清单（绝对路径，一行一个）。只记录本程序复制到子目录的文件。</summary>
        private static string ManifestPath
        {
            get { return Path.Combine(StorageLayout.CoresRoot, ".bios-mirror.txt"); }
        }

        /// <summary>把某机种的根 BIOS 复制到核心子目录（先清理上一次的镜像）。</summary>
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

        /// <summary>删除清单里记录的所有镜像文件（退出/换游戏/启动时调用）。</summary>
        public static void CleanAll()
        {
            lock (Lock)
            {
                CleanAllLocked();
            }
        }

        private static void CleanAllLocked()
        {
            try
            {
                if (!File.Exists(ManifestPath)) return;
                string[] lines = File.ReadAllLines(ManifestPath);
                var remain = new List<string>();
                foreach (string raw in lines)
                {
                    string p = (raw ?? "").Trim();
                    if (p.Length == 0 || p.StartsWith("#")) continue;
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
                    try { File.Delete(ManifestPath); } catch { }
                }
                else
                {
                    try { File.WriteAllLines(ManifestPath, remain); } catch { }
                }
            }
            catch { }
        }

        private static void WriteManifest(List<KeyValuePair<string, string>> pairs)
        {
            try
            {
                var lines = new List<string>();
                lines.Add("# RetroTool BIOS mirror - generated, safe to delete");
                foreach (KeyValuePair<string, string> pair in pairs) lines.Add(pair.Value);
                File.WriteAllLines(ManifestPath, lines);
            }
            catch
            {
                /* 清单写不出来：仍然复制，但这次的文件下次可能清不掉（会被覆盖）。 */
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
