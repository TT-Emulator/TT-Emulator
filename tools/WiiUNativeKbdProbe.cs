using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;

namespace RetroTool
{
    /// <summary>
    /// WiiU 原生软键盘（Cemu ImGui）探针，不经过 MainForm：
    ///   - 跑 Zelda WWHD 到“新建存档名字输入”，确认核心导出
    ///     retro_swkbd_native_frames() 随键盘激活递增（imgui 真的画进画面）；
    ///   - 把整帧和 PAD 区域导出成 PNG（肉眼确认 Cemu 原版键盘）；
    ///   - 可选：用 GamePad 触摸指针点击若干归一化坐标（0..1，整帧），
    ///     验证鼠标点键位能输入/提交。
    /// 用法：WiiUNativeKbdProbe.exe &lt;cemu_libretro.dll&gt; &lt;rom&gt; [outDir] [clicks]
    ///   clicks 形如 "0.14,0.59;0.85,0.82"，坐标是 PAD 画面内的 0..1（不是整帧）；
    ///   每个分号分隔一项 = 一次点击。探针按当前帧的 PAD 矩形换算成整帧指针坐标。
    /// </summary>
    internal static class WiiUNativeKbdProbe
    {
        private static readonly StringBuilder Log = new StringBuilder();
        private static LibretroCore _core;

        private static void Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("usage: WiiUNativeKbdProbe <core.dll> <rom> [outDir] [x,y;x,y...]");
                return;
            }
            string outDir = args.Length > 2 && args[2].Length > 0
                ? args[2]
                : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wiiu-native-kbd");
            Directory.CreateDirectory(outDir);
            string clickSpec = args.Length > 3 ? args[3] : "";

            _core = new LibretroCore();
            _core.CoreMessage += delegate(string msg) { Log.AppendLine("[core] " + msg); };
            try
            {
                _core.Load(Path.GetFullPath(args[0]));
                _core.Platform = RetroPlatform.WiiU;
                _core.SaveDirectory = Path.Combine(Path.GetTempPath(), "rt-wiiu-native-kbd-save");
                _core.Init();
                // Both (Full)：电视在左、PAD 原生 854x480 在右，一帧里能同时看到
                _core.SetCoreOption("cemu_number_of_screen_layouts", "1");
                _core.SetCoreOption("cemu_screen_layout1", "Both (Full)");
                _core.SetCoreOption("cemu_next_screen_layout_button", "Disabled");

                bool loaded = _core.LoadGame(Path.GetFullPath(args[1]));
                Log.AppendLine("loaded=" + loaded + " hw=" + _core.HwRenderRequested);
                if (!loaded)
                {
                    Finish(outDir, 1);
                    return;
                }

                const int kMaxFrames = 4500;
                const int kMaxActiveFrames = 900;
                bool reached = false;
                int reachedAt = -1;
                int nativeAtActivate = 0;
                int activeFrames = 0;

                for (int i = 0; i < kMaxFrames; i++)
                {
                    bool active = false;
                    try { active = _core.SoftwareKeyboardActive; } catch { }
                    if (active)
                    {
                        if (!reached)
                        {
                            reached = true;
                            reachedAt = i;
                            // 头一帧 imgui 后端/字体才建起来，多跑几帧再看计数
                            for (int k = 0; k < 6; k++) _core.Run();
                            nativeAtActivate = _core.SoftwareKeyboardNativeFrames;
                            Log.AppendLine("kbd active at frame=" + i + " nativeFrames=" + nativeAtActivate);
                            Save("kbd-before.png", outDir, true);
                            if (clickSpec.Length > 0) RunClicks(clickSpec, outDir);
                        }
                        else
                        {
                            _core.Run();
                        }
                        activeFrames++;
                        // 键盘关掉说明点击/回车被游戏接受
                        if (i > reachedAt + 4 && !_core.SoftwareKeyboardActive)
                        {
                            Log.AppendLine("kbd closed " + (i - reachedAt) + " frames after activation");
                            break;
                        }
                        if (activeFrames > kMaxActiveFrames)
                        {
                            Log.AppendLine("kbd still active after " + activeFrames + " frames, stopping");
                            break;
                        }
                        continue;
                    }
                    // 每 60 帧按一次 A：标题 / Press Any Button / 存档选择都靠它推进
                    if (i % 60 == 30) _core.SetButton(0, 8, true);
                    else if (i % 60 == 32) _core.SetButton(0, 8, false);
                    _core.Run();
                    if (reached) break;
                }

                if (!reached)
                {
                    Log.AppendLine("FAIL: software keyboard never became active");
                    Save("no-kbd.png", outDir, false);
                    Finish(outDir, 3);
                    return;
                }

                // 点击后再给游戏几帧把输入画出来，然后收尾
                for (int k = 0; k < 20; k++) _core.Run();
                int nativeAtEnd = _core.SoftwareKeyboardNativeFrames;
                bool stillActive = _core.SoftwareKeyboardActive;
                Log.AppendLine("nativeFrames end=" + nativeAtEnd +
                    " grew=" + (nativeAtEnd - nativeAtActivate) +
                    " stillActive=" + stillActive);
                Save("kbd-after.png", outDir, true);

                Size fs = _core.FrameSize;
                Log.AppendLine("frame=" + fs.Width + "x" + fs.Height);
                bool ok = nativeAtEnd > nativeAtActivate;
                Log.AppendLine(ok ? "RESULT: PASS (native keyboard drawn)" : "RESULT: FAIL (native frames did not grow)");
                Finish(outDir, ok ? 0 : 4);
            }
            catch (Exception ex)
            {
                Log.AppendLine("EX " + ex.GetType().Name + ": " + ex.Message);
                try { if (_core != null) _core.Dispose(); } catch { }
                File.WriteAllText(Path.Combine(outDir, "wiiu-native-kbd-probe.txt"), Log.ToString(), Encoding.UTF8);
                Console.Write(Log.ToString());
                Environment.ExitCode = 2;
            }
        }

        /// <summary>按 PAD 画面内归一化坐标依次点击；每一项 = 悬停 → 按下 → 抬起。</summary>
        private static void RunClicks(string spec, string outDir)
        {
            string[] items = spec.Split(';');
            for (int n = 0; n < items.Length; n++)
            {
                string item = items[n].Trim();
                if (item.Length == 0) continue;
                string[] xy = item.Split(',');
                if (xy.Length != 2) continue;
                double fx, fy;
                if (!double.TryParse(xy[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out fx)) continue;
                if (!double.TryParse(xy[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out fy)) continue;

                // PAD 反画面内坐标 → 整帧坐标（BothFull 下 PAD 在右侧、垂直居中）
                int frameW = 1, frameH = 1;
                Rectangle pad = Rectangle.Empty;
                lock (_core.FrameLock)
                {
                    Bitmap frame = _core.FrameBitmap;
                    if (frame != null)
                    {
                        frameW = frame.Width;
                        frameH = frame.Height;
                        pad = ScreenGeometry.WiiUPadRect(frame);
                    }
                }
                if (pad.Width < 2 || pad.Height < 2)
                {
                    Log.AppendLine("click " + n + " skipped: no PAD rectangle");
                    continue;
                }
                int px = pad.X + (int)Math.Round(fx * (pad.Width - 1));
                int py = pad.Y + (int)Math.Round(fy * (pad.Height - 1));
                int nx = (int)Math.Round((double)px / frameW * 65534.0 - 32767.0);
                int ny = (int)Math.Round((double)py / frameH * 65534.0 - 32767.0);

                _core.SetPointer(nx, ny, false);
                _core.Run();
                _core.Run();
                _core.SetPointer(nx, ny, true);
                _core.Run();
                _core.Run();
                _core.Run();
                _core.SetPointer(nx, ny, false);
                // 松开后多跑几帧：ImGui 在 GPU 线程里处理按键，游戏下一帧才把字符
                // 画进输入框，截图要等它落下来。
                for (int k = 0; k < 8; k++) _core.Run();
                Thread.Sleep(30);
                Log.AppendLine("click " + n + " at " + fx.ToString("0.000") + "," + fy.ToString("0.000") +
                    " nativeFrames=" + _core.SoftwareKeyboardNativeFrames +
                    " active=" + _core.SoftwareKeyboardActive);
                Save("click" + n + ".png", outDir, true);
            }
        }

        private static void Save(string name, string outDir, bool cropPad)
        {
            Bitmap frame = null;
            lock (_core.FrameLock)
            {
                if (_core.FrameBitmap != null) frame = (Bitmap)_core.FrameBitmap.Clone();
            }
            if (frame == null) return;
            try
            {
                frame.Save(Path.Combine(outDir, name), ImageFormat.Png);
                if (cropPad)
                {
                    Rectangle pad = ScreenGeometry.WiiUPadRect(frame);
                    if (pad.Width > 2 && pad.Height > 2)
                    {
                        using (Bitmap dst = new Bitmap(pad.Width, pad.Height, PixelFormat.Format32bppArgb))
                        {
                            using (Graphics g = Graphics.FromImage(dst))
                                g.DrawImage(frame, new Rectangle(0, 0, pad.Width, pad.Height), pad, GraphicsUnit.Pixel);
                            dst.Save(Path.Combine(outDir, Path.GetFileNameWithoutExtension(name) + "-pad.png"), ImageFormat.Png);
                        }
                    }
                }
            }
            finally
            {
                frame.Dispose();
            }
        }

        private static void Finish(string outDir, int code)
        {
            try { if (_core != null) _core.Dispose(); } catch { }
            File.WriteAllText(Path.Combine(outDir, "wiiu-native-kbd-probe.txt"), Log.ToString(), Encoding.UTF8);
            Console.Write(Log.ToString());
            Environment.ExitCode = code;
        }
    }
}
