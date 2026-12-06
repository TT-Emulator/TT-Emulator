using System;
using System.Drawing;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>两行按键按钮：第一行动作名，第二行“K: 键盘 / P: 手柄”。</summary>
    internal sealed class KeyCapButton : Button
    {
        private string _line1 = "";
        private string _line2 = "";

        public string Line1
        {
            get { return _line1; }
            set { _line1 = value ?? ""; Invalidate(); }
        }

        public string Line2
        {
            get { return _line2; }
            set { _line2 = value ?? ""; Invalidate(); }
        }

        public KeyCapButton()
        {
            FlatStyle = FlatStyle.Standard;
            TextAlign = ContentAlignment.MiddleLeft;
            UseVisualStyleBackColor = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            string old = Text;
            Text = "";
            base.OnPaint(e);
            Text = old;
            Rectangle r = ClientRectangle;
            r.Inflate(-6, -1);
            int half = r.Height / 2 + 1;
            using (Font small = new Font(Font.FontFamily, Math.Max(7f, Font.Size - 1.2f)))
            {
                TextRenderer.DrawText(e.Graphics, _line1, Font,
                    new Rectangle(r.X, r.Y, r.Width, half),
                    ForeColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(e.Graphics, _line2, small,
                    new Rectangle(r.X, r.Y + half, r.Width, r.Height - half),
                    Color.FromArgb(90, 96, 106), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
        }
    }
}
