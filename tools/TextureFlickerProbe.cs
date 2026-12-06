using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// 贴图闪烁探针（独立进程，不进游戏进程）。
    ///
    /// 为什么不用 CopyFromScreen：它的采样率被锁在 60/s，和 60Hz 的绘制节拍同相，
    /// 一帧的黑闪会被整批漏掉。这里直接从窗口 DC 用 StretchBlt 缩到 960x540 再
    /// GetDIBits，实测能到 60~120 次/秒，相位随机。
    ///
    /// 判据（按 tile）：t-2 与 t 都亮、t-1 突然变暗（<= 45% 且绝对 <= 35），
    /// t 又恢复（>= 70%），就是一次"黑一瞬间又回来"。只报恢复了的，避免把
    /// 正常的镜头移动/转场当成闪烁。
    ///
    /// 用法：
    ///   TextureFlickerProbe.exe &lt;进程名或pid&gt; --secs 60 --out 目录
    ///   可选：--w 960 --h 540 --tx 24 --ty 14 --top 40 --fps 60
    /// </summary>
    internal static class TextureFlickerProbe
    {
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hWnd, out RECT r);
        [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hWnd, ref POINT p);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int w, int h);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
        [DllImport("gdi32.dll")] private static extern bool StretchBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, uint rop);
        [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr hdc, int mode);
        [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr hdc, IntPtr bmp, uint start, uint lines, byte[] bits, ref BITMAPINFO bmi, uint usage);

        private const int HALFTONE = 4;
        private const int COLORONCOLOR = 3;
        private const uint SRCCOPY = 0x00CC0020;

        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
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
        private struct BITMAPINFO { public BITMAPINFOHEADER bmiHeader; public uint bmiColors; }

        private sealed class Sample
        {
            public double[] Tile;
            public double Global;
            public byte[] Pixels;
            public long Ms;
        }

        private static Process Find(string target)
        {
            int pid;
            if (int.TryParse(target, out pid))
            {
                try { return Process.GetProcessById(pid); } catch { return null; }
            }
            foreach (Process p in Process.GetProcessesByName(target))
                if (p.MainWindowHandle != IntPtr.Zero) return p;
            return null;
        }

        private static int Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.WriteLine("usage: TextureFlickerProbe <process|pid> [--secs 60] [--w 960] [--h 540] [--tx 24] [--ty 14] [--top 40] [--fps 60] [--out DIR]");
                return 1;
            }
            double secs = 60;
            int w = 960, h = 540, tx = 24, ty = 14, top = 40, fps = 60;
            string outDir = null;
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i] == "--secs" && i + 1 < args.Length) double.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out secs);
                else if (args[i] == "--w" && i + 1 < args.Length) int.TryParse(args[i + 1], out w);
                else if (args[i] == "--h" && i + 1 < args.Length) int.TryParse(args[i + 1], out h);
                else if (args[i] == "--tx" && i + 1 < args.Length) int.TryParse(args[i + 1], out tx);
                else if (args[i] == "--ty" && i + 1 < args.Length) int.TryParse(args[i + 1], out ty);
                else if (args[i] == "--top" && i + 1 < args.Length) int.TryParse(args[i + 1], out top);
                else if (args[i] == "--fps" && i + 1 < args.Length) int.TryParse(args[i + 1], out fps);
                else if (args[i] == "--out" && i + 1 < args.Length) outDir = args[i + 1];
            }
            if (w < 160) w = 160;
            if (h < 120) h = 120;
            if (tx < 4) tx = 4;
            if (ty < 4) ty = 4;
            if (outDir != null) Directory.CreateDirectory(outDir);

            Process p = null;
            for (int t = 0; t < 60 && p == null; t++)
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
            if (w > cw) w = cw;
            if (h > ch) h = ch;

            POINT origin = new POINT(); ClientToScreen(hwnd, ref origin); IntPtr srcDc = GetDC(IntPtr.Zero);
            if (srcDc == IntPtr.Zero) { Console.WriteLine("GetDC failed"); return 4; }
            IntPtr memDc = CreateCompatibleDC(srcDc);
            IntPtr memBmp = CreateCompatibleBitmap(srcDc, w, h);
            IntPtr old = SelectObject(memDc, memBmp);
            SetStretchBltMode(memDc, COLORONCOLOR);

            byte[] bits = new byte[w * h * 4];
            BITMAPINFO bmi = new BITMAPINFO();
            bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            bmi.bmiHeader.biWidth = w;
            bmi.bmiHeader.biHeight = -h;
            bmi.bmiHeader.biPlanes = 1;
            bmi.bmiHeader.biBitCount = 32;
            bmi.bmiHeader.biCompression = 0;

            int[] tileW = new int[tx];
            int[] tileH = new int[ty];
            for (int i = 0; i < tx; i++) tileW[i] = (i * w / tx);
            for (int j = 0; j < ty; j++) tileH[j] = (j * h / ty);
            // 菜单栏/标题栏不是游戏内容，前几行 tile 不参与判定
            int skipRows = Math.Max(0, Math.Min(ty - 1, (int)Math.Ceiling(ty * top / (double)Math.Max(1, ch))));
            if (top <= 0) skipRows = 0;

            Console.WriteLine(string.Format("target client={0}x{1} capture={2}x{3} tiles={4}x{5} skipTopRows={6} secs={7}",
                cw, ch, w, h, tx, ty, skipRows, secs));

            var samples = new Queue<Sample>();
            var freePixels = new Stack<byte[]>();
            var events = new List<string>();
            var lastEventTile = new Dictionary<int, long>();
            int sampleCount = 0;
            Stopwatch sw = Stopwatch.StartNew();
            long nextAt = 0;
            string tsv = outDir == null ? null : Path.Combine(outDir, "flicker-events.tsv");
            if (tsv != null)
                File.WriteAllText(tsv, "ms\ttile_ms\ttile_x\ttile_y\tprev_luma\tflash_luma\tnext_luma\ttime\n");

            while (sw.Elapsed.TotalSeconds < secs)
            {
                long ms = sw.ElapsedMilliseconds;
                if (fps > 0 && ms < nextAt) { System.Threading.Thread.Sleep(1); continue; }
                nextAt = ms + Math.Max(1, 1000 / Math.Max(1, fps));

                if (!StretchBlt(memDc, 0, 0, w, h, srcDc, origin.X, origin.Y, cw, ch, SRCCOPY)) continue;
                if (GetDIBits(memDc, memBmp, 0, (uint)h, bits, ref bmi, 0) == 0) continue;

                byte[] pixels = freePixels.Count > 0 ? freePixels.Pop() : new byte[w * h * 4];
                Buffer.BlockCopy(bits, 0, pixels, 0, bits.Length);
                var s = new Sample { Tile = new double[tx * ty], Ms = ms, Pixels = pixels };
                for (int tyi = 0; tyi < ty; tyi++)
                {
                    int y0 = tileH[tyi], y1 = tyi + 1 < ty ? tileH[tyi + 1] : h;
                    for (int txi = 0; txi < tx; txi++)
                    {
                        int x0 = tileW[txi], x1 = txi + 1 < tx ? tileW[txi + 1] : w;
                        double sum = 0; long n = 0;
                        for (int y = y0 + 2; y < y1; y += 4)
                        {
                            int row = y * w * 4;
                            for (int x = x0 + 2; x < x1; x += 4)
                            {
                                int o = row + x * 4;
                                sum += 0.114 * bits[o] + 0.587 * bits[o + 1] + 0.299 * bits[o + 2];
                                n++;
                            }
                        }
                        s.Tile[tyi * tx + txi] = n > 0 ? sum / n : 0;
                    }
                }
                double gsum = 0;
                for (int gi = 0; gi < s.Tile.Length; gi++) gsum += s.Tile[gi];
                s.Global = gsum / s.Tile.Length;
                samples.Enqueue(s);
                sampleCount++;
                while (samples.Count > 3) freePixels.Push(samples.Dequeue().Pixels);

                if (samples.Count == 3)
                {
                    Sample[] a = samples.ToArray(); // [t-2, t-1, t]
                    Sample prev = a[0], flash = a[1], next = a[2];
                    for (int ti = 0; ti < tx * ty; ti++)
                    {
                        int yy = ti / tx;
                        if (yy < skipRows) continue;
                        double pv = prev.Tile[ti], c = flash.Tile[ti], n2 = next.Tile[ti];
                        // 只报"亮 -> 突然黑/暗 -> 又回来"：避免镜头移动、转场、正常暗部
                        bool sudden = c <= pv * 0.45 && pv - c >= 18;
                        bool recovered = n2 >= pv * 0.70 && n2 >= c + 12;
                        bool darkEnough = c <= 45;
                        // 镜头切换/转场会让整幅亮度大幅变化；只保留"整体没大变、且四邻里至少 3 个稳定"的局部黑闪。
                        bool globalStable = prev.Global > 1 && flash.Global > prev.Global * 0.78 && flash.Global < prev.Global * 1.28;
                        int nx = ti % tx, ny = ti / tx;
                        int stableNeighbors = 0, neighbors = 0;
                        int[] nbs = { ti - 1, ti + 1, ti - tx, ti + tx };
                        foreach (int nb in nbs)
                        {
                            if (nb < 0 || nb >= tx * ty) continue;
                            if (Math.Abs(nb / tx - ny) > 1 || Math.Abs(nb % tx - nx) > 1) continue;
                            neighbors++;
                            if (Math.Abs(flash.Tile[nb] - prev.Tile[nb]) < 30) stableNeighbors++;
                        }
                        if (!(sudden && recovered && darkEnough && globalStable && neighbors > 0 && stableNeighbors * 4 >= neighbors * 3)) continue;

                        long lastMs;
                        if (lastEventTile.TryGetValue(ti, out lastMs) && flash.Ms - lastMs < 700) continue;
                        lastEventTile[ti] = flash.Ms;
                        string line = string.Format(CultureInfo.InvariantCulture,
                            "{0}\t{1}\t{2}\t{3}\t{4:0.0}\t{5:0.0}\t{6:0.0}\t{7}",
                            flash.Ms, ti, ti % tx, ti / tx, pv, c, n2, DateTime.Now.ToString("HH:mm:ss.fff"));
                        events.Add(line);
                        if (tsv != null) File.AppendAllText(tsv, line + "\n");
                        Console.WriteLine("FLASH " + line);
                        if (outDir != null && events.Count <= 40)
                        {
                            SaveRaw(flash, w, h, Path.Combine(outDir, string.Format("flash-{0:000}-ms{1}-t{2}x{3}.png", events.Count, flash.Ms, ti % tx, ti / tx)));
                            SaveRaw(prev, w, h, Path.Combine(outDir, string.Format("flash-{0:000}-prev-ms{1}.png", events.Count, prev.Ms)));
                            SaveRaw(next, w, h, Path.Combine(outDir, string.Format("flash-{0:000}-next-ms{1}.png", events.Count, next.Ms)));
                        }
                    }
                }
            }

            double elapsed = sw.Elapsed.TotalSeconds;
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "samples={0} rate={1:0.0}/s events={2} elapsed={3:0.0}s", sampleCount, sampleCount / Math.Max(0.001, elapsed), events.Count, elapsed));
            if (tsv != null) Console.WriteLine("events: " + tsv);
            SelectObject(memDc, old);
            DeleteObject(memBmp);
            DeleteDC(memDc);
            ReleaseDC(hwnd, srcDc);
            return 0;
        }

        // 探针里保存的是压缩后的像素（960x540），只用于肉眼复核，不是原始截图
        private static void SaveRaw(Sample s, int w, int h, string path)
        {
            try
            {
                if (s.Pixels == null) return;
                using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb))
                {
                    BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                    for (int y = 0; y < h; y++)
                        Marshal.Copy(s.Pixels, y * w * 4, IntPtr.Add(bd.Scan0, y * bd.Stride), w * 4);
                    bmp.UnlockBits(bd);
                    bmp.Save(path, ImageFormat.Png);
                }
            }
            catch (Exception ex) { Console.WriteLine("shot failed: " + ex.Message); }
        }
    }
}
