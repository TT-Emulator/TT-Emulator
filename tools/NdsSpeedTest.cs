using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// NDS 速度/排帧实测：跑真实 MainForm，逐秒采样
    ///   - 核心实际跑帧数（LibretroCore.FrameCount）
    ///   - 实际重绘次数（MainForm.PaintCount）
    ///   - 音频队列 / 欠载
    /// 判定：核心帧率应≈核心 av.timing.fps（NDS 59.826）；明显低就是“真的跑慢了”，
    ///       帧率够但重绘少就是“掉画面”（卡顿但不慢）。
    /// 用法：NdsSpeedTest.exe &lt;rom&gt; [core] [--secs N]
    /// </summary>
    internal static class NdsSpeedTest
    {
        private static readonly StringBuilder Report = new StringBuilder();
        private static MainForm _form;
        private static long _prevFrames;
        private static long _prevPaints;
        private static DateTime _prevAt;
        private static int _secs = 12;
        private static int _tick;
        private static double _coreFps;

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length < 1)
            {
                Console.WriteLine("usage: NdsSpeedTest <rom> [core] [--secs N]");
                return;
            }

            string rom = args[0];
            string core = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : null;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--secs") int.TryParse(args[i + 1], out _secs);
            }

            try
            {
                _form = new MainForm(rom, core, false, null, null, 0, true);
                _form.Shown += delegate
                {
                    Timer t = new Timer();
                    t.Interval = 1000;
                    t.Tick += delegate
                    {
                        try
                        {
                            Sample();
                        }
                        catch (Exception ex)
                        {
                            Report.AppendLine("[error] " + ex.Message);
                        }
                        if (++_tick >= _secs)
                        {
                            t.Stop();
                            Report.AppendLine("[done] avg_emu=" + (_avgFrames / _secs).ToString("0.0") +
                                " avg_paint=" + (_avgPaints / _secs).ToString("0.0") +
                                " core_fps=" + _coreFps.ToString("0.000"));
                            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "nds-speed-report.txt"),
                                Report.ToString(), Encoding.UTF8);
                            Console.Write(Report.ToString());
                            _form.Close();
                        }
                    };
                    _prevAt = DateTime.Now;
                    _prevFrames = FrameCount();
                    _prevPaints = PaintCount();
                    t.Start();
                };
                Application.Run(_form);
            }
            catch (Exception ex)
            {
                Console.WriteLine("[error] " + ex);
            }
        }

        private static long _prevGuard;
        private static long _prevSlow;
        private static long _prevTiny;
        private static long _prevMid;
        private static long _prevLong;
        private static long _prevLongRuns;
        private static long _prevLongPaints;
        private static long _prevPaintTicks;
        private static long _prevPaintCount;
        private static double _avgFrames;
        private static double _avgPaints;

        private static LibretroCore Core()
        {
            FieldInfo f = typeof(MainForm).GetField("_core", BindingFlags.NonPublic | BindingFlags.Instance);
            return (LibretroCore)f.GetValue(_form);
        }

        private static long FrameCount()
        {
            LibretroCore c = Core();
            return c == null ? 0 : c.FrameCount;
        }

        private static long PaintCount()
        {
            FieldInfo f = typeof(MainForm).GetField("PaintCount", BindingFlags.NonPublic | BindingFlags.Instance);
            return (long)f.GetValue(_form);
        }

        private static void Sample()
        {
            LibretroCore c = Core();
            if (c == null) return;
            if (_coreFps <= 0) _coreFps = c.AvInfo.timing.fps;

            long frames = c.FrameCount;
            long paints = PaintCount();
            DateTime now = DateTime.Now;
            double dt = (now - _prevAt).TotalSeconds;
            double emu = (frames - _prevFrames) / dt;
            double paint = (paints - _prevPaints) / dt;
            _prevFrames = frames;
            _prevPaints = paints;
            _prevAt = now;

            _avgFrames += emu;
            _avgPaints += paint;

            long paintTicks = (long)typeof(MainForm).GetField("PaintTicks",
                BindingFlags.NonPublic | BindingFlags.Instance).GetValue(_form);
            double paintMs = (paintTicks - _prevPaintTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency / Math.Max(1, paints - _prevPaintCount);
            _prevPaintTicks = paintTicks;
            _prevPaintCount = paints;

            double maxGap = (double)typeof(MainForm).GetField("MaxPaintGapMs",
                BindingFlags.NonPublic | BindingFlags.Instance).GetValue(_form);
            long longPaints = (long)typeof(MainForm).GetField("LongPaintGaps",
                BindingFlags.NonPublic | BindingFlags.Instance).GetValue(_form);
            double maxRun = c.MaxRunGapMs;
            long longRuns = c.LongRunGaps;
            typeof(MainForm).GetField("MaxPaintGapMs", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(_form, 0.0);
            c.MaxRunGapMs = 0;

            Report.AppendLine(string.Format(
                "{0,2}s emu={1,6:0.0} | gaps tiny={2,2} mid={3,2} long={4,2} max={5,5:0.0} | frame={6,4:1}ms | q={7,5:0.0}",
                _tick + 1, emu, c.RunGapTiny - _prevTiny, c.RunGapMid - _prevMid, c.RunGapLong - _prevLong,
                maxRun, c.MaxFrameMs,
                (double)typeof(MainForm).GetField("MaxPaceMs", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(_form),
                c.AudioQueuedMs) + " guard=" + ((long)typeof(MainForm).GetField("GuardHits", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(_form) - _prevGuard) +
                " " + c.AudioStats());
            _prevGuard = (long)typeof(MainForm).GetField("GuardHits", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(_form);
            typeof(MainForm).GetField("MaxLockWaitMs", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(_form, 0.0);
            typeof(MainForm).GetField("MaxPaceMs", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(_form, 0.0);
            _prevSlow = c.SlowFrames;
            c.MaxFrameMs = 0;
            _prevSlow = c.SlowFrames;
            c.MaxFrameMs = 0;
            _prevTiny = c.RunGapTiny;
            _prevMid = c.RunGapMid;
            _prevLong = c.RunGapLong;
            _prevLongRuns = longRuns;
            _prevLongPaints = longPaints;
        }
    }
}
