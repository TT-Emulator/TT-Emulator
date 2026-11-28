using System;
using System.Diagnostics;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class SettingsTimingTest
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            if (args.Length > 0 && args[0] == "scan")
            {
                Stopwatch scan = Stopwatch.StartNew();
                foreach (PlatformDef def in PlatformRegistry.Platforms)
                {
                    if (!def.Supported || !CoreRegistry.HasCore(def.Id)) continue;
                    long t0 = scan.ElapsedMilliseconds;
                    int n = CoreRegistry.ScanCores(def.Id).Count;
                    Console.WriteLine("scan " + def.Id + " n=" + n + " ms=" + (scan.ElapsedMilliseconds - t0));
                }
                Console.WriteLine("scan_total_ms=" + scan.ElapsedMilliseconds);
            }
            Stopwatch sw = Stopwatch.StartNew();
            using (SystemSettingsForm f = new SystemSettingsForm(ScaleMode.Fit, InactiveMode.None, 100, "", true,
                GbDisplay.AutoModel, GbDisplay.DefaultPalette, true, true, null,
                "Top/Bottom", 0, "Touch", "DS", true, "Split", "", true, "Cubic", false, false, false,
                false, false, false, "off", 100, true, "none", "", false, "", 2.8f, 6.0f))
            {
                sw.Stop();
                Console.WriteLine("ctor_ms=" + sw.ElapsedMilliseconds);
                Stopwatch show = Stopwatch.StartNew();
                f.Show();
                Application.DoEvents();
                show.Stop();
                Console.WriteLine("show_ms=" + show.ElapsedMilliseconds + " tabs=" + f.Tabs.TabCount);
                f.Close();
            }
        }
    }
}
