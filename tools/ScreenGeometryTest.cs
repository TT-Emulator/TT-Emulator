using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 3DS/NDS 双屏几何 + 3DS 3D 菜单的离线验收（不需要 3DS ROM）：
    ///   1) 256×384（NDS）与 400×480（3DS 上下两屏）拆出的上/下屏矩形；
    ///   2) 下屏 320×240 居中（3DS）与触摸归一化映射；
    ///   3) 视图菜单里的 3D 显示项只在 3DS 下可用，切换写入 settings。
    /// </summary>
    internal static class ScreenGeometryTest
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

            try { Geometry(); } catch (Exception ex) { _report += "[error] geo " + ex + "\r\n"; _fail++; }
            try { Menu3d(); } catch (Exception ex) { _report += "[error] menu " + ex + "\r\n"; _fail++; }

            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "screen-geometry-report.txt"),
                _report, Encoding.UTF8);
            Console.Write(_report);
            Console.WriteLine(_fail == 0 ? "[done] all ok" : "[done] failures: " + _fail);
            Environment.ExitCode = _fail == 0 ? 0 : 1;
        }

        private static void Geometry()
        {
            using (Bitmap nds = new Bitmap(256, 384))
            {
                Rectangle t = ScreenGeometry.TopRect(nds, RetroPlatform.NDS);
                Rectangle b = ScreenGeometry.BottomRect(nds, RetroPlatform.NDS);
                Check(t == new Rectangle(0, 0, 256, 192), "NDS 上屏 256×192（" + t + "）");
                Check(b == new Rectangle(0, 192, 256, 192), "NDS 下屏 256×192（" + b + "）");
                Check(ScreenGeometry.BottomPointToFrame(b, 0.5, 0.5) == new Point(128, 288),
                    "NDS 下屏中心 → 帧坐标 (128,288)");
            }

            using (Bitmap three = new Bitmap(400, 480))
            {
                Rectangle t = ScreenGeometry.TopRect(three, RetroPlatform.ThreeDS);
                Rectangle b = ScreenGeometry.BottomRect(three, RetroPlatform.ThreeDS);
                Check(t == new Rectangle(0, 0, 400, 240), "3DS 上屏 400×240（" + t + "）");
                Check(b == new Rectangle(40, 240, 320, 240), "3DS 下屏 320×240 居中（" + b + "）");
                Check(ScreenGeometry.BottomPointToFrame(b, 0.0, 0.0) == new Point(40, 240), "3DS 下屏左上角");
                Check(ScreenGeometry.BottomPointToFrame(b, 1.0, 1.0) == new Point(359, 479), "3DS 下屏右下角");
            }

            using (Bitmap single = new Bitmap(400, 240))
            {
                Rectangle t = ScreenGeometry.TopRect(single, RetroPlatform.ThreeDS);
                Rectangle b = ScreenGeometry.BottomRect(single, RetroPlatform.ThreeDS);
                Check(t == new Rectangle(0, 0, 400, 240), "3DS 单屏帧：上屏整帧（" + t + "）");
                Check(b.IsEmpty, "3DS 单屏帧：没有下屏可拆");
            }
        }

        private static void Menu3d()
        {
            Type t = typeof(MainForm);
            BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;

            string cfg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config", "settings.txt");
            string backup = File.Exists(cfg) ? File.ReadAllText(cfg) : "";

            MainForm f = new MainForm(null, null, true, null, null, 0, true);
            try
            {
                /* 默认 NDS：3D 菜单应禁用 */
                t.GetField("_platform", flags).SetValue(f, RetroPlatform.NDS);
                t.GetMethod("Update3dMenuState", flags).Invoke(f, null);
                ToolStripMenuItem menu = (ToolStripMenuItem)t.GetField("_mi3dMenu", flags).GetValue(f);
                Check(menu != null && !menu.Enabled, "NDS 下 3D 菜单禁用");

                t.GetField("_platform", flags).SetValue(f, RetroPlatform.ThreeDS);
                t.GetMethod("Update3dMenuState", flags).Invoke(f, null);
                Check(menu.Enabled, "3DS 下 3D 菜单可用");
                Check(menu.DropDownItems.Count >= 7, "3D 菜单含 5 个模式 + 2 个强度（" + menu.DropDownItems.Count + " 项）");

                t.GetMethod("Set3dMode", flags).Invoke(f, new object[] { "anaglyph", 100 });
                Check((string)t.GetField("_3dMode", flags).GetValue(f) == "anaglyph", "切到红蓝模式");
                ToolStripMenuItem anaglyph = (ToolStripMenuItem)t.GetField("_mi3dAnaglyph", flags).GetValue(f);
                Check(anaglyph.Checked, "菜单勾选红蓝");
                string text = File.Exists(cfg) ? File.ReadAllText(cfg) : "";
                Check(text.Contains("threed=anaglyph"), "settings 写入 threed=anaglyph");
                Check(text.Contains("threedfactor=100"), "settings 写入 threedfactor=100");

                t.GetMethod("Set3dMode", flags).Invoke(f, new object[] { "side_by_side", 60 });
                Check(text.Length >= 0 && (string)t.GetField("_3dMode", flags).GetValue(f) == "side_by_side", "切到左右并排");
                Check((int)t.GetField("_3dFactor", flags).GetValue(f) == 60, "强度 60% 生效");
            }
            finally
            {
                f.Close();
                f.Dispose();
                try { File.WriteAllText(cfg, backup); } catch { }
            }
        }
    }
}
