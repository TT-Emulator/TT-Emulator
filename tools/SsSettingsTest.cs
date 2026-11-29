using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// SS（世嘉土星）设置页验收：构造 SystemSettingsForm，选中 ss 选项卡，
    /// 打印 BIOS 状态 / 区域 / 卡带 / 核心下拉，并把整页截图存到 _scratch\ss-settings\tab.png。
    /// </summary>
    internal static class SsSettingsTest
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            int fails = 0;
            Action<bool, string> Check = delegate(bool ok, string msg)
            {
                Console.WriteLine((ok ? "[ok]   " : "[FAIL] ") + msg);
                if (!ok) fails++;
            };

            try
            {
                using (SystemSettingsForm form = new SystemSettingsForm(
                    ScaleMode.Fit, InactiveMode.None, 100, "", true,
                    "Auto", "Grayscale", true, true,
                    null, "Top/Bottom", 0, "Touch", "DS", true, "Split", "", false, "Cubic",
                    false, false, false, false, false, false,
                    "off", 100, true, "none", "", false, "",
                    2.8f, 6.0f,
                    "480x272", "JIT", false, true, true,
                    null, "", "", 0, 1, true, "Off", "Off",
                    "jp", "backup"))
                {
                    form.Show();
                    Application.DoEvents();
                    TabControl tabs = null;
                    foreach (Control c in form.Controls) { tabs = c as TabControl; if (tabs != null) break; }
                    Check(tabs != null, "找到设置窗口的选项卡控件");
                    if (tabs == null) return;

                    TabPage ss = null;
                    foreach (TabPage p in tabs.TabPages)
                    {
                        if (string.Equals((string)p.Tag, "ss", StringComparison.Ordinal)) { ss = p; break; }
                    }
                    Check(ss != null, "存在 SS 选项卡（Tag=ss）");
                    if (ss == null) return;
                    tabs.SelectedTab = ss;
                    Application.DoEvents();

                    bool hasBios = false, hasRegion = false, hasCart = false, hasCore = false;
                    string text = "";
                    foreach (Control c in ss.Controls)
                    {
                        text += (c.Text ?? "") + "\n";
                        Label l = c as Label;
                        if (l != null && l.Name == "biosStatus") hasBios = true;
                        ComboBox cb = c as ComboBox;
                        if (cb != null)
                        {
                            if (cb.Items.Count == 4) hasRegion = true;
                            else if (cb.Items.Count == 5) hasCart = true;
                            else hasCore = true;
                        }
                    }
                    Check(hasBios, "SS 页有 BIOS 状态行");
                    Check(text.Contains("sega_101") || text.Contains("mpr-17933") || text.Contains("Saturn BIOS"),
                        "SS 页 BIOS 文字提到 sega_101/mpr-17933");
                    Check(hasRegion, "SS 页有区域下拉（4 项）");
                    Check(hasCart, "SS 页有卡带下拉（5 项）");
                    Check(hasCore, "SS 页有核心下拉");
                    Check(form.ResultSsRegion == "jp", "回读区域 = " + form.ResultSsRegion);
                    Check(form.ResultSsCart == "backup", "回读卡带 = " + form.ResultSsCart);

                    string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "ss-settings");
                    Directory.CreateDirectory(dir);
                    using (Bitmap bmp = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                        bmp.Save(Path.Combine(dir, "tab-ss.png"), ImageFormat.Png);
                    }
                    Console.WriteLine("[info] 截图 " + Path.Combine(dir, "tab-ss.png"));
                    form.Close();
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("[FAIL] 异常：" + ex);
                fails++;
            }
            Console.WriteLine("checks=" + (fails == 0 ? "PASS" : "FAIL") + " fails=" + fails);
            Environment.ExitCode = fails == 0 ? 0 : 1;
        }
    }
}
