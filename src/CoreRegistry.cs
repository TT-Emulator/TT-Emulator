using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// 机种全称 + 核心/BIOS 安装与校验。
    /// 设置页只显示这里判定为“有核心”的机种；机种由程序更新，不再给用户“添加核心”。
    /// </summary>
    internal static class CoreRegistry
    {
        internal sealed class BiosSlot
        {
            public string Id;
            public string FileName;
            public string Label;
            public long Size;
            public long[] AltSizes = new long[0];   // 常见 dump 变体（例如带 4 字节头）
            /// <summary>0 = 只校验大小与非空；1 = 额外要求不是全 0/全 FF。</summary>
            public int Kind;
        }

        internal sealed class CoreEntry
        {
            public string PlatformId;
            public string DisplayName;          // 核心项目名，如 mGBA
            public string[] CoreFiles;          // 优先级从高到低，不含 .dll
            public bool Integrated;             // 本程序已接入该机种
            public BiosSlot[] Bios = new BiosSlot[0];
        }

        private static readonly Dictionary<string, CoreEntry> Map = new Dictionary<string, CoreEntry>(StringComparer.OrdinalIgnoreCase);

        static CoreRegistry()
        {
            Add(new CoreEntry
            {
                PlatformId = "gbc", DisplayName = "mGBA", Integrated = true,
                CoreFiles = new[] { "mgba_libretro", "mgba" },
                Bios = new[]
                {
                    new BiosSlot { Id = "gb", FileName = "gb_bios.bin", Label = "GB BIOS（DMG）", Size = 256, Kind = 1 },
                    new BiosSlot { Id = "gbc", FileName = "gbc_bios.bin", Label = "GBC BIOS（CGB）", Size = 2304, Kind = 1 },
                    new BiosSlot { Id = "sgb", FileName = "sgb_bios.bin", Label = "SGB BIOS", Size = 256, Kind = 1 },
                },
            });
            Add(new CoreEntry
            {
                PlatformId = "gba", DisplayName = "mGBA", Integrated = true,
                CoreFiles = new[] { "mgba_libretro", "mgba" },
                Bios = new[]
                {
                    new BiosSlot { Id = "gba", FileName = "gba_bios.bin", Label = "GBA BIOS", Size = 16384, Kind = 2 },
                },
            });
            Add(new CoreEntry
            {
                PlatformId = "nds", DisplayName = "melonDS", Integrated = true,
                CoreFiles = new[] { "melonDS_libretro", "melonds_libretro", "melonDS" },
                Bios = new[]
                {
                    new BiosSlot { Id = "bios7", FileName = "bios7.bin", Label = "NDS ARM7 BIOS", Size = 16384, AltSizes = new long[] { 16388 }, Kind = 1 },
                    new BiosSlot { Id = "bios9", FileName = "bios9.bin", Label = "NDS ARM9 BIOS", Size = 4096, AltSizes = new long[] { 32768 }, Kind = 1 },
                    new BiosSlot { Id = "firmware", FileName = "firmware.bin", Label = "NDS 固件（firmware）", Size = 262144, Kind = 1 },
                },
            });
            Add(new CoreEntry
            {
                PlatformId = "3ds", DisplayName = "Azahar", Integrated = true,
                CoreFiles = new[] { "azahar_libretro", "citra_libretro", "citra" },
            });
            Add(new CoreEntry
            {
                PlatformId = "psp", DisplayName = "PPSSPP", Integrated = true,
                CoreFiles = new[] { "ppsspp_libretro", "ppsspp" },
            });
            Add(new CoreEntry
            {
                PlatformId = "nes", DisplayName = "Mesen", Integrated = true,
                CoreFiles = new[] { "mesen_libretro", "fceumm_libretro", "nestopia_libretro" },
                Bios = new[]
                {
                    new BiosSlot { Id = "fds", FileName = "disksys.rom", Label = "FDS BIOS（磁碟机游戏可选）", Size = 8192, Kind = 1 },
                },
            });
            Add(new CoreEntry
            {
                PlatformId = "snes", DisplayName = "Snes9x", Integrated = true,
                CoreFiles = new[] { "snes9x_libretro", "snes9x" },
            });
            Add(new CoreEntry
            {
                PlatformId = "md", DisplayName = "Genesis Plus GX", Integrated = true,
                CoreFiles = new[] { "genesis_plus_gx_libretro", "genesis_plus_gx" },
            });
            Add(new CoreEntry
            {
                PlatformId = "pce", DisplayName = "Beetle PCE", Integrated = true,
                CoreFiles = new[] { "mednafen_pce_libretro", "mednafen_pce", "beetle_pce_libretro" },
                Bios = new[]
                {
                    new BiosSlot { Id = "syscard3", FileName = "syscard3.pce", Label = "PCE CD Super CD-ROM² BIOS", Size = 262144, Kind = 1 },
                },
            });
            Add(new CoreEntry
            {
                PlatformId = "ps", DisplayName = "PCSX-ReARMed / Beetle / SwanStation", Integrated = true,
                CoreFiles = new[] { "pcsx_rearmed_libretro", "mednafen_psx_libretro", "mednafen_psx_hw_libretro", "swanstation_libretro" },
                Bios = new[]
                {
                    new BiosSlot { Id = "scph5500", FileName = "scph5500.bin", Label = "PS1 BIOS（日版）", Size = 524288, Kind = 1 },
                    new BiosSlot { Id = "scph5501", FileName = "scph5501.bin", Label = "PS1 BIOS（美版）", Size = 524288, Kind = 1 },
                    new BiosSlot { Id = "scph5502", FileName = "scph5502.bin", Label = "PS1 BIOS（欧版）", Size = 524288, Kind = 1 },
                },
            });
        }

        private static void Add(CoreEntry e) { Map[e.PlatformId] = e; }

        public static IEnumerable<string> Ids { get { return Map.Keys; } }

        public static CoreEntry Get(string id)
        {
            CoreEntry e;
            return Map.TryGetValue(id ?? "", out e) ? e : null;
        }

        public static string FullName(string id)
        {
            PlatformDef def = PlatformRegistry.Find(id);
            if (def != null && !string.IsNullOrEmpty(def.FullName)) return def.FullName;
            return def != null ? def.Label : id;
        }

        private static string CoresDir
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cores"); }
        }

        private static string SystemDir
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "system"); }
        }

        internal sealed class CoreChoice
        {
            public string PlatformId;
            public string FilePath;
            public string FileName;
            public string Label;
            public string Version;
            public bool Supported;

            public override string ToString()
            {
                if (!Supported) return FileName + "（暂不支持）";
                string name = string.IsNullOrEmpty(Label) ? FileName : Label;
                if (!string.IsNullOrEmpty(Version)) name += " " + Version;
                return name;
            }
        }

        /// <summary>扫描 cores\\ 下属于该机种的核心；未接入/未调试的也列出来，但标记暂不支持。</summary>
        public static List<CoreChoice> ScanCores(string platformId)
        {
            List<CoreChoice> list = new List<CoreChoice>();
            if (string.IsNullOrEmpty(platformId) || !Directory.Exists(CoresDir)) return list;
            string[] files;
            try { files = Directory.GetFiles(CoresDir, "*.dll"); }
            catch { return list; }
            foreach (string file in files)
            {
                string name, version;
                if (!LibretroCore.PeekSystemInfo(file, out name, out version)) continue;
                string id, label;
                Identify(file, out id, out label);
                if (!string.Equals(id, platformId, StringComparison.OrdinalIgnoreCase)) continue;
                string baseName = Path.GetFileNameWithoutExtension(file);
                bool supported = IsKnownCoreFile(platformId, baseName);
                list.Add(new CoreChoice
                {
                    PlatformId = platformId,
                    FilePath = file,
                    FileName = Path.GetFileName(file),
                    Label = string.IsNullOrEmpty(name) ? baseName : name,
                    Version = version,
                    Supported = supported,
                });
            }
            list.Sort(delegate(CoreChoice a, CoreChoice b)
            {
                if (a.Supported != b.Supported) return a.Supported ? -1 : 1;
                return string.Compare(a.Label, b.Label, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        /// <summary>是否为本程序登记并调试过的主核心/别名。</summary>
        public static bool IsKnownCoreFile(string platformId, string fileBaseName)
        {
            CoreEntry e = Get(platformId);
            if (e == null) return false;
            foreach (string n in e.CoreFiles)
            {
                if (string.Equals(n, fileBaseName, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        public static bool IsCoreForPlatform(string corePath, string platformId)
        {
            string id, label;
            return Identify(corePath, out id, out label) &&
                string.Equals(id, platformId, StringComparison.OrdinalIgnoreCase) &&
                IsKnownCoreFile(platformId, Path.GetFileNameWithoutExtension(corePath));
        }

        public static string CorePath(string id)
        {
            CoreEntry e = Get(id);
            if (e == null) return null;
            foreach (string baseName in e.CoreFiles)
            {
                string p = Path.Combine(CoresDir, baseName + ".dll");
                if (File.Exists(p)) return p;
            }
            return null;
        }

        public static bool HasCore(string id)
        {
            CoreEntry e = Get(id);
            return e != null && e.Integrated && CorePath(id) != null;
        }

        /// <summary>导航第二排文字：核心名 + 版本。</summary>
        public static string CoreSummary(string id)
        {
            CoreEntry e = Get(id);
            if (e == null) return "未接入";
            string path = CorePath(id);
            if (path == null) return "核心未安装";
            string name, version;
            if (LibretroCore.PeekSystemInfo(path, out name, out version))
            {
                if (string.IsNullOrEmpty(name)) name = e.DisplayName;
                return string.IsNullOrEmpty(version) ? name : name + " " + version;
            }
            return e.DisplayName + "（版本未知）";
        }

        /// <summary>
        /// 识别一个核心文件属于哪个机种。返回 false 表示“暂不支持该核心”。
        /// </summary>
        public static bool Identify(string corePath, out string platformId, out string coreLabel)
        {
            platformId = null;
            coreLabel = null;
            string name, version;
            if (!LibretroCore.PeekSystemInfo(corePath, out name, out version)) return false;
            string key = (name ?? "").ToLowerInvariant();
            string id = null;
            if (key.Contains("mgba")) id = "gba";
            else if (key.Contains("melonds")) id = "nds";
            else if (key.Contains("azahar") || key.Contains("citra")) id = "3ds";
            else if (key.Contains("snes9x") || key.Contains("bsnes")) id = "snes";
            else if (key.Contains("nestopia") || key.Contains("fceumm") || key.Contains("quicknes") || key.Contains("mesen")) id = "nes";
            else if (key.Contains("genesis") || key.Contains("picodrive")) id = "md";
            else if (key.Contains("mednafen") && key.Contains("pce")) id = "pce";
            else if (key.Contains("mednafen") && (key.Contains("wswan") || key.Contains("wonderswan"))) id = "ws";
            else if (key.Contains("yabause") || key.Contains("kronos")) id = "ss";
            else if (key.Contains("pcsx") || key.Contains("beetle psx") || key.Contains("duckstation") || key.Contains("swanstation")) id = "ps";
            else if (key.Contains("ppsspp")) id = "psp";
            else if (key.Contains("vita")) id = "psv";
            else if (key.Contains("neocd") || key.Contains("neogeo")) id = "neogeo";
            else if (key.Contains("bluemsx") || key.Contains("fmsx")) id = "msx";
            else if (key.Contains("px68k")) id = "x68000";
            else if (key.Contains("mednafen") && key.Contains("ngp")) id = "ngp";

            if (id == null) return false;
            CoreEntry e = Get(id);
            if (e == null || !e.Integrated)
            {
                platformId = id;
                coreLabel = string.IsNullOrEmpty(version) ? name : name + " " + version;
                return false;
            }
            platformId = id;
            coreLabel = string.IsNullOrEmpty(version) ? name : name + " " + version;
            return true;
        }

        /// <summary>把核心复制进 cores\ 下（覆盖同名文件前先备份）。</summary>
        public static bool InstallCore(string srcPath, string id, out string message)
        {
            message = null;
            CoreEntry e = Get(id);
            if (e == null) { message = "暂不支持该核心（没有对应机种）。"; return false; }
            Directory.CreateDirectory(CoresDir);
            string canonical = e.CoreFiles[0] + ".dll";
            string dest = Path.Combine(CoresDir, canonical);
            try
            {
                if (File.Exists(dest) && !string.Equals(Path.GetFullPath(srcPath), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(dest, dest + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), true);
                }
                if (!string.Equals(Path.GetFullPath(srcPath), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(srcPath, dest, true);
                }
                message = "已添加核心：" + Path.GetFileName(srcPath) + " → " + canonical;
                return true;
            }
            catch (Exception ex)
            {
                message = "添加核心失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>BIOS 槽位：先按文件名关键字匹配，再按大小匹配（GB/GBC 的 256 字节槽位靠文件名区分）。</summary>
        public static BiosSlot SlotForSize(string id, long size, string fileName)
        {
            CoreEntry e = Get(id);
            if (e == null) return null;
            string name = (fileName ?? "").ToLowerInvariant();
            foreach (BiosSlot s in e.Bios)
            {
                if (!SizeMatches(s, size)) continue;
                string key = s.Id.ToLowerInvariant();
                if (name.Contains(key)) return s;
                if (key == "gb" && name.Contains("dmg")) return s;
            }
            foreach (BiosSlot s in e.Bios)
            {
                if (SizeMatches(s, size)) return s;
            }
            return null;
        }

        private static bool SizeMatches(BiosSlot s, long size)
        {
            if (s.Size == size) return true;
            foreach (long alt in s.AltSizes) if (alt == size) return true;
            return false;
        }

        public static BiosSlot[] BiosSlots(string id)
        {
            CoreEntry e = Get(id);
            return e == null ? new BiosSlot[0] : e.Bios;
        }

        /// <summary>
        /// 审核 BIOS 文件：大小必须精确匹配某个槽位，且内容不能是全 0/全 FF。
        /// </summary>
        public static bool ValidateBios(string id, string path, out BiosSlot slot, out string message)
        {
            slot = null;
            message = null;
            FileInfo fi = new FileInfo(path);
            if (!fi.Exists) { message = "文件不存在。"; return false; }
            BiosSlot s = SlotForSize(id, fi.Length, fi.Name);
            if (s == null)
            {
                StringBuilder sizes = new StringBuilder();
                foreach (BiosSlot b in BiosSlots(id))
                {
                    if (sizes.Length > 0) sizes.Append(" / ");
                    sizes.Append(b.Label + "=" + b.Size + "B");
                }
                message = "大小 " + fi.Length + " 字节，不符合该机种 BIOS 要求（" + sizes + "）。";
                return false;
            }

            byte[] head = new byte[(int)Math.Min(fi.Length, 65536)];
            using (FileStream fs = File.OpenRead(path)) fs.Read(head, 0, head.Length);
            bool allZero = true, allFF = true;
            foreach (byte b in head)
            {
                if (b != 0) allZero = false;
                if (b != 0xFF) allFF = false;
                if (!allZero && !allFF) break;
            }
            if (allZero || allFF)
            {
                message = "文件内容是全 0/全 FF，不像是有效的 BIOS。";
                return false;
            }

            if ((s.Id == "bios7" || s.Id == "bios9") && head.Length >= 4 && head[3] != 0xEA)
            {
                message = "文件头不是 ARM 分支指令，可能不是 NDS " + s.Label + "。";
                return false;
            }
            if (s.Kind == 2 && id == "gba")
            {
                /* 正版 GBA BIOS 的第一条指令是 ARM 分支（小端首字节 0xEA 在 offset 3）。 */
                if (head.Length >= 4 && head[3] != 0xEA)
                {
                    message = "文件头不是 GBA BIOS 的 ARM 分支指令，可能不是 GBA BIOS。";
                    return false;
                }
            }

            slot = s;
            message = "校验通过：" + s.Label + "（" + fi.Length + " 字节）。";
            return true;
        }

        public static bool InstallBios(string id, string srcPath, out BiosSlot slot, out string message)
        {
            slot = null;
            message = null;
            BiosSlot s;
            string why;
            if (!ValidateBios(id, srcPath, out s, out why))
            {
                message = why;
                return false;
            }
            try
            {
                Directory.CreateDirectory(SystemDir);
                string dest = Path.Combine(SystemDir, s.FileName);
                if (File.Exists(dest))
                {
                    File.Copy(dest, dest + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), true);
                }
                File.Copy(srcPath, dest, true);
                slot = s;
                message = "已添加 " + s.Label + " → system\\" + s.FileName;
                return true;
            }
            catch (Exception ex)
            {
                message = "复制失败：" + ex.Message;
                return false;
            }
        }
    }
}
