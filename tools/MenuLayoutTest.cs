using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 菜单与设置窗口改版验收：
    ///   1) 顶层菜单不再有“视图”；文件里含 打开/ROM 操作/打开历史/重载 ROM；
    ///   2) 游戏菜单有独立“单帧步进”，速度子菜单里没有“逐帧”；
    ///   3) 设置窗口左侧导航按钮数 = 页数，能切到 3DS 页并截图；
    ///   4) 总设置里音量条与“变速时声音”不再重叠。
    /// </summary>
    internal static class MenuLayoutTest
    {
        private static string _report;
        private static int _fail;

        private static void Check(bool ok, string name)
        {
            _report += (ok ? "[ok]   " : "[FAIL] ") + name + "\r\n";
            if (!ok) _fail++;
        }

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try { Menus(); } catch (Exception ex) { _report += "[error] menus " + ex + "\r\n"; _fail++; }
            try { Recent(); } catch (Exception ex) { _report += "[error] recent " + ex + "\r\n"; _fail++; }
            try { Settings(); } catch (Exception ex) { _report += "[error] settings " + ex + "\r\n"; _fail++; }
            try { IconSheet(); } catch (Exception ex) { _report += "[error] icons " + ex + "\r\n"; _fail++; }
            try { CoreChecks(); } catch (Exception ex) { _report += "[error] core " + ex + "\r\n"; _fail++; }
            try { BackgroundSizeChecks(); } catch (Exception ex) { _report += "[error] bgsize " + ex + "\r\n"; _fail++; }
            try { ScreenRatioChecks(); } catch (Exception ex) { _report += "[error] ratio " + ex + "\r\n"; _fail++; }

            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "menu-layout-report.txt"),
                _report, Encoding.UTF8);
            Console.Write(_report);
            Console.WriteLine(_fail == 0 ? "[done] all ok" : "[done] failures: " + _fail);
            Environment.ExitCode = _fail == 0 ? 0 : 1;
        }

        private static List<ToolStripMenuItem> TopMenu(MainForm f)
        {
            List<ToolStripMenuItem> list = new List<ToolStripMenuItem>();
            foreach (ToolStripItem i in f.MainMenuStrip.Items)
            {
                ToolStripMenuItem mi = i as ToolStripMenuItem;
                if (mi != null) list.Add(mi);
            }
            return list;
        }

        private static bool HasChild(ToolStripMenuItem parent, string text)
        {
            foreach (ToolStripItem i in parent.DropDownItems)
            {
                ToolStripMenuItem mi = i as ToolStripMenuItem;
                if (mi != null && mi.Text == text) return true;
            }
            return false;
        }

        private static void Menus()
        {
            using (MainForm f = new MainForm(null, null, true, null, null, 0, true))
            {
                List<ToolStripMenuItem> top = TopMenu(f);
                bool hasView = false;
                foreach (ToolStripMenuItem m in top) if (m.Text.StartsWith("视图")) hasView = true;
                Check(!hasView, "顶层菜单不再有“视图”");
                Check(f.Text.IndexOf("未载入", StringComparison.Ordinal) < 0,
                    "没有 ROM 时标题不再提示“未载入”（" + f.Text + "）");

                ToolStripMenuItem file = top.Find(delegate(ToolStripMenuItem m) { return m.Text.StartsWith("文件"); });
                Check(file != null, "有文件菜单");
                if (file != null)
                {
                    Check(HasChild(file, "打开 ROM…"), "文件 → 打开 ROM…");
                    Check(HasChild(file, "ROM 操作"), "文件 → ROM 操作");
                    Check(HasChild(file, "打开历史"), "文件 → 打开历史");
                    Check(HasChild(file, "重载 ROM"), "文件 → 重载 ROM");
                    Check(HasChild(file, "退出"), "文件 → 退出");
                    ToolStripMenuItem ops = null;
                    foreach (ToolStripItem i in file.DropDownItems)
                    {
                        if (i.Text == "ROM 操作") ops = i as ToolStripMenuItem;
                    }
                    Check(ops != null && HasChild(ops, "CIA 转 CCI…") && HasChild(ops, "3DS ROM 解密…"),
                        "ROM 操作里有 CIA 转 CCI / 3DS ROM 解密");
                }

                ToolStripMenuItem game = top.Find(delegate(ToolStripMenuItem m) { return m.Text.StartsWith("游戏"); });
                Check(game != null && HasChild(game, "单帧步进"), "游戏菜单有独立“单帧步进”");
                if (game != null)
                {
                    ToolStripMenuItem speed = null;
                    foreach (ToolStripItem i in game.DropDownItems) if (i.Text == "速度") speed = i as ToolStripMenuItem;
                    Check(speed != null, "游戏菜单仍有“速度”");
                    bool hasFrame = false;
                    if (speed != null)
                    {
                        foreach (ToolStripItem i in speed.DropDownItems) if (i.Text.Contains("逐帧")) hasFrame = true;
                        Check(!hasFrame, "速度子菜单里不再有“逐帧”");
                        Check(speed.DropDownItems.Count == 7, "速度子菜单 7 档（" + speed.DropDownItems.Count + "）");
                    }
                }
            }
        }

        private static void Recent()
        {
            using (MainForm f = new MainForm(null, null, true, null, null, 0, true))
            {
                BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                System.Collections.Generic.List<string> list = (System.Collections.Generic.List<string>)
                    typeof(MainForm).GetField("_recent", flags).GetValue(f);
                list.Clear();
                for (int i = 1; i <= 12; i++) list.Add(@"D:\rom\" + i + ".gba");
                while (list.Count > 10) list.RemoveAt(list.Count - 1);
                typeof(MainForm).GetMethod("BuildRecentMenu", flags).Invoke(f, null);
                ToolStripMenuItem mi = (ToolStripMenuItem)typeof(MainForm).GetField("_miRecent", flags).GetValue(f);
                Check(mi != null && mi.DropDownItems.Count == 10, "打开历史最多 10 条（" + (mi == null ? 0 : mi.DropDownItems.Count) + "）");
                Check(mi != null && mi.DropDownItems[0].Text == "1.gba", "历史第一条是最新的（" + (mi == null ? "" : mi.DropDownItems[0].Text) + "）");
            }
        }

        private static void Settings()
        {
            BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            Type t = typeof(SystemSettingsForm);
            SystemSettingsForm f = new SystemSettingsForm(ScaleMode.Fit, InactiveMode.None, 100, "", true,
                GbDisplay.AutoModel, GbDisplay.DefaultPalette, true, true, null,
                "Top/Bottom", 0, "Touch", "DS", true, "Split", "", true, "Cubic", false, false, false,
                false, false, false, "off", 100, true, "none", "", false, "", 2.8f, 6.0f);
            try
            {
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new Point(-9000, -9000);
                f.ShowInTaskbar = false;
                f.Show();
                Application.DoEvents();

                List<Button> navs = (List<Button>)t.GetField("_navButtons", flags).GetValue(f);
                Check(navs != null && navs.Count == f.TabCount,
                    "左侧导航 = 页数（" + (navs == null ? 0 : navs.Count) + "/" + f.TabCount + "）");
                SettingsNavButton first = navs == null ? null : navs[0] as SettingsNavButton;
                Check(first != null && first.Line1 == "系统设置", "第一个导航按钮是系统设置（" + (first == null ? "" : first.Line1) + "）");
                Check(navs == null || !navs.Exists(x => x is SettingsNavButton && ((SettingsNavButton)x).IsAction), "左侧导航没有遗留“添加核心”动作项");
                bool hidden = f.TabCount < PlatformRegistry.Platforms.Length + 1;
                Check(hidden, "没有核心的机种已隐藏（显示 " + f.TabCount + " / " + (PlatformRegistry.Platforms.Length + 1) + "）");

                Rectangle navR = ((Panel)t.GetField("_nav", flags).GetValue(f)).Bounds;
                Rectangle tabsR = f.Tabs.Bounds;
                Check(navR.Right <= tabsR.Left, "导航在左、内容在右（" + navR + " / " + tabsR + "）");
                Check(f.Tabs.ItemSize.Height <= 2, "页签头已隐藏（ItemSize=" + f.Tabs.ItemSize + "）");

                /* 总设置：音量条与变速行不再重叠 */
                TrackBar vol = (TrackBar)t.GetField("_volumeBar", flags).GetValue(f);
                ComboBox speed = (ComboBox)t.GetField("_speedAudio", flags).GetValue(f);
                Check(vol != null && speed != null && speed.Top >= vol.Bottom + 8,
                    "音量条与“变速时声音”不重叠（音量底 " + (vol == null ? 0 : vol.Bottom) + "，变速顶 " + (speed == null ? 0 : speed.Top) + "）");

                /* 3DS 页 */
                int idx = -1;
                for (int i = 0; i < f.TabCount; i++)
                {
                    if (string.Equals((string)f.Tabs.TabPages[i].Tag, PlatformRegistry.ThreeDsId, StringComparison.Ordinal)) idx = i;
                }
                Check(idx > 0, "存在 3DS 设置页（index=" + idx + "）");
                if (idx > 0)
                {
                    f.Tabs.SelectedIndex = idx;
                    Application.DoEvents();
                    object dual = t.GetField("_tdsDualBox", flags).GetValue(f);
                    object mode = t.GetField("_tds3dMode", flags).GetValue(f);
                    Check(dual != null && mode != null, "3DS 页有“双窗口”和“3D 显示”");
                    Save(f, "_scratch\\settings-3ds.png");
                }

                /* NDS 页截图 */
                int ndsIdx0 = -1;
                for (int i = 0; i < f.TabCount; i++)
                {
                    if (string.Equals((string)f.Tabs.TabPages[i].Tag, PlatformRegistry.NdsId, StringComparison.Ordinal)) ndsIdx0 = i;
                }
                if (ndsIdx0 > 0) { f.Tabs.SelectedIndex = ndsIdx0; Application.DoEvents(); Save(f, "_scratch\\settings-nds.png"); }

                /* NDS 页：下屏无边框/全屏 不压到 Slot-2 提示 */
                int ndsIdx = -1;
                for (int i = 0; i < f.TabCount; i++)
                {
                    if (string.Equals((string)f.Tabs.TabPages[i].Tag, PlatformRegistry.NdsId, StringComparison.Ordinal)) ndsIdx = i;
                }
                if (ndsIdx > 0)
                {
                    f.Tabs.SelectedIndex = ndsIdx;
                    Application.DoEvents();
                    CheckBox ch = (CheckBox)t.GetField("_ndsChromelessBox", flags).GetValue(f);
                    CheckBox fu = (CheckBox)t.GetField("_ndsFullscreenBox", flags).GetValue(f);
                    ComboBox ask = (ComboBox)null;
                    Check(ch != null && fu != null, "NDS 页有“下屏无边框/下屏全屏”");
                    if (ch != null && fu != null)
                    {
                        Check(ch.Top >= 240 && fu.Top >= ch.Bottom + 4,
                            "NDS 页两个新选项间距正常（" + ch.Top + " / " + fu.Top + "）");
                    }
                }

                f.Tabs.SelectedIndex = 0;
                Application.DoEvents();
                Save(f, "_scratch\\settings-general.png");
                _report += "[info] 截图 _scratch\\settings-general.png / settings-3ds.png\r\n";
                /* 3DS 页控件 → 结果回读（放到最后，OK 会关闭窗口） */
                if (idx > 0)
                {
                    ((CheckBox)t.GetField("_tdsDualBox", flags).GetValue(f)).Checked = true;
                    ((ComboBox)t.GetField("_tds3dMode", flags).GetValue(f)).SelectedIndex = 1;   // 红蓝
                    ((ComboBox)t.GetField("_tds3dFactor", flags).GetValue(f)).SelectedIndex = 1; // 60%
                    ((ComboBox)t.GetField("_tdsMicBox", flags).GetValue(f)).SelectedIndex = 2;   // 噪声
                    ((CheckBox)t.GetField("_tdsMotionBox", flags).GetValue(f)).Checked = false;
                    ((TextBox)t.GetField("_tdsCamBox", flags).GetValue(f)).Text = @"D:\cam.mpo";
                    ((TextBox)t.GetField("_backgroundBox", flags).GetValue(f)).Text = @"D:\bg.png";
                    ((TrackBar)t.GetField("_motionSpeedBar", flags).GetValue(f)).Value = 40;
                    ((TrackBar)t.GetField("_motionReturnBar", flags).GetValue(f)).Value = 90;
                    t.GetMethod("BtnOkClick", flags).Invoke(f, new object[] { null, EventArgs.Empty });
                    Check(f.ResultThreeDsDual, "3DS 页“双窗口”能回读");
                    Check(f.ResultThreedMode == "anaglyph", "3DS 页 3D 模式回读（" + f.ResultThreedMode + "）");
                    Check(f.ResultThreedFactor == 60, "3D 强度回读 60（" + f.ResultThreedFactor + "）");
                    Check(f.ResultMicSource == "noise", "麦克风回读 noise（" + f.ResultMicSource + "）");
                    Check(!f.ResultMotion3d, "动作感应回读 false");
                    Check(f.ResultCamImage == @"D:\cam.mpo", "摄像头图片回读（" + f.ResultCamImage + "）");
                    Check(f.ResultBackgroundImage == @"D:\bg.png", "背景图片回读（" + f.ResultBackgroundImage + "）");
                    Check(Math.Abs(f.ResultMotionSpeed - 4.0f) < 0.01f && Math.Abs(f.ResultMotionReturn - 9.0f) < 0.01f,
                        "动作感应速度回读（" + f.ResultMotionSpeed + " / " + f.ResultMotionReturn + "）");
                }


            }
            finally
            {
                f.Close();
                f.Dispose();
            }
        }

        private static void ScreenRatioChecks()
        {
            Rectangle top, bottom;
            int gap;
            ScreenGeometry.NdsSplitLayout(256, 384, ScreenGeometry.NdsRealGapPx,
                new Rectangle(0, 0, 512, 1000), out top, out bottom, out gap);
            Check(top.Width == 512 && top.Height == 384 && bottom.Height == 384,
                "NDS 上下屏等大（" + top + " / " + bottom + "）");
            Check(gap == 176 && Math.Abs((double)gap / top.Height - 88.0 / 192.0) < 0.01,
                "NDS 转轴间距按 88px 比例（gap=" + gap + ", 屏高=" + top.Height + "）");

            using (Bitmap frame = new Bitmap(400, 480))
            {
                Rectangle t3 = ScreenGeometry.TopRect(frame, RetroPlatform.ThreeDS);
                Rectangle b3 = ScreenGeometry.BottomRect(frame, RetroPlatform.ThreeDS);
                Check(t3.Width == 400 && t3.Height == 240 &&
                      Math.Abs((double)t3.Width / t3.Height - 5.0 / 3.0) < 0.01,
                    "3DS 上屏 400×240（5:3）");
                Check(b3.Width == 320 && b3.Height == 240 &&
                      Math.Abs((double)b3.Width / b3.Height - 4.0 / 3.0) < 0.01,
                    "3DS 下屏 320×240（4:3）");
                Check(Math.Abs((double)b3.Width / t3.Width - 0.8) < 0.001,
                    "3DS 下屏宽度 = 上屏 80%（真机 61.44/76.8）");
                Check(b3.X == 40, "3DS 下屏左右居中（x=" + b3.X + "）");

                Rectangle t3r, b3r;
                int g3;
                ScreenGeometry.ThreeDsSplitLayout(400, 480, ScreenGeometry.ThreeDsRealGapPx,
                    new Rectangle(0, 0, 1200, 1600), out t3r, out b3r, out g3);
                Check(Math.Abs((double)g3 - 56.0 / 240.0 * t3r.Height) <= 1.5 && Math.Abs((double)g3 / t3r.Height - 56.0 / 240.0) < 0.01,
                    "3DS 转轴间距按 56px 比例（gap=" + g3 + ", 屏高=" + t3r.Height + "）");
                Check(Math.Abs((double)b3r.Width / t3r.Width - 0.8) < 0.001,
                    "3DS 分离绘制的下屏宽 = 上屏 80%");
            }
        }

        private static void BackgroundSizeChecks()
        {
            Size s = MainForm.ClientSizeForBackground(320, 240, 1920, 1080, 0);
            Check(s.Width == 320 && s.Height == 240, "小图不放大（" + s + "）");

            s = MainForm.ClientSizeForBackground(1647, 2544, 1200, 1860, 0);
            Check(s.Width == 1200 && s.Height <= 1860 && Math.Abs((double)s.Width / s.Height - 1647.0 / 2544.0) < 0.005,
                "竖图按高缩放且不变形（" + s + "）");

            s = MainForm.ClientSizeForBackground(4000, 3000, 1920, 1040, 32);
            Check(s.Width <= 1920 && s.Height - 32 <= 1040 &&
                  Math.Abs((double)s.Width / (s.Height - 32) - 4.0 / 3.0) < 0.005,
                "大图按屏幕缩小且不变形（" + s + "）");
        }

        private static void CoreChecks()
        {
            string root = AppDomain.CurrentDomain.BaseDirectory;
            Check(CoreRegistry.HasCore("gba"), "检测到 GBA 核心");
            Check(CoreRegistry.HasCore("nds"), "检测到 NDS 核心");
            Check(CoreRegistry.HasCore("3ds"), "检测到 3DS 核心");
            Check(CoreRegistry.HasCore("nes"), "NES 核心已安装");
            Check(CoreRegistry.CoreSummary("gba").Contains("mGBA"), "GBA 核心名/版本（" + CoreRegistry.CoreSummary("gba") + "）");
            Check(CoreRegistry.CoreSummary("nds").Contains("melonDS"), "NDS 核心名/版本（" + CoreRegistry.CoreSummary("nds") + "）");

            string id, label;
            Check(CoreRegistry.Identify(Path.Combine(root, "cores", "NINTENDO_GAME_BOY", "core", "mgba_libretro.dll"), out id, out label) && id == "gba",
                "识别 mgba 核心 = GBA（" + id + " / " + label + "）");
            Check(CoreRegistry.Identify(Path.Combine(root, "cores", "NINTENDO_3DS", "core", "azahar_libretro.dll"), out id, out label) && id == "3ds",
                "识别 azahar 核心 = 3DS");
            Check(!CoreRegistry.Identify(Path.Combine(root, "RetroTool.exe"), out id, out label),
                "非核心文件 → 暂不支持");

            CoreRegistry.BiosSlot slot;
            string why = "未安装，跳过";
            string gbaBios = Path.Combine(root, "cores", "NINTENDO_GAME_BOY_ADVANCE", "bios", "gba_bios.bin");
            Check(!File.Exists(gbaBios) || CoreRegistry.ValidateBios("gba", gbaBios, out slot, out why),
                "GBA BIOS 审核通过/未安装（" + why + "）");
            string ndsBios = Path.Combine(root, "cores", "NINTENDO_DS", "bios", "bios7.bin");
            Check(!File.Exists(ndsBios) || (CoreRegistry.ValidateBios("nds", ndsBios, out slot, out why) && slot.Id == "bios7"),
                "NDS bios7 审核通过/未安装（" + why + "）");
            string bad = Path.Combine(Path.GetTempPath(), "bios-bad.bin");
            File.WriteAllBytes(bad, new byte[123]);
            Check(!CoreRegistry.ValidateBios("gba", bad, out slot, out why), "错误大小 BIOS 被拒（" + why + "）");
            File.Delete(bad);
        }

        private static void IconSheet()
        {
            List<string> ids = new List<string>();
            ids.Add("general");
            foreach (PlatformDef d in PlatformRegistry.Platforms) ids.Add(d.Id);

            List<string> hashes = new List<string>();
            int cell = 150;
            int cols = 6;
            int rows = (ids.Count + cols - 1) / cols;
            using (Bitmap sheet = new Bitmap(cols * cell, rows * cell))
            {
                using (Graphics g = Graphics.FromImage(sheet))
                {
                    g.Clear(Color.FromArgb(246, 247, 249));
                    using (Font font = new Font("Microsoft YaHei", 10f))
                    using (SolidBrush text = new SolidBrush(Color.FromArgb(40, 40, 44)))
                    {
                        for (int i = 0; i < ids.Count; i++)
                        {
                            Bitmap icon = PlatformIcons.Create(ids[i], 96);
                            int x = (i % cols) * cell;
                            int y = (i / cols) * cell;
                            g.DrawImage(icon, x + (cell - 96) / 2, y + 10);
                            string label = ids[i];
                            SizeF sz = g.MeasureString(label, font);
                            g.DrawString(label, font, text, x + (cell - sz.Width) / 2, y + 112);
                            hashes.Add(Hash(icon));
                            icon.Dispose();
                        }
                    }
                }
                sheet.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "icons-all.png"),
                    ImageFormat.Png);
            }

            bool allDistinct = true;
            for (int i = 0; i < hashes.Count; i++)
            {
                for (int j = i + 1; j < hashes.Count; j++)
                {
                    if (hashes[i] == hashes[j]) allDistinct = false;
                }
            }
            Check(hashes.Count == PlatformRegistry.Platforms.Length + 1,
                "每个机种都有图标（" + hashes.Count + " 个）");
            Check(allDistinct, "所有机种图标互不相同");
        }

        private static string Hash(Bitmap b)
        {
            long sum = 0;
            for (int y = 0; y < b.Height; y += 3)
            {
                for (int x = 0; x < b.Width; x += 3)
                {
                    Color c = b.GetPixel(x, y);
                    sum = sum * 131 + c.ToArgb();
                }
            }
            return sum.ToString("X");
        }

        private static void Save(Form f, string path)
        {
            using (Bitmap bmp = new Bitmap(f.ClientSize.Width, f.ClientSize.Height))
            {
                f.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                bmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, path), ImageFormat.Png);
            }
        }
    }
}
