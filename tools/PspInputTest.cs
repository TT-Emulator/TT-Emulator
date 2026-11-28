using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// PSP 按键映射验收：真实 MainForm 里调用按键处理（等同键盘按下/松开），
    /// 逐个检查核心的 libretro 按键位：A(○)/B(×)/X(△)/Y(□)/L/R/Start/Select/十字。
    /// 用法：PspInputTest.exe &lt;rom&gt; [core]
    /// </summary>
    internal static class PspInputTest
    {
        private static readonly StringBuilder Log = new StringBuilder();
        private static int _fail;
        private static MainForm _form;
        private static LibretroCore _core;

        private static void Check(bool ok, string what)
        {
            Log.AppendLine((ok ? "[ok] " : "[FAIL] ") + what);
            if (!ok) _fail++;
        }

        private static void Call(string name, Keys key)
        {
            typeof(MainForm).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(_form, new object[] { key });
        }

        private static bool Press(Keys key, int libretroId, string label)
        {
            Call("HandleGameKeyDown", key);
            bool down = _core.GetButton(libretroId);
            Call("HandleGameKeyUp", key);
            bool up = !_core.GetButton(libretroId);
            Check(down && up, label + "：按下=" + down + " 松开回位=" + up);
            return down && up;
        }

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.WriteLine("usage: PspInputTest <rom> [core]");
                return;
            }
            string rom = args[0];
            string core = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : null;

            try
            {
                _form = new MainForm(rom, core, false, null, null, 0, true);
                _core = (LibretroCore)typeof(MainForm)
                    .GetField("_core", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(_form);

                _form.Shown += delegate
                {
                    Timer t = new Timer();
                    t.Interval = 4500;
                    t.Tick += delegate
                    {
                        t.Stop();
                        try
                        {
                            if (_core == null || !_core.HasGame)
                            {
                                Log.AppendLine("[FAIL] 核心没有载入游戏");
                                _fail++;
                            }
                            else
                            {
                                Press(Keys.X, 8, "A = ○（Circle）");
                                Press(Keys.Z, 0, "B = ×（Cross）");
                                Press(Keys.U, 9, "X = △（Triangle）");
                                Press(Keys.I, 1, "Y = □（Square）");
                                Press(Keys.A, 10, "L");
                                Press(Keys.S, 11, "R");
                                Press(Keys.Enter, 3, "Start");
                                Press(Keys.RShiftKey, 2, "Select");
                                Press(Keys.Up, 4, "十字 上");
                                Press(Keys.Down, 5, "十字 下");
                                Press(Keys.Left, 6, "十字 左");
                                Press(Keys.Right, 7, "十字 右");
                            }
                        }
                        catch (Exception ex)
                        {
                            Log.AppendLine("[EX] " + ex.GetType().Name + ": " + ex.Message);
                            _fail++;
                        }
                        Log.AppendLine(_fail == 0 ? "RESULT: PASS" : ("RESULT: FAIL (" + _fail + ")"));
                        File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "psp-input-report.txt"),
                            Log.ToString(), Encoding.UTF8);
                        Console.Write(Log.ToString());
                        _form.Close();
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
