using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;

namespace RetroTool
{
    /// <summary>
    /// DC（Flycast）性能拆解探针：核心级逐帧耗时 + 序列化/压缩/反序列化耗时 + 可选的视频回读开关。
    /// 用法：DcProbe &lt;core.dll&gt; &lt;game.cue&gt; [frames] [--noreadback] [--audio]
    /// </summary>
    internal static class DcProbe
    {
        private static void Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("usage: DcProbe <core.dll> <game> [frames] [--noreadback] [--audio]");
                return;
            }
            string corePath = args[0];
            string rom = args[1];
            int frames = 240;
            if (args.Length > 2 && !args[2].StartsWith("--")) int.TryParse(args[2], out frames);
            bool readback = true, audio = false;
            foreach (string a in args)
            {
                if (a == "--noreadback") readback = false;
                if (a == "--audio") audio = true;
            }

            using (LibretroCore c = new LibretroCore())
            {
                c.UseAudio = audio;
                c.SkipHwReadback = !readback;
                c.Load(corePath);
                c.Init();
                Console.WriteLine("[core] " + c.CoreName + " " + c.CoreVersion +
                    " hwRequested=" + c.HwRenderRequested + " readback=" + readback + " audio=" + audio);
                if (!c.LoadGame(rom))
                {
                    Console.WriteLine("[fail] load_game");
                    return;
                }
                Console.WriteLine(string.Format("[av] {0}x{1} fps={2:0.###} sample={3}",
                    c.AvInfo.geometry.base_width, c.AvInfo.geometry.base_height,
                    c.AvInfo.timing.fps, c.AvInfo.timing.sample_rate));

                // 预热：让 Flycast 建 GL 上下文、BIOS 跑起来
                for (int i = 0; i < 180; i++) c.Run();
                Console.WriteLine("[warm] 180 frames, gl=" + c.GlInfo);

                double sum = 0, max = 0;
                double[] ms = new double[frames];
                long t0 = Stopwatch.GetTimestamp();
                for (int i = 0; i < frames; i++)
                {
                    long s = Stopwatch.GetTimestamp();
                    c.Run();
                    double d = (Stopwatch.GetTimestamp() - s) * 1000.0 / Stopwatch.Frequency;
                    ms[i] = d;
                    sum += d;
                    if (d > max) max = d;
                }
                double wall = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                Array.Sort(ms);
                Console.WriteLine(string.Format(
                    "[run] {0} frames: avg={1:0.00}ms p50={2:0.00} p95={3:0.00} max={4:0.00}ms wall={5:0.0}ms => {6:0.0} fps",
                    frames, sum / frames, ms[frames / 2], ms[(int)(frames * 0.95)], max, wall, frames * 1000.0 / wall));
                Console.WriteLine("[audio] " + c.AudioStats());

                for (int k = 0; k < 3; k++)
                {
                    long s1 = Stopwatch.GetTimestamp();
                    byte[] state = c.Serialize();
                    double ser = (Stopwatch.GetTimestamp() - s1) * 1000.0 / Stopwatch.Frequency;
                    if (state == null) { Console.WriteLine("[state] serialize NULL"); break; }
                    long s2 = Stopwatch.GetTimestamp();
                    byte[] packed = Deflate(state);
                    double def = (Stopwatch.GetTimestamp() - s2) * 1000.0 / Stopwatch.Frequency;
                    long s3 = Stopwatch.GetTimestamp();
                    bool ok = c.Unserialize(state);
                    double uns = (Stopwatch.GetTimestamp() - s3) * 1000.0 / Stopwatch.Frequency;
                    Console.WriteLine(string.Format(
                        "[state] #{0} size={1:N0}MB raw => {2:N0}KB packed | serialize={3:0.0}ms deflate={4:0.0}ms unserialize={5:0.0}ms ok={6}",
                        k, state.Length / 1048576.0, packed.Length / 1024.0, ser, def, uns, ok));
                }
                Console.WriteLine("[audio] " + c.AudioStats());
                for (int i = 0; i < 30; i++) c.Run();
                Console.WriteLine("[audio] final " + c.AudioStats());
            }
        }

        private static byte[] Deflate(byte[] data)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                using (DeflateStream ds = new DeflateStream(ms, CompressionMode.Compress, true))
                {
                    ds.Write(data, 0, data.Length);
                }
                return ms.ToArray();
            }
        }
    }
}
