using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace RetroTool
{
    internal static class CoreTest
    {
        private static void Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("usage: CoreTest <core.dll> <rom>");
                return;
            }

            try
            {
                LibretroCore core = new LibretroCore();
                core.UseAudio = !Array.Exists(args, delegate(string s) { return s == "--mute"; });
                core.Load(args[0]);
                Console.WriteLine("[ok] core loaded");

                core.Init();
                Console.WriteLine("[ok] init: " + core.CoreName + " / " + core.CoreVersion);

                if (!core.LoadGame(args[1]))
                {
                    Console.WriteLine("[fail] retro_load_game returned false");
                    return;
                }
                Console.WriteLine("[ok] game loaded");
                Console.WriteLine("[info] audio open: " + core.AudioOpen + ", rate: " + core.AudioRate);

                Console.WriteLine(string.Format(
                    "[info] geometry {0}x{1} (max {2}x{3}), fps={4}, sample_rate={5}",
                    core.AvInfo.geometry.base_width,
                    core.AvInfo.geometry.base_height,
                    core.AvInfo.geometry.max_width,
                    core.AvInfo.geometry.max_height,
                    core.AvInfo.timing.fps,
                    core.AvInfo.timing.sample_rate));

                for (int i = 0; i < 120; i++)
                {
                    core.Run();
                }
                Console.WriteLine("[ok] ran 120 frames");

                Bitmap frame = core.FrameBitmap;
                if (frame == null)
                {
                    Console.WriteLine("[warn] no video frame produced");
                }
                else
                {
                    Console.WriteLine(string.Format("[ok] frame bitmap {0}x{1}, pixel format {2}",
                        frame.Width, frame.Height, core.PixelFormatName));

                    string png = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-frame.png");
                    frame.Save(png, ImageFormat.Png);
                    Console.WriteLine("[ok] saved " + png);
                }

                byte[] state = core.Serialize();
                Console.WriteLine("[info] save state size: " + (state == null ? -1 : state.Length));

                if (state != null)
                {
                    for (int i = 0; i < 60; i++) core.Run();
                    bool restored = core.Unserialize(state);
                    for (int i = 0; i < 5; i++) core.Run();
                    Console.WriteLine("[info] savestate round-trip: " + (restored ? "ok" : "FAILED"));
                }

                long sram = core.GetSaveRamSize();
                Console.WriteLine("[info] save ram size: " + sram);

                for (uint id = 0; id <= 3; id++)
                {
                    Console.WriteLine(string.Format("[info] memory[{0}] size = {1}", id, core.GetMemorySize(id)));
                }

                MemoryRegion[] regions = core.MemoryRegions;
                Console.WriteLine("[info] memory map regions: " + regions.Length);
                for (int i = 0; i < regions.Length; i++)
                {
                    Console.WriteLine(string.Format("[info]   {0} @ 0x{1:X8}  {2} bytes",
                        regions[i].Name, regions[i].Address, regions[i].Length));
                }

                for (int i = 0; i < regions.Length; i++)
                {
                    if (regions[i].Name == "EWRAM" && regions[i].Length > 0x2000)
                    {
                        System.IntPtr p = new System.IntPtr((long)regions[i].Pointer + 0x1000);
                        System.Runtime.InteropServices.Marshal.WriteInt32(p, 0x12345678);
                        int v = System.Runtime.InteropServices.Marshal.ReadInt32(p);
                        Console.WriteLine("[info] EWRAM write/read: " + (v == 0x12345678 ? "OK" : "FAILED"));
                        break;
                    }
                }

                if (args.Length >= 3)
                {
                    core.UnloadGame();
                    Console.WriteLine("[ok] unloaded first game");

                    if (!core.LoadGame(args[2]))
                    {
                        Console.WriteLine("[fail] second retro_load_game");
                    }
                    else
                    {
                        for (int i = 0; i < 60; i++) core.Run();
                        Bitmap f2 = core.FrameBitmap;
                        Console.WriteLine("[ok] second game loaded and ran 60 frames");
                        Console.WriteLine("[info] second frame: " + (f2 == null ? "none" : f2.Width + "x" + f2.Height));
                    }
                }

                core.Dispose();
                Console.WriteLine("[ok] disposed");
            }
            catch (Exception ex)
            {
                Console.WriteLine("[error] " + ex);
            }
        }
    }
}
