using System;
using System.IO;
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
            return platform == RetroPlatform.FC || platform == RetroPlatform.SFC ||
                platform == RetroPlatform.MD || platform == RetroPlatform.Pce ||
                platform == RetroPlatform.PceCd || platform == RetroPlatform.PS ||
                platform == RetroPlatform.SS;
        }
        /// <summary>所有机种都支持倒带；快照间隔按机种状态大小调整（见 RewindRate）。</summary>
        public static bool SupportsRewind(RetroPlatform platform)
        {
            return true;
        }

        /// <summary>每秒保存几张倒带快照：轻量机种 5/s；PS/SS 1/s；NDS 2/s；3DS/PSP 1/s。</summary>
        public static int RewindRate(RetroPlatform platform)
        {
            switch (platform)
            {
                case RetroPlatform.PS:
                case RetroPlatform.SS:
                case RetroPlatform.ThreeDS:
                case RetroPlatform.PSP:
                    return 1;
                case RetroPlatform.NDS:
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
                platform == RetroPlatform.NDS || platform == RetroPlatform.ThreeDS ||
                platform == RetroPlatform.PSP;
            if (!heavy) return 1;
            int rate = Math.Max(1, RewindRate(platform));
            return Math.Max(1, 60 / rate);
        }

        public static string RomFilter
        {
            get
            {
                return "GBA / GB / NDS / 3DS / PSP / FC / SFC / MD / PCE / PS / SS ROM|*.gba;*.agb;*.gb;*.gbc;*.sgb;*.nds;*.ids;*.dsi;*.3ds;*.cci;*.cxi;*.cia;*.app;*.iso;*.cso;*.pbp;*.elf;*.prx;*.chd;*.nes;*.fds;*.unf;*.sfc;*.smc;*.fig;*.swc;*.md;*.gen;*.smd;*.bin;*.pce;*.sgx;*.cue;*.ccd;*.img;*.mdx;*.m3u|" +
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
                || ext == ".mdx" || ext == ".m3u";
        }

        /// <summary>扩展名优先；没有扩展名时看 ROM 头（拖文件进来也能判断）。</summary>
        public static RetroPlatform Detect(string path)
        {
            string ext = Extension(path);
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
            if (ext == ".cue" || ext == ".ccd" || ext == ".img")
            {
                if (LooksLikeSaturn(path))
                {
                    return RetroPlatform.SS;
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
            if (ext == ".md" || ext == ".gen" || ext == ".smd" || ext == ".bin")
            {
                return RetroPlatform.MD;
            }
            if (ext == ".iso" && LooksLikeSaturn(path))
            {
                return RetroPlatform.SS;
            }
            if (ext == ".iso" && LooksLikePlayStation(path))
            {
                return RetroPlatform.PS;
            }
            if (ext == ".iso" || ext == ".cso" || ext == ".pbp" || ext == ".elf" || ext == ".prx" || ext == ".chd")
            {
                return RetroPlatform.PSP;
            }
            if (ext == ".gba" || ext == ".agb")
            {
                return RetroPlatform.GBA;
            }
            return Sniff(path);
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
                    byte[] b = new byte[256 * 1024];
                    int n = fs.Read(b, 0, b.Length);
                    string s = Encoding.ASCII.GetString(b, 0, n);
                    if (s.IndexOf("SEGA SEGASATURN", StringComparison.Ordinal) >= 0)
                    {
                        return RetroPlatform.SS;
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
                    string cue = Path.Combine(dir, line);
                    if (LooksLikeSaturn(cue)) return RetroPlatform.SS;
                    if (LooksLikePlayStation(cue)) return RetroPlatform.PS;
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
