using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class UiAuditDialogs
    {
        private static int _issues;

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try { AuditMainMenu(); } catch (Exception ex) { Console.WriteLine("MAIN EX " + ex.Message); }
            try { AuditMemoryCard(); } catch (Exception ex) { Console.WriteLine("CARD EX " + ex.Message); }
            try { AuditSavePicker(); } catch (Exception ex) { Console.WriteLine("PICK EX " + ex.Message); }
            Console.WriteLine("DIALOG_ISSUES=" + _issues);
        }

        private static bool Interactive(Control c)
        {
            return c is Button || c is ComboBox || c is TextBox || c is CheckBox ||
                c is RadioButton || c is TrackBar || c is ListBox || c is NumericUpDown;
        }

        private static void Audit(Control parent, string path, bool ignoreBottom)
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
                Audit(c, path + "/" + c.GetType().Name, ignoreBottom);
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

        private static void AuditMainMenu()
        {
            string rom = "TestRoms\\GBA\\MarioKartAdvance.gba";
            string core = CoreRegistry.CorePath("gba");
            using (MainForm f = new MainForm(rom, core, false))
            {
                f.Show();
                Application.DoEvents();
                f.PerformLayout();
                MenuStrip menu = null;
                foreach (Control c in f.Controls) { menu = c as MenuStrip; if (menu != null) break; }
                Console.WriteLine("MAIN client=" + f.ClientSize + " menu=" + (menu == null ? "null" : menu.Width + "x" + menu.Height));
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
                        if (item is ToolStripMenuItem)
                        {
                            ToolStripMenuItem mi = (ToolStripMenuItem)item;
                            if (mi.DropDownItems.Count > 0)
                            {
                                int max = 0;
                                foreach (ToolStripItem di in mi.DropDownItems)
                                {
                                    if (!di.Visible) continue;
                                    int w = TextRenderer.MeasureText(di.Text, di.Font).Width + 50;
                                    if (w > max) max = w;
                                }
                                if (max > 420)
                                {
                                    Console.WriteLine("  MENU WIDE '" + mi.Text + "' need=" + max);
                                    _issues++;
                                }
                            }
                        }
                    }
                }
                f.Close();
            }
        }

        private static void AuditMemoryCard()
        {
            using (MemoryCardManagerForm f = new MemoryCardManagerForm(MemoryCardManager.DefaultCardPath))
            {
                f.Show();
                Application.DoEvents();
                f.PerformLayout();
                Console.WriteLine("CARD client=" + f.ClientSize);
                Audit(f, "card", false);
                f.Close();
            }
        }

        private static void AuditSavePicker()
        {
            var list = new List<SaveCandidate>();
            for (int i = 1; i <= 3; i++)
            {
                list.Add(new SaveCandidate
                {
                    Path = "save" + i + ".sav", Name = "save" + i + ".sav",
                    Length = 32768, Index = i, Valid = true
                });
            }
            using (SavePickerForm f = new SavePickerForm("Test Game", list))
            {
                f.Show();
                Application.DoEvents();
                f.PerformLayout();
                Console.WriteLine("PICK client=" + f.ClientSize);
                Audit(f, "pick", false);
                f.Close();
            }
        }
    }
}
