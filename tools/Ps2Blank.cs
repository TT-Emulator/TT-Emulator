using System;
using System.IO;

namespace RetroTool
{
    /// <summary>把给定路径写成格式化好的 8 MB PS2 空白卡（含 ECC）。测试/清理用。</summary>
    internal static class Ps2Blank
    {
        private static void Main(string[] args)
        {
            if (args.Length == 0)
            {
                Console.WriteLine("usage: Ps2Blank.exe <card.ps2> [...]");
                return;
            }
            byte[] blank = Ps2Card.BuildBlank(Ps2Card.Data8Mb, true);
            foreach (string p in args)
            {
                string dir = Path.GetDirectoryName(Path.GetFullPath(p));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllBytes(p, blank);
                Console.WriteLine("wrote " + p + " (" + blank.Length + " B)");
            }
        }
    }
}
