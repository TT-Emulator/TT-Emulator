using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 通用真实游戏浸泡/取证：真实 MainForm 跑 N 秒，按秒打印 fps/重绘/长帧，
    /// 可选按键脚本（秒:键名）和定时截图。给《战神：斯巴达之魂》这类重游戏用。
    /// 用法：
    ///   PspSoakTest.exe &lt;iso&gt; [core] [--secs 60] [--shot-dir 目录] [--shot-every 10]
    ///                  [--keys "12:select,20:start,30:a,40:a"]
    /// 键名：up/down/left/right/a/b/x/y/l/r/start/select（a=○、b=×，与 PPSSPP 映射一致）。
    /// </summary>
    internal static class PspSoakTest
    {
        private static readonly StringBuilder Log = new StringBuilder();
        private static MainForm _form;
        private static LibretroCore _core;
        private static int _secs = 60;
        private static int _shotEvery = 10;
        private static string _shotDir;
        private static readonly Dictionary<int, string> KeyAt = new Dictionary<int, string>();
        private static int _qteAt = -1;
        private static int _qteSeconds;
        private static int _tick;
        private static long _prevFrames, _prevPaints;
        private static DateTime _prevAt;
        private static double _sumFps, _sumPaint;
        private static int _samples;
        private static double _maxGap;
        private static long _longRuns;

        private static readonly Dictionary<string, Keys> KeyMap = new Dictionary<string, Keys>(StringComparer.OrdinalIgnoreCase)
        {
            { "up", Keys.Up }, { "down", Keys.Down }, { "left", Keys.Left }, { "right", Keys.Right },
            { "a", Keys.X }, { "b", Keys.Z }, { "x", Keys.U }, { "y", Keys.I },
            { "l", Keys.A }, { "r", Keys.S }, { "start", Keys.Enter }, { "select", Keys.RShiftKey },
        };

        private static object Call(string name, params object[] args)
        {
            return typeof(MainForm).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(_form, args);
        }

        private static void Tap(Keys key)
        {
            Call("HandleGameKeyDown", key);
            Application.DoEvents();
            System.Threading.Thread.Sleep(90);
            Call("HandleGameKeyUp", key);
            Application.DoEvents();
        }

        private static long PaintCount()
        {
            return (long)typeof(MainForm).GetField("PaintCount", BindingFlags.NonPublic | BindingFlags.Instance)
                .GetValue(_form);
        }

        /// <summary>
        /// 窗口截图。DrawToBitmap 会向窗口发 WM_PRINT，并在这条 UI 线程上读子控件的
        /// DIB 位图；Vulkan 路径的渲染线程同时在往那块位图里写（60/s），GDI+ 偶发抛
        /// 异常把整个进程带走（实测 2x/4x 跑十几秒就 0xC0000409）。截图是诊断手段，
        /// 失败就记一笔继续跑，不能让一次截图毁掉整轮 soak。
        /// </summary>
        private static void Shot(int second)
        {
            if (string.IsNullOrEmpty(_shotDir)) return;
            try
            {
                Directory.CreateDirectory(_shotDir);
                /* DrawToBitmap 会把非客户区（边框+标题栏）也画进来，实测偏移 (8,31)：
                   用客户区大小的位图去接整窗，会右下裁掉一条、左上多出边框，截图里绿框看着不对称。
                   改成先画整窗，再按客户区原点裁剪。 */
                Point clientOrigin = _form.PointToScreen(Point.Empty);
                int dx = Math.Max(0, clientOrigin.X - _form.Left);
                int dy = Math.Max(0, clientOrigin.Y - _form.Top);
                using (Bitmap full = new Bitmap(_form.Width, _form.Height))
                {
                    _form.DrawToBitmap(full, new Rectangle(0, 0, full.Width, full.Height));
                    int cw = Math.Max(1, Math.Min(_form.ClientSize.Width, full.Width - dx));
                    int ch = Math.Max(1, Math.Min(_form.ClientSize.Height, full.Height - dy));
                    Rectangle crop = (dx > 0 || dy > 0)
                        ? new Rectangle(dx, dy, cw, ch)
                        : new Rectangle(0, 0, cw, ch);
                    using (Bitmap bmp = full.Clone(crop, full.PixelFormat))
                    {
                        bmp.Save(Path.Combine(_shotDir, "t" + second.ToString("000") + ".png"), ImageFormat.Png);
                    }
                }
            }
            catch (Exception ex)
            {
                try
                {
                    File.AppendAllText(Path.Combine(_shotDir, "shot-errors.log"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + " t=" + second + " " + ex.GetType().Name + ": " + ex.Message + "\r\n");
                }
                catch { }
            }
        }

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.WriteLine("usage: PspSoakTest <iso> [core] [--secs N] [--shot-dir DIR] [--shot-every S] [--keys \"12:select,20:start\"]");
                return;
            }
            string rom = args[0];
            string core = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--secs" && i + 1 < args.Length) int.TryParse(args[i + 1], out _secs);
                else if (args[i] == "--shot-dir" && i + 1 < args.Length) _shotDir = args[i + 1];
                else if (args[i] == "--shot-every" && i + 1 < args.Length) int.TryParse(args[i + 1], out _shotEvery);
                else if (args[i] == "--keys" && i + 1 < args.Length)
                {
                    foreach (string item in args[i + 1].Split(','))
                    {
                        string[] kv = item.Split(':');
                        int at;
                        if (kv.Length == 2 && int.TryParse(kv[0], out at)) KeyAt[at] = kv[1].Trim();
                    }
                }
                else if (args[i] == "--qte" && i + 1 < args.Length)
                {
                    string[] kv = args[i + 1].Split(':');
                    int at;
                    if (kv.Length == 2 && int.TryParse(kv[0], out at) && int.TryParse(kv[1], out _qteSeconds))
                    {
                        _qteAt = at;
                    }
                }
            }

            try
            {
                _form = new MainForm(rom, core, false, null, null, 0, true);
                _core = (LibretroCore)typeof(MainForm).GetField("_core", BindingFlags.NonPublic | BindingFlags.Instance)
                    .GetValue(_form);
                _prevAt = DateTime.Now;
                _form.Shown += delegate
                {
                    Timer t = new Timer();
                    t.Interval = 1000;
                    t.Tick += delegate
                    {
                        _tick++;
                        try
                        {
                            string keyName;
                            if (KeyAt.TryGetValue(_tick, out keyName))
                            {
                                if (string.Equals(keyName, "f9", StringComparison.OrdinalIgnoreCase))
                                {
                                    Call("NextFdsDisk");
                                    Log.AppendLine("t=" + _tick + " key=f9 (换盘)");
                                }
                                else
                                {
                                Keys key;
                                if (KeyMap.TryGetValue(keyName, out key))
                                {
                                    Tap(key);
                                    Log.AppendLine("t=" + _tick + " key=" + keyName);
                                }
                                }
                            }

                            /* QTE：快速交替 L/R（战神开场的 QTE 需要）。 */
                            if (_qteAt > 0 && _tick == _qteAt)
                            {
                                int n = Math.Max(4, _qteSeconds * 6);
                                Log.AppendLine("t=" + _tick + " QTE L/R x" + n);
                                for (int i = 0; i < n; i++)
                                {
                                    Tap(i % 2 == 0 ? Keys.A : Keys.S);
                                    System.Threading.Thread.Sleep(30);
                                }
                            }

                            DateTime now = DateTime.Now;
                            double dt = (now - _prevAt).TotalSeconds;
                            double fps = (_core.FrameCount - _prevFrames) / dt;
                            double paint = (PaintCount() - _prevPaints) / dt;
                            _prevFrames = _core.FrameCount;
                            _prevPaints = PaintCount();
                            _prevAt = now;
                            if (_tick > 1)
                            {
                                _sumFps += fps;
                                _sumPaint += paint;
                                _samples++;
                            }
                            if (_core.MaxRunGapMs > _maxGap) _maxGap = _core.MaxRunGapMs;
                            _longRuns += _core.LongRunGaps;
                            Log.AppendLine(string.Format(
                                "t={0,3} fps={1,5:0.0} paint={2,5:0.0} maxGap={3,5:0.0} longRuns={4} audio[{5}]",
                                _tick, fps, paint, _core.MaxRunGapMs, _core.LongRunGaps, _core.AudioStats()));
                            _core.MaxRunGapMs = 0;
                            _core.LongRunGaps = 0;

                            if (_shotEvery > 0 && _tick % _shotEvery == 0) Shot(_tick);

                            if (_tick >= _secs)
                            {
                                t.Stop();
                                double avgF = _sumFps / Math.Max(1, _samples);
                                double avgP = _sumPaint / Math.Max(1, _samples);
                                /* 目标帧率取核心最后上报的 timing.fps：DC 的 30fps 游戏会被 Flycast
                                   报成 29.97（前端据此按 30Hz 排帧），不能拿 50 当硬门槛。 */
                                double targetF = _core.AvInfo.timing.fps > 1.0 ? _core.AvInfo.timing.fps : 60.0;
                                bool ok = _samples > 0 && _core.HasGame && avgF >= Math.Min(50.0, targetF * 0.9);
                                Log.AppendLine("avg_fps=" + avgF.ToString("0.0") + " avg_paint=" + avgP.ToString("0.0") +
                                    " target_fps=" + targetF.ToString("0.0") +
                                    " maxGapOverall=" + _maxGap.ToString("0.0") + " longRunsTotal=" + _longRuns);
                                Log.AppendLine("RESULT: " + (ok ? "PASS" : "FAIL"));
                                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "psp-soak-report.txt"),
                                    Log.ToString(), Encoding.UTF8);
                                Console.Write(Log.ToString());
                                _form.Close();
                            }
                        }
                        catch (Exception ex)
                        {
                            Log.AppendLine("[EX] " + ex.GetType().Name + ": " + ex.Message);
                        }
                    };
                    t.Start();
                };
                Application.Run(_form);
            }
            catch (Exception ex)
            {
                Console.WriteLine("[error] " + ex);
            }
        }
    }
}
