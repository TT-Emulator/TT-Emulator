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
            if (args.Length < 2) { Console.WriteLine("usage: TwoPlayerTest <rom> <fc|sfc|md>"); return; }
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

                            // 1P：默认 A = 键盘 X
                            mf.HandleGameKeyDown(Keys.X);
                            Check(core.GetButton(0, IdFor(kind, "a")), "1P A 到核心 port0 id=" + IdFor(kind, "a"));
                            mf.HandleGameKeyUp(Keys.X);
                            Check(!core.GetButton(0, IdFor(kind, "a")), "1P A 松开");

                            // 2P：默认 A = 数字键 1
                            mf.HandleGameKeyDown(Keys.D1);
                            Check(core.GetButton(1, IdFor(kind, "a")), "2P A 到核心 port1 id=" + IdFor(kind, "a"));
                            mf.HandleGameKeyUp(Keys.D1);
                            Check(!core.GetButton(1, IdFor(kind, "a")), "2P A 松开");

                            // 2P 方向 = 数字键 8
                            mf.HandleGameKeyDown(Keys.D8);
                            Check(core.GetButton(1, 4), "2P 上 到核心 port1 id=4");
                            mf.HandleGameKeyUp(Keys.D8);
                            Check(!core.GetButton(1, 4), "2P 上 松开");

                            mf.HandleGameKeyDown(Keys.D0);
                            Check(core.GetButton(1, 3), "2P Start 到核心 port1 id=3");
                            mf.HandleGameKeyUp(Keys.D0);
                            Check(!core.GetButton(1, 3), "2P Start 松开");

                            if (kind == "md")
                            {
                                mf.HandleGameKeyDown(Keys.Z);
                                Check(core.GetButton(0, 0), "MD 1P B 到核心 id=0");
                                mf.HandleGameKeyUp(Keys.Z);
                                mf.HandleGameKeyDown(Keys.C);
                                Check(core.GetButton(0, 8), "MD 1P C 到核心 id=8");
                                mf.HandleGameKeyUp(Keys.C);
                                mf.HandleGameKeyDown(Keys.V);
                                Check(core.GetButton(0, 10), "MD 1P X 到核心 id=10");
                                mf.HandleGameKeyUp(Keys.V);
                                mf.HandleGameKeyDown(Keys.B);
                                Check(core.GetButton(0, 9), "MD 1P Y 到核心 id=9");
                                mf.HandleGameKeyUp(Keys.B);
                                mf.HandleGameKeyDown(Keys.N);
                                Check(core.GetButton(0, 11), "MD 1P Z 到核心 id=11");
                                mf.HandleGameKeyUp(Keys.N);
                                mf.HandleGameKeyDown(Keys.M);
                                Check(core.GetButton(0, 2), "MD 1P Mode 到核心 id=2");
                                mf.HandleGameKeyUp(Keys.M);
                            }

                            if (kind == "fc")
                            {
                                KeyBindingConfig k2 = (KeyBindingConfig)Field(mf, "_keys2");
                                Check(k2 != null && k2.Get(Actions.Select) == Keys.None, "FC 2P 没有 Select");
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
