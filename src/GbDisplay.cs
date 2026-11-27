using System;

namespace RetroTool
{
    /// <summary>
    /// GB/GBC 的画面选项：机型与默认调色板。
    ///
    /// 取值必须和核心的 libretro 选项**逐字节一致**（核心用 strcmp 比较）：
    ///   - 机型：mgba_gb_model（libretro_core_options.h，Autodetect/Game Boy/Super Game Boy/
    ///     Game Boy Color/Game Boy Advance）；
    ///   - 调色板：mgba_gb_colors（名字由核心用 GBColorPresetList() 在运行时填充，
    ///     来源是 src/gb/overrides.c 的 _colorPresets，共 54 个）。
    ///
    /// 注意：调色板名里有 ↑↓←→（UTF-8 三字节），前端必须按 UTF-8 传给核心，
    /// 用系统 ANSI 码页（GBK）编码会对不上、核心静默不生效。
    /// </summary>
    internal static class GbDisplay
    {
        /// <summary>“按卡带自动”：GB 卡用 DMG、GBC 卡用 CGB（与“GBA 里插 GB 卡”一致）。</summary>
        public const string AutoModel = "Auto";

        public static readonly string[] ModelValues =
        {
            AutoModel,
            "Game Boy",
            "Super Game Boy",
            "Game Boy Color",
            "Game Boy Advance"
        };

        public static readonly string[] ModelLabels =
        {
            "按卡带自动（GB→Game Boy / GBC→Game Boy Color）",
            "Game Boy（DMG）",
            "Super Game Boy（SGB，256×224 + 边框）",
            "Game Boy Color（CGB）",
            "Game Boy Advance（AGB）"
        };

        public const string DefaultPalette = "Grayscale";

        /// <summary>与 mGBA src/gb/overrides.c 的 _colorPresets 顺序、拼写完全一致。</summary>
        public static readonly string[] Palettes =
        {
            "Grayscale",
            "DMG Green",
            "GB Pocket",
            "GB Light",
            "GBC Brown ↑",
            "GBC Red ↑A",
            "GBC Dark Brown ↑B",
            "GBC Pale Yellow ↓",
            "GBC Orange ↓A",
            "GBC Yellow ↓B",
            "GBC Blue ←",
            "GBC Dark Blue ←A",
            "GBC Gray ←B",
            "GBC Green →",
            "GBC Dark Green →A",
            "GBC Reverse →B",
            "SGB 1-A", "SGB 1-B", "SGB 1-C", "SGB 1-D", "SGB 1-E", "SGB 1-F", "SGB 1-G", "SGB 1-H",
            "SGB 2-A", "SGB 2-B", "SGB 2-C", "SGB 2-D", "SGB 2-E", "SGB 2-F", "SGB 2-G", "SGB 2-H",
            "SGB 3-A", "SGB 3-B", "SGB 3-C", "SGB 3-D", "SGB 3-E", "SGB 3-F", "SGB 3-G", "SGB 3-H",
            "SGB 4-A", "SGB 4-B", "SGB 4-C", "SGB 4-D", "SGB 4-E", "SGB 4-F", "SGB 4-G", "SGB 4-H"
        };

        /// <summary>机型选择 → 传给核心的 mgba_gb_model 值。</summary>
        public static string ResolveModel(string choice, RetroPlatform platform)
        {
            if (!string.IsNullOrEmpty(choice) && choice != AutoModel)
            {
                return choice;
            }
            return platform == RetroPlatform.GBC ? "Game Boy Color" : "Game Boy";
        }

        public static int ModelIndex(string choice)
        {
            int i = Array.IndexOf(ModelValues, choice);
            return i < 0 ? 0 : i;
        }

        public static int PaletteIndex(string name)
        {
            int i = Array.IndexOf(Palettes, name);
            return i < 0 ? 0 : i;
        }

        public static bool IsKnownModel(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            return Array.IndexOf(ModelValues, value) >= 0;
        }

        public static bool IsKnownPalette(string name)
        {
            return !string.IsNullOrEmpty(name) && Array.IndexOf(Palettes, name) >= 0;
        }
    }
}
