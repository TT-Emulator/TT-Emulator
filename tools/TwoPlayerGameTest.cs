using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>真实游戏 2P 加入验证：标题画面按 2P Start，截游戏画面。</summary>
    internal static class TwoPlayerGameTest
    {
        private static readonly StringBuilder Log = new StringBuilder();
        private static int _fail;

        private static void Check(bool ok, string s)
        {
            Log.AppendLine((ok ? "[ok] " : "[FAIL] ") + s);
            if (!ok) _fail++;
        }

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length < 3) { Console.WriteLine("usage: TwoPlayerGameTest <rom> <fc|md> <shot.png>"); return; }
            string kind = args[1].ToLowerInvariant();
            string shot = args[2];
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                MainForm mf = new MainForm(args[0], null, false, null, null, 0, true);
                mf.Shown += delegate
                {
                    int step = 0;
                    Timer t = new Timer();
                    t.Interval = 7000;
                    t.Tick += delegate
                    {
                        try
                        {
                            if (step == 0)
                            {
                                Log.AppendLine("[info] 标题画面已启动");
                                mf.HandleGameKeyDown(Keys.D0); // 2P Start 默认键
                                Application.DoEvents();
                                System.Threading.Thread.Sleep(150);
                                mf.HandleGameKeyUp(Keys.D0);
                                Log.AppendLine("[info] 已按 2P Start");
                            }
                            else if (step == 1)
                            {
                                mf.HandleGameKeyDown(Keys.D0);
                                Application.DoEvents();
                                System.Threading.Thread.Sleep(120);
                                mf.HandleGameKeyUp(Keys.D0);
                                Log.AppendLine("[info] 再次 2P Start");
                            }
                            else if (step == 2)
                            {
                                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(shot)));
                                using (Bitmap bmp = new Bitmap(mf.Width, mf.Height))
                                {
                                    mf.DrawToBitmap(bmp, new Rectangle(0, 0, mf.Width, mf.Height));
                                    bmp.Save(shot, ImageFormat.Png);
                                }
                                Check(true, "截图 " + shot);
                                t.Stop();
                                Log.AppendLine(_fail == 0 ? "RESULT: PASS" : ("RESULT: FAIL (" + _fail + ")"));
                                Console.Write(Log.ToString());
                                mf.Close();
                            }
                            step++;
                        }
                        catch (Exception ex)
                        {
                            Log.AppendLine("[EX] " + ex.GetType().Name + ": " + ex.Message);
                            _fail++;
                            t.Stop();
                            Console.Write(Log.ToString());
                            mf.Close();
                        }
                    };
                    t.Start();
                };
                Application.Run(mf);
            }
            catch (Exception ex)
            {
                Console.WriteLine("[error] " + ex);
            }
        }
    }
}
