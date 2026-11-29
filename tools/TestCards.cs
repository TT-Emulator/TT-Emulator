using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>生成管理器截图用的测试卡：PCE BRAM（1 个存档）和 PS2 卡（1 个带图标的存档）。</summary>
    internal static class TestCards
    {
        private static void Main(string[] args)
        {
            string dir = args.Length > 0 ? args[0] : Path.GetTempPath();

            /* PCE：2048 B，一个 TESTGAME 条目 */
            byte[] pce = PceCard.BuildBlank(2048);
            byte[] entry = new byte[16 + 64];
            int size = entry.Length;
            entry[0] = (byte)(size & 0xFF); entry[1] = (byte)(size >> 8);
            entry[4] = 0x34; entry[5] = 0x12;
            byte[] name = Encoding.ASCII.GetBytes("TESTGAME");
            Buffer.BlockCopy(name, 0, entry, 6, name.Length);
            for (int i = 16; i < entry.Length; i++) entry[i] = (byte)(i * 7);
            string msg;
            PceCard.AddEntry(pce, entry, out msg);
            string pcePath = Path.Combine(dir, "rt-test-pce.sav");
            File.WriteAllBytes(pcePath, pce);
            Console.WriteLine("pce " + pcePath + "  " + msg);

            /* PS2：8 MB 卡 + BASLUS-00001（icon.sys + icon.icn 128×128 四色纹理） */
            var save = new Ps2Save { Name = "BASLUS-00001" };
            save.Files.Add(new Ps2SaveFile { Name = "icon.sys", Data = IconSys("icon.icn") });
            save.Files.Add(new Ps2SaveFile { Name = "icon.icn", Data = Icon3D() });
            save.Files.Add(new Ps2SaveFile { Name = "data.bin", Data = new byte[2048] });
            byte[] card = Ps2Card.Build(new List<Ps2Save> { save }, Ps2Card.Data8Mb, false);
            string ps2Path = Path.Combine(dir, "rt-test-ps2.ps2");
            File.WriteAllBytes(ps2Path, card);
            Console.WriteLine("ps2 " + ps2Path);
        }

        private static byte[] IconSys(string iconName)
        {
            byte[] d = new byte[964];
            d[0] = (byte)'P'; d[1] = (byte)'S'; d[2] = (byte)'2'; d[3] = (byte)'D';
            byte[] n = Encoding.ASCII.GetBytes("TEST SAVE");
            Buffer.BlockCopy(n, 0, d, 0x0C, Math.Min(n.Length, 63));
            byte[] f = Encoding.ASCII.GetBytes(iconName);
            Buffer.BlockCopy(f, 0, d, 0x104, Math.Min(f.Length, 63));
            return d;
        }

        private static byte[] Icon3D()
        {
            byte[] tex = new byte[32768];
            for (int y = 0; y < 128; y++)
            {
                for (int x = 0; x < 128; x++)
                {
                    int v;
                    if (y < 64) v = x < 64 ? 0x001F : 0x03E0;   // 红 / 绿
                    else v = x < 64 ? 0x7C00 : 0x7FFF;          // 蓝 / 白
                    tex[(y * 128 + x) * 2] = (byte)(v & 0xFF);
                    tex[(y * 128 + x) * 2 + 1] = (byte)((v >> 8) & 0xFF);
                }
            }
            byte[] hdr = new byte[20];
            Put32(hdr, 0, 0x00010000);
            Put32(hdr, 4, 1);
            Put32(hdr, 8, 0x00000004);
            Put32(hdr, 12, 0x3F800000u);
            Put32(hdr, 16, 3);
            byte[] anim = new byte[20];
            Put32(anim, 0, 1);
            Put32(anim, 4, 1);
            Put32(anim, 8, 0x3F800000u);
            byte[] outp = new byte[20 + 72 + 20 + 32768];
            int o = 0;
            Buffer.BlockCopy(hdr, 0, outp, o, 20); o += 20;
            o += 72;
            Buffer.BlockCopy(anim, 0, outp, o, 20); o += 20;
            Buffer.BlockCopy(tex, 0, outp, o, tex.Length);
            return outp;
        }

        private static void Put32(byte[] d, int o, uint v)
        {
            d[o] = (byte)(v & 0xFF); d[o + 1] = (byte)((v >> 8) & 0xFF);
            d[o + 2] = (byte)((v >> 16) & 0xFF); d[o + 3] = (byte)((v >> 24) & 0xFF);
        }
    }
}
