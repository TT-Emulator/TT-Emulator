using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class UiAudit
    {
        private static int _issues;

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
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
                Console.WriteLine("form client=" + f.ClientSize.Width + "x" + f.ClientSize.Height);
                foreach (Control c in f.Controls)
                {
                    TabControl tabs = c as TabControl;
                    if (tabs == null) continue;
                    foreach (TabPage page in tabs.TabPages)
                    {
                        tabs.SelectedTab = page;
                        page.PerformLayout();
                        Application.DoEvents();
                        Console.WriteLine("=== tab " + page.Tag + " " + page.Text + " client=" + page.ClientSize.Width + "x" + page.ClientSize.Height + " ===");
                        AuditChildren(page, page.Tag + "");
                    }
                }
                Console.WriteLine("ISSUES=" + _issues);
                f.Close();
            }
        }

        private static bool Interactive(Control c)
        {
            return c is Button || c is ComboBox || c is TextBox || c is CheckBox ||
                c is RadioButton || c is TrackBar || c is ListBox || c is NumericUpDown;
        }

        private static void AuditChildren(Control parent, string path)
        {
            Rectangle pc = parent.ClientRectangle;
            var list = new List<Control>();
            foreach (Control c in parent.Controls) list.Add(c);
            foreach (Control c in list)
            {
                if (!c.Visible) continue;
                Rectangle b = c.Bounds;
                if (b.Right > pc.Width + 2 || b.Bottom > pc.Height + 2 || b.Left < -2 || b.Top < -2)
                {
                    Console.WriteLine("  OUT " + path + "/" + c.GetType().Name + " '" + Short(c.Text) + "' " + b + " parent=" + pc);
                    _issues++;
                }
                if ((c is Label || c is Button || c is CheckBox) && !string.IsNullOrEmpty(c.Text))
                {
                    Size need = TextRenderer.MeasureText(c.Text, c.Font);
                    if (need.Width > c.Width + 2 && c.Width > 0)
                    {
                        Console.WriteLine("  TEXT " + path + "/" + c.GetType().Name + " '" + Short(c.Text) + "' width=" + c.Width + " need=" + need.Width);
                        _issues++;
                    }
                }
                AuditChildren(c, path + "/" + c.GetType().Name);
            }
            for (int i = 0; i < list.Count; i++)
            {
                Control a = list[i];
                if (!a.Visible || !Interactive(a)) continue;
                for (int j = i + 1; j < list.Count; j++)
                {
                    Control b = list[j];
                    if (!b.Visible || !Interactive(b)) continue;
                    Rectangle ra = a.Bounds, rb = b.Bounds;
                    Rectangle r = Rectangle.Intersect(ra, rb);
                    if (r.IsEmpty) continue;
                    long inter = (long)r.Width * r.Height;
                    long min = Math.Min((long)ra.Width * ra.Height, (long)rb.Width * rb.Height);
                    if (min > 0 && inter * 100 / min >= 20)
                    {
                        Console.WriteLine("  OVER " + path + "/" + a.GetType().Name + "'" + Short(a.Text) + "' " + ra +
                            " <> " + b.GetType().Name + "'" + Short(b.Text) + "' " + rb + " inter=" + (inter * 100 / min) + "%");
                        _issues++;
                    }
                }
            }
        }

        private static string Short(string s)
        {
            if (s == null) return "";
            s = s.Replace("\r", " ").Replace("\n", " ");
            return s.Length > 28 ? s.Substring(0, 28) + "…" : s;
        }
    }
}
