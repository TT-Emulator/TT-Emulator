using System;
using System.Text;

namespace RetroTool
{
    internal static class SaturnCardTest
    {
        private static void Main()
        {
            byte[] vol = MakeVolume(32768, 64);
            Console.WriteLine("free=" + SaturnCard.Geometry(vol).Free(vol, SaturnCard.ListSaves(vol)));
            byte[] bup = MakeBup("TEST", 100);
            byte[] result; string msg;
            bool ok = SaturnCard.ImportBup(vol, bup, out result, out msg);
            Console.WriteLine("import=" + ok + " " + msg);
            var list = SaturnCard.ListSaves(result);
            Console.WriteLine("saves=" + list.Count + (list.Count > 0 ? " name=" + list[0].Name + " blocks=" + list[0].Blocks : ""));
            if (list.Count > 0)
            {
                byte[] exp = SaturnCard.ExportBup(result, list[0]);
                Console.WriteLine("export len=" + exp.Length + " expect=" + (64 + 100));
                bool dup = SaturnCard.ImportBup(result, bup, out result, out msg);
                Console.WriteLine("dup=" + dup + " " + msg);
            }
        }

        private static byte[] MakeVolume(int size, int block)
        {
            byte[] d = new byte[size];
            byte[] magic = Encoding.ASCII.GetBytes("BackUpRam Format");
            for (int i = 0; i + 16 <= block; i += 16) Buffer.BlockCopy(magic, 0, d, i, 16);
            return d;
        }

        private static byte[] MakeBup(string name, int size)
        {
            byte[] b = new byte[64 + size];
            b[0] = 0x80; b[1] = 0; b[2] = 0; b[3] = 0;
            for (int i = 0; i < name.Length && i < 11; i++) b[4 + i] = (byte)name[i];
            b[0x0F] = 0;
            b[0x1E] = (byte)(size >> 24); b[0x1F] = (byte)(size >> 16); b[0x20] = (byte)(size >> 8); b[0x21] = (byte)size;
            for (int i = 0; i < size; i++) b[64 + i] = (byte)(i * 3);
            return b;
        }
    }
}
