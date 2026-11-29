using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>记忆卡管理器 DPI/布局探针：按当前显示器 DPI 建窗体并 DrawToBitmap，不激活窗口。</summary>
    internal static class MemCardShot
    {
        [DllImport("user32.dll")]
        private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);

        [STAThread]
        private static void Main(string[] args)
        {
            try { SetThreadDpiAwarenessContext((IntPtr)(-4)); } catch { }
            string card = args.Length > 0 ? args[0] : null;
            string outPath = args.Length > 1 ? args[1] : "memcard-shot.png";
            if (Environment.GetEnvironmentVariable("MEMCARD_SHOT_INUSE") == "1" && !string.IsNullOrEmpty(card))
            {
                CardUsage.Mark(card, "测试核心");
            }
            Application.EnableVisualStyles();
            try
            {
                using (MemoryCardManagerForm f = new MemoryCardManagerForm(card))
                {
                    f.StartPosition = FormStartPosition.Manual;
                    f.Location = new Point(-30000, -30000);
                    f.ShowInTaskbar = false;
                    f.Show();
                    Application.DoEvents();
                    f.Refresh();
                    Console.WriteLine("dpi=" + Dpi.Factor + " size=" + f.Width + "x" + f.Height +
                        " client=" + f.ClientSize.Width + "x" + f.ClientSize.Height);
                    ListView lv = null;
                    foreach (Control c in f.Controls) if (c is ListView) lv = (ListView)c;
                    if (lv != null)
                    {
                        Console.WriteLine("list client=" + lv.ClientSize.Width + "x" + lv.ClientSize.Height);
                        for (int i = 0; i < lv.Columns.Count; i++)
                            Console.WriteLine("col" + i + " " + lv.Columns[i].Text + " w=" + lv.Columns[i].Width);
                        if (lv.Items.Count > 0 && Environment.GetEnvironmentVariable("MEMCARD_SHOT_SELECT") == "1")
                        {
                            lv.Items[0].Selected = true;
                            lv.Items[0].Focused = true;
                            f.Refresh();
                            Application.DoEvents();
                        }
                    }
                    foreach (Control c in f.Controls)
                    {
                        if (c is Button || c is ListView || c is PictureBox || c is Label || c is ComboBox)
                        {
                            Console.WriteLine(c.GetType().Name + " [" + c.Text + "] " + c.Bounds);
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
