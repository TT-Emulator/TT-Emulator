using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// DC 倒带回归：Flycast 状态 36 MB，快照走“渲染线程序列化 + 后台 Deflate”，
    /// 这里验证快照真的能做出来、能回退、能取消，且回退后继续跑不崩。
    /// 用法：DcRewindTest &lt;game.cue&gt; [seconds]
    /// </summary>
    internal static class DcRewindTest
    {
        private static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;

        private static object Get(object o, string name)
        {
            return o.GetType().GetField(name, Flags).GetValue(o);
        }

        private static object Call(object o, string name, params object[] args)
        {
            return o.GetType().GetMethod(name, Flags).Invoke(o, args);
        }

        [STAThread]
        private static void Main(string[] args)
        {
            string rom = args.Length > 0 ? args[0] : @"TestRoms\DC\Biohazard - Code - Veronica - Kanzenban (Japan) (Disc 1)\Biohazard - Code - Veronica - Kanzenban (Japan) (Disc 1).cue";
            int secs = args.Length > 1 ? int.Parse(args[1]) : 16;
            Application.EnableVisualStyles();
            using (MainForm f = new MainForm(rom, null, false))
            {
                f.Show();
                DateTime until = DateTime.Now.AddSeconds(secs);
                while (DateTime.Now < until) { Application.DoEvents(); Thread.Sleep(10); }

                int snaps = ((System.Collections.ICollection)Get(f, "_snapshots")).Count;
                long before = (long)Get(f, "_frameIndex");
                Console.WriteLine("before frame=" + before + " snaps=" + snaps);

                Call(f, "StartRewind");
                for (int i = 0; i < 40; i++) { Application.DoEvents(); Thread.Sleep(20); }
                Call(f, "StopRewind");
                Application.DoEvents();
                long after = (long)Get(f, "_frameIndex");
                bool paused = (bool)Get(f, "_rewindPause") && (bool)Get(f, "_paused");
                Console.WriteLine("after frame=" + after + " delta=" + (after - before) + " pause=" + paused);

                long p0 = (long)Get(f, "_frameIndex");
                Call(f, "StepRewindPause", -1);
                long pBack = (long)Get(f, "_frameIndex");
                Call(f, "StepRewindPause", 1);
                long pFwd = (long)Get(f, "_frameIndex");
                Console.WriteLine("step " + p0 + " back=" + pBack + " fwd=" + pFwd);

                Call(f, "CancelRewind");
                Application.DoEvents();
                long cancel = (long)Get(f, "_frameIndex");
                bool stillPaused = (bool)Get(f, "_rewindPause");
                Console.WriteLine("cancel frame=" + cancel + " rewindPause=" + stillPaused);

                // 回退后继续跑 3 秒，确认核心没有因为 36MB 状态恢复而崩溃/卡死
                DateTime until2 = DateTime.Now.AddSeconds(3);
                long f0 = (long)Get(f, "_frameIndex");
                while (DateTime.Now < until2) { Application.DoEvents(); Thread.Sleep(10); }
                long f1 = (long)Get(f, "_frameIndex");
                Console.WriteLine("resume frames=" + (f1 - f0) + " in 3s");

                bool pass = snaps > 0 && after < before && paused && pBack < p0 && pFwd >= pBack && f1 > f0;
                Console.WriteLine("RESULT: " + (pass ? "PASS" : "FAIL"));
                f.Close();
            }
        }
    }
}
