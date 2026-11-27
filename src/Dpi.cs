using System;
using System.Drawing;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 高 DPI 支持：程序在 app.manifest 里声明为 system DPI aware，
    /// 窗体和控件按“当前 DPI / 96”整体放大，字号用磅值本身已经跟着 DPI 走，不再重复放大。
    /// </summary>
    internal static class Dpi
    {
        private static float _factor;

        public static float Factor
        {
            get
            {
                if (_factor <= 0f)
                {
                    _factor = Detect();
                }
                return _factor;
            }
        }

        private static float Detect()
        {
            float f = 1f;
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    f = g.DpiX / 96f;
                }
            }
            catch
            {
            }
            if (f < 1f) f = 1f;
            return f;
        }

        /// <summary>把 96 DPI 下的像素值换算成当前 DPI 的像素值。</summary>
        public static int S(int value)
        {
            return (int)Math.Round(value * Factor);
        }

        /// <summary>
        /// 在窗口的所有控件都加好之后调用：按 DPI 缩放窗口和控件位置/大小，
        /// 如果缩放后超出屏幕工作区，再整体缩小到能放下（字号保持物理大小）。
        /// </summary>
        public static void ScaleForm(Form form)
        {
            float f = Factor;
            if (f <= 1.001f) return;

            form.Scale(new SizeF(f, f));

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int maxW = wa.Width - S(24);
            int maxH = wa.Height - S(48);

            float shrink = 1f;
            if (form.Width > maxW) shrink = Math.Min(shrink, (float)maxW / form.Width);
            if (form.Height > maxH) shrink = Math.Min(shrink, (float)maxH / form.Height);
            if (shrink < 0.999f)
            {
                form.Scale(new SizeF(shrink, shrink));
            }
        }
    }
}
