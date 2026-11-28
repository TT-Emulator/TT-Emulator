using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 真实 PSP 游戏（山脊赛车 2）实机跑：按脚本过 SELECT/START/○ 进比赛，
    /// 到比赛后逐秒采样核心帧率/重绘次数/长帧，并截图。
    /// 用法：PspRaceTest.exe &lt;iso&gt; [core] [--shot out.png]
    /// </summary>
    internal static class PspRaceTest
    {
        private static readonly StringBuilder Log = new StringBuilder();
        private static MainForm _form;
        private static int _tick;
        private static long _prevFrames, _prevPaints;
        private static DateTime _prevAt;
        private static double _sumFrames, _sumPaints;
        private static int _samples;
        private static string _shot;
        private static string _statePath;
        private static LibretroCore _core;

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

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.WriteLine("usage: PspRaceTest <iso> [core] [--shot out.png]");
                return;
            }
            string rom = args[0];
            string core = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--shot" && i + 1 < args.Length) _shot = args[i + 1];
                else if (args[i] == "--state" && i + 1 < args.Length) _statePath = args[i + 1];
            }

            try
            {
                _form = new MainForm(rom, core, false, null, null, 0, true);
                _core = (LibretroCore)typeof(MainForm).GetField("_core", BindingFlags.NonPublic | BindingFlags.Instance)
                    .GetValue(_form);
                _form.Shown += delegate
                {
                    Timer t = new Timer();
                    t.Interval = 1000;
                    t.Tick += delegate
                    {
                        _tick++;
                        try
                        {
                            if (_statePath != null)
                            {
                                if (_tick == 5)
                                {
                                    byte[] st = File.ReadAllBytes(_statePath);
                                    bool ok = (bool)Call("UnserializeForState", st);
                                    Log.AppendLine("t=5 读比赛状态 " + st.Length + " B ok=" + ok);
                                }
                                else if (_tick == 8)
                                {
                                    if (_shot != null)
                                    {
                                        using (Bitmap bmp = new Bitmap(_form.ClientSize.Width, _form.ClientSize.Height))
                                        {
                                            _form.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                                            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_shot)));
                                            bmp.Save(_shot, ImageFormat.Png);
                                        }
                                        Log.AppendLine("t=8 shot=" + _shot);
                                    }
                                    _prevFrames = _core.FrameCount;
                                    _prevPaints = PaintCount();
                                    _prevAt = DateTime.Now;
                                    _core.MaxRunGapMs = 0;
                                    _core.LongRunGaps = 0;
                                }
                                else if (_tick > 8)
                                {
                                    DateTime now = DateTime.Now;
                                    double dt = (now - _prevAt).TotalSeconds;
                                    double fps = (_core.FrameCount - _prevFrames) / dt;
                                    double paints = (PaintCount() - _prevPaints) / dt;
                                    _prevFrames = _core.FrameCount;
                                    _prevPaints = PaintCount();
                                    _prevAt = now;
                                    _sumFrames += fps;
                                    _sumPaints += paints;
                                    _samples++;
                                    Log.AppendLine(string.Format(
                                        "t={0,3} fps={1,5:0.0} paint={2,5:0.0} maxGap={3,5:0.0} longRuns={4}",
                                        _tick, fps, paints, _core.MaxRunGapMs, _core.LongRunGaps));
                                    _core.MaxRunGapMs = 0;
                                    _core.LongRunGaps = 0;
                                }
                            }
                            else switch (_tick)
                            {
                                case 12:
                                    Tap(Keys.RShiftKey);   // SELECT
                                    Log.AppendLine("t=12 SELECT");
                                    break;
                                case 25:
                                case 31:
                                case 38:
                                case 45:
                                    Tap(Keys.Enter);       // START
                                    Log.AppendLine("t=" + _tick + " START");
                                    break;
                                case 50:
                                case 56:
                                case 62:
                                case 68:
                                case 74:
                                case 80:
                                case 86:
                                case 92:
                                    Tap(Keys.X);           // ○ (libretro A)
                                    Log.AppendLine("t=" + _tick + " A(○)");
                                    break;
                                case 100:
                                    _prevFrames = _core.FrameCount;
                                    _prevPaints = PaintCount();
                                    _prevAt = DateTime.Now;
                                    _core.MaxRunGapMs = 0;
                                    _core.LongRunGaps = 0;
                                    break;
                                case 114:
                                    if (_shot != null)
                                    {
                                        using (Bitmap bmp = new Bitmap(_form.ClientSize.Width, _form.ClientSize.Height))
                                        {
                                            _form.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                                            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_shot)));
                                            bmp.Save(_shot, ImageFormat.Png);
                                        }
                                        Log.AppendLine("t=114 shot=" + _shot);
                                    }
                                    break;
                                default:
                                    if (_tick > 100)
                                    {
                                        DateTime now = DateTime.Now;
                                        double dt = (now - _prevAt).TotalSeconds;
                                        double fps = (_core.FrameCount - _prevFrames) / dt;
                                        double paints = (PaintCount() - _prevPaints) / dt;
                                        _prevFrames = _core.FrameCount;
                                        _prevPaints = PaintCount();
                                        _prevAt = now;
                                        _sumFrames += fps;
                                        _sumPaints += paints;
                                        _samples++;
                                        Log.AppendLine(string.Format(
                                            "t={0,3} fps={1,5:0.0} paint={2,5:0.0} maxGap={3,5:0.0} longRuns={4}",
                                            _tick, fps, paints, _core.MaxRunGapMs, _core.LongRunGaps));
                                        _core.MaxRunGapMs = 0;
                                        _core.LongRunGaps = 0;
                                    }
                                    break;
                            }

                            if (_tick >= (_statePath != null ? 24 : 116))
                            {
                                t.Stop();
                                double avgF = _sumFrames / Math.Max(1, _samples);
                                double avgP = _sumPaints / Math.Max(1, _samples);
                                Log.AppendLine("avg_fps=" + avgF.ToString("0.0") + " avg_paint=" + avgP.ToString("0.0"));
                                Log.AppendLine("RESULT: " + ((_samples > 0 && avgF >= 55.0 && avgP >= 55.0) ? "PASS" : "FAIL"));
                                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "psp-race-report.txt"),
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
