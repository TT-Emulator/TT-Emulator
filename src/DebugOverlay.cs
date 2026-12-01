using System;
using System.Drawing;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 调试模式叠加（给"没人看着时靠截图判断运行状态"用）：
    /// ① 真实游戏画面范围的**绿框**——绿框不在窗口边缘、过小或看不到，就说明画面异常；
    /// ② 左上角 HUD：真实秒表（不跟游戏帧率绑定）、帧率、帧耗时、窗口/画面矩形、平台与渲染后端；
    /// ③ 右侧**色卡**：标准彩条 + 8 级灰阶，用来对照游戏画面颜色是否正常。
    /// 所有元素都固定像素尺寸，不随窗口缩放，便于跨截图比对。
    /// </summary>
    internal static class DebugOverlay
    {
        public static readonly Color Green = Color.FromArgb(0, 255, 0);

        /// <summary>真实画面范围的绿框（2px）+ 四角加粗标记。</summary>
        public static void DrawFrameBox(Graphics g, Rectangle frame)
        {
            if (frame.Width < 4 || frame.Height < 4) return;
            Rectangle r = new Rectangle(frame.X, frame.Y, frame.Width - 1, frame.Height - 1);
            using (Pen pen = new Pen(Green, 2f))
            {
                g.DrawRectangle(pen, r);
            }
            int len = Math.Max(12, Math.Min(40, Math.Min(r.Width, r.Height) / 6));
            using (Pen thick = new Pen(Green, 4f))
            {
                g.DrawLine(thick, r.Left, r.Top, r.Left + len, r.Top);
                g.DrawLine(thick, r.Left, r.Top, r.Left, r.Top + len);
                g.DrawLine(thick, r.Right, r.Top, r.Right - len, r.Top);
                g.DrawLine(thick, r.Right, r.Top, r.Right, r.Top + len);
                g.DrawLine(thick, r.Left, r.Bottom, r.Left + len, r.Bottom);
                g.DrawLine(thick, r.Left, r.Bottom, r.Left, r.Bottom - len);
                g.DrawLine(thick, r.Right, r.Bottom, r.Right - len, r.Bottom);
                g.DrawLine(thick, r.Right, r.Bottom, r.Right, r.Bottom - len);
            }
        }

        /// <summary>左上角多行 HUD（黑底半透明 + 等宽字）。</summary>
        public static void DrawHud(Graphics g, Rectangle frame, string[] lines, Font font)
        {
            if (lines == null || lines.Length == 0 || font == null) return;
            int lineHeight = font.Height + 2;
            int width = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                Size size = TextRenderer.MeasureText(lines[i], font);
                if (size.Width > width) width = size.Width;
            }
            int pad = 6;
            Rectangle box = new Rectangle(frame.X + 8, frame.Y + 8, width + pad * 2, lines.Length * lineHeight + pad * 2);
            using (SolidBrush back = new SolidBrush(Color.FromArgb(238, 0, 0, 0)))
            {
                g.FillRectangle(back, box);
            }
            using (Pen border = new Pen(Color.FromArgb(120, 0, 255, 0), 1f))
            {
                g.DrawRectangle(border, box);
            }
            for (int i = 0; i < lines.Length; i++)
            {
                TextRenderer.DrawText(g, lines[i], font,
                    new Rectangle(box.X + pad, box.Y + pad + i * lineHeight, width, lineHeight),
                    i == 0 ? Green : Color.FromArgb(230, 230, 230, 230),
                    TextFormatFlags.Left | TextFormatFlags.Top);
            }
        }

        /// <summary>右侧色卡：上排 8 条标准彩条，下排 8 级灰阶（含纯黑/纯白）。</summary>
        public static void DrawColorBars(Graphics g, Rectangle frame)
        {
            if (frame.Width < 240 || frame.Height < 140) return;
            Color[] bars =
            {
                Color.FromArgb(255, 255, 255),   // 白
                Color.FromArgb(255, 255, 0),     // 黄
                Color.FromArgb(0, 255, 255),     // 青
                Color.FromArgb(0, 255, 0),       // 绿
                Color.FromArgb(255, 0, 255),     // 品红
                Color.FromArgb(255, 0, 0),       // 红
                Color.FromArgb(0, 0, 255),       // 蓝
                Color.FromArgb(16, 16, 16)       // 近黑
            };
            const int barW = 26;
            const int colorH = 64;
            const int grayH = 28;
            int totalW = barW * bars.Length;
            int x0 = frame.Right - totalW - 14;
            int y0 = frame.Y + 130;                 // 避开左上角 HUD
            Rectangle box = new Rectangle(x0 - 4, y0 - 4, totalW + 8, colorH + grayH + 8);
            using (SolidBrush back = new SolidBrush(Color.FromArgb(190, 0, 0, 0)))
            {
                g.FillRectangle(back, box);
            }
            using (Pen border = new Pen(Color.FromArgb(150, 0, 255, 0), 1f))
            {
                g.DrawRectangle(border, box);
            }
            for (int i = 0; i < bars.Length; i++)
            {
                using (SolidBrush b = new SolidBrush(bars[i]))
                {
                    g.FillRectangle(b, x0 + i * barW, y0, barW - 1, colorH);
                }
            }
            for (int i = 0; i < 8; i++)
            {
                int v = (int)Math.Round(i * 255.0 / 7.0);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(v, v, v)))
                {
                    g.FillRectangle(b, x0 + i * barW, y0 + colorH, barW - 1, grayH);
                }
            }
        }
    }
}
