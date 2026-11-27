using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class SettingsTest
    {
        private static readonly BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();

            string report = "";

            using (SystemSettingsForm f = new SystemSettingsForm(ScaleMode.Fit, InactiveMode.Volume20, 80, "", true))
            {
                f.Show();
                Application.DoEvents();

                using (Bitmap bmp = new Bitmap(f.Width, f.Height))
                {
                    f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                    bmp.Save("settings-shot.png", ImageFormat.Png);
                }

                ComboBox device = (ComboBox)typeof(SystemSettingsForm).GetField("_device", Flags).GetValue(f);
                TrackBar volume = (TrackBar)typeof(SystemSettingsForm).GetField("_volumeBar", Flags).GetValue(f);
                Button test = (Button)typeof(SystemSettingsForm).GetField("_btnTest", Flags).GetValue(f);

                // 松开音量条：应调用一次提示音（PlayedToneCount 增加）。
                int before = AudioPlayer.PlayedToneCount;
                typeof(SystemSettingsForm).GetMethod("PreviewVolume", Flags).Invoke(f, null);
                for (int i = 0; i < 15; i++)
                {
                    Application.DoEvents();
                    Thread.Sleep(100);
                }
                int previewTones = AudioPlayer.PlayedToneCount - before;

                // “试听”按钮：播完应恢复可点。
                test.PerformClick();
                bool reenabled = false;
                for (int i = 0; i < 25; i++)
                {
                    Application.DoEvents();
                    Thread.Sleep(100);
                    if (test.Enabled) { reenabled = true; break; }
                }

                report += "system_devices_in_combo=" + device.Items.Count + "\r\n" +
                    "system_selected=" + device.SelectedIndex + "\r\n" +
                    "system_volume=" + volume.Value + "\r\n" +
                    "preview_tones=" + previewTones + "\r\n" +
                    "test_button_reenabled=" + reenabled + "\r\n";

                f.Close();
            }

            KeyBindingConfig cfg = KeyBindingConfig.CreateDefault();
            using (KeySettingsForm k = new KeySettingsForm(cfg))
            {
                k.Show();
                Application.DoEvents();

                using (Bitmap bmp = new Bitmap(k.Width, k.Height))
                {
                    k.DrawToBitmap(bmp, new Rectangle(0, 0, k.Width, k.Height));
                    bmp.Save("keys-shot.png", ImageFormat.Png);
                }

                ListBox list = (ListBox)typeof(KeySettingsForm).GetField("_list", Flags).GetValue(k);
                report += "key_rows=" + list.Items.Count + "\r\n";
                k.Close();
            }

            File.WriteAllText("settings-report.txt", report);
        }
    }
}
