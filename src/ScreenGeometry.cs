using System;
using System.Drawing;

namespace RetroTool
{
    /// <summary>
    /// 双屏（NDS / 3DS）在核心输出帧里的上屏/下屏矩形。
    /// 这两台机器的屏幕尺寸不同，前端不能假设“上下各一半、宽度相同”。
    /// </summary>
    internal static class ScreenGeometry
    {
        /// <summary>
        /// 上屏矩形（帧坐标）。3DS 的上屏是 400×240（5:3），NDS 是 256×192（4:3）。
        /// </summary>
        public static Rectangle TopRect(Bitmap frame, RetroPlatform platform)
        {
            if (frame == null || frame.Width < 2 || frame.Height < 2) return Rectangle.Empty;

            int w = frame.Width;
            int h = frame.Height;

            if (platform == RetroPlatform.ThreeDS)
            {
                /* 3DS 核心一帧通常是 400×480：上屏 400×240 在上半，下屏 320×240 居中在下半。
                   只输出上屏时高度是 240（单屏），那就没有下屏可拆。 */
                int topH = IsTwoScreen3dsFrame(frame) ? h / 2 : h;
                return new Rectangle(0, 0, w, topH);
            }

            return new Rectangle(0, 0, w, h / 2);
        }

        /// <summary>下屏矩形（帧坐标）；没有下屏时返回 Empty。</summary>
        public static Rectangle BottomRect(Bitmap frame, RetroPlatform platform)
        {
            if (frame == null || frame.Width < 2 || frame.Height < 2) return Rectangle.Empty;

            int w = frame.Width;
            int h = frame.Height;

            if (platform == RetroPlatform.ThreeDS)
            {
                if (!IsTwoScreen3dsFrame(frame)) return Rectangle.Empty;
                int bottomH = h / 2;
                int bottomW = (int)Math.Round(bottomH * 4.0 / 3.0);
                if (bottomW > w) bottomW = w;
                return new Rectangle((w - bottomW) / 2, h / 2, bottomW, bottomH);
            }

            return new Rectangle(0, h / 2, w, h / 2);
        }


        /// <summary>NDS 真机：点距 0.24 mm，上下屏有效区间隙约 21 mm → 88 像素（DS Lite/DSi 约 88，DS Phat 约 90）。</summary>
        public const int NdsRealGapPx = 88;


        /// <summary>3DS 真机上下屏间隙：自制主题社区实测约 56 像素（常见 50 / 56 / 68），按 0.192mm/px ≈ 10.8mm。</summary>
        public const int ThreeDsRealGapPx = 56;

        /// <summary>3DS 两屏纵向排布：上屏 400×240，下屏 320×240 居中（x=40），中间留 gapPx。</summary>
        public static void ThreeDsSplitLayout(int frameWidth, int frameHeight, int gapPx, Rectangle area,
            out Rectangle topRect, out Rectangle bottomRect, out int scaledGap)
        {
            topRect = Rectangle.Empty;
            bottomRect = Rectangle.Empty;
            scaledGap = 0;
            if (frameWidth <= 0 || frameHeight <= 0 || area.Width <= 0 || area.Height <= 0) return;
            int topH = 240;
            int bottomW = 320;
            int bottomH = 240;
            if (gapPx < 0) gapPx = 0;
            double scale = Math.Min((double)area.Width / 400.0, (double)area.Height / (480.0 + gapPx));
            int topW = Math.Max(1, (int)Math.Round(400 * scale));
            int th = Math.Max(1, (int)Math.Round(topH * scale));
            int bw = Math.Max(1, (int)Math.Round(bottomW * scale));
            int bh = Math.Max(1, (int)Math.Round(bottomH * scale));
            scaledGap = (int)Math.Round(gapPx * scale);
            int totalH = th + scaledGap + bh;
            int x = area.X + (area.Width - topW) / 2;
            int y = area.Y + (area.Height - totalH) / 2;
            topRect = new Rectangle(x, y, topW, th);
            bottomRect = new Rectangle(x + (topW - bw) / 2, y + th + scaledGap, bw, bh);
        }

        /// <summary>NDS 两屏纵向排布：上下屏等大，中间留 gapPx（核心像素）的转轴/边框区。</summary>
        public static void NdsSplitLayout(int frameWidth, int frameHeight, int gapPx, Rectangle area,
            out Rectangle topRect, out Rectangle bottomRect, out int scaledGap)
        {
            topRect = Rectangle.Empty;
            bottomRect = Rectangle.Empty;
            scaledGap = 0;
            int screenH = frameHeight / 2;
            if (frameWidth <= 0 || screenH <= 0 || area.Width <= 0 || area.Height <= 0) return;
            if (gapPx < 0) gapPx = 0;
            double scale = Math.Min((double)area.Width / frameWidth, (double)area.Height / (frameHeight + gapPx));
            int w = Math.Max(1, (int)Math.Round(frameWidth * scale));
            int h = Math.Max(1, (int)Math.Round(screenH * scale));
            scaledGap = (int)Math.Round(gapPx * scale);
            int totalH = h * 2 + scaledGap;
            int x = area.X + (area.Width - w) / 2;
            int y = area.Y + (area.Height - totalH) / 2;
            topRect = new Rectangle(x, y, w, h);
            bottomRect = new Rectangle(x, y + h + scaledGap, w, h);
        }

        /// <summary>3DS 这一帧是不是“上下两屏”的合成帧（400×480 一类）。</summary>
        public static bool IsTwoScreen3dsFrame(Bitmap frame)
        {
            if (frame == null || frame.Width < 2 || frame.Height < 2) return false;
            /* 上屏 400×240 → 两屏帧高 ≈ 宽×1.2；单屏帧高 ≈ 宽×0.6。
               用宽松阈值判定，避免不同布局（大屏/小屏比例）误判。 */
            return frame.Height >= (int)(frame.Width * 0.95);
        }

        /// <summary>把“下屏矩形”里的点映射到帧坐标（触摸用）。</summary>
        public static Point BottomPointToFrame(Rectangle bottomRect, double fx, double fy)
        {
            int x = bottomRect.X + (int)Math.Round(fx * (bottomRect.Width - 1));
            int y = bottomRect.Y + (int)Math.Round(fy * (bottomRect.Height - 1));
            return new Point(x, y);
        }
    }
}
