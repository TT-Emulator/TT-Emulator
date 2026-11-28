using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>验证按键设置里的 1P/2P 切换、FC 2P 无 Select、MD A/B/C。</summary>
    internal static class TwoPlayerKeyUiTest
    {
        private static readonly StringBuilder Log = new StringBuilder();
        private static int _fail;

        private static void Check(bool ok, string s)
        {
            Log.AppendLine((ok ? "[ok] " : "[FAIL] ") + s);
            if (!ok) _fail++;
        }

        private static Control Find(Control parent, string name)
        {
            foreach (Control c in parent.Controls)
            {
                if (c.Name == name) return c;
                Control r = Find(c, name);
                if (r != null) return r;
            }
            return null;
        }

        [STAThread]
        private static void Main(string[] args)
        {
            string shot = null;
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--shot") shot = args[i + 1];
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                using KeySettingsForm form = new KeySettingsForm(KeyBindingConfig.CreateDefault(), null, null);
                form.Show();
                for (int i = 0; i < 10; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(40); }
                TabPage nes = null, md = null, sfc = null;
                foreach (TabPage p in form.Tabs.TabPages)
                {
                    string tag = (string)p.Tag;
                    if (tag == "nes") nes = p;
                    else if (tag == "md") md = p;
                    else if (tag == "snes") sfc = p;
                }
                Check(nes != null && md != null && sfc != null, "FC/MD/SFC 都有按键页");
                if (nes != null)
                {
                    form.Tabs.SelectedTab = nes;
                    Application.DoEvents();
                    ComboBox box = Find(nes, "playerBox") as ComboBox;
                    Check(box != null && box.Items.Count == 2, "FC 页有 1P/2P 选择");
                    if (box != null)
                    {
                        box.SelectedIndex = 1;
                        Application.DoEvents();
                        ListBox keys = Find(nes, "keyList") as ListBox;
                        bool hasSelect = false;
                        if (keys != null) foreach (object o in keys.Items) if (o.ToString().Contains("Select")) hasSelect = true;
                        Check(!hasSelect, "FC 2P 列表没有 Select");
                        ListBox pads = Find(nes, "padList") as ListBox;
                        bool padSelect = false;
                        if (pads != null) foreach (object o in pads.Items) if (o.ToString().Contains("Select")) padSelect = true;
                        Check(!padSelect, "FC 2P 手柄列表没有 Select");
                        if (shot != null)
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(shot)));
                            using (Bitmap bmp = new Bitmap(form.Width, form.Height))
                            {
                                form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                                bmp.Save(shot, ImageFormat.Png);
                            }
                        }
                    }
                }
                if (md != null)
                {
                    form.Tabs.SelectedTab = md;
                    Application.DoEvents();
                    ListBox keys = Find(md, "keyList") as ListBox;
                    string all = "";
                    if (keys != null) foreach (object o in keys.Items) all += o.ToString() + "|";
                    Check(all.Contains("A") && all.Contains("B") && all.Contains("C"), "MD 列表含 A/B/C");
                    Check(all.Contains("X（MD）") && all.Contains("Y（MD）") && all.Contains("Z（MD）") &&
                          all.Contains("Mode（MD）"), "MD 列表含 X/Y/Z/Mode");
                    Check(!all.Contains("Select"), "MD 列表没有 Select");
                }
            }
            catch (Exception ex)
            {
                Log.AppendLine("[EX] " + ex.GetType().Name + ": " + ex.Message);
                _fail++;
            }
            Log.AppendLine(_fail == 0 ? "RESULT: PASS" : ("RESULT: FAIL (" + _fail + ")"));
            Console.Write(Log.ToString());
        }
    }
}
