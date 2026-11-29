using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// N64 / NGC / Wii（libretro）接入探针：不经过 MainForm，直接 LibretroCore 加载核心/内容，
    /// 逐段报告 AV 尺寸、HW 渲染状态、GL 信息、帧位图、核心选项效果、存档/状态大小。
    /// 用法：N64Probe.exe &lt;core.dll&gt; &lt;content&gt; [frames] [--secs N] [--opt key=value]...
    ///                       [--nohw] [--sys dir] [--shot out.png] [--state] [--keys "帧:动作,..."]
    /// </summary>
    internal static class N64Probe
    {
        private static readonly StringBuilder Log = new StringBuilder();

        private static void W(string s)
        {
            Log.AppendLine(s);
            Console.WriteLine(s);
        }

        private static void Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("usage: N64Probe <core.dll> <content> [frames] [--secs N] [--opt key=value] [--nohw] [--sys dir] [--shot out.png] [--state]");
                return;
            }

            int frames = 120;
            double secs = 0;
            int disc = -1;
            string shot = null;
            bool doState = false;
            bool noHw = false;
            bool noDispose = false;
            bool mute = false;
            bool runOnThread = false;
            bool dumpOptions = false;
            bool noRead = false;
            bool inlineHw = false;
            bool noGame = false;
            bool trace = false;
            string sysDir = null;
            List<KeyValuePair<string, string>> opts = new List<KeyValuePair<string, string>>();
            List<KeyValuePair<int, string>> keys = new List<KeyValuePair<int, string>>();

            for (int i = 2; i < args.Length; i++)
            {
                if (args[i] == "--shot" && i + 1 < args.Length) shot = args[++i];
                else if (args[i] == "--sys" && i + 1 < args.Length) sysDir = args[++i];
                else if (args[i] == "--secs" && i + 1 < args.Length) double.TryParse(args[++i], out secs);
                else if (args[i] == "--disc" && i + 1 < args.Length) int.TryParse(args[++i], out disc);
                else if (args[i] == "--opt" && i + 1 < args.Length)
                {
                    string kv = args[++i];
                    int eq = kv.IndexOf('=');
                    if (eq > 0) opts.Add(new KeyValuePair<string, string>(kv.Substring(0, eq), kv.Substring(eq + 1)));
                }
                else if (args[i] == "--keys" && i + 1 < args.Length)
                {
                    foreach (string part in args[++i].Split(','))
                    {
                        int c = part.IndexOf(':');
                        if (c <= 0) continue;
                        int f;
                        if (int.TryParse(part.Substring(0, c), out f))
                        {
                            keys.Add(new KeyValuePair<int, string>(f, part.Substring(c + 1).Trim()));
                        }
                    }
                }
                else if (args[i] == "--state") doState = true;
                else if (args[i] == "--nohw") noHw = true;
                else if (args[i] == "--no-dispose") noDispose = true;
                else if (args[i] == "--mute") mute = true;
                else if (args[i] == "--run-thread") runOnThread = true;
                else if (args[i] == "--dump-options") dumpOptions = true;
                else if (args[i] == "--trace") trace = true;
                else if (args[i] == "--noread") noRead = true;
                else if (args[i] == "--inline-hw") inlineHw = true;
                else if (args[i] == "--nogame") noGame = true;
                else int.TryParse(args[i], out frames);
            }

            LibretroCore core = new LibretroCore();
            core.CoreMessage += delegate(string msg) { W("[core] " + msg); };

            try
            {
                core.Load(Path.GetFullPath(args[0]));
                core.SaveDirectory = Path.Combine(Path.GetTempPath(), "rt-n64-save-" +
                    Process.GetCurrentProcess().Id);
                if (!string.IsNullOrEmpty(sysDir)) core.SystemDirectory = Path.GetFullPath(sysDir);
                core.AllowHwRender = !noHw;
                core.UseAudio = !mute;
                core.SkipHwReadback = noRead;
                core.CreateHwContextInline = inlineHw;
                foreach (KeyValuePair<string, string> kv in opts)
                {
                    core.SetCoreOption(kv.Key, kv.Value);
                    W("opt " + kv.Key + "=" + kv.Value);
                }
                core.Init();
                W("core=" + core.CoreName + " version=" + core.CoreVersion +
                  " needFullpath=" + core.NeedFullPath);
                if (dumpOptions)
                {
                    foreach (CoreOptionDef def in core.CoreOptions)
                    {
                        StringBuilder vals = new StringBuilder();
                        foreach (KeyValuePair<string, string> v in def.Values)
                        {
                            if (vals.Length > 0) vals.Append('|');
                            vals.Append(v.Key + "=" + v.Value);
                        }
                        W("optdef " + def.Key + " | " + def.Desc + " | default=" + def.DefaultValue +
                          " | values=" + vals);
                    }
                }

                Stopwatch loadWatch = Stopwatch.StartNew();
                bool loaded = noGame ? core.LoadNoGame() : core.LoadGame(Path.GetFullPath(args[1]));
                loadWatch.Stop();
                W("loaded=" + loaded + " in " + loadWatch.ElapsedMilliseconds + " ms hwRequested=" + core.HwRenderRequested);
                if (!loaded) return;

                W("av=" + core.AvInfo.geometry.base_width + "x" + core.AvInfo.geometry.base_height +
                  " max=" + core.AvInfo.geometry.max_width + "x" + core.AvInfo.geometry.max_height +
                  " fps=" + core.AvInfo.timing.fps.ToString("0.0000") +
                  " rate=" + core.AvInfo.timing.sample_rate);
                W("pixelFormat=" + core.PixelFormatName);
                W("disks=" + core.DiskCount + " current=" + core.DiskIndex);

                Stopwatch runWatch = Stopwatch.StartNew();
                int runNo = 0;
                int shotCount = 0;
                if (runOnThread)
                {
                    /* 复现“核心在 UI 线程 init、在渲染线程 run”的场景（mupen/libco 敏感）。 */
                    Exception threadEx = null;
                    System.Threading.Thread th = new System.Threading.Thread(delegate()
                    {
                        try
                        {
                            for (int i = 0; i < frames; i++)
                            {
                                core.Run();
                                if (i % 30 == 0) W("thread frame " + i);
                            }
                        }
                        catch (Exception ex) { threadEx = ex; }
                    });
                    th.IsBackground = true;
                    th.Start();
                    th.Join();
                    W("run-thread done ex=" + (threadEx == null ? "none" : threadEx.Message));
                }
                if (!runOnThread)
                while (true)
                {
                    runNo++;
                    bool pressed = false;
                    foreach (KeyValuePair<int, string> k in keys)
                    {
                        if (k.Key == runNo)
                        {
                            W("key frame " + runNo + ": " + k.Value);
                            PressNamed(core, k.Value);
                            pressed = true;
                        }
                    }
                    if (!pressed && keys.Count > 0)
                    {
                        core.ClearButtons();
                    }

                    core.Run();

                    if (disc >= 0 && runNo == 30)
                    {
                        /* 换盘要在 CPU 线程跑起来之后调（Dolphin 的 disk control 会 RunOnCPUThread）。 */
                        bool switched = core.SetDiskIndex(disc);
                        W("disc switch -> " + disc + ": " + switched + " current=" + core.DiskIndex);
                    }

                    if (trace)
                    {
                        W("trace frame " + runNo + " at " + runWatch.ElapsedMilliseconds + " ms");
                    }

                    if (runNo == 1 || runNo == 2 || runNo % 30 == 0)
                    {
                        Bitmap bmp = core.FrameBitmap;
                        W("frame " + runNo + ": hw=" + core.HwRenderRequested + " gl=" + core.GlInfo +
                          " bmp=" + (bmp == null ? "(null)" : bmp.Width + "x" + bmp.Height) +
                          " av=" + core.AvInfo.geometry.base_width + "x" + core.AvInfo.geometry.base_height +
                          " maxFrameMs=" + core.MaxFrameMs.ToString("0.0"));
                    }
                    if (secs > 0 && runWatch.Elapsed.TotalSeconds >= secs) break;
                    if (secs <= 0 && runNo >= frames) break;
                }
                runWatch.Stop();
                W("ran " + runNo + " frames in " + runWatch.ElapsedMilliseconds + " ms => " +
                  (runNo / Math.Max(0.001, runWatch.Elapsed.TotalSeconds)).ToString("0.00") + " fps wall");
                W("coreFrameCount=" + core.FrameCount + " maxFrameMs=" + core.MaxFrameMs.ToString("0.0") +
                  " slowFrames=" + core.SlowFrames + " maxGap=" + core.MaxRunGapMs.ToString("0.0") +
                  " longGaps=" + core.LongRunGaps + " pointerQueries=" + core.PointerQueries);

                W("serializeSize=" + core.SerializeSize);
                if (doState)
                {
                    byte[] st = core.Serialize();
                    W("state serialize: " + (st == null ? "FAILED" : st.Length + " B"));
                    if (st != null)
                    {
                        for (int i = 0; i < 5; i++) core.Run();
                        bool ok = core.Unserialize(st);
                        W("state unserialize: " + ok);
                        for (int i = 0; i < 10; i++) core.Run();
                        W("state after restore: bmp=" + (core.FrameBitmap == null ? "(null)" :
                            core.FrameBitmap.Width + "x" + core.FrameBitmap.Height));
                    }
                }
                W("saveRamSize=" + core.GetSaveRamSize());
                W("audio=" + core.AudioStats());

                Bitmap last = core.FrameBitmap;
                if (last != null && !string.IsNullOrEmpty(shot))
                {
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(shot)));
                        lock (core.FrameLock)
                        {
                            last.Save(shot, ImageFormat.Png);
                            shotCount++;
                        }
                        W("shot=" + shot + " (" + last.Width + "x" + last.Height + ")");
                    }
                    catch (Exception ex) { W("shot failed: " + ex.Message); }
                }
                else if (last == null)
                {
                    W("shot: no frame bitmap");
                }
                if (shotCount == 0 && last != null) W("shot: skipped");
            }
            catch (Exception ex)
            {
                W("EX " + ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                try
                {
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "n64-probe.txt"),
                        Log.ToString(), Encoding.UTF8);
                }
                catch { }
                Console.Write(Log.ToString());
                if (!noDispose)
                {
                    try { core.Dispose(); } catch (Exception ex) { Console.WriteLine("dispose ex: " + ex.Message); }
                }
            }
        }

        private static void PressNamed(LibretroCore core, string name)
        {
            string n = (name ?? "").Trim().ToLowerInvariant();
            core.ClearButtons();
            switch (n)
            {
                case "a": core.SetButton(8, true); break;
                case "b": core.SetButton(0, true); break;
                case "x": core.SetButton(9, true); break;
                case "y": core.SetButton(1, true); break;
                case "l": core.SetButton(10, true); break;
                case "r": core.SetButton(11, true); break;
                case "z": core.SetButton(12, true); break;
                case "start": core.SetButton(3, true); break;
                case "select": core.SetButton(2, true); break;
                case "up": core.SetButton(4, true); break;
                case "down": core.SetButton(5, true); break;
                case "left": core.SetButton(6, true); break;
                case "right": core.SetButton(7, true); break;
                default: W("key: unknown button " + n); break;
            }
        }
    }
}
