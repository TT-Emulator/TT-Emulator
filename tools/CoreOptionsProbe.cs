using System;

namespace RetroTool
{
    internal static class CoreOptionsProbe
    {
        private static void Main(string[] args)
        {
            if (args.Length < 1) { Console.WriteLine("CoreOptionsProbe <core.dll>"); return; }
            Environment.SetEnvironmentVariable("RETROTOOL_CAPTURE_CORE_OPTIONS", "1");
            using (LibretroCore core = new LibretroCore())
            {
                core.UseAudio = false;
                core.Load(args[0]);
                core.Init();
                Console.WriteLine("core=" + core.CoreName + " options=" + core.CoreOptions.Count);
                foreach (CoreOptionDef d in core.CoreOptions)
                {
                    Console.WriteLine(string.Format("[{0}] {1} | {2} | default={3} | values={4}",
                        d.Category, d.Key, d.Desc, d.DefaultValue, d.Values.Count));
                }
            }
        }
    }
}
