using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// PSP（PPSSPP libretro）接入探针：不经过 MainForm，直接 LibretroCore 加载核心/内容，
    /// 逐帧报告 AV 尺寸、HW 渲染状态、GL 信息、帧位图、存档/状态大小。
    /// 用法：PspProbe.exe &lt;core.dll&gt; &lt;game|pbp|iso&gt; [frames] [--shot out.png]
    /// </summary>
    internal static class PspProbe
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
                Console.WriteLine("usage: PspProbe <core.dll> <content> [frames] [--shot out.png]");
                return;
            }

            int frames = 120;
            string shot = null;
            bool doState = false;
            bool pressSave = false;
            bool pressLoad = false;
            for (int i = 2; i < args.Length; i++)
            {
                if (args[i] == "--shot" && i + 1 < args.Length) shot = args[++i];
                else if (args[i] == "--state") doState = true;
                else if (args[i] == "--press-save") pressSave = true;
                else if (args[i] == "--press-load") pressLoad = true;
                else int.TryParse(args[i], out frames);
            }

            LibretroCore core = new LibretroCore();
            core.CoreMessage += delegate(string msg) { W("[core] " + msg); };

            try
            {
                core.Load(Path.GetFullPath(args[0]));
                core.SaveDirectory = Path.Combine(Path.GetTempPath(), "rt-psp-save");
                /* PSP 用 JIT 才跑得动；PPSSPP libretro 默认为了兼容把 CPU 设成解释器。
                   分辨率必须显式给：核心拿不到 ppsspp_internal_resolution 时内部值是 0，
                   AV 变成 0x0，GPU 上下文按 0 尺寸建，启动会卡死。 */
                core.SetCoreOption("ppsspp_cpu_core", "JIT");
                core.SetCoreOption("ppsspp_internal_resolution", "480x272");
                core.SetCoreOption("ppsspp_backend", "opengl");
                core.SetCoreOption("ppsspp_cropto16x9", "disabled");
                core.SetCoreOption("ppsspp_frameskip", "disabled");
                core.SetCoreOption("ppsspp_auto_frameskip", "disabled");
                core.Init();
                W("core=" + core.CoreName + " version=" + core.CoreVersion);

                bool loaded = core.LoadGame(Path.GetFullPath(args[1]));
                W("loaded=" + loaded + " hwRequested=" + core.HwRenderRequested);
                if (!loaded) return;

                W("av=" + core.AvInfo.geometry.base_width + "x" + core.AvInfo.geometry.base_height +
                  " max=" + core.AvInfo.geometry.max_width + "x" + core.AvInfo.geometry.max_height +
                  " fps=" + core.AvInfo.timing.fps.ToString("0.000") +
                  " rate=" + core.AvInfo.timing.sample_rate);
                W("pixelFormat=" + core.PixelFormatName);

                for (int i = 1; i <= frames; i++)
                {
                    if (pressSave && i >= 150 && i < 420)
                    {
                        /* PSP × = libretro B。savedata 对话框要“开框 + 确认”，所以周期性按。 */
                        core.SetButton(0, ((i - 150) % 60) < 12);
                    }
                    if (pressLoad && i >= 150 && i < 420)
                    {
                        /* PSP ○ = libretro A。savedata 读档同样要开框 + 确认。 */
                        core.SetButton(8, ((i - 150) % 60) < 12);
                    }
                    core.Run();
                    if (i == 1 || i == 2 || i == 5 || i == 10 || i % 30 == 0 || i == frames)
                    {
                        Bitmap bmp = core.FrameBitmap;
                        W("frame " + i + ": hw=" + core.HwRenderRequested + " gl=" + core.GlInfo +
                          " bmp=" + (bmp == null ? "(null)" : bmp.Width + "x" + bmp.Height) +
                          " av=" + core.AvInfo.geometry.base_width + "x" + core.AvInfo.geometry.base_height +
                          " frameMs=" + core.MaxFrameMs.ToString("0.0"));
                    }
                }

                W("serializeSize=" + core.SerializeSize);
                string saveRoot = Path.Combine(Path.GetTempPath(), "rt-psp-save");
                if (Directory.Exists(saveRoot))
                {
                    int n = 0;
                    foreach (string f in Directory.GetFiles(saveRoot, "*", SearchOption.AllDirectories))
                    {
                        W("savefile: " + f.Substring(saveRoot.Length).TrimStart('\\') + " " + new FileInfo(f).Length + " B");
                        n++;
                    }
                    if (n == 0) W("savefile: (目录存在但没有文件)");
                }
                else
                {
                    W("savefile: (没有存档目录)");
                }
                if (doState)
                {
                    System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                    byte[] s1 = core.Serialize();
                    sw.Stop();
                    W("state: serialize " + (s1 == null ? "FAILED" : s1.Length + " B") + " in " + sw.ElapsedMilliseconds + " ms");
                    if (s1 != null)
                    {
                        for (int i = 0; i < 5; i++) core.Run();
                        sw.Restart();
                        bool ok = core.Unserialize(s1);
                        sw.Stop();
                        W("state: unserialize " + ok + " in " + sw.ElapsedMilliseconds + " ms");
                        byte[] s2 = core.Serialize();
                        bool same = s2 != null && s2.Length == s1.Length;
                        if (same)
                        {
                            for (int i = 0; i < s1.Length; i++)
                            {
                                if (s1[i] != s2[i]) { same = false; break; }
                            }
                        }
                        W("state: roundtrip " + (same ? "IDENTICAL" : "DIFFERS") +
                          " (after restore " + (s2 == null ? "null" : s2.Length + " B") + ")");
                        for (int i = 0; i < 10; i++) core.Run();
                        W("state: after restore run 10 -> bmp=" +
                          (core.FrameBitmap == null ? "(null)" : core.FrameBitmap.Width + "x" + core.FrameBitmap.Height));
                    }
                }
                W("audio=" + core.AudioStats());
                W("frameCount=" + core.FrameCount);

                Bitmap last = core.FrameBitmap;
                if (last != null && shot != null)
                {
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(shot)));
                        lock (core.FrameLock) last.Save(shot, ImageFormat.Png);
                        W("shot=" + shot);
                    }
                    catch (Exception ex) { W("shot failed: " + ex.Message); }
                }
            }
            catch (Exception ex)
            {
                W("EX " + ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                try { File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "psp-probe.txt"), Log.ToString(), Encoding.UTF8); } catch { }
                Console.Write(Log.ToString());
                try { core.Dispose(); } catch (Exception ex) { Console.WriteLine("dispose ex: " + ex.Message); }
            }
        }
    }
}
