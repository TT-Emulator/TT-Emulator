using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// 探针：给 3DS 核心设置不同的 citra_layout_option / citra_resolution_factor，
    /// 跑几十帧后把核心帧存 PNG，并打印帧尺寸，用来确认“上下两屏”在帧里的实际布局。
    /// 用法：FrameDump.exe &lt;core&gt; &lt;cxi&gt; &lt;layout&gt; &lt;resFactor&gt; &lt;out.png&gt;
    /// </summary>
    internal static class FrameDump
    {
        private static void Main(string[] args)
        {
            if (args.Length < 5)
            {
                Console.WriteLine("usage: FrameDump <core> <cxi> <layout> <resFactor> <out.png>");
                return;
            }

            string corePath = args[0];
            string rom = args[1];
            string layout = args[2];
            string res = args[3];
            string outPng = args[4];

            using (LibretroCore core = new LibretroCore())
            {
                core.Load(corePath);
                core.SaveDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "saves", "Native", "3DS");
                core.SystemDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "system");
                Directory.CreateDirectory(core.SaveDirectory);

                core.SetCoreOption("citra_layout_option", layout);
                core.SetCoreOption("citra_resolution_factor", res);
                core.SetCoreOption("citra_render_3d", "off");

                if (!core.LoadGame(rom)) { Console.WriteLine("load failed"); return; }

                for (int i = 0; i < 90; i++)
                {
                    core.Run();
                    if (core.FrameReady) core.FrameReady = false;
                }

                Console.WriteLine("loaded=True av=" + core.AvInfo.geometry.base_width + "x" + core.AvInfo.geometry.base_height);
                lock (core.FrameLock)
                {
                    Bitmap f = core.FrameBitmap;
                    if (f == null) { Console.WriteLine("frame=null"); return; }
                    Console.WriteLine("frame=" + f.Width + "x" + f.Height);
                    using (Bitmap copy = new Bitmap(f.Width, f.Height, PixelFormat.Format32bppRgb))
                    {
                        using (Graphics g = Graphics.FromImage(copy))
                        {
                            g.DrawImage(f, new Rectangle(0, 0, f.Width, f.Height));
                        }
                        copy.Save(outPng, ImageFormat.Png);
                    }
                }
                Console.WriteLine("saved " + outPng);
            }
        }
    }
}
