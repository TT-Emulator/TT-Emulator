using System;

namespace RetroTool
{
    /// <summary>
    /// 一个机种在“设置 → 机种选项卡”里的定义。加新机种只改这张表 + 对应选项卡的内容，
    /// 不要在 MainForm / SystemSettingsForm 里写 if (platform == ...)。
    /// </summary>
    internal sealed class PlatformDef
    {
        /// <summary>稳定 id（设置键前缀、选项卡查找都用它，不要本地化）。</summary>
        public readonly string Id;

        /// <summary>短标题（菜单/状态栏用）。</summary>
        public readonly string Label;

        /// <summary>全称（设置左侧栏第一排）。</summary>
        public readonly string FullName;

        /// <summary>是否已经接入核心：已接入的选项卡才能调选项/运行；未接入只显示规划说明。</summary>
        public readonly bool Supported;

        /// <summary>未接入时的说明文字。</summary>
        public readonly string Note;

        public PlatformDef(string id, string label, string fullName, bool supported, string note)
        {
            Id = id;
            Label = label;
            FullName = fullName;
            Supported = supported;
            Note = note;
        }
    }

    /// <summary>
    /// 机种表：决定设置窗口里有哪些选项卡、运行 ROM 时锁定哪一个。
    /// 顺序就是选项卡顺序（先总设置，再按用户给的机种清单）。
    /// </summary>
    internal static class PlatformRegistry
    {
        public const string GeneralId = "general";
        public const string GbcId = "gbc";
        public const string GbaId = "gba";
        public const string NdsId = "nds";
        public const string ThreeDsId = "3ds";
        public const string PspId = "psp";
        public const string FcId = "nes";
        public const string SfcId = "snes";
        public const string MdId = "md";
        public const string PceId = "pce";
        public const string SsId = "ss";

        private const string Planned =
            "尚未接入该机种的核心（规划中）。\r\n\r\n" +
            "接入后，这个机种专属的设置会出现在本页；未载入 ROM 时可以先调，" +
            "载入该机种的 ROM 后就只能改这一页（其它机种页锁定，避免改错核心）。";

        public static readonly PlatformDef[] Platforms = new PlatformDef[]
        {
            new PlatformDef("msx",     "MSX",        "MSX (MSX2 / Turbo R)",           false, Planned),
            new PlatformDef("x68000",  "X68000",     "Sharp X68000",                   false, Planned),
            new PlatformDef("nes",     "FC/NES",     "Nintendo Famicom / NES",         true,
                "FC/NES 用 Mesen 核心（cores\\mesen_libretro.dll，备用 FCEUmm），原生支持 1P/2P 双手柄。\r\n" +
                "FC 1P 有 A/B/Start/Select；FC 2P 手柄没有 Select，按键设置里不会出现 Select。\r\n" +
                "FDS 磁碟机游戏需要 cores\\NINTENDO_ENTERTAINMENT_SYSTEM\\bios\\disksys.rom（可选，普通 .nes 不需要）。"),
            new PlatformDef("snes",    "SFC/SNES",   "Super Famicom / SNES",           true,
                "SFC/SNES 用 Snes9x 核心（cores\\snes9x_libretro.dll），原生支持 1P/2P。\r\n" +
                "两套手柄都是 A/B/X/Y + L/R + Start/Select；不需要 BIOS。"),
            new PlatformDef("md",      "MD",         "Sega Mega Drive / Genesis",      true,
                "MD/Genesis 用 Genesis Plus GX 核心（cores\\genesis_plus_gx_libretro.dll），原生支持 1P/2P。\r\n" +
                "默认按 6 键手柄：A/B/C/X/Y/Z/Mode + Start；MD 手柄没有 Select。\r\n"),
            new PlatformDef("pce",     "PCE/CD",     "NEC PC Engine / TurboGrafx-16 (+ CD-ROM²)", true,
                "PCE 用 Beetle PCE（cores\\mednafen_pce_libretro.dll），HuCard 与 CD-ROM²/Super CD-ROM² 共用。\r\n" +
                "HuCard：.pce / .sgx；CD：.cue / .ccd（.bin 作为音轨放同一目录）。\r\n" +
                "CD 需要 cores\\NEC_PC_ENGINE\\bios\\syscard3.pce（Super CD-ROM² BIOS）；没有 BIOS 时 HuCard 仍可运行。\r\n" +
                "原生支持 1P/2P；6 键手柄暂未单列。"),
            new PlatformDef("ss",      "SS",         "Sega Saturn",                    true,
                "SS（世嘉土星）用 Beetle Saturn 核心（cores\\mednafen_saturn_libretro.dll）。\r\n" +
                "需要 BIOS：cores\\SEGA_SATURN\\bios\\sega_101.bin（日版）或 cores\\SEGA_SATURN\\bios\\mpr-17933.bin（美/欧版），各 512 KB。\r\n" +
                "镜像：.cue+.bin / .ccd+.img / .iso / .m3u；.chd 先转 CUE；.mdx 打开时会询问是否转换。\r\n" +
                "手柄按键：A/B/C/X/Y/Z + L/R + Start/Mode（Mode 在按键设置里显示为 Select）。\r\n" +
                "游戏 BGM/音效在数据轨（SD\\*.PCM）；盘上的 CD 音轨只有一张警告轨（放进 CD 机才会播），不影响游戏声音。"),
            new PlatformDef("ps",      "PS",         "Sony PlayStation",               true,
                "PS1 支持 PCSX-ReARMed / Beetle PSX / SwanStation，本页可选择核心；支持 Cue+Bin / CCD+IMG / ISO。\r\n" +
                "需要 cores\\SONY_PLAYSTATION\\bios\\scph5501.bin（美版）、scph5500.bin（日版）或 scph5502.bin（欧版）BIOS。\r\n" +
                "原生 1P/2P；原生存档写入本页管理的 128KB 记忆卡文件。"),
            new PlatformDef(GbcId,     "GB/C",       "Game Boy / Game Boy Color",      true,
                "GB 卡按 DMG 跑、GBC 卡按 CGB 跑（与“GBA 里插 GB 卡”一致）。\r\n" +
                "机型可以强制成 SGB/CGB/AGB；调色板只影响非彩色的 GB 卡。\r\n" +
                "这些选项在载入 ROM 时读取，改完需要重新打开 ROM 生效。"),
            new PlatformDef(GbaId,     "GBA",        "Game Boy Advance",               true,
                "GBA 用 cores\\NINTENDO_GAME_BOY_ADVANCE\\bios\\gba_bios.bin 播开机画面（版权 BIOS 自备）。\r\n" +
                "联机线设置在“工具 → 联机…”，需要每次载入 ROM 前生效。\r\n" +
                "单卡下载（multiboot）属于 GBA 专属能力，入口在“工具”菜单。"),
            new PlatformDef("nds",     "NDS",        "Nintendo DS",                    true,
                "NDS 用 melonDS 核心（cores\\melonDS_libretro.dll），画面是上下双屏 256×384。\r\n" +
                "BIOS 可选：cores\\NINTENDO_DS\\bios\\bios7.bin / bios9.bin / firmware.bin（没有时用 FreeBIOS）。\r\n" +
                "倒带因状态文件太大（约 6.5 MB/次）暂不支持；即时存档/读档可用。\r\n" +
                "触摸：鼠标点画面即可（下屏），需要十字键时按方向键。"),
            new PlatformDef("psp",     "PSP",        "PlayStation Portable",           true,
                "PSP 用 PPSSPP 核心（cores\\ppsspp_libretro.dll），需要显卡 OpenGL；画面 480×272 单屏。\r\n" +
                "核心资源：把 PPSSPP 的 assets 放到 cores\\SONY_PLAYSTATION_PORTABLE\\bios\\PPSSPP\\（缺了核心会提示 Core system files missing）。\r\n" +
                "倒带不支持（状态约 80 MB/次）；即时存档可用但文件很大。\r\n" +
                "存档由核心写进 memstick 目录（saves\\Native\\PSP\\<游戏>\\），不是前端 .sav。\r\n" +
                "本版先把“能加载、出画面、按键/摇杆、存档目录”打通，PSP 页的设置项后续补。"),
            new PlatformDef("3ds",     "3DS",        "Nintendo 3DS",                   true,
                "3DS 用 Azahar/Citra 核心（cores\\azahar_libretro.dll，找不到再试 citra/panda3ds），需要显卡 OpenGL。\r\n" +
                "系统数据：把 Citra/Azahar 的 sysdata 放到 cores\\NINTENDO_3DS\\bios\\sysdata\\（共享字体），否则部分游戏起不来。\r\n" +
                "倒带不支持（状态极大）；即时存档是否可用取决于核心。\r\n" +
                "画面是上下双屏（上屏 400×240、下屏 320×240），触摸点下屏。"),
            new PlatformDef("psv",     "PSV",        "PlayStation Vita",               false, Planned),
            new PlatformDef("neogeo",  "NeoGeo",     "SNK Neo Geo AES",                false, Planned),
            new PlatformDef("ngp",     "NGP/C",      "Neo Geo Pocket / Color",         false, Planned),
            new PlatformDef("ws",      "WS/C",       "Bandai WonderSwan / Color",      false, Planned),
        };

        /// <summary>当前运行的平台对应哪个机种选项卡。</summary>
        public static string TabIdFor(RetroPlatform platform)
        {
            switch (platform)
            {
                case RetroPlatform.GB:
                case RetroPlatform.GBC:
                    return GbcId;
                case RetroPlatform.GBA:
                    return GbaId;
                case RetroPlatform.NDS:
                    return NdsId;
                case RetroPlatform.ThreeDS:
                    return ThreeDsId;
                case RetroPlatform.PSP:
                    return PspId;
                case RetroPlatform.FC:
                    return FcId;
                case RetroPlatform.SFC:
                    return SfcId;
                case RetroPlatform.MD:
                    return MdId;
                case RetroPlatform.Pce:
                case RetroPlatform.PceCd:
                    return PceId;
                case RetroPlatform.PS:
                    return "ps";
                case RetroPlatform.SS:
                    return SsId;
                default:
                    return GbaId;
            }
        }

        public static PlatformDef Find(string id)
        {
            for (int i = 0; i < Platforms.Length; i++)
            {
                if (string.Equals(Platforms[i].Id, id, StringComparison.Ordinal))
                {
                    return Platforms[i];
                }
            }
            return null;
        }
    }
}
