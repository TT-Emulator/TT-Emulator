using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 打开系统设置并切到 WiiU 页，回读“屏幕呈现”选择结果并截图。
    /// 用法：WiiUSettingsShot.exe &lt;out.png&gt;
    /// </summary>
    internal static class WiiUSettingsShot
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
                null, "", "", 0, 1, true, "Off", "Off", "jp", "backup",
                wiiuView: "Dual"))
            {
                Console.WriteLine("ResultWiiuView=" + f.ResultWiiuView + " dirty=" + f.ResultWiiuViewDirty);
                f.Show();
                Application.DoEvents();
                TabControl tabs = (TabControl)typeof(SystemSettingsForm)
                    .GetField("_tabs", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                int idx = -1;
                for (int i = 0; i < tabs.TabPages.Count; i++)
                {
                    object tag = tabs.TabPages[i].Tag;
                    if (tag != null && string.Equals(tag.ToString(), "wiiu", StringComparison.OrdinalIgnoreCase))
                    {
                        idx = i;
                        break;
                    }
                }
                if (idx < 0)
                {
                    for (int i = 0; i < tabs.TabPages.Count; i++)
                        if (tabs.TabPages[i].Text.IndexOf("WiiU", StringComparison.OrdinalIgnoreCase) >= 0) idx = i;
                }
                if (idx >= 0) tabs.SelectedIndex = idx;
                Application.DoEvents();
                f.PerformLayout();
                Application.DoEvents();

                object box = typeof(SystemSettingsForm)
                    .GetField("_wiiuViewBox", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                Console.WriteLine("wiiuViewBox=" + (box == null ? "null" : ((ComboBox)box).SelectedIndex.ToString()));
                Console.WriteLine("tab=" + (idx >= 0 ? tabs.TabPages[idx].Text : "not found"));

                string path = args.Length > 0 ? args[0] : "wiiu-settings.png";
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
