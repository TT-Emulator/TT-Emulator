using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// DPI 探针：带 app.manifest 编译（DPI-aware），按真实 300% DPI 构建设置窗口并截图，
    /// 用来复现“测试程序正常、真实程序布局乱”的问题。
    /// </summary>
    internal static class SettingsDpiProbe
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            StringBuilder log = new StringBuilder();
            SystemSettingsForm f = new SystemSettingsForm(ScaleMode.Fit, InactiveMode.None, 100, "", true,
                GbDisplay.AutoModel, GbDisplay.DefaultPalette, true, true, null,
                "Top/Bottom", 0, "Touch", "DS", true, "Split", "", true, "Cubic", false, false, false,
                false, false, false, "off", 100, true, "none", "", false, "", 2.8f, 6.0f);
            f.StartPosition = FormStartPosition.Manual;
            f.Location = new Point(20, 20);
            f.ShowInTaskbar = false;
            f.Show();
            Application.DoEvents();

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            log.AppendLine("factor=" + Dpi.Factor.ToString("0.###") + " wa=" + wa);
            log.AppendLine("form client=" + f.ClientSize + " bounds=" + f.Bounds);
            System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            Panel nav = (Panel)typeof(SystemSettingsForm).GetField("_nav", flags).GetValue(f);
            TabControl tabs = (TabControl)typeof(SystemSettingsForm).GetField("_tabs", flags).GetValue(f);
            log.AppendLine("nav=" + (nav == null ? "null" : nav.Bounds.ToString()));
            log.AppendLine("tabs=" + (tabs == null ? "null" : tabs.Bounds.ToString()));
            if (nav != null && nav.Controls.Count > 0)
            {
                log.AppendLine("navButton[0]=" + nav.Controls[0].Bounds);
            }

            /* 再截 NDS / GB 页：确认 BIOS 按钮和 “?” 的位置 */
            foreach (string want in new string[] { "nds", "gbc" })
            {
                for (int i = 0; i < tabs.TabPages.Count; i++)
                {
                    if (string.Equals((string)tabs.TabPages[i].Tag, want, StringComparison.Ordinal))
                    {
                        tabs.SelectedIndex = i;
                        Application.DoEvents();
                        using (Bitmap bp = new Bitmap(f.Width, f.Height))
                        {
                            f.DrawToBitmap(bp, new Rectangle(0, 0, bp.Width, bp.Height));
                            bp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "settings-dpi-" + want + ".png"), ImageFormat.Png);
                        }
                        break;
                    }
                }
            }

            for (int i = 0; i < tabs.TabPages.Count; i++)
            {
                if (string.Equals((string)tabs.TabPages[i].Tag, PlatformRegistry.ThreeDsId, StringComparison.Ordinal))
                {
                    tabs.SelectedIndex = i;
                    Application.DoEvents();
                    using (Bitmap b3 = new Bitmap(f.Width, f.Height))
                    {
                        f.DrawToBitmap(b3, new Rectangle(0, 0, b3.Width, b3.Height));
                        b3.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "settings-dpi-3ds.png"),
                            ImageFormat.Png);
                    }
                    break;
                }
            }

            /* 新机种图标验收：选中 N64 / Xbox 页，导航滚到顶，截整窗 */
            foreach (string want in new string[] { "n64", "xbox" })
            {
                for (int i = 0; i < tabs.TabPages.Count; i++)
                {
                    if (string.Equals((string)tabs.TabPages[i].Tag, want, StringComparison.Ordinal))
                    {
                        tabs.SelectedIndex = i;
                        Application.DoEvents();
                        if (nav != null) nav.AutoScrollPosition = new Point(0, 0);
                        Application.DoEvents();
                        using (Bitmap bnew = new Bitmap(f.Width, f.Height))
                        {
                            f.DrawToBitmap(bnew, new Rectangle(0, 0, bnew.Width, bnew.Height));
                            bnew.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "settings-dpi-new-" + want + ".png"), ImageFormat.Png);
                        }
                        break;
                    }
                }
            }

            /* 选中态截图：不滚回顶部，让新机种图标停在可见区域 */
            foreach (string want in new string[] { "n64", "xbox" })
            {
                for (int i = 0; i < tabs.TabPages.Count; i++)
                {
                    if (string.Equals((string)tabs.TabPages[i].Tag, want, StringComparison.Ordinal))
                    {
                        tabs.SelectedIndex = i;
                        Application.DoEvents();
                        using (Bitmap bsel = new Bitmap(f.Width, f.Height))
                        {
                            f.DrawToBitmap(bsel, new Rectangle(0, 0, bsel.Width, bsel.Height));
                            bsel.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "settings-dpi-new-" + want + "-selected.png"), ImageFormat.Png);
                        }
                        break;
                    }
                }
            }

            /* 诊断：第一个导航按钮的图标是否存在 */
            System.Collections.Generic.List<Button> navs = (System.Collections.Generic.List<Button>)
                typeof(SystemSettingsForm).GetField("_navButtons", flags).GetValue(f);
            if (navs != null && navs.Count > 0)
            {
                object icon = navs[0].GetType().GetField("Icon").GetValue(navs[0]);
                Image img = icon as Image;
                log.AppendLine("button0 icon=" + (img == null ? "null" : img.Width + "x" + img.Height));
                if (img != null) img.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "button0-icon.png"), ImageFormat.Png);
            }
            else
            {
                log.AppendLine("navs=null");
            }
            PlatformIcons.Create("ss", Dpi.S(56)).Save(
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "icon-ss.png"), ImageFormat.Png);

            using (Bitmap bmp = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                bmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "settings-dpi.png"), ImageFormat.Png);
            }
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings-dpi-report.txt"),
                log.ToString(), Encoding.UTF8);
            Console.Write(log.ToString());
            f.Close();
            f.Dispose();
        }
    }
}
