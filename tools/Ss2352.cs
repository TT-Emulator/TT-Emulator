using System;
using System.IO;

namespace RetroTool
{
    /// <summary>
    /// 把 2048 字节/扇区的数据 ISO 展开成 Mode1/2352 的 BIN + CUE（同步头/地址按 LBA 生成，ECC/EDC 填 0）。
    /// 用途：验证“退化 ISO（无同步头/无音轨）”是不是 SS 启动慢的原因；仅作 A/B 实验工具。
    /// 用法：Ss2352 &lt;input.iso&gt; &lt;output.cue&gt;
    /// </summary>
    internal static class Ss2352
    {
        private static int Bcd(int v) { return ((v / 10) << 4) | (v % 10); }

        private static void Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("usage: Ss2352 <input.iso> <output.cue>");
                return;
            }
            string iso = args[0];
            string cue = args[1];
            string bin = Path.ChangeExtension(cue, ".bin");
            long total = new FileInfo(iso).Length;
            if (total % 2048 != 0) { Console.WriteLine("ISO 大小不是 2048 的倍数"); return; }
            long sectors = total / 2048;
            Console.WriteLine("[info] " + sectors + " sectors -> " + bin);

            byte[] inBuf = new byte[2048];
            byte[] outSector = new byte[2352];
            foreach (int b in new int[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 }) outSector[b] = 0xFF;
            outSector[0] = 0x00;
            outSector[11] = 0x00;
            outSector[15] = 0x01; // Mode 1

            using (FileStream fi = File.OpenRead(iso))
            using (FileStream fo = File.Create(bin))
            {
                long t0 = Environment.TickCount;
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
                    int m = (int)(abs / (60 * 75));
                    int s = (int)((abs / 75) % 60);
                    int f = (int)(abs % 75);
                    outSector[12] = (byte)Bcd(m);
                    outSector[13] = (byte)Bcd(s);
                    outSector[14] = (byte)Bcd(f);
                    Buffer.BlockCopy(inBuf, 0, outSector, 16, 2048);
                    for (int i = 2064; i < 2352; i++) outSector[i] = 0;
                    fo.Write(outSector, 0, 2352);
                    if ((lba & 0x3FFF) == 0) Console.WriteLine("  " + lba + "/" + sectors);
                }
                Console.WriteLine("[ok] done in " + (Environment.TickCount - t0) + " ms");
            }
            File.WriteAllText(cue,
                "FILE \"" + Path.GetFileName(bin) + "\" BINARY\r\n  TRACK 01 MODE1/2352\r\n    INDEX 01 00:00:00\r\n");
            Console.WriteLine("[ok] cue " + cue);
        }
    }
}
