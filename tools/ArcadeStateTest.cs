using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 街机即时存档验收（2026-12-13）：用真实 MainForm + 真实核心验证
    ///   1) FBNeo 状态大小 &gt; 0、能 serialize；
    ///   2) 跑一段帧后状态确实变化；
    ///   3) unserialize 回到存档点，再 serialize 的字节与存档一致（字节级 roundtrip）；
    ///   4) Ctrl+F5 的槽位链路（SaveState/LoadState）在街机平台可用。
    /// 不依赖窗口焦点；smoke 模式抑制弹窗；30 秒看门狗防挂死。
    /// 用法：ArcadeStateTest.exe &lt;rom.zip&gt;
    /// </summary>
    internal static class ArcadeStateTest
    {
        private static int _checks;
        private static int _fails;
        private static readonly StringBuilder Report = new StringBuilder();

        private static void Check(bool ok, string name)
        {
            _checks++;
            if (!ok) _fails++;
            string line = (ok ? "[ok]   " : "[FAIL] ") + name;
            Report.AppendLine(line);
            Console.WriteLine(line);
        }

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length < 1)
            {
                Console.WriteLine("usage: ArcadeStateTest <rom.zip>");
                return;
            }
            Console.WriteLine("start rom=" + args[0]);
            /* 看门狗：内部有模态框/卡死时强制退出，避免自动化永远挂着。 */
            System.Threading.Timer watchdog = new System.Threading.Timer(delegate
            {
                Console.WriteLine("[watchdog] timeout");
                Environment.Exit(3);
            }, null, 40000, Timeout.Infinite);

            /* 注意：不能用 smoke=true——MainForm 自己有一个 2.5 s 的 smoke 定时器会先关窗。 */
            MainForm form = new MainForm(args[0], null, false, null, null, 0, true);
            form.Shown += delegate
            {
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                t.Interval = 2500;
                t.Tick += delegate
                {
                    t.Stop();
                    try
                    {
                        RunChecks(form);
                    }
                    catch (Exception ex)
                    {
                        Check(false, "exception: " + ex.Message);
                    }
                    finally
                    {
                        try
                        {
                            System.IO.File.WriteAllText(
                                System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "arcade-state-report.txt"),
                                Report.ToString(), Encoding.UTF8);
                        }
                        catch { }
                        Console.WriteLine("checks=" + _checks + " fails=" + _fails);
                        Environment.ExitCode = _fails == 0 ? 0 : 1;
                        form.Close();
                    }
                };
                t.Start();
            };
            Application.Run(form);
            Console.WriteLine("after Run exitCode=" + Environment.ExitCode);
        }

        private static void RunChecks(MainForm form)
        {
            Type type = typeof(MainForm);
            BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            LibretroCore core = (LibretroCore)type.GetField("_core", flags).GetValue(form);
            Check(core != null && core.HasGame, "街机游戏已载入（core.HasGame）");

            object store = type.GetField("_stateFile", flags).GetValue(form);
            Check(store is StateSlotFile, "即时存档容器已创建（StateSlotFile）");
            Check(core != null && core.SerializeSize > 0, "FBNeo 报告状态大小 > 0（" + (core == null ? -1 : core.SerializeSize) + " B）");

            MethodInfo ser = type.GetMethod("SerializeForState", flags);
            MethodInfo unser = type.GetMethod("UnserializeForState", flags);
            byte[] s1 = (byte[])ser.Invoke(form, null);
            Check(s1 != null && s1.Length > 0, "serialize 返回非空状态（" + (s1 == null ? 0 : s1.Length) + " B）");

            /* 让画面跑约 0.8 秒（UI 线程泵消息，帧循环才会走）。 */
            DateTime until = DateTime.UtcNow.AddMilliseconds(800);
            while (DateTime.UtcNow < until)
            {
                Application.DoEvents();
                Thread.Sleep(5);
            }
            byte[] s2 = (byte[])ser.Invoke(form, null);
            Check(s2 != null && !BytesEqual(s1, s2), "跑帧后状态发生变化（不是静态快照）");

            bool ok = (bool)unser.Invoke(form, new object[] { s1 });
            Check(ok, "unserialize 成功");
            byte[] s3 = (byte[])ser.Invoke(form, null);
            Check(s3 != null && BytesEqual(s1, s3), "读档后再 serialize 与存档字节一致（roundtrip）");

            /* 槽位链路（Ctrl+F5 = SaveState(5) / Shift+F5 = LoadState(5)） */
            MethodInfo save = type.GetMethod("SaveState", flags, null, new Type[] { typeof(int) }, null);
            MethodInfo load = type.GetMethod("LoadState", flags, null, new Type[] { typeof(int) }, null);
            save.Invoke(form, new object[] { 5 });
            StateSlotFile sf = (StateSlotFile)type.GetField("_stateFile", flags).GetValue(form);
            Check(sf.HasSlot(5), "SaveState(5) 写入槽位 5");
            Check(sf.GetThumbnail(5) != null && sf.GetThumbnail(5).Length > 0, "槽位 5 有缩略图");
            load.Invoke(form, new object[] { 5 });
            Check((int)type.GetField("_slot", flags).GetValue(form) == 5, "LoadState(5) 切到槽位 5");
            byte[] s4 = (byte[])ser.Invoke(form, null);
            Check(s4 != null && BytesEqual(s3, s4), "读槽位 5 后状态与保存时一致");

            /* 清掉测试写出的 .rhs（只删我们刚建的槽位文件） */
            try
            {
                string path = sf.FilePath;
                if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
            }
            catch { }
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null) return false;
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
