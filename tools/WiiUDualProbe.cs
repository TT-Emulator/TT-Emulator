using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// WiiU 双屏/输入探针（不经过 MainForm）：
    ///   - 核心是否导出 retro_set_screen_layout；
    ///   - Both (Full) 合帧的实际尺寸；
    ///   - 电视/PAD 两块区域能否分别导出成 PNG；
    ///   - 6 轴 sensor 接口是否真的被核心启用；
    ///   - 麦克风接口是否被核心请求。
    /// 用法：WiiUDualProbe.exe &lt;cemu_libretro.dll&gt; &lt;rom&gt; [frames] [outDir]
    /// </summary>
    internal static class WiiUDualProbe
    {
        private static readonly StringBuilder Log = new StringBuilder();
        private static bool _micRequested;

        private static void Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("usage: WiiUDualProbe <core.dll> <rom> [frames] [outDir]");
                return;
            }
            int frames = args.Length > 2 ? int.Parse(args[2]) : 90;
            string outDir = args.Length > 3 ? args[3] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wiiu-dual");
            Directory.CreateDirectory(outDir);

            LibretroCore core = new LibretroCore();
            core.CoreMessage += delegate(string msg)
            {
                Log.AppendLine("[core] " + msg);
                if (msg.IndexOf("microphone", StringComparison.OrdinalIgnoreCase) >= 0) _micRequested = true;
            };
            try
            {
                core.Load(Path.GetFullPath(args[0]));
                core.Platform = RetroPlatform.WiiU;
                core.SaveDirectory = Path.Combine(Path.GetTempPath(), "rt-wiiu-dual-save");
                core.Init();
                core.SetCoreOption("cemu_number_of_screen_layouts", "1");
                core.SetCoreOption("cemu_screen_layout1", "Both (Full)");
                core.SetCoreOption("cemu_next_screen_layout_button", "Disabled");
                core.SetCoreOption("cemu_gamepad_motion", "enabled");
                core.MicrophoneSource = LibretroCore.MicSource.Static;
                core.SetMotion(0f, -1f, 0f, 0f, 0f, 0f);

                bool loaded = core.LoadGame(Path.GetFullPath(args[1]));
                Log.AppendLine("loaded=" + loaded + " layoutSwitch=" + core.SupportsScreenLayoutSwitch +
                    " hw=" + core.HwRenderRequested);
                if (!loaded)
                {
                    Finish(core, outDir, 1);
                    return;
                }
                // 先跑几帧让日志/渲染器就绪，再运行时直切：Both -> TV -> Both。
                for (int i = 0; i < 30; i++) core.Run();
                Log.AppendLine("both frame=" + core.FrameSize.Width + "x" + core.FrameSize.Height);
                Log.AppendLine("set tv=" + core.SetScreenLayout(0));
                for (int i = 0; i < 30; i++) core.Run();
                Log.AppendLine("tv-only frame=" + core.FrameSize.Width + "x" + core.FrameSize.Height);
                Log.AppendLine("set both=" + core.SetScreenLayout(5));

                for (int i = 0; i < frames; i++)
                {
                    // 每 60 帧点一下 A，标题/Press Any Button 能往下走，方便截到实机画面。
                    if (i % 60 == 30) core.SetButton(0, 8, true);
                    else if (i % 60 == 32) core.SetButton(0, 8, false);
                    // 每 300 帧按一次 Start：名字输入用账号 Mii 名接受，能过掉软键盘。
                    if (i % 300 == 250) core.SetButton(0, 3, true);
                    else if (i % 300 == 253) core.SetButton(0, 3, false);
                    core.Run();
                }

                Size fs = core.FrameSize;
                Log.AppendLine("frames=" + frames + " frame=" + fs.Width + "x" + fs.Height +
                    " av=" + core.AvInfo.geometry.base_width + "x" + core.AvInfo.geometry.base_height +
                    " fps=" + core.AvInfo.timing.fps.ToString("0.00"));
                Log.AppendLine("sensor accel=" + core.SensorAccelEnabled + " gyro=" + core.SensorGyroEnabled +
                    " calls=" + core.SensorGetCalls);
                Log.AppendLine("mic interface provided=" + core.MicInterfaceProvided);

                Bitmap frame = null;
                lock (core.FrameLock)
                {
                    if (core.FrameBitmap != null) frame = (Bitmap)core.FrameBitmap.Clone();
                }
                if (frame != null)
                {
                    Rectangle tv = ScreenGeometry.WiiUTvRect(frame);
                    Rectangle pad = ScreenGeometry.WiiUPadRect(frame);
                    Log.AppendLine("tv=" + tv + " pad=" + pad);
                    SaveCrop(frame, tv, Path.Combine(outDir, "tv.png"));
                    SaveCrop(frame, pad, Path.Combine(outDir, "pad.png"));
                    frame.Save(Path.Combine(outDir, "both.png"), ImageFormat.Png);
                    Log.AppendLine("saved both/tv/pad.png");
                }
                Finish(core, outDir, 0);
            }
            catch (Exception ex)
            {
                Log.AppendLine("EX " + ex.GetType().Name + ": " + ex.Message);
                try { core.Dispose(); } catch { }
                File.WriteAllText(Path.Combine(outDir, "wiiu-dual-probe.txt"), Log.ToString(), Encoding.UTF8);
                Console.Write(Log.ToString());
                Environment.ExitCode = 2;
            }
        }

        private static void SaveCrop(Bitmap src, Rectangle rect, string path)
        {
            if (rect.Width < 2 || rect.Height < 2) return;
            using (Bitmap dst = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(dst)) g.DrawImage(src, new Rectangle(0, 0, rect.Width, rect.Height), rect, GraphicsUnit.Pixel);
                dst.Save(path, ImageFormat.Png);
            }
        }

        private static void Finish(LibretroCore core, string outDir, int code)
        {
            try { core.Dispose(); } catch { }
            File.WriteAllText(Path.Combine(outDir, "wiiu-dual-probe.txt"), Log.ToString(), Encoding.UTF8);
            Console.Write(Log.ToString());
            Environment.ExitCode = code;
        }
    }
}
