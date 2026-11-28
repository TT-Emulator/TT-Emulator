using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class ThreeDsPortraitTest
    {
        private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;

        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length < 2) { Console.WriteLine("usage: ThreeDsPortraitTest <3ds> <core>"); return; }
            Application.EnableVisualStyles();
            MainForm form = new MainForm(args[0], args[1], false, null, null, 0, true);
            form.Show();
            form.Activate();
            Set(form, "_inactiveMode", InactiveMode.None);
            Set(form, "_paused", false);
            Wait(9000);
            Console.WriteLine("loaded portrait=" + Get<bool>(form, "_threeDsPortrait") +
                " dual=" + Get<bool>(form, "_ndsDualScreen"));
            Shot(form, "3ds-before.png");

            Call(form, "SetThreeDsPortrait", "CW");
            Wait(2500);
            Console.WriteLine("cw_main=" + form.Bounds + " cw_bottom=" +
                (((Form)typeof(MainForm).GetField("_bottomForm", Flags).GetValue(form)) == null ? "null" :
                ((Form)typeof(MainForm).GetField("_bottomForm", Flags).GetValue(form)).Bounds.ToString()));
            Shot(form, "3ds-portrait-main.png");
            Form bottom = (Form)typeof(MainForm).GetField("_bottomForm", Flags).GetValue(form);
            if (bottom != null) Shot(bottom, "3ds-portrait-bottom.png");

            Call(form, "SetThreeDsPortrait", "Off");
            Wait(1500);
            Console.WriteLine("off_main=" + form.Bounds + " off_bottom=" +
                (((Form)typeof(MainForm).GetField("_bottomForm", Flags).GetValue(form)) == null ? "null" :
                ((Form)typeof(MainForm).GetField("_bottomForm", Flags).GetValue(form)).Bounds.ToString()));
            Shot(form, "3ds-off.png");
            form.Close();
        }

        private static void Wait(int ms)
        {
            DateTime end = DateTime.Now.AddMilliseconds(ms);
            while (DateTime.Now < end)
            {
                Application.DoEvents();
                Thread.Sleep(20);
            }
        }

        private static void Shot(Form form, string name)
        {
            using (Bitmap bmp = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
            {
                form.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                Directory.CreateDirectory("screenshots");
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
            o.GetType().GetMethod(name, Flags).Invoke(o, args);
        }
    }
}
