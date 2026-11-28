using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class SettingsFeatureTest
    {
        private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            string card = Path.Combine(Path.GetTempPath(), "retrotool-card-test.mcd");
            if (File.Exists(card)) File.Delete(card);
            MemoryCardManager.Create(card, false);

            Dictionary<string, string> sel = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            sel["ps"] = "pcsx_rearmed_libretro.dll";
            using (SystemSettingsForm f = new SystemSettingsForm(ScaleMode.Fit, InactiveMode.None, 100, "", true,
                GbDisplay.AutoModel, GbDisplay.DefaultPalette, true, true, null,
                "Top/Bottom", 0, "Touch", "DS", true, "Split", "", true, "Cubic", false, false, false,
                false, false, false, "off", 100, true, "none", "", false, "", 2.8f, 6.0f,
                "480x272", "JIT", false, true, true, sel, card, 2, 3, true))
            {
                f.Show();
                Application.DoEvents();
                ComboBox pad1 = (ComboBox)typeof(SystemSettingsForm).GetField("_pad1Box", Flags).GetValue(f);
                ComboBox pad2 = (ComboBox)typeof(SystemSettingsForm).GetField("_pad2Box", Flags).GetValue(f);
                Console.WriteLine("pad_boxes=" + pad1.Items.Count + "/" + pad2.Items.Count +
                    " selected=" + pad1.SelectedIndex + "/" + pad2.SelectedIndex);
                TabControl tabs = (TabControl)typeof(SystemSettingsForm).GetField("_tabs", Flags).GetValue(f);
                int psIndex = -1;
                for (int i = 0; i < tabs.TabPages.Count; i++)
                    if (string.Equals((string)tabs.TabPages[i].Tag, "ps", StringComparison.Ordinal)) psIndex = i;
                Console.WriteLine("ps_tab=" + psIndex);
                tabs.SelectedIndex = psIndex;
                Application.DoEvents();
                int combos = 0, boxes = 0;
                foreach (Control c in tabs.TabPages[psIndex].Controls)
                {
                    if (c is ComboBox)
                    {
                        combos++;
                        ComboBox cb = (ComboBox)c;
                        Console.WriteLine("combo_items=" + cb.Items.Count);
                        foreach (object item in cb.Items) Console.WriteLine("  item=" + item);
                    }
                    if (c is TextBox) boxes++;
                }
                Console.WriteLine("ps_combos=" + combos + " ps_boxes=" + boxes);
                Console.WriteLine("nav_count=" + ((List<Button>)typeof(SystemSettingsForm).GetField("_navButtons", Flags).GetValue(f)).Count);
                using (Bitmap bmp = new Bitmap(f.Width, f.Height))
                {
                    f.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                    Directory.CreateDirectory("_scratch");
                    bmp.Save("_scratch\\settings-ps-core-card.png", ImageFormat.Png);
                }
                foreach (Control c in tabs.TabPages[psIndex].Controls)
                {
                    ComboBox cb = c as ComboBox;
                    if (cb != null && cb.Items.Count > 0)
                    {
                        cb.SelectedIndex = cb.Items.Count - 1;
                        break;
                    }
                }
                typeof(SystemSettingsForm).GetMethod("BtnOkClick", Flags).Invoke(f, new object[] { null, EventArgs.Empty });
                string picked;
                f.ResultCoreSelections.TryGetValue("ps", out picked);
                Console.WriteLine("result_core_ps=" + picked);
                f.Close();
            }
            Console.WriteLine("card=" + new FileInfo(card).Length);
        }
    }
}
