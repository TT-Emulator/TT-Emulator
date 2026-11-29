using System;
using System.Diagnostics;
using System.IO;

namespace RetroTool
{
    internal static class PsBench
    {
        private static void Main(string[] args)
        {
            if (args.Length < 2) { Console.WriteLine("usage: PsBench <core> <cue>"); return; }
            try
            {
                LibretroCore c = new LibretroCore();
                c.UseAudio = false;
                c.SystemDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "system");
                c.SaveDirectory = Path.Combine(Path.GetTempPath(), "psbench-save");
                c.Platform = RetroPlatform.PS;
                if (args[0].IndexOf("swanstation", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    c.SetCoreOption("swanstation_GPU_Renderer", "Software");
                    c.SetCoreOption("swanstation_GPU_UseThread", "Disabled");
                    c.SetCoreOption("swanstation_BIOS_PathNTSCJ", "psxonpsp660.bin");
                }
                c.CoreMessage += delegate(string m) { Console.WriteLine("MSG " + m); };
                c.Load(args[0]);
                c.Init();
                if (!c.LoadGame(args[1])) { Console.WriteLine("load failed"); return; }
                for (int i = 0; i < 120; i++) c.Run(); // warm-up
                Stopwatch sw = Stopwatch.StartNew();
                int n = 600;
                for (int i = 0; i < n; i++) c.Run();
                sw.Stop();
                double ms = sw.Elapsed.TotalMilliseconds / n;
                Console.WriteLine("core=" + Path.GetFileName(args[0]) + " avfps=" + c.AvInfo.timing.fps.ToString("0.000") + " pixel=" + c.PixelFormatName + " sram=" + c.GetSaveRamSize() + " rtc=" + c.GetRtcSize() + " ms/frame=" + ms.ToString("0.00") + " fps=" + (1000.0 / ms).ToString("0.0"));
                c.Dispose();
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAIL " + ex.GetType().Name + ": " + ex.Message);
            }
        }
    }
}
