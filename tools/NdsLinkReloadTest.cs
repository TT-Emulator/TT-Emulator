using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 回归（2026-12-20）：模拟“菜单 NDS 联机（本机双开）”里 1P 的动作——
    /// 单机载入 NDS ROM 后把角色设为 P1 并调用 ReloadRom（等价于 ToggleNdsDualLink 的后半段，但不另起 2P）。
    /// 旧代码复用同一个 LibretroCore 实例，melonDS DS 第二次 retro_load_game 会 0xC0000005 崩掉；
    /// 修复后 NDS 每次 Reload 都新建实例，P1 应正常重载并启动 netpacket（NetpacketActive=true）。
    /// 用法：NdsLinkReloadTest.exe [rom] [port] [tokenHex]
    /// </summary>
    internal static class NdsLinkReloadTest
    {
        private static readonly BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
        private static Type _t;
        private static MainForm _form;
        private static string _reportPath;

        private static void Log(string s)
        {
            Console.WriteLine(s);
            try { File.AppendAllText(_reportPath, s + "\r\n", System.Text.Encoding.UTF8); } catch { }
        }

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            /* 被 ToggleNdsDualLink 用 --nds-link 2 ... 启动时，本工具充当 P2 子进程（和 RetroTool.exe 的入口一致）。 */
            int childRole = 0, childPort = 0;
            uint childToken = 0;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--nds-link" && i + 1 < args.Length) int.TryParse(args[++i], out childRole);
                else if (args[i] == "--nds-link-port" && i + 1 < args.Length) int.TryParse(args[++i], out childPort);
                else if (args[i] == "--nds-link-token" && i + 1 < args.Length)
                    uint.TryParse(args[++i], System.Globalization.NumberStyles.HexNumber, null, out childToken);
            }
            if (childRole == 2 && args.Length > 0)
            {
                string childRom = args[0];
                Application.Run(new MainForm(childRom, null, false, null, null, 0, true, childRole, childPort, childToken, null));
                return;
            }
            string rom = args.Length > 0 ? args[0] : Path.Combine("TestRoms", "NDS", "Castlevania-DawnOfSorrow.nds");
            string work = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "rom-test");
            Directory.CreateDirectory(work);
            string copy = Path.Combine(work, "NdsLinkReload.nds");
            File.Copy(rom, copy, true);
            _reportPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "nds-link-reload-test-report.txt");
            try { File.WriteAllText(_reportPath, "start " + DateTime.Now.ToString("HH:mm:ss") + "\r\n", System.Text.Encoding.UTF8); } catch { }
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                Log("UNHANDLED " + e.ExceptionObject);
            };
            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e)
            {
                Log("THREAD_EXCEPTION " + e.Exception);
            };
            _t = typeof(MainForm);
            _form = new MainForm(copy, null, false, null, null, 0, true);
            _form.Shown += delegate
            {
                Timer timer = new Timer();
                timer.Interval = 9000;
                timer.Tick += delegate
                {
                    timer.Stop();
                    Run();
                };
                timer.Start();
            };
            Application.Run(_form);
            Log("exited_ok");
            Environment.ExitCode = 0;
        }

        private static void Run()
        {
            try
            {
                LibretroCore before = (LibretroCore)_t.GetField("_core", Flags).GetValue(_form);
                Log("before: core=" + before.CoreName + " " + before.CoreVersion + " hasGame=" + before.HasGame +
                    " netpacketSupported=" + before.NetpacketSupported + " netpacketActive=" + before.NetpacketActive);
                Log("calling ToggleNdsDualLink (真实菜单入口；会启动本工具的 P2 子进程并 ReloadRom P1)");
                _t.GetMethod("ToggleNdsDualLink", Flags).Invoke(_form, null);
                object portObj = _t.GetField("_ndsLinkPort", Flags).GetValue(_form);
                object tokenObj = _t.GetField("_ndsLinkToken", Flags).GetValue(_form);
                Log("after ToggleNdsDualLink: role=" + _t.GetField("_ndsLinkRole", Flags).GetValue(_form) +
                    " port=" + portObj + " token=" + ((uint)tokenObj).ToString("X8"));
                LibretroCore after = (LibretroCore)_t.GetField("_core", Flags).GetValue(_form);
                Log("after ToggleNdsDualLink: newInstance=" + !ReferenceEquals(before, after) +
                    " core=" + (after == null ? "(null)" : after.CoreName + " " + after.CoreVersion) +
                    " hasGame=" + (after != null && after.HasGame) +
                    " netpacketActive=" + (after != null && after.NetpacketActive));
                Timer check = new Timer();
                check.Interval = 15000;
                check.Tick += delegate
                {
                    check.Stop();
                    LibretroCore cur = (LibretroCore)_t.GetField("_core", Flags).GetValue(_form);
                    bool active = cur != null && cur.NetpacketActive;
                    bool newInstance = cur != null && !ReferenceEquals(before, cur);
                    Log("RESULT newInstance=" + newInstance + " hasGame=" + (cur != null && cur.HasGame) +
                        " netpacketActive=" + active + " netpacketSupported=" + (cur != null && cur.NetpacketSupported) +
                        " sent=" + (cur == null ? 0 : cur.NetpacketSent) + " recv=" + (cur == null ? 0 : cur.NetpacketReceived));
                    if (!newInstance || cur == null || !cur.HasGame || !active) Environment.ExitCode = 1;
                    _form.Close();
                };
                check.Start();
            }
            catch (Exception ex)
            {
                Log("EXCEPTION " + ex);
                Environment.ExitCode = 1;
                _form.Close();
            }
        }
    }
}
