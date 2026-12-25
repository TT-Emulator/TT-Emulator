using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 无窗口/无音频的 3DS 真实游戏驱动探针：用 LibretroCore 直接跑 MK7，按帧号注入按键、
    /// 截取 400x480 画面、按需测 ttrewind 快速快照的大小/耗时。用于进入真实赛道后采集
    /// 快照体积与视频内存变化，不占用用户的存档/音频设备。
    /// 用法：ThreeDsDriveProbe.exe &lt;core.dll&gt; &lt;game.cxi&gt; --script "F:op[:arg...];..."
    ///   F tap ID [hold=8]      F shot NAME     F stat     F stop
    /// 例：--script "900:tap:8:6;1500:shot:menu;3600:stat;3610:stop"
    /// </summary>
    internal static class ThreeDsDriveProbe
    {
        private static void Log(string s)
        {
            Console.WriteLine(s);
            try { File.AppendAllText(@"C:\dev\drive.log", DateTime.Now.ToString("HH:mm:ss.fff ") + s + "\r\n"); } catch { }
        }

        private static void Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("usage: ThreeDsDriveProbe <core.dll> <game.cxi> --script \"...\"");
                return;
            }
            string corePath = args[0];
            string rom = args[1];
            string script = "";
            for (int i = 2; i < args.Length - 1; i++)
                if (args[i] == "--script") script = args[i + 1];
            try { File.Delete(@"C:\dev\drive.log"); } catch { }

            // (frame, keyId, down) 按键状态改变；shot/stat/stop 单独队列。
            List<KeyValuePair<int, Action>> events = new List<KeyValuePair<int, Action>>();
            int maxFrame = 600;
            if (!string.IsNullOrEmpty(script))
            {
                foreach (string raw in script.Split(';'))
                {
                    string s = raw.Trim();
                    if (s.Length == 0) continue;
                    string[] p = s.Split(new char[] { ':', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    int f = int.Parse(p[0]);
                    if (f > maxFrame) maxFrame = f;
                    if (p[1] == "tap")
                    {
                        int id = int.Parse(p[2]);
                        int hold = p.Length > 3 ? int.Parse(p[3]) : 8;
                        events.Add(new KeyValuePair<int, Action>(f, delegate { }));
                        events.Add(new KeyValuePair<int, Action>(f + hold, delegate { }));
                        // 特殊标记用 op 文件之外的捕获列表处理：见 keyEvents
                        keyEvents.Add(new KeyEvent { Frame = f, Id = id, Down = true });
                        keyEvents.Add(new KeyEvent { Frame = f + hold, Id = id, Down = false });
                    }
                    else if (p[1] == "shot")
                    {
                        string name = p[2];
                        events.Add(new KeyValuePair<int, Action>(f, delegate { Shot(name); }));
                    }
                    else if (p[1] == "stat")
                    {
                        events.Add(new KeyValuePair<int, Action>(f, delegate { Stat(); }));
                    }
                    else if (p[1] == "save")
                    {
                        string name = p[2];
                        events.Add(new KeyValuePair<int, Action>(f, delegate { SaveSnap(name); }));
                    }
                    else if (p[1] == "stop")
                    {
                        events.Add(new KeyValuePair<int, Action>(f, delegate { stopped = true; }));
                    }
                }
            }
            events.Sort(delegate (KeyValuePair<int, Action> a, KeyValuePair<int, Action> b) { return a.Key.CompareTo(b.Key); });
            keyEvents.Sort(delegate (KeyEvent a, KeyEvent b) { return a.Frame.CompareTo(b.Frame); });

            LibretroCore c = new LibretroCore();
            c.UseAudio = false;
            c.Platform = RetroPlatform.ThreeDS;
            c.SystemDirectory = @"C:\Users\wxj85\Desktop\RetroTool\cores\NINTENDO_3DS\bios";
            c.SaveDirectory = Path.Combine(Path.GetTempPath(), "threeds-drive-probe");
            c.Load(corePath);
            c.Init();
            if (!c.LoadGame(rom)) { Log("game load failed"); return; }
            _core = c;
            Log("loaded core=" + corePath + " rom=" + rom + " fast=" + c.SupportsFastState);

            int ei = 0, ki = 0;
            for (int frame = 0; frame < maxFrame && !stopped; frame++)
            {
                while (ki < keyEvents.Count && keyEvents[ki].Frame == frame)
                {
                    c.SetButton(keyEvents[ki].Id, keyEvents[ki].Down);
                    Log("key id=" + keyEvents[ki].Id + " down=" + keyEvents[ki].Down + " at frame=" + frame);
                    ki++;
                }
                c.Run();
                while (ei < events.Count && events[ei].Key == frame)
                {
                    try { events[ei].Value(); } catch (Exception ex) { Log("event error: " + ex); }
                    ei++;
                }
            }
            Log("done frames=" + c.FrameCount + " stopped=" + stopped);
            c.Dispose();
        }

        private sealed class KeyEvent { public int Frame; public int Id; public bool Down; }
        private static readonly List<KeyEvent> keyEvents = new List<KeyEvent>();
        private static bool stopped;
        private static LibretroCore _core;

        private static void Shot(string name)
        {
            // 延迟初始化由 Main 里捕获？这里通过静态字段在 Main 里赋值。
            if (_core == null) { Log("no core for shot"); return; }
            try
            {
                Bitmap bmp = null;
                lock (_core.FrameLock) { if (_core.FrameBitmap != null) bmp = (Bitmap)_core.FrameBitmap.Clone(); }
                if (bmp == null) { Log("shot " + name + " null frame"); return; }
                string path = Path.Combine(@"C:\dev\driveshots", name + ".png");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                bmp.Save(path, ImageFormat.Png);
                bmp.Dispose();
                Log("shot " + name + " " + path);
            }
            catch (Exception ex) { Log("shot error: " + ex.Message); }
        }

        private static void Stat()
        {
            if (_core == null) return;
            try
            {
                int ms;
                Stopwatch sw = Stopwatch.StartNew();
                byte[] blob = _core.SerializeFast(out ms);
                sw.Stop();
                Log("stat frame=" + _core.FrameCount + " size=" + (blob == null ? -1 : blob.Length) +
                    " internalMs=" + ms + " callMs=" + sw.Elapsed.TotalMilliseconds.ToString("0.0") +
                    " ws=" + Math.Round(Process.GetCurrentProcess().WorkingSet64 / 1048576.0));
            }
            catch (Exception ex) { Log("stat error: " + ex.Message); }
        }

        private static void SaveSnap(string name)
        {
            if (_core == null) return;
            try
            {
                int ms;
                byte[] blob = _core.SerializeFast(out ms);
                if (blob == null) { Log("save " + name + " null"); return; }
                string dir = @"C:\dev\driveblobs";
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, name + ".bin");
                File.WriteAllBytes(path, blob);
                Log("save " + name + " size=" + blob.Length + " internalMs=" + ms + " frame=" + _core.FrameCount);
            }
            catch (Exception ex) { Log("save error: " + ex.Message); }
        }
    }
}
