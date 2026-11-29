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

        private sealed class CachedCoreInfo
        {
            public string Name;
            public string Version;
            public string Stamp;
        }

        private static readonly Dictionary<string, CachedCoreInfo> InfoCache =
            new Dictionary<string, CachedCoreInfo>(StringComparer.OrdinalIgnoreCase);
        private static Dictionary<string, List<CoreChoice>> _allChoices;
        private static string _allChoicesStamp;
        /* 核心信息的磁盘缓存：冷启动打开系统设置要 LoadLibrary 65 个 DLL（含 108MB 的 RPCS3）读
           library_name/version，实测 ctor 1450ms；落盘后跨进程复用，降到 ~0.57s（27 个选项卡本身的
           构造成本）。stamp = 文件长度|mtime，核心 DLL 一换就自动失效。 */
        private static readonly object InfoDiskLock = new object();
        private static bool _diskCacheLoaded;

        private static string InfoCachePath
        {
            get
            {
                return Path.Combine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config"), "core-info-cache.tsv");
            }
        }

        private static string CleanField(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        private static void EnsureDiskCacheLoaded()
        {
            lock (InfoDiskLock)
            {
                if (_diskCacheLoaded) return;
                _diskCacheLoaded = true;
                try
                {
                    string path = InfoCachePath;
                    if (!File.Exists(path)) return;
                    foreach (string raw in File.ReadAllLines(path, System.Text.Encoding.UTF8))
                    {
                        string[] parts = raw.Split('\t');
                        if (parts.Length < 4 || parts[1].Length == 0 || parts[0].Length == 0) continue;
                        lock (InfoCache)
                        {
                            /* 同一个路径后写的覆盖先写的（核心更新后旧 stamp 会被 TryGetInfo 判失效）。 */
                            InfoCache[parts[1]] = new CachedCoreInfo { Stamp = parts[0], Name = parts[2], Version = parts[3] };
                        }
                    }
                }
                catch { }
            }
        }

        private static void AppendDiskInfo(string full, string stamp, string name, string version)
        {
            try
            {
                lock (InfoDiskLock)
                {
                    string path = InfoCachePath;
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.AppendAllText(path, stamp + "\t" + full + "\t" + CleanField(name) + "\t" + CleanField(version) + "\r\n",
                        System.Text.Encoding.UTF8);
                }
            }
            catch { }
        }

        /// <summary>
        /// 首次运行（还没有 config\core-info-cache.tsv）时，在“任何核心都没加载”的干净进程里先扫描一遍并落盘。
        /// 冷扫描 65 个 DLL 约 0.9s，设置页 ctor 会因此从 ~1.5s 降到 ~0.5s；只在第一次启动多花这一秒。
        /// 必须在创建 MainForm / 载入游戏之前调用：游戏核心初始化之后再 LoadLibrary 别的框架型核心会崩。
        /// </summary>
        public static void WarmInfoCacheIfCold()
        {
            try
            {
                EnsureDiskCacheLoaded();
                if (File.Exists(InfoCachePath)) return;
                ScanAllCores(true);
            }
            catch { }
        }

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
                CoreFiles = new[] { "mednafen_pce_libretro", "mednafen_pce" },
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
            Add(new CoreEntry
            {
                PlatformId = "ss", DisplayName = "Beetle Saturn", Integrated = true,
                CoreFiles = new[] { "mednafen_saturn_libretro", "yabause_libretro", "kronos_libretro" },
                Bios = new[]
                {
                    new BiosSlot { Id = "sega101", FileName = "sega_101.bin", Label = "Saturn BIOS（日版 1.01）", Size = 524288, Kind = 1 },
                    new BiosSlot { Id = "mpr17933", FileName = "mpr-17933.bin", Label = "Saturn BIOS（美/欧版 1.01）", Size = 524288, Kind = 1 },
                },
            });
            Add(new CoreEntry
            {
                PlatformId = "n64", DisplayName = "Mupen64Plus-Next", Integrated = true,
                CoreFiles = new[] { "mupen64plus_next_libretro", "parallel_n64_libretro" },
            });
            Add(new CoreEntry
            {
                PlatformId = "gc", DisplayName = "Dolphin", Integrated = true,
                CoreFiles = new[] { "dolphin_libretro" },
            });
            Add(new CoreEntry
            {
                PlatformId = "ps2", DisplayName = "PCSX2", Integrated = true,
                CoreFiles = new[] { "pcsx2_libretro", "play_libretro" },
                Bios = new[]
                {
                    new BiosSlot { Id = "scph39001", FileName = "scph39001.bin", Label = "PS2 BIOS（美版 1.60）", Size = 4194304, Kind = 1 },
                    new BiosSlot { Id = "scph50003", FileName = "scph50003.bin", Label = "PS2 BIOS（欧版 2.00）", Size = 4194304, Kind = 1 },
                    new BiosSlot { Id = "scph10000", FileName = "scph10000.bin", Label = "PS2 BIOS（日版 1.00）", Size = 4194304, Kind = 1 },
                },
            });
            Add(new CoreEntry
            {
                PlatformId = "xbox", DisplayName = "xemu", Integrated = true,
                CoreFiles = new[] { "xemu_libretro" },
                Bios = new[]
                {
                    new BiosSlot { Id = "mcpx", FileName = "mcpx_1.0.bin", Label = "Xbox MCPX 引导 ROM", Size = 512, Kind = 1 },
                    new BiosSlot { Id = "flash", FileName = "Complex_4627v1.03.bin", Label = "Xbox Flash BIOS", Size = 262144, AltSizes = new long[] { 1048576 }, Kind = 1 },
                },
            });
            Add(new CoreEntry
            {
                PlatformId = "msx", DisplayName = "BlueMSX", Integrated = true,
                CoreFiles = new[] { "fmsx_libretro", "bluemsx_libretro", "openmsx_libretro" },
                Bios = new[]
                {
                    new BiosSlot { Id = "msx", FileName = "MSX.ROM", Label = "MSX BIOS", Size = 32768, Kind = 1 },
                    new BiosSlot { Id = "msx2", FileName = "MSX2.ROM", Label = "MSX2 BIOS", Size = 32768, Kind = 1 },
                    new BiosSlot { Id = "msx2p", FileName = "MSX2P.ROM", Label = "MSX2+ BIOS", Size = 32768, Kind = 1 },
                    new BiosSlot { Id = "disk", FileName = "DISK.ROM", Label = "MSX 磁盘 BIOS", Size = 16384, Kind = 1 },
                    new BiosSlot { Id = "fmpac", FileName = "FMPAC.ROM", Label = "FM-PAC", Size = 16384, Kind = 1 },
                },
            });
            Add(new CoreEntry
            {
                PlatformId = "x68000", DisplayName = "PX68K", Integrated = true,
                CoreFiles = new[] { "px68k_libretro" },
                Bios = new[]
                {
                    new BiosSlot { Id = "iplrom", FileName = "iplrom.dat", Label = "X68000 IPL ROM", Size = 131072, Kind = 1 },
                    new BiosSlot { Id = "cgrom", FileName = "cgrom.dat", Label = "X68000 CG ROM", Size = 786432, Kind = 1 },
                },
            });
            Add(new CoreEntry
            {
                PlatformId = "neogeo", DisplayName = "FBNeo", Integrated = true,
                CoreFiles = new[] { "fbneo_libretro", "fbalpha2012_neogeo_libretro" },
            });
            Add(new CoreEntry
            {
                PlatformId = "gg", DisplayName = "Genesis Plus GX", Integrated = true,
                CoreFiles = new[] { "genesis_plus_gx_libretro" },
            });
            Add(new CoreEntry
            {
                PlatformId = "sms", DisplayName = "Genesis Plus GX", Integrated = true,
                CoreFiles = new[] { "genesis_plus_gx_libretro" },
            });
            Add(new CoreEntry
            {
                PlatformId = "ngp", DisplayName = "Beetle NeoPop", Integrated = true,
                CoreFiles = new[] { "mednafen_ngp_libretro" },
            });
            Add(new CoreEntry
            {
                PlatformId = "wiiu", DisplayName = "Cemu", Integrated = true,
                CoreFiles = new[] { "cemu_libretro" },
            });
            Add(new CoreEntry
            {
                PlatformId = "ps3", DisplayName = "RPCS3", Integrated = true,
                CoreFiles = new[] { "rpcs3_libretro" },
            });
            Add(new CoreEntry
            {
                PlatformId = "x360", DisplayName = "Xenia (edge)", Integrated = true,
                CoreFiles = new[] { "xenia_edge_libretro" },
            });
            Add(new CoreEntry
            {
                PlatformId = "psv", DisplayName = "Vita3K", Integrated = true,
                CoreFiles = new[] { "vita3k_libretro" },
            });
            Add(new CoreEntry
            {
                PlatformId = "dc", DisplayName = "Flycast", Integrated = true,
                CoreFiles = new[] { "flycast_libretro" },
                Bios = new[]
                {
                    new BiosSlot { Id = "dcboot", FileName = "dc_boot.bin", Label = "Dreamcast BIOS", Size = 2097152, Kind = 1 },
                    new BiosSlot { Id = "dcflash", FileName = "dc_flash.bin", Label = "Dreamcast Flash", Size = 131072, Kind = 1 },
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

        /// <summary>
        /// 扫描 cores\\ 下属于该机种的核心；未接入/未调试的也列出来，但标记暂不支持。
        /// allowLoad=false 时只读缓存（设置页普通打开），不会 LoadLibrary 新核心。
        /// </summary>
        public static List<CoreChoice> ScanCores(string platformId)
        {
            return ScanCores(platformId, true);
        }

        public static List<CoreChoice> ScanCores(string platformId, bool allowLoad)
        {
            Dictionary<string, List<CoreChoice>> all = ScanAllCores(allowLoad);
            List<CoreChoice> list;
            if (!string.IsNullOrEmpty(platformId) && all.TryGetValue(platformId, out list))
            {
                return new List<CoreChoice>(list);
            }
            return new List<CoreChoice>();
        }

        /// <summary>
        /// 一次扫描 cores\\ 下所有 DLL，按机种分组。
        /// 以前每个机种页都 ScanCores 一遍，每个 DLL 被 LoadLibrary 两次（Peek + Identify），
        /// 11 个机种页累计 5 秒；现在元数据和分组都按文件时间戳缓存。
        /// allowLoad=false：缓存里没有的 DLL 直接跳过（不加载），等用户点“刷新核心/BIOS”。
        /// </summary>
        private static Dictionary<string, List<CoreChoice>> ScanAllCores(bool allowLoad)
        {
            string[] files;
            try { files = Directory.Exists(CoresDir) ? Directory.GetFiles(CoresDir, "*.dll", SearchOption.AllDirectories) : new string[0]; }
            catch { files = new string[0]; }
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            StringBuilder stamp = new StringBuilder();
            foreach (string file in files)
            {
                try
                {
                    FileInfo fi = new FileInfo(file);
                    stamp.Append(fi.FullName).Append('|').Append(fi.Length).Append('|')
                        .Append(fi.LastWriteTimeUtc.Ticks).Append(';');
                }
                catch { }
            }
            string signature = stamp.ToString();
            if (allowLoad)
            {
                lock (InfoCache)
                {
                    if (_allChoices != null && string.Equals(_allChoicesStamp, signature, StringComparison.Ordinal))
                    {
                        return _allChoices;
                    }
                }
            }

            Dictionary<string, List<CoreChoice>> result =
                new Dictionary<string, List<CoreChoice>>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in files)
            {
                string name, version;
                bool ok = allowLoad ? TryGetInfo(file, out name, out version)
                                    : TryGetCachedInfo(file, out name, out version);
                if (!ok) continue;
                string id = IdentifyId(name);
                if (id == null) continue;
                CoreEntry entry = Get(id);
                if (entry == null || !entry.Integrated) continue;
                string baseName = Path.GetFileNameWithoutExtension(file);
                if (!result.ContainsKey(id)) result[id] = new List<CoreChoice>();
                result[id].Add(new CoreChoice
                {
                    PlatformId = id,
                    FilePath = file,
                    FileName = Path.GetFileName(file),
                    Label = string.IsNullOrEmpty(name) ? baseName : name,
                    Version = version,
                    Supported = IsKnownCoreFile(id, baseName),
                });
            }
            foreach (List<CoreChoice> list in result.Values)
            {
                list.Sort(delegate(CoreChoice a, CoreChoice b)
                {
                    if (a.Supported != b.Supported) return a.Supported ? -1 : 1;
                    return string.Compare(a.Label, b.Label, StringComparison.OrdinalIgnoreCase);
                });
            }
            if (allowLoad)
            {
                lock (InfoCache)
                {
                    _allChoices = result;
                    _allChoicesStamp = signature;
                }
            }
            return result;
        }

        /// <summary>只查缓存（内存 + 磁盘），不 LoadLibrary。设置页正常打开走这条路。</summary>
        private static bool TryGetCachedInfo(string corePath, out string name, out string version)
        {
            name = null;
            version = null;
            if (string.IsNullOrEmpty(corePath)) return false;
            EnsureDiskCacheLoaded();
            string full;
            string stamp;
            try
            {
                FileInfo fi = new FileInfo(corePath);
                if (!fi.Exists) return false;
                full = fi.FullName;
                stamp = fi.Length + "|" + fi.LastWriteTimeUtc.Ticks;
            }
            catch { return false; }
            lock (InfoCache)
            {
                CachedCoreInfo cached;
                if (InfoCache.TryGetValue(full, out cached) && cached.Stamp == stamp)
                {
                    name = cached.Name;
                    version = cached.Version;
                    return true;
                }
            }
            return false;
        }

        /// <summary>缓存 retro_get_system_info；按路径 + 文件大小/时间戳失效（内存 + 磁盘两级）。</summary>
        private static bool TryGetInfo(string corePath, out string name, out string version)
        {
            name = null;
            version = null;
            if (string.IsNullOrEmpty(corePath)) return false;
            EnsureDiskCacheLoaded();
            string full;
            string stamp;
            try
            {
                FileInfo fi = new FileInfo(corePath);
                if (!fi.Exists) return false;
                full = fi.FullName;
                stamp = fi.Length + "|" + fi.LastWriteTimeUtc.Ticks;
            }
            catch { return false; }
            lock (InfoCache)
            {
                CachedCoreInfo cached;
                if (InfoCache.TryGetValue(full, out cached) && cached.Stamp == stamp)
                {
                    name = cached.Name;
                    version = cached.Version;
                    return true;
                }
            }
            if (!LibretroCore.PeekSystemInfo(corePath, out name, out version)) return false;
            lock (InfoCache)
            {
                InfoCache[full] = new CachedCoreInfo { Name = name, Version = version, Stamp = stamp };
            }
            AppendDiskInfo(full, stamp, name, version);
            return true;
        }

        private static string IdentifyId(string name)
        {
            string key = (name ?? "").ToLowerInvariant();
            if (key.Contains("mgba")) return "gba";
            if (key.Contains("melonds")) return "nds";
            if (key.Contains("azahar") || key.Contains("citra")) return "3ds";
            if (key.Contains("snes9x") || key.Contains("bsnes")) return "snes";
            if (key.Contains("nestopia") || key.Contains("fceumm") || key.Contains("quicknes") || key.Contains("mesen")) return "nes";
            if (key.Contains("genesis") || key.Contains("picodrive")) return "md";
            if (key.Contains("mednafen") && key.Contains("pce")) return "pce";
            if (key.Contains("mednafen") && (key.Contains("wswan") || key.Contains("wonderswan"))) return "ws";
            if (key.Contains("saturn") || key.Contains("yabause") || key.Contains("kronos")) return "ss";
            if (key.Contains("pcsx2") || key.Contains("parallel ps2") || key.Contains("play!") || key == "play") return "ps2";
            if (key.Contains("pcsx") || key.Contains("beetle psx") || key.Contains("duckstation") || key.Contains("swanstation")) return "ps";
            if (key.Contains("ppsspp")) return "psp";
            if (key.Contains("mupen") || key.Contains("parallel n64") || key.Contains("parallel-n64")) return "n64";
            if (key.Contains("dolphin")) return "gc";
            if (key.Contains("xemu") || key.Contains("xbox")) return "xbox";
            if (key.Contains("vita")) return "psv";
            if (key.Contains("neocd") || key.Contains("neogeo") || key.Contains("fbneo") || key.Contains("fbalpha")) return "neogeo";
            if (key.Contains("bluemsx") || key.Contains("fmsx") || key.Contains("openmsx")) return "msx";
            if (key.Contains("px68k")) return "x68000";
            if (key.Contains("mednafen") && key.Contains("ngp")) return "ngp";
            if (key.Contains("cemu")) return "wiiu";
            if (key.Contains("rpcs3")) return "ps3";
            if (key.Contains("xenia")) return "x360";
            if (key.Contains("flycast") || key.Contains("reicast")) return "dc";
            return null;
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

        /// <summary>
        /// 强制重扫：清内存/磁盘缓存 → 重新 LoadLibrary 所有核心 → 写回缓存。
        /// 只由设置页的“刷新核心/BIOS”按钮调用。游戏运行中 RPCS3 等仍走子进程，不会崩。
        /// </summary>
        public static int RescanAll()
        {
            lock (InfoCache)
            {
                InfoCache.Clear();
                _allChoices = null;
                _allChoicesStamp = null;
            }
            lock (InfoDiskLock)
            {
                try { if (File.Exists(InfoCachePath)) File.Delete(InfoCachePath); } catch { }
                _diskCacheLoaded = false;
            }
            Dictionary<string, List<CoreChoice>> all = ScanAllCores(true);
            int n = 0;
            foreach (List<CoreChoice> list in all.Values) n += list.Count;
            return n;
        }

        /// <summary>只查缓存的导航副标题（“Flycast 12a7f18”）；不加载核心，设置页普通打开用它。</summary>
        public static string CoreSummaryCached(string id)
        {
            CoreEntry e = Get(id);
            if (e == null) return "未接入";
            string path = CorePath(id);
            if (path == null) return "核心未安装";
            string name, version;
            if (TryGetCachedInfo(path, out name, out version))
            {
                if (string.IsNullOrEmpty(name)) name = e.DisplayName;
                return string.IsNullOrEmpty(version) ? name : name + " " + version;
            }
            return e.DisplayName + "（版本未缓存）";
        }

        public static string CorePath(string id)
        {
            CoreEntry e = Get(id);
            if (e == null) return null;
            foreach (string baseName in e.CoreFiles)
            {
                string p = Path.Combine(StorageLayout.CoreDir(id), baseName + ".dll");
                if (File.Exists(p)) return p;
            }
            /* 旧布局回退：扁平 cores\，以及任意机种子目录（mgba 同时服务 GB/GBA，只放一份也能找到）。 */
            foreach (string baseName in e.CoreFiles)
            {
                string p = Path.Combine(CoresDir, baseName + ".dll");
                if (File.Exists(p)) return p;
            }
            foreach (string baseName in e.CoreFiles)
            {
                try
                {
                    string[] found = Directory.GetFiles(CoresDir, baseName + ".dll", SearchOption.AllDirectories);
                    if (found.Length > 0) return found[0];
                }
                catch { }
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
            if (TryGetInfo(path, out name, out version))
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
            if (!TryGetInfo(corePath, out name, out version)) return false;
            string id = IdentifyId(name);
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
            string coreDir = StorageLayout.CoreDir(id);
            Directory.CreateDirectory(coreDir);
            string canonical = e.CoreFiles[0] + ".dll";
            string dest = Path.Combine(coreDir, canonical);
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
                message = "已添加核心：" + Path.GetFileName(srcPath) + " → cores\\" + StorageLayout.CoreFolder(id) + "\\core\\" + canonical;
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

        /// <summary>BIOS 文件路径：新目录优先，找不到回退 system\（迁移前兼容）。</summary>
        public static string BiosPath(string id, string fileName)
        {
            string p = Path.Combine(StorageLayout.BiosDir(id), fileName);
            if (File.Exists(p)) return p;
            string legacy = Path.Combine(StorageLayout.LegacySystemRoot, fileName);
            return File.Exists(legacy) ? legacy : p;
        }

        /// <summary>确保新 BIOS 目录存在；把 system\ 里同名槽位文件复制进来（不删旧文件）。</summary>
        public static string EnsureBiosDir(string id)
        {
            string dir = StorageLayout.BiosDir(id);
            Directory.CreateDirectory(dir);
            foreach (BiosSlot s in BiosSlots(id))
            {
                string dest = Path.Combine(dir, s.FileName);
                string src = Path.Combine(StorageLayout.LegacySystemRoot, s.FileName);
                try
                {
                    if (!File.Exists(dest) && File.Exists(src)) File.Copy(src, dest, false);
                }
                catch { }
            }
            return dir;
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
                string biosDir = StorageLayout.BiosDir(id);
                Directory.CreateDirectory(biosDir);
                string dest = Path.Combine(biosDir, s.FileName);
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
