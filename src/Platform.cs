using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace RetroTool
{
    internal enum RetroPlatform
    {
        GBA,
        GB,
        GBC,
        NDS,
        ThreeDS,
        PSP,
        FC,
        SFC,
        MD,
        Pce,
        PceCd,
        PS,
        SS,
        N64,
        GameCube,
        Wii,
        PS2,
        Xbox,
        MSX,
        X68000,
        NeoGeo,
        GameGear,
        MasterSystem,
        Dreamcast,
        NGPC,
        WiiU,
        PS3,
        Xbox360,
        PSV,
        WonderSwan,
        Arcade,
        ThreeDo,
        Atari2600,
        NGage,
        None
    }

    /// <summary>
    /// 机种差异的集中点。前端不再到处写 "GBA"；新机种只改这里 + 各自的核心。
    /// 目前两个平台共用 mGBA 核心（它同时带 GBA 和 GB/GBC）。
    /// </summary>
    internal static class Platforms
    {
        public const string GbaName = "GBA";
        public const string GbName = "GB";
        public const string GbcName = "GBC";
        public const string NdsName = "NDS";
        public const string ThreeDsName = "3DS";
        public const string PspName = "PSP";
        public const string FcName = "FC";
        public const string SfcName = "SFC";
        public const string MdName = "MD";
        public const string PceName = "PCE";
        public const string PceCdName = "PCE CD";
        public const string PsName = "PS";
        public const string SsName = "SS";
        public const string N64Name = "N64";
        public const string GcName = "NGC";
        public const string WiiName = "WII";
        public const string Ps2Name = "PS2";
        public const string XboxName = "XBOX";
        public const string MsxName = "MSX";
        public const string X68000Name = "X68000";
        public const string NeoGeoName = "NEOGEO";
        public const string GgName = "GG";
        public const string SmsName = "SMS";
        public const string DcName = "DC";
        public const string NgpcName = "NGPC";
        public const string WiiuName = "WIIU";
        public const string Ps3Name = "PS3";
        public const string Xbox360Name = "X360";
        public const string PsvName = "PSV";
        public const string WonderSwanName = "WS";
        public const string ArcadeName = "ARCADE";
        public const string ThreeDoName = "3DO";
        public const string Atari2600Name = "ATARI 2600";
        public const string NGageName = "N-GAGE";

        public static string Name(RetroPlatform platform)
        {
            switch (platform)
            {
                case RetroPlatform.GB: return GbName;
                case RetroPlatform.GBC: return GbcName;
                case RetroPlatform.NDS: return NdsName;
                case RetroPlatform.ThreeDS: return ThreeDsName;
                case RetroPlatform.PSP: return PspName;
                case RetroPlatform.FC: return FcName;
                case RetroPlatform.SFC: return SfcName;
                case RetroPlatform.MD: return MdName;
                case RetroPlatform.Pce: return PceName;
                case RetroPlatform.PceCd: return PceCdName;
                case RetroPlatform.PS: return PsName;
                case RetroPlatform.SS: return SsName;
                case RetroPlatform.N64: return N64Name;
                case RetroPlatform.GameCube: return GcName;
                case RetroPlatform.Wii: return WiiName;
                case RetroPlatform.PS2: return Ps2Name;
                case RetroPlatform.Xbox: return XboxName;
                case RetroPlatform.MSX: return MsxName;
                case RetroPlatform.X68000: return X68000Name;
                case RetroPlatform.NeoGeo: return NeoGeoName;
                case RetroPlatform.GameGear: return GgName;
                case RetroPlatform.MasterSystem: return SmsName;
                case RetroPlatform.Dreamcast: return DcName;
                case RetroPlatform.NGPC: return NgpcName;
                case RetroPlatform.WiiU: return WiiuName;
                case RetroPlatform.PS3: return Ps3Name;
                case RetroPlatform.Xbox360: return Xbox360Name;
                case RetroPlatform.PSV: return PsvName;
                case RetroPlatform.WonderSwan: return WonderSwanName;
                case RetroPlatform.Arcade: return ArcadeName;
                case RetroPlatform.ThreeDo: return ThreeDoName;
                case RetroPlatform.Atari2600: return Atari2600Name;
                case RetroPlatform.NGage: return NGageName;
                case RetroPlatform.None: return "默认模式";
                default: return GbaName;
            }
        }

        /// <summary>GB 家族（GB/GBC）共用同一套内存布局和 GB 核心路径。</summary>
        public static bool IsGbFamily(RetroPlatform platform)
        {
            return platform == RetroPlatform.GB || platform == RetroPlatform.GBC;
        }

        /// <summary>联机线是 GBA SIO 专属能力，GB/GBC/NDS 没有。</summary>
        public static bool SupportsLink(RetroPlatform platform)
        {
            return platform == RetroPlatform.GBA;
        }

        /// <summary>
        /// 倒带靠核心 serialize 做检查点。NDS 的状态一次约 6.5 MB，PPSSPP 约 80 MB，
        /// 60 秒窗口要存近 1 GB / 十几 GB，先不支持（菜单/按键会给出提示）。
        /// </summary>
        /// <summary>原生双人手柄机种：2P 是本地两个手柄，不经过联机，倒带不受联机影响。</summary>
        public static bool IsNativeTwoPlayer(RetroPlatform platform)
        {
            /* 街机基板原生 1P/2P（PGM 部分游戏 4P，先按 2P 接）。 */
            return platform == RetroPlatform.FC || platform == RetroPlatform.SFC ||
                platform == RetroPlatform.MD || platform == RetroPlatform.Pce ||
                platform == RetroPlatform.PceCd || platform == RetroPlatform.PS ||
                platform == RetroPlatform.SS || platform == RetroPlatform.N64 ||
                platform == RetroPlatform.GameCube || platform == RetroPlatform.PS2 ||
                platform == RetroPlatform.Xbox || platform == RetroPlatform.MSX ||
                platform == RetroPlatform.X68000 || platform == RetroPlatform.NeoGeo ||
                platform == RetroPlatform.MasterSystem || platform == RetroPlatform.Dreamcast ||
                platform == RetroPlatform.Arcade || platform == RetroPlatform.ThreeDo ||
                platform == RetroPlatform.Atari2600;
        }
        /// <summary>
        /// 这个机种的 libretro 核心是否支持麦克风输入。
        /// PCE/PCE CD 明确关闭：Beetle PCE 不实现 libretro 麦克风接口（核心二进制里没有
        /// microphone/karaoke 相关符号，核心选项也没有麦克风项）；ROM² Karaoke 的
        /// ROM² AMP 麦克风属于真机周边，当前核心不模拟，前端没有可用的输入通道。
        /// </summary>
        public static bool SupportsMicrophone(RetroPlatform platform)
        {
            return platform != RetroPlatform.Pce && platform != RetroPlatform.PceCd;
        }

        /// <summary>
        /// 倒带靠核心 serialize 做检查点。NDS 6.5 MB；N64 约 16.8 MB 且 mupen 原始序列化实测
        /// 约 100 ms/次（渲染线程会卡出 100 ms 长帧 + 音频欠载），GC/Wii 更大——
        /// 这三个机种先不支持倒带（菜单会提示），即时存档照常可用。
        /// 3DS（Azahar）原始状态保存约 0.55 秒/次，不能直接用在前端逐秒快照上。
        /// ttrewind 改造核心（retro_fast_state_save/load）把 266 MB 内存按非零页单独保存，
        /// 跳过页表/可执行镜像/备份显存等大块（加载后重建），实测单次快照约 15 ms，
        /// 因此 3DS 重新支持倒带；没有该导出的旧核心会在 AddSnapshotLocked 里自动跳过快照。
        /// </summary>
        public static bool SupportsRewind(RetroPlatform platform)
        {
            return platform != RetroPlatform.N64 && platform != RetroPlatform.GameCube &&
                platform != RetroPlatform.Wii && platform != RetroPlatform.PS2 &&
                platform != RetroPlatform.Xbox && platform != RetroPlatform.WiiU &&
                platform != RetroPlatform.PS3 && platform != RetroPlatform.Xbox360 &&
                platform != RetroPlatform.PSV && platform != RetroPlatform.NGage;
        }

        /// <summary>设置页按 id 问倒带能力（与 SupportsRewind 保持一致）。</summary>
        public static bool SupportsRewindTab(string tabId)
        {
            switch ((tabId ?? "").ToLowerInvariant())
            {
                case "n64":
                case "gc":
                case "ps2":
                case "xbox":
                case "wiiu":
                case "ps3":
                case "x360":
                case "psv":
                case "ngage":
                    return false;
                default:
                    return true;
            }
        }

        /// <summary>
        /// 每秒保存几张倒带快照：轻量机种 5/s；PS/SS 1/s；NDS 2/s；3DS/PSP/DC 1/s。
        /// DC（Flycast）一次 serialize 约 19 ms / 36 MB，5/s 会把 60fps 拖到 30fps 且每秒 3 次 180ms 长帧。
        /// </summary>
        public static int RewindRate(RetroPlatform platform)
        {
            switch (platform)
            {
                case RetroPlatform.PS:
                case RetroPlatform.SS:
                case RetroPlatform.Dreamcast:
                case RetroPlatform.ThreeDS:
                case RetroPlatform.PSP:
                case RetroPlatform.N64:
                case RetroPlatform.GameCube:
                case RetroPlatform.Wii:
                case RetroPlatform.PS2:
                case RetroPlatform.Xbox:
                case RetroPlatform.WiiU:
                case RetroPlatform.PS3:
                case RetroPlatform.Xbox360:
                case RetroPlatform.PSV:
                    return 1;
                case RetroPlatform.NDS:
                    return 2;
                case RetroPlatform.X68000:
                    return 2;
                default:
                    return 5;
            }
        }

        /// <summary>
        /// 倒带最小步长（帧）。轻量机种快照密，逐帧；重机种以快照间隔为最小单位，
        /// 避免为了逐帧回放而频繁重建大状态。PS2/PS3 若接入，把 RewindRate 调低即可自动变粗。
        /// </summary>
        public static int RewindStepFrames(RetroPlatform platform)
        {
            // 重状态机种按快照间隔走；轻量机种仍逐帧。
            bool heavy = platform == RetroPlatform.PS || platform == RetroPlatform.SS ||
                platform == RetroPlatform.Dreamcast ||
                platform == RetroPlatform.NDS || platform == RetroPlatform.ThreeDS ||
                platform == RetroPlatform.PSP || platform == RetroPlatform.N64 ||
                platform == RetroPlatform.X68000 ||
                platform == RetroPlatform.GameCube || platform == RetroPlatform.Wii ||
                platform == RetroPlatform.PS2 || platform == RetroPlatform.Xbox ||
                platform == RetroPlatform.WiiU || platform == RetroPlatform.PS3 ||
                platform == RetroPlatform.Xbox360 || platform == RetroPlatform.PSV;
            if (!heavy) return 1;
            int rate = Math.Max(1, RewindRate(platform));
            return Math.Max(1, 60 / rate);
        }

        /// <summary>3DS 的 ttrewind 反转增量快照在真实赛道约 20~30 ms/次；每隔 120 帧存一张
        /// （2 秒）把周期性停顿次数减半。倒带仍按 RewindStepFrames 精确到帧：选最近的快照后用
        /// 输入历史重放到目标帧，倒带深度与操作方式不变。</summary>
        public static int RewindSnapshotIntervalFrames(RetroPlatform platform)
        {
            if (platform == RetroPlatform.ThreeDS) return 120;
            return Math.Max(1, 60 / Math.Max(1, RewindRate(platform)));
        }

        public static string RomFilter
        {
            get
            {
                return "GBA / GB / NDS / 3DS / PSP / FC / SFC / MD / PCE / PS / PS2 / SS / N64 / NGC / Wii / Xbox / MSX / X68000 / NEOGEO / GG / SMS / NGPC / WS/C / WiiU / PS3 / X360 / PSV / 3DO / ATARI2600 / N-GAGE ROM|*.gba;*.agb;*.gb;*.gbc;*.sgb;*.nds;*.ids;*.dsi;*.3ds;*.cci;*.cxi;*.cia;*.app;*.iso;*.cso;*.pbp;*.elf;*.prx;*.chd;*.nes;*.fds;*.unf;*.sfc;*.smc;*.fig;*.swc;*.md;*.gen;*.smd;*.bin;*.pce;*.sgx;*.cue;*.ccd;*.img;*.mdx;*.m3u;*.n64;*.z64;*.v64;*.ndd;*.gcm;*.rvz;*.wbfs;*.ciso;*.gcz;*.wad;*.dol;*.zso;*.xiso;*.mx1;*.mx2;*.dsk;*.cas;*.rom;*.xdf;*.hdm;*.hdf;*.d88;*.2hd;*.dup;*.dim;*.88d;*.zip;*.gg;*.sms;*.ngp;*.ngc;*.ngpc;*.npc;*.ws;*.wsc;*.pc2;*.wud;*.wux;*.wua;*.rpx;*.pkg;*.xex;*.vpk;*.zip;*.7z;*.rar;*.gdi;*.cdi;*.lst;*.dat;*.a26;*.sis;*.sisx;*.n-gage;*.eka2l1|" +
                       "GBA ROM|*.gba;*.agb|" +
                       "GB / GBC ROM|*.gb;*.gbc;*.sgb|" +
                       "NDS ROM|*.nds;*.ids;*.dsi|" +
                       "3DS ROM|*.3ds;*.cci;*.cxi;*.cia;*.3dsx;*.app|" +
                       "PSP 游戏|*.iso;*.cso;*.pbp;*.elf;*.prx;*.chd|" +
                       "FC / NES ROM|*.nes;*.fds;*.unf|" +
                       "SFC / SNES ROM|*.sfc;*.smc;*.fig;*.swc|" +
                       "MD / Genesis ROM|*.md;*.gen;*.smd;*.bin|" +
                       "PCE / PC Engine ROM|*.pce;*.sgx|" +
                       "PCE CD / CD-ROM²|*.cue;*.ccd|" +
                       "PlayStation|*.cue;*.ccd;*.img;*.iso|" +
                       "SS（世嘉土星）|*.cue;*.ccd;*.iso;*.mdx;*.m3u|" +
                       "N64（任天堂 64）|*.n64;*.z64;*.v64;*.ndd|" +
                       "NGC / Wii 游戏|*.gcm;*.rvz;*.wbfs;*.ciso;*.gcz;*.wad;*.dol|" +
                       "PS2（PlayStation 2）|*.iso;*.cso;*.zso;*.chd;*.gz;*.elf|" +
                       "Xbox（初代）|*.iso;*.xiso|" +
                       "MSX|*.mx1;*.mx2;*.dsk;*.cas;*.rom|" +
                       "X68000|*.xdf;*.hdm;*.hdf;*.d88;*.2hd;*.dup;*.dim;*.88d|" +
                        "街机（Arcade，所有基板）|*.zip;*.7z|" +
                        "NEOGEO（NeoGeo CD 光盘）|*.cue|" +
                       "GG（Game Gear）|*.gg|" +
                       "SMS（Master System / Mark III）|*.sms|" +
                       "DC（Dreamcast）|*.gdi;*.cdi;*.chd;*.cue;*.lst|" +
                       "NGPC（NeoGeo Pocket Color）|*.ngp;*.ngc|" +
                        "WS/C（WonderSwan / Color）|*.ws;*.wsc;*.pc2|" +
                       "Wii U|*.wud;*.wux;*.wua;*.rpx|" +
                       "PS3|*.pkg;*.iso|" +
                       "Xbox 360|*.xex;*.iso|" +
                       "PSV（PS Vita / NoNpDrm 压缩包）|*.vpk;*.zip;*.7z;*.rar|" +
                       "3DO|*.iso;*.cue;*.chd;*.bin|" +
                       "Atari 2600|*.a26;*.bin;*.rom|" +
                       "N-Gage（游戏包/卡带）|*.sis;*.sisx;*.n-gage;*.eka2l1;*.zip|" +
                       "所有文件|*.*";
            }
        }

        public static bool IsKnownRom(string path)
        {
            string ext = Extension(path);
            return ext == ".gba" || ext == ".agb" || ext == ".gb" || ext == ".gbc" || ext == ".sgb"
                || ext == ".nds" || ext == ".ids" || ext == ".dsi"
                || ext == ".3ds" || ext == ".cci" || ext == ".cxi" || ext == ".cia" || ext == ".3dsx" || ext == ".app"
                || ext == ".iso" || ext == ".cso" || ext == ".pbp" || ext == ".elf" || ext == ".prx" || ext == ".chd"
                || ext == ".nes" || ext == ".fds" || ext == ".unf"
                || ext == ".sfc" || ext == ".smc" || ext == ".fig" || ext == ".swc"
                || ext == ".md" || ext == ".gen" || ext == ".smd" || ext == ".bin"
                || ext == ".pce" || ext == ".sgx" || ext == ".cue" || ext == ".ccd" || ext == ".img"
                || ext == ".mdx" || ext == ".m3u"
                || ext == ".n64" || ext == ".z64" || ext == ".v64" || ext == ".ndd"
                || ext == ".gcm" || ext == ".rvz" || ext == ".wbfs" || ext == ".ciso"
                || ext == ".gcz" || ext == ".wad" || ext == ".dol"
                || ext == ".zso" || ext == ".xiso" || ext == ".gz"
                || ext == ".mx1" || ext == ".mx2" || ext == ".dsk" || ext == ".cas" || ext == ".rom"
                || ext == ".xdf" || ext == ".hdm" || ext == ".hdf" || ext == ".d88" || ext == ".2hd" || ext == ".dup" || ext == ".dim" || ext == ".88d"
                || ext == ".zip" || ext == ".gg" || ext == ".sms" || ext == ".ngp" || ext == ".ngc"
                || ext == ".7z"
                || ext == ".ngpc" || ext == ".npc"
                || ext == ".ws" || ext == ".wsc" || ext == ".pc2"
                || ext == ".wud" || ext == ".wux" || ext == ".wua" || ext == ".rpx"
                || ext == ".pkg" || ext == ".xex" || ext == ".vpk"
                || ext == ".gdi" || ext == ".cdi" || ext == ".lst" || ext == ".dat"
                || ext == ".a26" || ext == ".sis" || ext == ".sisx" || ext == ".n-gage" || ext == ".eka2l1";
        }

        /// <summary>扩展名优先；没有扩展名时看 ROM 头（拖文件进来也能判断）。</summary>
        public static RetroPlatform Detect(string path)
        {
            if (Directory.Exists(path) &&
                File.Exists(Path.Combine(path, "sce_sys", "param.sfo")) &&
                File.Exists(Path.Combine(path, "eboot.bin")))
            {
                return RetroPlatform.PSV;
            }
            string ext = Extension(path);
            /* 光盘镜像先走统一的盘面识别（DiscIdentifier）：按容器 magic / 固定盘头 /
               PVD sysid / SYSTEM.CNF / 根目录判断，不再“载入核心试”。 */
            bool discLike = DiscImage.IsDiscExtension(ext) && ext != ".bin";
            if (ext == ".bin" && File.Exists(Path.ChangeExtension(path, ".cue"))) discLike = true;
            if (discLike)
            {
                DiscEvidence evidence;
                RetroPlatform discPlatform = DiscIdentifier.Identify(path, out evidence);
                if (discPlatform != RetroPlatform.None) return discPlatform;
                if (ext != ".bin")
                {
                    /* 认不出来的光盘镜像不要再兜底成 PSP：返回 None，由上层提示/让用户选。 */
                    if (ext == ".iso" || ext == ".chd" || ext == ".cso" || ext == ".zso" ||
                        ext == ".gz" || ext == ".m3u" || ext == ".gdi" || ext == ".cdi")
                    {
                        return RetroPlatform.None;
                    }
                }
            }
            if (ext == ".gbc")
            {
                return RetroPlatform.GBC;
            }
            if (ext == ".gb" || ext == ".sgb")
            {
                return SniffGb(path);
            }
            if (ext == ".nds" || ext == ".ids" || ext == ".dsi")
            {
                return RetroPlatform.NDS;
            }
            if (ext == ".3ds" || ext == ".cci" || ext == ".cxi" || ext == ".cia" || ext == ".3dsx" || ext == ".app")
            {
                return RetroPlatform.ThreeDS;
            }
            if (ext == ".nes" || ext == ".fds" || ext == ".unf")
            {
                return RetroPlatform.FC;
            }
            if (ext == ".sfc" || ext == ".smc" || ext == ".fig" || ext == ".swc")
            {
                return RetroPlatform.SFC;
            }
            if (ext == ".pce" || ext == ".sgx")
            {
                return RetroPlatform.Pce;
            }
            if (ext == ".n64" || ext == ".z64" || ext == ".v64" || ext == ".ndd")
            {
                return RetroPlatform.N64;
            }
            if (ext == ".gcm" || ext == ".rvz" || ext == ".wbfs" || ext == ".ciso" ||
                ext == ".gcz" || ext == ".dol")
            {
                return RetroPlatform.GameCube;
            }
            if (ext == ".wad")
            {
                return RetroPlatform.Wii;
            }
            if (ext == ".zso" || ext == ".gz")
            {
                /* PS2 专用压缩镜像（PCSX2 的 zso/gz）；PSP 用 cso，不用这两种。 */
                return RetroPlatform.PS2;
            }
            if (ext == ".xiso")
            {
                return RetroPlatform.Xbox;
            }
            if (ext == ".mx1" || ext == ".mx2" || ext == ".dsk" || ext == ".cas" || ext == ".rom")
            {
                return RetroPlatform.MSX;
            }
            if (ext == ".gdi" || ext == ".cdi" || ext == ".lst" || ext == ".dat")
            {
                return RetroPlatform.Dreamcast;
            }
            if (ext == ".xdf" || ext == ".hdm" || ext == ".hdf" || ext == ".d88" ||
                ext == ".dup" || ext == ".2hd" || ext == ".dim" || ext == ".88d")
            {
                return RetroPlatform.X68000;
            }
            if (ext == ".zip" || ext == ".7z")
            {
                /* 2026-12-15：N-Gage 游戏包是 zip（内含 system/apps/…、.app、game.id 等），
                   先按内容判成 N-GAGE；其它 zip/7z 仍按街机。 */
                if (ext == ".zip" && ZipLooksLikeNGage(path)) return RetroPlatform.NGage;
                /* 街机 ROM 集统一进“街机”品类（FBNeo 一个核心覆盖 CPS/NeoGeo/IGS PGM 等）；
                   具体基板由核心在载入时按 romset 名识别，前端不要求用户先选机种。
                   PSV 的 .zip/.7z 压缩包在 Detect 之前就由 PsvArchive 解包成目录，不会走到这里。 */
                return RetroPlatform.Arcade;
            }
            if (ext == ".gg")
            {
                return RetroPlatform.GameGear;
            }
            if (ext == ".sms")
            {
                return RetroPlatform.MasterSystem;
            }
            if (ext == ".ngp" || ext == ".ngc" || ext == ".ngpc" || ext == ".npc")
            {
                return RetroPlatform.NGPC;
            }
            if (ext == ".ws" || ext == ".wsc" || ext == ".pc2")
            {
                return RetroPlatform.WonderSwan;
            }
            if (ext == ".wud" || ext == ".wux" || ext == ".wua" || ext == ".rpx")
            {
                return RetroPlatform.WiiU;
            }
            if (ext == ".a26")
            {
                return RetroPlatform.Atari2600;
            }
            if (ext == ".sis" || ext == ".sisx" || ext == ".n-gage" || ext == ".eka2l1")
            {
                return RetroPlatform.NGage;
            }
            if (ext == ".pkg")
            {
                return RetroPlatform.PS3;
            }
            if (ext == ".xex")
            {
                return RetroPlatform.Xbox360;
            }
            if (ext == ".vpk")
            {
                return RetroPlatform.PSV;
            }
            if (ext == ".cue" || ext == ".ccd" || ext == ".img")
            {
                if (LooksLikeDreamcast(path))
                {
                    return RetroPlatform.Dreamcast;
                }
                if (LooksLikeSaturn(path))
                {
                    return RetroPlatform.SS;
                }
                if (LooksLikePlayStation2(path))
                {
                    return RetroPlatform.PS2;
                }
                if (LooksLikeNeoGeoCd(path))
                {
                    return RetroPlatform.NeoGeo;
                }
                if (LooksLikeX68000Cd(path))
                {
                    return RetroPlatform.X68000;
                }
                return LooksLikePlayStation(path) ? RetroPlatform.PS : RetroPlatform.PceCd;
            }
            if (ext == ".mdx")
            {
                return SniffMdx(path);
            }
            if (ext == ".m3u")
            {
                return SniffM3u(path);
            }
            if (ext == ".bin" && !File.Exists(Path.ChangeExtension(path, ".cue")) && LooksLikeAtari2600Bin(path))
            {
                /* 2026-12-15：Atari 2600 卡带也有 .bin（2K/4K/8K/16K/32K）。与 MD .bin 共用扩展名，
                   只在很小且不是 CUE 音轨时判为 Atari 2600；>=64K 的 .bin 仍按 MD。 */
                return RetroPlatform.Atari2600;
            }
            if (ext == ".md" || ext == ".gen" || ext == ".smd" || ext == ".bin")
            {
                return RetroPlatform.MD;
            }
            if (ext == ".iso" && LooksLikeSaturn(path))
            {
                return RetroPlatform.SS;
            }
            if (ext == ".iso" && LooksLikeXbox360Iso(path))
            {
                return RetroPlatform.Xbox360;
            }
            if (ext == ".iso" && LooksLikeXboxIso(path))
            {
                return RetroPlatform.Xbox;
            }
            if (ext == ".iso" && LooksLikePlayStation3(path))
            {
                return RetroPlatform.PS3;
            }
            if (ext == ".iso" && LooksLikePlayStation2(path))
            {
                return RetroPlatform.PS2;
            }
            if (ext == ".iso" && LooksLikePlayStation(path))
            {
                return RetroPlatform.PS;
            }
            if (ext == ".iso" && (LooksLikeGameCubeIso(path) || LooksLikeWiiIso(path)))
            {
                /* Wii 盘和 GC 盘都能被 Dolphin 读；Wii 盘在 0x18 有 Wii magic。 */
                return LooksLikeWiiIso(path) ? RetroPlatform.Wii : RetroPlatform.GameCube;
            }
            if (ext == ".elf")
            {
                if (LooksLikeSh4Elf(path)) return RetroPlatform.Dreamcast;
                return LooksLikePs2Elf(path) ? RetroPlatform.PS2 : RetroPlatform.PSP;
            }
            if (ext == ".pbp" || ext == ".prx")
            {
                return RetroPlatform.PSP;
            }
            if (ext == ".iso" || ext == ".cso" || ext == ".chd" || ext == ".img")
            {
                /* 走到这里说明盘面特征全都没匹配上：宁可报“认不出”，也不要硬塞给 PSP。 */
                return RetroPlatform.None;
            }
            if (ext == ".gba" || ext == ".agb")
            {
                return RetroPlatform.GBA;
            }
            return Sniff(path);
        }

        /// <summary>
        /// Atari 2600 卡带 .bin 的保守判断：只有 2K/4K/8K/16K/32K 的标准卡带大小才算。
        /// MD .bin 一般是 512KB 以上，不会误判；64K 以上的 Atari .bin 请改名 .a26。
        /// </summary>
        private static bool LooksLikeAtari2600Bin(string path)
        {
            try
            {
                long len = new FileInfo(path).Length;
                return len == 2048 || len == 4096 || len == 8192 || len == 16384 || len == 32768;
            }
            catch { return false; }
        }

        /// <summary>
        /// N-Gage 游戏包（zip）：内有 system/apps/… 的 .app，并有 game.id / ngagegamestarter.txt /
        /// nokia.dat 这类 N-Gage 标记。用户样包：Call of Duty (v1.2).zip（819 项）。
        /// </summary>
        private static bool ZipLooksLikeNGage(string path)
        {
            try
            {
                using (FileStream fs = File.OpenRead(path))
                using (ZipArchive za = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    bool apps = false;
                    bool appFile = false;
                    bool marker = false;
                    foreach (ZipArchiveEntry e in za.Entries)
                    {
                        string n = e.FullName.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
                        if (n == "game.id" || n == "ngagegamestarter.txt" || n == "nokia.dat") marker = true;
                        if (n.StartsWith("system/apps/", StringComparison.Ordinal))
                        {
                            apps = true;
                            if (n.EndsWith(".app", StringComparison.Ordinal)) appFile = true;
                        }
                    }
                    return apps && (appFile || marker);
                }
            }
            catch { return false; }
        }

        /// <summary>PS1 光盘的 SYSTEM.CNF / PVD 区域有 "PLAYSTATION"；PCE CD 没有。</summary>
        private static bool LooksLikePlayStation(string path)
        {
            string dataFile = PrimaryDataFile(path);
            if (dataFile == null || !File.Exists(dataFile)) return false;
            try
            {
                using (FileStream fs = File.OpenRead(dataFile))
                {
                    byte[] b = new byte[256 * 1024];
                    int n = fs.Read(b, 0, b.Length);
                    string s = Encoding.ASCII.GetString(b, 0, n);
                    return s.IndexOf("PLAYSTATION", StringComparison.Ordinal) >= 0 ||
                           s.IndexOf("PS-X EXE", StringComparison.Ordinal) >= 0;
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Saturn 盘的 IP.BIN 从第一个用户扇区开始就是 "SEGA SEGASATURN"。
        /// Mode1/2352 镜像前面有 12 字节同步 + 4 字节头，直接在开头 256 KB 里找。
        /// </summary>
        private static bool LooksLikeSaturn(string path)
        {
            string dataFile = PrimaryDataFile(path);
            if (dataFile == null || !File.Exists(dataFile)) return false;
            try
            {
                using (FileStream fs = File.OpenRead(dataFile))
                {
                    byte[] b = new byte[256 * 1024];
                    int n = fs.Read(b, 0, b.Length);
                    string s = Encoding.ASCII.GetString(b, 0, n);
                    return s.IndexOf("SEGA SEGASATURN", StringComparison.Ordinal) >= 0;
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// PS2 光盘的 SYSTEM.CNF 里是 `BOOT2 = cdrom0:\...`；PS1 只有 `BOOT = ...`。
        /// 在前 8 MB 里找 `BOOT2`（PS1 的 "PLAYSTATION" 标识在 PS2 盘上也有，不能先判 PS1）。
        /// </summary>
        private static bool LooksLikePlayStation2(string path)
        {
            string dataFile = PrimaryDataFile(path);
            if (dataFile == null || !File.Exists(dataFile)) return false;
            try
            {
                using (FileStream fs = File.OpenRead(dataFile))
                {
                    byte[] b = new byte[8 * 1024 * 1024];
                    int n = fs.Read(b, 0, b.Length);
                    string s = Encoding.ASCII.GetString(b, 0, n);
                    return s.IndexOf("BOOT2", StringComparison.Ordinal) >= 0;
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>X68000 CD：数据轨里带 "X68000" / "Human68k" / "SHARP" 标识（Human68k 引导区）。</summary>
        private static bool LooksLikeX68000Cd(string path)
        {
            string dataFile = PrimaryDataFile(path);
            if (dataFile == null || !File.Exists(dataFile)) return false;
            try
            {
                using (FileStream fs = File.OpenRead(dataFile))
                {
                    byte[] b = new byte[8 * 1024 * 1024];
                    int n = fs.Read(b, 0, b.Length);
                    string s = Encoding.ASCII.GetString(b, 0, n);
                    return s.IndexOf("X68000", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        s.IndexOf("Human68k", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        s.IndexOf("SHARP", StringComparison.Ordinal) >= 0;
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Dreamcast 光盘 IP.BIN 里是 "SEGA SEGAKATANA"（土星是 SEGASATURN）。</summary>
        private static bool LooksLikeDreamcast(string path)
        {
            string dataFile = PrimaryDataFile(path);
            if (dataFile == null || !File.Exists(dataFile)) return false;
            try
            {
                using (FileStream fs = File.OpenRead(dataFile))
                {
                    byte[] b = new byte[4 * 1024 * 1024];
                    int n = fs.Read(b, 0, b.Length);
                    string s = Encoding.ASCII.GetString(b, 0, n);
                    return s.IndexOf("SEGA SEGAKATANA", StringComparison.Ordinal) >= 0;
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Dreamcast homebrew ELF：32 位小端、e_machine = 42（EM_SH，SuperH）。</summary>
        private static bool LooksLikeSh4Elf(string path)
        {
            try
            {
                using (FileStream fs = File.OpenRead(path))
                {
                    byte[] b = new byte[52];
                    if (fs.Read(b, 0, b.Length) != b.Length) return false;
                    if (b[0] != 0x7F || b[1] != 0x45 || b[2] != 0x4C || b[3] != 0x46) return false;
                    if (b[4] != 1) return false;
                    int machine = b[18] | (b[19] << 8);
                    return machine == 42;
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// PS2 的 ELF（ps2sdk 产物）是 32 位 MIPS 小端，e_flags 固定为 0x20924001（R5900）；
        /// PSP 的 ELF e_flags 通常为 0。用来把 .elf 分给 PS2 还是 PSP。
        /// </summary>
        private static bool LooksLikePs2Elf(string path)
        {
            try
            {
                using (FileStream fs = File.OpenRead(path))
                {
                    byte[] b = new byte[52];
                    if (fs.Read(b, 0, b.Length) != b.Length) return false;
                    if (b[0] != 0x7F || b[1] != 0x45 || b[2] != 0x4C || b[3] != 0x46) return false;
                    if (b[4] != 1) return false;                     // ELFCLASS32
                    int machine = b[18] | (b[19] << 8);
                    if (machine != 8) return false;                  // EM_MIPS
                    uint flags = (uint)(b[36] | (b[37] << 8) | (b[38] << 16) | (b[39] << 24));
                    return flags == 0x20924001u;
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 初代 Xbox 盘（XISO/redump ISO）里带 "MICROSOFT*XBOX*MEDIA" 标识（XDVDFS 的卷描述符常在 0x10000、
        /// 或视频分区里）；再看 "XBEH"（XBE 可执行头）。redump 的整盘 ISO 这个标识不一定在前 64 KB，所以扫 8 MB。
        /// </summary>
        private static bool LooksLikeXboxIso(string path)
        {
            try
            {
                using (FileStream fs = File.OpenRead(path))
                {
                    byte[] b = new byte[8 * 1024 * 1024];
                    int n = fs.Read(b, 0, b.Length);
                    string s = Encoding.ASCII.GetString(b, 0, n);
                    if (s.IndexOf("MICROSOFT*XBOX*MEDIA", StringComparison.Ordinal) >= 0 ||
                        s.IndexOf("XBEH", StringComparison.Ordinal) >= 0)
                    {
                        return true;
                    }
                    /* redump 的整盘 ISO（带视频分区）把 XDVDFS 卷描述符放在几百 MB 之后
                       （实测 DOA3 Taikenban 在 0x18310000）；只对大于 4 GB 的 ISO 往后扫 512 MB。 */
                    if (fs.Length > 4L * 1024 * 1024 * 1024)
                    {
                        long limit = Math.Min(fs.Length, 512L * 1024 * 1024);
                        fs.Seek(0, SeekOrigin.Begin);
                        while (fs.Position < limit)
                        {
                            int m = fs.Read(b, 0, b.Length);
                            if (m <= 0) break;
                            string t = Encoding.ASCII.GetString(b, 0, m);
                            if (t.IndexOf("MICROSOFT*XBOX*MEDIA", StringComparison.Ordinal) >= 0) return true;
                        }
                    }
                    return false;
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Xbox 360 的 XGD 光盘：XGD1/2/3 在视频分区里都有 "XGDnDVD" 标识
        /// （实测 Ninja Gaiden II 日版在 0x8028 是 "XGD2DVD_NTSC"）。
        /// XGD2/XGD3 的整盘大小也是固定值，作为第二判据。
        /// </summary>
        private static bool LooksLikeXbox360Iso(string path)
        {
            try
            {
                long len = new FileInfo(path).Length;
                if (len == 7835492352L || len == 8738897920L) return true;
                using (FileStream fs = File.OpenRead(path))
                {
                    byte[] b = new byte[1024 * 1024];
                    int n = fs.Read(b, 0, b.Length);
                    string s = Encoding.ASCII.GetString(b, 0, n);
                    int i = s.IndexOf("XGD", StringComparison.Ordinal);
                    while (i >= 0)
                    {
                        if (i + 7 <= s.Length && s[i + 3] >= '1' && s[i + 3] <= '3' &&
                            string.CompareOrdinal(s, i + 4, "DVD", 0, 3) == 0)
                        {
                            return true;
                        }
                        i = s.IndexOf("XGD", i + 4, StringComparison.Ordinal);
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        /// <summary>
        /// NeoGeo CD：
        /// 1) 文件名以 `neocd_` 开头（FBNeo 的子系统前缀，最可靠）；
        /// 2) ISO9660 PVD 的卷标以 `_VFS` 结尾（NeoGeo CD 的卷标习惯，如 SAMURAI_RPG_VFS）；
        /// 3) 前 8 MB 出现 "NEO-GEO"/"NEOGEO"（部分盘）。
        /// </summary>
        private static bool LooksLikeNeoGeoCd(string path)
        {
            string name = Path.GetFileName(path) ?? "";
            if (name.StartsWith("neocd_", StringComparison.OrdinalIgnoreCase)) return true;
            string dataFile = PrimaryDataFile(path);
            if (dataFile == null || !File.Exists(dataFile)) return false;
            try
            {
                using (FileStream fs = File.OpenRead(dataFile))
                {
                    byte[] b = new byte[8 * 1024 * 1024];
                    int n = fs.Read(b, 0, b.Length);
                    string s = Encoding.ASCII.GetString(b, 0, n);
                    if (s.IndexOf("NEO-GEO", StringComparison.Ordinal) >= 0 ||
                        s.IndexOf("NEOGEO", StringComparison.Ordinal) >= 0)
                    {
                        return true;
                    }
                    /* Mode1/2352 的 PVD：16*2352 + 16；Mode1/2048：16*2048。 */
                    long pvd = 16L * 2352 + 16;
                    if (b.Length > pvd + 72 && s.Substring((int)pvd + 1, 5) == "CD001")
                    {
                        string volId = s.Substring((int)pvd + 40, 32).TrimEnd(' ', '\0');
                        if (volId.EndsWith("_VFS", StringComparison.OrdinalIgnoreCase)) return true;
                    }
                    long pvd2048 = 16L * 2048;
                    if (b.Length > pvd2048 + 72 && s.Substring((int)pvd2048 + 1, 5) == "CD001")
                    {
                        string volId = s.Substring((int)pvd2048 + 40, 32).TrimEnd(' ', '\0');
                        if (volId.EndsWith("_VFS", StringComparison.OrdinalIgnoreCase)) return true;
                    }
                    return false;
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>PS3 光盘：根目录有 PS3_DISC.SFB、卷标/系统区带 "PS3VOLUME"。</summary>
        private static bool LooksLikePlayStation3(string path)
        {
            try
            {
                using (FileStream fs = File.OpenRead(path))
                {
                    byte[] b = new byte[8 * 1024 * 1024];
                    int n = fs.Read(b, 0, b.Length);
                    string s = Encoding.ASCII.GetString(b, 0, n);
                    return s.IndexOf("PS3VOLUME", StringComparison.Ordinal) >= 0 ||
                        s.IndexOf("PS3_DISC.SFB", StringComparison.Ordinal) >= 0;
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// NGC 光盘头：0x1C 处大端 0xC2339F3D（所有 GC/Wii 盘都有）。
        /// </summary>
        private static bool LooksLikeGameCubeIso(string path)
        {
            return MagicAt(path, 0x1C, new byte[] { 0xC2, 0x33, 0x9F, 0x3D });
        }

        /// <summary>Wii 盘在 0x18 处大端 0x5D1C9EA3；GC 盘这里是 0。</summary>
        private static bool LooksLikeWiiIso(string path)
        {
            return MagicAt(path, 0x18, new byte[] { 0x5D, 0x1C, 0x9E, 0xA3 });
        }

        private static bool MagicAt(string path, long offset, byte[] magic)
        {
            try
            {
                using (FileStream fs = File.OpenRead(path))
                {
                    fs.Seek(offset, SeekOrigin.Begin);
                    byte[] b = new byte[magic.Length];
                    if (fs.Read(b, 0, b.Length) != b.Length) return false;
                    for (int i = 0; i < b.Length; i++)
                    {
                        if (b[i] != magic[i]) return false;
                    }
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>cue/ccd 指向的数据文件；.iso/.img 自己就是数据文件。</summary>
        private static string PrimaryDataFile(string path)
        {
            try
            {
                string ext = Extension(path);
                if (ext == ".cue")
                {
                    string text = File.ReadAllText(path, Encoding.UTF8);
                    int f = text.IndexOf("FILE ", StringComparison.OrdinalIgnoreCase);
                    if (f < 0) return null;
                    int q1 = text.IndexOf('"', f);
                    if (q1 < 0) return null;
                    int q2 = text.IndexOf('"', q1 + 1);
                    if (q2 < 0) return null;
                    return Path.Combine(Path.GetDirectoryName(path) ?? "",
                        text.Substring(q1 + 1, q2 - q1 - 1));
                }
                if (ext == ".ccd")
                {
                    return Path.ChangeExtension(path, ".img");
                }
                return path;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>MDX 是 Daemon Tools 容器：64 字节头 + 数据。按盘面标识判断 SS / PS。</summary>
        private static RetroPlatform SniffMdx(string path)
        {
            try
            {
                using (FileStream fs = File.OpenRead(path))
                {
                    fs.Seek(64, SeekOrigin.Begin);
                    byte[] b = new byte[8 * 1024 * 1024];
                    int n = fs.Read(b, 0, b.Length);
                    string s = Encoding.ASCII.GetString(b, 0, n);
                    if (s.IndexOf("SEGA SEGASATURN", StringComparison.Ordinal) >= 0)
                    {
                        return RetroPlatform.SS;
                    }
                    if (s.IndexOf("BOOT2", StringComparison.Ordinal) >= 0)
                    {
                        /* PS2 的 SYSTEM.CNF 是 BOOT2 = cdrom0:\…；PS1 只有 BOOT = … */
                        return RetroPlatform.PS2;
                    }
                    if (s.IndexOf("PLAYSTATION", StringComparison.Ordinal) >= 0 ||
                        s.IndexOf("PS-X EXE", StringComparison.Ordinal) >= 0)
                    {
                        return RetroPlatform.PS;
                    }
                }
            }
            catch
            {
            }
            /* 本项目最早的 MDX 样本是 PS1 数据 ISO，没标识时按 PS 处理。 */
            return RetroPlatform.PS;
        }

        /// <summary>.m3u 是多盘索引；按第一张盘的 cue 判断机种（当前只有 SS 用 m3u）。</summary>
        private static RetroPlatform SniffM3u(string path)
        {
            try
            {
                string dir = Path.GetDirectoryName(Path.GetFullPath(path)) ?? "";
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = raw.Trim().Trim('\uFEFF');
                    if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                    string ext = Path.GetExtension(line);
                    /* X68000 的软盘/硬盘镜像列表（.dim/.xdf/.hdm/.hdf/.d88…）先判 */
                    if (string.Equals(ext, ".dim", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(ext, ".xdf", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(ext, ".hdm", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(ext, ".hdf", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(ext, ".d88", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(ext, ".88d", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(ext, ".2hd", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(ext, ".dup", StringComparison.OrdinalIgnoreCase))
                    {
                        return RetroPlatform.X68000;
                    }
                    string cue = Path.Combine(dir, line);
                    if (LooksLikeSaturn(cue)) return RetroPlatform.SS;
                    if (LooksLikePlayStation(cue)) return RetroPlatform.PS;
                    if (LooksLikeWiiIso(cue)) return RetroPlatform.Wii;
                    if (LooksLikeGameCubeIso(cue)) return RetroPlatform.GameCube;
                    break;
                }
            }
            catch
            {
            }
            return RetroPlatform.SS;
        }

        /// <summary>
        /// PS1 光盘区域：从数据轨前 8 MB 里找 SYSTEM.CNF 的 BOOT 行（如 "cdrom:\SLPM_861.92"），
        /// 按 4 位产品号前缀判断；找不到返回空字符串（交给核心自动判断）。
        /// </summary>
        public static string Ps1Region(string path)
        {
            try
            {
                string dataFile = PrimaryDataFile(path);
                if (dataFile == null || !File.Exists(dataFile)) return "";
                string text;
                using (FileStream fs = File.OpenRead(dataFile))
                {
                    byte[] b = new byte[8 * 1024 * 1024];
                    int n = fs.Read(b, 0, b.Length);
                    text = Encoding.ASCII.GetString(b, 0, n);
                }
                Match m = Regex.Match(text,
                    @"(SLPS|SLPM|SCPS|SCPM|SIPS|SIPM|PAPX|PCPX|SLUS|SCUS|LSP|SLES|SCES)[_-][0-9]{3}\.?[0-9]{2}",
                    RegexOptions.IgnoreCase);
                if (!m.Success) return "";
                string prefix = m.Groups[1].Value.ToUpperInvariant();
                if (prefix == "SLUS" || prefix == "SCUS" || prefix == "LSP") return "ntsc-u";
                if (prefix == "SLES" || prefix == "SCES") return "pal";
                return "ntsc-j";
            }
            catch
            {
                return "";
            }
        }
        public static string Extension(string path)
        {
            try
            {
                return Path.GetExtension(path ?? "").ToLowerInvariant();
            }
            catch
            {
                return "";
            }
        }

        private static RetroPlatform Sniff(string path)
        {
            try
            {
                byte[] head = ReadHead(path);
                if (head != null && head.Length >= 0x134 && IsGbLogo(head))
                {
                    return GbModel(head);
                }
                // GBA 卡带头：0x04 起是 ARM 跳转 + 任天堂 logo 的首字节
                if (head != null && head.Length >= 0x08 && head[4] == 0x24 && head[5] == 0xFF
                    && head[6] == 0xAE && head[7] == 0x51)
                {
                    return RetroPlatform.GBA;
                }
            }
            catch
            {
            }
            return RetroPlatform.GBA;
        }

        /// <summary>.gb 也可能是 CGB 兼容/专用卡（0x143 = 0x80/0xC0）。</summary>
        private static RetroPlatform SniffGb(string path)
        {
            try
            {
                byte[] head = ReadHead(path);
                if (head != null && head.Length >= 0x134 && IsGbLogo(head))
                {
                    return GbModel(head);
                }
            }
            catch
            {
            }
            return RetroPlatform.GB;
        }

        private static RetroPlatform GbModel(byte[] head)
        {
            if (head.Length > 0x143)
            {
                byte cgb = head[0x143];
                if (cgb == 0x80 || cgb == 0xC0)
                {
                    return RetroPlatform.GBC;
                }
            }
            return RetroPlatform.GB;
        }

        private static byte[] ReadHead(string path)
        {
            using (FileStream fs = File.OpenRead(path))
            {
                byte[] head = new byte[0x150];
                int n = fs.Read(head, 0, head.Length);
                if (n == head.Length)
                {
                    return head;
                }
                byte[] trimmed = new byte[n];
                Array.Copy(head, trimmed, n);
                return trimmed;
            }
        }

        private static bool IsGbLogo(byte[] b)
        {
            byte[] logo = new byte[]
            {
                0xCE, 0xED, 0x66, 0x66, 0xCC, 0x0D, 0x00, 0x0B, 0x03, 0x73, 0x00, 0x83,
                0x00, 0x0C, 0x00, 0x0D, 0x00, 0x08, 0x11, 0x1F, 0x88, 0x89, 0x00, 0x0E,
                0xDC, 0xCC, 0x6E, 0xE6, 0xDD, 0xDD, 0xD9, 0x99, 0xBB, 0xBB, 0x67, 0x63,
                0x6E, 0x0E, 0xEC, 0xCC, 0xDD, 0xDC, 0x99, 0x9F, 0xBB, 0xB9, 0x33, 0x3E
            };
            for (int i = 0; i < logo.Length; i++)
            {
                if (b[0x104 + i] != logo[i])
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// 内存区名字。地址来自核心通过 SET_MEMORY_MAPS 发来的 descriptor.start，
        /// 两个平台的地址空间不同，不能共用一张表。
        /// </summary>
        public static string RegionName(RetroPlatform platform, uint addr)
        {
            if (IsGbFamily(platform))
            {
                switch (addr)
                {
                    case 0x0000: return "ROM0";
                    case 0x4000: return "ROM1";
                    case 0x8000: return "VRAM";
                    case 0xA000: return "SRAM";
                    case 0xC000: return "WRAM0";
                    case 0xD000: return "WRAM1";
                    case 0xFE00: return "OAM";
                    case 0xFF00: return "IO";
                    case 0xFF80: return "HRAM";
                    case 0xFFFF: return "IE";
                    default:
                        if (addr >= 0x10000 && addr < 0x12000)
                        {
                            return "WRAM2-7";
                        }
                        return string.Format("0x{0:X4}", addr);
                }
            }

            if (platform == RetroPlatform.NDS)
            {
                switch (addr)
                {
                    case 0x01000000: return "ITCM";
                    case 0x02000000: return "MainRAM";
                    case 0x03000000: return "SharedWRAM";
                    case 0x04000000: return "IO";
                    case 0x05000000: return "PALETTE";
                    case 0x06000000: return "VRAM";
                    case 0x07000000: return "OAM";
                    default: return string.Format("0x{0:X8}", addr);
                }
            }

            if (platform == RetroPlatform.PSP)
            {
                switch (addr)
                {
                    case 0x00010000: return "Scratchpad";
                    case 0x04000000: return "VRAM";
                    case 0x08800000: return "MainRAM";
                    default: return string.Format("0x{0:X8}", addr);
                }
            }

            if (platform == RetroPlatform.N64)
            {
                switch (addr)
                {
                    case 0x80000000: return "RDRAM";
                    case 0xA4000000: return "SP_DMEM";
                    case 0xA4001000: return "SP_IMEM";
                    case 0xA4040000: return "SP_REGS";
                    case 0xA4300000: return "MI_REGS";
                    case 0xA4400000: return "PI_REGS";
                    case 0xA4500000: return "RI_REGS";
                    case 0xA4600000: return "SI_REGS";
                    case 0xA4700000: return "VI_REGS";
                    case 0xA4800000: return "AI_REGS";
                    default: return string.Format("0x{0:X8}", addr);
                }
            }

            if (platform == RetroPlatform.GameCube || platform == RetroPlatform.Wii)
            {
                switch (addr)
                {
                    case 0x80000000: return "MEM1";
                    case 0x90000000: return "MEM2";
                    default: return string.Format("0x{0:X8}", addr);
                }
            }

            if (platform == RetroPlatform.PS2)
            {
                switch (addr)
                {
                    case 0x00000000: return "EE_RAM";
                    case 0x00100000: return "EE_RAM2";
                    case 0x1C000000: return "IOP_RAM";
                    case 0x1FC00000: return "BIOS";
                    case 0x70000000: return "EE_SCRATCH";
                    default: return string.Format("0x{0:X8}", addr);
                }
            }

            if (platform == RetroPlatform.Xbox)
            {
                switch (addr)
                {
                    case 0x00000000: return "RAM";
                    case 0x80000000: return "RAM_MIRROR";
                    case 0xF0000000: return "FLASH";
                    default: return string.Format("0x{0:X8}", addr);
                }
            }

            if (platform == RetroPlatform.MSX)
            {
                switch (addr)
                {
                    case 0x00000000: return "VRAM";
                    case 0x0000C000: return "RAM";
                    case 0x0000F000: return "STACK";
                    default: return string.Format("0x{0:X8}", addr);
                }
            }
            if (platform == RetroPlatform.NeoGeo)
            {
                switch (addr)
                {
                    case 0x00000000: return "P_ROM";
                    case 0x00100000: return "WORK_RAM";
                    case 0x00300000: return "PALETTE";
                    case 0x00340000: return "VRAM";
                    default: return string.Format("0x{0:X8}", addr);
                }
            }
            if (platform == RetroPlatform.GameGear || platform == RetroPlatform.MasterSystem)
            {
                switch (addr)
                {
                    case 0x0000C000: return "RAM";
                    default: return string.Format("0x{0:X8}", addr);
                }
            }
            if (platform == RetroPlatform.NGPC)
            {
                switch (addr)
                {
                    case 0x00004000: return "RAM";
                    default: return string.Format("0x{0:X8}", addr);
                }
            }

            switch (addr)
            {
                case 0x02000000: return "EWRAM";
                case 0x03000000: return "IWRAM";
                case 0x05000000: return "PALETTE";
                case 0x06000000: return "VRAM";
                case 0x07000000: return "OAM";
                default: return string.Format("0x{0:X8}", addr);
            }
        }
    }
}
