using System;
using System.Collections.Generic;

namespace RetroTool
{
    internal static class CoreValuesDump
    {
        private static void Main()
        {
            string[] ids = { "ps", "ss", "nds", "3ds", "psp", "nes", "snes", "md", "pce", "gba", "gbc" };
            var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var sample = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string id in ids)
            {
                string core = CoreRegistry.CorePath(id);
                if (string.IsNullOrEmpty(core)) continue;
                foreach (CoreOptionDef d in LibretroCore.ProbeCoreOptions(core))
                {
                    foreach (var v in d.Values)
                    {
                        string s = v.Value + "|" + v.Key;
                        int n;
                        map.TryGetValue(s, out n);
                        map[s] = n + 1;
                        if (!sample.ContainsKey(s)) sample[s] = d.Key;
                    }
                }
            }
            var list = new List<KeyValuePair<string, int>>(map);
            list.Sort(delegate (KeyValuePair<string, int> a, KeyValuePair<string, int> b) { return b.Value.CompareTo(a.Value); });
            foreach (var kv in list)
            {
                string[] p = kv.Key.Split('|');
                Console.WriteLine(kv.Value + "\t" + p[0] + "\t" + p[1] + "\t" + sample[kv.Key]);
            }
            Console.WriteLine("unique=" + list.Count);
        }
    }
}
