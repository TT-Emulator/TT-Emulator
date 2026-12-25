using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>Dump melonDS DS (or any libretro core) options AFTER loading a ROM.
    /// Some cores (melonDS DS) only publish SET_CORE_OPTIONS_V2 once content is loaded.
    /// usage: NdsOptionsDump &lt;core.dll&gt; &lt;rom&gt;</summary>
    internal static class NdsOptionsDump
    {
        private static void Main(string[] args)
        {
            if (args.Length < 2) { Console.WriteLine("usage: NdsOptionsDump <core.dll> <rom>"); return; }
            string corePath = Path.GetFullPath(args[0]);
            string romPath = Path.GetFullPath(args[1]);
            using (LibretroCore c = new LibretroCore())
            {
                c.UseAudio = false;
                c.CoreMessage += delegate(string msg) { Console.WriteLine("[core] " + msg); };
                c.SaveDirectory = Path.Combine(Path.GetTempPath(), "rt-nds-options-dump");
                c.Load(corePath);
                c.Init();
                Console.WriteLine("after_init options=" + c.CoreOptions.Count);
                bool ok = c.LoadGame(romPath);
                Console.WriteLine("loaded=" + ok + " after_load options=" + c.CoreOptions.Count);
                foreach (CoreOptionDef d in c.CoreOptions)
                {
                    Console.WriteLine("KEY " + d.Key + " | default=" + d.DefaultValue + " | desc=" + d.Desc + " | category=" + d.Category);
                    if (d.Values != null)
                    {
                        foreach (KeyValuePair<string, string> v in d.Values)
                            Console.WriteLine("    VALUE " + v.Key + " -> " + v.Value);
                    }
                }
            }
        }
    }
}
