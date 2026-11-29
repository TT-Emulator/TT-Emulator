using System;
using System.Drawing;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 轻量界面主题：只改 WinForms 外观（设置窗口/主菜单），不碰游戏画面和核心。
    /// light=系统默认；dark=深色；platform=按当前机种取一个低饱和强调色。
    /// </summary>
    internal static class ThemeManager
    {
        public static readonly string[] Values = { "light", "dark", "platform" };
        public static readonly string[] Labels = { "浅色（默认）", "深色", "机种主题" };

        public static void Apply(Form form, string theme, Color accent)
        {
            if (form == null) return;
            string t = theme ?? "light";
            if (t == "light")
            {
                form.BackColor = SystemColors.Control;
                form.ForeColor = SystemColors.ControlText;
                ApplyLight(form);
                return;
            }
            Color bg = t == "dark" ? Color.FromArgb(38, 40, 44) : Blend(Color.FromArgb(30, 32, 36), accent, 0.18);
            Color panel = t == "dark" ? Color.FromArgb(48, 51, 56) : Blend(bg, accent, 0.12);
            Color text = Color.FromArgb(235, 236, 238);
            form.BackColor = bg;
            form.ForeColor = text;
            ApplyDark(form, bg, panel, text);
        }

        private static void ApplyLight(Control root)
        {
            foreach (Control c in root.Controls)
            {
                if (c is TextBox || c is ComboBox || c is ListBox)
                {
                    c.BackColor = SystemColors.Window;
                    c.ForeColor = SystemColors.WindowText;
                }
                else if (c is Button)
                {
                    c.BackColor = SystemColors.Control;
                    c.ForeColor = SystemColors.ControlText;
                }
                ApplyLight(c);
            }
        }

        private static void ApplyDark(Control root, Color bg, Color panel, Color text)
        {
            foreach (Control c in root.Controls)
            {
                if (c is TabPage || c is GroupBox || c is Panel || c is TableLayoutPanel)
                {
                    c.BackColor = panel;
                    c.ForeColor = text;
                }
                else if (c is TextBox || c is ComboBox || c is ListBox)
                {
                    c.BackColor = Color.FromArgb(52, 55, 60);
                    c.ForeColor = text;
                }
                else if (c is Button)
                {
                    c.BackColor = Color.FromArgb(60, 63, 68);
                    c.ForeColor = text;
                    Button b = (Button)c;
                    b.FlatStyle = FlatStyle.Flat;
                    b.FlatAppearance.BorderColor = Color.FromArgb(90, 94, 100);
                }
                else if (c is Label || c is CheckBox || c is RadioButton)
                {
                    c.BackColor = Color.Transparent;
                    c.ForeColor = text;
                }
                else if (c is MenuStrip || c is ToolStrip)
                {
                    c.BackColor = panel;
                    c.ForeColor = text;
                }
                ApplyDark(c, bg, panel, text);
            }
        }

        private static Color Blend(Color a, Color b, double amount)
        {
            amount = Math.Max(0, Math.Min(1, amount));
            int r = (int)(a.R * (1 - amount) + b.R * amount);
            int g = (int)(a.G * (1 - amount) + b.G * amount);
            int bl = (int)(a.B * (1 - amount) + b.B * amount);
            return Color.FromArgb(r, g, bl);
        }

        public static Color AccentFor(string platformId)
        {
            switch ((platformId ?? "").ToLowerInvariant())
            {
                case "ps": return Color.FromArgb(80, 120, 200);
                case "ss": return Color.FromArgb(180, 80, 80);
                case "nds":
                case "3ds": return Color.FromArgb(180, 90, 100);
                case "psp": return Color.FromArgb(70, 140, 180);
                case "gba": return Color.FromArgb(120, 90, 170);
                case "gbc": return Color.FromArgb(150, 110, 40);
                case "md": return Color.FromArgb(60, 110, 160);
                case "pce": return Color.FromArgb(170, 110, 40);
                default: return Color.FromArgb(90, 110, 150);
            }
        }
    }
}
