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
    /// PSP 设置页验收：选项卡存在/控件齐全/结果回读/默认值；再用反射验证
    /// MainForm 的 settings.txt 写入与读回（pspres / pspcpu / pspfs）。
    /// 用法：PspSettingsTest.exe [--shot out.png]
    /// </summary>
    internal static class PspSettingsTest
    {
        private static readonly StringBuilder Log = new StringBuilder();
        private static int _fail;

        private static void Check(bool ok, string what)
        {
            Log.AppendLine((ok ? "[ok] " : "[FAIL] ") + what);
            if (!ok) _fail++;
        }

        private static object Field(object o, string name)
        {
            return o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o);
        }

        private static void SetField(object o, string name, object value)
        {
            o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(o, value);
        }

        private static object Call(object o, string name, params object[] args)
        {
            MethodInfo m = o.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance);
            return m.Invoke(o, args);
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
                // 1) 带非默认值的设置窗口
                SystemSettingsForm form = new SystemSettingsForm(ScaleMode.Fit, InactiveMode.None, 100, "", true,
                    "Auto", "Grayscale", true, true, "psp", "Top/Bottom", 0, "Touch", "DS", true, "Split", "",
                    true, "Cubic", false, false, false, false, false, false, "off", 100, true, "none", "", false, "",
                    2.8f, 6.0f, "960x544", "IR JIT", true, false);
                form.CreateControl();
                Check(form.ResultPspResolution == "960x544", "ResultPspResolution 回读 960x544（实际 " + form.ResultPspResolution + "）");
                Check(form.ResultPspCpuCore == "IR JIT", "ResultPspCpuCore 回读 IR JIT（实际 " + form.ResultPspCpuCore + "）");
                Check(form.ResultPspAutoFrameSkip, "ResultPspAutoFrameSkip 回读 true");
                Check(!form.ResultPspFastMemory, "ResultPspFastMemory 回读 false（战神兼容开关）");
                Check(form.ResultPspFrameDup, "ResultPspFrameDup 默认 true");

                TabPage psp = null;
                foreach (TabPage p in form.Tabs.TabPages)
                {
                    if (string.Equals((string)p.Tag, "psp", StringComparison.Ordinal)) { psp = p; break; }
                }
                Check(psp != null, "设置里有 PSP 选项卡");
                if (psp != null)
                {
                    Check(psp.Controls.Count >= 7, "PSP 页控件数 >= 7（实际 " + psp.Controls.Count + "）");
                    bool hasCombo = false, hasCheck = false;
                    foreach (Control c in psp.Controls)
                    {
                        if (c is ComboBox) hasCombo = true;
                        if (c is CheckBox) hasCheck = true;
                    }
                    Check(hasCombo, "PSP 页有下拉框（分辨率/CPU）");
                    Check(hasCheck, "PSP 页有自动跳帧复选框");
                    if (shot != null)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(shot)));
                        form.Show();
                        Application.DoEvents();
                        form.Tabs.SelectedTab = psp;
                        Application.DoEvents();
                        using (Bitmap bmp = new Bitmap(form.Width, form.Height))
                        {
                            form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                            bmp.Save(shot, ImageFormat.Png);
                        }
                        form.Hide();
                        Log.AppendLine("[info] shot=" + shot + " " + form.Width + "x" + form.Height);
                    }
                }
                form.Dispose();

                // 2) 默认值
                SystemSettingsForm def = new SystemSettingsForm(ScaleMode.Fit, InactiveMode.None, 100, "", true,
                    "Auto", "Grayscale", true, true, "psp", "Top/Bottom", 0, "Touch", "DS", true, "Split", "",
                    true, "Cubic", false, false, false, false, false, false, "off", 100, true, "none", "", false, "",
                    2.8f, 6.0f);
                Check(def.ResultPspResolution == "480x272", "默认分辨率 480x272");
                Check(def.ResultPspCpuCore == "JIT", "默认 CPU JIT");
                Check(!def.ResultPspAutoFrameSkip, "默认不自动跳帧");
                Check(def.ResultPspFastMemory, "默认 Fast Memory 开");
                Check(def.ResultPspFrameDup, "默认 30fps 补帧到 60 开");
                def.Dispose();

                // 3) settings.txt 写入/读回
                string tmp = Path.Combine(Path.GetTempPath(), "rt-psp-settings-" + Guid.NewGuid().ToString("N") + ".txt");
                MainForm mf = new MainForm(null, null, true, null, null, 0, true);
                SetField(mf, "_pspResolution", "1440x816");
                SetField(mf, "_pspCpuCore", "Interpreter");
                SetField(mf, "_pspAutoFrameSkip", true);
                SetField(mf, "_pspFastMemory", false);
                SetField(mf, "_pspFrameDup", false);
                Call(mf, "SaveSettings", tmp);
                string text = File.ReadAllText(tmp, Encoding.UTF8);
                Check(text.Contains("pspres=1440x816"), "SaveSettings 写 pspres=1440x816");
                Check(text.Contains("pspcpu=Interpreter"), "SaveSettings 写 pspcpu=Interpreter");
                Check(text.Contains("pspfs=On"), "SaveSettings 写 pspfs=On");
                Check(text.Contains("pspfastmem=Off"), "SaveSettings 写 pspfastmem=Off");
                Check(text.Contains("pspdup=Off"), "SaveSettings 写 pspdup=Off");
                mf.Dispose();

                MainForm mf2 = new MainForm(null, null, true, null, null, 0, true);
                Call(mf2, "LoadSettings", tmp);
                Check((string)Field(mf2, "_pspResolution") == "1440x816", "LoadSettings 读回 pspres");
                Check((string)Field(mf2, "_pspCpuCore") == "Interpreter", "LoadSettings 读回 pspcpu");
                Check((bool)Field(mf2, "_pspAutoFrameSkip"), "LoadSettings 读回 pspfs");
                Check(!(bool)Field(mf2, "_pspFastMemory"), "LoadSettings 读回 pspfastmem=Off");
                Check(!(bool)Field(mf2, "_pspFrameDup"), "LoadSettings 读回 pspdup=Off");
                mf2.Dispose();
                try { File.Delete(tmp); } catch { }
            }
            catch (Exception ex)
            {
                Log.AppendLine("[EX] " + ex.GetType().Name + ": " + ex.Message);
                _fail++;
            }

            Log.AppendLine(_fail == 0 ? "RESULT: PASS" : ("RESULT: FAIL (" + _fail + ")"));
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "psp-settings-report.txt"),
                Log.ToString(), Encoding.UTF8);
            Console.Write(Log.ToString());
        }
    }
}
