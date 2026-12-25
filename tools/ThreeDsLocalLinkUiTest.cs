using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 真实前端 ToggleThreeDsDualLink 端到端（静音、两窗口都在屏幕外）：
    /// 1P MainForm → 启动 2P harness 子进程 → 两个自编译 Azahar 核心各自 StartThreeDsLocalLink →
    /// 检查 1P/2P 都在房间内且倒带被自动关闭；再从 1P 菜单关闭 → 2P 收到停止事件并重载回单机。
    /// 不驱动游戏内菜单（真实 MK7 对局由 ThreeDsLocalLinkProbe 单独验收）。
    /// </summary>
    internal static class ThreeDsLocalLinkUiTest
    {
        private static readonly BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
        private static Type _t;
        private static MainForm _form;
        private static string _report;
        private static int _ticks;
        private static bool _toggled;
        private static bool _stopping;
        private static DateTime _phaseAt;
        private static int _childPid;
        private static int fails;

        private static void Log(string s)
        {
            Console.WriteLine(s);
            try { File.AppendAllText(_report, DateTime.Now.ToString("HH:mm:ss.fff ") + s + "\r\n", Encoding.UTF8); } catch { }
        }

        private static void Check(string name, bool ok)
        {
            Log((ok ? "PASS " : "FAIL ") + name);
            if (!ok) fails++;
        }

        private static LibretroCore Core()
        {
            return (LibretroCore)_t.GetField("_core", Flags).GetValue(_form);
        }
        private static object Field(string name) { return _t.GetField(name, Flags).GetValue(_form); }

        private static void PositionOffscreen(Form f)
        {
            f.ShowInTaskbar = false;
            f.StartPosition = FormStartPosition.Manual;
            f.Location = new Point(-5000, -5000);
        }

        private static int ParseRole(string[] args, out int port, out uint token, out string rom)
        {
            int role = 0; port = 0; token = 0; rom = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--3ds-link" && i + 1 < args.Length) int.TryParse(args[++i], out role);
                else if (args[i] == "--3ds-link-port" && i + 1 < args.Length) int.TryParse(args[++i], out port);
                else if (args[i] == "--3ds-link-token" && i + 1 < args.Length)
                    uint.TryParse(args[++i], System.Globalization.NumberStyles.HexNumber, null, out token);
                else if (rom == null && !args[i].StartsWith("--")) rom = args[i];
            }
            return role;
        }

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            _report = Environment.GetEnvironmentVariable("RETROTOOL_3DS_UI_REPORT");
            if (string.IsNullOrEmpty(_report))
                _report = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "three-ds-link-ui-test.log");
            Directory.CreateDirectory(Path.GetDirectoryName(_report));
            int port; uint token; string rom;
            int role = ParseRole(args, out port, out token, out rom);
            if (role == 2)
            {
                RunChild(rom, port, token);
                return;
            }
            RunParent(rom, args.Length > 0);
        }

        private static void RunChild(string rom, int port, uint token)
        {
            _t = typeof(MainForm);
            _form = new MainForm(rom, null, false, null, null, 0, true, 0, 0, 0, null, 2, port, token);
            PositionOffscreen(_form);
            int me = Process.GetCurrentProcess().Id;
            Timer t = new Timer();
            t.Interval = 1000;
            t.Tick += delegate
            {
                try
                {
                    LibretroCore c = Core();
                    string extra = "hasGame=False";
                    if (c != null)
                    {
                        ulong tx, rx; int lrole, member;
                        c.GetThreeDsLocalLinkStats(out tx, out rx, out lrole, out member);
                        bool rewind = (bool)Field("_rewindEnabled");
                        int linkRole = (int)Field("_threeDsLinkRole");
                        extra = "hasGame=" + c.HasGame + " child_link_role=" + linkRole + " child_link_member=" + member +
                            " child_core_role=" + lrole + " child_rewind_off=" + (!rewind) + " child_uds_tx=" + tx + " child_uds_rx=" + rx;
                    }
                    string line = "child pid=" + me + " " + extra;
                    Log(line);
                }
                catch (Exception ex) { Log("child tick error " + ex.Message); }
            };
            _form.Shown += delegate { t.Start(); };
            _form.FormClosed += delegate { t.Stop(); t.Dispose(); };
            Application.Run(_form);
        }

        private static void RunParent(string rom, bool hasRom)
        {
            if (!hasRom || rom == null)
            {
                Console.WriteLine("usage: ThreeDsLocalLinkUiTest.exe <MarioKart7.cxi>");
                Environment.ExitCode = 2;
                return;
            }
            try { File.WriteAllText(_report, "start " + DateTime.Now.ToString("HH:mm:ss") + "\r\n", Encoding.UTF8); } catch { }
            Environment.SetEnvironmentVariable("RETROTOOL_MUTE", "1");
            Environment.SetEnvironmentVariable("RETROTOOL_DEBUG", "1");
            Environment.SetEnvironmentVariable("RETROTOOL_3DSLINK_LOG", "1");
            _t = typeof(MainForm);
            _form = new MainForm(rom, null, false);
            PositionOffscreen(_form);
            Timer timer = new Timer();
            timer.Interval = 1000;
            timer.Tick += delegate
            {
                _ticks++;
                try { Tick(); }
                catch (Exception ex) { Log("tick error " + ex); Finish(false); }
            };
            _form.Shown += delegate { timer.Start(); };
            _form.FormClosed += delegate { timer.Stop(); timer.Dispose(); };
            Application.Run(_form);
            try
            {
                if (_childPid == 0)
                {
                    string text = File.Exists(_report) ? File.ReadAllText(_report) : "";
                    _childPid = ParseChildPid(text);
                }
                if (_childPid != 0)
                {
                    Process cp = Process.GetProcessById(_childPid);
                    if (!cp.HasExited)
                    {
                        cp.CloseMainWindow();
                        if (!cp.WaitForExit(3000)) cp.Kill();
                    }
                }
            }
            catch { }
            Console.WriteLine("RESULT fails=" + fails);
            Environment.Exit(fails == 0 ? 0 : 1);
        }

        private static void Tick()
        {
            LibretroCore c = Core();
            if (!_toggled)
            {
                if (_ticks < 10 || c == null || !c.HasGame) return;
                Check("initial 3DS core loaded", c.CoreName == "Azahar" && c.HasGame);
                Check("initial core supports local link", c.SupportsLocalLink);
                Dictionary<string, bool> dict = (Dictionary<string, bool>)_t.GetField("_rewindOn", Flags).GetValue(_form);
                dict["3ds"] = true;
                _t.GetMethod("ApplyRewindFor", Flags).Invoke(_form, new object[] { RetroPlatform.ThreeDS });
                Check("initial rewind enabled before link", (bool)Field("_rewindEnabled"));
                _t.GetMethod("ToggleThreeDsDualLink", Flags).Invoke(_form, null);
                _toggled = true;
                _phaseAt = DateTime.UtcNow;
                Check("ToggleThreeDsDualLink set role=P1", (int)Field("_threeDsLinkRole") == 1);
                Log("after toggle: role=" + Field("_threeDsLinkRole") + " port=" + Field("_threeDsLinkPort"));
                return;
            }
            if (!_stopping)
            {
                ulong tx, rx; int lrole = 0, member = 0;
                if (c != null) c.GetThreeDsLocalLinkStats(out tx, out rx, out lrole, out member);
                string all = "";
                try { all = File.ReadAllText(_report); } catch { }
                bool childJoined = all.Contains("child_link_member=3") && all.Contains("child_rewind_off=True");
                if (c != null && c.HasGame && lrole == 1 && member == 4 && childJoined)
                {
                    Check("P1 local-link core stats role=1 member=Moderator", lrole == 1 && member == 4);
                    Check("P1 rewind auto-disabled by link", !(bool)Field("_rewindEnabled"));
                    Dictionary<string, bool> dict = (Dictionary<string, bool>)_t.GetField("_rewindOn", Flags).GetValue(_form);
                    Check("P1 persisted rewind_on_3ds=false", dict["3ds"] == false);
                    Check("P2 child joined room and auto-disabled rewind", childJoined);
                    Log("P1 title=" + _form.Text);
                    Check("title shows 3DS link P1", _form.Text.IndexOf("3DS 联机：P1", StringComparison.OrdinalIgnoreCase) >= 0);
                    Log("links ready; sending ToggleThreeDsDualLink to stop");
                    _stopping = true;
                    _phaseAt = DateTime.UtcNow;
                    _t.GetMethod("ToggleThreeDsDualLink", Flags).Invoke(_form, null);
                    Check("Toggle off set role=0", (int)Field("_threeDsLinkRole") == 0);
                    return;
                }
                if ((DateTime.UtcNow - _phaseAt).TotalSeconds > 40)
                {
                    Log("timeout waiting for link; core=" + (c == null ? "null" : c.CoreName + " hasGame=" + c.HasGame) +
                        " lrole=" + lrole + " member=" + member + " childJoined=" + childJoined);
                    Finish(false);
                }
                return;
            }
            // waiting for P2 to consume stop event and go back to single-player
            string text = "";
            try { text = File.ReadAllText(_report); } catch { }
            bool childStopped = text.Contains("child_link_role=0") && text.Contains("hasGame=True");
            if (c != null && c.HasGame && childStopped && (DateTime.UtcNow - _phaseAt).TotalSeconds >= 3)
            {
                Check("P2 stopped link after P1 toggle off", childStopped);
                Check("P1 reloaded single-player after link off", (int)Field("_threeDsLinkRole") == 0 && c.HasGame);
                Check("rewind stays off after link off", !(bool)Field("_rewindEnabled"));
                _childPid = ParseChildPid(text);
                Finish(true);
                return;
            }
            if ((DateTime.UtcNow - _phaseAt).TotalSeconds > 35)
            {
                Log("timeout waiting for P2 stop; childStopped=" + childStopped);
                Finish(false);
            }
        }

        private static int ParseChildPid(string text)
        {
            int idx = text.IndexOf("child pid=", StringComparison.Ordinal);
            if (idx < 0) return 0;
            idx += "child pid=".Length;
            int end = idx;
            while (end < text.Length && char.IsDigit(text[end])) end++;
            int pid;
            return int.TryParse(text.Substring(idx, end - idx), out pid) ? pid : 0;
        }

        private static void Finish(bool ok)
        {
            try
            {
                if (_form != null && !_form.IsDisposed) _form.Close();
            }
            catch { }
        }
    }
}
