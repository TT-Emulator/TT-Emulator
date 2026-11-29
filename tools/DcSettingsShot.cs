using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class DcSettingsShot
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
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
                TabControl tabs = null;
                foreach (Control c in f.Controls) { tabs = c as TabControl; if (tabs != null) break; }
                if (tabs == null) { Console.WriteLine("no tabs"); return; }
                foreach (TabPage page in tabs.TabPages)
                {
                    if (!page.Text.Contains("DC")) continue;
                    tabs.SelectedTab = page;
                    Application.DoEvents();
                    Bitmap bmp = new Bitmap(page.Width, page.Height);
                    page.DrawToBitmap(bmp, new Rectangle(0, 0, page.Width, page.Height));
                    string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "screenshots");
                    Directory.CreateDirectory(dir);
                    string path = Path.Combine(dir, "dc-settings.png");
                    bmp.Save(path, ImageFormat.Png);
                    Console.WriteLine("saved " + path + " " + bmp.Width + "x" + bmp.Height);
                    return;
                }
                Console.WriteLine("no DC tab; pages=" + tabs.TabPages.Count);
            }
        }
    }
}
