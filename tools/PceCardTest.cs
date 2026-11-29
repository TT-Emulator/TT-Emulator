using System;
using System.Collections.Generic;
using System.Text;

namespace RetroTool
{
    /// <summary>PCE BRAM 读写自检：空卡/追加/校验/删除/两个条目。</summary>
    internal static class PceCardTest
    {
        private static int _fail;

        private static void Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
            if (!ok) _fail++;
        }

        private static byte[] Entry(ushort id, string name, int dataLen)
        {
            byte[] e = new byte[16 + dataLen];
            int size = e.Length;
            e[0] = (byte)(size & 0xFF); e[1] = (byte)(size >> 8);
            e[4] = (byte)(id & 0xFF); e[5] = (byte)(id >> 8);
            byte[] n = Encoding.ASCII.GetBytes(name);
            Buffer.BlockCopy(n, 0, e, 6, Math.Min(n.Length, 10));
            for (int i = 16; i < e.Length; i++) e[i] = (byte)(i % 251);
            return e;
        }

        private static void Main()
        {
            try
            {
                byte[] card = PceCard.BuildBlank(2048);
                Check(PceCard.IsFormatted(card), "blank formatted");
                Check(PceCard.ListSaves(card).Count == 0, "blank empty");

                string msg;
                Check(PceCard.AddEntry(card, Entry(0x1234, "TESTGAME", 32), out msg), "add entry: " + msg);
                List<PceSave> list = PceCard.ListSaves(card);
                Check(list.Count == 1, "list count=" + list.Count);
                if (list.Count == 1)
                {
                    Check(list[0].Name == "TESTGAME", "name=" + list[0].Name);
                    Check(list[0].Id == 0x1234, "id=" + list[0].Id.ToString("X4"));
                    Check(list[0].ChecksumOk, "checksum ok");
                    Check(list[0].Size == 48, "size=" + list[0].Size);
                }

                Check(PceCard.AddEntry(card, Entry(0x5678, "SECOND", 16), out msg), "add second: " + msg);
                Check(PceCard.ListSaves(card).Count == 2, "two entries");
                PceSave first = PceCard.ListSaves(card)[0];
                byte[] after = PceCard.Delete(card, first);
                List<PceSave> rest = PceCard.ListSaves(after);
                Check(rest.Count == 1 && rest[0].Name == "SECOND", "delete first, rest=" + rest.Count);
                Check((after[6] | (after[7] << 8)) == 16 + rest[0].Size + 2, "next pointer after delete");

                /* 校验破坏：改数据一个字节，ChecksumOk 应为 false */
                byte[] bad = (byte[])card.Clone();
                bad[16 + 20] ^= 0xFF;
                PceSave bs = PceCard.ListSaves(bad)[0];
                Check(!bs.ChecksumOk, "corrupt checksum detected");

                Console.WriteLine(_fail == 0 ? "ALL PASS" : ("FAILURES: " + _fail));
                Environment.ExitCode = _fail == 0 ? 0 : 1;
            }
            catch (Exception ex)
            {
                Console.WriteLine("ERROR " + ex);
                Environment.ExitCode = 1;
            }
        }
    }
}
