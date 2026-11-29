using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// Xbox 设置页 + “新建硬盘镜像”对话框截图/布局审计（2026-11-30）。
    /// 用法：XboxSettingsShot.exe [输出目录]
    /// </summary>
    internal static class XboxSettingsShot
    {
        private static int _issues;

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string dir = args.Length > 0
                ? args[0]
                : Path.Combine(StorageLayout.BaseDir, "screenshots", "settings-xbox");
            Directory.CreateDirectory(dir);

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
                TabControl tabs = null;
                foreach (Control c in f.Controls) { tabs = c as TabControl; if (tabs != null) break; }
                if (tabs == null) { Console.WriteLine("[fail] no tabs"); return; }
                TabPage xbox = null;
                foreach (TabPage p in tabs.TabPages)
                {
                    if (p.Tag != null && p.Tag.ToString() == "xbox") { xbox = p; break; }
                }
                if (xbox == null) { Console.WriteLine("[fail] xbox tab not found"); return; }
                tabs.SelectedTab = xbox;
                Application.DoEvents();
                xbox.PerformLayout();
                Application.DoEvents();
                Console.WriteLine("tab=" + xbox.Tag + " client=" + xbox.ClientSize + " dpi=" + Dpi.Factor);
                foreach (Control c in xbox.Controls)
                {
                    Console.WriteLine("  " + c.GetType().Name + " name=" + (c.Name ?? "") +
                        " bounds=" + c.Bounds + " text=" + OneLine(c.Text));
                }
                Audit(xbox, "xbox");

                using (Bitmap b = new Bitmap(xbox.ClientSize.Width, xbox.ClientSize.Height))
                {
                    xbox.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                    b.Save(Path.Combine(dir, "xbox-tab.png"), ImageFormat.Png);
                }
                f.Close();
            }

            using (XboxHddForm dlg = new XboxHddForm())
            {
                dlg.Show();
                Application.DoEvents();
                dlg.PerformLayout();
                Application.DoEvents();
                Audit(dlg, "newhdd");
                using (Bitmap b = new Bitmap(dlg.Width, dlg.Height))
                {
                    dlg.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                    b.Save(Path.Combine(dir, "xbox-newhdd.png"), ImageFormat.Png);
                }
                dlg.Close();
            }

            Console.WriteLine("issues=" + _issues);
            Console.WriteLine("saved " + dir);
            Environment.ExitCode = _issues == 0 ? 0 : 1;
        }

        private static string OneLine(string s)
        {
            return (s ?? "").Replace("\r", " ").Replace("\n", " ");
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
                    Console.WriteLine("  OUT " + path + "/" + c.GetType().Name + " '" + OneLine(c.Text) + "' " + c.Bounds + " page=" + pc);
                    ++_issues;
                }
                if (c is Label || c is Button || c is CheckBox)
                {
                    Size need = TextRenderer.MeasureText(c.Text, c.Font);
                    if (!string.IsNullOrEmpty(c.Text) && need.Width > c.Width + 2)
                    {
                        Console.WriteLine("  TEXT " + path + "/" + c.GetType().Name + " '" + OneLine(c.Text) +
                            "' w=" + c.Width + " need=" + need.Width);
                    }
                }
            }
            for (int i = 0; i < list.Count; i++)
            {
                for (int j = i + 1; j < list.Count; j++)
                {
                    Rectangle r = Rectangle.Intersect(list[i].Bounds, list[j].Bounds);
                    if (r.IsEmpty) continue;
                    long inter = (long)r.Width * r.Height;
                    long min = Math.Min((long)list[i].Width * list[i].Height, (long)list[j].Width * list[j].Height);
                    if (min > 0 && inter * 100 / min >= 10)
                    {
                        Console.WriteLine("  OVER " + path + "/'" + OneLine(list[i].Text) + "' " + list[i].Bounds +
                            " <> '" + OneLine(list[j].Text) + "' " + list[j].Bounds);
                        ++_issues;
                    }
                }
            }
        }
    }
}
