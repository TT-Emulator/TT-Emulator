using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class MainFormTest
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string rom = args.Length > 0 && args[0] != "-" ? args[0] : null;
            string core = args.Length > 1 ? args[1] : null;
            bool smoke = args.Length > 0 && args[0] == "--smoke";
            if (smoke)
            {
                rom = null;
                core = null;
            }

            try
            {
                MainForm form = new MainForm(rom, core, smoke);
                if (!smoke)
                {
                form.Shown += delegate
                {
                    System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                    t.Interval = 1500;
                    t.Tick += delegate
                    {
                        t.Stop();
                        try
                        {
                            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                            StringBuilder sb = new StringBuilder();
                            sb.AppendLine("working_area=" + wa.Width + "x" + wa.Height);
                            sb.AppendLine("bounds=" + form.Bounds);
                            sb.AppendLine("client=" + form.ClientSize);
                            sb.AppendLine("screen=" + Screen.PrimaryScreen.Bounds);

                            using (Bitmap bmp = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
                            {
                                form.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                                bmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "mainform-shot.png"), ImageFormat.Png);
                            }

                            sb.AppendLine("has_game=" + (rom != null));

                            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "mainform-info.txt"), sb.ToString());
                        }
                        catch (Exception ex)
                        {
                            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "mainform-error.txt"), ex.ToString());
                        }

                        form.Close();
                    };
                    t.Start();
                };
                }

                Application.Run(form);
                Console.WriteLine("[ok] form closed");
            }
            catch (Exception ex)
            {
                Console.WriteLine("[error] " + ex);
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "mainform-error.txt"), ex.ToString());
            }
        }
    }
}
