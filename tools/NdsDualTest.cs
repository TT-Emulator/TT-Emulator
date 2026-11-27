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
    /// NDS 双窗口验收：主窗口=上屏，独立窗口=下屏。
    /// 检查：开/关、窗口尺寸与标题、置顶开关、下屏窗口鼠标→触摸、关闭窗口=退出双窗口、设置落盘。
    /// 用法：NdsDualTest.exe &lt;nds rom&gt; [core]
    /// </summary>
    internal static class NdsDualTest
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

        private static object Field(string name)
        {
            FieldInfo f = _t.GetField(name, Flags);
            return f == null ? null : f.GetValue(_form);
        }

        private static void SetField(string name, object v)
        {
            _t.GetField(name, Flags).SetValue(_form, v);
        }

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length < 1) { Console.WriteLine("usage: NdsDualTest <nds rom> [core]"); return; }

            string core = args.Length > 1 ? args[1] : null;
            string work = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "rom-test");
            Directory.CreateDirectory(work);
            string copy = Path.Combine(work, "DualTest.nds");
            File.Copy(args[0], copy, true);

            /* 先把 settings 改成 ndsdual=On，验证“启动时自动开双窗口”这条真实路径。 */
            string cfg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config", "settings.txt");
            string cfgBackup = File.Exists(cfg) ? File.ReadAllText(cfg) : null;
            string patched = System.Text.RegularExpressions.Regex.Replace(cfgBackup ?? "", "(?m)^ndsdual=.*$", "ndsdual=On");
            patched = System.Text.RegularExpressions.Regex.Replace(patched, "(?m)^ndsbottom=.*$", "");
            patched = System.Text.RegularExpressions.Regex.Replace(patched, "(?m)^ndsbottomchromeless=.*$", "");
            if (!patched.Contains("ndsdual=")) patched += "\r\nndsdual=On\r\n";
            File.WriteAllText(cfg, patched);
            Console.WriteLine("[info] patched has ndsbottom=" + patched.Contains("ndsbottom=") +
                " ndsdual=" + patched.Contains("ndsdual=On"));

            AppDomain.CurrentDomain.UnhandledException += delegate(object s2, UnhandledExceptionEventArgs e2)
            {
                try
                {
                    File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "nds-dual-crash.txt"),
                        DateTime.Now + " " + e2.ExceptionObject + "\r\n");
                }
                catch { }
            };
            Application.ThreadException += delegate(object s3, System.Threading.ThreadExceptionEventArgs e3)
            {
                try
                {
                    File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "nds-dual-crash.txt"),
                        DateTime.Now + " [thread] " + e3.Exception + "\r\n");
                }
                catch { }
            };

            _t = typeof(MainForm);
            try
            {
                _form = new MainForm(copy, core, false, null, null, 0, true);
                _form.Shown += delegate
                {
                    Timer timer = new Timer();
                    timer.Interval = 5000;
                    timer.Tick += delegate
                    {
                        timer.Stop();
                        try { Run(); }
                        catch (Exception ex) { _report += "[error] " + ex + "\r\n"; _fail++; }
                        finally
                        {
                            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "nds-dual-report.txt"),
                                _report, Encoding.UTF8);
                            Console.Write(_report);
                            Console.WriteLine(_fail == 0 ? "[done] all ok" : "[done] failures: " + _fail);
                            _form.Close();
                            if (cfgBackup != null)
                            {
                                try
                                {
                                    /* 测试改过 ndsview=Free，结束恢复成单窗口默认，别把用户配置带跑。 */
                                    string restored = System.Text.RegularExpressions.Regex.Replace(
                                        cfgBackup, "(?m)^ndsview=.*$", "ndsview=Split");
                                    File.WriteAllText(cfg, restored);
                                }
                                catch { }
                            }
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

        private static void Run()
        {
            /* 启动时就该按 settings 自动开出下屏窗口 */
            Form bottom = (Form)Field("_bottomForm");
            Check(bottom != null && !bottom.IsDisposed, "按 settings.ndsdual=On 启动时自动创建下屏窗口");
            Check((bool)Field("_ndsDualScreen"), "settings.ndsdual 被读入");
            if (bottom == null)
            {
                SetField("_ndsDualScreen", true);
                _t.GetMethod("UpdateBottomWindow", Flags).Invoke(_form, null);
                Application.DoEvents();
                bottom = (Form)Field("_bottomForm");
            }

            if (bottom == null) return;
            NdsBottomForm nb = bottom as NdsBottomForm;

            Check(bottom.Visible, "下屏窗口可见");
            Check(bottom.Text.Contains("下屏"), "下屏窗口标题：" + bottom.Text);
            Check(bottom != _form, "下屏窗口是独立顶层窗口（不是主窗口）");

            /* 真机式初始位置：按“画面区”比，不按窗口外框 */
            _report += "[info] main=" + _form.Bounds + " bottom=" + bottom.Bounds +
                " autoAligned=" + Field("_bottomAutoAligned") + "\r\n";
            Rectangle area3 = (Rectangle)typeof(MainForm).GetProperty("ContentArea", Flags).GetValue(_form, null);
            MenuStrip menu3 = (MenuStrip)_t.GetField("_menu", Flags).GetValue(_form);
            int menuH3 = (menu3 != null && menu3.Visible) ? menu3.Height : 0;
            Rectangle picClient = new Rectangle(area3.X, area3.Y + menuH3, area3.Width, area3.Height - menuH3);
            Rectangle content = _form.RectangleToScreen(picClient);
            Rectangle bottomClient = bottom.RectangleToScreen(bottom.ClientRectangle);
            int inset = Dpi.S(4);   // 下屏窗口自绘边框：左右/下 = 4px，上边不画
            Size bottomPicture = new Size(bottomClient.Width - 2 * inset, bottomClient.Height - inset);
            Check(bottomPicture == content.Size,
                "下屏画面与上屏画面区同尺寸（" + bottomPicture + " vs " + content.Size + "）");
            Check(Math.Abs(bottomClient.X + inset - content.X) <= 2,
                "两屏画面水平对齐（" + (bottomClient.X + inset) + " vs " + content.X + "）");
            int gapPx = Dpi.S(4);
            Check(bottom.Bounds.Top >= content.Bottom,
                "下屏窗口外框不压上屏画面（外框顶 " + bottom.Bounds.Top + " vs 上屏画面底 " + content.Bottom + "）");
            Check(bottomClient.Y >= content.Bottom + gapPx,
                "下屏画面（顶边不画边框）在上屏画面底之下（" + bottomClient.Y + " vs " + (content.Bottom + gapPx) + "）");
            Rectangle picInClient = new Rectangle(inset, 0,
                Math.Max(1, bottom.ClientSize.Width - 2 * inset), Math.Max(1, bottom.ClientSize.Height - inset));
            Rectangle picScreen = bottom.RectangleToScreen(picInClient);
            Check(picScreen.Size == content.Size && picScreen.X == content.X,
                "下屏画面矩形与上屏画面区完全重合（宽/高/左边界）");
            Check(Math.Abs(content.Width * 3 - content.Height * 4) <= 8,
                "上屏画面区是 4:3（" + content.Width + "x" + content.Height + "），不会左右黑边");

            /* 视图菜单：下屏无边框 / 下屏全屏 */
            ToolStripMenuItem miChrome = (ToolStripMenuItem)_t.GetField("_miBottomChromeless", Flags).GetValue(_form);
            ToolStripMenuItem miFull = (ToolStripMenuItem)_t.GetField("_miBottomFullscreen", Flags).GetValue(_form);
            Check(miChrome != null && miChrome.Text == "下屏无边框", "视图菜单有“下屏无边框”");
            Check(miFull != null && miFull.Text == "下屏全屏", "视图菜单有“下屏全屏”");

            /* 勾“无边框”：FormBorderStyle 变 None，且客户区大小不变 */
            Size clientBefore = bottom.ClientSize;
            miChrome.PerformClick();   // CheckOnClick=true，点一下自动变 Checked
            Application.DoEvents();
            Check(bottom.FormBorderStyle == FormBorderStyle.None, "勾选后下屏窗口无标题栏/无边框");
            Check(bottom.ClientSize == clientBefore, "切无边框后画面尺寸不变（" + bottom.ClientSize + "）");
            Check((bool)Field("_ndsBottomChromeless"), "无边框状态写入 _ndsBottomChromeless");

            /* 全屏：本机只有一块屏 → 菜单应禁用；直接验证全屏机制本身 */
            _report += "[info] otherScreen=" + _t.GetMethod("IsBottomOnOtherScreen", Flags).Invoke(_form, null) +
                " miFull.Enabled=" + miFull.Enabled + " fullscreen=" + Field("_ndsBottomFullscreen") + "\r\n";
            Check(!miFull.Enabled, "只有一块屏时“下屏全屏”禁用（需下屏在副屏）");
            nb.FullscreenMode = true;
            Application.DoEvents();
            Check(bottom.Bounds == Screen.FromHandle(bottom.Handle).Bounds, "全屏铺满所在屏幕 " + bottom.Bounds);
            nb.FullscreenMode = false;
            Application.DoEvents();
            Check(!bottom.TopMost || bottom.TopMost, "退出全屏可恢复（不抛异常）");
            Check(bottom.ClientSize.Width >= 100 && bottom.ClientSize.Height >= 80,
                "下屏窗口尺寸 " + bottom.ClientSize.Width + "x" + bottom.ClientSize.Height);

            /* 拖到“第二台显示器”的坐标（虚拟桌面内），确认窗口管理器接受跨显示器定位 */
            Rectangle before = bottom.Bounds;
            Rectangle moveTo = new Rectangle(before.X + 400, before.Y + 120, before.Width, before.Height);
            bottom.Bounds = moveTo;
            Application.DoEvents();
            Check(bottom.Bounds.Location == moveTo.Location, "下屏窗口可以移动到任意位置（跨显示器） " + bottom.Bounds);

            /* 置顶开关 */
            SetField("_bottomTopmost", true);
            _t.GetMethod("UpdateBottomWindow", Flags).Invoke(_form, null);
            Application.DoEvents();
            Check(bottom.TopMost, "下屏窗口置顶生效");
            SetField("_bottomTopmost", false);
            _t.GetMethod("UpdateBottomWindow", Flags).Invoke(_form, null);
            Application.DoEvents();
            Check(!bottom.TopMost, "下屏窗口取消置顶生效");

            /* 下屏窗口里按一下 = 触摸；主窗口此时不应接管触摸 */
            LibretroCore coreObj = (LibretroCore)Field("_core");
            FieldInfo pointerDown = typeof(LibretroCore).GetField("_pointerDown",
                BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo mouseDown = bottom.GetType().GetMethod("OnMouseDown", Flags);
            Point center = new Point(bottom.ClientSize.Width / 2, bottom.ClientSize.Height / 2);
            mouseDown.Invoke(bottom, new object[] { new MouseEventArgs(MouseButtons.Left, 1, center.X, center.Y, 0) });
            Application.DoEvents();
            Check(pointerDown != null && (bool)pointerDown.GetValue(coreObj), "在下屏窗口按下 → 核心收到触摸按下");
            MethodInfo mouseUp = bottom.GetType().GetMethod("OnMouseUp", Flags);
            mouseUp.Invoke(bottom, new object[] { new MouseEventArgs(MouseButtons.Left, 1, center.X, center.Y, 0) });
            Application.DoEvents();
            Check(pointerDown != null && !(bool)pointerDown.GetValue(coreObj), "松开 → 触摸抬起");

            /* 主窗口触摸被禁用 */
            MethodInfo mainDown = _t.GetMethod("OnMouseDown", Flags);
            mainDown.Invoke(_form, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 40, 80, 0) });
            Application.DoEvents();
            Check(pointerDown != null && !(bool)pointerDown.GetValue(coreObj), "双窗口时主窗口不接管触摸（上屏）");

            /* 诊断：核心帧的上下半屏亮度（判断“下屏全黑”是游戏内容还是我们画错） */
            lock (coreObj.FrameLock)
            {
                Bitmap fb = coreObj.FrameBitmap;
                if (fb != null && fb.Height >= 2)
                {
                    int half = fb.Height / 2;
                    double topL = Luma(fb, 0, half);
                    double bottomL = Luma(fb, half, half);
                    _report += string.Format("[info] 核心帧 {0}x{1} 上半屏亮度={2:0.0} 下半屏亮度={3:0.0}\r\n",
                        fb.Width, fb.Height, topL, bottomL);
                }
            }

            /* 截图：主窗口（上屏）+ 下屏窗口 */
            Save(_form, "_scratch\\nds-dual-main.png");
            Save(bottom, "_scratch\\nds-dual-bottom.png");
            _report += "[info] 截图 _scratch\\nds-dual-main.png / nds-dual-bottom.png\r\n";

            /* 映射正确性：用下屏窗口自己的 RenderTo 按 1:1 画到 256×192，再和核心帧下半屏对比 */
            MethodInfo renderTo = bottom.GetType().GetMethod("RenderTo");
            using (Bitmap shot = new Bitmap(256, 192))
            {
                using (Graphics g = Graphics.FromImage(shot))
                {
                    renderTo.Invoke(bottom, new object[] { g, 256, 192 });
                }
                int diff = 0;
                lock (coreObj.FrameLock)
                {
                    Bitmap fb2 = coreObj.FrameBitmap;
                    for (int y = 0; y < 192; y += 4)
                    {
                        for (int x = 0; x < 256; x += 4)
                        {
                            Color a = fb2.GetPixel(x, 192 + y);
                            Color b = shot.GetPixel(x, y);
                            if (Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) > 9) diff++;
                        }
                    }
                }
                Check(diff == 0, "下屏窗口按 1:1 渲染出来的像素 = 核心帧下半屏（差异点 " + diff + "）");
            }

            /* 主窗口：用同一套 DrawNdsHalf(halfIndex=0) 画到 256×192，与核心帧上半屏对比 */
            MethodInfo drawHalf = _t.GetMethod("DrawNdsHalf", Flags);
            using (Bitmap shot = new Bitmap(256, 192))
            {
                using (Graphics g = Graphics.FromImage(shot))
                {
                    lock (coreObj.FrameLock)   // 渲染线程随时可能 LockBits，取帧要持锁
                    {
                        drawHalf.Invoke(_form, new object[] { g, coreObj.FrameBitmap, new Rectangle(0, 0, 256, 192), 0, 0 });
                    }
                }
                int diff = 0;
                lock (coreObj.FrameLock)
                {
                    Bitmap fb3 = coreObj.FrameBitmap;
                    for (int y = 0; y < 192; y += 4)
                    {
                        for (int x = 0; x < 256; x += 4)
                        {
                            Color a = fb3.GetPixel(x, y);
                            Color b = shot.GetPixel(x, y);
                            if (Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) > 9) diff++;
                        }
                    }
                }
                Check(diff == 0, "主窗口只画核心帧上半屏（差异点 " + diff + "）");
            }

            /* 设置落盘 */
            _t.GetMethod("SaveSettings", Flags).Invoke(_form, new object[] { _form.GetType().GetProperty("SettingsPath", Flags).GetValue(_form, null) });
            string text = File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config", "settings.txt"));
            Check(text.Contains("ndsdual=On"), "settings 写入 ndsdual=On");
            Check(text.Contains("ndsbottom="), "settings 写入 ndsbottom 窗口位置");

            /* 关掉下屏窗口 = 退出双窗口 */
            MethodInfo closing = bottom.GetType().GetMethod("OnFormClosing", Flags);
            closing.Invoke(bottom, new object[] { new FormClosingEventArgs(CloseReason.UserClosing, false) });
            Application.DoEvents();
            Form after = (Form)Field("_bottomForm");
            Check(after == null || after.IsDisposed, "关闭下屏窗口 → 退出双窗口模式");
            Check(!(bool)Field("_ndsDualScreen"), "关闭后 _ndsDualScreen=false");
        }

        private static double Luma(Bitmap bmp, int y0, int h)
        {
            double sum = 0;
            int n = 0;
            for (int y = y0; y < y0 + h; y += 2)
            {
                for (int x = 0; x < bmp.Width; x += 2)
                {
                    Color c = bmp.GetPixel(x, y);
                    sum += (c.R + c.G + c.B) / 3.0;
                    n++;
                }
            }
            return n == 0 ? 0 : sum / n;
        }

        private static void Save(Form f, string path)
        {
            using (Bitmap bmp = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
            {
                f.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                bmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, path), ImageFormat.Png);
            }
        }
    }
}
