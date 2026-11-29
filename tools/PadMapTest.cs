using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 验证：载入 PSP 后，MainForm._padMap 必须是 gamepad-psp.txt 的映射（a=B/b=A/x=Y/y=X），
    /// 不能还停留在构造时的 GBA 默认映射；否则玩家在 PSP 页设的手柄键不会生效。
    /// 用法：PadMapTest.exe &lt;psp.iso|pbp&gt;
    /// </summary>
    internal static class PadMapTest
    {
        private static readonly StringBuilder Log = new StringBuilder();
        private static int _fail;

        private static void Check(bool ok, string s)
        {
            Log.AppendLine((ok ? "[ok] " : "[FAIL] ") + s);
            if (!ok) _fail++;
        }

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length < 1) { Console.WriteLine("usage: PadMapTest <psp content>"); return; }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            MainForm mf = null;
            try
            {
                mf = new MainForm(args[0], "cores\\SONY_PLAYSTATION_PORTABLE\\core\\ppsspp_libretro.dll", false, null, null, 0, true);
                LibretroCore core = (LibretroCore)typeof(MainForm)
                    .GetField("_core", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(mf);
                GamepadMapping pad = (GamepadMapping)typeof(MainForm)
                    .GetField("_padMap", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(mf);
                KeyBindingConfig keys = (KeyBindingConfig)typeof(MainForm)
                    .GetField("_keys", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(mf);
                mf.Shown += delegate
                {
                    Timer t = new Timer();
                    t.Interval = 5000;
                    t.Tick += delegate
                    {
                        t.Stop();
                        try
                        {
                            Check(core != null && core.HasGame, "PSP 游戏载入");
                            Check(pad.Get(Actions.A) == GamepadInput.B, "PSP 手柄映射 A(○) = 手柄 B（实际 " + pad.Get(Actions.A) + "）");
                            Check(pad.Get(Actions.B) == GamepadInput.A, "PSP 手柄映射 B(×) = 手柄 A（实际 " + pad.Get(Actions.B) + "）");
                            Check(pad.Get(Actions.X) == GamepadInput.Y, "PSP 手柄映射 X(△) = 手柄 Y（实际 " + pad.Get(Actions.X) + "）");
                            Check(pad.Get(Actions.Y) == GamepadInput.X, "PSP 手柄映射 Y(□) = 手柄 X（实际 " + pad.Get(Actions.Y) + "）");
                            Check(keys != null, "PSP 键盘映射已载入（" + (keys == null ? "null" : "ok") + "）");
                        }
                        catch (Exception ex)
                        {
                            Log.AppendLine("[EX] " + ex.GetType().Name + ": " + ex.Message);
                            _fail++;
                        }
                        Log.AppendLine(_fail == 0 ? "RESULT: PASS" : ("RESULT: FAIL (" + _fail + ")"));
                        File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "padmap-report.txt"),
                            Log.ToString(), Encoding.UTF8);
                        Console.Write(Log.ToString());
                        mf.Close();
                    };
                    t.Start();
                };
                Application.Run(mf);
            }
            catch (Exception ex)
            {
                Console.WriteLine("[error] " + ex);
            }
        }
    }
}
