using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 双窗口输入验收：
    ///   1) 下屏窗口被拉伸/变形（拉伸模式、非 4:3）时，触摸坐标是否仍映射到正确的 NDS 点；
    ///   2) 焦点在下屏窗口时，快捷键（Esc 暂停）与游戏按键（Z）是否仍然有效；
    ///   3) 失焦策略（音量降 20%）是否只在“两个窗口都不在前台”时才触发。
    /// 用法：NdsInputTest.exe &lt;nds rom&gt; [core]
    /// </summary>
    internal static class NdsInputTest
    {
        private static string _report;
        private static int _fail;
        private static MainForm _form;
        private static Form _bottom;
        private static Type _t;
        private static readonly BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        private static void Check(bool ok, string name)
        {
            _report += (ok ? "[ok]   " : "[FAIL] ") + name + "\r\n";
            if (!ok) _fail++;
        }

        private static object Field(object target, Type type, string name)
        {
            FieldInfo f = type.GetField(name, Flags);
            return f == null ? null : f.GetValue(target);
        }

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length < 1) { Console.WriteLine("usage: NdsInputTest <nds rom> [core]"); return; }

            string core = args.Length > 1 ? args[1] : null;
            string work = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "rom-test");
            Directory.CreateDirectory(work);
            string copy = Path.Combine(work, "InputTest.nds");
            File.Copy(args[0], copy, true);

            string cfg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config", "settings.txt");
            string backup = File.Exists(cfg) ? File.ReadAllText(cfg) : "";
            string patched = System.Text.RegularExpressions.Regex.Replace(backup, "(?m)^ndsview=.*$", "ndsview=Free");
            patched = System.Text.RegularExpressions.Regex.Replace(patched, "(?m)^ndsbottom=.*$", "");
            patched = System.Text.RegularExpressions.Regex.Replace(patched, "(?m)^inactive=.*$", "inactive=Volume20");
            patched = System.Text.RegularExpressions.Regex.Replace(patched, "(?m)^volume=.*$", "volume=100");
            if (!patched.Contains("ndsview=")) patched += "\r\nndsview=Free\r\n";
            File.WriteAllText(cfg, patched);

            _t = typeof(MainForm);
            try
            {
                _form = new MainForm(copy, core, false, null, null, 0, true);
                _form.Shown += delegate
                {
                    Timer timer = new Timer();
                    timer.Interval = 4000;
                    timer.Tick += delegate
                    {
                        timer.Stop();
                        try { Run(); }
                        catch (Exception ex) { _report += "[error] " + ex + "\r\n"; _fail++; }
                        finally
                        {
                            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "nds-input-report.txt"),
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

        private static void Run()
        {
            _bottom = (Form)Field(_form, _t, "_bottomForm");
            Check(_bottom != null && !_bottom.IsDisposed, "下屏窗口已创建");
            if (_bottom == null) return;
            LibretroCore core = (LibretroCore)Field(_form, _t, "_core");
            NdsBottomForm nb = _bottom as NdsBottomForm;

            /* ---------- 1) 变形（拉伸）下的触摸映射 ---------- */
            nb.ScreenScale = ScaleMode.Stretch;
            _bottom.ClientSize = new Size(400, 300);
            Application.DoEvents();
            Rectangle dest = DestOf(nb, 400, 300);
            Check(dest.Width == 400 && dest.Height == 300,
                "拉伸模式：画面铺满客户区（" + dest + "）");

            Point c = new Point(dest.Left + dest.Width / 2, dest.Top + dest.Height / 2);
            FireMouse("OnMouseDown", c);
            short px = (short)Field(core, typeof(LibretroCore), "_pointerX");
            short py = (short)Field(core, typeof(LibretroCore), "_pointerY");
            // 下屏中心 = 帧坐标 (128, 288) → 归一化约 (0, 16383)
            Check(Math.Abs(px) < 600 && Math.Abs(py - 16383) < 600,
                "拉伸后点画面中心 → 触摸 " + px + "," + py + "（期望 ≈0,16383）");

            Point tl = new Point(dest.Left, dest.Top);
            FireMouse("OnMouseDown", tl);
            px = (short)Field(core, typeof(LibretroCore), "_pointerX");
            py = (short)Field(core, typeof(LibretroCore), "_pointerY");
            Check(px <= -32000 && Math.Abs(py) < 600,
                "拉伸后点画面左上角 → 触摸 " + px + "," + py + "（期望 ≈-32767,0）");

            Point br = new Point(dest.Right - 1, dest.Bottom - 1);
            FireMouse("OnMouseDown", br);
            px = (short)Field(core, typeof(LibretroCore), "_pointerX");
            py = (short)Field(core, typeof(LibretroCore), "_pointerY");
            Check(px >= 32000 && py >= 32000, "拉伸后点画面右下角 → 触摸 " + px + "," + py + "（期望 ≈32767,32767）");

            /* ---------- 等比模式 + 黑边：点黑边也要夹到画面边缘 ---------- */
            nb.ScreenScale = ScaleMode.Fit;
            _bottom.ClientSize = new Size(400, 200);
            Application.DoEvents();
            dest = DestOf(nb, 400, 200);
            Check(dest.Width < 400, "等比模式：400x200 时左右有黑边（画面 " + dest + "）");
            FireMouse("OnMouseDown", new Point(2, 100));   // 左侧黑边里
            px = (short)Field(core, typeof(LibretroCore), "_pointerX");
            py = (short)Field(core, typeof(LibretroCore), "_pointerY");
            Check(px == -32767, "点左侧黑边 → 夹到最左边（" + px + "," + py + "）");
            FireMouse("OnMouseUp", new Point(2, 100));

            /* ---------- 2) 焦点在下屏时按键仍然有效 ---------- */
            _bottom.ClientSize = new Size(400, 300);
            nb.ScreenScale = ScaleMode.Stretch;
            Application.DoEvents();

            bool paused0 = (bool)Field(_form, _t, "_paused");
            _report += "[info] host attached=" + (Field(nb, typeof(NdsBottomForm), "_host") != null) + "\r\n";
            SendKey(nb, "OnKeyDown", Keys.Escape);
            bool paused1 = (bool)Field(_form, _t, "_paused");
            Check(paused1 != paused0, "焦点在下屏：Esc 暂停仍然生效（paused " + paused0 + "→" + paused1 + "）");
            SendKey(nb, "OnKeyDown", Keys.Escape);
            bool paused2 = (bool)Field(_form, _t, "_paused");
            Check(paused2 == paused0, "再按一次 Esc 恢复（paused=" + paused2 + "）");

            SendKey(nb, "OnKeyDown", Keys.J);   // keys.txt: b=J
            bool anyDown = AnyButtonDown(core);
            SendKey(nb, "OnKeyUp", Keys.J);
            bool allUp = !AnyButtonDown(core);
            _report += "[info] J 按下后按键状态=" + ButtonsText(core) + "\r\n";
            Check(anyDown && allUp, "焦点在下屏：游戏按键 J（B 键）按下/抬起都传到了核心");

            /* ---------- 3) 失焦音量：两个窗口算同一个程序 ---------- */
            Check((int)Field(_form, _t, "_inactiveMode") == (int)InactiveMode.Volume20,
                "失焦策略 = 音量降到 20%（测试配置）");

            _bottom.Activate();
            Application.DoEvents();
            Invoke(_form, "NotifyAuxWindowInactive");
            Application.DoEvents();
            bool droppedWhileBottom = (bool)Field(_form, _t, "_inactiveVolumeDropped");
            Check(!droppedWhileBottom, "焦点在下屏窗口时不降音量（dropped=" + droppedWhileBottom + "）");

            /* 真的把焦点给一个第三方窗口，再判断 */
            using (Form other = new Form())
            {
                other.StartPosition = FormStartPosition.Manual;
                other.Location = new Point(-7000, -7000);
                other.ShowInTaskbar = false;
                other.Show();
                other.Activate();
                Application.DoEvents();
                IntPtr fg = GetForegroundWindow();
                bool fgIsOther = fg == other.Handle;
                _report += "[info] 前台窗口=" + fg + " 主=" + _form.Handle + " 下屏=" + _bottom.Handle +
                    " 第三方=" + other.Handle + "\r\n";
                Invoke(_form, "NotifyAuxWindowInactive");
                Application.DoEvents();
                bool dropped = (bool)Field(_form, _t, "_inactiveVolumeDropped");
                if (fgIsOther)
                {
                    Check(dropped, "焦点真的离开两个窗口 → 音量下降生效");
                }
                else
                {
                    _report += "[info] 测试进程拿不到前台（Windows 限制），此条仅作记录：dropped=" + dropped + "\r\n";
                    Check(!dropped, "第三方窗口没拿到前台时不应误降音量（dropped=" + dropped + "）");
                }
                other.Close();
            }
            _form.Activate();
            Application.DoEvents();
        }

        private static Rectangle DestOf(NdsBottomForm nb, int w, int h)
        {
            using (Bitmap bmp = new Bitmap(1, 1))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    nb.RenderTo(g, w, h);
                }
            }
            FieldInfo f = typeof(NdsBottomForm).GetField("_dest", Flags);
            return (Rectangle)f.GetValue(nb);
        }

        private static string ButtonsText(LibretroCore core)
        {
            bool[] arr = (bool[])Field(core, typeof(LibretroCore), "_buttons");
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < arr.Length; i++) if (arr[i]) sb.Append(i).Append(' ');
            return sb.Length == 0 ? "(none)" : sb.ToString();
        }

        private static bool AnyButtonDown(LibretroCore core)
        {
            bool[] arr = (bool[])Field(core, typeof(LibretroCore), "_buttons");
            foreach (bool b in arr) if (b) return true;
            return false;
        }

        private static bool SendCmdKey(NdsBottomForm nb, Keys key)
        {
            Message m = new Message();
            object[] p = new object[] { m, key };
            return (bool)typeof(NdsBottomForm).GetMethod("ProcessCmdKey", Flags).Invoke(nb, p);
        }

        private static void SendKey(NdsBottomForm nb, string method, Keys key)
        {
            typeof(NdsBottomForm).GetMethod(method, Flags).Invoke(nb,
                new object[] { new KeyEventArgs(key) });
        }

        private static void FireMouse(string method, Point p)
        {
            typeof(NdsBottomForm).GetMethod(method, Flags).Invoke(_bottom,
                new object[] { new MouseEventArgs(MouseButtons.Left, 1, p.X, p.Y, 0) });
            Application.DoEvents();
        }

        private static object Invoke(object target, string method)
        {
            return target.GetType().GetMethod(method, Flags).Invoke(target, null);
        }
    }
}
