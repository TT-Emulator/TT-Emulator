using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 复现“同一进程里连续载入多个平台的游戏，最后载入 3DS 游戏看是否周期性卡顿”。
    /// 用法：MultiLoadPerfProbe.exe &lt;rom1&gt; &lt;rom2&gt; ... &lt;romN&gt; [--hold 秒]
    /// 会在 baseDir\notes\perf.log 里写逐秒性能日志（RETROTOOL_PERF_LOG=1）。
    /// </summary>
    internal static class MultiLoadPerfProbe
    {
        [STAThread]
        private static void Main(string[] args)
        {
            string[] roms = args;
            int hold = 15;
            if (roms.Length >= 2 && roms[roms.Length - 2] == "--hold")
            {
                int.TryParse(roms[roms.Length - 1], out hold);
                string[] trimmed = new string[roms.Length - 2];
                Array.Copy(roms, trimmed, trimmed.Length);
                roms = trimmed;
            }
            if (roms.Length < 2)
            {
                Console.WriteLine("usage: MultiLoadPerfProbe <rom1> <rom2> ... <romN> [--hold sec]");
                return;
            }
            Environment.SetEnvironmentVariable("RETROTOOL_PERF_LOG", "1");
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs te)
            {
                try
                {
                    string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
                    Directory.CreateDirectory(dir);
                    File.AppendAllText(Path.Combine(dir, "probe-error.log"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + " " + te.Exception + "\r\n\r\n");
                }
                catch { }
            };

            MainForm form = new MainForm(roms[0], null, false, null, null, 0, true);
            MethodInfo load = typeof(MainForm).GetMethod("LoadRom", BindingFlags.NonPublic | BindingFlags.Instance);
            Timer timer = new Timer();
            timer.Interval = 7000;
            int index = 0;
            DateTime lastLoadAt = DateTime.MinValue;
            string lastRom = roms[0];
            timer.Tick += delegate
            {
                if (index == 0)
                {
                    timer.Interval = 7000;
                }
                if (index < roms.Length - 1)
                {
                    index++;
                    lastRom = roms[index];
                    lastLoadAt = DateTime.Now;
                    Console.WriteLine(DateTime.Now.ToString("HH:mm:ss") + " load " + lastRom);
                    try { load.Invoke(form, new object[] { lastRom }); }
                    catch (Exception ex) { Console.WriteLine("load failed: " + ex); }
                    if (index == roms.Length - 1)
                    {
                        /* 最后一个游戏载入后观察 hold 秒再退出 */
                        timer.Interval = 1000;
                    }
                }
                else if ((DateTime.Now - lastLoadAt).TotalSeconds >= hold)
                {
                    timer.Stop();
                    Console.WriteLine(DateTime.Now.ToString("HH:mm:ss") + " done, closing");
                    try { form.Close(); } catch { }
                }
            };
            form.Shown += delegate
            {
                lastLoadAt = DateTime.Now;
                Console.WriteLine(DateTime.Now.ToString("HH:mm:ss") + " shown with " + lastRom);
                timer.Start();
            };
            Application.Run(form);
        }
    }
}
