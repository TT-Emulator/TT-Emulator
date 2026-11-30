using System;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// Wii U / PS3 / PSV / Xbox 360 的“系统文件”检测（2026-11-30）。
    ///
    /// 四个核心都把数据放在 <c>cores\&lt;机种&gt;\bios\&lt;核心子目录&gt;\</c>（由前端下发的 system 目录）：
    ///   Cemu    → bios\Cemu\（keys.txt、titles；加密盘还需要自己的 key）
    ///   RPCS3   → bios\rpcs3\（PS3UPDAT.PUP 放这里，首次载入内容时自动装进 dev_flash）
    ///   Vita3K  → bios\vita3k\（PSVUPDAT.PUP 放这里，下次启动自动安装）
    ///   Xenia   → bios\Xenia-Edge\（不需要固件）
    ///
    /// 这些固件都是版权文件，程序不提供、也不下载；这里只负责**发现**和**给出准确路径**。
    /// </summary>
    internal static class FirmwareCheck
    {
        public static bool AppliesTo(string platformId)
        {
            string id = (platformId ?? "").ToLowerInvariant();
            return id == "ps3" || id == "psv" || id == "wiiu" || id == "x360";
        }

        public static string SubDir(string platformId)
        {
            switch ((platformId ?? "").ToLowerInvariant())
            {
                case "wiiu": return "Cemu";
                case "ps3": return "rpcs3";
                case "psv": return "vita3k";
                case "x360": return "Xenia-Edge";
                default: return null;
            }
        }

        public static string Root(string platformId)
        {
            string sub = SubDir(platformId);
            return sub == null ? null : Path.Combine(StorageLayout.BiosDir(platformId), sub);
        }

        public static void EnsureFolders(string platformId)
        {
            string root = Root(platformId);
            if (root == null) return;
            try { Directory.CreateDirectory(root); } catch { }
        }

        /// <summary>状态：ready / pending（固件包已放好、待首次载入安装）/ missing / nofw。</summary>
        public static string State(string platformId)
        {
            string id = (platformId ?? "").ToLowerInvariant();
            string root = Root(id);
            if (root == null) return "nofw";
            if (id == "x360") return "nofw";
            if (id == "ps3")
            {
                if (CountFiles(Path.Combine(root, "dev_flash")) > 0) return "ready";
                if (File.Exists(Path.Combine(root, "PS3UPDAT.PUP")) || File.Exists(Path.Combine(root, "ps3updat.pup"))) return "pending";
                return "missing";
            }
            if (id == "psv")
            {
                if (CountFiles(Path.Combine(root, "os0")) > 0 || CountFiles(Path.Combine(root, "vs0")) > 0) return "ready";
                /* 官方文件名有 PSVUPDAT.PUP（完整固件）和 PSP2UPDAT.PUP（包源）两种，核心两个都认。 */
                if (Directory.Exists(root) && Directory.GetFiles(root, "*.pup").Length > 0) return "pending";
                return "missing";
            }
            if (id == "wiiu")
            {
                string keys = Path.Combine(root, "keys.txt");
                if (!File.Exists(keys)) return "missing";
                return HasUserWiiUKey(keys) ? "ready" : "pending";
            }
            return "nofw";
        }

        public static bool Ready(string platformId)
        {
            string state = State(platformId);
            return state == "ready" || state == "nofw";
        }

        /// <summary>设置页的多行状态。</summary>
        public static string StatusText(string platformId)
        {
            string id = (platformId ?? "").ToLowerInvariant();
            string root = Root(id) ?? "";
            string state = State(id);
            StringBuilder sb = new StringBuilder();
            switch (id)
            {
                case "ps3":
                    sb.AppendLine("系统文件（" + root + "）：");
                    sb.AppendLine(state == "ready"
                        ? "  dev_flash ✔ 已安装（" + CountFiles(Path.Combine(root, "dev_flash")) + " 个文件）"
                        : state == "pending"
                            ? "  PS3UPDAT.PUP ✔ 已放好，首次载入游戏时会自动安装到 dev_flash"
                            : "  dev_flash ✘ 未安装（需要 PS3UPDAT.PUP，版权固件请自备）");
                    sb.Append("  游戏：.iso / .pkg（PKG 安装也需要固件）");
                    break;
                case "psv":
                    sb.AppendLine("系统文件（" + root + "）：");
                    sb.AppendLine(state == "ready"
                        ? "  固件 ✔ 已安装（os0/vs0 已生成）"
                        : state == "pending"
                            ? "  PSVUPDAT.PUP ✔ 已放好，下次启动自动安装"
                            : "  固件 ✘ 未安装（把 PSVUPDAT.PUP 放到上面这个目录）");
                    sb.Append("  游戏：.vpk");
                    break;
                case "wiiu":
                    sb.AppendLine("系统目录（" + root + "）：");
                    sb.AppendLine(state == "ready"
                        ? "  keys.txt ✔ 已填用户键"
                        : state == "pending"
                            ? "  keys.txt 只有示例键（加密盘需要自己填 Wii U 共同键 / 同名 .key）"
                            : "  keys.txt ✘ 缺失（核心首次启动会自动生成模板）");
                    sb.Append("  游戏：.wud/.wux/.wua/.rpx；MLC/系统标题由 Cemu 自己维护");
                    break;
                case "x360":
                    sb.AppendLine("系统文件（" + root + "）：");
                    sb.AppendLine("  ✔ 不需要固件/系统文件");
                    sb.Append("  游戏：.xex / .iso");
                    break;
                default:
                    sb.Append("（这个机种没有系统文件检测）");
                    break;
            }
            return sb.ToString();
        }

        /// <summary>标题栏/载入失败对话框用的一句话。</summary>
        public static string Hint(string platformId)
        {
            string id = (platformId ?? "").ToLowerInvariant();
            string root = Root(id) ?? "";
            switch (id)
            {
                case "ps3":
                    return "PS3 固件未安装：把 PS3UPDAT.PUP 放到 " + root + "\\，首次载入游戏时会自动安装";
                case "psv":
                    return "PSV 固件未安装：把 PSVUPDAT.PUP 放到 " + root + "\\，下次启动自动安装";
                case "wiiu":
                    return "Wii U：加密盘的 disc key 放到密钥库 " + WiiUKeyLibrary.Path + "（载入时自动同步给 Cemu），或同名 .key";
                default:
                    return "";
            }
        }

        /// <summary>设置页底部的说明（含“为什么不能自带”）。</summary>
        public static string Guideline(string platformId)
        {
            string id = (platformId ?? "").ToLowerInvariant();
            if (id == "ps3")
            {
                return "PS3 固件是索尼版权文件，本程序不提供、不下载。\r\n" +
                    "从索尼官网下载 PS3UPDAT.PUP（约 200 MB），放进上面的 rpcs3\\ 目录；\r\n" +
                    "首次载入 .iso/.pkg 时核心会自动安装（画面显示 Installing firmware，等它装完）。";
            }
            if (id == "psv")
            {
                return "Vita 固件是索尼版权文件，本程序不提供、不下载。\r\n" +
                    "把 PSVUPDAT.PUP 放进上面的 vita3k\\ 目录，下次启动自动安装（os0/vs0 生成后即为已安装）。\r\n" +
                    "没有固件时核心会提示 Firmware missing，多数 .vpk 无法运行。";
            }
            if (id == "wiiu")
            {
                return "Cemu 需要 Wii U 的 disc key（或每个加密盘同名 .key），这属于版权数据，本程序不提供。\r\n" +
                    "本程序的密钥库是 " + WiiUKeyLibrary.Path + "，载入 .wux/.wud 前会自动同步给 Cemu 的 keys.txt。\r\n" +
                    "示例键不能解密真实游戏；.wua 通常自带标题键，但仍可能需要共同键。\r\n" +
                    "MLC（系统标题/存档）由 Cemu 在首次运行后自己建立。";
            }
            if (id == "x360")
            {
                return "Xbox 360（Xenia）不需要固件/BIOS；能直接读 .xex 和 .iso。\r\n" +
                    "兼容性取决于游戏本身：部分游戏黑屏/卡死，属于 Xenia 的已知问题，不是缺文件。";
            }
            return "";
        }

        private static int CountFiles(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) return 0;
                return Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Length;
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>keys.txt 里是否有“非示例”的 32 位十六进制键。</summary>
        private static bool HasUserWiiUKey(string path)
        {
            try
            {
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = (raw ?? "").Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int hash = line.IndexOf('#');
                    string key = (hash >= 0 ? line.Substring(0, hash) : line).Trim();
                    if (key.Length != 32) continue;
                    bool hex = true;
                    foreach (char c in key)
                    {
                        if (!Uri.IsHexDigit(c)) { hex = false; break; }
                    }
                    if (!hex) continue;
                    string lower = line.ToLowerInvariant();
                    if (lower.Contains("example")) continue;   // Cemu 自带的示例键
                    return true;
                }
            }
            catch { }
            return false;
        }
    }
}
