using System;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>验证每帧输入 mask 同时包含键盘和手柄按钮（避免 Run 前把手柄清掉）。</summary>
    internal static class PadMaskTest
    {
        private static readonly StringBuilder Log = new StringBuilder();
        private static int _fail;

        private static void Check(bool ok, string s)
        {
            Log.AppendLine((ok ? "[ok] " : "[FAIL] ") + s);
            if (!ok) _fail++;
        }

        private static object Field(object o, string name)
        {
            return o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o);
        }

        private static object Call(object o, string name, params object[] args)
        {
            return o.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(o, args);
        }

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length < 1) { Console.WriteLine("usage: PadMaskTest <psp content>"); return; }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                MainForm mf = new MainForm(args[0], "cores\\SONY_PLAYSTATION_PORTABLE\\core\\ppsspp_libretro.dll", false, null, null, 0, true);
                mf.Shown += delegate
                {
                    Timer t = new Timer();
                    t.Interval = 4000;
                    t.Tick += delegate
                    {
                        t.Stop();
                        try
                        {
                            bool[] pad = (bool[])Field(mf, "_padButtons");
                            bool[] live = (bool[])Field(mf, "_liveButtons");
                            pad[0] = true;
                            int mask = (ushort)Call(mf, "BuildInputMask");
                            Check((mask & 1) != 0, "BuildInputMask 含手柄按钮 0（mask=0x" + mask.ToString("X") + "）");
                            pad[0] = false;
                            live[5] = true;
                            mask = (ushort)Call(mf, "BuildInputMask");
                            Check((mask & (1 << 5)) != 0, "BuildInputMask 仍含键盘按钮 5（mask=0x" + mask.ToString("X") + "）");
                            live[5] = false;
                        }
                        catch (Exception ex)
                        {
                            Log.AppendLine("[EX] " + ex.GetType().Name + ": " + ex.Message);
                            _fail++;
                        }
                        Log.AppendLine(_fail == 0 ? "RESULT: PASS" : ("RESULT: FAIL (" + _fail + ")"));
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
