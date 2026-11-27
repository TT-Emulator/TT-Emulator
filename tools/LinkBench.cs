// LinkBench：无头联机压测（只依赖 LibretroCore）。
//
// 和 BootProbe 的区别：它按真实前端的节奏跑——每帧 Run() 之后调
// retro_netlink_sync_frame()，再按 fps 补 Sleep；这正是 MainForm.RunLoop 在
// 关音频/变速时走的那条路径。用它测传输级锁步才不会被“500fps 狂跑”掩盖。
//
// 用法：
//   LinkBench <core.dll> <rom.gba|-> <seconds> <host|join> <port> [address]
// 输出：跑到多少帧、平均帧率、最后的链路状态（从 core 里读不到，就看 notes\）。
using System;
using System.Diagnostics;
using System.Threading;

namespace RetroTool
{
    internal static class LinkBench
    {
        private static int Main(string[] args)
        {
            if (args.Length < 5)
            {
                Console.WriteLine("usage: LinkBench <core.dll> <rom.gba|-> <seconds> <host|join> <port> [address]");
                return 2;
            }

            string corePath = args[0];
            string romPath = args[1];
            double seconds = 6.0;
            double.TryParse(args[2], out seconds);
            string mode = args[3];
            int port = 0;
            int.TryParse(args[4], out port);
            string address = args.Length >= 6 ? args[5] : "127.0.0.1";

            LibretroCore core = new LibretroCore();
            core.UseAudio = false;
            core.CoreMessage += delegate(string text) { Console.WriteLine("[msg] " + text); };
            core.Load(corePath);
            core.Init();
            core.SetCoreOption("retrotool_link_mode", mode);
            core.SetCoreOption("retrotool_link_port", port.ToString());
            core.SetCoreOption("retrotool_link_address", address);

            bool ok = romPath == "-" ? core.LoadNoGame() : core.LoadGame(romPath);
            if (!ok)
            {
                Console.WriteLine("[fail] load " + romPath);
                core.Dispose();
                return 1;
            }

            double fps = 60.0;
            if (core.AvInfo.timing.fps > 1.0) fps = core.AvInfo.timing.fps;
            double frameMs = 1000.0 / fps;

            Stopwatch sw = Stopwatch.StartNew();
            double next = 0;
            long frames = 0;
            long syncWait = 0;
            long maxSyncWait = 0;

            while (sw.Elapsed.TotalSeconds < seconds)
            {
                core.Run();
                ++frames;

                long t0 = sw.ElapsedMilliseconds;
                int waited = core.SyncFrame((int)frames, 10);
                syncWait += waited;
                if (waited > maxSyncWait) maxSyncWait = waited;
                long spent = sw.ElapsedMilliseconds - t0;

                // 用 SyncFrame 的返回值补偿 Sleep（和前端一致：核心等掉了多久就少睡多久）
                next += frameMs;
                double now = sw.Elapsed.TotalMilliseconds;
                if (next < now - frameMs * 2.0) next = now;
                int sleep = (int)(next - now) - (int)spent;
                if (sleep > 0) Thread.Sleep(sleep);
            }

            Console.WriteLine(string.Format("[ok] frames={0} fps={1:0.0} sync_wait_ms={2} sync_max_ms={3}",
                frames, frames / sw.Elapsed.TotalSeconds, syncWait, maxSyncWait));

            try
            {
                System.Drawing.Bitmap bmp = core.FrameBitmap;
                if (bmp != null)
                {
                    System.Drawing.Color c = bmp.GetPixel(bmp.Width / 2, bmp.Height / 2);
                    Console.WriteLine("[ok] center=(" + c.R + "," + c.G + "," + c.B + ")");
                    string png = Environment.GetEnvironmentVariable("LINKBENCH_PNG");
                    if (!string.IsNullOrEmpty(png)) bmp.Save(png, System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("[warn] screenshot: " + ex.Message);
            }

            core.Dispose();
            return 0;
        }
    }
}
