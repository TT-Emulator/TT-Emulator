using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 静默 UI 冒烟（不置顶/不抢焦点：窗口透明、ShowInTaskbar=false、放离屏）：
    /// 真实 MainForm 用 ToggleNdsDualLink 起 P2 harness 子进程（同样离屏），验证
    /// NDS 异步 worker 在真实 RunLoop 中启动、运行、关闭/重载/关窗时不崩。
    /// 不验证按键走完整对局（由 NdsAsyncProbe 负责）。
    /// </summary>
    internal static class NdsAsyncUiSmoke
    {
        private static readonly BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
        private static MainForm _form;
        private static string _report;

        private static void Log(string s)
        {
            string line = DateTime.Now.ToString("HH:mm:ss.fff") + " " + s;
            Console.WriteLine(line);
            try { File.AppendAllText(_report, line + "\r\n", System.Text.Encoding.UTF8); } catch { }
        }

        private static void Hide(Form f)
        {
            f.Opacity = 0;
            f.ShowInTaskbar = false;
            f.StartPosition = FormStartPosition.Manual;
            f.Location = new Point(-32000, -32000);
        }

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            _report = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "nds-async-ui-smoke.txt");
            try { File.WriteAllText(_report, "start " + DateTime.Now.ToString("HH:mm:ss") + "\r\n", System.Text.Encoding.UTF8); } catch { }

            int role = 0, port = 0;
            uint token = 0;
            string rom = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--nds-link" && i + 1 < args.Length) int.TryParse(args[++i], out role);
                else if (args[i] == "--nds-link-port" && i + 1 < args.Length) int.TryParse(args[++i], out port);
                else if (args[i] == "--nds-link-token" && i + 1 < args.Length) uint.TryParse(args[++i], System.Globalization.NumberStyles.HexNumber, null, out token);
                else if (rom == null && !args[i].StartsWith("--")) rom = args[i];
            }

            if (role == 2 && rom != null)
            {
                MainForm child = new MainForm(rom, null, false, null, null, 0, true, role, port, token, null);
                Hide(child);
                child.Shown += delegate
                {
                    Timer t = new Timer();
                    t.Interval = 28000;
                    t.Tick += delegate { t.Stop(); try { child.Close(); } catch { } };
                    t.Start();
                };
                Application.Run(child);
                return;
            }

            rom = rom ?? Path.Combine("TestRoms", "NDS", "024.马里赛车DS(简)(汉)(廖小强).nds");
            string work = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "rom-test");
            Directory.CreateDirectory(work);
            string copy = Path.Combine(work, "NdsAsyncUiSmoke.nds");
            File.Copy(rom, copy, true);

            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { Log("UNHANDLED " + e.ExceptionObject); };
            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e) { Log("THREAD_EXCEPTION " + e.Exception); };

            Type tmain = typeof(MainForm);
            _form = new MainForm(copy, null, false, null, null, 0, true);
            Hide(_form);
            _form.Shown += delegate
            {
                Timer t = new Timer();
                t.Interval = 5000;
                t.Tick += delegate
                {
                    t.Stop();
                    try
                    {
                        Log("calling ToggleNdsDualLink (parent)");
                        tmain.GetMethod("ToggleNdsDualLink", Flags).Invoke(_form, null);
                        Log("toggle returned");
                    }
                    catch (Exception ex) { Log("toggle EXCEPTION " + ex); }
                    Timer chk = new Timer();
                    chk.Interval = 12000;
                    chk.Tick += delegate
                    {
                        chk.Stop();
                        try
                        {
                            LibretroCore core = (LibretroCore)tmain.GetField("_core", Flags).GetValue(_form);
                            int ndsRole = (int)tmain.GetField("_ndsLinkRole", Flags).GetValue(_form);
                            Log("linked: role=" + ndsRole + " core=" + (core == null ? "null" : core.CoreName + " " + core.CoreVersion) +
                                " netpacket=" + (core != null && core.NetpacketActive) +
                                " async=" + (core != null && core.NetpacketAsyncActive) +
                                " lead=" + (core == null ? 0 : core.NetpacketAsyncLead) +
                                " completed=" + (core == null ? 0 : core.NetpacketAsyncCompleted) +
                                " presented=" + (core == null ? 0 : core.NetpacketAsyncPresented) +
                                " under=" + (core == null ? 0 : core.NetpacketAsyncUnderflows) +
                                " sent=" + (core == null ? 0 : core.NetpacketSent) +
                                " recv=" + (core == null ? 0 : core.NetpacketReceived));
                            Log("calling ToggleNdsDualLink again (stop + reload)");
                            tmain.GetMethod("ToggleNdsDualLink", Flags).Invoke(_form, null);
                        }
                        catch (Exception ex) { Log("second toggle EXCEPTION " + ex); }
                        Timer fin = new Timer();
                        fin.Interval = 7000;
                        fin.Tick += delegate
                        {
                            fin.Stop();
                            try
                            {
                                LibretroCore core2 = (LibretroCore)tmain.GetField("_core", Flags).GetValue(_form);
                                Log("after stop/reload: role=" + tmain.GetField("_ndsLinkRole", Flags).GetValue(_form) +
                                    " hasGame=" + (core2 != null && core2.HasGame) +
                                    " netpacket=" + (core2 != null && core2.NetpacketActive) +
                                    " async=" + (core2 != null && core2.NetpacketAsyncActive) +
                                    " core=" + (core2 == null ? "null" : core2.CoreName + " " + core2.CoreVersion));
                                Log("closing parent (tests StopNetpacket/Dispose path)");
                                _form.Close();
                            }
                            catch (Exception ex) { Log("finish EXCEPTION " + ex); _form.Close(); }
                        };
                        fin.Start();
                    };
                    chk.Start();
                };
                t.Start();
            };
            Application.Run(_form);
            Log("exited_ok");
            Environment.ExitCode = 0;
        }
    }
}
