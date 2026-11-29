using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>整窗截图（含底部“刷新核心/BIOS”按钮）：SettingsFullShot &lt;out.png&gt; [refresh]</summary>
    internal static class SettingsFullShot
    {
        [STAThread]
        private static void Main(string[] args)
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
                if (args.Length > 1 && args[1] == "refresh")
                {
                    typeof(SystemSettingsForm).GetMethod("RefreshCoresAndBios",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(f, null);
                    Application.DoEvents();
                }
                f.PerformLayout();
                Application.DoEvents();
                string path = args.Length > 0 ? args[0] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "screenshots", "settings-full.png");
                using (Bitmap bmp = new Bitmap(f.Width, f.Height))
                {
                    f.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                    bmp.Save(path, ImageFormat.Png);
                }
                Console.WriteLine("saved " + path + " " + f.Width + "x" + f.Height);
                f.Close();
            }
        }
    }
}
