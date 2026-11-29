using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// SS（世嘉土星）存档/倒带验收：真实 MainForm 载入游戏后，
    /// ① 存即时存档到槽位 2 → 读回；② 跑几秒后检查倒带快照（PS/SS 都是 1 秒一个、后台压缩）。
    /// 用法：SsStateTest.exe &lt;rom.cue&gt; [core.dll]
    /// </summary>
    internal static class SsStateTest
    {
        private static MainForm _form;
        private static LibretroCore _core;
        private static int _fails;

        private static object Call(string name, params object[] args)
        {
            MethodInfo m = typeof(MainForm).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance);
            if (m == null) throw new MissingMethodException(name);
            return m.Invoke(_form, args);
        }

        private static void Check(bool ok, string msg)
        {
            Console.WriteLine((ok ? "[ok]   " : "[FAIL] ") + msg);
            if (!ok) _fails++;
        }

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.WriteLine("usage: SsStateTest <rom.cue> [core.dll]");
                return;
            }
            string rom = args[0];
            string core = args.Length > 1 ? args[1] : null;
            Application.EnableVisualStyles();
            try
            {
                _form = new MainForm(rom, core, false, null, null, 0, true);
                _core = (LibretroCore)typeof(MainForm).GetField("_core", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(_form);
                _form.Shown += delegate
                {
                    Timer t = new Timer();
                    t.Interval = 12000;
                    t.Tick += delegate
                    {
                        t.Stop();
                        try { RunTest(); }
                        catch (Exception ex) { Console.WriteLine("[FAIL] 异常：" + ex); _fails++; }
                        Console.WriteLine("checks=" + (_fails == 0 ? "PASS" : "FAIL") + " fails=" + _fails);
                        _form.Close();
                    };
                    t.Start();
                };
                Application.Run(_form);
            }
            catch (Exception ex)
            {
                Console.WriteLine("[error] " + ex);
                Environment.ExitCode = 1;
            }
        }

        private static void RunTest()
        {
            Check(_core != null && _core.HasGame, "游戏已载入（HasGame）");
            string plate = Platforms.Name((RetroPlatform)typeof(MainForm).GetField("_platform", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(_form));
            Check(plate == "SS", "平台 = " + plate);
            Check(Platforms.SupportsRewind(RetroPlatform.SS), "SS 允许倒带");

            /* 即时存档：SaveState(2) / LoadState(2) */
            Call("SaveState", 2);
            string stateDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "saves", "State");
            bool saved = Directory.Exists(stateDir) &&
                Directory.GetFiles(stateDir, "*", SearchOption.AllDirectories).Length > 0;
            Check(saved, "saves\\State 下产生了状态文件");
            Call("LoadState", 2);
            Check(_core.HasGame, "读档后核心仍在运行");

            /* 倒带快照：SS 走 60 帧一个 + 后台压缩 */
            System.Threading.Thread.Sleep(2500);
            IList snaps = (IList)typeof(MainForm).GetField("_snapshots", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(_form);
            Console.WriteLine("[info] snapshots=" + (snaps == null ? -1 : snaps.Count));
            Check(snaps != null && snaps.Count > 0, "12 秒内至少产生 1 个倒带快照");

            byte[] st = _core.Serialize();
            Console.WriteLine("[info] state size=" + (st == null ? -1 : st.Length));
            Check(st != null && st.Length > 1000000, "状态大小 > 1 MB（Saturn 约 6.3 MB）");
            Console.WriteLine("[info] save ram=" + _core.GetSaveRamSize());
            Check(_core.GetSaveRamSize() == 32768, "后备内存 32 KB");
        }
    }
}
