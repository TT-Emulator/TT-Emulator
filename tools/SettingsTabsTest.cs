using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 设置窗口验收（新 UI）：
    ///   · 只显示“本机已有核心”的机种；没有核心的机种在左侧栏隐藏；
    ///   · 左侧按钮：机种全称 + 核心名/版本；没有“添加核心”按钮；
    ///   · 载入 ROM 时其它机种页锁定，点被锁的导航按钮会给提示；
    ///   · 每个机种页的提示都改成 “?” 按钮（不再有大段提示文字）；
    ///   · 结果回读（机型/调色板/开机画面）。
    /// </summary>
    internal static class SettingsTabsTest
    {
        private static readonly List<string> Fails = new List<string>();
        private static int _checks;

        private static void Check(bool ok, string name)
        {
            _checks++;
            if (!ok)
            {
                Fails.Add(name);
                Console.WriteLine("[FAIL] " + name);
            }
            else
            {
                Console.WriteLine("[ok]   " + name);
            }
        }

        private static SystemSettingsForm Create(string lockedTab, string background = "")
        {
            return new SystemSettingsForm(ScaleMode.Fit, InactiveMode.None, 100, "", true,
                GbDisplay.AutoModel, GbDisplay.DefaultPalette, true, true, lockedTab,
                "Top/Bottom", 0, "Touch", "DS", true, "Split", "", true, "Cubic", false, false, false,
                false, false, false, "off", 100, true, "none", "", false, background, 2.8f, 6.0f);
        }

        private static List<Button> Navs(SystemSettingsForm f)
        {
            return (List<Button>)typeof(SystemSettingsForm)
                .GetField("_navButtons", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
        }

        private static string Line1(Button b)
        {
            SettingsNavButton nb = b as SettingsNavButton;
            return nb == null ? "" : nb.Line1;
        }

        private static string Line2(Button b)
        {
            SettingsNavButton nb = b as SettingsNavButton;
            return nb == null ? "" : nb.Line2;
        }

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            /* 防回归：设置页首次构造曾经因为“每个机种页都全树扫 cores\*.dll”慢到 2.7-4 秒。
               这里先量一次冷启动构造，超过 1.5s 直接红。 */
            Stopwatch warm = Stopwatch.StartNew();
            using (SystemSettingsForm perf = Create(null)) { }
            warm.Stop();
            Check(warm.ElapsedMilliseconds < 1500,
                "设置页首次构造 <1.5s（实测 " + warm.ElapsedMilliseconds + "ms）");

            List<string> visible = new List<string>();
            foreach (PlatformDef def in PlatformRegistry.Platforms)
            {
                if (def.Supported && CoreRegistry.HasCore(def.Id)) visible.Add(def.Id);
            }

            try { NoRom(visible); } catch (Exception ex) { Check(false, "no-rom: " + ex.Message); }
            try { Locked(visible); } catch (Exception ex) { Check(false, "locked: " + ex.Message); }
            try { Results(); } catch (Exception ex) { Check(false, "results: " + ex.Message); }

            Console.WriteLine();
            Console.WriteLine("checks=" + _checks + " fails=" + Fails.Count);
            foreach (string s in Fails) Console.WriteLine("  FAIL: " + s);
            Environment.ExitCode = Fails.Count == 0 ? 0 : 1;
        }

        private static void NoRom(List<string> visible)
        {
            using (SystemSettingsForm f = Create(null))
            {
                /* 真正 Show 一次（挪到屏幕外，避免闪窗）：不显示时 TabPage 没有真实
                   ClientSize，下面“内容是否放得下”的检查会误判。 */
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new Point(-32000, -32000);
                f.ShowInTaskbar = false;
                f.Show();
                Application.DoEvents();
                Check(f.TabCount == visible.Count + 1,
                    "只显示有核心的机种（" + visible.Count + " + 总设置 = " + f.TabCount + "）");
                Check(f.Tabs.TabPages[0].Text == "总设置", "第一个页仍是总设置");

                List<Button> navs = Navs(f);
                Check(navs != null && navs.Count == f.TabCount,
                    "导航按钮 = 页数（" + (navs == null ? 0 : navs.Count) + "）");
                Check(navs != null && navs[navs.Count - 1] is SettingsNavButton &&
                    !((SettingsNavButton)navs[navs.Count - 1]).IsAction, "不再有“添加核心”动作按钮");
                Check(Line1(navs[0]) == "系统设置" && Line2(navs[0]).Length > 0,
                    "第一个按钮两排文字（" + Line1(navs[0]) + " / " + Line2(navs[0]) + "）");
                bool navDefaultCursor = true;
                foreach (Button nb in navs) if (nb.Cursor != Cursors.Default) navDefaultCursor = false;
                Check(navDefaultCursor, "左侧机种导航保持默认箭头光标（悬停不缩成小手）");
                /* 2026-12-15：街机补图标 + 3DO/Atari2600/N-Gage 新图标，都要真的挂到左侧导航。 */
                bool iconOk = true;
                string[] iconIds = { "arcade", "3do", "atari2600", "ngage" };
                foreach (string iconId in iconIds)
                {
                    int found = -1;
                    for (int ti = 0; ti < f.TabCount; ti++)
                        if (string.Equals(f.Tabs.TabPages[ti].Tag as string, iconId, StringComparison.Ordinal)) found = ti;
                    SettingsNavButton nb = found >= 0 ? navs[found] as SettingsNavButton : null;
                    if (nb == null || nb.Icon == null || nb.Icon.Width < 16) iconOk = false;
                }
                Check(iconOk, "设置左侧导航有 街机/3DO/ATARI2600/N-GAGE 图标");

                bool twoLine = true;
                for (int i = 1; i < navs.Count; i++)
                {
                    if (string.IsNullOrEmpty(Line1(navs[i])) || string.IsNullOrEmpty(Line2(navs[i]))) twoLine = false;
                }
                Check(twoLine, "每个机种按钮都有“全称 + 核心/版本”两排");

                bool all = true;
                for (int i = 0; i < f.TabCount; i++) if (!f.IsTabAllowed(i)) all = false;
                Check(all, "没载入 ROM 时所有页可调");
                if (f.TabCount > 3)
                {
                    f.Tabs.SelectedIndex = 3;
                    Check(f.Tabs.SelectedIndex == 3, "没载入 ROM 时可切到第 4 个页");
                }

                int helps = 0;
                foreach (TabPage page in f.Tabs.TabPages)
                {
                    foreach (Control c in page.Controls)
                    {
                        Button b = c as Button;
                        if (b != null && b.Text == "?") helps++;
                    }
                }
                Check(helps > 0, "提示已改成 “?” 按钮（当前 " + helps + " 个）");

                Button okBtn = (Button)typeof(SystemSettingsForm)
                    .GetField("_btnOk", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                Check(okBtn != null && okBtn.Text == "确定" && okBtn.Height > 0,
                    "确定按钮存在且可见（" + (okBtn == null ? "null" : okBtn.Text) + "）");
                Check(okBtn != null && f.Tabs.Bottom <= okBtn.Top,
                    "内容区不遮挡确定按钮（tabs.Bottom=" + f.Tabs.Bottom + " btn.Top=" + (okBtn == null ? 0 : okBtn.Top) + "）");

                /* 2026-12-13：每个机种页底部的“倒带”组原来写死在 y=496，会盖住
                   核心状态文字/简易预设/添加核心按钮。这里逐页检查：控件之间不许重叠，
                   倒带组必须在其它内容下方，且默认尺寸下整页放得下（不靠滚动遮过去）。 */
                int overlapPages = 0;
                int rewindBad = 0;
                int overflowPages = 0;
                foreach (TabPage page in f.Tabs.TabPages)
                {
                    if (CountOverlaps(page) > 0) overlapPages++;
                    GroupBox rewind = null;
                    int contentBottom = 0;
                    int maxBottom = 0;
                    foreach (Control c in page.Controls)
                    {
                        if (c.Bottom > maxBottom) maxBottom = c.Bottom;
                        if (c.Name == "rewindBox") { rewind = c as GroupBox; continue; }
                        if (c.Bottom > contentBottom) contentBottom = c.Bottom;
                    }
                    if (rewind != null)
                    {
                        if (rewind.Top < contentBottom + 2) rewindBad++;
                    }
                    if (maxBottom > page.ClientSize.Height + 2) overflowPages++;
                }
                Check(overlapPages == 0, "设置页没有互相遮挡的控件（" + overlapPages + " 页有重叠）");
                Check(rewindBad == 0, "倒带组都在本页其它内容下方（" + rewindBad + " 页压住内容）");
                Check(overflowPages == 0, "默认尺寸下各页内容放得下（" + overflowPages + " 页超出）");

                /* 2026-12-20：每机种固定核心。设置页不再有任何核心选择控件，只读显示四项信息。 */
                int coreChoiceCombos = 0, addCoreButtons = 0, infoMissing = 0, infoIncomplete = 0;
                foreach (TabPage page in f.Tabs.TabPages)
                {
                    if (string.Equals(page.Tag as string, PlatformRegistry.GeneralId, StringComparison.Ordinal)) continue;
                    foreach (Control c in page.Controls)
                    {
                        ComboBox cb = c as ComboBox;
                        if (cb != null)
                        {
                            foreach (object item in cb.Items)
                                if (item is CoreRegistry.CoreChoice) coreChoiceCombos++;
                        }
                        Button bt = c as Button;
                        if (bt != null && bt.Text != null && bt.Text.Contains("添加核心")) addCoreButtons++;
                    }
                    Control[] l0 = page.Controls.Find("coreInfoLine0", true);
                    Control[] l1 = page.Controls.Find("coreInfoLine1", true);
                    if (l0.Length != 1 || l1.Length != 1) { infoMissing++; continue; }
                    CoreRegistry.CoreDisplayInfo d = CoreRegistry.GetDisplayInfo(page.Tag as string);
                    if (l0[0].Text.IndexOf(d.Name, StringComparison.Ordinal) < 0 || l0[0].Text.IndexOf(d.Version, StringComparison.Ordinal) < 0 ||
                        l1[0].Text.IndexOf(d.Creator, StringComparison.Ordinal) < 0 || l1[0].Text.IndexOf("未登记", StringComparison.Ordinal) >= 0 ||
                        l1[0].Text.IndexOf(d.Modifier, StringComparison.Ordinal) < 0)
                    {
                        infoIncomplete++;
                        Console.WriteLine("[info] " + page.Tag + " | " + l0[0].Text + " | " + l1[0].Text);
                    }
                }
                Check(coreChoiceCombos == 0, "每机种固定核心：设置页没有核心下拉（CoreChoice 项=" + coreChoiceCombos + "）");
                Check(addCoreButtons == 0, "每机种固定核心：设置页没有“添加核心…”按钮");
                Check(infoMissing == 0, "每机种页都有只读核心信息块（缺 " + infoMissing + " 页）");
                Check(infoIncomplete == 0, "只读四项（核心/版本/创造者/修改者）都显示且已登记（不完整 " + infoIncomplete + " 页）");
                f.Hide();
            }
        }

        /// <summary>同层控件里重叠 ≥10% 的对数（GroupBox/Panel 也算，倒带组就属于这种）。</summary>
        private static int CountOverlaps(Control parent)
        {
            var list = new List<Control>();
            foreach (Control c in parent.Controls) list.Add(c);
            int n = 0;
            for (int i = 0; i < list.Count; i++)
            {
                for (int j = i + 1; j < list.Count; j++)
                {
                    Rectangle r = Rectangle.Intersect(list[i].Bounds, list[j].Bounds);
                    if (r.IsEmpty) continue;
                    long inter = (long)r.Width * r.Height;
                    long min = Math.Min((long)list[i].Width * list[i].Height, (long)list[j].Width * list[j].Height);
                    if (min > 0 && inter * 100 / min >= 10) n++;
                }
            }
            return n;
        }

        private static void Locked(List<string> visible)
        {
            for (int idx = 0; idx < visible.Count; idx++)
            {
                string id = visible[idx];
                using (SystemSettingsForm f = Create(id))
                {
                    int expected = -1;
                    for (int i = 0; i < f.TabCount; i++)
                    {
                        if (string.Equals((string)f.Tabs.TabPages[i].Tag, id, StringComparison.Ordinal)) expected = i;
                    }
                    Check(expected > 0, id + ": 找到自己的页（index " + expected + "）");
                    if (expected < 0) continue;
                    Check(f.Tabs.SelectedIndex == expected, id + ": 打开系统设置即跳到运行机种页");
                    f.Tabs.SelectedIndex = expected;
                    Application.DoEvents();

                    Check(f.Tabs.SelectedIndex == expected, id + ": 可以停在自己的页");
                    bool othersLocked = true;
                    for (int i = 0; i < f.TabCount; i++)
                    {
                        if (i != 0 && i != expected && f.IsTabAllowed(i)) othersLocked = false;
                    }
                    Check(othersLocked, id + ": 其它机种页都锁定");

                    int target = expected == 1 ? 2 : 1;
                    List<Button> navs = Navs(f);
                    if (target < f.TabCount)
                    {
                        /* 窗口没 Show，PerformClick 受 CanSelect 限制；直接触发 OnClick。 */
                        typeof(Button).GetMethod("OnClick", BindingFlags.NonPublic | BindingFlags.Instance)
                            .Invoke(navs[target], new object[] { EventArgs.Empty });
                        Application.DoEvents();
                        Check(f.Tabs.SelectedIndex == expected,
                            id + ": 点被锁的导航按钮被忽略（仍 " + f.Tabs.SelectedIndex + "）");
                        Label lockLabel = (Label)typeof(SystemSettingsForm)
                            .GetField("_lblLock", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                        Check(lockLabel != null && lockLabel.Text.Contains("不可修改"),
                            id + ": 给出锁定提示");
                    }
                }
            }
        }

        private static void Results()
        {
            using (SystemSettingsForm f = Create(null))
            {
                ComboBox model = (ComboBox)typeof(SystemSettingsForm)
                    .GetField("_gbModelBox", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                ComboBox palette = (ComboBox)typeof(SystemSettingsForm)
                    .GetField("_gbPaletteBox", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                CheckBox boot = (CheckBox)typeof(SystemSettingsForm)
                    .GetField("_bootAnimBox", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                model.SelectedIndex = 1;
                palette.SelectedIndex = 2;
                boot.Checked = false;
                MethodInfo ok = typeof(SystemSettingsForm).GetMethod("BtnOkClick",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                ok.Invoke(f, new object[] { null, EventArgs.Empty });

                Check(f.ResultGbModel != null && f.ResultGbModel.Length > 0, "OK 回读机型：" + f.ResultGbModel);
                Check(f.ResultGbPalette != null && f.ResultGbPalette.Length > 0, "OK 回读调色板：" + f.ResultGbPalette);
                Check(!f.ResultBootAnimation, "OK 回读开机画面 = 关");
                Check(!f.ResultNdsViewDirty, "打开设置时呈现方式未被标记为手动修改");
                ComboBox viewBox = (ComboBox)typeof(SystemSettingsForm)
                    .GetField("_ndsViewBox", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                viewBox.SelectedIndex = 2;
                Check(f.ResultNdsViewDirty && f.ResultNdsView == "Free", "手动改呈现方式后被标记为需要记忆");
                viewBox.SelectedIndex = 0;
                ComboBox portrait = (ComboBox)typeof(SystemSettingsForm)
                    .GetField("_ndsPortraitBox", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                Check(portrait != null && portrait.Items.Count == 3, "NDS 竖屏选项 = 关闭/顺时针/逆时针");
                Check(f.ResultNdsPortrait == "Off", "NDS 竖屏默认关闭");
            }

            using (SystemSettingsForm f2 = Create(null, @"D:\pics\背景.jpg"))
            {
                TextBox box = (TextBox)typeof(SystemSettingsForm)
                    .GetField("_backgroundBox", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f2);
                Check(box != null && box.Text == @"D:\pics\背景.jpg", "打开设置时回填已保存的背景图（" + (box == null ? "null" : box.Text) + "）");
            }
        }
    }
}
