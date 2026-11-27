using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace RetroTool
{
    /// <summary>
    /// 无界面“按键脚本 + 截图”工具：用于自动化验证联机（不抢焦点、不需要真窗口）。
    ///
    /// 用法：PlayBot &lt;core.dll&gt; &lt;rom&gt; &lt;script.txt&gt; &lt;outDir&gt; [seconds]
    /// 环境变量：RETROTOOL_LINK_MODE=host|join、RETROTOOL_LINK_PORT、RETROTOOL_LINK_ADDRESS
    ///
    /// 脚本每行：帧号,按键,保持帧数[,截图文件名]
    ///   按键：a b start select up down left right l r
    ///   例： 120,start,4      在第 120 帧按下 Start，保持 4 帧
    ///        180,down,4,menu  第 180 帧按下 Down，并在之后存一张 menu.png
    /// 另外每 60 帧自动存一张 shot-####.png（最多保留最近 40 张）。
    /// </summary>
    internal static class PlayBot
    {
        private static readonly Dictionary<string, int> Buttons = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "b", 0 }, { "y", 1 }, { "select", 2 }, { "start", 3 },
            { "up", 4 }, { "down", 5 }, { "left", 6 }, { "right", 7 },
            { "a", 8 }, { "x", 9 }, { "l", 10 }, { "r", 11 }
        };

        private sealed class Press
        {
            public int Frame;
            public int Button;
            public int Hold;
            public string Shot;
        }

        private static void Main(string[] args)
        {
            if (args.Length < 4)
            {
                Console.WriteLine("usage: PlayBot <core.dll> <rom> <script.txt> <outDir> [seconds]");
                return;
            }

            string corePath = args[0];
            string romPath = args[1];
            string scriptPath = args[2];
            string outDir = args[3];
            double seconds = args.Length > 4 ? double.Parse(args[4], CultureInfo.InvariantCulture) : 20.0;

            Directory.CreateDirectory(outDir);

            List<Press> presses = new List<Press>();
            if (File.Exists(scriptPath))
            {
                foreach (string raw in File.ReadAllLines(scriptPath))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;

                    string[] parts = line.Split(',');
                    if (parts.Length < 3) continue;

                    string key = parts[1].Trim();
                    int id;
                    if (!Buttons.TryGetValue(key, out id))
                    {
                        Console.WriteLine("[warn] unknown button: " + key);
                        continue;
                    }

                    Press p = new Press();
                    p.Frame = int.Parse(parts[0].Trim(), CultureInfo.InvariantCulture);
                    p.Button = id;
                    p.Hold = int.Parse(parts[2].Trim(), CultureInfo.InvariantCulture);
                    p.Shot = parts.Length > 3 ? parts[3].Trim() : null;
                    presses.Add(p);
                }
            }

            string mode = Environment.GetEnvironmentVariable("RETROTOOL_LINK_MODE");
            string port = Environment.GetEnvironmentVariable("RETROTOOL_LINK_PORT");
            string address = Environment.GetEnvironmentVariable("RETROTOOL_LINK_ADDRESS");

            LibretroCore core = new LibretroCore();
            core.UseAudio = false;
            core.Load(corePath);
            core.Init();

            if (!string.IsNullOrEmpty(mode)) core.SetCoreOption("retrotool_link_mode", mode);
            if (!string.IsNullOrEmpty(port)) core.SetCoreOption("retrotool_link_port", port);
            if (!string.IsNullOrEmpty(address)) core.SetCoreOption("retrotool_link_address", address);

            if (!core.LoadGame(romPath))
            {
                Console.WriteLine("[fail] load_game");
                return;
            }

            // 可选：把指定的 .sav 灌进卡带 SRAM（用来验证 P2 存档能不能被游戏读出来）
            string sram = Environment.GetEnvironmentVariable("RETROTOOL_SRAM");
            if (!string.IsNullOrEmpty(sram) && File.Exists(sram))
            {
                IntPtr p = core.GetSaveRam();
                long n = core.GetSaveRamSize();
                if (p != IntPtr.Zero && n > 0)
                {
                    byte[] data = File.ReadAllBytes(sram);
                    if (data.Length > n) Array.Resize(ref data, (int)n);
                    Marshal.Copy(data, 0, p, data.Length);
                    Console.WriteLine("[ok] sram loaded: " + data.Length + " bytes");
                }
                else
                {
                    Console.WriteLine("[warn] core has no save ram");
                }
            }

            Console.WriteLine("[ok] core=" + core.CoreName + " mode=" + mode + " seconds=" + seconds);

            int frame = 0;
            int shotIndex = 0;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            double frameTime = 1.0 / 59.7275;

            while (true)
            {
                double elapsed = (System.Diagnostics.Stopwatch.GetTimestamp() - start) / (double)System.Diagnostics.Stopwatch.Frequency;
                if (elapsed >= seconds) break;

                // 按下 / 松开脚本里的键
                for (int i = 0; i < presses.Count; i++)
                {
                    Press p = presses[i];
                    if (frame == p.Frame)
                    {
                        core.SetButton(p.Button, true);
                    }
                    if (frame == p.Frame + p.Hold)
                    {
                        core.SetButton(p.Button, false);
                    }
                }

                core.Run();
                frame++;

                for (int i = 0; i < presses.Count; i++)
                {
                    Press p = presses[i];
                    if (p.Shot != null && frame == p.Frame + p.Hold + 2)
                    {
                        SaveShot(core, Path.Combine(outDir, p.Shot + ".png"));
                        Console.WriteLine("[shot] " + p.Shot + " frame=" + frame);
                    }
                }

                if (frame % 60 == 0)
                {
                    SaveShot(core, Path.Combine(outDir, "auto-" + shotIndex.ToString("0000") + ".png"));
                    shotIndex++;
                }

                // 大约 60fps，让 TCP 和游戏时间都正常走
                double target = frame * frameTime;
                double now = (System.Diagnostics.Stopwatch.GetTimestamp() - start) / (double)System.Diagnostics.Stopwatch.Frequency;
                int sleep = (int)((target - now) * 1000);
                if (sleep > 0) Thread.Sleep(sleep);
            }

            SaveShot(core, Path.Combine(outDir, "final.png"));
            Console.WriteLine("[done] frames=" + frame);
            core.Dispose();
        }

        private static void SaveShot(LibretroCore core, string path)
        {
            Bitmap frame = core.FrameBitmap;
            if (frame == null) return;

            lock (core.FrameLock)
            {
                using (Bitmap copy = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppRgb))
                {
                    using (Graphics g = Graphics.FromImage(copy))
                    {
                        g.DrawImage(frame, 0, 0, frame.Width, frame.Height);
                    }
                    copy.Save(path, ImageFormat.Png);
                }
            }
        }
    }
}
