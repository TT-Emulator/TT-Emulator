using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>四个高级机种设置页的截图/越界审计（2026-11-30）。用法：FirmwareSettingsShot.exe [outDir]</summary>
    internal static class FirmwareSettingsShot
    {
        private static int _issues;

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string dir = args.Length > 0
                ? args[0]
                : Path.Combine(StorageLayout.BaseDir, "screenshots", "settings-firmware");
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
                foreach (string id in new[] { "wiiu", "ps3", "x360", "psv" })
                {
                    TabPage page = null;
                    foreach (TabPage p in tabs.TabPages)
                    {
                        if (p.Tag != null && p.Tag.ToString() == id) { page = p; break; }
                    }
                    if (page == null) { Console.WriteLine("[fail] tab " + id + " not found"); ++_issues; continue; }
                    tabs.SelectedTab = page;
                    Application.DoEvents();
                    page.PerformLayout();
                    Application.DoEvents();
                    Console.WriteLine("=== " + id + " " + page.ClientSize + " ===");
                    foreach (Control c in page.Controls)
                    {
                        if (c.Name == "fwStatus" || c is Button)
                        {
                            Console.WriteLine("  " + c.GetType().Name + " " + c.Bounds + " " + OneLine(c.Text));
                        }
                    }
                    Audit(page, id);
                    using (Bitmap b = new Bitmap(page.ClientSize.Width, page.ClientSize.Height))
                    {
                        page.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                        b.Save(Path.Combine(dir, id + ".png"), ImageFormat.Png);
                    }
                }
                f.Close();
            }

            Console.WriteLine("issues=" + _issues);
            Console.WriteLine("saved " + dir);
            Environment.ExitCode = _issues == 0 ? 0 : 1;
        }

        private static string OneLine(string s)
        {
            return (s ?? "").Replace("\r", " / ").Replace("\n", " ");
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
                if (c is Label || c is Button)
                {
                    Size need = TextRenderer.MeasureText(c.Text, c.Font);
                    if (!string.IsNullOrEmpty(c.Text) && need.Width > c.Width + 2 && !(c.Text.Contains("\n")))
                    {
                        Console.WriteLine("  TEXT " + path + "/" + c.GetType().Name + " '" + OneLine(c.Text) +
                            "' w=" + c.Width + " need=" + need.Width);
                    }
                }
            }
        }
    }
}
