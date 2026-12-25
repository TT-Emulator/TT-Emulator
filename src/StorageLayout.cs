using System;
using System.Collections.Generic;
using System.IO;

namespace RetroTool
{
    /// <summary>
    /// 统一的存放布局（2026-11-29 第十一轮存储整理）：
    ///   cores\&lt;机种全称&gt;\core\*.dll      核心
    ///   cores\&lt;机种全称&gt;\bios\...         BIOS / 固件
    ///   saves\&lt;机种全称&gt;\...              存档
    /// 机种文件夹统一用全称（含厂商），不再用 NES/SFC/MD 这类缩写。
    /// 旧布局（cores\*.dll、system\、saves\Native\...、saves\MemoryCards\...）只读回退，见各 Legacy* 方法。
    /// </summary>
    internal static class StorageLayout
    {
        public static string BaseDir { get { return AppDomain.CurrentDomain.BaseDirectory; } }
        public static string CoresRoot { get { return Path.Combine(BaseDir, "cores"); } }
        public static string SavesRoot { get { return Path.Combine(BaseDir, "saves"); } }
        public static string LegacySystemRoot { get { return Path.Combine(BaseDir, "system"); } }

        // ---- 机种全称 ----
        public const string GameBoy = "NINTENDO_GAME_BOY";
        public const string GameBoyColor = "NINTENDO_GAME_BOY_COLOR";
        public const string GameBoyAdvance = "NINTENDO_GAME_BOY_ADVANCE";
        public const string NintendoDs = "NINTENDO_DS";
        public const string Nintendo3Ds = "NINTENDO_3DS";
        public const string NintendoEntertainmentSystem = "NINTENDO_ENTERTAINMENT_SYSTEM";
        public const string SuperNintendo = "SUPER_NINTENDO_ENTERTAINMENT_SYSTEM";
        public const string Nintendo64 = "NINTENDO_64";
        public const string NintendoGameCube = "NINTENDO_GAMECUBE";
        public const string NintendoWii = "NINTENDO_WII";
        public const string SegaMegaDrive = "SEGA_MEGA_DRIVE";
        public const string SegaSaturn = "SEGA_SATURN";
        public const string NecPcEngine = "NEC_PC_ENGINE";
        public const string NecPcEngineCd = "NEC_PC_ENGINE_CD";
        public const string SonyPlayStation = "SONY_PLAYSTATION";
        public const string SonyPlayStation2 = "SONY_PLAYSTATION_2";
        public const string SonyPlayStationPortable = "SONY_PLAYSTATION_PORTABLE";
        public const string SonyPlayStation3 = "SONY_PLAYSTATION_3";
        public const string SonyPlayStationVita = "SONY_PLAYSTATION_VITA";
        public const string MicrosoftXbox = "MICROSOFT_XBOX";
        public const string MicrosoftXbox360 = "MICROSOFT_XBOX_360";
        public const string Msx = "MSX";
        public const string SharpX68000 = "SHARP_X68000";
        public const string SnkNeoGeo = "SNK_NEO_GEO";
        public const string SnkNeoGeoPocketColor = "SNK_NEO_GEO_POCKET_COLOR";
        public const string SegaGameGear = "SEGA_GAME_GEAR";
        public const string SegaMasterSystem = "SEGA_MASTER_SYSTEM";
        public const string SegaDreamcast = "SEGA_DREAMCAST";
        public const string NintendoWiiU = "NINTENDO_WII_U";
        public const string BandaiWonderSwan = "BANDAI_WONDERSWAN";
        public const string Arcade = "ARCADE";
        public const string ThreeDo = "3DO";
        public const string Atari2600 = "ATARI_2600";
        public const string NokiaNGage = "NOKIA_NGAGE";

        /// <summary>核心/BIOS 目录按“机种家族”分；PCE 与 PCE CD 共用一个核心/BIOS 目录。</summary>
        public static string CoreFolder(string platformId)
        {
            switch ((platformId ?? "").ToLowerInvariant())
            {
                case "gbc": return GameBoy;
                case "gba": return GameBoyAdvance;
                case "nds": return NintendoDs;
                case "3ds": return Nintendo3Ds;
                case "psp": return SonyPlayStationPortable;
                case "nes": return NintendoEntertainmentSystem;
                case "snes": return SuperNintendo;
                case "md": return SegaMegaDrive;
                case "pce": return NecPcEngine;
                case "ps": return SonyPlayStation;
                case "ps2": return SonyPlayStation2;
                case "ps3": return SonyPlayStation3;
                case "psv": return SonyPlayStationVita;
                case "xbox": return MicrosoftXbox;
                case "x360": return MicrosoftXbox360;
                case "msx": return Msx;
                case "x68000": return SharpX68000;
                case "neogeo": return SnkNeoGeo;
                case "arcade": return Arcade;
                case "ngp": return SnkNeoGeoPocketColor;
                case "ws": return BandaiWonderSwan;
                case "gg": return SegaGameGear;
                case "sms": return SegaMasterSystem;
                case "dc": return SegaDreamcast;
                case "wiiu": return NintendoWiiU;
                case "ss": return SegaSaturn;
                case "n64": return Nintendo64;
                case "gc": return NintendoGameCube;
                /* Wii 与 NGC 共用 Dolphin 核心和 Sys 资源。 */
                case "wii": return NintendoGameCube;
                case "3do": return ThreeDo;
                case "atari2600": return Atari2600;
                case "ngage": return NokiaNGage;
                default: return (platformId ?? "unknown").ToUpperInvariant();
            }
        }

        /// <summary>存档目录按具体机种分：GB/GBC 分、PCE 与 PCE CD 分。</summary>
        public static string SaveFolder(RetroPlatform platform)
        {
            switch (platform)
            {
                case RetroPlatform.GB: return GameBoy;
                case RetroPlatform.GBC: return GameBoyColor;
                case RetroPlatform.GBA: return GameBoyAdvance;
                case RetroPlatform.NDS: return NintendoDs;
                case RetroPlatform.ThreeDS: return Nintendo3Ds;
                case RetroPlatform.PSP: return SonyPlayStationPortable;
                case RetroPlatform.FC: return NintendoEntertainmentSystem;
                case RetroPlatform.SFC: return SuperNintendo;
                case RetroPlatform.MD: return SegaMegaDrive;
                case RetroPlatform.Pce: return NecPcEngine;
                case RetroPlatform.PceCd: return NecPcEngineCd;
                case RetroPlatform.PS: return SonyPlayStation;
                case RetroPlatform.PS2: return SonyPlayStation2;
                case RetroPlatform.PS3: return SonyPlayStation3;
                case RetroPlatform.PSV: return SonyPlayStationVita;
                case RetroPlatform.Xbox: return MicrosoftXbox;
                case RetroPlatform.Xbox360: return MicrosoftXbox360;
                case RetroPlatform.MSX: return Msx;
                case RetroPlatform.X68000: return SharpX68000;
                case RetroPlatform.NeoGeo: return SnkNeoGeo;
                case RetroPlatform.Arcade: return Arcade;
                case RetroPlatform.NGPC: return SnkNeoGeoPocketColor;
                case RetroPlatform.WonderSwan: return BandaiWonderSwan;
                case RetroPlatform.GameGear: return SegaGameGear;
                case RetroPlatform.MasterSystem: return SegaMasterSystem;
                case RetroPlatform.Dreamcast: return SegaDreamcast;
                case RetroPlatform.WiiU: return NintendoWiiU;
                case RetroPlatform.SS: return SegaSaturn;
                case RetroPlatform.N64: return Nintendo64;
                case RetroPlatform.GameCube: return NintendoGameCube;
                case RetroPlatform.Wii: return NintendoWii;
                case RetroPlatform.ThreeDo: return ThreeDo;
                case RetroPlatform.Atari2600: return Atari2600;
                case RetroPlatform.NGage: return NokiaNGage;
                default: return platform.ToString().ToUpperInvariant();
            }
        }

        public static string CoreDir(string platformId)
        {
            return Path.Combine(CoresRoot, CoreFolder(platformId), "core");
        }

        public static string BiosDir(string platformId)
        {
            return Path.Combine(CoresRoot, CoreFolder(platformId), "bios");
        }

        public static string PlatformSaveRoot(RetroPlatform platform)
        {
            return Path.Combine(SavesRoot, SaveFolder(platform));
        }

        /// <summary>存档用的游戏文件夹名：直接取 ROM 文件名（只替换 Windows 非法字符），保留中文。</summary>
        public static string GameFolder(string gameName)
        {
            return SaveManager.Sanitize(gameName);
        }

        public static string GameSaveDir(RetroPlatform platform, string gameName)
        {
            return Path.Combine(PlatformSaveRoot(platform), GameFolder(gameName));
        }

        /// <summary>记忆卡类机种：整机一个卡文件（按真机样式）。</summary>
        public static bool IsCardPlatform(RetroPlatform platform)
        {
            return platform == RetroPlatform.PS || platform == RetroPlatform.SS || platform == RetroPlatform.PceCd ||
                platform == RetroPlatform.Dreamcast;
        }

        public static string CardFileName(RetroPlatform platform)
        {
            switch (platform)
            {
                case RetroPlatform.PS: return "memorycard1.mcd";
                case RetroPlatform.SS: return "memorycard1.sav";
                case RetroPlatform.PceCd: return "memorycard1.sav";
                case RetroPlatform.Dreamcast: return "memorycard1.vmu";
                default: return "memorycard1.sav";
            }
        }

        /// <summary>卡容量：PS1 128 KB；Saturn 内置后备内存 32 KB；PCE CD 备份内存 2 KB。</summary>
        public static int CardSize(RetroPlatform platform)
        {
            switch (platform)
            {
                case RetroPlatform.PS: return 128 * 1024;
                case RetroPlatform.SS: return 32 * 1024;
                case RetroPlatform.PceCd: return 2 * 1024;
                case RetroPlatform.Dreamcast: return 128 * 1024;
                default: return 0;
            }
        }

        public static string CardPath(RetroPlatform platform)
        {
            return Path.Combine(PlatformSaveRoot(platform), CardFileName(platform));
        }

        /// <summary>3DS 的 Azahar user 目录（nand/sdmc/sysdata 都在这下面）。</summary>
        public static string ThreeDsUserDir
        {
            get { return Path.Combine(PlatformSaveRoot(RetroPlatform.ThreeDS), "user"); }
        }

        /// <summary>PSP 的整张 Memory Stick 根目录。</summary>
        public static string PspMemoryStickDir
        {
            get { return Path.Combine(PlatformSaveRoot(RetroPlatform.PSP), "memorystick1"); }
        }

        public static string EnsureCard(RetroPlatform platform, out bool created)
        {
            string p = CardPath(platform);
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            created = false;
            int size = CardSize(platform);
            if (size <= 0) return p;
            if (!File.Exists(p))
            {
                File.WriteAllBytes(p, new byte[size]);
                created = true;
                return p;
            }
            long len = new FileInfo(p).Length;
            if (len == size) return p;
            /* 尺寸不对：备份后重建，避免把坏卡当 SaveRAM 载入。 */
            File.Copy(p, p + ".invalid_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), true);
            File.WriteAllBytes(p, new byte[size]);
            created = true;
            return p;
        }

        // ---- 旧布局（只读/迁移用） ----
        public static string LegacyNativeDir(RetroPlatform platform, string gameName)
        {
            return Path.Combine(SavesRoot, "Native", Platforms.Name(platform), SaveManager.Sanitize(gameName));
        }

        public static string LegacyPsCardPath
        {
            get { return Path.Combine(SavesRoot, "MemoryCards", "PS", "ps-card1.mcd"); }
        }

        public static IEnumerable<string> LegacyCorePaths(string baseName)
        {
            yield return Path.Combine(CoresRoot, baseName + ".dll");
        }
    }
}
