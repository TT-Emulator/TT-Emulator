using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 静音、无窗口的 3DS 本地联机探针：两进程各用真实 LibretroCore 走
    /// Init → StartThreeDsLocalLink → LoadGame(真实 MK7)，按 60fps 节拍注入按键并截帧。
    /// 输出的 three-ds-link.log 行含房间/成员状态与 UDS WiFiPacket 收发计数。
    /// </summary>
    internal static class ThreeDsLocalLinkProbe
    {
        private sealed class KeyEvent { public int Frame; public int Id; public bool Down; }
        private sealed class ActionEvent { public int Frame; public string Name; public string Arg; }
        private static readonly List<KeyEvent> keyEvents = new List<KeyEvent>();
        private static readonly List<ActionEvent> actions = new List<ActionEvent>();
        private static LibretroCore core;
        private static string outDir;
        private static int role;
        private static bool stopped;
        private static StreamWriter textLog;

        private static void Log(string s)
        {
            Console.WriteLine(s);
            try
            {
                File.AppendAllText(Path.Combine(outDir, "r" + role + ".probe.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff ") + s + "\r\n", Encoding.UTF8);
            }
            catch { }
        }

        private static int Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("usage: ThreeDsLocalLinkProbe <core.dll> <rom> --role 1|2 --port N --token HEX --secs N --script ... --out DIR [--save-dir DIR] [--no-load]");
                return 2;
            }
            string corePath = args[0];
            string rom = args[1];
            int port = 48700;
            uint token = 0;
            int secs = 30;
            string script = "";
            string saveDir = null;
            string restoreFile = null;
            bool noLoad = false;
            for (int i = 2; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--role" && i + 1 < args.Length) int.TryParse(args[++i], out role);
                else if (a == "--port" && i + 1 < args.Length) int.TryParse(args[++i], out port);
                else if (a == "--token" && i + 1 < args.Length) uint.TryParse(args[++i], System.Globalization.NumberStyles.HexNumber, null, out token);
                else if (a == "--secs" && i + 1 < args.Length) int.TryParse(args[++i], out secs);
                else if (a == "--script" && i + 1 < args.Length) script = args[++i];
                else if (a == "--out" && i + 1 < args.Length) outDir = args[++i];
                else if (a == "--save-dir" && i + 1 < args.Length) saveDir = args[++i];
                else if (a == "--restore" && i + 1 < args.Length) restoreFile = args[++i];
                else if (a == "--no-load") noLoad = true;
            }
            if (role != 1 && role != 2) { Console.WriteLine("bad role"); return 2; }
            if (string.IsNullOrEmpty(outDir)) outDir = Path.Combine(Path.GetTempPath(), "retrotool-3ds-link-probe");
            Directory.CreateDirectory(outDir);
            if (string.IsNullOrEmpty(saveDir)) saveDir = Path.Combine(outDir, role == 1 ? "save-p1" : "save-p2");
            Directory.CreateDirectory(saveDir);
            int maxFrames = secs * 60;
            ParseScript(script, ref maxFrames);
            keyEvents.Sort(delegate (KeyEvent a, KeyEvent b) { return a.Frame.CompareTo(b.Frame); });
            actions.Sort(delegate (ActionEvent a, ActionEvent b) { return a.Frame.CompareTo(b.Frame); });

            try
            {
                core = new LibretroCore();
                core.UseAudio = false;
                core.Platform = RetroPlatform.ThreeDS;
                string root = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", ".."));
                if (!File.Exists(Path.Combine(root, "cores", "NINTENDO_3DS", "core", "azahar_libretro.dll")))
                    root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..");
                core.SystemDirectory = Path.Combine(root, "cores", "NINTENDO_3DS", "bios");
                core.SaveDirectory = saveDir;
                core.Load(corePath);
                Log("loaded=" + core.CoreName + " " + core.CoreVersion + " supportsLocalLink=" + core.SupportsLocalLink);
                core.Init();
                bool started = core.StartThreeDsLocalLink(role, port, token);
                Log("local_link_start role=P" + role + " port=" + port + " token=" + token.ToString("X8") + " ok=" + started);
                if (!started)
                {
                    core.Dispose();
                    return 3;
                }
                if (noLoad)
                {
                    var sw0 = Stopwatch.StartNew();
                    while (sw0.Elapsed.TotalSeconds < secs)
                    {
                        DumpStats("idle");
                        Thread.Sleep(500);
                    }
                    core.StopThreeDsLocalLink();
                    core.Dispose();
                    return 0;
                }
                if (!core.LoadGame(rom))
                {
                    Log("load_game failed");
                    core.Dispose();
                    return 4;
                }
                Log("game_loaded frame=" + core.FrameCount);
                if (!string.IsNullOrEmpty(restoreFile) && File.Exists(restoreFile))
                {
                    // Fast-state restore needs the guest kernel/services booted; MainForm probes wait
                    // ~10 s. Here a short unpaced warmup is enough to bring MK7 to the first frame.
                    for (int warm = 0; warm < 120; warm++) core.Run();
                    byte[] blob = File.ReadAllBytes(restoreFile);
                    bool restored = core.UnserializeFast(blob);
                    Log("restore file=" + restoreFile + " bytes=" + blob.Length + " ok=" + restored + " frame=" + core.FrameCount);
                    if (!restored) { core.Dispose(); return 5; }
                }

                int ki = 0;
                int ai = 0;
                int nextStat = 0;
                double fps = core.AvInfo.timing.fps;
                if (fps < 1.0) fps = 60.0;
                Stopwatch sw = Stopwatch.StartNew();
                int frame = 0;
                while (frame < maxFrames && !stopped)
                {
                    while (ki < keyEvents.Count && keyEvents[ki].Frame == frame)
                    {
                        core.SetButton(keyEvents[ki].Id, keyEvents[ki].Down);
                        ki++;
                    }
                    double due = frame * 1000.0 / fps;
                    while (sw.Elapsed.TotalMilliseconds < due && !stopped)
                    {
                        int remain = (int)(due - sw.Elapsed.TotalMilliseconds);
                        Thread.Sleep(remain > 2 ? 1 : 0);
                    }
                    core.Run();
                    while (ai < actions.Count && actions[ai].Frame == frame)
                    {
                        try { RunAction(actions[ai]); } catch (Exception ex) { Log("action error " + ex.Message); }
                        ai++;
                    }
                    frame++;
                    if (frame >= nextStat)
                    {
                        DumpStats("run");
                        nextStat = frame + (int)Math.Max(1, Math.Round(fps));
                    }
                }
                Log("done frame=" + frame + " coreFrames=" + core.FrameCount + " stopped=" + stopped);
                DumpStats("done");
            }
            catch (Exception ex)
            {
                Log("EXCEPTION " + ex);
                return 1;
            }
            finally
            {
                try { if (core != null && Environment.GetEnvironmentVariable("RETROTOOL_PROBE_NO_STOP") != "1") core.StopThreeDsLocalLink(); } catch { }
                try { if (core != null) core.Dispose(); } catch { }
                try { if (textLog != null) textLog.Dispose(); } catch { }
            }
            return 0;
        }

        private static void ParseScript(string script, ref int maxFrames)
        {
            if (string.IsNullOrEmpty(script)) return;
            foreach (string raw in script.Split(';'))
            {
                string s = raw.Trim();
                if (s.Length == 0) continue;
                string[] p = s.Split(new char[] { ':', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 2) continue;
                int f = int.Parse(p[0]);
                if (f > maxFrames) maxFrames = f + 300;
                string op = p[1];
                if (op == "tap")
                {
                    int id = int.Parse(p[2]);
                    int hold = p.Length > 3 ? int.Parse(p[3]) : 8;
                    keyEvents.Add(new KeyEvent { Frame = f, Id = id, Down = true });
                    keyEvents.Add(new KeyEvent { Frame = f + hold, Id = id, Down = false });
                }
                else if (op == "down") keyEvents.Add(new KeyEvent { Frame = f, Id = int.Parse(p[2]), Down = true });
                else if (op == "up") keyEvents.Add(new KeyEvent { Frame = f, Id = int.Parse(p[2]), Down = false });
                else if (op == "shot" || op == "stat" || op == "stop" || op == "save")
                    actions.Add(new ActionEvent { Frame = f, Name = op, Arg = p.Length > 2 ? p[2] : "" });
            }
        }

        private static void RunAction(ActionEvent ev)
        {
            if (ev.Name == "stop") { stopped = true; return; }
            DumpStats(ev.Name == "shot" ? "shot:" + ev.Arg : ev.Name);
            if (ev.Name == "shot") Shot(ev.Arg);
            if (ev.Name == "save") SaveState(ev.Arg);
        }

        private static void SaveState(string name)
        {
            if (core == null) return;
            int ms;
            byte[] blob = core.SerializeFast(out ms);
            if (blob == null) { Log("save null " + name); return; }
            string path = Path.Combine(outDir, "p" + role + "-" + name + ".bin");
            File.WriteAllBytes(path, blob);
            Log("save " + path + " bytes=" + blob.Length + " ms=" + ms + " frame=" + core.FrameCount);
        }

        private static void Shot(string name)
        {
            if (core == null) return;
            Bitmap bmp = null;
            lock (core.FrameLock) { if (core.FrameBitmap != null) bmp = (Bitmap)core.FrameBitmap.Clone(); }
            if (bmp == null) { Log("shot null " + name); return; }
            string dir = Path.Combine(outDir, "p" + role);
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, name + ".png");
            bmp.Save(path, ImageFormat.Png);
            bmp.Dispose();
            Log("shot " + path);
        }

        private static void DumpStats(string tag)
        {
            if (core == null) return;
            ulong tx, rx; int lrole, memberState;
            core.GetThreeDsLocalLinkStats(out tx, out rx, out lrole, out memberState);
            Log("stat tag=" + tag + " frame=" + core.FrameCount + " uds_tx=" + tx + " uds_rx=" + rx +
                " member=" + memberState + " coreRole=" + lrole);
        }
    }
}
