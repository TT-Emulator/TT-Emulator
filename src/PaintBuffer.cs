using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace RetroTool
{
    /// <summary>
    /// 自己的绘制缓冲：内存 DC + 32bpp DIB，整帧画完再**一次 BitBlt** 到窗口。
    ///
    /// 为什么需要它（2026-12-01 22:2x 实测）：
    /// 1. WinForms 的 `OptimizedDoubleBuffer` 在 4K 上要 ~12ms/帧（后备位图 → 窗口那一步走 GDI+），
    ///    4K 最大化只能跑到 50 paints/s；
    /// 2. "直画窗口"虽然快（4K 60.6 paints/s），但叠加和整幅贴图是**两批** GDI 操作，
    ///    谁先落到窗口表面不保证 → 调试 HUD/绿框会和画面抢图层（实测 HUD 区域亮度在 8~199 之间乱跳），
    ///    背景擦除那一刷也会被合成器看到（实测 6.7% 采样打到主题浅色 240 = "闪白"）。
    ///
    /// 这里把"多步绘制"收成"一次 BitBlt"：既原子（不会闪、不会抢图层），又便宜（纯 GDI 拷贝，
    /// 4K 约 2–3ms，而 WinForms 那条路 12ms）。
    /// </summary>
    internal sealed class PaintBuffer : IDisposable
    {
        private IntPtr _dc;
        private IntPtr _bitmap;
        private IntPtr _oldBitmap;
        private Graphics _graphics;
        private int _width;
        private int _height;

        /// <summary>画到这张缓冲上用的 Graphics（坐标与客户区一致）。</summary>
        public Graphics Graphics { get { return _graphics; } }

        /// <summary>保证缓冲至少是 w×h；尺寸变了就重建。返回 false 表示创建失败（调用方应回退直画）。</summary>
        public bool Ensure(int w, int h)
        {
            if (w <= 0 || h <= 0) return false;
            if (_dc != IntPtr.Zero && _width == w && _height == h) return true;
            Dispose();
            _dc = CreateCompatibleDC(IntPtr.Zero);
            if (_dc == IntPtr.Zero) return false;
            BitmapInfo bmi = new BitmapInfo();
            bmi.Header.Size = 40;
            bmi.Header.Width = w;
            bmi.Header.Height = -h;   /* 负高度 = 自上而下，坐标与客户区一致 */
            bmi.Header.Planes = 1;
            bmi.Header.BitCount = 32;
            bmi.Header.Compression = 0;
            IntPtr bits;
            _bitmap = CreateDIBSection(_dc, ref bmi, 0, out bits, IntPtr.Zero, 0);
            if (_bitmap == IntPtr.Zero) { Dispose(); return false; }
            _oldBitmap = SelectObject(_dc, _bitmap);
            _width = w;
            _height = h;
            /* 新建时先整体刷黑：DIB 内容未初始化，先给个确定的底色 */
            IntPtr brush = CreateSolidBrush(0);
            IntPtr oldBrush = SelectObject(_dc, brush);
            PatBlt(_dc, 0, 0, w, h, 0x00F00021 /* PATCOPY */);
            SelectObject(_dc, oldBrush);
            DeleteObject(brush);
            _graphics = Graphics.FromHdc(_dc);
            return true;
        }

        /// <summary>把缓冲里 (x,y,w,h) 这块直接拷到目标 DC 的同坐标位置（一次 BitBlt = 原子提交）。</summary>
        public void Present(IntPtr dstDc, int x, int y, int w, int h)
        {
            if (_dc == IntPtr.Zero || dstDc == IntPtr.Zero || w <= 0 || h <= 0) return;
            /* 关键：GDI+ 的绘制是异步的，GDI 本身还有批处理。不先 flush 就直接 BitBlt 读缓冲，
               读到的可能是"还没画进去"的旧内容（实测表现为整窗停在主题色 240、画面一阵一阵才出来）。 */
            if (_graphics != null) _graphics.Flush();
            GdiFlush();
            BitBlt(dstDc, x, y, w, h, _dc, x, y, 0x00CC0020 /* SRCCOPY */);
        }

        public void Dispose()
        {
            if (_graphics != null) { _graphics.Dispose(); _graphics = null; }
            if (_dc != IntPtr.Zero)
            {
                if (_oldBitmap != IntPtr.Zero) SelectObject(_dc, _oldBitmap);
                DeleteDC(_dc);
                _dc = IntPtr.Zero;
            }
            if (_bitmap != IntPtr.Zero) { DeleteObject(_bitmap); _bitmap = IntPtr.Zero; }
            _oldBitmap = IntPtr.Zero;
            _width = _height = 0;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapInfoHeader
        {
            public int Size;
            public int Width;
            public int Height;
            public short Planes;
            public short BitCount;
            public int Compression;
            public int SizeImage;
            public int XPelsPerMeter;
            public int YPelsPerMeter;
            public int ClrUsed;
            public int ClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapInfo
        {
            public BitmapInfoHeader Header;
            public int Colors;
        }

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapInfo bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr obj);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateSolidBrush(int color);

        [DllImport("gdi32.dll")]
        private static extern bool PatBlt(IntPtr hdc, int x, int y, int w, int h, int rop);

        [DllImport("gdi32.dll")]
        private static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);

        [DllImport("gdi32.dll")]
        private static extern bool GdiFlush();
    }
}
