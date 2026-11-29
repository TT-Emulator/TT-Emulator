using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace RetroTool
{
    /// <summary>
    /// SS（世嘉土星）核心探针：不经过 MainForm，直接驱动 LibretroCore，
    /// 逐秒打印 fps / 帧尺寸 / 音频，按秒数注入按键并定时截图。
    /// 用法：
    ///   SsProbe.exe &lt;core.dll&gt; &lt;rom&gt; [--secs 30] [--shot-dir DIR] [--shot-every 5]
    ///              [--keys "10:start,20:a"]
    /// 键名：up/down/left/right/a/b/c/x/y/z/l/r/start/select。
    /// </summary>
    internal static class SsProbe
    {
        private static LibretroCore _core;
        private static int _secs = 30;
        private static int _shotEvery = 5;
        private static string _shotDir;
        private static readonly Dictionary<int, string> KeyAt = new Dictionary<int, string>();

        private static readonly Dictionary<string, int> Ids = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "b", 0 }, { "y", 1 }, { "select", 2 }, { "start", 3 },
            { "up", 4 }, { "down", 5 }, { "left", 6 }, { "right", 7 },
            { "a", 8 }, { "x", 9 }, { "l", 10 }, { "r", 11 },
            { "l2", 12 }, { "r2", 13 }, { "l3", 14 }, { "r3", 15 },
        };

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("usage: SsProbe <core.dll> <rom> [--secs N] [--shot-dir DIR] [--shot-every S] [--keys \"10:start\"]");
                return;
            }
            string corePath = args[0];
            string rom = args[1];
            for (int i = 2; i < args.Length; i++)
            {
                if (args[i] == "--secs" && i + 1 < args.Length) int.TryParse(args[i + 1], out _secs);
                else if (args[i] == "--shot-dir" && i + 1 < args.Length) _shotDir = args[i + 1];
                else if (args[i] == "--shot-every" && i + 1 < args.Length) int.TryParse(args[i + 1], out _shotEvery);
                else if (args[i] == "--keys" && i + 1 < args.Length)
                {
                    foreach (string item in args[i + 1].Split(','))
                    {
                        string[] kv = item.Split(':');
                        int at;
                        if (kv.Length == 2 && int.TryParse(kv[0], out at)) KeyAt[at] = kv[1].Trim();
                    }
                }
            }

            using (LibretroCore core = new LibretroCore())
            {
                _core = core;
                core.UseAudio = false;
                core.Load(corePath);
                core.Init();
                Console.WriteLine("[info] core=" + core.CoreName + " / " + core.CoreVersion);
                if (!core.LoadGame(rom))
                {
                    Console.WriteLine("[fail] retro_load_game returned false");
                    return;
                }
                RetroSystemAvInfo av = core.AvInfo;
                Console.WriteLine(string.Format("[info] geometry {0}x{1} max {2}x{3} fps={4:F3} rate={5}",
                    av.geometry.base_width, av.geometry.base_height, av.geometry.max_width, av.geometry.max_height,
                    av.timing.fps, av.timing.sample_rate));

                double fpsTarget = av.timing.fps > 1 ? av.timing.fps : 59.8265;
                double frameMs = 1000.0 / fpsTarget;
                Stopwatch clock = Stopwatch.StartNew();
                long totalFrames = 0;
                double maxGapMs = 0;
                long longFrames = 0;
                long prevTicks = clock.ElapsedTicks;
                double sumFps = 0;
                int samples = 0;

                for (int sec = 1; sec <= _secs; sec++)
                {
                    long framesThisSecond = 0;
                    long secDeadline = (long)Math.Round(sec * 1000.0);
                    int keyId;
                    string keyName;
                    if (KeyAt.TryGetValue(sec, out keyName) && Ids.TryGetValue(keyName, out keyId))
                    {
                        core.SetButton(keyId, true);
                        for (int k = 0; k < 6; k++) { core.Run(); totalFrames++; framesThisSecond++; }
                        core.SetButton(keyId, false);
                        Console.WriteLine("[key] t=" + sec + "s " + keyName);
                    }
                    while (clock.ElapsedMilliseconds < secDeadline)
                    {
                        long t0 = clock.ElapsedTicks;
                        double gapMs = (t0 - prevTicks) * 1000.0 / Stopwatch.Frequency;
                        prevTicks = t0;
                        if (gapMs > maxGapMs) maxGapMs = gapMs;
                        if (gapMs > 20.0) longFrames++;

                        core.Run();
                        totalFrames++;
                        framesThisSecond++;

                        long targetMs = (long)Math.Round(totalFrames * frameMs);
                        long waitMs = targetMs - clock.ElapsedMilliseconds;
                        if (waitMs > 1) System.Threading.Thread.Sleep((int)Math.Min(waitMs, 2));
                    }

                    double fps = framesThisSecond;
                    sumFps += fps;
                    samples++;
                    Console.WriteLine(string.Format("[t={0,3}s] fps={1,5:F1} total={2,6} maxGap={3,5:F1}ms long(>20ms)={4}",
                        sec, fps, totalFrames, maxGapMs, longFrames));

                    Bitmap bmp = core.FrameBitmap;
                    if (bmp != null)
                    {
                        Console.WriteLine(string.Format("         frame {0}x{1} fmt={2}", bmp.Width, bmp.Height, core.PixelFormatName));
                        if (!string.IsNullOrEmpty(_shotDir) && _shotEvery > 0 && sec % _shotEvery == 0)
                        {
                            Directory.CreateDirectory(_shotDir);
                            bmp.Save(Path.Combine(_shotDir, "t" + sec.ToString("000") + ".png"), ImageFormat.Png);
                        }
                    }
                }

                Console.WriteLine(string.Format("[summary] avg_fps={0:F2} maxGap={1:F1}ms long(>20ms)={2} audio={3}",
                    samples > 0 ? sumFps / samples : 0, maxGapMs, longFrames, core.AudioStats()));
                byte[] state = core.Serialize();
                Console.WriteLine("[info] state size=" + (state == null ? -1 : state.Length));
                Console.WriteLine("[info] save ram=" + core.GetSaveRamSize());
            }
        }
    }
}
