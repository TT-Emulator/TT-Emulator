using System;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 2P 输入验证：真实 MainForm + 核心，分别按 1P/2P 默认键，读核心 port0/port1 按钮位。
    /// 用法：TwoPlayerTest.exe &lt;rom&gt; &lt;fc|sfc|md&gt;
    /// </summary>
    internal static class TwoPlayerTest
    {
        private static readonly StringBuilder Log = new StringBuilder();
        private static int _fail;

        private static void Check(bool ok, string s)
        {
            Log.AppendLine((ok ? "[ok] " : "[FAIL] ") + s);
            if (!ok) _fail++;
        }

        private static object Field(object o, string n)
        {
            return o.GetType().GetField(n, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o);
        }

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length < 2) { Console.WriteLine("usage: TwoPlayerTest <rom> <fc|sfc|md|pce|ps|ss|sms|gg|ngp>"); return; }
            string kind = args[1].ToLowerInvariant();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                MainForm mf = new MainForm(args[0], null, false, null, null, 0, true);
                mf.Shown += delegate
                {
                    Timer t = new Timer();
                    t.Interval = 4000;
                    t.Tick += delegate
                    {
                        t.Stop();
                        try
                        {
                            LibretroCore core = (LibretroCore)Field(mf, "_core");
                            Check(core != null && core.HasGame, "游戏已载入");
                            if (core == null || !core.HasGame) { Finish(mf); return; }

                            KeyBindingConfig k1 = (KeyBindingConfig)Field(mf, "_keys");
                            KeyBindingConfig k2 = (KeyBindingConfig)Field(mf, "_keys2");
                            /* 用户的键位可能被改过（SS 实测已被改成 a=H/b=J/…）：
                               不能按“默认键”硬编码，按当前配置里的实际绑定按键。 */
                            Action<string, int, int, string> tap = delegate(string action, int port, int id, string label)
                            {
                                KeyBindingConfig map = port == 1 ? k2 : k1;
                                Keys key = map == null ? Keys.None : map.Get(action);
                                if (key == Keys.None)
                                {
                                    Check(false, label + "（该动作未绑定按键）");
                                    return;
                                }
                                mf.HandleGameKeyDown(key);
                                Check(core.GetButton(port, id), label + "（" + key + "）→ id=" + id);
                                mf.HandleGameKeyUp(key);
                                Check(!core.GetButton(port, id), label + " 松开");
                            };

                            tap(Actions.A, 0, IdFor(kind, "a"), "1P A 到核心 port0");
                            tap(Actions.A, 1, IdFor(kind, "a"), "2P A 到核心 port1");
                            tap(Actions.Up, 1, 4, "2P 上 到核心 port1");
                            if (kind != "fc") tap(Actions.Start, 1, 3, "2P Start 到核心 port1");

                            if (kind == "md")
                            {
                                tap(Actions.B, 0, 0, "MD 1P B");
                                tap(Actions.C, 0, 8, "MD 1P C");
                                tap(Actions.MdX, 0, 10, "MD 1P X");
                                tap(Actions.MdY, 0, 9, "MD 1P Y");
                                tap(Actions.MdZ, 0, 11, "MD 1P Z");
                                tap(Actions.MdMode, 0, 2, "MD 1P Mode");
                            }

                            if (kind == "ss")
                            {
                                /* Saturn 标准手柄：A/B/C/X/Y/Z + L/R + Start；没有 Select/Mode。 */
                                string[] ssActions = { Actions.A, Actions.B, Actions.C, Actions.X, Actions.Y,
                                    Actions.MdZ, Actions.L, Actions.R, Actions.Start };
                                int[] ssIds = { 0, 8, 11, 1, 9, 10, 12, 13, 3 };
                                string[] ssNames = { "A", "B", "C", "X", "Y", "Z", "L", "R", "Start" };
                                for (int i = 0; i < ssActions.Length; i++)
                                {
                                    tap(ssActions[i], 0, ssIds[i], "SS 1P " + ssNames[i]);
                                }
                            }

                            if (kind == "n64")
                            {
                                /* N64：RetroPad B=A、Y=B、L2=Z、L1=L、R1=R。 */
                                string[] a64 = { Actions.A, Actions.B, Actions.MdZ, Actions.L, Actions.R, Actions.Start };
                                int[] id64 = { 0, 1, 12, 10, 11, 3 };
                                string[] n64n = { "A", "B", "Z", "L", "R", "Start" };
                                for (int i = 0; i < a64.Length; i++) tap(a64[i], 0, id64[i], "N64 1P " + n64n[i]);
                            }

                            if (kind == "gc")
                            {
                                /* NGC：RetroPad A=A、B=B、X=X、Y=Y、R1=Z、L2=L、R2=R。 */
                                string[] agc = { Actions.A, Actions.B, Actions.X, Actions.Y, Actions.MdZ,
                                    Actions.L, Actions.R, Actions.Start };
                                int[] idgc = { 8, 0, 9, 1, 11, 12, 13, 3 };
                                string[] gcn = { "A", "B", "X", "Y", "Z", "L", "R", "Start" };
                                for (int i = 0; i < agc.Length; i++) tap(agc[i], 0, idgc[i], "NGC 1P " + gcn[i]);
                                /* 4 口：端口 2/3 直接写核心，验证 LibretroCore 的 port2/3 通路。 */
                                core.SetButton(2, 8, true);
                                Check(core.GetButton(2, 8), "NGC 3P A → port2");
                                core.SetButton(2, 8, false);
                                Check(!core.GetButton(2, 8), "NGC 3P A 松开");
                                core.SetButton(3, 0, true);
                                Check(core.GetButton(3, 0), "NGC 4P B → port3");
                                core.SetButton(3, 0, false);
                                core.SetAnalog(2, 12345, -6789, 0, 0);
                                Check(core.GetButton(2, 8) == false, "NGC 3P 摇杆写入不影响按键");
                            }

                            if (kind == "fc")
                            {
                                Check(k2 != null && k2.Get(Actions.Start) == Keys.None, "Famicom 2P 没有 Start");
                                Check(k2 != null && k2.Get(Actions.Select) == Keys.None, "Famicom 2P 没有 Select");
                            }
                        }
                        catch (Exception ex)
                        {
                            Log.AppendLine("[EX] " + ex.GetType().Name + ": " + ex.Message);
                            _fail++;
                        }
                        Finish(mf);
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

        private static int IdFor(string kind, string action)
        {
            if (kind == "fc") return Actions.LibretroIdFor("nes", action);
            if (kind == "sfc") return Actions.LibretroIdFor("snes", action);
            if (kind == "pce") return Actions.LibretroIdFor("pce", action);
            if (kind == "ps") return Actions.LibretroIdFor("ps", action);
            if (kind == "ss") return Actions.LibretroIdFor("ss", action);
            if (kind == "n64") return Actions.LibretroIdFor("n64", action);
            if (kind == "gc") return Actions.LibretroIdFor("gc", action);
            if (kind == "sms") return Actions.LibretroIdFor("sms", action);
            if (kind == "gg") return Actions.LibretroIdFor("gg", action);
            if (kind == "ngp") return Actions.LibretroIdFor("ngp", action);
            return Actions.LibretroIdFor("md", action);
        }

        private static void Finish(MainForm mf)
        {
            Log.AppendLine(_fail == 0 ? "RESULT: PASS" : ("RESULT: FAIL (" + _fail + ")"));
            Console.Write(Log.ToString());
            mf.Close();
        }
    }
}
