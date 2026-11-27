using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 3DS 真机验收（用 Citra NAND 里已安装的 NCCH，改名 .cxi）：
    ///   1) 核心能否加载并出画面、帧尺寸是不是 400×480；
    ///   2) 自由布局（双窗口）：主窗口只画上屏 400×240，下屏窗口 320×240；
    ///   3) 下屏触摸映射；
    ///   4) 3D 红蓝（anaglyph）截图。
    /// 用法：ThreeDsTest.exe &lt;game.cxi&gt; [core]
    /// </summary>
    internal static class ThreeDsTest
    {
        private static string _report;
        private static int _fail;
        private static MainForm _form;
        private static Type _t;
        private static readonly BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;

        private static void Check(bool ok, string name)
        {
            _report += (ok ? "[ok]   " : "[FAIL] ") + name + "\r\n";
            if (!ok) _fail++;
        }

        private static object Field(string name) { return _t.GetField(name, Flags).GetValue(_form); }

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length < 1) { Console.WriteLine("usage: ThreeDsTest <game.cxi> [core]"); return; }

            string rom = args[0];
            string core = args.Length > 1 ? args[1] : null;
            string cfg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config", "settings.txt");
            string backup = File.Exists(cfg) ? File.ReadAllText(cfg) : "";

            /* 想测 3D 时用 ThreeDsTest.exe <cxi> <core> --3d anaglyph */
            string threed = "off";
            bool single = false;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--3d") threed = args[i + 1];
                if (args[i] == "--single") single = true;
            }
            for (int i = 0; i < args.Length; i++) if (args[i] == "--single") single = true;

            string patched = System.Text.RegularExpressions.Regex.Replace(backup, "(?m)^ndsview=.*$", single ? "ndsview=Split" : "ndsview=Free");
            patched = System.Text.RegularExpressions.Regex.Replace(patched, "(?m)^threed=.*$", "threed=" + threed);
            if (!patched.Contains("ndsview=")) patched += single ? "\r\nndsview=Split\r\n" : "\r\nndsview=Free\r\n";
            if (!patched.Contains("threed=")) patched += "\r\nthreed=" + threed + "\r\n";
            File.WriteAllText(cfg, patched);

            _t = typeof(MainForm);
            try
            {
                _form = new MainForm(rom, core, false, null, null, 0, true);
                _form.Shown += delegate
                {
                    Timer timer = new Timer();
                    timer.Interval = 14000;
                    timer.Tick += delegate
                    {
                        timer.Stop();
                        try { Run(threed, single); }
                        catch (Exception ex) { _report += "[error] " + ex + "\r\n"; _fail++; }
                        finally
                        {
                            string suffix = threed == "off" ? "" : "-3d";
                            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "threeds-report" + suffix + ".txt"),
                                _report, Encoding.UTF8);
                            Console.Write(_report);
                            Console.WriteLine(_fail == 0 ? "[done] all ok" : "[done] failures: " + _fail);
                            _form.Close();
                            try
                            {
                                string restored = System.Text.RegularExpressions.Regex.Replace(backup, "(?m)^ndsview=.*$", "ndsview=Split");
                                File.WriteAllText(cfg, restored);
                            }
                            catch { }
                        }
                    };
                    timer.Start();
                };
                Application.Run(_form);
            }
            catch (Exception ex)
            {
                Console.WriteLine("[error] " + ex);
            }
        }

        private static void Run(string threed, bool single)
        {
            LibretroCore core = (LibretroCore)Field("_core");
            Check(_form != null && core != null && core.HasGame, "3DS 核心加载了游戏");
            if (core == null || !core.HasGame) return;

            Check((int)Field("_platform") == (int)RetroPlatform.ThreeDS, "平台识别为 3DS");

            Bitmap frame = null;
            lock (core.FrameLock) { frame = core.FrameBitmap; }
            Check(frame != null && frame.Width == 400 && frame.Height == 480,
                "帧尺寸 400×480（" + (frame == null ? "null" : frame.Width + "×" + frame.Height) + "）");

            Rectangle top = ScreenGeometry.TopRect(frame, RetroPlatform.ThreeDS);
            Rectangle bottomRect = ScreenGeometry.BottomRect(frame, RetroPlatform.ThreeDS);
            Check(top == new Rectangle(0, 0, 400, 240), "上屏 400×240（" + top + "）");
            Check(bottomRect == new Rectangle(40, 240, 320, 240), "下屏 320×240 居中（" + bottomRect + "）");

            Form bf = (Form)Field("_bottomForm");
            if (single)
            {
                Check(bf == null || bf.IsDisposed, "单窗口模式：没有下屏独立窗口");
                Save(_form, "_scratch\\threeds-single.png");
                _report += "[info] 单窗口截图 _scratch\\threeds-single.png\r\n";
                return;
            }
            Check(bf != null && !bf.IsDisposed, "双窗口：下屏独立窗口已创建");
            if (bf != null)
            {
                Rectangle area = (Rectangle)typeof(MainForm).GetProperty("ContentArea", Flags).GetValue(_form, null);
                MenuStrip menu = (MenuStrip)_t.GetField("_menu", Flags).GetValue(_form);
                int menuH = (menu != null && menu.Visible) ? menu.Height : 0;
                /* 3DS：下屏高度与上屏画面一致，宽 = 高×4/3（不强行同宽） */
                int picH = area.Height - menuH;
                int wantBottomW = (int)Math.Round(picH * 4.0 / 3.0);
                Check(Math.Abs(bf.ClientSize.Width - (wantBottomW + 2 * Dpi.S(4))) <= 6,
                    "下屏窗口宽 = 高×4/3 + 边框（" + bf.ClientSize.Width + " vs " + (wantBottomW + 2 * Dpi.S(4)) + "）");
                Check(Math.Abs(bf.ClientSize.Height - (picH + Dpi.S(4))) <= 6,
                    "下屏窗口高与上屏画面一致（" + bf.ClientSize.Height + " vs " + (picH + Dpi.S(4)) + "）");
                Rectangle bcScreen = bf.RectangleToScreen(new Rectangle(Dpi.S(4), 0, wantBottomW, picH));
                Rectangle topPic = _form.RectangleToScreen(new Rectangle(area.X, area.Y + menuH, area.Width, picH));
                int centerOff = Math.Abs((bcScreen.X + bcScreen.Width / 2) - (topPic.X + topPic.Width / 2));
                Check(centerOff <= 6, "下屏窗口在上屏下方水平居中（偏移 " + centerOff + "px）");
                Check(wantBottomW < area.Width, "下屏比上屏窄（真机比例）：" + wantBottomW + " < " + area.Width);
            }

            long fpsFrames = core.FrameCount;
            long paint0 = (long)Field("PaintCount");
            System.Threading.Thread.Sleep(5000);
            long fpsFrames2 = core.FrameCount;
            long paint1 = (long)Field("PaintCount");
            double fps = (fpsFrames2 - fpsFrames) / 5.0;
            _report += "[info] 5 秒内：核心帧 " + (fpsFrames2 - fpsFrames) + "，重绘 " + (paint1 - paint0) +
                "，约 " + fps.ToString("0.0") + " fps\r\n";
            Check(fps > 50, "核心帧率 ≥50fps（" + fps.ToString("0.0") + "）");

            /* 触摸：下屏窗口中心 → 应落在下屏（帧坐标 y 240..480） */
            if (bf != null)
            {
                MethodInfo down = bf.GetType().GetMethod("OnMouseDown", Flags);
                Point c = new Point(bf.ClientSize.Width / 2, bf.ClientSize.Height / 2);
                down.Invoke(bf, new object[] { new MouseEventArgs(MouseButtons.Left, 1, c.X, c.Y, 0) });
                Application.DoEvents();
                short px = (short)FieldCore(core, "_pointerX");
                short py = (short)FieldCore(core, "_pointerY");
                bool isDown = (bool)FieldCore(core, "_pointerDown");
                MethodInfo up = bf.GetType().GetMethod("OnMouseUp", Flags);
                up.Invoke(bf, new object[] { new MouseEventArgs(MouseButtons.Left, 1, c.X, c.Y, 0) });
                Application.DoEvents();
                Check(isDown, "下屏窗口点击 → 核心收到触摸");
                /* 下屏中心 = 帧坐标 (200, 360) → 归一化 y ≈ 16383 */
                Check(Math.Abs(py - 16383) < 4000, "触摸落点在下屏区域（帧坐标 " + px + "," + py + "，期望 y≈16383）");
            }

            string suffix = threed == "off" ? "" : "-3d";
            Save(_form, "_scratch\\threeds-main" + suffix + ".png");
            if (bf != null) Save(bf, "_scratch\\threeds-bottom" + suffix + ".png");
            _report += "[info] 截图 _scratch\\threeds-main" + suffix + ".png / threeds-bottom" + suffix + ".png\r\n";
            if (frame != null) SaveFrame(frame, Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                "_scratch", "threeds-frame" + suffix + ".png"));
        }

        private static object FieldCore(LibretroCore core, string name)
        {
            return typeof(LibretroCore).GetField(name, Flags).GetValue(core);
        }

        private static void Save(Form f, string path)
        {
            using (Bitmap bmp = new Bitmap(Math.Max(1, f.ClientSize.Width), Math.Max(1, f.ClientSize.Height)))
            {
                f.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                bmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, path), ImageFormat.Png);
            }
        }

        private static void SaveFrame(Bitmap frame, string path)
        {
            lock (frame)
            {
                using (Bitmap copy = new Bitmap(frame.Width, frame.Height))
                {
                    using (Graphics g = Graphics.FromImage(copy)) g.DrawImage(frame, 0, 0);
                    copy.Save(path, ImageFormat.Png);
                }
            }
        }
    }
}
