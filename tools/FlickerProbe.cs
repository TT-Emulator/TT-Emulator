using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// 闪烁定量探针（独立进程，不进游戏进程）。
    ///
    /// 为什么不用 Graphics.CopyFromScreen：实测它的采样率正好被锁在 **60.0 次/秒**，
    /// 与 60Hz 的绘制节拍同频 → 采样相位固定，黑闪帧会整批漏掉（第一次测出来 0 黑帧就是这个原因）。
    ///
    /// 这里直接从**窗口 DC**（GetDC(hwnd) + BitBlt 到内存 DIB）读那块"窗口表面"当前内容，
    /// 不经过 DWM 合成、不受垂直同步约束 → 能采到几百~上千次/秒，任意相位。
    /// 判据：每帧算一次平均亮度，统计"稳定段里 < 中位数 50% 的帧"占比（= 黑闪占比）。
    ///
    /// 用法：
    ///   FlickerProbe.exe &lt;进程名或pid&gt; [--secs 5] [--w 320] [--h 200] [--out 目录]
    /// </summary>
    internal static class FlickerProbe
    {
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out RECT r);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hWnd, ref POINT p);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int w, int h);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
        [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr hdc, IntPtr bmp, uint start, uint lines, byte[] bits, ref BITMAPINFO bmi, uint usage);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            public uint bmiColors;
        }

        private static Process Find(string target)
        {
            int pid;
            if (int.TryParse(target, out pid))
            {
                try { return Process.GetProcessById(pid); } catch { return null; }
            }
            foreach (Process p in Process.GetProcessesByName(target))
            {
                if (p.MainWindowHandle != IntPtr.Zero) return p;
            }
            return null;
        }

        /// <summary>抓一次窗口客户区中心区域的 32bpp 像素，算平均亮度。</summary>
        private static double CaptureLuma(IntPtr hwnd, IntPtr srcDc, IntPtr memDc, IntPtr memBmp, int w, int h,
            int offX, int offY, byte[] bits, ref BITMAPINFO bmi)
        {
            /* 纯 SRCCOPY：不要 CAPTUREBLT —— 它会强制把光标/分层窗口一起搬，
               实测会让用户看到光标和分层窗口闪烁，而且会污染我们要测的窗口内容。 */
            if (!BitBlt(memDc, 0, 0, w, h, srcDc, offX, offY, 0x00CC0020))
                return -1;
            bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            bmi.bmiHeader.biWidth = w;
            bmi.bmiHeader.biHeight = -h;
            bmi.bmiHeader.biPlanes = 1;
            bmi.bmiHeader.biBitCount = 32;
            bmi.bmiHeader.biCompression = 0;
            if (GetDIBits(memDc, memBmp, 0, (uint)h, bits, ref bmi, 0) == 0) return -1;
            double sum = 0;
            long n = 0;
            for (int y = 0; y < h; y += 2)
            {
                int row = y * w * 4;
                for (int x = 0; x < w * 4; x += 16)
                {
                    sum += 0.114 * bits[row + x] + 0.587 * bits[row + x + 1] + 0.299 * bits[row + x + 2];
                    n++;
                }
            }
            return n > 0 ? sum / n : -1;
        }

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.WriteLine("usage: FlickerProbe <processName|pid> [--secs 5] [--w 320] [--h 200] [--out DIR] [--montage DIR]");
                return 1;
            }
            double secs = 5;
            int w = 320, h = 200;
            string outDir = null;
            string montageDir = null;
            int forceX = -1, forceY = -1;
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == "--secs" && i + 1 < args.Length) double.TryParse(args[i + 1], out secs);
                else if (args[i] == "--w" && i + 1 < args.Length) int.TryParse(args[i + 1], out w);
                else if (args[i] == "--h" && i + 1 < args.Length) int.TryParse(args[i + 1], out h);
                else if (args[i] == "--out" && i + 1 < args.Length) outDir = args[i + 1];
                else if (args[i] == "--montage" && i + 1 < args.Length) montageDir = args[i + 1];
                else if (args[i] == "--at" && i + 1 < args.Length) { string[] xy = args[i + 1].Split(','); if (xy.Length == 2) { int.TryParse(xy[0], out forceX); int.TryParse(xy[1], out forceY); } }
            }
            Process p = null;
            for (int t = 0; t < 40 && p == null; t++)
            {
                p = Find(args[0]);
                if (p == null) System.Threading.Thread.Sleep(250);
            }
            if (p == null) { Console.WriteLine("no window for " + args[0]); return 2; }
            IntPtr hwnd = p.MainWindowHandle;
            RECT rc;
            GetClientRect(hwnd, out rc);
            int cw = rc.Right - rc.Left, ch = rc.Bottom - rc.Top;
            if (cw < 64 || ch < 64) { Console.WriteLine("client too small: " + cw + "x" + ch); return 3; }
            if (w > cw - 20) w = Math.Max(64, cw - 20);
            if (h > ch - 20) h = Math.Max(64, ch - 20);
            int offX = forceX >= 0 ? forceX : (cw - w) / 2, offY = forceY >= 0 ? forceY : (ch - h) / 2;
            IntPtr srcDc = GetDC(hwnd);
            if (srcDc == IntPtr.Zero) { Console.WriteLine("GetDC failed"); return 4; }
            IntPtr memDc = CreateCompatibleDC(srcDc);
            IntPtr memBmp = CreateCompatibleBitmap(srcDc, w, h);
            IntPtr old = SelectObject(memDc, memBmp);
            byte[] bits = new byte[w * h * 4];
            BITMAPINFO bmi = new BITMAPINFO();

            Console.WriteLine(string.Format("target client={0}x{1} probe={2}x{3}@{4},{5} secs={6}", cw, ch, w, h, offX, offY, secs));

            /* 蒙太奇模式：每次只抓一条 320×6 的横条（很快），把每一帧的中间一行按时间顺序拼成一张图。
               闪烁/撕裂在图上就是"横条纹"——一眼能看出来，比数字更直观。 */
            if (montageDir != null)
            {
                int mw = 320, mh = 6;
                if (mw > cw - 20) mw = Math.Max(64, cw - 20);
                int mx = (cw - mw) / 2, my = (ch - mh) / 2 - ch / 6;
                byte[] strip = new byte[mw * mh * 4];
                BITMAPINFO smi = new BITMAPINFO();
                List<int> rows = new List<int>();
                List<double> ls = new List<double>();
                System.Diagnostics.Stopwatch mw2 = System.Diagnostics.Stopwatch.StartNew();
                List<byte[]> rowPixel = new List<byte[]>();
                while (mw2.Elapsed.TotalSeconds < secs && rowPixel.Count < 1200)
                {
                    smi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
                    smi.bmiHeader.biWidth = mw;
                    smi.bmiHeader.biHeight = -mh;
                    smi.bmiHeader.biPlanes = 1;
                    smi.bmiHeader.biBitCount = 32;
                    smi.bmiHeader.biCompression = 0;
                    if (!BitBlt(memDc, 0, 0, mw, mh, srcDc, mx, my, 0x00CC0020)) continue;
                    if (GetDIBits(memDc, memBmp, 0, (uint)mh, strip, ref smi, 0) == 0) continue;
                    int mid = (mh / 2) * mw * 4;
                    byte[] row = new byte[mw * 4];
                    Buffer.BlockCopy(strip, mid, row, 0, mw * 4);
                    rowPixel.Add(row);
                    double s = 0;
                    for (int x = 0; x < mw * 4; x += 8) s += 0.114 * row[x] + 0.587 * row[x + 1] + 0.299 * row[x + 2];
                    ls.Add(s / (mw / 2.0));
                }
                double el2 = mw2.Elapsed.TotalSeconds;
                if (rowPixel.Count > 4)
                {
                    Directory.CreateDirectory(montageDir);
                    int n = Math.Min(rowPixel.Count, 600);
                    using (Bitmap mon = new Bitmap(mw, n, PixelFormat.Format32bppRgb))
                    {
                        BitmapData bd = mon.LockBits(new Rectangle(0, 0, mw, n), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                        for (int y = 0; y < n; y++)
                            Marshal.Copy(rowPixel[y], 0, IntPtr.Add(bd.Scan0, y * bd.Stride), mw * 4);
                        mon.UnlockBits(bd);
                        mon.Save(Path.Combine(montageDir, "montage.png"), ImageFormat.Png);
                    }
                    double mn = ls[0], mxx = ls[0], sum2 = 0;
                    foreach (double v in ls) { if (v < mn) mn = v; if (v > mxx) mxx = v; sum2 += v; }
                    List<double> so = new List<double>(ls);
                    so.Sort();
                    double med = so[so.Count / 2];
                    int dark2 = 0;
                    foreach (double v in ls) if (v < med * 0.5) dark2++;
                    Console.WriteLine(string.Format("montage rows={0} rate={1:0}/s luma median={2:0.0} min={3:0.0} max={4:0.0} dark(<50%median)={5}",
                        n, n / Math.Max(0.001, el2), med, mn, mxx, dark2));
                    Console.WriteLine("montage saved: " + Path.Combine(montageDir, "montage.png"));
                }
                SelectObject(memDc, old); DeleteObject(memBmp); DeleteDC(memDc); ReleaseDC(hwnd, srcDc);
                return 0;
            }
            List<double> lumas = new List<double>();
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            /* 只留"最亮"和"最暗"两帧的原始像素：闪白/闪黑各自长什么样，一眼就能看到 */
            byte[] brightRaw = new byte[w * h * 4];
            byte[] worstRaw = new byte[w * h * 4];
            double brightLuma = -1, worstLuma = 1e9;
            int brightAt = -1, worstAt = -1, sampleIndex = 0;
            while (sw.Elapsed.TotalSeconds < secs)
            {
                double l = CaptureLuma(hwnd, srcDc, memDc, memBmp, w, h, offX, offY, bits, ref bmi);
                if (l >= 0)
                {
                    lumas.Add(l);
                    if (l > brightLuma) { brightLuma = l; brightAt = sampleIndex; Buffer.BlockCopy(bits, 0, brightRaw, 0, bits.Length); }
                    if (l < worstLuma) { worstLuma = l; worstAt = sampleIndex; Buffer.BlockCopy(bits, 0, worstRaw, 0, bits.Length); }
                }
                sampleIndex++;
            }
            double elapsed = sw.Elapsed.TotalSeconds;
            if (lumas.Count == 0) { Console.WriteLine("no samples"); return 5; }
            List<double> sorted = new List<double>(lumas);
            sorted.Sort();
            double median = sorted[sorted.Count / 2];
            double min = sorted[0], max = sorted[sorted.Count - 1];
            double sum = 0; foreach (double v in lumas) sum += v;
            /* 只看稳定段：从第一帧达到中位数 85% 开始（跳过加载/淡入） */
            int firstNormal = 0;
            for (int i = 0; i < lumas.Count; i++) if (lumas[i] >= median * 0.85) { firstNormal = i; break; }
            int steady = 0, dark = 0;
            StringBuilder tl = new StringBuilder();
            for (int i = firstNormal; i < lumas.Count; i++)
            {
                steady++;
                if (lumas[i] < median * 0.5) dark++;
                if (tl.Length < 120)
                {
                    double r = median > 0.5 ? lumas[i] / median : 1.0;
                    tl.Append(r < 0.5 ? '0' : (r < 0.85 ? '.' : '1'));
                }
            }
            Console.WriteLine(string.Format("samples={0} rate={1:0} /s median={2:0.0} min={3:0.0} max={4:0.0} mean={5:0.0}",
                lumas.Count, lumas.Count / Math.Max(0.001, elapsed), median, min, max, sum / lumas.Count));
            Console.WriteLine(string.Format("steady={0} dark={1} ({2:0.0}%)", steady, dark, 100.0 * dark / Math.Max(1, steady)));
            Console.WriteLine("timeline(1=正常 .=略暗 0=黑)=" + tl);
            /* 亮度直方图（10 档）：闪白/闪黑各占多少，一眼看清 */
            {
                StringBuilder hs = new StringBuilder("histogram=");
                int[] buckets = new int[10];
                for (int i = 0; i < lumas.Count; i++)
                {
                    int b = (int)(lumas[i] / 25.6);
                    if (b < 0) b = 0;
                    if (b > 9) b = 9;
                    buckets[b]++;
                }
                for (int b = 0; b < 10; b++) hs.Append(b * 25 + "-" + (b * 25 + 25) + ":" + buckets[b].ToString() + " ");
                Console.WriteLine(hs.ToString());
            }
            if (outDir != null)
            {
                try
                {
                    Directory.CreateDirectory(outDir);
                    SaveRaw(brightRaw, w, h, Path.Combine(outDir, "brightest.png"), brightLuma, brightAt);
                    SaveRaw(worstRaw, w, h, Path.Combine(outDir, "darkest.png"), worstLuma, worstAt);
                }
                catch (Exception ex) { Console.WriteLine("shot failed: " + ex.Message); }
            }
            SelectObject(memDc, old);
            DeleteObject(memBmp);
            DeleteDC(memDc);
            ReleaseDC(hwnd, srcDc);
            return 0;
        }

        private static void SaveRaw(byte[] raw, int w, int h, string path, double luma, int at)
        {
            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb))
            {
                BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                for (int y = 0; y < h; y++)
                    Marshal.Copy(raw, y * w * 4, IntPtr.Add(bd.Scan0, y * bd.Stride), w * 4);
                bmp.UnlockBits(bd);
                bmp.Save(path, ImageFormat.Png);
            }
            Console.WriteLine("shot " + path + " luma=" + luma.ToString("0.0") + " at sample=" + at);
        }
    }
}
