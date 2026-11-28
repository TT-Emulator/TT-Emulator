using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class DiscConvertUiTest
    {
        [STAThread]
        private static void Main(string[] args)
        {
            string src = args.Length > 0 ? args[0] : @"E:\baidudownload\恶魔城月下夜想曲日版.mdx";
            string shot = args.Length > 1 ? args[1] : null;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (DiscImageConvertForm form = new DiscImageConvertForm(src))
            {
                form.Show();
                for (int i = 0; i < 10; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(40); }
                if (shot != null)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(shot)));
                    using (Bitmap bmp = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                        bmp.Save(shot, ImageFormat.Png);
                    }
                }
                Console.WriteLine("title=" + form.Text);
                Console.WriteLine("sourceFormat=" + DiscImageConverter.FormatName(src));
                form.Close();
            }
        }
    }
}
