using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace RetroTool
{
    /// <summary>PS1 区域/BIOS 探针：设 beetle_psx_region 后跑 N 帧，存截图；配合 RETROTOOL_CORE_LOG=1 看选了哪个 BIOS。</summary>
    internal static class Ps1OptProbe
    {
        private static void Main(string[] args)
        {
            if (args.Length < 3)
            {
                Console.WriteLine("usage: Ps1OptProbe <core.dll> <rom> <region:none|ntsc-j|ntsc-u|pal> [frames]");
                return;
            }
            string corePath = args[0];
            string rom = args[1];
            string region = args[2];
            int frames = args.Length > 3 ? int.Parse(args[3]) : 900;
            using (LibretroCore core = new LibretroCore())
            {
                core.UseAudio = false;
                core.Load(corePath);
                if (region != "none")
                {
                    core.SetCoreOption("beetle_psx_region", region);
                }
                core.Init();
                if (!core.LoadGame(rom))
                {
                    Console.WriteLine("[fail] load");
                    return;
                }
                for (int i = 0; i < frames; i++) core.Run();
                Bitmap bmp = core.FrameBitmap;
                Console.WriteLine("core=" + core.CoreName + " frames=" + frames + " bmp=" + (bmp == null ? "null" : bmp.Width + "x" + bmp.Height));
                if (bmp != null)
                {
                    string p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ps1-probe-" + region + ".png");
                    bmp.Save(p, ImageFormat.Png);
                    Console.WriteLine("shot=" + p);
                }
            }
        }
    }
}
