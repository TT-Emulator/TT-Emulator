using System;
using System.Diagnostics;
using System.Reflection;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 设置页打开耗时：不载游戏，直接构造 SystemSettingsForm，打印 ctor_ms / show_ms。
    /// 用法：SettingsOpenTiming [times]   （times 默认 2，第二次走内存缓存）
    /// </summary>
    internal static class SettingsOpenTiming
    {
        [STAThread]
        private static void Main(string[] args)
        {
            int times = args.Length > 0 ? int.Parse(args[0]) : 2;
            Application.EnableVisualStyles();
            for (int i = 1; i <= times; i++)
            {
                Stopwatch sw = Stopwatch.StartNew();
                using (SystemSettingsForm f = new SystemSettingsForm(
                    ScaleMode.Fit, InactiveMode.None, 100, "", true,
                    "Auto", "Grayscale", true, true,
                    null, "Top/Bottom", 0, "Touch", "DS", true, "Split", "", false, "Cubic",
                    false, false, false, false, false, false,
                    "off", 100, true, "none", "", false, "",
                    2.8f, 6.0f,
                    "480x272", "JIT", false, true, true,
                    null, "", "", 0, 1, true, "Off", "Off", "jp", "backup"))
                {
                    long ctor = sw.ElapsedMilliseconds;
                    Stopwatch show = Stopwatch.StartNew();
                    f.Show();
                    Application.DoEvents();
                    show.Stop();
                    Console.WriteLine("open#" + i + " ctor_ms=" + ctor + " show_ms=" + show.ElapsedMilliseconds +
                        " tabs=" + f.Tabs.TabCount);
                    if (args.Length > 1 && args[1] == "refresh")
                    {
                        Stopwatch rs = Stopwatch.StartNew();
                        typeof(SystemSettingsForm).GetMethod("RefreshCoresAndBios", BindingFlags.NonPublic | BindingFlags.Instance)
                            .Invoke(f, null);
                        Application.DoEvents();
                        Console.WriteLine("refresh_ms=" + rs.ElapsedMilliseconds);
                    }
                    f.Close();
                }
            }
        }
    }
}
