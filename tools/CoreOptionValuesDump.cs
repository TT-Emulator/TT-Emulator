using System;
using System.Collections.Generic;

namespace RetroTool
{
    internal static class CoreOptionValuesDump
    {
        private static void Main(string[] args)
        {
            string id = args.Length > 0 ? args[0] : "psp";
            string core = CoreRegistry.CorePath(id);
            List<CoreOptionDef> defs = LibretroCore.ProbeCoreOptions(core);
            Console.WriteLine("defs=" + defs.Count);
            int n = 0;
            foreach (CoreOptionDef d in defs)
            {
                if (n++ >= 8) break;
                Console.WriteLine("KEY=" + d.Key + " default='" + d.DefaultValue + "' values=" + d.Values.Count);
                foreach (var v in d.Values)
                    Console.WriteLine("  key='" + v.Key + "' value='" + v.Value + "'");
            }
        }
    }
}
