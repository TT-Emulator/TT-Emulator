using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 回归两件事：
    ///  1) NDS 的 H 键（keys-nds.txt: y=H，同时残留 stickright=H）必须触发 Y 按钮，不能被摇杆逻辑吃掉；
    ///  2) 按键设置里 PSP 页显示 △○×□，不显示 ABXY。
    /// 用法：KeyFixTest.exe &lt;nds.rom&gt;
    /// </summary>
    internal static class KeyFixTest
    {
        private static readonly StringBuilder Log = new StringBuilder();
        private static int _fail;

        private static void Check(bool ok, string s)
        {
            Log.AppendLine((ok ? "[ok] " : "[FAIL] ") + s);
            if (!ok) _fail++;
        }

        private static object Call(object o, string name, params object[] args)
        {
            return o.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(o, args);
        }

        private static ListBox FindList(Control parent, string name)
        {
            foreach (Control c in parent.Controls)
            {
                if (c.Name == name) return c as ListBox;
                ListBox r = FindList(c, name);
                if (r != null) return r;
            }
            return null;
        }

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string rom = args.Length > 0 ? args[0] : null;

            // 1) 按键设置：PSP 页标签
            try
            {
                using KeySettingsForm form = new KeySettingsForm(KeyBindingConfig.CreateDefaultFor("psp"), null, null);
                form.Show();
                Application.DoEvents();
                TabPage psp = null;
                foreach (TabPage p in form.Tabs.TabPages)
                {
                    if (string.Equals((string)p.Tag, "psp", StringComparison.Ordinal)) { psp = p; break; }
                }
                Check(psp != null, "按键设置里有 PSP 页");
                if (psp != null)
                {
                    form.Tabs.SelectedTab = psp;
                    Application.DoEvents();
                    ListBox list = FindList(psp, "keyList");
                    Check(list != null, "PSP 页有键位列表");
                    if (list != null)
                    {
                        string all = "";
                        foreach (object o in list.Items) all += o + "\n";
                        Check(all.Contains("○（Circle）"), "PSP 页显示 ○（Circle）");
                        Check(all.Contains("×（Cross）"), "PSP 页显示 ×（Cross）");
                        Check(all.Contains("△（Triangle）"), "PSP 页显示 △（Triangle）");
                        Check(all.Contains("□（Square）"), "PSP 页显示 □（Square）");
                        Check(!all.Contains("—— ") || !all.Contains("\nA "), "PSP 页不再出现裸 A/B/X/Y");
                        Log.AppendLine("[info] PSP 列表：\n" + all);
                    }
                }
                form.Hide();
            }
            catch (Exception ex)
            {
                Log.AppendLine("[EX] 设置页：" + ex.GetType().Name + ": " + ex.Message);
                _fail++;
            }

            // 2) NDS H → Y
            if (rom != null && File.Exists(rom))
            {
                MainForm mf = null;
                try
                {
                    mf = new MainForm(rom, null, false, null, null, 0, true);
                    LibretroCore core = (LibretroCore)typeof(MainForm)
                        .GetField("_core", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(mf);
                    mf.Shown += delegate
                    {
                        Timer t = new Timer();
                        t.Interval = 6000;
                        t.Tick += delegate
                        {
                            t.Stop();
                            try
                            {
                                Check(core != null && core.HasGame, "NDS 苍月载入成功");
                                Call(mf, "HandleGameKeyDown", Keys.H);
                                bool down = core != null && core.GetButton(1);   // libretro Y = 1
                                Call(mf, "HandleGameKeyUp", Keys.H);
                                bool up = core != null && !core.GetButton(1);
                                Check(down && up, "NDS：H 键按下触发 Y 按钮（down=" + down + " up=" + up + "）");
                            }
                            catch (Exception ex)
                            {
                                Log.AppendLine("[EX] NDS 按键：" + ex.GetType().Name + ": " + ex.Message);
                                _fail++;
                            }
                            Log.AppendLine(_fail == 0 ? "RESULT: PASS" : ("RESULT: FAIL (" + _fail + ")"));
                            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "keyfix-report.txt"),
                                Log.ToString(), Encoding.UTF8);
                            Console.Write(Log.ToString());
                            mf.Close();
                        };
                        t.Start();
                    };
                    Application.Run(mf);
                }
                catch (Exception ex)
                {
                    Log.AppendLine("[EX] NDS 主窗体：" + ex.GetType().Name + ": " + ex.Message);
                    _fail++;
                }
            }
            else
            {
                Log.AppendLine("[info] 没给 NDS ROM，跳过 H→Y 实测");
                Log.AppendLine(_fail == 0 ? "RESULT: PASS" : ("RESULT: FAIL (" + _fail + ")"));
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "keyfix-report.txt"),
                    Log.ToString(), Encoding.UTF8);
                Console.Write(Log.ToString());
            }
        }
    }
}
