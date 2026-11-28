using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// PSP 即时存档验收：真实 MainForm 里 SaveState(1) → 跑一段 → LoadState(1)，
    /// 报告 .rhs 文件大小、核心是否仍在跑、读档后帧是否恢复（PSP 状态约 80 MB）。
    /// 用法：PspStateTest.exe &lt;rom&gt; [core] [--secs N]
    /// </summary>
    internal static class PspStateTest
    {
        private static readonly StringBuilder Log = new StringBuilder();
        private static MainForm _form;
        private static int _tick;
        private static int _savedTick = -1;
        private static string _rom;
        private static long _stateSize = -1;
        private static bool _loadOnly;

        private static object Call(string name, params object[] args)
        {
            MethodInfo m = typeof(MainForm).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance);
            return m.Invoke(_form, args);
        }

        private static LibretroCore Core()
        {
            return (LibretroCore)typeof(MainForm).GetField("_core", BindingFlags.NonPublic | BindingFlags.Instance)
                .GetValue(_form);
        }

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.WriteLine("usage: PspStateTest <rom> [core] [--secs N]");
                return;
            }
            _rom = args[0];
            string core = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : null;
            for (int i = 0; i < args.Length; i++) if (args[i] == "--load") _loadOnly = true;

            try
            {
                _form = new MainForm(_rom, core, false, null, null, 0, true);
                _form.Shown += delegate
                {
                    Timer t = new Timer();
                    t.Interval = 1000;
                    t.Tick += delegate
                    {
                        _tick++;
                        try
                        {
                            if (!_loadOnly && _tick == 6)
                            {
                                Call("SaveState", 1);
                                string rhs = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(_rom)),
                                    Path.GetFileNameWithoutExtension(_rom) + ".rhs");
                                _stateSize = File.Exists(rhs) ? new FileInfo(rhs).Length : -1;
                                Log.AppendLine("save slot1: coreHasGame=" + (Core() != null && Core().HasGame) +
                                    " rhs=" + rhs + " size=" + _stateSize);
                            }
                            else if (_tick == (_loadOnly ? 6 : 9))
                            {
                                if (_loadOnly)
                                {
                                    string rhs = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(_rom)),
                                        Path.GetFileNameWithoutExtension(_rom) + ".rhs");
                                    _stateSize = File.Exists(rhs) ? new FileInfo(rhs).Length : -1;
                                    Log.AppendLine("load-only: rhs=" + rhs + " size=" + _stateSize);
                                }
                                Call("LoadState", 1);
                                LibretroCore c = Core();
                                Log.AppendLine("load slot1: hasGame=" + (c != null && c.HasGame) +
                                    " frame=" + (c == null || c.FrameBitmap == null ? "(null)" :
                                        c.FrameBitmap.Width + "x" + c.FrameBitmap.Height) +
                                    " frameCount=" + (c == null ? 0 : c.FrameCount));
                            }
                            else if (_tick >= (_loadOnly ? 8 : 11))
                            {
                                t.Stop();
                                LibretroCore c = Core();
                                bool ok = c != null && c.HasGame && c.FrameBitmap != null &&
                                          c.FrameBitmap.Width >= 256;
                                Log.AppendLine("after: hasGame=" + (c != null && c.HasGame) +
                                    " frame=" + (c == null || c.FrameBitmap == null ? "(null)" :
                                        c.FrameBitmap.Width + "x" + c.FrameBitmap.Height));
                                Log.AppendLine("RESULT: " + ((ok && _stateSize > 0) ? "PASS" : "FAIL"));
                                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                                    "psp-state-report.txt"), Log.ToString(), Encoding.UTF8);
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
