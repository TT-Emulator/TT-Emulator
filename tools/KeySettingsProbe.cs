using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class KeySettingsProbe
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Dictionary<string, KeyBindingConfig> map = new Dictionary<string, KeyBindingConfig>();
            Dictionary<string, GamepadMapping> pads = new Dictionary<string, GamepadMapping>();
            foreach (PlatformDef def in PlatformRegistry.Platforms)
            {
                if (def.Supported && CoreRegistry.HasCore(def.Id))
                {
                    map[def.Id] = KeyBindingConfig.CreateDefaultFor(def.Id);
                    pads[def.Id] = GamepadMapping.CreateDefault();
                }
            }
            KeySettingsForm f = new KeySettingsForm(KeyBindingConfig.CreateDefault(), map, pads);
            f.StartPosition = FormStartPosition.Manual;
            f.Location = new Point(-9000, -9000);
            f.ShowInTaskbar = false;
            f.Show();
            Application.DoEvents();
            BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            List<SettingsNavButton> navs = (List<SettingsNavButton>)typeof(KeySettingsForm).GetField("_navButtons", flags).GetValue(f);
            Console.WriteLine("tabs=" + f.TabCount + " nav=" + (navs == null ? 0 : navs.Count) + " client=" + f.ClientSize);
            if (navs != null) foreach (SettingsNavButton nb in navs) Console.WriteLine("nav: " + nb.Line1 + " | " + nb.Line2);
            foreach (Control pc in f.Tabs.TabPages[1].Controls)
            {
                if (pc is ControllerDiagram)
                {
                    foreach (Control bc in pc.Controls)
                    {
                        Button b = bc as Button;
                        if (b != null)
                        {
                            KeyCapButton cap = b as KeyCapButton;
                            Console.WriteLine("btn: [" + (cap == null ? b.Text : cap.Line1 + " / " + cap.Line2) + "] h=" + b.Height);
                        }
                    }
                }
            }
            Save(f, "_scratch\\keys-system.png");
            for (int i = 0; i < f.TabCount; i++)
            {
                if (string.Equals((string)f.Tabs.TabPages[i].Tag, PlatformRegistry.GbaId, StringComparison.Ordinal))
                {
                    f.Tabs.SelectedIndex = i;
                    Application.DoEvents();
                    Save(f, "_scratch\\keys-gba.png");
                }
                if (string.Equals((string)f.Tabs.TabPages[i].Tag, "ps", StringComparison.Ordinal))
                {
                    f.Tabs.SelectedIndex = i;
                    Application.DoEvents();
                    Save(f, "_scratch\\keys-ps.png");
                }
                if (string.Equals((string)f.Tabs.TabPages[i].Tag, "gc", StringComparison.Ordinal))
                {
                    f.Tabs.SelectedIndex = i;
                    Application.DoEvents();
                    Save(f, "_scratch\\keys-gc.png");
                }
                if (string.Equals((string)f.Tabs.TabPages[i].Tag, "n64", StringComparison.Ordinal))
                {
                    f.Tabs.SelectedIndex = i;
                    Application.DoEvents();
                    Save(f, "_scratch\\keys-n64.png");
                }
                if (string.Equals((string)f.Tabs.TabPages[i].Tag, "psv", StringComparison.Ordinal))
                {
                    f.Tabs.SelectedIndex = i;
                    Application.DoEvents();
                    Save(f, "_scratch\\keys-psv.png");
                }
                if (string.Equals((string)f.Tabs.TabPages[i].Tag, "md", StringComparison.Ordinal) ||
                    string.Equals((string)f.Tabs.TabPages[i].Tag, "ss", StringComparison.Ordinal) ||
                    string.Equals((string)f.Tabs.TabPages[i].Tag, "dc", StringComparison.Ordinal) ||
                    string.Equals((string)f.Tabs.TabPages[i].Tag, "xbox", StringComparison.Ordinal) ||
                    string.Equals((string)f.Tabs.TabPages[i].Tag, "x360", StringComparison.Ordinal) ||
                    string.Equals((string)f.Tabs.TabPages[i].Tag, "nes", StringComparison.Ordinal) ||
                    string.Equals((string)f.Tabs.TabPages[i].Tag, "pce", StringComparison.Ordinal) ||
                    string.Equals((string)f.Tabs.TabPages[i].Tag, "sms", StringComparison.Ordinal) ||
                    string.Equals((string)f.Tabs.TabPages[i].Tag, "wiiu", StringComparison.Ordinal) ||
                    string.Equals((string)f.Tabs.TabPages[i].Tag, "neogeo", StringComparison.Ordinal) ||
                    string.Equals((string)f.Tabs.TabPages[i].Tag, "psp", StringComparison.Ordinal) ||
                    string.Equals((string)f.Tabs.TabPages[i].Tag, "gb", StringComparison.Ordinal) ||
                    string.Equals((string)f.Tabs.TabPages[i].Tag, "gbc", StringComparison.Ordinal))
                {
                    f.Tabs.SelectedIndex = i;
                    Application.DoEvents();
                    Save(f, "_scratch\\keys-" + (string)f.Tabs.TabPages[i].Tag + ".png");
                }
                if (string.Equals((string)f.Tabs.TabPages[i].Tag, PlatformRegistry.GbcId, StringComparison.Ordinal))
                {
                    f.Tabs.SelectedIndex = i;
                    Application.DoEvents();
                    Save(f, "_scratch\\keys-gbc.png");
                }
                if (string.Equals((string)f.Tabs.TabPages[i].Tag, PlatformRegistry.ThreeDsId, StringComparison.Ordinal))
                {
                    f.Tabs.SelectedIndex = i;
                    Application.DoEvents();
                    Save(f, "_scratch\\keys-3ds.png");
                    foreach (Control c in f.Tabs.TabPages[i].Controls)
                    {
                        ListBox lb = c as ListBox;
                        if (lb != null && lb.Name == "keyList" && lb.Items.Count > 0)
                        {
                            lb.TopIndex = Math.Max(0, lb.Items.Count - 1);
                            Application.DoEvents();
                            Save(f, "_scratch\\keys-3ds-bottom.png");
                            break;
                        }
                    }
                }
                if (string.Equals((string)f.Tabs.TabPages[i].Tag, "gamepad", StringComparison.Ordinal))
                {
                    f.Tabs.SelectedIndex = i;
                    Application.DoEvents();
                    Save(f, "_scratch\\keys-gamepad.png");
                }
            }
            f.Close();
            f.Dispose();
        }

        private static void Save(Form f, string path)
        {
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "screenshots", "key-settings");
            Directory.CreateDirectory(dir);
            using (Bitmap b = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
            {
                f.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                string name = Path.GetFileNameWithoutExtension(path) + "-" + Localization.Code + ".png";
                b.Save(Path.Combine(dir, name), ImageFormat.Png);
            }
        }
    }
}
