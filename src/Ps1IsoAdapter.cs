using System;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// PS1 的 2048 字节数据镜像（.iso / MODE1/2048 的 cue）在 PCSX-ReARMed / Beetle PSX 上会被
    /// “CheckCdrom: missing lic sector?” 拒绝，BIOS 直接进 CD PLAYER——PS1 核心的防拷校验要求
    /// 2352/扇区的 Mode2 扇区结构。这里把 2048 镜像展开成合成的 Mode2/2352 镜像（sync+MSF+subheader
    /// +2048 数据+零 EDC/ECC），缓存到 saves\Cache\PS1\<游戏>\，只生成一次。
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
                string stamp = dataFile + "|" + len + "|" + File.GetLastWriteTimeUtc(dataFile).Ticks;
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

        private static void Convert(string iso, string bin)
        {
            long sectors = new FileInfo(iso).Length / 2048;
            byte[] inBuf = new byte[2048];
            byte[] sec = new byte[2352];
            for (int i = 1; i <= 10; i++) sec[i] = 0xFF;
            sec[0] = 0;
            sec[11] = 0;
            sec[15] = 2; // Mode 2
            sec[16] = 0; sec[17] = 0; sec[18] = 0x08; sec[19] = 0;
            sec[20] = 0; sec[21] = 0; sec[22] = 0x08; sec[23] = 0;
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
                    long abs = lba + 150;
                    sec[12] = (byte)Bcd((int)(abs / (60 * 75)));
                    sec[13] = (byte)Bcd((int)((abs / 75) % 60));
                    sec[14] = (byte)Bcd((int)(abs % 75));
                    Buffer.BlockCopy(inBuf, 0, sec, 24, 2048);
                    for (int i = 2072; i < 2352; i++) sec[i] = 0;
                    fo.Write(sec, 0, 2352);
                }
            }
        }
    }
}
