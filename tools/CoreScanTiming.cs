using System;
using System.Diagnostics;
using System.IO;

namespace RetroTool
{
    /// <summary>逐 DLL 计时：读 cores\ 下每个核心的 name/version 要多久（定位设置页冷启动慢在哪）。</summary>
    internal static class CoreScanTiming
    {
        private static void Main(string[] args)
        {
            string root = args.Length > 0 ? args[0] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "cores");
            root = Path.GetFullPath(root);
            string[] files = Directory.GetFiles(root, "*.dll", SearchOption.AllDirectories);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            Stopwatch all = Stopwatch.StartNew();
            double worst = 0;
            string worstFile = "";
            foreach (string f in files)
            {
                string name, version;
                Stopwatch sw = Stopwatch.StartNew();
                LibretroCore.PeekSystemInfo(f, out name, out version);
                sw.Stop();
                double ms = sw.Elapsed.TotalMilliseconds;
                if (ms > worst) { worst = ms; worstFile = Path.GetFileName(f); }
                Console.WriteLine(string.Format("{0,7:0.0}ms  {1,-45} {2}", ms, Path.GetFileName(f), string.IsNullOrEmpty(name) ? "(fail)" : name + " " + version));
            }
            Console.WriteLine(string.Format("TOTAL {0:0.0}ms files={1} worst={2:0.0}ms {3}", all.Elapsed.TotalMilliseconds, files.Length, worst, worstFile));
        }
    }
}
