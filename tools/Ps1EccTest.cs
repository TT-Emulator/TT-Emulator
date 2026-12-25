using System;
using System.IO;

namespace RetroTool
{
    /// <summary>
    /// PS1 2048→2352 适配的 EDC/ECC 自检：
    ///   1) 对真实 2352 Mode2/Form1 数据扇区（Castlevania SOTN 测试盘）重算 EDC/ECC，必须与盘上原值逐字节一致；
    ///   2) 用这些扇区的 2048 用户数据重新包装成 Mode2/Form1，24 字节头 + EDC/ECC 应与真实扇区一致。
    /// 用法：Ps1EccTest.exe [2352-image] [最多检查扇区数]
    /// </summary>
    internal static class Ps1EccTest
    {
        private static int _bad;
        [STAThread]
        private static void Main(string[] args)
        {
            string img = args.Length > 0 ? args[0] : Path.Combine("TestRoms", "PS", "Castlevania-SOTN-CHS.img");
            int limit = args.Length > 1 ? int.Parse(args[1]) : 4000;
            if (!File.Exists(img)) { Console.WriteLine("missing " + img); Environment.ExitCode = 2; return; }
            using (FileStream fs = File.OpenRead(img))
            {
                byte[] sec = new byte[2352];
                int checkedSectors = 0, headerEq = 0;
                long total = fs.Length / 2352;
                int max = (int)Math.Min(limit, total);
                for (int lba = 0; lba < max; lba++)
                {
                    fs.Position = (long)lba * 2352;
                    if (fs.Read(sec, 0, 2352) != 2352) break;
                    if (sec[0] != 0 || sec[11] != 0 || sec[15] != 2) continue;          // not Mode2/2352 raw
                    if ((sec[18] & 0x20) != 0) continue;                                // Form2 (audio/XA) not our type
                    checkedSectors++;
                    byte[] calc = (byte[])sec.Clone();
                    Ps1IsoAdapter.GenerateEccEdc(calc);
                    bool ok = true;
                    for (int i = 0x818; i < 2352; i++) if (calc[i] != sec[i]) { ok = false; break; }
                    if (!ok)
                    {
                        _bad++;
                        if (_bad <= 5)
                        {
                            Console.WriteLine("EDC/ECC MISMATCH lba=" + lba);
                            Console.WriteLine("  stored edc=" + BitConverter.ToString(sec, 0x818, 4) + " calc=" + BitConverter.ToString(calc, 0x818, 4));
                            Console.WriteLine("  stored P=" + BitConverter.ToString(sec, 0x81C, 16));
                            Console.WriteLine("  calc   P=" + BitConverter.ToString(calc, 0x81C, 16));
                        }
                    }
                    /* 合成盘用默认数据扇区 subheader（00 00 08 00 ×2）。有些真实扇区的 subheader
                       带 EOF/RT/Form 等标志（如 0x09/0x89），它们不是我们合成的目标形态，跳过逐字节头比较；
                       EDC/ECC 本身已由上面对真实扇区的重算验证。 */
                    bool defaultSubheader = sec[16] == 0 && sec[17] == 0 && sec[18] == 0x08 && sec[19] == 0
                        && sec[20] == 0 && sec[21] == 0 && sec[22] == 0x08 && sec[23] == 0;
                    if (lba < 200 && defaultSubheader)
                    {
                        byte[] data = new byte[2048];
                        Buffer.BlockCopy(sec, 24, data, 0, 2048);
                        byte[] built = new byte[2352];
                        Ps1IsoAdapter.FillMode2Form1Sector(data, lba, built);
                        bool eqHead = true;
                        for (int i = 0; i < 24; i++) if (built[i] != sec[i]) { eqHead = false; break; }
                        bool eqTail = true;
                        for (int i = 0x818; i < 2352; i++) if (built[i] != sec[i]) { eqTail = false; break; }
                        if (eqHead) headerEq++;
                        if (!eqHead || !eqTail)
                        {
                            _bad++;
                            if (_bad <= 8)
                                Console.WriteLine("SYNTHETIC MISMATCH lba=" + lba + " headEq=" + eqHead + " tailEq=" + eqTail +
                                    " stored[12..23]=" + BitConverter.ToString(sec, 12, 12) + " built=" + BitConverter.ToString(built, 12, 12));
                        }
                    }
                }
                Console.WriteLine("checked_mode2_form1_sectors=" + checkedSectors + " synthetic_checked=" + Math.Min(200, checkedSectors) + " synthetic_head_eq=" + headerEq + " fails=" + _bad);
            }
            Environment.ExitCode = _bad == 0 ? 0 : 1;
        }
    }
}
