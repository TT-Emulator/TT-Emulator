using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace RetroTool
{
    /// <summary>
    /// NDS 本地联机异步探针（使用生产版 LibretroCore.StartNetpacketAsync）：
    /// 后台 worker 跑 retro_run（允许被核心 MP 等包阻塞），主线程固定 60Hz 只做呈现 tick。
    /// worker 最多领先呈现 tick “--lead” 帧（默认 4）作为抖动缓冲；CSV 的 completed/under_cum
    /// 分别记录模拟帧数与呈现缺口（呈现 tick 到点时还没有新帧的次数）。
    /// </summary>
    internal static class NdsLinkAsyncProbe
    {
        private static readonly Dictionary<string, int> Keys = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "B", 0 }, { "Y", 1 }, { "SELECT", 2 }, { "START", 3 },
            { "UP", 4 }, { "DOWN", 5 }, { "LEFT", 6 }, { "RIGHT", 7 },
            { "A", 8 }, { "X", 9 }, { "L", 10 }, { "R", 11 }
        };

        private sealed class Press { public int Start; public int Length; public int Key; }
        private sealed class Shot { public int Frame; public string Path; }
        private sealed class Touch { public int Start; public int Length; public int X; public int Y; }

        private static int _role = 1;
        private static int _port = 47600;
        private static int _secs = 60;
        private static int _shotEvery;
        private static string _shotDir;
        private static string _logPath;
        private static bool _loadSave;

        private static void Main(string[] args)
        {
            // RetroTool 2026-12-21: match the real app and NdsLinkProbe; without
            // timeBeginPeriod(1) the 60Hz tick loop sleeps at 15.6ms granularity.
            TimerResolution.Begin();
            string rom = null;
            string corePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cores", "NINTENDO_DS", "core", "melondsds_libretro.dll");
            string script = "";
            string touchScript = "";
            string saveDir = null;
            string frameCsv = null;
            int lead = 4;
            List<Shot> shots = new List<Shot>();
            List<string> optionArgs = new List<string>();
            uint token = 0x52544E44;

            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--rom": rom = args[++i]; break;
                    case "--core": corePath = args[++i]; break;
                    case "--role": int.TryParse(args[++i], out _role); break;
                    case "--port": int.TryParse(args[++i], out _port); break;
                    case "--secs": int.TryParse(args[++i], out _secs); break;
                    case "--script": script = args[++i]; break;
                    case "--touch": touchScript = args[++i]; break;
                    case "--save-dir": saveDir = args[++i]; break;
                    case "--shot": shots.Add(ParseShot(args[++i])); break;
                    case "--shot-every": int.TryParse(args[++i], out _shotEvery); break;
                    case "--shot-dir": _shotDir = args[++i]; break;
                    case "--log": _logPath = args[++i]; break;
                    case "--frame-csv": frameCsv = args[++i]; break;
                    case "--opt": optionArgs.Add(args[++i]); break;
                    case "--load-save": _loadSave = true; break;
                    case "--lead": int.TryParse(args[++i], out lead); break;
                    case "--token": uint.TryParse(args[++i], System.Globalization.NumberStyles.HexNumber, null, out token); break;
                }
            }
            if (lead < 1) lead = 1;
            if (lead > 30) lead = 30;
            if (rom == null || !File.Exists(rom))
            {
                Console.WriteLine("usage: NdsLinkAsyncProbe --rom <nds> [--role 1|2] [--port N] [--secs N] [--lead N] [--core dll]");
                return;
            }

            // 与真实前端 ApplyLanDefaults 相同：异步 worker 模式下默认用上游 25ms 等包语义，
            // 用户显式设置的环境变量仍优先。
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("RETROTOOL_MP_RECV_TIMEOUT_MS")))
                Environment.SetEnvironmentVariable("RETROTOOL_MP_RECV_TIMEOUT_MS", "25");
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("RETROTOOL_MP_RECV_TIMEOUT_MAX_MS")))
                Environment.SetEnvironmentVariable("RETROTOOL_MP_RECV_TIMEOUT_MAX_MS", "25");

            List<Press> presses = ParseScript(script);
            List<Touch> touches = ParseTouches(touchScript);
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string save = saveDir ?? Path.Combine(baseDir, "saves", "Native", "NDSLink", "P" + _role,
                SaveManager.Sanitize(Path.GetFileNameWithoutExtension(rom)));
            Directory.CreateDirectory(save);
            Log("=== NdsLinkAsyncProbe role=" + _role + " port=" + _port + " lead=" + lead + " rom=" + rom);
            Log("core=" + corePath);
            Log("save=" + save);

            using (LibretroCore core = new LibretroCore())
            {
                core.UseAudio = false;
                core.SystemDirectory = Path.Combine(baseDir, "system");
                core.Username = "P" + _role;
                core.SaveDirectory = save;
                core.Load(corePath);
                core.Init();
                core.SetCoreOption("melonds_screen_layout1", "top-bottom");
                core.SetCoreOption("melonds_mac_address_mode", "from-username");
                core.SetCoreOption("melonds_firmware_username", "guess_username");
                core.SetCoreOption("melonds_boot_mode", "direct");
                core.SetCoreOption("melonds_audio_interpolation", "disabled");
                foreach (string opt in optionArgs)
                {
                    int eq = opt.IndexOf('=');
                    if (eq > 0) core.SetCoreOption(opt.Substring(0, eq), opt.Substring(eq + 1));
                }
                if (!core.NetpacketAsyncSupported)
                {
                    Log("FATAL core lacks retro_tt_mp_cancel (not a ttver2 async core)");
                    return;
                }

                using (NdsLinkTransport link = new NdsLinkTransport())
                {
                    if (!link.Start(_role - 1, _port, token))
                    {
                        Log("FATAL link start failed: " + link.LastError);
                        return;
                    }
                    core.NdsLink = link;
                    if (!core.LoadGame(rom))
                    {
                        Log("FATAL load failed");
                        return;
                    }
                    Log("loaded av=" + core.AvInfo.geometry.base_width + "x" + core.AvInfo.geometry.base_height +
                        " fps=" + core.AvInfo.timing.fps.ToString("0.000") + " netpacket=" + core.NetpacketSupported +
                        " core=" + core.CoreName + " " + core.CoreVersion);
                    Log("coreinfo size=" + new FileInfo(corePath).Length + " version=" + core.CoreVersion +
                        " async=" + core.NetpacketAsyncSupported);
                    if (_loadSave) LoadSave(core, rom, save);
                    if (!core.StartNetpacket(_role - 1)) { Log("FATAL netpacket start failed"); return; }
                    Log("netpacket started client_id=" + core.NetpacketClientId);

                    // 先同步跑半秒，让游戏完成开机；与旧探针完全相同的时序。
                    for (int i = 0; i < 30; i++) { core.PumpNetpacket(); core.Run(); Thread.Sleep(16); }

                    Dictionary<int, Press> active = new Dictionary<int, Press>();
                    core.NetpacketAsyncBeforeFrame = delegate(long n)
                    {
                        int fi = (int)n;
                        foreach (Press p in presses)
                        {
                            if (fi == p.Start) { core.SetButton(p.Key, true); active[p.Start] = p; Log("script down frame=" + fi + " key=" + p.Key); }
                            if (active.ContainsKey(p.Start) && fi == p.Start + p.Length)
                            {
                                core.SetButton(p.Key, false);
                                active.Remove(p.Start);
                            }
                        }
                        foreach (Touch t in touches)
                        {
                            if (fi == t.Start) core.SetPointer(FrameX(t.X), FrameY(t.Y), true);
                            if (fi == t.Start + t.Length) core.SetPointer(FrameX(t.X), FrameY(t.Y), false);
                        }
                    };

                    if (!core.StartNetpacketAsync(lead)) { Log("FATAL async start failed"); return; }
                    Log("async worker started lead=" + core.NetpacketAsyncLead);
                    // 等 worker 先把 lead 帧缓冲填满，再开始 60Hz 呈现时钟（避免 t=0 的假缺口）。
                    Stopwatch fillClock = Stopwatch.StartNew();
                    while (core.NetpacketAsyncCompleted < lead && fillClock.ElapsedMilliseconds < 5000 && core.NetpacketAsyncActive)
                        Thread.Sleep(1);
                    Log("async prefilled completed=" + core.NetpacketAsyncCompleted + " in " + fillClock.ElapsedMilliseconds + "ms");

                    double frameMs = 1000.0 / Math.Max(1.0, core.AvInfo.timing.fps);
                    Stopwatch tickClock = Stopwatch.StartNew();
                    long tick = 0;
                    int nextSecond = 1;
                    List<Shot> pending = new List<Shot>(shots);
                    long prevCompleted = core.NetpacketAsyncCompleted;
                    long prevUnder = core.NetpacketAsyncUnderflows;
                    long prevSlow = core.SlowFrames;
                    Stopwatch fpsClock = Stopwatch.StartNew();
                    double maxTickLateMs = 0.0;
                    StreamWriter csv = null;
                    if (!string.IsNullOrEmpty(frameCsv))
                    {
                        string d = Path.GetDirectoryName(frameCsv);
                        if (!string.IsNullOrEmpty(d)) Directory.CreateDirectory(d);
                        csv = new StreamWriter(frameCsv, false, Encoding.UTF8);
                        csv.WriteLine("tick,wall_ms,completed,under_cum,np_out,np_in,lead,slow_cum");
                        csv.AutoFlush = true;
                    }

                    while (tickClock.Elapsed.TotalSeconds < _secs && core.NetpacketAsyncActive)
                    {
                        double due = tick * frameMs;
                        while (tickClock.Elapsed.TotalMilliseconds < due - 0.5)
                        {
                            double rem = due - tickClock.Elapsed.TotalMilliseconds;
                            if (rem > 1.5) Thread.Sleep((int)(rem - 1.0));
                            else Thread.SpinWait(200);
                        }
                        double late = tickClock.Elapsed.TotalMilliseconds - due;
                        if (late > maxTickLateMs) maxTickLateMs = late;

                        core.Run();   // 异步模式：只推进呈现 tick，不调用 retro_run
                        tick++;
                        long c = core.NetpacketAsyncCompleted;
                        long u = core.NetpacketAsyncUnderflows;
                        long presented = core.NetpacketAsyncPresented;
                        long leadFrames = c - presented;
                        if (csv != null)
                        {
                            csv.WriteLine(tick + "," + tickClock.Elapsed.TotalMilliseconds.ToString("0.000") + "," + c + "," +
                                u + "," + core.NetpacketSent + "," + core.NetpacketReceived + "," + leadFrames + "," + core.SlowFrames);
                        }

                        for (int i = pending.Count - 1; i >= 0; i--)
                        {
                            if (c >= pending[i].Frame) { SaveFrame(core, pending[i].Path); pending.RemoveAt(i); }
                        }
                        if (_shotEvery > 0 && !string.IsNullOrEmpty(_shotDir) && tick % _shotEvery == 0)
                        {
                            Directory.CreateDirectory(_shotDir);
                            SaveFrame(core, Path.Combine(_shotDir, "r" + _role + "-f" + (tick + 1) + ".png"));
                        }

                        if (tick >= nextSecond * (long)Math.Round(core.AvInfo.timing.fps))
                        {
                            double dt = Math.Max(0.001, fpsClock.Elapsed.TotalSeconds);
                            long prevTick = (nextSecond - 1) * (long)Math.Round(core.AvInfo.timing.fps);
                            Log(string.Format("t={0}s ticks_s={1:0.00} emu_frames+={2} completed={3} under+={4} lead={5} maxLate={6:0.00}ms slow+={7} np_out={8} np_in={9} link[{10}]",
                                nextSecond, (tick - prevTick) / dt, c - prevCompleted, c, u - prevUnder, leadFrames, maxTickLateMs,
                                core.SlowFrames - prevSlow, core.NetpacketSent, core.NetpacketReceived, link.Stats()));
                            prevCompleted = c;
                            prevUnder = u;
                            prevSlow = core.SlowFrames;
                            maxTickLateMs = 0.0;
                            fpsClock.Restart();
                            nextSecond++;
                        }
                    }

                    if (csv != null) { csv.Dispose(); csv = null; }
                    long doneCompleted = core.NetpacketAsyncCompleted;
                    long doneUnder = core.NetpacketAsyncUnderflows;
                    Log("done ticks=" + tick + " completed=" + doneCompleted + " underflows=" + doneUnder +
                        " workerActive=" + core.NetpacketAsyncActive + " ticks_late_max_ms=" + maxTickLateMs.ToString("0.00") +
                        " np_out=" + core.NetpacketSent + " np_in=" + core.NetpacketReceived + " link[" + link.Stats() + "]");
                    foreach (Press p in active.Values) core.SetButton(p.Key, false);

                    // 关键：StopNetpacket 内部先 retro_tt_mp_cancel -> join worker -> 再调核心 stop。
                    core.StopNetpacket();
                    Log("netpacket stopped; workerActive=" + core.NetpacketAsyncActive);
                    for (int i = 0; i < 60; i++) { core.PumpNetpacket(); core.Run(); Thread.Sleep(4); }
                    FlushSave(core, rom, save);
                }
            }
        }

        private static void LoadSave(LibretroCore core, string rom, string dir)
        {
            try
            {
                long size = core.GetSaveRamSize();
                if (size <= 0) return;
                string path = Path.Combine(dir, Path.GetFileNameWithoutExtension(rom) + ".sav");
                if (!File.Exists(path)) { Log("sram fresh size=" + size); return; }
                byte[] data = File.ReadAllBytes(path);
                IntPtr p = core.GetSaveRam();
                if (p == IntPtr.Zero) return;
                int n = (int)Math.Min(data.Length, size);
                Marshal.Copy(data, 0, p, n);
                Log("sram loaded " + n + "B");
            }
            catch (Exception ex) { Log("sram load error: " + ex.Message); }
        }

        private static void FlushSave(LibretroCore core, string rom, string dir)
        {
            try
            {
                long size = core.GetSaveRamSize();
                if (size <= 0) return;
                IntPtr p = core.GetSaveRam();
                if (p == IntPtr.Zero) return;
                byte[] data = new byte[size];
                Marshal.Copy(p, data, 0, (int)size);
                string path = Path.Combine(dir, Path.GetFileNameWithoutExtension(rom) + ".sav");
                string tmp = path + ".tmp";
                File.WriteAllBytes(tmp, data);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                Log("sram flushed " + size + "B");
            }
            catch (Exception ex) { Log("sram flush error: " + ex.Message); }
        }

        private static Shot ParseShot(string text)
        {
            int colon = text.IndexOf(':');
            int frame; int.TryParse(text.Substring(0, colon), out frame);
            return new Shot { Frame = frame, Path = text.Substring(colon + 1) };
        }

        private static List<Press> ParseScript(string text)
        {
            List<Press> list = new List<Press>();
            if (string.IsNullOrEmpty(text)) return list;
            foreach (string part in text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] f = part.Split(':');
                if (f.Length < 2) continue;
                Press p = new Press();
                int.TryParse(f[0], out p.Start);
                int key; if (!Keys.TryGetValue(f[1], out key)) continue;
                p.Key = key; p.Length = f.Length > 2 ? int.Parse(f[2]) : 4;
                list.Add(p);
            }
            return list;
        }

        private static List<Touch> ParseTouches(string text)
        {
            List<Touch> list = new List<Touch>();
            if (string.IsNullOrEmpty(text)) return list;
            foreach (string part in text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] f = part.Split(':');
                if (f.Length < 3) continue;
                Touch t = new Touch();
                int.TryParse(f[0], out t.Start);
                string[] xy = f[1].Split('x');
                if (xy.Length < 2) continue;
                int.TryParse(xy[0], out t.X); int.TryParse(xy[1], out t.Y);
                t.Length = int.Parse(f[2]);
                list.Add(t);
            }
            return list;
        }

        private static int FrameX(int px) { return (int)Math.Max(-32767, Math.Min(32767, ((px / 256.0 * 2.0 - 1.0) * 32767.0))); }
        private static int FrameY(int py) { return (int)Math.Max(-32767, Math.Min(32767, ((py / 384.0 * 2.0 - 1.0) * 32767.0))); }

        private static void SaveFrame(LibretroCore core, string path)
        {
            try
            {
                lock (core.FrameLock)
                {
                    Bitmap frame = core.FrameBitmap;
                    if (frame == null) { Log("shot skipped: " + path); return; }
                    using (Bitmap copy = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppRgb))
                    {
                        using (Graphics g = Graphics.FromImage(copy)) g.DrawImage(frame, new Rectangle(0, 0, frame.Width, frame.Height));
                        copy.Save(path, ImageFormat.Png);
                    }
                }
                Log("shot " + path);
            }
            catch (Exception ex) { Log("shot error " + path + " " + ex.Message); }
        }

        private static void Log(string line)
        {
            string s = DateTime.Now.ToString("HH:mm:ss.fff") + " " + line;
            Console.WriteLine("[probe] " + s);
            if (string.IsNullOrEmpty(_logPath)) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_logPath));
                File.AppendAllText(_logPath, s + "\r\n", Encoding.UTF8);
            }
            catch { }
        }
    }
}
