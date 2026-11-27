using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class ThreeDsFrameDump
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            MainForm f = new MainForm(args[0], null, false, null, null, 0, true);
            Timer t = new Timer();
            t.Interval = 15000;
            t.Tick += delegate
            {
                t.Stop();
                try
                {
                    object core = typeof(MainForm).GetField("_core", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                    Bitmap frame = (Bitmap)core.GetType().GetProperty("FrameBitmap").GetValue(core, null);
                    if (frame != null)
                    {
                        using (Bitmap copy = new Bitmap(frame))
                        {
                            copy.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "mk7-raw-frame.png"), ImageFormat.Png);
                        }
                        Console.WriteLine("frame " + frame.Width + "x" + frame.Height);
                    }
                }
                catch (Exception ex) { Console.WriteLine("ERR " + ex.Message); }
                f.Close();
            };
            t.Start();
            Application.Run(f);
        }
    }
}
