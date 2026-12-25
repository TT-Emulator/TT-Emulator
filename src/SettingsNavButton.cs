using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 设置窗口左侧导航按钮：自绘（图标 + 两排文字 + 1px 边框 + 选中/锁定态）。
    /// 第一排=机种全称，第二排=核心名和版本；IsAction 时画加粗绿色加号（添加核心）。
    /// </summary>
    internal sealed class SettingsNavButton : Button
    {
        public Image Icon;
        public string Line1 = "";
        public string Line2 = "";
        public bool Selected;
        public bool Allowed = true;
        public bool IsAction;

        private bool _hover;
        private Font _subFont;

        public SettingsNavButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Color.FromArgb(250, 251, 252);
            /* 2026-12-15：不覆盖光标，保持系统默认箭头。
               以前设 Cursors.Hand，悬停时箭头换成更小的手形光标，高 DPI 下看起来像鼠标缩小。 */
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            if (_subFont != null) { _subFont.Dispose(); _subFont = null; }
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _subFont != null) { _subFont.Dispose(); _subFont = null; }
            base.Dispose(disposing);
        }

        private Font SubFont
        {
            get
            {
                if (_subFont == null)
                {
                    float size = Math.Max(6f, Font.Size * 0.72f);
                    _subFont = new Font(Font.FontFamily, size, FontStyle.Regular);
                }
                return _subFont;
            }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle r = ClientRectangle;

            Color back = Selected ? Color.FromArgb(222, 233, 250)
                : (_hover ? Color.FromArgb(238, 242, 249) : Color.FromArgb(250, 251, 252));
            using (SolidBrush bg = new SolidBrush(back)) g.FillRectangle(bg, r);

            Color border = Selected ? Color.FromArgb(82, 132, 208) : Color.FromArgb(168, 176, 188);
            using (Pen pen = new Pen(border)) g.DrawRectangle(pen, 0, 0, r.Width - 1, r.Height - 1);

            int pad = Math.Max(6, r.Height / 16);
            int iconSize = 0;
            int textX = pad;
            if (IsAction)
            {
                int plus = Math.Max(18, r.Height / 3);
                int cx = pad + plus / 2;
                int cy = r.Height / 2;
                using (Pen green = new Pen(Color.FromArgb(24, 150, 70), Math.Max(2.4f, r.Height / 34f)))
                {
                    green.StartCap = LineCap.Round;
                    green.EndCap = LineCap.Round;
                    g.DrawLine(green, cx - plus / 2, cy, cx + plus / 2, cy);
                    g.DrawLine(green, cx, cy - plus / 2, cx, cy + plus / 2);
                }
                textX = pad + plus + Math.Max(8, pad);
            }
            else if (Icon != null)
            {
                iconSize = Math.Min(Icon.Width, r.Height - pad * 2);
                InterpolationMode old = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(Icon, new Rectangle(pad, (r.Height - iconSize) / 2, iconSize, iconSize));
                g.InterpolationMode = old;
                textX = pad + iconSize + Math.Max(6, pad);
            }

            Color fore = Allowed || IsAction ? Color.FromArgb(32, 34, 40) : Color.FromArgb(150, 154, 162);
            int textW = Math.Max(1, r.Width - textX - pad);
            if (!string.IsNullOrEmpty(Line2))
            {
                int lineH = r.Height / 2;
                Rectangle top = new Rectangle(textX, pad - 2, textW, lineH);
                Rectangle bottom = new Rectangle(textX, lineH - 2, textW, lineH);
                TextRenderer.DrawText(g, Line1, Font, top, fore,
                    TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, Line2, SubFont, bottom, Color.FromArgb(108, 114, 124),
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            else
            {
                TextRenderer.DrawText(g, Line1, Font, new Rectangle(textX, 0, textW, r.Height), fore,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }
}
