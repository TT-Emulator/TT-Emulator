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
    /// 验证：3DS/PSP 的按键设置页有“摇杆检测”标签，NDS 页没有；
    /// 文本包含左右摇杆/L3/R3，并截图。
    /// 用法：StickDetectTest.exe [--shot out.png]
    /// </summary>
    internal static class StickDetectTest
    {
        private static readonly StringBuilder Log = new StringBuilder();
        private static int _fail;

        private static void Check(bool ok, string s)
        {
            Log.AppendLine((ok ? "[ok] " : "[FAIL] ") + s);
            if (!ok) _fail++;
        }

        private static Label FindLabel(Control parent, string name)
        {
            foreach (Control c in parent.Controls)
            {
                if (c.Name == name) return c as Label;
                Label r = FindLabel(c, name);
                if (r != null) return r;
            }
            return null;
        }

        private static Control FindControl(Control parent, string name)
        {
            foreach (Control c in parent.Controls)
            {
                if (c.Name == name) return c;
                Control r = FindControl(c, name);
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
                using KeySettingsForm form = new KeySettingsForm(KeyBindingConfig.CreateDefaultFor("psp"), null, null);
                form.Show();
                for (int i = 0; i < 10; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(50); }

                TabPage psp = null, nds = null;
                foreach (TabPage p in form.Tabs.TabPages)
                {
                    string tag = (string)p.Tag;
                    if (tag == "psp") psp = p;
                    else if (tag == "nds") nds = p;
                }
                Check(psp != null, "有 PSP 页");
                Check(nds != null, "有 NDS 页");
                if (psp != null)
                {
                    form.Tabs.SelectedTab = psp;
                    for (int i = 0; i < 10; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(50); }
                    Label det = FindLabel(psp, "padDetect");
                    Check(det != null, "PSP 页有摇杆检测标签");
                    if (det != null)
                    {
                        Check(det.Text.Contains("手柄："), "检测文本含连接状态");
                        Check(det.Text.Contains("LS") && det.Text.Contains("RS"), "检测文本含左右摇杆");
                        Check(det.Text.Contains("L3") && det.Text.Contains("R3"), "检测文本含 L3/R3");
                        Log.AppendLine("[info] PSP 检测文本：\n" + det.Text);
                    }

                    TrackBar sl = FindControl(psp, "sensLeft") as TrackBar;
                    TrackBar sr = FindControl(psp, "sensRight") as TrackBar;
                    Check(sl != null && sr != null, "PSP 页有左右摇杆灵敏度滑动条");
                    if (sl != null && sr != null)
                    {
                        Check(sl.Minimum == 50 && sl.Maximum == 200, "左灵敏度范围 50%~200%");
                        Check(sr.Minimum == 50 && sr.Maximum == 200, "右灵敏度范围 50%~200%");
                        Check(sl.Value == 100 && sr.Value == 100, "默认灵敏度 100%");
                        sl.Value = 150;
                        Application.DoEvents();
                        Label ll = FindLabel(psp, "sensLeftLabel");
                        Check(ll != null && ll.Text.Contains("150%"), "滑动条数值实时显示（" + (ll == null ? "null" : ll.Text) + "）");
                    }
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
                if (nds != null)
                {
                    form.Tabs.SelectedTab = nds;
                    Application.DoEvents();
                    Check(FindLabel(nds, "padDetect") == null, "NDS 页没有摇杆检测（无原生摇杆）");
                    Check(FindControl(nds, "sensLeft") == null, "NDS 页没有摇杆灵敏度");
                }
                form.Hide();

                GamepadMapping map = GamepadMapping.CreateDefault();
                map.SensitivityLeft = 1.5f;
                map.SensitivityRight = 0.7f;
                string tmp = Path.Combine(Path.GetTempPath(), "padmap-sens-test.txt");
                map.Save(tmp);
                GamepadMapping map2 = GamepadMapping.Load(tmp);
                Check(Math.Abs(map2.SensitivityLeft - 1.5f) < 0.001f, "灵敏度左 1.5 保存/读回");
                Check(Math.Abs(map2.SensitivityRight - 0.7f) < 0.001f, "灵敏度右 0.7 保存/读回");
                try { File.Delete(tmp); } catch { }
            }
            catch (Exception ex)
            {
                Log.AppendLine("[EX] " + ex.GetType().Name + ": " + ex.Message);
                _fail++;
            }

            Log.AppendLine(_fail == 0 ? "RESULT: PASS" : ("RESULT: FAIL (" + _fail + ")"));
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "stickdetect-report.txt"),
                Log.ToString(), Encoding.UTF8);
            Console.Write(Log.ToString());
        }
    }
}
