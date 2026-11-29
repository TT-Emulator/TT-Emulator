using System;
using System.IO;

namespace RetroTool
{
    internal static class Ps1CardTest
    {
        private static void Main()
        {
            byte[] card = new byte[Ps1Card.CardSize];
            card[0] = (byte)'M'; card[1] = (byte)'C';
            for (int b = 1; b <= 15; b++) card[0x80 + (b - 1) * 128] = 0xA0;
            Console.WriteLine("blank free=" + Ps1Card.FreeBlocks(card));
            byte[] mcs = Make(8192, "TEST");
            byte[] result; string msg;
            bool ok = Ps1Card.ImportMcs(card, mcs, out result, out msg);
            Console.WriteLine("import1=" + ok + " " + msg + " free=" + Ps1Card.FreeBlocks(result));
            var list = Ps1Card.ListSaves(result);
            Console.WriteLine("saves=" + list.Count + " name=" + (list.Count > 0 ? list[0].Name : "") + " blocks=" + (list.Count > 0 ? list[0].Blocks : 0));
            byte[] exp = Ps1Card.ExportMcs(result, list[0]);
            Console.WriteLine("export len=" + exp.Length + " expect=8320");
            bool ok2 = Ps1Card.ImportMcs(result, mcs, out result, out msg);
            Console.WriteLine("import duplicate=" + ok2 + " " + msg);
            byte[] big = Make(15 * 8192, "BIG");
            bool ok3 = Ps1Card.ImportMcs(result, big, out result, out msg);
            Console.WriteLine("import big=" + ok3 + " " + msg);
            byte[] medium = Make(14 * 8192, "MED");
            bool ok4 = Ps1Card.ImportMcs(result, medium, out result, out msg);
            Console.WriteLine("import med(14 blocks, 14 free)=" + ok4 + " " + msg);
            Console.WriteLine("final free=" + Ps1Card.FreeBlocks(result) + " saves=" + Ps1Card.ListSaves(result).Count);
        }

        private static byte[] Make(int size, string name)
        {
            int blocks = (size + 8191) / 8192;
            byte[] m = new byte[128 + blocks * 8192];
            m[0] = (byte)'M'; m[1] = (byte)'C';
            m[4] = (byte)(size & 0xFF); m[5] = (byte)((size >> 8) & 0xFF);
            m[6] = (byte)((size >> 16) & 0xFF); m[7] = (byte)((size >> 24) & 0xFF);
            m[8] = 0xFF; m[9] = 0xFF;
            for (int i = 0; i < name.Length && i < 20; i++) m[10 + i] = (byte)name[i];
            m[128] = (byte)'S'; m[129] = (byte)'C';
            return m;
        }
    }
}
