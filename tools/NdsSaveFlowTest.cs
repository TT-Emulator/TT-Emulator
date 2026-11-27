using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// NDS 存档落盘流程测试：真实 MainForm + 真实渲染线程。
    /// 1) 载入 NDS ROM，跑 1.5 秒真实帧；
    /// 2) 存即时存档 → 回到游戏 0.5 秒；
    /// 3) 读即时存档（melonDS 在存档载入时会 RequestFlush，随后 2 秒后由 retro_run 写盘）；
    /// 4) 继续跑 6 秒真实帧；
    /// 5) 检查 saves\Native\NDS\&lt;rom&gt;\&lt;rom&gt;.sav 是否出现，并报告核心 stderr 里的 SRAM 行。
    /// 用法：NdsSaveFlowTest.exe &lt;rom&gt; [core] [--wait ms]
    /// </summary>
    internal static class NdsSaveFlowTest
    {
        private static string _report;
        private static MainForm _form;
        private static string _rom;
        private static string _saveDir;
        private static int _waitMs = 6000;
        private static string _name = "NdsSaveFlow";
        private static bool _noState;

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args.Length < 1)
            {
                Console.WriteLine("usage: NdsSaveFlowTest <rom> [core] [--wait ms]");
                return;
            }

            string src = args[0];
            string core = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : null;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--wait") int.TryParse(args[i + 1], out _waitMs);
                if (args[i] == "--name") _name = args[i + 1];
                if (args[i] == "--nostate") _noState = true;
            }

            string work = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "rom-test");
            Directory.CreateDirectory(work);
            _rom = Path.Combine(work, _name + Path.GetExtension(src));
            File.Copy(src, _rom, true);

            _saveDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "saves", "Native", "NDS", _name);
            if (Directory.Exists(_saveDir))
            {
                foreach (string f in Directory.GetFiles(_saveDir)) File.Delete(f);
            }

            _report += "[info] rom=" + Path.GetFileName(_rom) + "\r\n";
            _report += "[info] saveDir=" + _saveDir + "\r\n";

            try
            {
                _form = new MainForm(_rom, core, false, null, null, 0, true);
                _form.Shown += delegate
                {
                    Timer t = new Timer();
                    t.Interval = 1500;
                    t.Tick += delegate
                    {
                        t.Stop();
                        try
                        {
                            RunFlow();
                        }
                        catch (Exception ex)
                        {
                            _report += "[error] " + ex + "\r\n";
                        }
                        finally
                        {
                            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "nds-save-flow-report.txt"), _report);
                            Console.Write(_report);
                            _form.Close();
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

        private static void RunFlow()
        {
            Type t = typeof(MainForm);
            BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;

            MethodInfo save = t.GetMethod("SaveState", flags, null, new Type[] { typeof(int) }, null);
            MethodInfo load = t.GetMethod("LoadState", flags, null, new Type[] { typeof(int) }, null);

            string before = ListSaves();
            _report += "[step] before=" + before + "\r\n";

            if (_noState)
            {
                _report += "[step] no state ops, just run " + _waitMs + " ms\r\n";
                System.Threading.Thread.Sleep(_waitMs);
                string plain = ListSaves();
                _report += (plain == "none" ? "[FAIL] " : "[ok]   ") + "NDS .sav written by plain play: " + plain + "\r\n";
                return;
            }

            save.Invoke(_form, new object[] { 1 });
            _report += "[step] saved state 1\r\n";

            System.Threading.Thread.Sleep(500);

            load.Invoke(_form, new object[] { 1 });
            _report += "[step] loaded state 1 (melonDS RequestFlush)\r\n";

            // 让渲染线程继续跑真实帧：melonDS 的 SRAM 落盘要求“请求后 >2 秒”
            System.Threading.Thread.Sleep(_waitMs);

            string after = ListSaves();
            _report += "[step] after=" + after + "\r\n";
            _report += (after == "none" ? "[FAIL] " : "[ok]   ") + "NDS .sav written after state load: " + after + "\r\n";
        }

        private static string ListSaves()
        {
            if (!Directory.Exists(_saveDir)) return "none";
            string[] files = Directory.GetFiles(_saveDir);
            if (files.Length == 0) return "none";
            StringBuilder sb = new StringBuilder();
            foreach (string f in files)
            {
                sb.Append(Path.GetFileName(f)).Append("(").Append(new FileInfo(f).Length).Append(") ");
            }
            return sb.ToString().Trim();
        }
    }
}
