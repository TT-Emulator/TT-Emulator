using System;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>语言框架回归：简中源串 → 繁中（字符转换）/ 英文（词条）/ 未知串回退。</summary>
    internal static class LanguageTest
    {
        private static int _checks;
        private static int _fails;

        private static void Check(bool ok, string name)
        {
            _checks++;
            if (ok) Console.WriteLine("[ok]   " + name);
            else { _fails++; Console.WriteLine("[FAIL] " + name); }
        }

        [STAThread]
        private static void Main()
        {
            Localization.SetFromCode("zh-CN");
            Check(Localization.T("系统设置") == "系统设置", "简中保持原文");
            Check(Localization.Current == UiLanguage.SimplifiedChinese, "简中枚举");

            Localization.SetFromCode("zh-TW");
            Check(Localization.T("系统设置") == "系統設置", "繁中：系统设置→系統設置（实际 " + Localization.T("系统设置") + "）");
            Check(Localization.T("按键设置") == "按鍵設置", "繁中：按键设置→按鍵設置（实际 " + Localization.T("按键设置") + "）");
            Check(Localization.T("窗口") == "窗口", "繁中：窗口不应被错转（实际 " + Localization.T("窗口") + "）");
            Check(Localization.T("游戏") == "遊戲", "繁中：游戏→遊戲（实际 " + Localization.T("游戏") + "）");

            Localization.SetFromCode("en");
            Check(Localization.Current == UiLanguage.English, "英文枚举");
            Check(Localization.T("确定") == "OK", "英文：确定→OK");
            Check(Localization.T("取消") == "Cancel", "英文：取消→Cancel");
            Check(Localization.T("文件(&F)") == "&File", "英文：文件菜单→&File");
            Check(Localization.T("系统设置") == "System Settings", "英文：系统设置→System Settings");
            Check(Localization.T("打开 ROM…") == "Open ROM…", "英文：打开 ROM→Open ROM");
            Check(Localization.T("十字键 上") == "D-Pad Up", "英文：十字键上→D-Pad Up");
            Check(Localization.T("这个键没有词条") == "这个键没有词条", "英文：未翻译串回退简中");

            Localization.SetFromCode("zh-CN");
            Check(Localization.Code == "zh-CN", "Code 回读 zh-CN");
            Localization.SetFromCode("zh-TW");
            Check(Localization.Code == "zh-TW", "Code 回读 zh-TW");
            Localization.SetFromCode("en");
            Check(Localization.Code == "en", "Code 回读 en");
            Localization.SetFromCode("zh-CN");

            Console.WriteLine("checks=" + _checks + " fails=" + _fails);
            Environment.ExitCode = _fails == 0 ? 0 : 1;
        }
    }
}
