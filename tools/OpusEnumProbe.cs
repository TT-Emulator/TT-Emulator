using System;
using Concentus.Enums;

namespace RetroTool
{
    /// <summary>打印 Concentus 的 OpusApplication 枚举成员，用来确认可用哪种低延迟模式。</summary>
    internal static class OpusEnumProbe
    {
        [STAThread]
        private static int Main(string[] args)
        {
            foreach (string n in Enum.GetNames(typeof(OpusApplication)))
            {
                Console.WriteLine(n + " = " + (int)Enum.Parse(typeof(OpusApplication), n));
            }
            return 0;
        }
    }
}
