using System;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// PS1 的 2048 字节数据镜像（.iso / MODE1/2048 的 cue）在 PCSX-ReARMed / Beetle PSX 上会被
    /// “CheckCdrom: missing lic sector?” 拒绝，BIOS 直接进 CD PLAYER——PS1 核心的防拷校验要求
    /// 2352/扇区的 Mode2/Form1 扇区结构。这里把 2048 镜像展开成合成的 Mode2/2352 镜像
    /// （sync + MSF + mode=2 + subheader + 2048 数据 + 有效 EDC + ECC P/Q），
    /// 缓存到 saves\Cache\PS1\<游戏>\，只生成一次。
    /// EDC/ECC 算法按 Neill Corlett 的 ECM/eccedc.c（GPL）移植；2026-12-20 起 Beetle PSX
    /// 也能通过扇区校验（此前 EDC/ECC 全 0 只有 PCSX 不校验时能用）。
    /// 源已经是 2352 的 cue、或带多条音轨的 cue 不动（后者展开会丢音轨）。
    /// </summary>
    internal static class Ps1IsoAdapter
    {
        private static int Bcd(int v) { return ((v / 10) << 4) | (v % 10); }

        /// <summary>返回可直接给核心载入的路径（原路径或缓存 cue）。失败时返回原路径。</summary>
        public static string Prepare(string romPath, string cacheRoot, Action<string> progress)
        {
            try
            {
                string dataFile;
                if (!TryGetSingleDataFile(romPath, out dataFile)) return romPath;
                if (dataFile == null || !File.Exists(dataFile)) return romPath;
                long len = new FileInfo(dataFile).Length;
                if (len <= 0 || len % 2048 != 0) return romPath;

                string name = Path.GetFileNameWithoutExtension(romPath);
                string dir = Path.Combine(cacheRoot, "Cache", "PS1", SaveManager.Sanitize(name));
                Directory.CreateDirectory(dir);
                string bin = Path.Combine(dir, "disc.bin");
                string cue = Path.Combine(dir, "disc.cue");
                /* v2：旧缓存是零 EDC/ECC（Beetle 拒绝）；stamp 加版本号让旧缓存自动重建。 */
                string stamp = "v2-edc-ecc|" + dataFile + "|" + len + "|" + File.GetLastWriteTimeUtc(dataFile).Ticks;
                string stampFile = Path.Combine(dir, "source.txt");
                if (File.Exists(bin) && File.Exists(cue) && File.Exists(stampFile))
                {
                    try
                    {
                        if (File.ReadAllText(stampFile, Encoding.UTF8) == stamp) return cue;
                    }
                    catch
                    {
                    }
                }

                if (progress != null)
                {
                    progress("首次载入：把 2048 数据镜像展开成 PS1 2352 镜像（约 " +
                        (len / (1024 * 1024)) + " MB，只需一次）…");
                }
                Convert(dataFile, bin);
                File.WriteAllText(cue,
                    "FILE \"disc.bin\" BINARY\r\n  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\n",
                    new UTF8Encoding(false));
                File.WriteAllText(stampFile, stamp, new UTF8Encoding(false));
                return cue;
            }
            catch
            {
                return romPath;
            }
        }

        /// <summary>只有“单条 2048 数据轨”才展开；2352 cue / 多轨 cue 原样返回 false。</summary>
        private static bool TryGetSingleDataFile(string romPath, out string dataFile)
        {
            dataFile = null;
            string ext = Path.GetExtension(romPath ?? "").ToLowerInvariant();
            if (ext == ".iso")
            {
                dataFile = romPath;
                return true;
            }
            if (ext != ".cue") return false;
            string dir = Path.GetDirectoryName(Path.GetFullPath(romPath));
            int tracks = 0;
            string currentFile = null;
            foreach (string raw in File.ReadAllLines(romPath))
            {
                string line = raw.Trim().TrimStart('\uFEFF');
                if (line.StartsWith("FILE ", StringComparison.OrdinalIgnoreCase))
                {
                    int q1 = line.IndexOf('"');
                    if (q1 < 0) return false;
                    int q2 = line.IndexOf('"', q1 + 1);
                    if (q2 < 0) return false;
                    currentFile = Path.Combine(dir, line.Substring(q1 + 1, q2 - q1 - 1));
                }
                else if (line.StartsWith("TRACK ", StringComparison.OrdinalIgnoreCase))
                {
                    tracks++;
                    if (tracks > 1) return false;   // 多轨不动，避免丢音轨
                    string[] p = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length < 3) return false;
                    if (!p[2].EndsWith("2048", StringComparison.OrdinalIgnoreCase)) return false;
                    dataFile = currentFile;
                }
            }
            return tracks == 1 && dataFile != null;
        }

        /* ---- CD-ROM EDC/ECC（Mode 2 Form 1, 2352 字节/扇区） ----
           EDC: polynomial 0xD8018001（低位先），覆盖 0x010..0x817（subheader + 2048 数据），
                结果小端写到 0x818..0x81B。
           ECC: GF(2^8) 多项式 0x11D；Mode 2 Form 1 计算前把 0x00C..0x00F（MSF + mode）视为 0；
                P 86×24 从 0x00C 开始写到 0x81C..0x8C7，Q 52×43 写到 0x8C8..0x92F（均含 EDC）。 */
        private static readonly byte[] EccFLut = new byte[256];
        private static readonly byte[] EccBLut = new byte[256];
        private static readonly uint[] EdcLut = new uint[256];

        static Ps1IsoAdapter()
        {
            for (uint i = 0; i < 256; i++)
            {
                uint j = (i << 1) ^ ((i & 0x80) != 0 ? 0x11Du : 0u);
                EccFLut[i] = (byte)j;
                EccBLut[i ^ j] = (byte)i;
                uint edc = i;
                for (int k = 0; k < 8; k++) edc = (edc >> 1) ^ ((edc & 1) != 0 ? 0xD8018001u : 0u);
                EdcLut[i] = edc;
            }
        }

        private static uint EdcCompute(uint edc, byte[] src, int offset, int size)
        {
            for (int i = 0; i < size; i++) edc = (edc >> 8) ^ EdcLut[(edc ^ src[offset + i]) & 0xFF];
            return edc;
        }

        private static void EccComputeBlock(byte[] src, int srcOffset, int majorCount, int minorCount,
            int majorMult, int minorInc, byte[] dest, int destOffset)
        {
            int size = majorCount * minorCount;
            for (int major = 0; major < majorCount; major++)
            {
                int index = (major >> 1) * majorMult + (major & 1);
                byte eccA = 0;
                byte eccB = 0;
                for (int minor = 0; minor < minorCount; minor++)
                {
                    byte temp = src[srcOffset + index];
                    index += minorInc;
                    if (index >= size) index -= size;
                    eccA ^= temp;
                    eccB ^= temp;
                    eccA = EccFLut[eccA];
                }
                eccA = EccBLut[EccFLut[eccA] ^ eccB];
                dest[destOffset + major] = eccA;
                dest[destOffset + major + majorCount] = (byte)(eccA ^ eccB);
            }
        }

        /// <summary>给一个 2352 字节的 Mode 2 Form 1 扇区填入有效 EDC/ECC（复制原扇区以核对用 internal）。</summary>
        internal static void GenerateEccEdc(byte[] sector)
        {
            if (sector == null || sector.Length < 2352 || sector[15] != 2) throw new ArgumentException("need a Mode 2 2352-byte sector");
            Array.Clear(sector, 0x818, 4);
            Array.Clear(sector, 0x81C, 276);
            uint edc = EdcCompute(0, sector, 0x10, 0x808);
            sector[0x818] = (byte)edc;
            sector[0x819] = (byte)(edc >> 8);
            sector[0x81A] = (byte)(edc >> 16);
            sector[0x81B] = (byte)(edc >> 24);
            byte a = sector[0x0C], b = sector[0x0D], c = sector[0x0E], d = sector[0x0F];
            sector[0x0C] = sector[0x0D] = sector[0x0E] = sector[0x0F] = 0;
            EccComputeBlock(sector, 0x0C, 86, 24, 2, 86, sector, 0x81C);
            EccComputeBlock(sector, 0x0C, 52, 43, 86, 88, sector, 0x8C8);
            sector[0x0C] = a; sector[0x0D] = b; sector[0x0E] = c; sector[0x0F] = d;
        }

        /// <summary>把一个 2048 字节数据扇区包装成合法的 Mode 2 Form 1（2352 字节）。</summary>
        internal static void FillMode2Form1Sector(byte[] data2048, long lba, byte[] sec)
        {
            Array.Clear(sec, 0, 2352);
            sec[0] = 0x00;
            for (int i = 1; i <= 10; i++) sec[i] = 0xFF;
            sec[11] = 0x00;
            long abs = lba + 150;
            sec[12] = (byte)Bcd((int)(abs / (60 * 75)));
            sec[13] = (byte)Bcd((int)((abs / 75) % 60));
            sec[14] = (byte)Bcd((int)(abs % 75));
            sec[15] = 2; // Mode 2
            /* subheader：file=0, channel=0, submode=0x08(Data), coding=0；重复一遍 */
            sec[16] = 0; sec[17] = 0; sec[18] = 0x08; sec[19] = 0;
            sec[20] = 0; sec[21] = 0; sec[22] = 0x08; sec[23] = 0;
            Buffer.BlockCopy(data2048, 0, sec, 24, 2048);
            GenerateEccEdc(sec);
        }

        private static void Convert(string iso, string bin)
        {
            long sectors = new FileInfo(iso).Length / 2048;
            byte[] inBuf = new byte[2048];
            byte[] sec = new byte[2352];
            using (FileStream fi = File.OpenRead(iso))
            using (FileStream fo = File.Create(bin))
            {
                for (long lba = 0; lba < sectors; lba++)
                {
                    int read = 0;
                    while (read < 2048)
                    {
                        int n = fi.Read(inBuf, read, 2048 - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    FillMode2Form1Sector(inBuf, lba, sec);
                    fo.Write(sec, 0, 2352);
                }
            }
        }
    }
}
