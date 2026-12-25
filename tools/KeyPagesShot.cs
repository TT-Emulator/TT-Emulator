using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>按键设置页截图：KeyPagesShot &lt;outDir&gt; [tag...]，默认导 pce/3ds/wiiu。</summary>
    internal static class KeyPagesShot
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string dir = args.Length > 0 ? args[0] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "notes", "key-pages");
            Directory.CreateDirectory(dir);
            List<string> wanted = new List<string>();
            for (int i = 1; i < args.Length; i++) wanted.Add(args[i].ToLowerInvariant());
            if (wanted.Count == 0) { wanted.Add("pce"); wanted.Add("3ds"); wanted.Add("wiiu"); }

            Dictionary<string, KeyBindingConfig> map = new Dictionary<string, KeyBindingConfig>();
            Dictionary<string, GamepadMapping> pads = new Dictionary<string, GamepadMapping>();
            foreach (PlatformDef def in PlatformRegistry.Platforms)
            {
                if (def.Supported && CoreRegistry.HasCore(def.Id))
                {
                    map[def.Id] = KeyBindingConfig.CreateDefaultFor(def.Id);
                    pads[def.Id] = GamepadMapping.CreateDefaultFor(def.Id);
                }
            }
            using (KeySettingsForm f = new KeySettingsForm(KeyBindingConfig.CreateDefault(), map, pads))
            {
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new Point(-32000, -32000);
                f.ShowInTaskbar = false;
                f.Show();
                Application.DoEvents();
                foreach (string tag in wanted)
                {
                    int idx = -1;
                    for (int i = 0; i < f.TabCount; i++)
                    {
                        if (string.Equals((string)f.Tabs.TabPages[i].Tag, tag, StringComparison.OrdinalIgnoreCase)) { idx = i; break; }
                    }
                    if (idx < 0) { Console.WriteLine("no page " + tag); continue; }
                    f.Tabs.SelectedIndex = idx;
                    Application.DoEvents();
                    TabPage page = f.Tabs.TabPages[idx];
                    page.PerformLayout();
                    Application.DoEvents();
                    using (Bitmap b = new Bitmap(page.ClientSize.Width, page.ClientSize.Height))
                    {
                        page.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                        b.Save(Path.Combine(dir, tag + ".png"), ImageFormat.Png);
                    }
                    Console.WriteLine("saved " + tag + " " + page.ClientSize);
                }
                f.Close();
            }
        }
    }
}
