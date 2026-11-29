using System;
using System.IO;

namespace RetroTool
{
    /// <summary>
    /// 2048 数据 ISO → 合成 Mode2/2352 BIN + CUE（sync/header/MSF 按 LBA，subheader 填 Form1 标志，
    /// EDC/ECC 填 0）。用于验证 PS1 核心是否只认 2352 镜像、不认 MODE1/2048 的 cue。
    /// 用法：Iso2352M2 &lt;input.iso&gt; &lt;output.cue&gt;
    /// </summary>
    internal static class Iso2352M2
    {
        private static int Bcd(int v) { return ((v / 10) << 4) | (v % 10); }

        private static void Main(string[] args)
        {
            if (args.Length < 2) { Console.WriteLine("usage: Iso2352M2 <input.iso> <output.cue>"); return; }
            string iso = args[0];
            string cue = args[1];
            string bin = Path.ChangeExtension(cue, ".bin");
            long total = new FileInfo(iso).Length;
            if (total % 2048 != 0) { Console.WriteLine("ISO 不是 2048 的倍数"); return; }
            long sectors = total / 2048;
            byte[] inBuf = new byte[2048];
            byte[] sec = new byte[2352];
            for (int i = 1; i <= 10; i++) sec[i] = 0xFF;
            sec[0] = 0; sec[11] = 0; sec[15] = 2; // mode 2
            /* subheader：file/channel 0，submode 0x08（Data+Form1），coding 0，重复两遍 */
            sec[16] = 0; sec[17] = 0; sec[18] = 0x08; sec[19] = 0;
            sec[20] = 0; sec[21] = 0; sec[22] = 0x08; sec[23] = 0;

            using (FileStream fi = File.OpenRead(iso))
            using (FileStream fo = File.Create(bin))
            {
                for (long lba = 0; lba < sectors; lba++)
                {
                    int read = 0;
                    while (read < 2048) { int n = fi.Read(inBuf, read, 2048 - read); if (n <= 0) break; read += n; }
                    long abs = lba + 150;
                    sec[12] = (byte)Bcd((int)(abs / (60 * 75)));
                    sec[13] = (byte)Bcd((int)((abs / 75) % 60));
                    sec[14] = (byte)Bcd((int)(abs % 75));
                    Buffer.BlockCopy(inBuf, 0, sec, 24, 2048);
                    for (int i = 2072; i < 2352; i++) sec[i] = 0;
                    fo.Write(sec, 0, 2352);
                }
            }
            File.WriteAllText(cue,
                "FILE \"" + Path.GetFileName(bin) + "\" BINARY\r\n  TRACK 01 MODE2/2352\r\n    INDEX 01 00:00:00\r\n");
            Console.WriteLine("[ok] " + sectors + " sectors -> " + bin);
        }
    }
}
