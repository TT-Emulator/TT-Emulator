using System;
using System.IO;

namespace RetroTool
{
    internal static class DiscConvertTest
    {
        private static void Main(string[] args)
        {
            if (args.Length < 3) { Console.WriteLine("usage: DiscConvertTest <src> <ISO|CUE/BIN> <out>"); return; }
            try
            {
                string result = DiscImageConverter.Convert(args[0], args[1], args[2], delegate(int p, string m)
                {
                    if (p % 10 == 0) Console.WriteLine(p + "% " + m);
                });
                Console.WriteLine("OUT=" + result + " size=" + new FileInfo(result).Length);
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL " + ex.GetType().Name + ": " + ex.Message);
            }
        }
    }
}
