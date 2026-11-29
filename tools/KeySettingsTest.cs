using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class KeySettingsTest
    {
        private static int _checks;
        private static readonly List<string> Fails = new List<string>();

        private static void Check(bool ok, string name)
        {
            _checks++;
            if (ok) Console.WriteLine("[ok]   " + name);
            else { Fails.Add(name); Console.WriteLine("[FAIL] " + name); }
        }

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Check(Actions.GameActionsFor("gbc").Length == 8, "GB/C 只有 十字+AB+Start/Select（8 项）");
            Check(Array.IndexOf(Actions.GameActionsFor("gbc"), Actions.L) < 0, "GB/C 没有 L 键");
            Check(Array.IndexOf(Actions.GameActionsFor("gbc"), Actions.R) < 0, "GB/C 没有 R 键");
            Check(Array.IndexOf(Actions.GameActionsFor("gba"), Actions.X) < 0, "GBA 没有 X/Y");
            Check(Actions.GameActionsFor("gba").Length == 10, "GBA 10 项（含 L/R）");
            Check(Actions.GameActionsFor("nds").Length == 12, "NDS 12 项（ABXY+LR）");
            Check(Actions.GameActionsFor("3ds").Length == 23, "3DS 23 项（12 游戏键 + 4 摇杆 + 6 轴 + 锁定）");
            Check(Actions.GameActionsFor("ss").Length == 14, "SS 14 项（方向 + A/B/C/X/Y/Z + L/R + Start/Mode）");
            Check(Actions.SystemActions.Length == 7, "系统快捷键 7 项");
            KeyBindingConfig sys = KeyBindingConfig.CreateDefault();
            Check(sys.Get(Actions.FrameStep) == Keys.F4, "默认“下一帧”= F4");
            KeyBindingConfig game = KeyBindingConfig.CreateDefault();
            Check(game.Get(Actions.A) == Keys.X && game.Get(Actions.Start) == Keys.Enter, "默认游戏键 A=X / Start=Enter");
            Check(game.Get(Actions.StickUp) == Keys.T && game.Get(Actions.StickRight) == Keys.H, "默认摇杆键 上=T 右=H");
            Check(game.Get(Actions.MotionPitchUp) == Keys.PageUp && game.Get(Actions.MotionYawRight) == Keys.End && game.Get(Actions.MotionRollRight) == Keys.Delete && game.Get(Actions.MotionLock) == Keys.F8, "默认动作感应键 俯=PageDown / 转动右=End / 滚动右=Delete / 锁定=F8");

            Dictionary<string, KeyBindingConfig> map = new Dictionary<string, KeyBindingConfig>();
            Dictionary<string, GamepadMapping> pads = new Dictionary<string, GamepadMapping>();
            foreach (PlatformDef def in PlatformRegistry.Platforms)
            {
                if (def.Supported && CoreRegistry.HasCore(def.Id))
                {
                    map[def.Id] = KeyBindingConfig.CreateDefaultFor(def.Id);
                    pads[def.Id] = GamepadMapping.CreateDefault();
                }
            }
            using (KeySettingsForm f = new KeySettingsForm(sys, map, pads))
            {
                BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                List<SettingsNavButton> navs = (List<SettingsNavButton>)typeof(KeySettingsForm).GetField("_navButtons", flags).GetValue(f);
                Check(f.TabCount == map.Count + 1, "页数 = 系统 + 有核心机种（" + f.TabCount + "）");
                Check(navs.Count == f.TabCount, "左侧导航按钮数 = 页数（" + navs.Count + "）");
                Check(navs[0].Line1 == "系统键位", "第一页是系统键位");

                Check(ListCount(f, 0) == 7, "系统页 7 项（" + ListCount(f, 0) + "）");
                int gbc = IndexOfTag(f, PlatformRegistry.GbcId);
                Check(gbc > 0 && ListCount(f, gbc) == 8, "GB/C 页 8 项（" + (gbc > 0 ? ListCount(f, gbc) : -1) + "）");
                int gba = IndexOfTag(f, PlatformRegistry.GbaId);
                Check(gba > 0 && ListCount(f, gba) == 10, "GBA 页 10 项（" + (gba > 0 ? ListCount(f, gba) : -1) + "）");
                int nds = IndexOfTag(f, PlatformRegistry.NdsId);
                Check(nds > 0 && ListCount(f, nds) == 12, "NDS 页 12 项（" + (nds > 0 ? ListCount(f, nds) : -1) + "）");
                int th = IndexOfTag(f, PlatformRegistry.ThreeDsId);
                Check(th > 0 && ListCount(f, th) == 23, "3DS 页 23 项（" + (th > 0 ? ListCount(f, th) : -1) + "）");
                Check(PadCount(f, gbc) == 8, "GB/C 页手柄映射 8 项（" + PadCount(f, gbc) + "）");
                Check(PadCount(f, gba) == 10, "GBA 页手柄映射 10 项（" + PadCount(f, gba) + "）");
                int ss = IndexOfTag(f, PlatformRegistry.SsId);
                Check(ss > 0 && ListCount(f, ss) == 14, "SS 页 14 项（" + (ss > 0 ? ListCount(f, ss) : -1) + "）");
                Check(ss > 0 && PadCount(f, ss) == 14, "SS 页手柄映射 14 项（" + (ss > 0 ? PadCount(f, ss) : -1) + "）");
                Check(Actions.LabelFor("ss", Actions.Select) == "Mode", "SS 的 Select 显示为 Mode");
                Check(Actions.LabelFor("ss", Actions.MdZ) == "Z", "SS 的 MdZ 显示为 Z");
                Check(PadCount(f, 0) < 0, "系统页没有手柄映射（只放快捷键）");
                Check(ListCount(f, 0) > 0 && navs[0].Line2.Contains("快进"), "系统页说明含“快进”");
            }

            /* 分文件保存/读取 */
            string tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rtkeys");
            System.IO.Directory.CreateDirectory(tmp);
            KeyBindingConfig g = KeyBindingConfig.CreateDefault();
            g.Set(Actions.A, Keys.J);
            g.Save(System.IO.Path.Combine(tmp, "keys-gba.txt"));
            KeyBindingConfig g2 = KeyBindingConfig.Load(System.IO.Path.Combine(tmp, "keys-gba.txt"));
            Check(g2.Get(Actions.A) == Keys.J, "机型键位可单独保存/读取（A=J）");
            KeyBindingConfig s2 = KeyBindingConfig.Load(System.IO.Path.Combine(tmp, "keys-gba.txt"));
            Check(s2.Get(Actions.FrameStep) == Keys.F4, "机型文件里的默认系统键不丢");

            Console.WriteLine("checks=" + _checks + " fails=" + Fails.Count);
            Environment.ExitCode = Fails.Count == 0 ? 0 : 1;
        }

        private static int IndexOfTag(KeySettingsForm f, string tag)
        {
            for (int i = 0; i < f.TabCount; i++)
            {
                if (string.Equals((string)f.Tabs.TabPages[i].Tag, tag, StringComparison.Ordinal)) return i;
            }
            return -1;
        }

        private static int PadCount(KeySettingsForm f, int page)
        {
            if (page < 0 || page >= f.TabCount) return -1;
            f.Tabs.SelectedIndex = page;
            Application.DoEvents();
            foreach (Control c in f.Tabs.TabPages[page].Controls)
            {
                if (c.Name == "padList") return ((ListBox)c).Items.Count;
            }
            return -1;
        }

        private static int ListCount(KeySettingsForm f, int page)
        {
            if (page < 0 || page >= f.TabCount) return -1;
            f.Tabs.SelectedIndex = page;
            Application.DoEvents();
            foreach (Control c in f.Tabs.TabPages[page].Controls)
            {
                if (c is ListBox) return ((ListBox)c).Items.Count;
            }
            return -1;
        }
    }
}
