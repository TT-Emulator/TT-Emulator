using System;
using System.Collections;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 3DS 蹇€熷€掑甫楠屾敹锛氱湡瀹?MainForm 杞藉叆椹溅 7锛岀瓑蹇収绉疮鍚庢寜浣忓€掑甫閿紡璋冪敤
    /// StartRewind/StopRewind锛屾鏌ュ抚鍙峰洖閫€銆佹殏鍋?鎭㈠涓庣户缁帹杩涖€?    /// 鐢ㄦ硶锛歍hreeDsRewindProbe.exe [rom.cxi] [core.dll]
    /// </summary>
    internal static class ThreeDsRewindProbe
    {
        private static readonly BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
        private static object Get(object o, string name) { return o.GetType().GetField(name, Flags).GetValue(o); }
        private static void Call(object o, string name) { o.GetType().GetMethod(name, Flags).Invoke(o, null); }

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string rom = args.Length > 0 ? args[0] : @"C:\Users\wxj85\Desktop\RetroTool\TestRoms\3DS\MarioKart7.cxi";
            string core = args.Length > 1 ? args[1] : null;
            int waitMs = args.Length > 2 ? int.Parse(args[2]) : 12000;
            Environment.SetEnvironmentVariable("RETROTOOL_PERF_LOG", "1");
            using (MainForm f = new MainForm(rom, core, false))
            {
                f.Show();
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                t.Interval = waitMs;
                t.Tick += delegate
                {
                    t.Stop();
                    try
                    {
                        LibretroCore c = (LibretroCore)Get(f, "_core");
                        bool loaded = c != null && c.HasGame;
                        bool fast = c != null && c.SupportsFastState;
                        Console.WriteLine("loaded=" + loaded + " fastState=" + fast);
                        if (!loaded) { f.Close(); return; }
                        long f0 = (long)Get(f, "_frameIndex");
                        IList snaps = (IList)Get(f, "_snapshots");
                        int snapCount = snaps.Count;
                        Console.WriteLine("before frame=" + f0 + " snaps=" + snapCount + " paused=" + Get(f, "_paused"));
                        Call(f, "StartRewind");
                        for (int i = 0; i < 30; i++) { Application.DoEvents(); Thread.Sleep(15); }
                        Call(f, "StopRewind");
                        Application.DoEvents();
                        long f1 = (long)Get(f, "_frameIndex");
                        bool rp = (bool)Get(f, "_rewindPause");
                        Console.WriteLine("afterRewind frame=" + f1 + " pause=" + rp + " rewound=" + (f1 < f0));
                        f.HandleGameKeyDown(Keys.D);
                        Application.DoEvents();
                        f.HandleGameKeyUp(Keys.D);
                        Thread.Sleep(700);
                        Application.DoEvents();
                        long f2 = (long)Get(f, "_frameIndex");
                        bool paused = (bool)Get(f, "_paused");
                        Console.WriteLine("resumed frame=" + f2 + " paused=" + paused + " advanced=" + (f2 > f1));
                        bool pass = fast && snapCount > 0 && f1 < f0 && rp && !paused && f2 > f1;
                        Console.WriteLine("RESULT " + (pass ? "PASS" : "FAIL"));
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine("ERR " + ex);
                    }
                    f.Close();
                };
                f.Shown += delegate { t.Start(); };
                Application.Run(f);
            }
        }
    }
}
