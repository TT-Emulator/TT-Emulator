using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>设置页 PS2 选项卡截图探针（300% DPI，锁定 ps2 选项卡，不激活窗口）。</summary>
    internal static class SettingsPs2Shot
    {
        [DllImport("user32.dll")]
        private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);

        [STAThread]
        private static void Main(string[] args)
        {
            try { SetThreadDpiAwarenessContext((IntPtr)(-4)); } catch { }
            string outPath = args.Length > 0 ? args[0] : "settings-ps2.png";
            string tabId = args.Length > 1 ? args[1] : "ps2";
            Application.EnableVisualStyles();
            try
            {
                using (SystemSettingsForm f = new SystemSettingsForm(
                    ScaleMode.Fit, InactiveMode.None, 100, "", true,
                    "Auto", "Grayscale", true, true,
                    tabId, "Top/Bottom", 0, "Touch", "DS", true, "Split", "", false, "Cubic",
                    false, false, false, false, false, false, "Off", 100,
                    false, "Auto", "", false, "", 1f, 1f))
                {
                    f.StartPosition = FormStartPosition.Manual;
                    f.Location = new Point(-30000, -30000);
                    f.ShowInTaskbar = false;
                    f.Show();
                    Application.DoEvents();
                    f.Refresh();
                    Console.WriteLine("dpi=" + Dpi.Factor + " size=" + f.Width + "x" + f.Height +
                        " tabs=" + f.TabCount);
                    if (f.Tabs != null)
                    {
                        Console.WriteLine("tabctl=" + f.Tabs.Bounds + " page=" + (f.Tabs.SelectedTab == null ? "null" : f.Tabs.SelectedTab.ClientSize.ToString()));
                        foreach (Control fc in f.Controls)
                        {
                            if (fc is Label || fc is Button || fc is CheckBox)
                                Console.WriteLine("form " + fc.GetType().Name + " [" + fc.Text + "] " + fc.Bounds);
                        }
                    }
                    if (f.Tabs != null && f.Tabs.SelectedTab != null)
                    {
                        foreach (Control c in f.Tabs.SelectedTab.Controls)
                        {
                            if (c is Label && !string.IsNullOrEmpty(c.Text))
                                Console.WriteLine("label [" + c.Text + "] " + c.Bounds + " auto=" + ((Label)c).AutoSize);
                        }
                    }
                    using (Bitmap bmp = new Bitmap(f.Width, f.Height))
                    {
                        f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                        bmp.Save(outPath, ImageFormat.Png);
                    }
                    Console.WriteLine("saved " + outPath);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("ERROR " + ex);
            }
        }
    }
}
