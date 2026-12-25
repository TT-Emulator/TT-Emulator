using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 设置页“数据目录”控件回归：
    ///   · PSV / PS3 / 3DS / WiiU / PS1 五个机种页都有 路径框 + 更改… + 恢复默认 + 打开；
    ///   · 默认显示 程序目录\game\&lt;机种&gt;；
    ///   · 改成自定义路径后回读 ResultDataDirs；
    ///   · 游戏运行中锁定的当前机种页，更改/恢复默认按钮被禁用。
    /// </summary>
    internal static class DataDirUiTest
    {
        private static int _checks;
        private static readonly List<string> Fails = new List<string>();

        private static void Check(bool ok, string name)
        {
            _checks++;
            if (ok) Console.WriteLine("[ok]   " + name);
            else { Fails.Add(name); Console.WriteLine("[FAIL] " + name); }
        }

        private static SystemSettingsForm Create(string lockedTab)
        {
            return new SystemSettingsForm(ScaleMode.Fit, InactiveMode.None, 100, "", true,
                GbDisplay.AutoModel, GbDisplay.DefaultPalette, true, true, lockedTab,
                "Top/Bottom", 0, "Touch", "DS", true, "Split", "", true, "Cubic", false, false, false,
                false, false, false, "off", 100, true, "none", "", false, "", 2.8f, 6.0f);
        }

        private static TabPage PageOf(SystemSettingsForm f, string id)
        {
            TabControl tabs = (TabControl)typeof(SystemSettingsForm)
                .GetField("_tabs", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
            foreach (TabPage page in tabs.TabPages)
            {
                if (string.Equals(page.Tag as string, id, StringComparison.Ordinal)) return page;
            }
            return null;
        }

        private static Control Find(Control parent, string name)
        {
            foreach (Control c in parent.Controls)
            {
                if (string.Equals(c.Name, name, StringComparison.Ordinal)) return c;
                Control nested = Find(c, name);
                if (nested != null) return nested;
            }
            return null;
        }

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                using (SystemSettingsForm f = Create(null))
                {
                    string[] ids = { PlatformData.PsvId, PlatformData.Ps3Id, PlatformData.ThreeDsId,
                        PlatformData.WiiUId, PlatformData.Ps1Id };
                    foreach (string id in ids)
                    {
                        TabPage page = PageOf(f, id);
                        Check(page != null, id + " 页存在");
                        if (page == null) continue;
                        TextBox box = Find(page, "dataPath_" + id) as TextBox;
                        Button change = Find(page, "dataChange_" + id) as Button;
                        Button reset = Find(page, "dataReset_" + id) as Button;
                        Button open = Find(page, "dataOpen_" + id) as Button;
                        Check(box != null && change != null && reset != null && open != null,
                            id + " 页有 路径框/更改/恢复默认/打开");
                        if (box != null)
                        {
                            Check(string.Equals(box.Text, PlatformData.DefaultRootFor(id), StringComparison.OrdinalIgnoreCase),
                                id + " 默认显示 程序目录\\game\\" + PlatformData.Find(id).RootFolder + "（" + box.Text + "）");
                        }
                    }

                    /* 模拟用户改了 PS3 目录：本地快照应回读，页面路径框也要刷新。 */
                    Dictionary<string, string> dirs = (Dictionary<string, string>)typeof(SystemSettingsForm)
                        .GetField("_dataDirs", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                    string custom = Path.Combine(Path.GetTempPath(), "RetroTool-datadir-ui");
                    dirs[PlatformData.Ps3Id] = custom;
                    typeof(SystemSettingsForm).GetMethod("RefreshDataDirUi", BindingFlags.NonPublic | BindingFlags.Instance)
                        .Invoke(f, new object[] { PlatformData.Ps3Id });
                    TextBox ps3Box = Find(PageOf(f, PlatformData.Ps3Id), "dataPath_ps3") as TextBox;
                    Check(ps3Box != null && string.Equals(ps3Box.Text, custom, StringComparison.OrdinalIgnoreCase),
                        "改自定义后路径框刷新");
                    Check(string.Equals(f.ResultDataDirs[PlatformData.Ps3Id], custom, StringComparison.OrdinalIgnoreCase),
                        "ResultDataDirs 回读自定义路径");
                }

                using (SystemSettingsForm locked = Create(PlatformData.ThreeDsId))
                {
                    TabPage page = PageOf(locked, PlatformData.ThreeDsId);
                    Button change = Find(page, "dataChange_3ds") as Button;
                    Button reset = Find(page, "dataReset_3ds") as Button;
                    Button open = Find(page, "dataOpen_3ds") as Button;
                    Check(change != null && !change.Enabled, "3DS 游戏运行中：更改按钮禁用");
                    Check(reset != null && !reset.Enabled, "3DS 游戏运行中：恢复默认按钮禁用");
                    Check(open != null && open.Enabled, "3DS 游戏运行中：打开目录仍可用");
                }
            }
            catch (Exception ex)
            {
                Fails.Add("异常：" + ex);
                Console.WriteLine("[FAIL] 异常：" + ex);
            }

            Console.WriteLine();
            Console.WriteLine("checks=" + _checks + "  fails=" + Fails.Count);
            if (Fails.Count > 0)
            {
                Console.WriteLine("RESULT: FAIL");
                Environment.Exit(1);
            }
            Console.WriteLine("RESULT: PASS");
        }
    }
}
