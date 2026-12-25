using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 通用机种倒带/即时存档验收（默认给 WonderSwan 用，也可传别的 ROM）：
    ///   WsAcceptance.exe &lt;rom&gt; &lt;core.dll&gt; [waitSeconds]
    /// 检查：快照数 &gt; 0、按倒带后帧号回退、松手进暂停、暂停内前后步进、按键恢复、
    ///       第二次倒带按 ESC 回到起点。
    /// </summary>
    internal static class WsAcceptance
    {
        private static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;

        private static object Get(object o, string name) { return o.GetType().GetField(name, Flags).GetValue(o); }
        private static void Call(object o, string name) { o.GetType().GetMethod(name, Flags).Invoke(o, null); }

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("usage: WsAcceptance <rom> <core.dll> [waitSeconds]");
                return 2;
            }
            string rom = args[0];
            string core = args[1];
            int waitSec = args.Length > 2 ? int.Parse(args[2]) : 3;
            int fails = 0;
            Action<bool, string> check = delegate (bool ok, string what)
            {
                Console.WriteLine((ok ? "[ok]   " : "[FAIL] ") + what);
                if (!ok) fails++;
            };

            using (MainForm f = new MainForm(rom, core, false))
            {
                f.Show();
                for (int i = 0; i < waitSec * 20; i++) { Application.DoEvents(); Thread.Sleep(50); }
                long start = (long)Get(f, "_frameIndex");
                int snaps = ((System.Collections.ICollection)Get(f, "_snapshots")).Count;
                check(start > 100, "启动后帧数=" + start);
                check(snaps > 0, "倒带快照数=" + snaps);

                Call(f, "StartRewind");
                for (int i = 0; i < 8; i++) { Application.DoEvents(); Thread.Sleep(30); }
                long rewound = (long)Get(f, "_frameIndex");
                check(rewound < start, "倒带 240ms：帧号 " + start + " -> " + rewound);

                Call(f, "StopRewind");
                Application.DoEvents();
                bool pause = (bool)Get(f, "_rewindPause") && (bool)Get(f, "_paused");
                check(pause, "松手进入倒带暂停");

                MethodInfo step = f.GetType().GetMethod("StepRewindPause", Flags);
                long p0 = (long)Get(f, "_frameIndex");
                step.Invoke(f, new object[] { -1 });
                long pBack = (long)Get(f, "_frameIndex");
                step.Invoke(f, new object[] { 1 });
                long pFwd = (long)Get(f, "_frameIndex");
                check(pBack < p0, "暂停内后退：" + p0 + " -> " + pBack);
                check(pFwd > pBack, "暂停内前进：" + pBack + " -> " + pFwd);

                f.HandleGameKeyDown(Keys.D);
                Application.DoEvents();
                bool resumed = !(bool)Get(f, "_rewindPause") && !(bool)Get(f, "_paused");
                check(resumed, "任意键恢复游戏");
                f.HandleGameKeyUp(Keys.D);

                long start2 = (long)Get(f, "_frameIndex");
                Call(f, "StartRewind");
                for (int i = 0; i < 12; i++) { Application.DoEvents(); Thread.Sleep(30); }
                Call(f, "StopRewind");
                Application.DoEvents();
                long rewind2 = (long)Get(f, "_frameIndex");
                f.HandleGameKeyDown(Keys.Escape);
                Application.DoEvents();
                long cancel = (long)Get(f, "_frameIndex");
                check(cancel <= start2 + 2 && cancel >= start2 - 2,
                    "ESC 取消回到起点：" + start2 + " -> " + rewind2 + " -> " + cancel);

                f.Close();
            }

            Console.WriteLine(fails == 0 ? "RESULT: PASS" : ("RESULT: FAIL (" + fails + ")"));
            return fails == 0 ? 0 : 1;
        }
    }
}
