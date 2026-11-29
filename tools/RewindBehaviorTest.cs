using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class RewindBehaviorTest
    {
        private static BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;

        private static object Get(object o, string name) { return o.GetType().GetField(name, Flags).GetValue(o); }
        private static void Call(object o, string name) { o.GetType().GetMethod(name, Flags).Invoke(o, null); }

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            string rom = "TestRoms\\GBA\\MarioKartAdvance.gba";
            string core = CoreRegistry.CorePath("gba");
            using (MainForm f = new MainForm(rom, core, false))
            {
                f.Show();
                for (int i = 0; i < 40; i++) { Application.DoEvents(); Thread.Sleep(50); }
                long before = (long)Get(f, "_frameIndex");
                Call(f, "StartRewind");
                for (int i = 0; i < 4; i++) { Application.DoEvents(); Thread.Sleep(30); }
                long afterStep = (long)Get(f, "_frameIndex");
                bool pauseAfterRelease;
                Call(f, "StopRewind");
                Application.DoEvents();
                var step = f.GetType().GetMethod("StepRewindPause", Flags);
                long p0 = (long)Get(f, "_frameIndex");
                step.Invoke(f, new object[] { -1 });
                long pBack = (long)Get(f, "_frameIndex");
                step.Invoke(f, new object[] { 1 });
                long pFwd = (long)Get(f, "_frameIndex");
                Console.WriteLine("step pause " + p0 + " back=" + pBack + " fwd=" + pFwd);
                Application.DoEvents();
                pauseAfterRelease = (bool)Get(f, "_rewindPause") && (bool)Get(f, "_paused");
                Console.WriteLine("tap before=" + before + " after=" + afterStep + " pause=" + pauseAfterRelease);
                f.HandleGameKeyDown(Keys.D);
                Application.DoEvents();
                bool resumed = !(bool)Get(f, "_rewindPause") && !(bool)Get(f, "_paused");
                object keys = Get(f, "_keys");
                Console.WriteLine("keys=" + (keys == null ? "null" : keys.GetType().FullName));
                bool[] live = (bool[])Get(f, "_liveButtons");
                bool rightDown = false;
                foreach (bool b in live) if (b) { rightDown = true; break; }
                Console.WriteLine("resume=" + resumed + " keyInjected=" + rightDown);
                f.HandleGameKeyUp(Keys.D);

                long start = (long)Get(f, "_frameIndex");
                Call(f, "StartRewind");
                for (int i = 0; i < 10; i++) { Application.DoEvents(); Thread.Sleep(30); }
                Call(f, "StopRewind");
                Application.DoEvents();
                long rewindFrame = (long)Get(f, "_frameIndex");
                f.HandleGameKeyDown(Keys.Escape);
                Application.DoEvents();
                long cancelFrame = (long)Get(f, "_frameIndex");
                Console.WriteLine("cancel start=" + start + " rewind=" + rewindFrame + " cancel=" + cancelFrame + " pause=" + (bool)Get(f, "_rewindPause"));
                f.Close();
            }
        }
    }
}
