using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 2026-12-04 PSV 即时存档暂停的回归：MainForm 建好后检查
    /// ① 工具菜单里没有"PSV 即时存档""PSV 倒带可行性"入口；
    /// ② 两个字段读旧 settings 后仍为 false。
    /// 不载入游戏，只构造窗体。
    /// </summary>
    internal static class PsvPauseTest
    {
        [STAThread]
        private static int Main(string[] args)
        {
            int failed = 0;
            try
            {
                using (MainForm form = new MainForm(null, null, false, null, null, 0, true))
                {
                    var texts = new List<string>();
                    CollectMenuTexts(form.MainMenuStrip, texts);
                    string joined = string.Join(" | ", texts.ToArray());
                    bool hasStateEntry = joined.Contains("PSV 即时存档");
                    bool hasCalibEntry = joined.Contains("PSV 倒带可行性");
                    Console.WriteLine("menu entries: state=" + hasStateEntry + " calib=" + hasCalibEntry);
                    if (hasStateEntry || hasCalibEntry) { Console.WriteLine("FAIL: PSV 入口仍在"); failed++; }

                    bool experiment = (bool)GetField(form, "_psvStateExperiment");
                    bool calib = (bool)GetField(form, "_rewindCalibEnabled");
                    Console.WriteLine("fields: _psvStateExperiment=" + experiment + " _rewindCalibEnabled=" + calib);
                    if (experiment || calib) { Console.WriteLine("FAIL: 暂停字段没有强制 false"); failed++; }

                    var mi = typeof(MainForm).GetMethod("SaveSettings", BindingFlags.NonPublic | BindingFlags.Instance);
                    var path = typeof(MainForm).GetProperty("SettingsPath", BindingFlags.NonPublic | BindingFlags.Static);
                    Console.WriteLine("settings path = " + (path != null ? path.GetValue(null, null) : "?"));
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("EX " + ex.GetType().Name + ": " + ex.Message);
                failed++;
            }
            Console.WriteLine(failed == 0 ? "RESULT: PASS" : "RESULT: FAIL");
            return failed == 0 ? 0 : 1;
        }

        private static object GetField(object o, string name)
        {
            FieldInfo f = o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
            return f == null ? null : f.GetValue(o);
        }

        private static void CollectMenuTexts(MenuStrip strip, List<string> texts)
        {
            if (strip == null) return;
            foreach (ToolStripItem item in strip.Items)
                CollectItem(item, texts);
        }

        private static void CollectItem(ToolStripItem item, List<string> texts)
        {
            if (item == null) return;
            if (!string.IsNullOrEmpty(item.Text)) texts.Add(item.Text.Replace("&", ""));
            ToolStripMenuItem mi = item as ToolStripMenuItem;
            if (mi != null)
                foreach (ToolStripItem child in mi.DropDownItems)
                    CollectItem(child, texts);
        }
    }
}
