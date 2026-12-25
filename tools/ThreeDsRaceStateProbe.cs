using System;
using System.Collections;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 真实赛道状态下的 MainForm 验收：载入 MK7 → 用无音频探针保存的真实赛道 ttrewind 快速 blob
    /// （LibretroCore.UnserializeFast）跳到真实比赛 → 让 MainForm 正常跑 30~60 秒快照/音频。
    /// 用法：ThreeDsRaceStateProbe.exe &lt;rom.cxi&gt; &lt;race-blob.bin&gt; [seconds=40]
    /// 需在独立目录（有自己的 config/saves）运行，避免干扰用户正在玩的存档；本探针会静音。
    /// </summary>
    internal static class ThreeDsRaceStateProbe
    {
        private static readonly BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
        private static object Get(object o, string name) { return o.GetType().GetField(name, Flags).GetValue(o); }
        private static void Call(object o, string name) { o.GetType().GetMethod(name, Flags).Invoke(o, null); }

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string rom = args[0];
            string blobPath = args[1];
            int seconds = args.Length > 2 ? int.Parse(args[2]) : 40;
            byte[] blob = File.ReadAllBytes(blobPath);
            Environment.SetEnvironmentVariable("RETROTOOL_PERF_LOG", "1");
            Environment.SetEnvironmentVariable("RETROTOOL_SNAP_LOG", "1");
            using (MainForm f = new MainForm(rom, null, false))
            {
                f.ShowInTaskbar = false;
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new Point(-4000, -4000);
                f.Show();
                System.Windows.Forms.Timer t1 = new System.Windows.Forms.Timer();
                t1.Interval = 10000;
                string log = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "raceprobe.log");
                Directory.CreateDirectory(Path.GetDirectoryName(log));
                t1.Tick += delegate
                {
                    t1.Stop();
                    try
                    {
                        LibretroCore c = (LibretroCore)Get(f, "_core");
                        Console.WriteLine("title loaded=" + (c != null && c.HasGame) + " fast=" + (c != null && c.SupportsFastState) + " frames=" + (c == null ? 0 : c.FrameCount));
                        if (c == null || !c.HasGame) { f.Close(); return; }
                        c.AudioVolume = 0f;
                        Call(f, "ClearRewindHistory");
                        MethodInfo runOn = typeof(MainForm).GetMethod("RunOnEmuThread", Flags);
                        runOn.Invoke(f, new object[] { (Action)delegate
                        {
                            bool ok = c.UnserializeFast(blob, blob.Length);
                            File.AppendAllText(log, DateTime.Now.ToString("HH:mm:ss.fff") + " loaded race blob ok=" + ok + " size=" + blob.Length + "\r\n");
                        } });
                        Console.WriteLine("race state loaded; frames now=" + c.FrameCount);
                    }
                    catch (Exception ex) { Console.WriteLine("ERR " + ex); f.Close(); return; }
                    System.Windows.Forms.Timer t2 = new System.Windows.Forms.Timer();
                    t2.Interval = seconds * 1000;
                    t2.Tick += delegate
                    {
                        t2.Stop();
                        try
                        {
                            LibretroCore c = (LibretroCore)Get(f, "_core");
                            IList snaps = (IList)Get(f, "_snapshots");
                            long lastLen = -1;
                            if (snaps.Count > 0)
                            {
                                object last = snaps[snaps.Count - 1];
                                FieldInfo lf = last.GetType().GetField("Length");
                                if (lf != null) lastLen = (int)lf.GetValue(last);
                            }
                            string s = "END frames=" + c.FrameCount + " snaps=" + snaps.Count + " lastLen=" + lastLen + " ws=" + Math.Round(System.Diagnostics.Process.GetCurrentProcess().WorkingSet64 / 1048576.0) + " audio=" + c.AudioStats();
                            Console.WriteLine(s);
                            File.AppendAllText(log, s + "\r\n");
                        }
                        catch (Exception ex) { Console.WriteLine("ERR2 " + ex); }
                        f.Close();
                    };
                    t2.Start();
                    System.Windows.Forms.Timer tRew = new System.Windows.Forms.Timer();
                    tRew.Interval = 12000;
                    tRew.Tick += delegate
                    {
                        tRew.Stop();
                        try
                        {
                            long f0 = (long)Get(f, "_frameIndex");
                            Call(f, "StartRewind");
                            for (int i = 0; i < 30; i++) { Application.DoEvents(); Thread.Sleep(15); }
                            Call(f, "StopRewind");
                            Application.DoEvents();
                            long f1 = (long)Get(f, "_frameIndex");
                            f.HandleGameKeyDown(Keys.D);
                            Application.DoEvents();
                            f.HandleGameKeyUp(Keys.D);
                            Thread.Sleep(800);
                            Application.DoEvents();
                            long f2 = (long)Get(f, "_frameIndex");
                            bool paused = (bool)Get(f, "_paused");
                            string r = "REWIND before=" + f0 + " after=" + f1 + " resumed=" + f2 +
                                       " paused=" + paused + " pass=" + (f0 > f1 && f2 > f1 && !paused);
                            Console.WriteLine(r);
                            File.AppendAllText(log, r + "\r\n");
                        }
                        catch (Exception ex) { Console.WriteLine("REWERR " + ex); }
                    };
                    if (args.Length <= 3 || args[3] != "norewind") tRew.Start();
                };
                f.Shown += delegate { t1.Start(); };
                Application.Run(f);
            }
        }
    }
}
