using System;
using System.Collections.Generic;

namespace RetroTool
{
    /// <summary>Dump a core's libretro options (key / default / values) without starting a game.</summary>
    internal static class CoreOptionsDump
    {
        private static void Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.WriteLine("usage: CoreOptionsDump <core.dll>");
                return;
            }
            List<CoreOptionDef> list = LibretroCore.ProbeCoreOptions(args[0]);
            Console.WriteLine("options=" + list.Count);
            foreach (CoreOptionDef d in list)
            {
                Console.WriteLine(d.Key + " = " + d.DefaultValue + "   // " + d.Desc);
                if (d.Values != null && d.Values.Count > 0)
                {
                    foreach (KeyValuePair<string, string> v in d.Values)
                    {
                        Console.WriteLine("    " + v.Key + " -> " + v.Value);
                    }
                }
            }
        }
    }
}
