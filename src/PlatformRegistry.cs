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
        public const string N64Id = "n64";
        public const string GcId = "gc";
        public const string Ps2Id = "ps2";
        public const string XboxId = "xbox";
        public const string MsxId = "msx";
        public const string X68000Id = "x68000";
        public const string NeoGeoId = "neogeo";
        public const string ArcadeId = "arcade";
        public const string GgId = "gg";
        public const string SmsId = "sms";
        public const string DcId = "dc";
        public const string NgpId = "ngp";
        public const string WiiuId = "wiiu";
        public const string Ps3Id = "ps3";
        public const string X360Id = "x360";
        public const string PsvId = "psv";
        public const string WsId = "ws";
        public const string ThreeDoId = "3do";
        public const string Atari2600Id = "atari2600";
        public const string NGageId = "ngage";

        private const string Planned =
            "尚未接入该机种的核心（规划中）。\r\n\r\n" +
            "接入后，这个机种专属的设置会出现在本页；未载入 ROM 时可以先调，" +
            "载入该机种的 ROM 后就只能改这一页（其它机种页锁定，避免改错核心）。";

        public static readonly PlatformDef[] Platforms = new PlatformDef[]
        {
            new PlatformDef("msx",     "MSX",        "MSX (MSX2 / Turbo R)",           true,
                "MSX 固定用 fMSX 核心（cores\\MSX\\core\\fmsx_libretro.dll）。\r\n" +
                "BIOS 放 cores\\MSX\\bios\\：MSX.ROM / MSX2.ROM / MSX2P.ROM / DISK.ROM 等（fMSX 的 ROM 可直接用，已随附本机一份）。\r\n" +
                "ROM：.mx1 / .mx2 / .rom / .dsk / .cas；不需要额外设置就能进游戏。\r\n" +
                "手柄：十字键 + 2 个触发键（A/B = Trigger 1/2）；标准摇杆没有 Start/Select。"),
            new PlatformDef("x68000",  "X68000",     "Sharp X68000",                   true,
                "X68000 用 PX68K 核心（cores\\SHARP_X68000\\core\\px68k_libretro.dll）。\r\n" +
                "BIOS：cores\\SHARP_X68000\\bios\\iplrom.dat + cgrom.dat（需自备；缺了核心会拒绝启动）；载入时临时镜像到 keropi\\，退出清理（sram.dat 保留）。\r\n" +
                "镜像：.xdf / .hdm / .hdf / .d88 / .2hd（软盘/硬盘）；键盘游戏为主，标准摇杆只有 TRG1/TRG2，没有 Start/Select。"),
            new PlatformDef("neogeo",  "NEOGEO",     "SNK NeoGeo (AES/MVS) + NeoGeo CD", true,
                "NEOGEO 用 FBNeo 核心（cores\\SNK_NEO_GEO\\core\\fbneo_libretro.dll）。\r\n" +
                "NeoGeo CD：.cue + .bin（本页保留）；街机 ROM 的 .zip 统一走“街机”页（同一个 FBNeo 核心）。\r\n" +
                "手柄：A/B/C/D 四键（RetroPad A/B/X/Y）+ Start/Select，原生 1P/2P。\r\n" +
                "本机已随附 neogeo.zip 与一张 NeoGeo CD 测试盘（三国志英杰传 RPG 中文版）。"),
            new PlatformDef("arcade",  "街机",       "Arcade（街机基板合集）",          true,
                "街机统一用 FBNeo 核心（cores\\SNK_NEO_GEO\\core\\fbneo_libretro.dll，和 NEOGEO 共用一份），\r\n" +
                "一个核心覆盖 CPS1/2/3、NeoGeo、IGS PGM（三国战记/西游释厄传/傲剑狂刀）、PGM2（三国战纪3 等）、\r\n" +
                "Cave、Toaplan、Konami、Sega System 16/18/24、Taito、Data East 等 2D 街机基板。\r\n" +
                "ROM：.zip / .7z 的 romset。**不要改压缩包文件名**（核心靠它认游戏）；拖进来或文件-打开即可，前端不需要你选基板。\r\n" +
                "BIOS：NeoGeo 游戏要 neogeo.zip，IGS PGM/PGM2 要 pgm.zip，Sega 系统 23 要 skns.zip；\r\n" +
                "放 cores\\ARCADE\\bios\\（项目里已有的 neogeo.zip 会自动从 SNK_NEO_GEO 复制过来）。\r\n" +
                "按键：摇杆 + 开始 + 投币 + 1~8 号键（真机双排：上排 1/2/3/4，下排 5/6/7/8）。\r\n" +
                "载入后按核心报告的实际按键数自动映射：3 键=1/2/3，6 键=1/2/3/5/6/7。"),
            new PlatformDef("gg",      "GG",         "Sega Game Gear",                 true,
                "Game Gear 复用 Genesis Plus GX 核心（cores\\SEGA_GAME_GEAR\\core\\genesis_plus_gx_libretro.dll）。\r\n" +
                "ROM：.gg；不需要 BIOS（可选 sms_bios.bin 只影响 Master System）。\r\n" +
                "手柄：1/2 两键 + START（START 在主机本体上）；GG 没有 2P。"),
            new PlatformDef("sms",     "SMS",        "Sega Master System / Mark III",  true,
                "SMS（日版 Mark III）复用 Genesis Plus GX 核心（cores\\SEGA_MASTER_SYSTEM\\core\\genesis_plus_gx_libretro.dll）。\r\n" +
                "ROM：.sms；不需要 BIOS。\r\n" +
                "手柄：1/2 键 + Start；原生 1P/2P（SMS 是两个手柄口）。\r\n" +
                "Mark III 与 SMS 是同一套硬件（日本叫 Mark III），ROM 通用。"),
            new PlatformDef("ngp",     "NGPC",       "SNK NeoGeo Pocket / Pocket Color", true,
                "NGPC 用 Beetle NeoPop（cores\\SNK_NEO_GEO_POCKET_COLOR\\core\\mednafen_ngp_libretro.dll）。\r\n" +
                "ROM：.ngp / .ngc；BIOS 可选（ngp.bin / ngc.bin，不放也能玩）。\r\n" +
                "手柄：A/B + OPTION（OPTION 就是 Start/暂停）；没有 Select。"),
            new PlatformDef("wiiu",    "WiiU",       "Nintendo Wii U（Cemu）",          true,
                "Wii U 用 Cemu 核心（cores\\NINTENDO_WII_U\\core\\cemu_libretro.dll），需要 OpenGL。\r\n" +
                "镜像：.wud / .wux / .wua / .rpx；刷机文件/密钥/系统标题需自备（Cemu 首次运行会要）。\r\n" +
                "手柄：GamePad/Pro —— ABXY + L/R + ZL/ZR + L3/R3 + ＋/－（Cemu 核心：＋=Start、－=Select）。\r\n" +
                "这类重机种倒带关闭、即时存档很大；性能与兼容性后续慢慢调。"),
            new PlatformDef("ps3",     "PS3",        "Sony PlayStation 3（RPCS3）",     true,
                "PS3 用 RPCS3 核心（cores\\SONY_PLAYSTATION_3\\core\\rpcs3_libretro.dll），需要 OpenGL/Vulkan。\r\n" +
                "内容：.iso / .pkg；**需要 PS3 固件**（PS3UPDAT.PUP，放进 cores\\SONY_PLAYSTATION_3\\bios\\），体积很大、需自备。\r\n" +
                "手柄：DualShock 3 —— △○×□ + L1/R1/L2/R2/L3/R3 + 双摇杆 + Start/Select。\r\n" +
                "重机种：倒带关闭。"),
            new PlatformDef("x360",    "X360",       "Microsoft Xbox 360（Xenia）",     true,
                "Xbox 360 用 Xenia-edge 核心（cores\\MICROSOFT_XBOX_360\\core\\xenia_edge_libretro.dll），需要 OpenGL。\r\n" +
                "内容：.xex / .iso；HDD/系统文件可选，多数游戏可直接启动。\r\n" +
                "重机种：倒带关闭。"),
            new PlatformDef("psv",     "PSV",        "Sony PlayStation Vita（Vita3K）", true,
                "PS Vita 用 Vita3K 核心（cores\\SONY_PLAYSTATION_VITA\\core\\vita3k_libretro.dll），需要 OpenGL。\r\n" +
                "内容：.vpk；**需要 Vita 固件**（放在存档/系统目录，首次运行会要），需自备。\r\n" +
                "手柄：掌机本体 △○×□ + L/R（只有两个肩键）+ 双摇杆 + Start/Select；**没有 L2/R2，摇杆不可按下（没有 L3/R3）**。\r\n" +
                "重机种：倒带关闭。"),
            new PlatformDef("nes",     "FC/NES",     "Nintendo Famicom / NES",         true,
                "FC/NES 固定用 Mesen 核心（cores\\mesen_libretro.dll），原生支持 1P/2P 双手柄。\r\n" +
                "FC 1P 有 A/B/Start/Select；Famicom 2P 真机只有 A/B（没有 Start/Select，带麦克风），按键设置按这个走。\r\n" +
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
                "手柄按键：A/B/C + X/Y/Z + L/R + Start；标准手柄没有 Select、也没有 Mode（Mode 只在 3D Control Pad 上）。\r\n" +
                "游戏 BGM/音效在数据轨（SD\\*.PCM）；盘上的 CD 音轨只有一张警告轨（放进 CD 机才会播），不影响游戏声音。"),
            new PlatformDef("ps",      "PS",         "Sony PlayStation",               true,
                "PS1 固定用 Beetle PSX 核心（cores\\SONY_PLAYSTATION\\core\\mednafen_psx_libretro.dll）；支持 Cue+Bin / CCD+IMG / ISO。\r\n" +
                "需要 cores\\SONY_PLAYSTATION\\bios\\scph5501.bin（美版）、scph5500.bin（日版）或 scph5502.bin（欧版）BIOS。\r\n" +
                "原生 1P/2P；DualShock —— △○×□ + L1/R1/L2/R2/L3/R3 + 双摇杆 + Start/Select。\r\n" +
                "原生存档写入本页管理的 128KB 记忆卡文件。"),
            new PlatformDef(N64Id,     "N64",        "Nintendo 64",                    true,
                "N64 用 ParaLLEl N64 / Mupen64Plus-Next 核心，默认走 **软件渲染（Angrylion，精确、4:3 640×240 活动画面）**。\r\n" +
                "不需要 BIOS；ROM 支持 .n64 / .z64 / .v64 / .ndd（16 MB 卡带）。\r\n" +
                "手柄：A/B + Z（扳机）+ L/R + 十字键 + 左摇杆；C 按键用右摇杆（键盘默认小键盘 8/5/4/6）。\r\n" +
                "即时存档约 16.8 MB/份；倒带 1 秒一个快照。"),
            new PlatformDef(GcId,      "NGC/WII",   "Nintendo GameCube / Wii",        true,                "NGC/Wii 用 Dolphin 核心（cores\\NINTENDO_GAMECUBE\\core\\dolphin_libretro.dll），需要显卡 OpenGL 3.3。\r\n" +
                "必须安装 Dolphin 的 Sys 目录：cores\\NINTENDO_GAMECUBE\\bios\\dolphin-emu\\Sys\\（取自 Dolphin 官方包 Data/Sys，约 5 MB）。\r\n" +
                "镜像：.iso / .gcm / .rvz / .wbfs / .ciso / .gcz / .wad / .dol；.iso 按 0x1C 的 GC 盘标志识别。\r\n" +
                "手柄：GC 布局 A/B/X/Y + Z（独立数字键）+ L/R 模拟扳机（半按 L3/R3）+ 十字键 + 左摇杆 + C 摇杆（右摇杆）。\r\n" +
                "Wii 目前按 GC 手柄/经典手柄方式映射，Wiimote 体感/指针尚未接入。"),
            new PlatformDef(Ps2Id,     "PS2",        "Sony PlayStation 2",             true,
                "PS2 固定用 PCSX2（ParaLLEl PS2）核心；默认 OpenGL 硬件渲染（也可在专业核心选项里改 Software）。\r\n" +
                "需要 PS2 BIOS（4 MB）：cores\\SONY_PLAYSTATION_2\\bios\\scph39001.bin（美）/ scph50003.bin（欧）/ scph10000.bin（日）；载入时临时镜像到 pcsx2\\bios\\。\r\n" +
                "镜像：.iso / .cso / .zso / .chd / .cue；.iso 按 SYSTEM.CNF 里的 BOOT2 判 PS2（不会再误判成 PS1）。\r\n" +
                "手柄：DualShock 2 —— ○×△□ + L1/R1/L2/R2/L3/R3 + 十字键 + 左右双摇杆；1P/2P。\r\n" +
                "即时存档约 46 MB/份；倒带关闭。"),
            new PlatformDef(XboxId,    "XBOX",       "Microsoft Xbox（初代）",          true,
                "初代 Xbox 用 xemu 核心（cores\\MICROSOFT_XBOX\\core\\xemu_libretro.dll），默认 OpenGL 渲染。\r\n" +
                "必须自备（版权文件）：cores\\MICROSOFT_XBOX\\bios\\mcpx_1.0.bin（512 B）和 Flash BIOS（Complex_4627v1.03.bin，256 KB/1 MB）；设置页“添加 BIOS…”可导入，载入时临时镜像到 xemu\\。\r\n" +
                "硬盘镜像在 saves\\MICROSOFT_XBOX\\hdd\\；设置页“新建硬盘镜像…”由核心直接生成，不复制进 cores\\。\r\n" +
                "镜像：.iso / .xiso；手柄：A/B/X/Y + White/Black + 左右扳机 + 十字键 + 左右摇杆 + Start/Back。\r\n" +
                "缺 MCPX/BIOS 时核心会拒绝载入，设置页会显示缺哪个文件。"),
            new PlatformDef(GbcId,     "GB/C",       "Game Boy / Game Boy Color",      true,
                "GB 卡按 DMG 跑、GBC 卡按 CGB 跑（与“GBA 里插 GB 卡”一致）。\r\n" +
                "机型可以强制成 SGB/CGB/AGB；调色板只影响非彩色的 GB 卡。\r\n" +
                "这些选项在载入 ROM 时读取，改完需要重新打开 ROM 生效。"),
            new PlatformDef(GbaId,     "GBA",        "Game Boy Advance",               true,
                "GBA 用 cores\\NINTENDO_GAME_BOY_ADVANCE\\bios\\gba_bios.bin 播开机画面（版权 BIOS 自备）。\r\n" +
                "联机线设置在“工具 → 联机…”，需要每次载入 ROM 前生效。\r\n" +
                "单卡下载（multiboot）属于 GBA 专属能力，入口在“工具”菜单。"),
            new PlatformDef("nds",     "NDS",        "Nintendo DS",                    true,
                "NDS 固定用 melonDS DS 核心（cores\\NINTENDO_DS\\core\\melondsds_libretro.dll），单机与联机同一个；画面是上下双屏 256×384。\r\n" +
                "BIOS 可选：cores\\NINTENDO_DS\\bios\\bios7.bin / bios9.bin / firmware.bin（没有时用 FreeBIOS）。\r\n" +
                "即时存档/读档可用；倒带按核心能力与设置页说明为准（状态较大）。\r\n" +
                "触摸：鼠标点画面即可（下屏），需要十字键时按方向键。"),
            new PlatformDef("psp",     "PSP",        "PlayStation Portable",           true,
                "PSP 用 PPSSPP 核心（cores\\ppsspp_libretro.dll），需要显卡 OpenGL；画面 480×272 单屏。\r\n" +
                "核心资源：把 PPSSPP 的 assets 放到 cores\\SONY_PLAYSTATION_PORTABLE\\bios\\PPSSPP\\（缺了核心会提示 Core system files missing）。\r\n" +
                "倒带不支持（状态约 80 MB/次）；即时存档可用但文件很大。\r\n" +
                "存档由核心写进 memstick 目录（saves\\Native\\PSP\\<游戏>\\），不是前端 .sav。\r\n" +
                "本版先把“能加载、出画面、按键/摇杆、存档目录”打通，PSP 页的设置项后续补。"),
            new PlatformDef("3ds",     "3DS",        "Nintendo 3DS",                   true,
                "3DS 固定用 Azahar 核心（cores\\NINTENDO_3DS\\core\\azahar_libretro.dll），需要显卡 OpenGL。\r\n" +
                "系统数据：把 Citra/Azahar 的 sysdata 放到 cores\\NINTENDO_3DS\\bios\\sysdata\\（共享字体），否则部分游戏起不来。\r\n" +
                "倒带支持 ttrewind2 快速快照；即时存档是否可用取决于核心。\r\n" +
                "画面是上下双屏（上屏 400×240、下屏 320×240），触摸点下屏。\r\n" +
                "手柄：Azahar 默认 New 3DS —— ABXY + L/R + ZL/ZR + Start/Select + Circle Pad + C 摇杆 + 6 轴\r\n" +
                "（把核心选项 citra_is_new_3ds 改成 Old 3DS 后，ZL/ZR 与 C 摇杆就不存在）。"),
            new PlatformDef("dc",      "DC",         "Sega Dreamcast",                 true,
                "Dreamcast 用 Flycast 核心（cores\\SEGA_DREAMCAST\\core\\flycast_libretro.dll），默认 OpenGL。\r\n" +
                "BIOS（可选）：cores\\SEGA_DREAMCAST\\bios\\dc_boot.bin（2 MB）+ dc_flash.bin（128 KB）；载入时临时镜像到 bios\\dc\\，退出清理。\r\n" +
                "没有 BIOS 时自动改用核心的 HLE BIOS（兼容性略差，但能跑 homebrew/部分游戏）。\r\n" +
                "镜像：.gdi / .cdi / .cue（GD-ROM）；手柄：A/B/X/Y + L/R 扳机 + 十字键 + 摇杆；1P/2P。"),
            new PlatformDef("ws",      "WS/C",       "Bandai WonderSwan / Color",      true,
                "WonderSwan 用 Beetle WonderSwan 核心（cores\\BANDAI_WONDERSWAN\\core\\mednafen_wswan_libretro.dll）。\r\n" +
                "ROM：.ws / .wsc / .pc2；**不需要 BIOS**（核心内置 HLE 引导，单色 WS 与 WonderSwan Color 共用）。\r\n" +
                "手柄：十字键 + A/B + START（START 在主机本体上）；真机没有 Select，也没有 L/R。\r\n" +
                "原生 1P；即时存档/读档与倒带都可用（状态很小，倒带 5 次/秒）。"),
            new PlatformDef(ThreeDoId, "3DO",        "3DO Interactive Multiplayer",     true,
                "3DO 用 Opera 核心（cores\\3DO\\core\\opera_libretro.dll）。\r\n" +
                "镜像：.iso / .cue + .bin / .chd / .bin。.chd 若是 LZMA/CD 压缩，识别盘面特征需要程序目录/tools 下的 chdman.exe（已随附）；没有则先转 CUE/BIN。\r\n" +
                "需要自备 BIOS（版权文件）：cores\\3DO\\bios\\ 放 panafz1.bin / panafz10.bin / goldstar.bin 等任选其一；\r\n" +
                "日版游戏另需 Kanji ROM（panafz1-kanji.bin 等）。没有 BIOS 时 Opera 用内置 Opera Boot 启动（兼容性可能较差）。\r\n" +
                "装好原版 BIOS 后，前端默认把它下发给核心选项 opera_bios（可在“专业核心选项”改选内置 Boot 或其它型号）。\r\n" +
                "真机手柄：十字键 + A/B/C + L/R 肩键 + P（Play/Pause）+ X（Stop）。\r\n" +
                "原生 1P/2P（Opera 的 Active Devices 选项；PBUS 扩展链最多 8 人，本版只做 2P）。\r\n" +
                "即时存档/读档和倒带可用；NVRAM 按游戏写 .srm。"),
            new PlatformDef(Atari2600Id, "ATARI 2600", "Atari 2600 (VCS)",               true,
                "Atari 2600 固定用 Stella 核心（cores\\ATARI_2600\\core\\stella_libretro.dll）。\r\n" +
                "ROM：.a26 / .bin（2K~32K 标准卡带）/ .rom；**不需要 BIOS**。\r\n" +
                "原生 1P/2P：CX40 摇杆（8 向 + 开火）；主机面板开关 Game Select、Game Reset、\r\n" +
                "左/右难度 A/B、彩色/黑白，在 1P 按键页设置（2P 只有方向 + 开火，开关在主机上）。\r\n" +
                "即时存档/读档与倒带可用（核心无电池存档）。\r\n" +
                "Paddles / Driving / Keyboard 等特殊控制器本版未做成按键页动作。"),
            new PlatformDef(NGageId, "N-GAGE", "Nokia N-Gage", true,
                "Nokia N-Gage 用 EKA2L1 libretro 核心（cores\\NOKIA_NGAGE\\core\\eka2l1_libretro.dll），需要 OpenGL 3.3。\r\n" +
                "内容：.n-gage / .sis / .sisx / 含 system/apps 的 .zip 游戏包。\r\n" +
                "需要自备固件：cores\\NOKIA_NGAGE\\bios\\SYM.ROM（NEM-4，约 17.8 MB），\r\n" +
                "载入前自动镜像到 eka2l1\\firmware\\（子目录临时；devices/drives 长期数据保留）。\r\n" +
                "真机按键：十字键 + 中央 OK + 数字键 0~9 + * + # + 左右软键 + 通话/结束/菜单/清除键。\r\n" +
                "1P；核心不支持即时存档/倒带（菜单会禁用）。"),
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
                case RetroPlatform.N64:
                    return N64Id;
                case RetroPlatform.GameCube:
                case RetroPlatform.Wii:
                    return GcId;
                case RetroPlatform.PS2:
                    return Ps2Id;
                case RetroPlatform.Xbox:
                    return XboxId;
                case RetroPlatform.MSX:
                    return MsxId;
                case RetroPlatform.X68000:
                    return X68000Id;
                case RetroPlatform.NeoGeo:
                    return NeoGeoId;
                case RetroPlatform.Arcade:
                    return ArcadeId;
                case RetroPlatform.GameGear:
                    return GgId;
                case RetroPlatform.MasterSystem:
                    return SmsId;
                case RetroPlatform.Dreamcast:
                    return DcId;
                case RetroPlatform.NGPC:
                    return NgpId;
                case RetroPlatform.WiiU:
                    return WiiuId;
                case RetroPlatform.PS3:
                    return Ps3Id;
                case RetroPlatform.Xbox360:
                    return X360Id;
                case RetroPlatform.PSV:
                    return PsvId;
                case RetroPlatform.WonderSwan:
                    return WsId;
                case RetroPlatform.ThreeDo:
                    return ThreeDoId;
                case RetroPlatform.Atari2600:
                    return Atari2600Id;
                case RetroPlatform.NGage:
                    return NGageId;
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
