using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class NdsSplitShot
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            MainForm f = new MainForm(args[0], null, false, null, null, 0, true);
            Timer t = new Timer();
            t.Interval = 7000;
            t.Tick += delegate
            {
                t.Stop();
                using (Bitmap b = new Bitmap(f.Width, f.Height))
                {
                    f.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height));
                    b.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "nds-split-probe.png"), ImageFormat.Png);
                }
                Console.WriteLine("shot " + f.Width + "x" + f.Height);
                f.Close();
            };
            t.Start();
            Application.Run(f);
        }
    }
}
