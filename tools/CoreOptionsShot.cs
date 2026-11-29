using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class CoreOptionsShot
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            string id = args.Length > 0 ? args[0] : "psp";
            string core = args.Length > 1 ? args[1] : CoreRegistry.CorePath(id);
            using (CoreOptionsForm f = new CoreOptionsForm(id, core, id))
            {
                f.Show();
                Application.DoEvents();
                f.PerformLayout();
                int cbi = 0;
                foreach (Control c in f.Controls)
                {
                    Panel p = c as Panel;
                    if (p == null) continue;
                    foreach (Control x in p.Controls)
                    {
                        ComboBox cb = x as ComboBox;
                        if (cb == null || cbi++ >= 8) continue;
                        Console.WriteLine("combo text=[" + cb.Text + "] sel=" + cb.SelectedIndex + " items=" + cb.Items.Count);
                        for (int k = 0; k < Math.Min(3, cb.Items.Count); k++) Console.WriteLine("  item=" + cb.Items[k]);
                    }
                }
                using (Bitmap b = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                {
                    f.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                    string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "bin", "_scratch");
                    Directory.CreateDirectory(dir);
                    string path = Path.Combine(dir, "coreopt-" + id + ".png");
                    b.Save(path, ImageFormat.Png);
                    Console.WriteLine("shot=" + path + " client=" + f.ClientSize);
                }
                f.Close();
            }
        }
    }
}
