using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class ScreenShot
    {
        [STAThread]
        private static void Main(string[] args)
        {
            string path = args.Length > 0 ? args[0] : "screen.png";
            int delay = args.Length > 1 ? int.Parse(args[1]) : 500;

            Application.EnableVisualStyles();
            Application.DoEvents();
            Thread.Sleep(delay);

            Rectangle r = Screen.PrimaryScreen.Bounds;
            using (Bitmap bmp = new Bitmap(r.Width, r.Height))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(r.Left, r.Top, 0, 0, r.Size);
                bmp.Save(path, ImageFormat.Png);
            }

            Console.WriteLine("dpi=" + Screen.PrimaryScreen.Bounds + " -> " + Path.GetFullPath(path));
        }
    }
}
