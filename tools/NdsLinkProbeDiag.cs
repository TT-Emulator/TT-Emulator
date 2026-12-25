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
    /// NDS 本地双实例联机探针：一个进程只跑一个 melonDS DS 实例，
    /// 通过 UDP 回环（NdsLinkTransport）互传 netpacket，用来验证“双开能否互连”。
    ///
    /// 用法（两个进程，同一 base 端口，role 1/2 各一个）：
    ///   NdsLinkProbe.exe --rom &lt;mkds.nds&gt; --role 1 --port 47600 --secs 90 --core &lt;dll&gt;
    ///   NdsLinkProbe.exe --rom &lt;mkds.nds&gt; --role 2 --port 47600 --secs 90 --core &lt;dll&gt;
    ///
    /// 按键脚本：--script "120:START:6,240:A:6,300:DOWN:4,304:A:6"
    ///   帧号:按键:按住帧数（可多个，逗号分隔）。按键名：A/B/X/Y/L/R/START/SELECT/UP/DOWN/LEFT/RIGHT
    /// 截图：--shot "300:C:\path\shot.png"（可多个）；--shot-every 300 --shot-dir &lt;dir&gt;
    /// </summary>
    // Read-only diagnostic copy of NdsLinkProbe: keeps the original tool intact
    // and prints the core's exported WiFi/MP counters after the run.
    internal static class NdsLinkProbeDiag
    {
        private static readonly Dictionary<string, int> Keys = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "B", 0 }, { "Y", 1 }, { "SELECT", 2 }, { "START", 3 },
            { "UP", 4 }, { "DOWN", 5 }, { "LEFT", 6 }, { "RIGHT", 7 },
            { "A", 8 }, { "X", 9 }, { "L", 10 }, { "R", 11 }
        };

        private sealed class Press
        {
            public int Start;
            public int Length;
            public int Key;
        }

        private sealed class Shot
        {
            public int Frame;
            public string Path;
        }

        private sealed class Touch
        {
            public int Start;
            public int Length;
            public int X;
            public int Y;
        }

        private static int _role = 1;
        private static int _port = 47600;
        private static int _secs = 60;
        private static int _shotEvery;
        private static string _shotDir;
        private static string _logPath;
        private static bool _loadSave;
        private static int _scriptStopFrame = int.MaxValue;

        private static void Main(string[] args)
        {
            // RetroTool 2026-12-21: match the real app (Program.cs TimerResolution.Begin):
            // 1ms timer so the 60Hz frame pacing does not overshoot by a 15.6ms tick.
            TimerResolution.Begin();
            string rom = null;
            string corePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cores", "NINTENDO_DS", "core", "melondsds_libretro.dll");
            string script = "";
            string touchScript = "";
            string loadState = null;
            List<Shot> stateShots = new List<Shot>();
            string saveDir = null;
            string peerAddress = null;
            string frameCsv = null;
            try
            {
                string pri = Environment.GetEnvironmentVariable("RETROTOOL_PROBE_PRIORITY");
                if (!string.IsNullOrEmpty(pri) && pri.Equals("high", StringComparison.OrdinalIgnoreCase))
                    System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.High;
                string aff = Environment.GetEnvironmentVariable("RETROTOOL_PROBE_AFFINITY");
                if (!string.IsNullOrEmpty(aff) && aff.Equals("split", StringComparison.OrdinalIgnoreCase))
                {
                    int cores = Environment.ProcessorCount;
                    int half = Math.Max(1, cores / 2);
                    ulong mask = _role == 1
                        ? ((1UL << half) - 1)
                        : (((1UL << half) - 1) << half);
                    System.Diagnostics.Process.GetCurrentProcess().ProcessorAffinity = (IntPtr)(long)mask;
                }
            }
            catch { }
            List<string> optionArgs = new List<string>();
            List<Shot> shots = new List<Shot>();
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
                    case "--load-state": loadState = args[++i]; break;
                    case "--save-state": stateShots.Add(ParseShot(args[++i])); break;
                    case "--save-dir": saveDir = args[++i]; break;
                    case "--shot": shots.Add(ParseShot(args[++i])); break;
                    case "--shot-every": int.TryParse(args[++i], out _shotEvery); break;
                    case "--shot-dir": _shotDir = args[++i]; break;
                    case "--log": _logPath = args[++i]; break;
                    case "--frame-csv": frameCsv = args[++i]; break;
                    case "--peer": peerAddress = args[++i]; break;
                    case "--opt": optionArgs.Add(args[++i]); break;
                    case "--load-save": _loadSave = true; break;
                    case "--script-stop-at": int.TryParse(args[++i], out _scriptStopFrame); break;
                    case "--token": uint.TryParse(args[++i], System.Globalization.NumberStyles.HexNumber, null, out token); break;
                }
            }

            if (rom == null || !File.Exists(rom))
            {
                Console.WriteLine("usage: NdsLinkProbe --rom <nds> [--role 1|2] [--port N] [--secs N] [--core dll] [--script ...]");
                return;
            }

            List<Press> presses = ParseScript(script);
            List<Touch> touches = ParseTouches(touchScript);
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string save = saveDir ?? Path.Combine(baseDir, "saves", "Native", "NDSLink", "P" + _role,
                SaveManager.Sanitize(Path.GetFileNameWithoutExtension(rom)));
            Directory.CreateDirectory(save);

            Log("=== NdsLinkProbe role=" + _role + " port=" + _port + " rom=" + rom);
            Log("core=" + corePath);
            Log("save=" + save);
            Log("script_stop_at=" + _scriptStopFrame + " args=" + string.Join(" ", args));

            using (LibretroCore core = new LibretroCore())
            {
                core.UseAudio = false;
                core.SystemDirectory = Path.Combine(baseDir, "system");
                core.Username = "P" + _role;
                core.SaveDirectory = save;
                core.Load(corePath);
                core.Init();
                TryInitCpuCycles(corePath);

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

                using (NdsLinkTransport link = new NdsLinkTransport())
                {
                    string bindAddress = string.IsNullOrEmpty(peerAddress) ? null : "0.0.0.0";
                    if (!link.Start(_role - 1, _port, token, bindAddress, peerAddress))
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
                        " fps=" + core.AvInfo.timing.fps.ToString("0.000") +
                        " netpacket=" + core.NetpacketSupported +
                        " core=" + core.CoreName + " " + core.CoreVersion);
                    try
                    {
                        string sha = "";
                        using (System.IO.FileStream fs = System.IO.File.OpenRead(corePath))
                        using (System.Security.Cryptography.SHA256 h = System.Security.Cryptography.SHA256.Create())
                        {
                            byte[] hash = h.ComputeHash(fs);
                            sha = BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
                        }
                        Log("coreinfo path=" + corePath + " sha=" + sha.Substring(0, 16) + " size=" + new System.IO.FileInfo(corePath).Length + " version=" + core.CoreVersion + " timeout_env=" + (Environment.GetEnvironmentVariable("RETROTOOL_MP_RECV_TIMEOUT_MS") ?? "default"));
                    }
                    catch (Exception ex) { Log("coreinfo failed: " + ex.Message); }

                    if (_loadSave) LoadSave(core, rom, save);

                    if (!string.IsNullOrEmpty(loadState) && File.Exists(loadState))
                    {
                        byte[] state = File.ReadAllBytes(loadState);
                        Log("load state " + state.Length + "B expect=" + core.SerializeSize + " -> " +
                            core.Unserialize(state));
                    }

                    if (!core.StartNetpacket(_role - 1))
                    {
                        Log("FATAL netpacket start failed (netpacket=" + core.NetpacketSupported + ")");
                        return;
                    }
                    Log("netpacket started client_id=" + core.NetpacketClientId);
                    PumpFor(core, link, 30);   // 先跑半秒，让核心进入游戏

                    double frameMs = 1000.0 / Math.Max(1.0, core.AvInfo.timing.fps);
                    Stopwatch clock = Stopwatch.StartNew();
                    long frame = 0;
                    int nextSecond = 1;
                    Dictionary<int, Press> active = new Dictionary<int, Press>();
                    List<Shot> pending = new List<Shot>(shots);

                    long prevFrame = 0;
                    long prevSlow = core.SlowFrames;
                    long prevGaps = core.LongRunGaps;
                    Stopwatch fpsClock = Stopwatch.StartNew();
                    StreamWriter csv = null;
                    if (!string.IsNullOrEmpty(frameCsv))
                    {
                        string csvDir = Path.GetDirectoryName(frameCsv);
                        if (!string.IsNullOrEmpty(csvDir)) Directory.CreateDirectory(csvDir);
                        csv = new StreamWriter(frameCsv, false, Encoding.UTF8);
                        csv.WriteLine("frame,wall_ms,frame_ms,np_out,np_in,slow_cum,poll,flush,recv,wt_span,wt_max,qpc_ms,vt_ms");
                        csv.AutoFlush = true;
                    }
                    while (true)
                    {
                        double due = frame * frameMs;
                        while (clock.Elapsed.TotalMilliseconds < due - 0.5)
                        {
                            double remain = due - clock.Elapsed.TotalMilliseconds;
                            if (remain > 1.5) Thread.Sleep((int)(remain - 1.0));
                            else Thread.SpinWait(200);
                        }
                        if (clock.Elapsed.TotalSeconds >= _secs) break;

                        // 按键按下/松开
                        if (frame <= _scriptStopFrame)
                        foreach (Press p in presses)
                        {
                            if (frame == p.Start) { core.SetButton(p.Key, true); active[p.Start] = p; }
                            if (active.ContainsKey(p.Start) && frame == p.Start + p.Length)
                            {
                                core.SetButton(p.Key, false);
                                active.Remove(p.Start);
                            }
                        }

                        // 触摸（坐标是 256x384 帧坐标，按下后保持 Length 帧）
                        if (frame <= _scriptStopFrame)
                        foreach (Touch t in touches)
                        {
                            if (frame == t.Start)
                            {
                                core.SetPointer(FrameX(t.X), FrameY(t.Y), true);
                            }
                            if (frame == t.Start + t.Length)
                            {
                                core.SetPointer(FrameX(t.X), FrameY(t.Y), false);
                            }
                        }

                        core.PumpNetpacket();
                        if (csv != null)
                        {
                            long t0 = Stopwatch.GetTimestamp();
                            core.Run();
                            long t1 = Stopwatch.GetTimestamp();
                            double vtMs = _cpuCyclesFn != null ? (_cpuCyclesFn() * 1000.0 / 33513982.0) : 0.0;
                            csv.WriteLine(frame + "," + clock.Elapsed.TotalMilliseconds.ToString("0.000") + "," +
                                          ((t1 - t0) * 1000.0 / Stopwatch.Frequency).ToString("0.000") + "," +
                                          core.NetpacketSent + "," + core.NetpacketReceived + "," + core.SlowFrames + "," +
                                          core.NetpacketPolls + "," + core.NetpacketFlushes + "," + core.NetpacketReceived + "," +
                                          core.NetpacketWaitSpanMs.ToString("0.000") + "," + core.NetpacketWaitMaxMs.ToString("0.000") + "," +
                                          (t1 * 1000.0 / Stopwatch.Frequency).ToString("0.000") + "," +
                                          vtMs.ToString("0.000"));
                        }
                        else
                        {
                            core.Run();
                        }
                        frame++;
                        if (_shotEvery > 0 && frame % _shotEvery == 0 && !string.IsNullOrEmpty(_shotDir))
                        {
                            Directory.CreateDirectory(_shotDir);
                            pending.Add(new Shot { Frame = (int)frame, Path = Path.Combine(_shotDir, "r" + _role + "-f" + frame + ".png") });
                        }
                        for (int i = pending.Count - 1; i >= 0; i--)
                        {
                            if (pending[i].Frame <= frame)
                            {
                                SaveFrame(core, pending[i].Path);
                                pending.RemoveAt(i);
                            }
                        }

                        for (int i = stateShots.Count - 1; i >= 0; i--)
                        {
                            if (stateShots[i].Frame <= frame)
                            {
                                SaveState(core, stateShots[i].Path);
                                stateShots.RemoveAt(i);
                            }
                        }

                        if (frame >= nextSecond * (int)Math.Round(core.AvInfo.timing.fps))
                        {
                            double dtSec = Math.Max(0.001, fpsClock.Elapsed.TotalSeconds);
                            double fps = (frame - prevFrame) / dtSec;
                            long slowDelta = core.SlowFrames - prevSlow;
                            long gapsDelta = core.LongRunGaps - prevGaps;
                            Log(string.Format("t={0}s fps={1:0.0} frame={2} np_out={3} np_in={4} maxFrame={5:0.0}ms slow+={6} gaps+={7} link[{8}]",
                                nextSecond, fps, frame, core.NetpacketSent, core.NetpacketReceived, core.MaxFrameMs,
                                slowDelta, gapsDelta, link.Stats()));
                            core.MaxFrameMs = 0;
                            prevFrame = frame;
                            prevSlow = core.SlowFrames;
                            prevGaps = core.LongRunGaps;
                            fpsClock.Restart();
                            nextSecond++;
                        }
                    }

                    if (csv != null) { csv.Dispose(); csv = null; }
                    foreach (Press p in active.Values) core.SetButton(p.Key, false);
                    Log("done frames=" + frame + " np_out=" + core.NetpacketSent + " np_in=" + core.NetpacketReceived +
                        " link[" + link.Stats() + "]");
                    DumpWifiDiag(corePath);
                    // 退出：先停 netpacket（避免对端先走时核心在 MP 等待里打转），再跑几帧让存档落定
                    Log("teardown StopNetpacket begin");
                    core.StopNetpacket();
                    Log("teardown StopNetpacket end");
                    PumpFor(core, link, 60);
                    Log("teardown PumpFor end");
                    FlushSave(core, rom, save);
                }
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryW(string path);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr module, string name);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void MpDiagFn(out ulong total, out ulong ok, out ulong fail,
            out ulong retry, out ulong timeout, out ulong irq12);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void CmdRxDiagFn(out ulong total, out ulong ready,
            out ulong aidZero, out ulong maskNoAid);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate ulong CpuCyclesFn();

        private static CpuCyclesFn _cpuCyclesFn;

        private static void TryInitCpuCycles(string corePath)
        {
            try
            {
                IntPtr h = LoadLibraryW(corePath);
                IntPtr p = GetProcAddress(h, "RetroToolWifiServiceCpuSysCycles");
                if (p != IntPtr.Zero)
                    _cpuCyclesFn = (CpuCyclesFn)Marshal.GetDelegateForFunctionPointer(p, typeof(CpuCyclesFn));
            }
            catch { _cpuCyclesFn = null; }
        }

        private static void DumpWifiDiag(string corePath)
        {
            try
            {
                IntPtr h = LoadLibraryW(corePath);
                IntPtr p = GetProcAddress(h, "RetroToolWifiMpDiag");
                if (p == IntPtr.Zero)
                {
                    Log("wifi_diag mp_diag export unavailable");
                    return;
                }
                MpDiagFn fn = (MpDiagFn)Marshal.GetDelegateForFunctionPointer(p, typeof(MpDiagFn));
                ulong total, ok, fail, retry, timeout, irq12;
                fn(out total, out ok, out fail, out retry, out timeout, out irq12);
                Log("wifi_diag mp_diag ack_total=" + total + " ack_ok=" + ok + " ack_fail=" + fail +
                    " retry=" + retry + " cmd_timeout=" + timeout + " irq12=" + irq12);
                IntPtr p2 = GetProcAddress(h, "RetroToolWifiCmdRxDiag");
                if (p2 != IntPtr.Zero)
                {
                    CmdRxDiagFn g = (CmdRxDiagFn)Marshal.GetDelegateForFunctionPointer(p2, typeof(CmdRxDiagFn));
                    ulong a, b, c, d;
                    g(out a, out b, out c, out d);
                    Log("wifi_diag cmd_rx_diag total=" + a + " ready=" + b + " aid_zero=" + c + " mask_no_aid=" + d);
                }
                if (_cpuCyclesFn != null)
                {
                    ulong cyc = _cpuCyclesFn();
                    Log("wifi_diag cpu_sys_cycles=" + cyc + " vt_ms=" + (cyc * 1000.0 / 33513982.0).ToString("0.0"));
                }
            }
            catch (Exception ex)
            {
                Log("wifi_diag error: " + ex.Message);
            }
        }

        /// <summary>
        /// melonDS DS 把 NDS 电池存档交给前端（retro_get_memory_data(SAVE_RAM)），
        /// 核心自己只维护内存里的 SRAM。探针这里按真实前端的做法读/写 .sav。
        /// </summary>
        private static void LoadSave(LibretroCore core, string rom, string dir)
        {
            try
            {
                long size = core.GetSaveRamSize();
                if (size <= 0) { Log("sram size=0"); return; }
                string path = Path.Combine(dir, Path.GetFileNameWithoutExtension(rom) + ".sav");
                if (!File.Exists(path)) { Log("sram fresh size=" + size + " (no " + Path.GetFileName(path) + ")"); return; }
                byte[] data = File.ReadAllBytes(path);
                IntPtr p = core.GetSaveRam();
                if (p == IntPtr.Zero) { Log("sram ptr null"); return; }
                int n = (int)Math.Min(data.Length, size);
                Marshal.Copy(data, 0, p, n);
                Log("sram loaded " + n + "B from " + Path.GetFileName(path));
            }
            catch (Exception ex)
            {
                Log("sram load error: " + ex.Message);
            }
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
                Log("sram flushed " + size + "B to " + Path.GetFileName(path));
            }
            catch (Exception ex)
            {
                Log("sram flush error: " + ex.Message);
            }
        }

        private static void PumpFor(LibretroCore core, NdsLinkTransport link, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                core.PumpNetpacket();
                core.Run();
                Thread.Sleep(16);
            }
        }

        private static Shot ParseShot(string text)
        {
            int colon = text.IndexOf(':');
            int frame;
            int.TryParse(text.Substring(0, colon), out frame);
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
                int key;
                if (!Keys.TryGetValue(f[1], out key)) continue;
                p.Key = key;
                p.Length = f.Length > 2 ? int.Parse(f[2]) : 4;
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
                // 形如 1100:128,351:6 —— 注意 x,y 里还有逗号，所以按冒号三段拆
                string[] f = part.Split(':');
                if (f.Length < 3) continue;
                Touch t = new Touch();
                int.TryParse(f[0], out t.Start);
                string[] xy = f[1].Split('x');
                if (xy.Length < 2) continue;
                int.TryParse(xy[0], out t.X);
                int.TryParse(xy[1], out t.Y);
                t.Length = int.Parse(f[2]);
                list.Add(t);
            }
            return list;
        }

        private static int FrameX(int px)
        {
            double v = (px / 256.0 * 2.0 - 1.0) * 32767.0;
            return (int)Math.Max(-32767, Math.Min(32767, v));
        }

        private static int FrameY(int py)
        {
            double v = (py / 384.0 * 2.0 - 1.0) * 32767.0;
            return (int)Math.Max(-32767, Math.Min(32767, v));
        }

        private static void SaveState(LibretroCore core, string path)
        {
            try
            {
                byte[] data = core.Serialize();
                if (data == null) { Log("state failed (null)"); return; }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, data);
                Log("state saved " + data.Length + "B -> " + path);
            }
            catch (Exception ex)
            {
                Log("state error: " + ex.Message);
            }
        }

        private static void SaveFrame(LibretroCore core, string path)
        {
            try
            {
                lock (core.FrameLock)
                {
                    Bitmap frame = core.FrameBitmap;
                    if (frame == null) { Log("shot skipped (no frame): " + path); return; }
                    using (Bitmap copy = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppRgb))
                    {
                        using (Graphics g = Graphics.FromImage(copy))
                        {
                            g.DrawImage(frame, new Rectangle(0, 0, frame.Width, frame.Height));
                        }
                        copy.Save(path, ImageFormat.Png);
                    }
                }
                Log("shot " + path);
            }
            catch (Exception ex)
            {
                Log("shot error " + path + " " + ex.Message);
            }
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
            catch
            {
            }
        }
    }
}
