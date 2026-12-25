using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace RetroTool
{
    /// <summary>
    /// 双屏（NDS / 3DS / WiiU）在核心输出帧里的上屏/下屏矩形。
    /// 这几台机器的屏幕尺寸不同，前端不能假设“上下各一半、宽度相同”。
    /// </summary>
    internal static class ScreenGeometry
    {
        /// <summary>Wii U GamePad 画面原生分辨率（真机 854×480）。</summary>
        public const int WiiUGamePadWidth = 854;
        public const int WiiUGamePadHeight = 480;

        /// <summary>
        /// WiiU 的兼容布局：电视在左、PAD 在右，两者都按原生分辨率放在同一帧里
        /// （帧宽 ≈ 2134，高 720）。用比例判定，避免分辨率倍率变化时误判。
        /// </summary>
        public static bool IsWiiUTwoScreenFrame(Bitmap frame)
        {
            if (frame == null || frame.Width < 2 || frame.Height < 2) return false;
            return frame.Width >= (int)(frame.Height * 2.0);
        }

        /// <summary>WiiU 电视画面在核心帧里的矩形（左半边，占满帧高）。</summary>
        public static Rectangle WiiUTvRect(Bitmap frame)
        {
            if (frame == null || frame.Width < 2 || frame.Height < 2) return Rectangle.Empty;
            if (!IsWiiUTwoScreenFrame(frame)) return new Rectangle(0, 0, frame.Width, frame.Height);
            int padW = WiiUPadWidth(frame.Height);
            return new Rectangle(0, 0, Math.Max(1, frame.Width - padW), frame.Height);
        }

        /// <summary>WiiU GamePad 画面在核心帧里的矩形（右侧 854×480，垂直居中）。</summary>
        public static Rectangle WiiUPadRect(Bitmap frame)
        {
            if (frame == null || frame.Width < 2 || frame.Height < 2) return Rectangle.Empty;
            if (!IsWiiUTwoScreenFrame(frame)) return new Rectangle(0, 0, frame.Width, frame.Height);
            int padH = Math.Min(frame.Height, WiiUGamePadHeight);
            int padW = WiiUPadWidth(frame.Height);
            return new Rectangle(Math.Max(0, frame.Width - padW), (frame.Height - padH) / 2, padW, padH);
        }

        private static int WiiUPadWidth(int frameHeight)
        {
            int padH = Math.Min(Math.Max(1, frameHeight), WiiUGamePadHeight);
            return Math.Max(1, (int)Math.Round((double)padH * WiiUGamePadWidth / WiiUGamePadHeight));
        }

        /// <summary>
        /// 上屏矩形（帧坐标）。3DS 的上屏是 400×240（5:3），NDS 是 256×192（4:3），
        /// WiiU 是电视画面（帧左侧）。
        /// </summary>
        public static Rectangle TopRect(Bitmap frame, RetroPlatform platform)
        {
            if (frame == null || frame.Width < 2 || frame.Height < 2) return Rectangle.Empty;

            int w = frame.Width;
            int h = frame.Height;

            if (platform == RetroPlatform.WiiU) return WiiUTvRect(frame);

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

            if (platform == RetroPlatform.WiiU) return WiiUPadRect(frame);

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

        /// <summary>
        /// NDS 竖屏布局：每个屏幕旋转 90° 后变成 192×256，上屏在左、下屏在右，
        /// 中间留转轴 gapPx（核心像素）；gapPx=0 即“贴合”。
        /// </summary>
        /// <summary>
        /// 3DS 竖屏：上屏 400×240 → 旋转后 240×400，下屏 320×240 → 240×320。
        /// 两块屏物理尺寸不同，不强行等高，按横中线（垂直中心）对齐。
        /// </summary>
        public static void ThreeDsPortraitLayout(Rectangle area,
            out Rectangle topRect, out Rectangle bottomRect, out int scaledGap)
        {
            topRect = Rectangle.Empty;
            bottomRect = Rectangle.Empty;
            scaledGap = 0;
            if (area.Width <= 0 || area.Height <= 0) return;
            int gap = ThreeDsRealGapPx;
            double scale = Math.Min((double)area.Width / (240.0 * 2 + gap),
                (double)area.Height / 400.0);
            int w = Math.Max(1, (int)Math.Round(240 * scale));
            int topH = Math.Max(1, (int)Math.Round(400 * scale));
            int bottomH = Math.Max(1, (int)Math.Round(320 * scale));
            scaledGap = (int)Math.Round(gap * scale);
            int totalW = w * 2 + scaledGap;
            int x = area.X + (area.Width - totalW) / 2;
            int centerY = area.Y + area.Height / 2;
            topRect = new Rectangle(x, centerY - topH / 2, w, topH);
            bottomRect = new Rectangle(x + w + scaledGap, centerY - bottomH / 2, w, bottomH);
        }

        public static void NdsPortraitLayout(int frameWidth, int frameHeight, int gapPx, Rectangle area,
            out Rectangle leftRect, out Rectangle rightRect, out int scaledGap)
        {
            leftRect = Rectangle.Empty;
            rightRect = Rectangle.Empty;
            scaledGap = 0;
            int screenW = frameWidth;
            int screenH = frameHeight / 2;
            if (screenW <= 0 || screenH <= 0 || area.Width <= 0 || area.Height <= 0) return;
            if (gapPx < 0) gapPx = 0;
            int rotatedW = screenH;
            int rotatedH = screenW;
            double scale = Math.Min((double)area.Width / (rotatedW * 2.0 + gapPx),
                (double)area.Height / rotatedH);
            int w = Math.Max(1, (int)Math.Round(rotatedW * scale));
            int h = Math.Max(1, (int)Math.Round(rotatedH * scale));
            scaledGap = (int)Math.Round(gapPx * scale);
            int totalW = w * 2 + scaledGap;
            int x = area.X + (area.Width - totalW) / 2;
            int y = area.Y + (area.Height - h) / 2;
            leftRect = new Rectangle(x, y, w, h);
            rightRect = new Rectangle(x + w + scaledGap, y, w, h);
        }

        /// <summary>把单个屏幕顺时针旋转 90° 画到 dest（dest 宽高按旋转后的比例）。</summary>
        public static void DrawRotatedScreen(Graphics g, Bitmap frame, Rectangle src, Rectangle dest, bool clockwise = true)
        {
            if (g == null || frame == null || src.Width < 2 || src.Height < 2 || dest.Width < 1 || dest.Height < 1) return;
            GraphicsState state = g.Save();
            try
            {
                g.TranslateTransform(dest.X + dest.Width / 2f, dest.Y + dest.Height / 2f);
                g.RotateTransform(clockwise ? 90f : -90f);
                /* 旋转后原图宽=dest.Height、高=dest.Width；参数顺序不要写反。 */
                g.DrawImage(frame,
                    new RectangleF(-dest.Height / 2f, -dest.Width / 2f, dest.Height, dest.Width),
                    src, GraphicsUnit.Pixel);
            }
            finally
            {
                g.Restore(state);
            }
        }

        /// <summary>竖屏点击归一化坐标 → 原屏幕归一化坐标。</summary>
        public static void UnrotateNormalized(ref double fx, ref double fy, bool clockwise = true)
        {
            double x = fx;
            double y = fy;
            if (clockwise)
            {
                /* 顺时针：x = 1-v, y = u；逆：u = y, v = 1-x */
                fx = y;
                fy = 1.0 - x;
            }
            else
            {
                /* 逆时针：x = v, y = 1-u；逆：u = 1-y, v = x */
                fx = 1.0 - y;
                fy = x;
            }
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
