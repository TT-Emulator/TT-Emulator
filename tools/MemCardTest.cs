using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>记忆卡数据结构自检：PS1 图标/导入/导出/删除、DC 注入/导出/删除、占用登记。</summary>
    internal static class MemCardTest
    {
        private static int _fail;

        private static void Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
            if (!ok) _fail++;
        }

        private static void Main()
        {
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string tmp = Path.Combine(Path.GetTempPath(), "memcard-test-" + DateTime.Now.ToString("HHmmss"));
            Directory.CreateDirectory(tmp);
            try
            {
                TestPs1(tmp);
                TestSaturn(tmp);
                TestDc(tmp);
                TestUsage(tmp);
            }
            catch (Exception ex)
            {
                Console.WriteLine("ERROR " + ex);
                _fail++;
            }
            Console.WriteLine(_fail == 0 ? "ALL PASS" : ("FAILURES: " + _fail));
            Environment.ExitCode = _fail == 0 ? 0 : 1;
        }

        private static void TestPs1(string tmp)
        {
            byte[] card = new byte[Ps1Card.CardSize];
            card[0] = (byte)'M'; card[1] = (byte)'C';
            for (int b = 1; b <= Ps1Card.Blocks; b++) card[Ps1Card.DirOffset + (b - 1) * 128] = 0xA0;

            byte[] mcs = new byte[128 + Ps1Card.BlockSize];
            mcs[0] = (byte)'M'; mcs[1] = (byte)'C';
            uint size = Ps1Card.BlockSize;
            mcs[4] = (byte)(size & 0xFF); mcs[5] = (byte)((size >> 8) & 0xFF);
            mcs[6] = (byte)((size >> 16) & 0xFF); mcs[7] = (byte)((size >> 24) & 0xFF);
            mcs[8] = 0xFF; mcs[9] = 0xFF;
            byte[] name = Encoding.ASCII.GetBytes("TEST ICON SAVE");
            Buffer.BlockCopy(name, 0, mcs, 10, name.Length);

            int d = 128;
            mcs[d] = (byte)'S'; mcs[d + 1] = (byte)'C';
            mcs[d + 2] = 0x11;                       // 1 frame
            mcs[d + 4] = 1; mcs[d + 5] = 0;          // 1 block
            byte[] title = Encoding.ASCII.GetBytes("TEST SAVE");
            Buffer.BlockCopy(title, 0, mcs, d + 6, title.Length);
            /* 16 色 CLUT：红/绿/蓝/白，其余黑 */
            int pal = d + 0x60;
            mcs[pal + 2] = 0x1F;                     // idx1 red
            mcs[pal + 5] = 0xE0; mcs[pal + 4] = 0x03; // idx2 green (0x03E0)
            mcs[pal + 7] = 0x00; mcs[pal + 6] = 0x7C; // idx3 blue (0x7C00)
            mcs[pal + 8] = 0xFF; mcs[pal + 9] = 0x7F; // idx4 white
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                {
                    int idx = x < 8 ? (x / 2 + 1) : 4;
                    int o = d + 0x80 + y * 8 + (x / 2);
                    if (x % 2 == 0) mcs[o] = (byte)((mcs[o] & 0xF0) | (idx & 0x0F));
                    else mcs[o] = (byte)((mcs[o] & 0x0F) | ((idx & 0x0F) << 4));
                }

            byte[] result;
            string msg;
            bool ok = Ps1Card.ImportMcs(card, mcs, out result, out msg);
            Check(ok, "PS1 ImportMcs: " + msg);
            if (!ok) return;
            var list = Ps1Card.ListSaves(result);
            Check(list.Count == 1 && list[0].Name == "TEST ICON SAVE", "PS1 ListSaves name/blocks: " +
                (list.Count > 0 ? list[0].Name + "/" + list[0].Blocks : "none"));
            Check(Ps1Card.FreeBlocks(result) == 14, "PS1 free blocks = " + Ps1Card.FreeBlocks(result));
            Bitmap icon = Ps1Card.IconBitmap(result, list[0], 4);
            Check(icon != null && icon.Width == 64, "PS1 icon bitmap: " + (icon == null ? "null" : icon.Width + "x" + icon.Height));
            if (icon != null)
            {
                Color c = icon.GetPixel(2, 2);   // idx1 red
                Check(c.R > 200 && c.G < 40, "PS1 icon pixel red: " + c);
                string iconPath = Path.Combine(tmp, "ps1-icon.png");
                icon.Save(iconPath);
                Console.WriteLine("icon saved " + iconPath);
                icon.Dispose();
            }
            byte[] mcs2 = Ps1Card.ExportMcs(result, list[0]);
            Check(mcs2.Length == 128 + Ps1Card.BlockSize && mcs2[0] == (byte)'M', "PS1 ExportMcs len=" + mcs2.Length);
            byte[] card2 = new byte[Ps1Card.CardSize];
            card2[0] = (byte)'M'; card2[1] = (byte)'C';
            for (int b = 1; b <= Ps1Card.Blocks; b++) card2[Ps1Card.DirOffset + (b - 1) * 128] = 0xA0;
            byte[] copied;
            string copyMsg;
            Check(Ps1Card.ImportMcs(card2, mcs2, out copied, out copyMsg) && Ps1Card.ListSaves(copied).Count == 1,
                "PS1 copy round-trip (export->import): " + copyMsg);
            byte[] deleted = Ps1Card.DeleteSave(result, list[0]);
            Check(Ps1Card.ListSaves(deleted).Count == 0 && Ps1Card.FreeBlocks(deleted) == 15,
                "PS1 DeleteSave: free=" + Ps1Card.FreeBlocks(deleted));

            string cardPath = Path.Combine(tmp, "ps1-test.mcd");
            File.WriteAllBytes(cardPath, result);
            Console.WriteLine("ps1 card " + cardPath);
        }

        private static void TestSaturn(string tmp)
        {
            byte[] card = new byte[32768];
            byte[] magic = Encoding.ASCII.GetBytes("BackUpRam Format");
            for (int i = 0; i + 16 <= 512; i += 16) Buffer.BlockCopy(magic, 0, card, i, 16);
            int block = 512;              // 32 repeats × 16
            int off = 2 * block;
            card[off] = 0x80; card[off + 1] = 0; card[off + 2] = 0; card[off + 3] = 0;
            byte[] name = Encoding.ASCII.GetBytes("TEST");
            Buffer.BlockCopy(name, 0, card, off + 4, name.Length);
            byte[] comment = Encoding.ASCII.GetBytes("COMMENT");
            Buffer.BlockCopy(comment, 0, card, off + 0x10, comment.Length);
            int size = 32;
            card[off + 0x1E] = (byte)((size >> 24) & 0xFF); card[off + 0x1F] = (byte)((size >> 16) & 0xFF);
            card[off + 0x20] = (byte)((size >> 8) & 0xFF); card[off + 0x21] = (byte)(size & 0xFF);
            card[off + 0x22] = 0; card[off + 0x23] = 2;   // block list: 2
            card[off + 0x24] = 0; card[off + 0x25] = 0;   // terminator
            var list = SaturnCard.ListSaves(card);
            Check(list.Count == 1 && list[0].Name == "TEST", "Saturn ListSaves: " +
                (list.Count > 0 ? list[0].Name + "/" + list[0].Blocks : "none"));
            byte[] bup = SaturnCard.ExportBup(card, list[0]);
            Check(bup != null && bup.Length == 64 + size, "Saturn ExportBup len=" + (bup == null ? -1 : bup.Length));
            byte[] deleted = SaturnCard.DeleteSave(card, list[0]);
            Check(SaturnCard.ListSaves(deleted).Count == 0, "Saturn DeleteSave");
            string path = Path.Combine(tmp, "saturn-test.bcr");
            File.WriteAllBytes(path, card);
            Console.WriteLine("saturn card " + path);
        }

        private static void TestDc(string tmp)
        {
            string src = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "saves", "SEGA_DREAMCAST", "memorycard1.vmu");
            src = Path.GetFullPath(src);
            if (!File.Exists(src))
            {
                Console.WriteLine("SKIP DC (no card at " + src + ")");
                return;
            }
            string card = Path.Combine(tmp, "dc-test.vmu");
            File.Copy(src, card, true);
            Check(DcVmuTool.IsFormatted(card), "DC IsFormatted");
            string payload = Path.Combine(tmp, "payload.bin");
            File.WriteAllBytes(payload, Encoding.ASCII.GetBytes("RETROTOOL VMU TEST PAYLOAD 0123456789"));
            int code = RunTool(card, "--inject-file", "\"" + payload + "\"", "\"TEST.BIN\"");
            Check(code == 0, "DC inject-file exit=" + code);
            var list = DcVmuTool.ListSaves(card);
            bool found = false;
            foreach (var s in list) if (s.Name == "TEST.BIN") found = true;
            Check(found, "DC ListSaves has TEST.BIN (" + list.Count + " files)");
            string dci = Path.Combine(tmp, "test.dci");
            Check(DcVmuTool.ExportDci(card, "TEST.BIN", dci), "DC ExportDci exists=" + File.Exists(dci));
            Bitmap icon = DcVmuTool.Icon(card, "TEST.BIN");
            Console.WriteLine("DC Icon: " + (icon == null ? "none (ok)" : icon.Width + "x" + icon.Height));
            if (icon != null) icon.Dispose();
            Check(DcVmuTool.Remove(card, "TEST.BIN"), "DC Remove TEST.BIN");
            var after = DcVmuTool.ListSaves(card);
            bool gone = true;
            foreach (var s in after) if (s.Name == "TEST.BIN") gone = false;
            Check(gone, "DC TEST.BIN gone after remove");
            Check(DcVmuTool.ImportFile(card, dci), "DC ImportFile dci");
            var back = DcVmuTool.ListSaves(card);
            bool backOk = false;
            foreach (var s in back) if (s.Name == "TEST.BIN") backOk = true;
            Check(backOk, "DC TEST.BIN back after import");
            string blank = Path.Combine(tmp, "blank.vmu");
            Check(DcVmuTool.CreateBlank(blank) && DcVmuTool.IsFormatted(blank), "DC CreateBlank valid");
        }

        private static void TestUsage(string tmp)
        {
            string p = Path.Combine(tmp, "usage.vmu");
            CardUsage.Clear();
            string owner;
            Check(!CardUsage.IsInUse(p, out owner), "usage initial false");
            CardUsage.Mark(p, "Flycast 核心（DC）");
            Check(CardUsage.IsInUse(p, out owner) && owner.Contains("Flycast"), "usage marked: " + owner);
            CardUsage.Clear();
            Check(!CardUsage.IsInUse(p, out owner), "usage cleared");
        }

        private static int RunTool(string card, string command, string a1, string a2)
        {
            ProcessStartInfo psi = new ProcessStartInfo(DcVmuTool.ToolPath,
                "\"" + card + "\" " + command + " " + a1 + " " + a2);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (Process p = Process.Start(psi))
            {
                p.StandardOutput.ReadToEnd();
                p.StandardError.ReadToEnd();
                p.WaitForExit(15000);
                return p.ExitCode;
            }
        }
    }
}
