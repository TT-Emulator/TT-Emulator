using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class SettingsShot
    {
        private static int _issues;
        private static string _dir;

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            _dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "screenshots", "settings-dpi");
            Directory.CreateDirectory(_dir);
            using (SystemSettingsForm f = new SystemSettingsForm(
                ScaleMode.Fit, InactiveMode.None, 100, "", true,
                "Auto", "Grayscale", true, true,
                null, "Top/Bottom", 0, "Touch", "DS", true, "Split", "", false, "Cubic",
                false, false, false, false, false, false,
                "off", 100, true, "none", "", false, "",
                2.8f, 6.0f,
                "480x272", "JIT", false, true, true,
                null, "", "", 0, 1, true, "Off", "Off", "jp", "backup"))
            {
                f.Show();
                Application.DoEvents();
                f.PerformLayout();
                Console.WriteLine("dpi=" + Dpi.Factor + " client=" + f.ClientSize);
                TabControl tabs = null;
                foreach (Control c in f.Controls) { tabs = c as TabControl; if (tabs != null) break; }
                if (tabs == null) { Console.WriteLine("no tabs"); return; }
                foreach (TabPage page in tabs.TabPages)
                {
                    tabs.SelectedTab = page;
                    page.PerformLayout();
                    Application.DoEvents();
                    Console.WriteLine("=== " + page.Tag + " " + page.Text + " " + page.ClientSize + " ===");
                    Audit(page, page.Tag + "");
                    if (page.Tag != null && page.Tag.ToString() == "general")
                    {
                        using (Bitmap b = new Bitmap(page.ClientSize.Width, page.ClientSize.Height))
                        {
                            page.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                            b.Save(Path.Combine(_dir, "general.png"), ImageFormat.Png);
                        }
                    }
                    if (page.Tag != null && (page.Tag.ToString() == "ps" || page.Tag.ToString() == "ps3"))
                    {
                        using (Bitmap b = new Bitmap(page.ClientSize.Width, page.ClientSize.Height))
                        {
                            page.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                            b.Save(Path.Combine(_dir, page.Tag.ToString() + ".png"), ImageFormat.Png);
                        }
                    }
                }
                f.Close();
            }
        }

        private static bool Container(Control c)
        {
            return c is TabPage || c is GroupBox || c is Panel || c is TableLayoutPanel;
        }

        private static void Audit(Control parent, string path)
        {
            var list = new List<Control>();
            foreach (Control c in parent.Controls) if (c.Visible) list.Add(c);
            Rectangle pc = parent.ClientRectangle;
            foreach (Control c in list)
            {
                if (c.Right > pc.Width + 2 || c.Bottom > pc.Height + 2 || c.Left < -2 || c.Top < -2)
                {
                    Console.WriteLine("  OUT " + path + "/" + c.GetType().Name + " '" + Short(c.Text) + "' " + c.Bounds + " page=" + pc);
                    _issues++;
                }
                if ((c is Label || c is Button || c is CheckBox) && !string.IsNullOrEmpty(c.Text))
                {
                    Size need = TextRenderer.MeasureText(c.Text, c.Font);
                    if (need.Width > c.Width + 2) Console.WriteLine("  TEXT " + path + "/" + c.GetType().Name + " '" + Short(c.Text) + "' w=" + c.Width + " need=" + need.Width);
                }
                if (!Container(c)) Audit(c, path + "/" + c.GetType().Name);
            }
            for (int i = 0; i < list.Count; i++)
            {
                Control a = list[i];
                if (Container(a)) continue;
                for (int j = i + 1; j < list.Count; j++)
                {
                    Control b = list[j];
                    if (Container(b)) continue;
                    Rectangle r = Rectangle.Intersect(a.Bounds, b.Bounds);
                    if (r.IsEmpty) continue;
                    long inter = (long)r.Width * r.Height;
                    long min = Math.Min((long)a.Width * a.Height, (long)b.Width * b.Height);
                    if (min > 0 && inter * 100 / min >= 10)
                    {
                        Console.WriteLine("  OVER " + path + "/" + a.GetType().Name + "'" + Short(a.Text) + "' " + a.Bounds +
                            " <> " + b.GetType().Name + "'" + Short(b.Text) + "' " + b.Bounds + " " + (inter * 100 / min) + "%");
                        _issues++;
                    }
                }
            }
        }

        private static string Short(string s)
        {
            if (s == null) return "";
            s = s.Replace("\r", " ").Replace("\n", " ");
            return s.Length > 26 ? s.Substring(0, 26) + "…" : s;
        }
    }
}
