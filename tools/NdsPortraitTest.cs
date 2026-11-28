using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class NdsPortraitTest
    {
        private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length < 2) { Console.WriteLine("usage: NdsPortraitTest <nds> <core>"); return; }
            Application.EnableVisualStyles();
            MainForm form = new MainForm(args[0], args[1], false, null, null, 0, true);
            form.Show();
            form.Activate();
            Set(form, "_inactiveMode", InactiveMode.None);
            Set(form, "_paused", false);
            Set(form, "_autoPaused", false);
            Wait(6500);
            Console.WriteLine("loaded_portrait=" + Get<bool>(form, "_ndsPortrait") +
                " view=" + (Get<bool>(form, "_ndsDualScreen") ? "Free" : (Get<bool>(form, "_ndsSplitView") ? "Split" : "Combined")));
            Form loadedBottom = (Form)typeof(MainForm).GetField("_bottomForm", Flags).GetValue(form);
            Console.WriteLine("initial_main=" + form.Bounds + " initial_bottom=" +
                (loadedBottom == null ? "null" : loadedBottom.Bounds.ToString()));
            bool initialStacked = loadedBottom != null && loadedBottom.Bounds.Top >= form.Bounds.Bottom;
            bool followUnchanged = true;
            if (loadedBottom != null)
            {
                Rectangle beforeMove = loadedBottom.Bounds;
                Point oldMain = form.Location;
                form.Location = new Point(oldMain.X + 40, oldMain.Y + 40);
                Wait(300);
                followUnchanged = loadedBottom.Bounds == beforeMove;
                form.Location = oldMain;
                Wait(200);
            }
            Console.WriteLine("initial_stacked=" + initialStacked + " follow_unchanged=" + followUnchanged);
            Directory.CreateDirectory("screenshots");
            Shot(form, "nds-portrait-before.png");
            LibretroCore liveCore = (LibretroCore)typeof(MainForm).GetField("_core", Flags).GetValue(form);
            long framesBefore = liveCore.FrameCount;
            Size oldClient = form.ClientSize;
            Rectangle oldBounds = form.Bounds;
            Call(form, "SetNdsPortrait", "CW");
            Wait(700);
            Rectangle wa = Screen.FromRectangle(form.Bounds).WorkingArea;
            Console.WriteLine("menu_portrait=" + Get<bool>(form, "_ndsPortrait") + " cw=" + Get<bool>(form, "_ndsPortraitCw") +
                " frames_delta=" + (liveCore.FrameCount - framesBefore) + " same_core=" +
                ReferenceEquals(liveCore, typeof(MainForm).GetField("_core", Flags).GetValue(form)) +
                " old=" + oldClient.Width + "x" + oldClient.Height + " new=" + form.ClientSize.Width + "x" + form.ClientSize.Height +
                " inside=" + wa.Contains(form.Bounds));
            Form afterBottom = (Form)typeof(MainForm).GetField("_bottomForm", Flags).GetValue(form);
            Console.WriteLine("after_main=" + form.Bounds + " after_bottom=" + (afterBottom == null ? "null" : afterBottom.Bounds.ToString()));
            Console.WriteLine("after_client=" + form.ClientSize + " menu=" +
                ((MenuStrip)typeof(MainForm).GetField("_menu", Flags).GetValue(form)).Height +
                " frame=" + typeof(MainForm).GetField("_frameBorder", Flags).GetValue(form));
            MethodInfo fitAspect = typeof(MainForm).GetMethod("FitMainNdsPortraitContentAspect", Flags);
            fitAspect.Invoke(form, null);
            Console.WriteLine("after_fit_client=" + form.ClientSize + " bounds=" + form.Bounds);
            Console.WriteLine("after_side_by_side=" + (afterBottom != null &&
                afterBottom.Left >= form.Right - 2));
            if (afterBottom != null)
            {
                MethodInfo mainTop = typeof(MainForm).GetMethod("MainNdsPortraitScreenTopOffset", Flags);
                MethodInfo bottomTop = typeof(MainForm).GetMethod("BottomNdsPortraitScreenTopOffset", Flags);
                int mainOff = (int)mainTop.Invoke(form, null);
                int bottomOff = (int)bottomTop.Invoke(form, null);
                int bottomInset = (int)typeof(NdsBottomForm).GetProperty("TopInset").GetValue(afterBottom, null);
                Console.WriteLine("align main_screen_top=" + (form.Top + mainOff) +
                    " bottom_screen_top=" + (afterBottom.Top + bottomOff) +
                    " main_offset=" + mainOff + " bottom_offset=" + bottomOff +
                    " menu=" + ((MenuStrip)typeof(MainForm).GetField("_menu", Flags).GetValue(form)).Height +
                    " inset=" + bottomInset + " mainH=" + form.Height + " bottomH=" + afterBottom.Height);
                using (Bitmap bmp = new Bitmap(afterBottom.Width, afterBottom.Height))
                {
                    afterBottom.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                    bmp.Save(Path.Combine("screenshots", "nds-portrait-dual-bottom.png"), ImageFormat.Png);
                }
                Shot(form, "nds-portrait-dual-main.png");
            }
            form.Location = new Point(wa.Right - 30, wa.Bottom - 30);
            Call(form, "SetNdsPortrait", "Off");
            Wait(500);
            Form offBottom = (Form)typeof(MainForm).GetField("_bottomForm", Flags).GetValue(form);
            Console.WriteLine("clamp_inside=" + wa.Contains(form.Bounds) + " bounds=" + form.Bounds +
                " off_main=" + form.Bounds + " off_bottom=" + (offBottom == null ? "null" : offBottom.Bounds.ToString()));

            /* 再从设置页切回横屏，覆盖“设置路径”的尺寸/位置还原。 */
            Call(form, "SetNdsPortrait", "CW");
            Wait(400);
            System.Windows.Forms.Timer settingsTimer = new System.Windows.Forms.Timer();
            settingsTimer.Interval = 350;
            settingsTimer.Tick += delegate
            {
                settingsTimer.Stop();
                foreach (Form f in Application.OpenForms)
                {
                    SystemSettingsForm sf = f as SystemSettingsForm;
                    if (sf == null) continue;
                    ComboBox pb = (ComboBox)typeof(SystemSettingsForm).GetField("_ndsPortraitBox", Flags).GetValue(sf);
                    Button ok = (Button)typeof(SystemSettingsForm).GetField("_btnOk", Flags).GetValue(sf);
                    if (pb != null) pb.SelectedIndex = 0;
                    if (ok != null) ok.PerformClick();
                    break;
                }
            };
            settingsTimer.Start();
            Call(form, "OpenSystemSettings");
            Wait(500);
            Form settingsOff = (Form)typeof(MainForm).GetField("_bottomForm", Flags).GetValue(form);
            Console.WriteLine("settings_off_main=" + form.Bounds + " settings_off_bottom=" +
                (settingsOff == null ? "null" : settingsOff.Bounds.ToString()));

            try
            {
                foreach (string mode in new[] { "split", "combined" })
                {
                    Set(form, "_ndsPortrait", true);
                    Set(form, "_ndsPortraitCw", true);
                    Set(form, "_ndsSplitView", mode == "split");
                    Set(form, "_ndsDualScreen", false);
                    Call(form, "ApplyDefaultWindowSize");
                    form.Invalidate();
                    Wait(700);
                    Console.WriteLine(mode + "_cw=" + form.ClientSize.Width + "x" + form.ClientSize.Height);
                    Shot(form, "nds-portrait-" + mode + "-cw.png");

                    Set(form, "_ndsPortraitCw", false);
                    form.Invalidate();
                    Wait(500);
                    Shot(form, "nds-portrait-" + mode + "-ccw.png");
                }
            }
            catch (Exception ex)
            {
                Exception inner = ex.InnerException ?? ex;
                Console.WriteLine("error: " + inner.GetType().FullName + ": " + inner.Message);
                Console.WriteLine(inner.StackTrace);
            }

            Set(form, "_ndsPortrait", true);
            Set(form, "_ndsPortraitCw", true);
            Set(form, "_ndsSplitView", false);
            Set(form, "_ndsDualScreen", true);
            Call(form, "UpdateBottomWindow");
            Call(form, "FitMainForDualStack");
            Call(form, "AlignAndFitBottom");
            form.Invalidate();
            Wait(800);
            Shot(form, "nds-portrait-free-top.png");
            Form bottom = (Form)typeof(MainForm).GetField("_bottomForm", Flags).GetValue(form);
            if (bottom != null && !bottom.IsDisposed)
            {
                Rectangle bwa = Screen.FromRectangle(bottom.Bounds).WorkingArea;
                Console.WriteLine("free_main_inside=" + Screen.FromRectangle(form.Bounds).WorkingArea.Contains(form.Bounds) +
                    " free_bottom_inside=" + bwa.Contains(bottom.Bounds));
                using (Bitmap bmp = new Bitmap(bottom.ClientSize.Width, bottom.ClientSize.Height))
                {
                    bottom.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                    bmp.Save(Path.Combine("screenshots", "nds-portrait-free-bottom.png"), ImageFormat.Png);
                }
            }
            Call(form, "SetNdsPortrait", "Off");
            form.Close();
        }

        private static void Wait(int ms)
        {
            DateTime end = DateTime.Now.AddMilliseconds(ms);
            while (DateTime.Now < end)
            {
                Application.DoEvents();
                Thread.Sleep(15);
            }
        }

        private static void Shot(MainForm form, string name)
        {
            using (Bitmap bmp = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
            {
                form.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                bmp.Save(Path.Combine("screenshots", name), ImageFormat.Png);
            }
        }

        private static T Get<T>(object o, string name)
        {
            return (T)o.GetType().GetField(name, Flags).GetValue(o);
        }

        private static void Set(object o, string name, object value)
        {
            o.GetType().GetField(name, Flags).SetValue(o, value);
        }

        private static void Call(object o, string name, params object[] args)
        {
            MethodInfo m = o.GetType().GetMethod(name, Flags);
            if (m == null)
            {
                Console.WriteLine("missing method " + name + " on " + o.GetType().FullName);
                Console.WriteLine(string.Join(",", Array.ConvertAll(o.GetType().GetMethods(Flags), x => x.Name)));
                throw new MissingMethodException(name);
            }
            m.Invoke(o, args);
        }
    }
}
