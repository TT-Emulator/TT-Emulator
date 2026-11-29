using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>设置页之外的三处布局审计：按键设置、专业核心选项弹窗、主菜单。</summary>
    internal static class UiAuditExtra
    {
        private static int _issues;

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try { AuditKeySettings(); } catch (Exception ex) { Console.WriteLine("KEY EX " + ex.Message); }
            try { AuditCoreOptions(); } catch (Exception ex) { Console.WriteLine("CORE EX " + ex.Message); }
            try { AuditMainMenu(); } catch (Exception ex) { Console.WriteLine("MAIN EX " + ex.Message); }
            Console.WriteLine("EXTRA_ISSUES=" + _issues);
        }

        private static bool Interactive(Control c)
        {
            return c is Button || c is ComboBox || c is TextBox || c is CheckBox ||
                c is RadioButton || c is TrackBar || c is ListBox || c is NumericUpDown;
        }

        private static void AuditChildren(Control parent, string path, bool ignoreBottom)
        {
            Rectangle pc = parent.ClientRectangle;
            var list = new List<Control>();
            foreach (Control c in parent.Controls) list.Add(c);
            foreach (Control c in list)
            {
                if (!c.Visible) continue;
                Rectangle b = c.Bounds;
                bool outX = b.Right > pc.Width + 2 || b.Left < -2;
                bool outY = !ignoreBottom && (b.Bottom > pc.Height + 2 || b.Top < -2);
                if (outX || outY)
                {
                    Console.WriteLine("  OUT " + path + "/" + c.GetType().Name + " '" + Short(c.Text) + "' " + b + " parent=" + pc);
                    _issues++;
                }
                if ((c is Label || c is Button || c is CheckBox) && !string.IsNullOrEmpty(c.Text))
                {
                    Size need = TextRenderer.MeasureText(c.Text, c.Font);
                    if (need.Width > c.Width + 2 && c.Width > 0)
                    {
                        Console.WriteLine("  TEXT " + path + "/" + c.GetType().Name + " '" + Short(c.Text) + "' w=" + c.Width + " need=" + need.Width);
                        _issues++;
                    }
                }
                AuditChildren(c, path + "/" + c.GetType().Name, ignoreBottom);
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
                            " <> " + b.GetType().Name + "'" + Short(b.Text) + "' " + rb);
                        _issues++;
                    }
                }
            }
        }

        private static string Short(string s)
        {
            if (s == null) return "";
            s = s.Replace("\r", " ").Replace("\n", " ");
            return s.Length > 30 ? s.Substring(0, 30) + "…" : s;
        }

        private static void AuditKeySettings()
        {
            using (KeySettingsForm f = new KeySettingsForm(null, null, null))
            {
                f.Show();
                Application.DoEvents();
                f.PerformLayout();
                Console.WriteLine("KEY tabs=" + f.TabCount + " client=" + f.ClientSize);
                foreach (TabPage page in f.Tabs.TabPages)
                {
                    f.Tabs.SelectedTab = page;
                    page.PerformLayout();
                    Console.WriteLine("=== KEY " + page.Tag + " " + page.Text + " client=" + page.ClientSize + " ===");
                    AuditChildren(page, "key:" + page.Tag, false);
                }
                f.Close();
            }
        }

        private static void AuditCoreOptions()
        {
            string[] ids = { "ps", "ss", "nds", "3ds", "psp", "nes", "snes", "md", "pce", "gba" };
            foreach (string id in ids)
            {
                string core = CoreRegistry.CorePath(id);
                if (string.IsNullOrEmpty(core)) { Console.WriteLine("CORE skip " + id); continue; }
                using (CoreOptionsForm f = new CoreOptionsForm(id, core, id))
                {
                    f.Show();
                    Application.DoEvents();
                    f.PerformLayout();
                    Panel panel = null;
                    foreach (Control c in f.Controls) { panel = c as Panel; if (panel != null) break; }
                    Console.WriteLine("=== CORE " + id + " client=" + f.ClientSize + " panel=" + (panel == null ? "null" : panel.ClientSize.ToString()) + " ===");
                    if (panel != null) AuditChildren(panel, "core:" + id, true);
                    f.Close();
                }
            }
        }

        private static void AuditMainMenu()
        {
            using (MainForm f = new MainForm(null, null, true))
            {
                f.Show();
                Application.DoEvents();
                f.PerformLayout();
                MenuStrip menu = null;
                foreach (Control c in f.Controls)
                {
                    menu = c as MenuStrip;
                    if (menu != null) break;
                }
                Console.WriteLine("=== MAIN client=" + f.ClientSize + " menu=" + (menu == null ? "null" : menu.Width + "x" + menu.Height) + " ===");
                if (menu != null)
                {
                    foreach (ToolStripItem item in menu.Items)
                    {
                        if (!item.Visible) continue;
                        if (item.Bounds.Right > menu.Width + 1)
                        {
                            Console.WriteLine("  MENU OUT '" + item.Text + "' " + item.Bounds + " menuW=" + menu.Width);
                            _issues++;
                        }
                        Size need = TextRenderer.MeasureText(item.Text, item.Font);
                        if (need.Width > item.Width + 2)
                        {
                            Console.WriteLine("  MENU TEXT '" + item.Text + "' w=" + item.Width + " need=" + need.Width);
                            _issues++;
                        }
                    }
                }
                f.Close();
            }
        }
    }
}
