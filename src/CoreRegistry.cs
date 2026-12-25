using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// 机种全称 + 核心/BIOS 安装与校验。
    /// 设置页显示这里判定为“有核心”的机种；用户可通过“添加核心…”导入任意文件名的核心 DLL（按内容识别）。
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
            /// <summary>
            /// 复用另一个机种的 cores\&lt;全称&gt;\ 目录（核心 DLL 只存一份）。
            /// 街机 = "neogeo"：FBNeo 同一个 DLL 既跑 NeoGeo CD 也跑所有街机基板。
            /// </summary>
            public string SharedFolder;
        }

        private static readonly Dictionary<string, CoreEntry> Map = new Dictionary<string, CoreEntry>(StringComparer.OrdinalIgnoreCase);

        private sealed class CachedCoreInfo
        {
            public string Name;
            public string Version;
            public string Stamp;
        }

        /// <summary>系统设置只读显示的“创造者 / 修改者”登记（cores\core-info.tsv）。</summary>
        internal sealed class CoreCreditInfo
        {
            public string PlatformId;
            public string CoreFile;
            public string Creator;
            public string CreatorSource;
            public string Modifier;
            public string ModifierSource;
            public string Note;

            public bool ModifiedByUs
            {
                get { return !string.IsNullOrEmpty(Modifier) && Modifier.IndexOf("RetroTool", StringComparison.OrdinalIgnoreCase) >= 0; }
            }
        }

        /// <summary>某个机种固定核心的只读信息：核心/版本/创造者/修改者。</summary>
        internal sealed class CoreDisplayInfo
        {
            public string PlatformId;
            public bool Installed;
            public bool VersionKnown;
            public string Name;
            public string Version;
            public string Creator;
            public string Modifier;
            public string ModifierNote;
            public string ModifierSource;
            public bool TtverMismatch;
        }

        private static readonly object CreditsLock = new object();
        private static readonly Dictionary<string, CoreCreditInfo> Credits =
            new Dictionary<string, CoreCreditInfo>(StringComparer.OrdinalIgnoreCase);
        private static bool _creditsLoaded;

        private static void EnsureCreditsLoaded()
        {
            if (_creditsLoaded) return;
            lock (CreditsLock)
            {
                if (_creditsLoaded) return;
                _creditsLoaded = true;
                try
                {
                    string path = Path.Combine(CoresDir, "core-info.tsv");
                    if (!File.Exists(path)) return;
                    foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        string line = raw.TrimStart('\uFEFF').TrimEnd('\r');
                        if (line.Length == 0 || line.StartsWith("#")) continue;
                        string[] p = line.Split('\t');
                        if (p.Length < 7) continue;
                        if (string.Equals(p[0].Trim(), "platform_id", StringComparison.OrdinalIgnoreCase)) continue;
                        string id = p[0].Trim();
                        if (id.Length == 0) continue;
                        Credits[id] = new CoreCreditInfo
                        {
                            PlatformId = id,
                            CoreFile = p[1].Trim(),
                            Creator = p[2].Trim(),
                            CreatorSource = p[3].Trim(),
                            Modifier = p[4].Trim(),
                            ModifierSource = p[5].Trim(),
                            Note = p[6].Trim(),
                        };
                    }
                }
                catch
                {
                }
            }
        }

        public static CoreCreditInfo CreditFor(string id)
        {
            EnsureCreditsLoaded();
            lock (CreditsLock)
            {
                CoreCreditInfo c;
                return Credits.TryGetValue(id ?? "", out c) ? c : null;
            }
        }

        /// <summary>
        /// 系统设置只读信息块用：版本取实际 DLL 的 library_version（优先读缓存，缓存没有才 LoadLibrary），
        /// 创造者/修改者取 core-info.tsv；不凭 DLL 猜作者。
        /// </summary>
        public static CoreDisplayInfo GetDisplayInfo(string id)
        {
            CoreEntry e = Get(id);
            CoreDisplayInfo d = new CoreDisplayInfo
            {
                PlatformId = id,
                Name = e == null ? "未接入" : e.DisplayName,
                Version = "",
                Creator = "未登记",
                Modifier = "未登记",
                ModifierNote = "",
                ModifierSource = "",
            };
            if (e == null) return d;
            string path = CorePath(id);
            d.Installed = path != null;
            if (path != null)
            {
                string name, version;
                bool ok = TryGetCachedInfo(path, out name, out version);
                if (!ok) ok = TryGetInfo(path, out name, out version);
                if (ok)
                {
                    d.VersionKnown = true;
                    if (!string.IsNullOrEmpty(name)) d.Name = name;
                    if (!string.IsNullOrEmpty(version)) d.Version = version;
                }
            }
            CoreCreditInfo c = CreditFor(id);
            if (c != null)
            {
                d.Creator = string.IsNullOrEmpty(c.Creator) ? "未登记" : c.Creator;
                d.Modifier = string.IsNullOrEmpty(c.Modifier) ? "未登记" : c.Modifier;
                d.ModifierNote = c.Note ?? "";
                d.ModifierSource = c.ModifierSource ?? "";
                bool hasTtver = d.Version.IndexOf("ttver", StringComparison.OrdinalIgnoreCase) >= 0;
                d.TtverMismatch = d.VersionKnown && hasTtver != c.ModifiedByUs;
            }
            return d;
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
                CoreFiles = new[] { "mgba_libretro" },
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
                CoreFiles = new[] { "mgba_libretro" },
                Bios = new[]
                {
                    new BiosSlot { Id = "gba", FileName = "gba_bios.bin", Label = "GBA BIOS", Size = 16384, Kind = 2 },
                },
            });
            Add(new CoreEntry
            {
                PlatformId = "nds", DisplayName = "melonDS DS", Integrated = true,
                CoreFiles = new[] { "melondsds_libretro" },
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
                CoreFiles = new[] { "azahar_libretro" },
            });
            Add(new CoreEntry
            {
                PlatformId = "psp", DisplayName = "PPSSPP", Integrated = true,
                CoreFiles = new[] { "ppsspp_libretro" },
            });
            Add(new CoreEntry
            {
                PlatformId = "nes", DisplayName = "Mesen", Integrated = true,
                CoreFiles = new[] { "mesen_libretro" },
                Bios = new[]
                {
                    new BiosSlot { Id = "fds", FileName = "disksys.rom", Label = "FDS BIOS（磁碟机游戏可选）", Size = 8192, Kind = 1 },
                },
            });
            Add(new CoreEntry
            {
                PlatformId = "snes", DisplayName = "Snes9x", Integrated = true,
                CoreFiles = new[] { "snes9x_libretro" },
            });
            Add(new CoreEntry
            {
                PlatformId = "md", DisplayName = "Genesis Plus GX", Integrated = true,
                CoreFiles = new[] { "genesis_plus_gx_libretro" },
            });
            Add(new CoreEntry
            {
                PlatformId = "pce", DisplayName = "Beetle PCE", Integrated = true,
                CoreFiles = new[] { "mednafen_pce_libretro" },
                Bios = new[]
                {
                    new BiosSlot { Id = "syscard3", FileName = "syscard3.pce", Label = "PCE CD Super CD-ROM² BIOS", Size = 262144, Kind = 1 },
                },
            });
            Add(new CoreEntry
            {
                PlatformId = "ps", DisplayName = "Beetle PSX", Integrated = true,
                CoreFiles = new[] { "mednafen_psx_libretro" },
                Bios = new[]
                {
                    new BiosSlot { Id = "scph5500", FileName = "scph5500.bin", Label = "PS1 BIOS（日版）", Size = 524288, Kind = 1 },
                    new BiosSlot { Id = "scph5501", FileName = "scph5501.bin", Label = "PS1 BIOS（美版）", Size = 524288, Kind = 1 },
                    new BiosSlot { Id = "scph5502", FileName = "scph5502.bin", Label = "PS1 BIOS（欧版）", Size = 524288, Kind = 1 },
                    new BiosSlot { Id = "psxonpsp660", FileName = "psxonpsp660.bin", Label = "PS1 BIOS（PSP 版 psxonpsp660，可选）", Size = 524288, Kind = 1 },
                },
            });
            Add(new CoreEntry
            {
                PlatformId = "ss", DisplayName = "Beetle Saturn", Integrated = true,
                CoreFiles = new[] { "mednafen_saturn_libretro" },
                Bios = new[]
                {
                    new BiosSlot { Id = "sega101", FileName = "sega_101.bin", Label = "Saturn BIOS（日版 1.01）", Size = 524288, Kind = 1 },
                    new BiosSlot { Id = "mpr17933", FileName = "mpr-17933.bin", Label = "Saturn BIOS（美/欧版 1.01）", Size = 524288, Kind = 1 },
                },
            });
            Add(new CoreEntry
            {
                PlatformId = "n64", DisplayName = "Mupen64Plus-Next", Integrated = true,
                CoreFiles = new[] { "mupen64plus_next_libretro" },
            });
            Add(new CoreEntry
            {
                PlatformId = "gc", DisplayName = "Dolphin", Integrated = true,
                CoreFiles = new[] { "dolphin_libretro" },
            });
            Add(new CoreEntry
            {
                PlatformId = "ps2", DisplayName = "PCSX2", Integrated = true,
                CoreFiles = new[] { "pcsx2_libretro" },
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
                PlatformId = "msx", DisplayName = "fMSX", Integrated = true,
                CoreFiles = new[] { "fmsx_libretro" },
                Bios = new[]
                {
                    new BiosSlot { Id = "msx", FileName = "MSX.ROM", Label = "MSX BIOS", Size = 32768, Kind = 1 },
                    new BiosSlot { Id = "msx2", FileName = "MSX2.ROM", Label = "MSX2 BIOS", Size = 32768, Kind = 1 },
                    new BiosSlot { Id = "msx2p", FileName = "MSX2P.ROM", Label = "MSX2+ BIOS", Size = 32768, Kind = 1 },
                    new BiosSlot { Id = "disk", FileName = "DISK.ROM", Label = "MSX 磁盘 BIOS", Size = 16384, Kind = 1 },
                    new BiosSlot { Id = "fmpac", FileName = "FMPAC.ROM", Label = "FM-PAC", Size = 16384, Kind = 1 },
                    new BiosSlot { Id = "msx2ext", FileName = "MSX2EXT.ROM", Label = "MSX2 扩展 BIOS（可选）", Size = 16384, Kind = 1 },
                    new BiosSlot { Id = "msx2pext", FileName = "MSX2PEXT.ROM", Label = "MSX2+ 扩展 BIOS（可选）", Size = 16384, Kind = 1 },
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
                    new BiosSlot { Id = "iplrom30", FileName = "iplrom30.dat", Label = "X68000 IPL ROM 1.0（可选）", Size = 131072, Kind = 1 },
                    new BiosSlot { Id = "iplromco", FileName = "iplromco.dat", Label = "X68000 IPL ROM Compact（可选）", Size = 131072, Kind = 1 },
                    new BiosSlot { Id = "iplromxv", FileName = "iplromxv.dat", Label = "X68000 IPL ROM XV（可选）", Size = 131072, Kind = 1 },
                    new BiosSlot { Id = "iplromxvi", FileName = "iplromxvi.dat", Label = "X68000 IPL ROM XVI（可选）", Size = 131072, Kind = 1 },
                    new BiosSlot { Id = "rom30", FileName = "rom30.dat", Label = "X68000 ROM 3.0（可选）", Size = 131072, Kind = 1 },
                    new BiosSlot { Id = "scsiexrom", FileName = "scsiexrom.dat", Label = "X68000 SCSI EX ROM（可选）", Size = 8192, Kind = 1 },
                    new BiosSlot { Id = "scsiinrom", FileName = "scsiinrom.dat", Label = "X68000 SCSI IN ROM（可选）", Size = 8192, Kind = 1 },
                },
            });
            Add(new CoreEntry
            {
                PlatformId = "neogeo", DisplayName = "FBNeo", Integrated = true,
                CoreFiles = new[] { "fbneo_libretro" },
            });
            Add(new CoreEntry
            {
                /* 街机品类：一个 FBNeo 覆盖 CPS/NeoGeo/IGS PGM/PGM2/Cave/Toaplan/Konami...
                   核心文件与 NEOGEO 共用 cores\SNK_NEO_GEO\core\，不复制第二份 67 MB。 */
                PlatformId = "arcade", DisplayName = "FBNeo", Integrated = true,
                CoreFiles = new[] { "fbneo_libretro" },
                SharedFolder = "neogeo",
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
                PlatformId = "ws", DisplayName = "Beetle WonderSwan", Integrated = true,
                CoreFiles = new[] { "mednafen_wswan_libretro" },
            });
            Add(new CoreEntry
            {
                PlatformId = "atari2600", DisplayName = "Stella", Integrated = true,
                CoreFiles = new[] { "stella_libretro" },
            });
            Add(new CoreEntry
            {
                PlatformId = "3do", DisplayName = "Opera", Integrated = true,
                CoreFiles = new[] { "opera_libretro" },
                Bios = new[]
                {
                    new BiosSlot { Id = "panafz1", FileName = "panafz1.bin", Label = "Panasonic FZ-1 BIOS", Size = 1048576, Kind = 1 },
                    new BiosSlot { Id = "panafz10", FileName = "panafz10.bin", Label = "Panasonic FZ-10 BIOS", Size = 1048576, Kind = 1 },
                    new BiosSlot { Id = "panafz10norsa", FileName = "panafz10-norsa.bin", Label = "Panasonic FZ-10 BIOS（RSA Patch）", Size = 1048576, Kind = 1 },
                    new BiosSlot { Id = "panafz10eanvil", FileName = "panafz10e-anvil.bin", Label = "Panasonic FZ-10 (E) ANVIL BIOS", Size = 1048576, Kind = 1 },
                    new BiosSlot { Id = "panafz10eanvilnorsa", FileName = "panafz10e-anvil-norsa.bin", Label = "Panasonic FZ-10 (E) ANVIL BIOS（RSA Patch）", Size = 1048576, Kind = 1 },
                    new BiosSlot { Id = "panafz1j", FileName = "panafz1j.bin", Label = "Panasonic FZ-1J BIOS（日版）", Size = 1048576, Kind = 1 },
                    new BiosSlot { Id = "goldstar", FileName = "goldstar.bin", Label = "Goldstar GDO-101M BIOS", Size = 1048576, Kind = 1 },
                    new BiosSlot { Id = "sanyotry", FileName = "sanyotry.bin", Label = "Sanyo IMP-21J TRY BIOS", Size = 1048576, Kind = 1 },
                    new BiosSlot { Id = "saot", FileName = "3do_arcade_saot.bin", Label = "3DO Arcade - SAOT BIOS", Size = 524288, Kind = 1 },
                    new BiosSlot { Id = "panafz1kanji", FileName = "panafz1-kanji.bin", Label = "FZ-1 Kanji ROM（日版游戏可选）", Size = 933636, AltSizes = new long[] { 1048576 }, Kind = 1 },
                    new BiosSlot { Id = "panafz10jaanvilkanji", FileName = "panafz10ja-anvil-kanji.bin", Label = "FZ-10 (J) ANVIL Kanji ROM（日版游戏可选）", Size = 1048576, Kind = 1 },
                },
            });
            Add(new CoreEntry
            {
                PlatformId = "ngage", DisplayName = "EKA2L1", Integrated = true,
                CoreFiles = new[] { "eka2l1_libretro" },
                Bios = new[]
                {
                    /* N-Gage NEM-4 固件 SYM.ROM（约 17.8 MB）；Size=0 = 不固定大小校验（只查非空/非全 0/全 FF）。 */
                    new BiosSlot { Id = "symrom", FileName = "SYM.ROM", Label = "N-Gage NEM-4 固件 SYM.ROM（约 17.8 MB，自备）", Size = 0, Kind = 1 },
                },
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
                    new BiosSlot { Id = "dcflashwb", FileName = "dc_flash_wb.bin", Label = "Dreamcast Flash 写回（可选）", Size = 131072, Kind = 1 },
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
        private static string[] _coreDllCache;
        private static string _coreDllCacheStamp;
        private static readonly object CoreDllCacheLock = new object();

        /// <summary>cores\ 及一级子目录的修改时间戳；新拷入/删除核心目录能立刻失效缓存。</summary>
        private static string CoreDllDirStamp()
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                if (Directory.Exists(CoresDir))
                {
                    sb.Append(Directory.GetLastWriteTimeUtc(CoresDir).Ticks);
                    foreach (string dir in Directory.GetDirectories(CoresDir))
                    {
                        sb.Append('|').Append(Directory.GetLastWriteTimeUtc(dir).Ticks);
                        string coreDir = Path.Combine(dir, "core");
                        if (Directory.Exists(coreDir))
                        {
                            sb.Append('/').Append(Directory.GetLastWriteTimeUtc(coreDir).Ticks);
                        }
                    }
                }
            }
            catch
            {
            }
            return sb.ToString();
        }

        /// <summary>
        /// cores\ 下所有 DLL 的列表。设置页每个机种页都会 FillCoreBox→ScanCores，
        /// 以前每次都 Directory.GetFiles(AllDirectories)：cores\ 里现在有 PS3 的 dev_flash/dev_hdd0
        /// 等大目录，扫一次约 100ms，27 个页累计 2.7s。这里缓存到“刷新核心/BIOS”为止。
        /// </summary>
        private static string[] GetCoreDllFiles()
        {
            lock (CoreDllCacheLock)
            {
                string stamp = CoreDllDirStamp();
                if (_coreDllCache != null && string.Equals(stamp, _coreDllCacheStamp, StringComparison.Ordinal))
                {
                    return _coreDllCache;
                }
                _coreDllCacheStamp = stamp;
                string[] files;
                try
                {
                    if (!Directory.Exists(CoresDir))
                    {
                        files = new string[0];
                    }
                    else
                    {
                        /* 只扫“规范布局”：cores\*.dll（旧扁平）、cores\<机种>\core\*.dll、
                           cores\<机种>\*.dll（旧机种目录）。不走 AllDirectories——cores\ 里
                           PS3 的 dev_flash/dev_hdd0 有上千文件，整树扫一次约 100ms。 */
                        List<string> found = new List<string>();
                        found.AddRange(Directory.GetFiles(CoresDir, "*.dll", SearchOption.TopDirectoryOnly));
                        foreach (string dir in Directory.GetDirectories(CoresDir))
                        {
                            string coreDir = Path.Combine(dir, "core");
                            if (Directory.Exists(coreDir))
                            {
                                found.AddRange(Directory.GetFiles(coreDir, "*.dll", SearchOption.TopDirectoryOnly));
                            }
                            found.AddRange(Directory.GetFiles(dir, "*.dll", SearchOption.TopDirectoryOnly));
                        }
                        files = found.ToArray();
                    }
                }
                catch
                {
                    files = new string[0];
                }
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                _coreDllCache = files;
                return files;
            }
        }

        private static Dictionary<string, List<CoreChoice>> ScanAllCores(bool allowLoad)
        {
            string[] files = GetCoreDllFiles();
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
            /* 共用目录的机种（街机 ← NEOGEO）把同一批核心也列出来，设置页里能看到/能选。 */
            List<CoreEntry> shared = new List<CoreEntry>();
            foreach (KeyValuePair<string, CoreEntry> kv in Map)
            {
                if (!string.IsNullOrEmpty(kv.Value.SharedFolder)) shared.Add(kv.Value);
            }
            foreach (CoreEntry e in shared)
            {
                List<CoreChoice> source;
                if (!result.TryGetValue(e.SharedFolder, out source) || source == null) continue;
                List<CoreChoice> copy = new List<CoreChoice>();
                foreach (CoreChoice c in source)
                {
                    copy.Add(new CoreChoice
                    {
                        PlatformId = e.PlatformId,
                        FilePath = c.FilePath,
                        FileName = c.FileName,
                        Label = c.Label,
                        Version = c.Version,
                        Supported = IsKnownCoreFile(e.PlatformId, Path.GetFileNameWithoutExtension(c.FileName)),
                    });
                }
                result[e.PlatformId] = copy;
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
            /* library_name 实际是 "FinalBurn Neo"（没有 "fbneo" 这个子串），以前只认 fbneo/fbalpha，
               导致 NEOGEO 页的核心下拉一直是空的；街机页同样靠这里识别。 */
            if (key.Contains("neocd") || key.Contains("neogeo") ||
                key.Contains("fbneo") || key.Contains("fbalpha") ||
                key.Contains("finalburn") || key.Contains("final burn")) return "neogeo";
            if (key.Contains("bluemsx") || key.Contains("fmsx") || key.Contains("openmsx")) return "msx";
            if (key.Contains("px68k")) return "x68000";
            if (key.Contains("mednafen") && key.Contains("ngp")) return "ngp";
            if (key.Contains("cemu")) return "wiiu";
            if (key.Contains("rpcs3")) return "ps3";
            if (key.Contains("xenia")) return "x360";
            if (key.Contains("flycast") || key.Contains("reicast")) return "dc";
            if (key.Contains("stella")) return "atari2600";
            if (key.Contains("opera")) return "3do";
            if (key.Contains("eka2l1")) return "ngage";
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
            if (!Identify(corePath, out id, out label)) return false;
            string baseName = Path.GetFileNameWithoutExtension(corePath);
            if (string.Equals(id, platformId, StringComparison.OrdinalIgnoreCase) &&
                IsKnownCoreFile(platformId, baseName))
            {
                return true;
            }
            /* 共用目录的机种（街机）：核心按内容识别成 NEOGEO，但对街机也有效。 */
            CoreEntry e = Get(platformId);
            return e != null && !string.IsNullOrEmpty(e.SharedFolder) &&
                string.Equals(id, e.SharedFolder, StringComparison.OrdinalIgnoreCase) &&
                IsKnownCoreFile(platformId, baseName);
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
                lock (CoreDllCacheLock) { _coreDllCache = null; }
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

        public static string CanonicalCoreFile(string id)
        {
            CoreEntry e = Get(id);
            return e == null || e.CoreFiles == null || e.CoreFiles.Length == 0 ? null : e.CoreFiles[0] + ".dll";
        }

        public static string CorePath(string id)
        {
            CoreEntry e = Get(id);
            if (e == null) return null;
            string p = ExpectedCorePath(id);
            return p != null && File.Exists(p) ? p : null;
        }

        /// <summary>固定核心的规范路径（即使文件缺失也返回该路径，供缺核心提示）。</summary>
        public static string ExpectedCorePath(string id)
        {
            CoreEntry e = Get(id);
            if (e == null || e.CoreFiles == null || e.CoreFiles.Length == 0) return null;
            string folder = string.IsNullOrEmpty(e.SharedFolder) ? id : e.SharedFolder;
            return Path.Combine(StorageLayout.CoreDir(folder), e.CoreFiles[0] + ".dll");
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
            string coreDir = StorageLayout.CoreDir(string.IsNullOrEmpty(e.SharedFolder) ? id : e.SharedFolder);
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

        /// <summary>文件名归一化：小写、去掉 - _ 空格 点，让 "mpr-17933.bin" 能匹配槽位 "mpr-17933.bin" 和 "mpr17933"。</summary>
        private static string NormalizeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            StringBuilder sb = new StringBuilder(name.Length);
            foreach (char c in name.ToLowerInvariant())
            {
                if (c == '-' || c == '_' || c == ' ' || c == '.') continue;
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>
        /// 一个 BIOS 文件的候选槽位，顺序：文件名精确匹配（忽略 -_ 空格/大小写）→ 关键字（长 Id 优先）→ 大小。
        /// 返回多个表示“同尺寸/同关键字无法区分”，设置页会让用户选槽位。
        /// </summary>
        public static List<BiosSlot> SlotsForFile(string id, long size, string fileName)
        {
            var result = new List<BiosSlot>();
            CoreEntry e = Get(id);
            if (e == null) return result;
            string norm = NormalizeName(fileName);
            string baseNorm = NormalizeName(Path.GetFileNameWithoutExtension(fileName ?? ""));
            foreach (BiosSlot s in e.Bios)
            {
                if (NormalizeName(s.FileName) == norm ||
                    NormalizeName(Path.GetFileNameWithoutExtension(s.FileName)) == baseNorm)
                {
                    result.Add(s);
                    return result;
                }
            }
            if (baseNorm.Contains("dmg"))
            {
                foreach (BiosSlot s in e.Bios) if (s.Id == "gb") { result.Add(s); return result; }
            }
            var byId = new List<BiosSlot>(e.Bios);
            byId.Sort(delegate(BiosSlot a, BiosSlot b) { return b.Id.Length.CompareTo(a.Id.Length); });
            foreach (BiosSlot s in byId)
            {
                string key = NormalizeName(s.Id);
                if (key.Length >= 3 && baseNorm.Contains(key)) { result.Add(s); return result; }
            }
            foreach (BiosSlot s in e.Bios)
            {
                if (SizeMatches(s, size)) result.Add(s);
            }
            return result;
        }

        /// <summary>唯一匹配时返回槽位；同名同尺寸有多解时返回 null（由 UI 让用户选）。</summary>
        public static BiosSlot SlotForSize(string id, long size, string fileName)
        {
            List<BiosSlot> list = SlotsForFile(id, size, fileName);
            return list.Count == 1 ? list[0] : null;
        }

        private static bool SizeMatches(BiosSlot s, long size)
        {
            if (s.Size <= 0) return size > 0;   // 0 = 不固定大小（例如 N-Gage SYM.ROM）
            if (s.Size == size) return true;
            foreach (long alt in s.AltSizes) if (alt == size) return true;
            return false;
        }

        public static BiosSlot[] BiosSlots(string id)
        {
            CoreEntry e = Get(id);
            return e == null ? new BiosSlot[0] : e.Bios;
        }

        /// <summary>审核 BIOS 文件：大小必须精确匹配某个槽位，且内容不能是全 0/全 FF。</summary>
        public static bool ValidateBios(string id, string path, out BiosSlot slot, out string message)
        {
            slot = null;
            message = null;
            FileInfo fi = new FileInfo(path);
            if (!fi.Exists) { message = "文件不存在。"; return false; }
            List<BiosSlot> list = SlotsForFile(id, fi.Length, fi.Name);
            if (list.Count == 0)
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
            if (list.Count > 1)
            {
                message = "同名同尺寸有多个槽位，请在设置页选择要安装到哪个槽位。";
                return false;
            }
            return ValidateBiosForSlot(id, path, list[0], out message);
        }

        /// <summary>按指定槽位审核 BIOS（大小 + 内容）。</summary>
        public static bool ValidateBiosForSlot(string id, string path, BiosSlot s, out string message)
        {
            message = null;
            FileInfo fi = new FileInfo(path);
            if (!fi.Exists) { message = "文件不存在。"; return false; }
            if (s == null || !SizeMatches(s, fi.Length))
            {
                message = "文件大小 " + fi.Length + " B 与槽位 " + (s == null ? "?" : s.Label + "=" + s.Size + "B") + " 不符。";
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
            return InstallBios(id, srcPath, null, out slot, out message);
        }

        /// <summary>把 BIOS 装到指定槽位（slot 为 null 时要求文件唯一匹配）。</summary>
        public static bool InstallBios(string id, string srcPath, BiosSlot slot, out BiosSlot installed, out string message)
        {
            installed = null;
            message = null;
            FileInfo fi = new FileInfo(srcPath);
            if (!fi.Exists) { message = "文件不存在。"; return false; }
            List<BiosSlot> candidates = SlotsForFile(id, fi.Length, fi.Name);
            BiosSlot s = slot;
            if (s == null)
            {
                if (candidates.Count == 0)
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
                if (candidates.Count > 1)
                {
                    message = "同名同尺寸有多个槽位，请选择要安装到哪个槽位。";
                    return false;
                }
                s = candidates[0];
            }
            else if (candidates.Count > 0 && !candidates.Contains(s))
            {
                message = "文件大小/名字与所选槽位 " + s.Label + " 不符。";
                return false;
            }
            string why;
            if (!ValidateBiosForSlot(id, srcPath, s, out why))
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
                installed = s;
                message = "已添加 " + s.Label + " → cores\\" + StorageLayout.CoreFolder(id) + "\\bios\\" + s.FileName;
                return true;
            }
            catch (Exception ex)
            {
                message = "复制失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 导入一个核心 DLL：按内容识别（library_name/version），复制并改名为该机种的规范文件名。
        /// 设置页可能在游戏运行中打开，这时用 CoreInfoProbe.exe 子进程探测，绝不在本进程 LoadLibrary。
        /// </summary>
        public static bool ImportCore(string srcPath, string platformId, out string message)
        {
            message = null;
            if (string.IsNullOrEmpty(srcPath) || !File.Exists(srcPath))
            {
                message = "文件不存在。";
                return false;
            }
            CoreEntry e = Get(platformId);
            if (e == null || !e.Integrated)
            {
                message = "这个机种还没有接入，不能添加核心。";
                return false;
            }
            string name, version;
            if (!ProbeCoreName(srcPath, out name, out version))
            {
                message = "读不到核心信息：不是可用的 libretro 核心，或缺少 tools\\bin\\CoreInfoProbe.exe。";
                return false;
            }
            string id = IdentifyId(name);
            if (id == null)
            {
                message = "无法识别这个核心属于哪个机种（library_name=" + name + "）。";
                return false;
            }
            if (!CoreMatchesPlatform(id, platformId))
            {
                message = "这个核心是 " + FullName(id) + " 的，当前页面是 " + FullName(platformId) + "，不能装到这里。";
                return false;
            }
            try
            {
                /* 共用目录的机种（街机 ← NEOGEO）装到实际使用的那份核心旁边。 */
                string folder = string.IsNullOrEmpty(e.SharedFolder) ? platformId : e.SharedFolder;
                string coreDir = StorageLayout.CoreDir(folder);
                Directory.CreateDirectory(coreDir);
                string canonical = e.CoreFiles[0] + ".dll";
                string dest = Path.Combine(coreDir, canonical);
                if (string.Equals(Path.GetFullPath(srcPath), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
                {
                    message = "这个文件已经是当前核心：" + canonical;
                    return true;
                }
                if (File.Exists(dest))
                {
                    File.Copy(dest, dest + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), true);
                }
                File.Copy(srcPath, dest, true);
                message = "已添加核心：" + name + (string.IsNullOrEmpty(version) ? "" : " " + version) +
                    "\r\n→ cores\\" + StorageLayout.CoreFolder(folder) + "\\core\\" + canonical;
                return true;
            }
            catch (Exception ex)
            {
                message = "复制失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>核心识别出的机种是否可用于该设置页（mGBA 服务 GB/GBC，Genesis Plus GX 服务 MD/GG/SMS）。</summary>
        private static bool CoreMatchesPlatform(string coreId, string platformId)
        {
            if (string.Equals(coreId, platformId, StringComparison.OrdinalIgnoreCase)) return true;
            /* 共用目录：街机页也接受 FBNeo（按内容识别成 neogeo）。 */
            CoreEntry entry = Get(platformId);
            if (entry != null && !string.IsNullOrEmpty(entry.SharedFolder) &&
                string.Equals(coreId, entry.SharedFolder, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (string.Equals(coreId, "gba", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(platformId, "gbc", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(coreId, "md", StringComparison.OrdinalIgnoreCase) &&
                (string.Equals(platformId, "gg", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(platformId, "sms", StringComparison.OrdinalIgnoreCase))) return true;
            return false;
        }

        private static bool ProbeCoreName(string path, out string name, out string version)
        {
            name = null;
            version = null;
            if (!LibretroCore.ActiveCoreLoaded && LibretroCore.PeekSystemInfo(path, out name, out version))
            {
                return !string.IsNullOrEmpty(name);
            }
            string tool = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "bin", "CoreInfoProbe.exe");
            if (!File.Exists(tool)) tool = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "CoreInfoProbe.exe");
            if (!File.Exists(tool)) return false;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(tool, "\"" + path + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    p.WaitForExit(15000);
                    foreach (string raw in output.Replace("\r", "").Split('\n'))
                    {
                        string line = raw.Trim();
                        if (line.StartsWith("name=")) name = line.Substring(5).Trim();
                        else if (line.StartsWith("version=")) version = line.Substring(8).Trim();
                    }
                }
                return !string.IsNullOrEmpty(name);
            }
            catch
            {
                return false;
            }
        }
    }
}
