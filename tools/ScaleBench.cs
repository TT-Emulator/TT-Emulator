using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace RetroTool
{
    /// <summary>测量 330×240 → 2300×1770 放大绘制各方案耗时（定位 SS 大窗口卡顿）。</summary>
    internal static class ScaleBench
    {
        private static double TimeIt(int n, Action a)
        {
            a(); // 预热
            Stopwatch sw = Stopwatch.StartNew();
            for (int i = 0; i < n; i++) a();
            sw.Stop();
            return sw.Elapsed.TotalMilliseconds / n;
        }

        private static void Main(string[] args)
        {
            int sw = 330, sh = 240;
            int tw = args.Length > 0 ? int.Parse(args[0]) : 2287;
            int th = args.Length > 1 ? int.Parse(args[1]) : 1769;
            Console.WriteLine("source " + sw + "x" + sh + " -> " + tw + "x" + th);

            using (Bitmap src = new Bitmap(sw, sh, PixelFormat.Format32bppRgb))
            using (Bitmap dst = new Bitmap(tw, th, PixelFormat.Format32bppRgb))
            using (Graphics g = Graphics.FromImage(src))
            {
                g.Clear(Color.DarkSlateBlue);
                Rectangle full = new Rectangle(0, 0, tw, th);

                foreach (InterpolationMode mode in new[] { InterpolationMode.Bilinear, InterpolationMode.NearestNeighbor })
                {
                    using (Graphics t = Graphics.FromImage(dst))
                    {
                        t.InterpolationMode = mode;
                        t.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        t.CompositingMode = CompositingMode.SourceOver;
                        Console.WriteLine("GDI+ " + mode + " SourceOver = " + TimeIt(10, delegate { t.DrawImage(src, full); }).ToString("0.0") + " ms");
                    }
                    using (Graphics t = Graphics.FromImage(dst))
                    {
                        t.InterpolationMode = mode;
                        t.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        t.CompositingMode = CompositingMode.SourceCopy;
                        Console.WriteLine("GDI+ " + mode + " SourceCopy = " + TimeIt(10, delegate { t.DrawImage(src, full); }).ToString("0.0") + " ms");
                    }
                }

                /* StretchDIBits：源像素先拷到缓冲 */
                BitmapData bd = src.LockBits(new Rectangle(0, 0, sw, sh), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                byte[] buf = new byte[bd.Stride * sh];
                for (int y = 0; y < sh; y++)
                    System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), buf, y * bd.Stride, bd.Stride);
                src.UnlockBits(bd);

                using (Graphics t = Graphics.FromImage(dst))
                {
                    IntPtr hdc = t.GetHdc();
                    foreach (int mode in new[] { 1 /*COLORONCOLOR*/, 4 /*HALFTONE*/ })
                    {
                        Native.SetStretchBltMode(hdc, mode);
                        BITMAPINFO bi = new BITMAPINFO();
                        bi.bmiHeader.biSize = 40;
                        bi.bmiHeader.biWidth = sw;
                        bi.bmiHeader.biHeight = -sh;
                        bi.bmiHeader.biPlanes = 1;
                        bi.bmiHeader.biBitCount = 32;
                        bi.bmiHeader.biCompression = 0;
                        Console.WriteLine("StretchDIBits mode=" + mode + " = " + TimeIt(10, delegate
                        {
                            Native.StretchDIBits(hdc, 0, 0, tw, th, 0, 0, sw, sh, buf, ref bi, 0, 0x00CC0020);
                        }).ToString("0.0") + " ms");
                    }
                    t.ReleaseHdc(hdc);
                }
            }
        }
    }

    internal static class Native
    {
        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        public static extern int SetStretchBltMode(IntPtr hdc, int mode);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        public static extern int StretchDIBits(IntPtr hdc, int xDest, int yDest, int wDest, int hDest,
            int xSrc, int ySrc, int wSrc, int hSrc, byte[] bits, ref BITMAPINFO bmi, uint usage, uint rop);
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    internal struct BITMAPINFOHEADER
    {
        public int biSize;
        public int biWidth;
        public int biHeight;
        public short biPlanes;
        public short biBitCount;
        public int biCompression;
        public int biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public int biClrUsed;
        public int biClrImportant;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    internal struct BITMAPINFO
    {
        public BITMAPINFOHEADER bmiHeader;
        public int bmiColors;
    }
}
