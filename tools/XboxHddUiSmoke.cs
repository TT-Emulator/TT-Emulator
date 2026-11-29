using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// Xbox 硬盘 UI 冒烟（2026-11-30）：
    ///   ① XboxHddForm：默认规格 = 官方 Dashboard，选“空白”后容量可选，点“开始生成”能拿到参数；
    ///   ② XboxHddProgressForm：后台线程跑工作并正确返回结果（设置页的真实路径）。
    /// 用法：XboxHddUiSmoke.exe
    /// </summary>
    internal static class XboxHddUiSmoke
    {
        private static int _fail;

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Console.WriteLine("== XboxHddForm ==");
            using (XboxHddForm dlg = new XboxHddForm())
            {
                dlg.Show();
                Application.DoEvents();
                Check(dlg.Mode == null || dlg.Mode == "dashboard", "初始未提交（Mode=null）或默认 dashboard");
                /* 找到“开始生成”，先按默认（Dashboard）提交。 */
                Button start = FindButton(dlg, "开始生成");
                Check(start != null, "找到“开始生成”按钮");
                if (start != null)
                {
                    start.PerformClick();
                    Application.DoEvents();
                    Check(dlg.Mode == "dashboard", "默认规格 = dashboard（实际 " + dlg.Mode + "）");
                    Check(dlg.Size == 8L * 1024 * 1024 * 1024, "默认容量 8 GB（实际 " + dlg.Size + "）");
                }
                if (!dlg.IsDisposed) dlg.Close();
            }

            Console.WriteLine("== XboxHddForm（空白 + 20 GB） ==");
            using (XboxHddForm dlg = new XboxHddForm())
            {
                dlg.Show();
                Application.DoEvents();
                ComboBox spec = FindCombo(dlg, 0);
                ComboBox size = FindCombo(dlg, 1);
                Check(spec != null && size != null, "找到规格/容量下拉");
                if (spec != null && size != null)
                {
                    spec.SelectedIndex = 1;
                    Application.DoEvents();
                    Check(size.Enabled, "选“空白”后容量可选");
                    size.SelectedIndex = 2;   // 20 GB
                    Button start = FindButton(dlg, "开始生成");
                    start.PerformClick();
                    Application.DoEvents();
                    Check(dlg.Mode == "blank", "规格 = blank");
                    Check(dlg.Size == 20L * 1024 * 1024 * 1024, "容量 = 20 GB（实际 " + dlg.Size + "）");
                }
                if (!dlg.IsDisposed) dlg.Close();
            }

            Console.WriteLine("== XboxHddProgressForm ==");
            string tmp = Path.Combine(StorageLayout.BaseDir, "notes", "_xboxhdd-uismoke", "blank.qcow2");
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            string log = "";
            bool ok;
            using (XboxHddProgressForm prog = new XboxHddProgressForm("冒烟", "正在写测试镜像…"))
            {
                ok = prog.RunWork(delegate
                {
                    bool r = XboxHdd.CreateBlank(tmp, 8L * 1024 * 1024 * 1024, out log);
                    System.Threading.Thread.Sleep(300);   // 确认进度窗会等后台线程
                    return r;
                });
            }
            Check(ok, "RunWork 返回后台线程结果（true）");
            Check(File.Exists(tmp) && Qcow2Image.Inspect(tmp).Valid, "后台线程真的写出了 qcow2");
            try { Directory.Delete(Path.GetDirectoryName(tmp), true); } catch { }

            Console.WriteLine();
            Console.WriteLine(_fail == 0 ? "RESULT: PASS" : "RESULT: FAIL (" + _fail + ")");
            Environment.ExitCode = _fail == 0 ? 0 : 1;
        }

        private static Button FindButton(Control parent, string text)
        {
            foreach (Control c in parent.Controls)
            {
                Button b = c as Button;
                if (b != null && b.Text == text) return b;
                Button nested = FindButton(c, text);
                if (nested != null) return nested;
            }
            return null;
        }

        private static ComboBox FindCombo(Control parent, int index)
        {
            int i = 0;
            foreach (Control c in parent.Controls)
            {
                ComboBox b = c as ComboBox;
                if (b != null)
                {
                    if (i == index) return b;
                    ++i;
                }
            }
            return null;
        }

        private static void Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "  [ok] " : "  [FAIL] ") + what);
            if (!ok) ++_fail;
        }
    }
}
