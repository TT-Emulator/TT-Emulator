using System;

namespace RetroTool
{
    internal static class ValueZhAudit
    {
        private static void Main()
        {
            string[] ids = { "ps", "ss", "nds", "3ds", "psp", "nes", "snes", "md", "pce" };
            foreach (string id in ids)
            {
                string core = CoreRegistry.CorePath(id);
                if (string.IsNullOrEmpty(core)) continue;
                foreach (CoreOptionDef d in LibretroCore.ProbeCoreOptions(core))
                {
                    foreach (var v in d.Values)
                    {
                        string label = string.IsNullOrEmpty(v.Value) ? v.Key : v.Value;
                        string zh = CoreOptionText.ValueZh(d, v.Key, label);
                        if (zh.StartsWith("预设 ", StringComparison.Ordinal) || zh.StartsWith("数值 ", StringComparison.Ordinal))
                            Console.WriteLine(id + "\t" + d.Key + "\t" + v.Key + "\t" + label + "\t" + zh);
                    }
                }
            }
        }
    }
}
