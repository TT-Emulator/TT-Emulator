using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    internal enum UiLanguage
    {
        SimplifiedChinese = 0,
        TraditionalChinese = 1,
        English = 2
    }

    /// <summary>
    /// 界面语言：简体中文（源语言）/ 繁体中文 / English。
    ///
    /// 源字符串一律写简体中文；T() 负责翻译，Apply() 把已有控件树里的文字批量替换。
    /// 繁体用字符级转换（覆盖界面常用字），英文用精确词条；没有词条时回退简体，
    /// 保证任何新界面都不会出现空白/乱码。
    /// </summary>
    internal static class Localization
    {
        public static UiLanguage Current = UiLanguage.SimplifiedChinese;

        static Localization()
        {
            SetFromCode(Environment.GetEnvironmentVariable("RETROTOOL_LANG") ?? "zh-CN");
        }

        private static readonly Dictionary<string, string> En =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                /* ---- 主菜单 ---- */
                { "文件(&F)", "&File" },
                { "打开 ROM…", "Open ROM…" },
                { "ROM 操作", "ROM Tools" },
                { "CIA 转 CCI…", "CIA to CCI…" },
                { "3DS ROM 解密…", "Decrypt 3DS ROM…" },
                { "光盘镜像转换…", "Convert Disc Image…" },
                { "打开历史", "Recent ROMs" },
                { "重载 ROM", "Reload ROM" },
                { "退出", "Exit" },
                { "游戏(&G)", "&Game" },
                { "速度", "Speed" },
                { "单帧步进", "Frame Step" },
                { "暂停 / 继续", "Pause / Resume" },
                { "FDS 换面（下一面）", "FDS Side (Next)" },
                { "即时存档（Ctrl+F1~F12）", "Save State (Ctrl+F1–F12)" },
                { "即时读档（Shift+F1~F12）", "Load State (Shift+F1–F12)" },
                { "即时存档管理器…", "Save State Manager…" },
                { "设置(&S)", "&Settings" },
                { "系统设置…", "System Settings…" },
                { "按键设置…", "Key Settings…" },
                { "开机画面（启动动画）", "Boot Animation" },
                { "原生 1× 窗口（点对点）", "Native 1× Window" },
                { "帧数上限", "Frame Rate Cap" },
                { "原生（核心帧率）", "Native (core rate)" },
                { "音量增大", "Volume Up" },
                { "音量减小", "Volume Down" },
                { "输出到手柄扬声器（DualSense 蓝牙）", "Output to Controller Speaker (DualSense BT)" },
                { "显示手柄电量", "Show Controller Battery" },
                { "工具(&T)", "&Tools" },
                { "调试模式（绿框/秒表/色卡/音频）", "Debug Mode (frame/clock/color/audio)" },
                { "显示帧率与卡顿", "Show FPS and Stutter" },
                { "游侠修改…", "Memory Editor…" },
                { "记忆卡管理器…", "Memory Card Manager…" },
                { "WiiU光盘解密…", "Wii U Disc Decrypt…" },
                { "联机（GBA 联机线）…", "Link (GBA Cable)…" },
                { "NDS 联机（本机双开：1P + 2P）", "NDS Link (1P + 2P)" },
                { "NDS 竖屏方向", "NDS Portrait" },
                { "关闭（横屏）", "Off (Landscape)" },
                { "竖屏 90° 顺时针", "Portrait 90° CW" },
                { "竖屏 90° 逆时针", "Portrait 90° CCW" },
                { "3DS：CIA 转 CCI…", "3DS: CIA to CCI…" },
                { "帮助(&H)", "&Help" },
                { "关于", "About" },
                { "（还没有打开过 ROM）", "(No recent ROM)" },

                /* ---- 通用按钮 ---- */
                { "确定", "OK" },
                { "取消", "Cancel" },
                { "应用", "Apply" },
                { "关闭", "Close" },
                { "刷新", "Refresh" },
                { "试听", "Test" },
                { "浏览…", "Browse…" },
                { "清除", "Clear" },
                { "添加…", "Add…" },
                { "添加 BIOS…", "Add BIOS…" },
                { "打开文件夹…", "Open Folder…" },
                { "打开系统文件夹…", "Open System Folder…" },
                { "重新检查", "Recheck" },
                { "导入密钥…", "Import Keys…" },
                { "恢复默认", "Restore Defaults" },
                { "本页恢复默认", "Restore This Page" },
                { "按下键盘键", "Press Key" },
                { "按手柄键", "Press Pad Button" },
                { "系统键位", "System Keys" },
                { "键盘 + 手柄", "Keyboard + Gamepad" },

                /* ---- 系统设置：总设置 ---- */
                { "总设置", "General" },
                { "系统设置", "System Settings" },
                { "所有机种通用", "All Platforms" },
                { "快进 / 暂停 / 全屏 / 单帧步进…", "Fast Forward / Pause / Fullscreen / Frame Step…" },
                { "按键 1（Trigger 1）", "Button 1 (Trigger 1)" },
                { "按键 2（Trigger 2）", "Button 2 (Trigger 2)" },
                { "○（Circle）", "○ (Circle)" },
                { "×（Cross）", "× (Cross)" },
                { "△（Triangle）", "△ (Triangle)" },
                { "□（Square）", "□ (Square)" },
                { "L3（左摇杆按下）", "L3 (Left Stick Click)" },
                { "R3（右摇杆按下）", "R3 (Right Stick Click)" },
                { "左摇杆按下", "Left Stick Click" },
                { "右摇杆按下", "Right Stick Click" },
                { "上", "Up" },
                { "下", "Down" },
                { "左", "Left" },
                { "右", "Right" },
                { "右上", "R-Up" },
                { "右下", "R-Down" },
                { "右左", "R-Left" },
                { "右右", "R-Right" },
                { "Nintendo Wii U（Cemu）", "Nintendo Wii U (Cemu)" },
                { "Sony PlayStation 3（RPCS3）", "Sony PlayStation 3 (RPCS3)" },
                { "Microsoft Xbox 360（Xenia）", "Microsoft Xbox 360 (Xenia)" },
                { "Sony PlayStation Vita（Vita3K）", "Sony PlayStation Vita (Vita3K)" },
                { "Microsoft Xbox（初代）", "Microsoft Xbox (Original)" },
                { "Super Famicom / SNES", "Super Famicom / SNES" },
                { "Sega Mega Drive / Genesis", "Sega Mega Drive / Genesis" },
                { "NEC PC Engine / TurboGrafx-16 (+ CD-ROM²)", "NEC PC Engine / TurboGrafx-16 (+ CD-ROM²)" },
                { "Sega Master System / Mark III", "Sega Master System / Mark III" },
                { "SNK NeoGeo Pocket / Pocket Color", "SNK NeoGeo Pocket / Pocket Color" },
                { "缩放模式", "Scaling" },
                { "整数倍（像素最清晰）", "Integer (sharpest pixels)" },
                { "等比缩放（保持比例填满窗口）", "Aspect Fit" },
                { "拉伸（填满窗口，忽略比例）", "Stretch (ignore aspect)" },
                { "窗口失焦时", "On Focus Loss" },
                { "无改变", "Do Nothing" },
                { "暂停游戏", "Pause Game" },
                { "音量降到 20%", "Volume to 20%" },
                { "输出设备", "Output" },
                { "系统默认设备", "System Default" },
                { "1P 手柄", "1P Pad" },
                { "2P 手柄", "2P Pad" },
                { "（已连接）", " (Connected)" },
                { "（未连接）", " (Disconnected)" },
                { "手柄震动（支持的核心）", "Gamepad Rumble (supported cores)" },
                { "音量", "Volume" },
                { "变速时声音", "Speed Audio" },
                { "静音（推荐）", "Mute (recommended)" },
                { "变调跟随速度", "Pitch Follows Speed" },
                { "背景图片", "Background" },
                { "扫描线", "Scanlines" },
                { "轻（25%）", "Light (25%)" },
                { "中（50%）", "Medium (50%)" },
                { "强（75%）", "Strong (75%)" },
                { "界面主题", "Theme" },
                { "浅色（默认）", "Light (default)" },
                { "深色", "Dark" },
                { "机种主题", "Platform Theme" },
                { "简易设置（隐藏专业核心选项入口）", "Simple Settings (hide advanced core options)" },
                { "全屏显示（与快捷键 F11 等效）", "Fullscreen (same as F11)" },
                { "窗口解锁：允许自由拖动/缩放窗口（载入 ROM 不再自动调尺寸、多开不再自动分屏）", "Unlock Window: free move/resize (no auto size/split)" },
                { "语言 / Language", "Language" },
                { "语言", "Language" },
                { "简体中文", "Simplified Chinese" },
                { "繁体中文", "Traditional Chinese" },
                { "English", "English" },

                /* ---- 按键设置 ---- */
                { "按键设置", "Key Settings" },
                { "玩家", "Player" },
                { "手柄映射（本机种）", "Gamepad Mapping" },
                { "键盘", "Keyboard" },
                { "手柄", "Gamepad" },
                { "未设置", "Not set" },
                { "左摇杆", "Left Stick" },
                { "右摇杆", "Right Stick" },
                { "摇杆方向（键盘）", "Stick Directions (keyboard)" },
                { "交换左右摇杆", "Swap Left/Right Sticks" },
                { "摇杆检测", "Stick Test" },
                { "左摇杆灵敏度", "Left Stick Sensitivity" },
                { "右摇杆灵敏度", "Right Stick Sensitivity" },
                { "下一帧（单帧步进）", "Next Frame" },
                { "快进（按住）", "Fast Forward (hold)" },
                { "全屏", "Fullscreen" },
                { "游侠修改", "Memory Editor" },
                { "倒带（按住）", "Rewind (hold)" },
                { "上一帧（倒带步进）", "Previous Frame" },
                { "十字键 上", "D-Pad Up" },
                { "十字键 下", "D-Pad Down" },
                { "十字键 左", "D-Pad Left" },
                { "十字键 右", "D-Pad Right" },
                { "摇杆 上（模拟）", "Stick Up (analog)" },
                { "摇杆 下（模拟）", "Stick Down (analog)" },
                { "摇杆 左（模拟）", "Stick Left (analog)" },
                { "摇杆 右（模拟）", "Stick Right (analog)" },
                { "右摇杆 上（模拟）", "Right Stick Up (analog)" },
                { "右摇杆 下（模拟）", "Right Stick Down (analog)" },
                { "右摇杆 左（模拟）", "Right Stick Left (analog)" },
                { "右摇杆 右（模拟）", "Right Stick Right (analog)" },
                { "仰", "Pitch Up" },
                { "俯", "Pitch Down" },
                { "左转动", "Yaw Left" },
                { "右转动", "Yaw Right" },
                { "左滚动", "Roll Left" },
                { "右滚动", "Roll Right" },
                { "锁定姿态（开/关）", "Motion Lock" },
                { "本页已恢复默认。", "Defaults restored." },
                { "请按下新按键…（Esc 取消）", "Press a key… (Esc to cancel)" },
                { "请按下手柄上的按键…（Esc 取消）", "Press a pad button… (Esc to cancel)" },
                { "已取消。", "Cancelled." },
                { "已设置：", "Set: " },
                { "游戏按键不能带 Ctrl/Shift，请只按一个键。", "Game keys cannot use Ctrl/Shift." },
                { "这个键已经被 1P 的「", "This key is already used by 1P: " },
                { "这个键已经被 2P 的「", "This key is already used by 2P: " },
                { "仍要设置吗？", "Assign anyway?" },
                { "1P/2P 键位冲突", "1P/2P Key Conflict" },
                { "已取消：与其它玩家键位冲突。", "Cancelled: conflicts with another player." },
                { "说明：", "Notes:" },
                { "游戏键不能带 Ctrl/Shift；", "Game keys cannot use Ctrl/Shift." },
                { "同一页里后设置的生效；", "Later assignments win." },
                { "是固定存档组合，不在这里。", " are fixed state shortcuts." },
                { "选中一个按键 → 按键盘或手柄键 → 自动保存", "Select a key → press a keyboard or pad button → saved automatically" },
                { "键盘和手柄两套键位同时生效。", "Keyboard and gamepad bindings are active at the same time." },
                { "点按钮后按键盘或手柄键：两套同时保存。Esc 取消。", "Click a key, then press a keyboard key or pad button. Both are saved. Esc cancels." },
                { "3P/4P 只接外接手柄（键盘不参与）；点按键后按手柄键保存。", "3P/4P use external gamepads only; click a key and press a pad button." },
                { "手柄未连接：插上 Xbox 兼容手柄后可在这里测试摇杆。", "No gamepad detected. Connect an Xbox-compatible pad to test sticks." },
                { "已保存。", "Saved." },
                { "语言设置已保存，重启后生效", "Language saved. Restart to apply." },
                { "请按键盘键或手柄按键…（Esc 取消）", "Press a keyboard key or pad button… (Esc to cancel)" },
                { "请按键盘键…（Esc 取消）", "Press a keyboard key… (Esc to cancel)" },
                { "选中一项 → 点“按下键盘键” → 按下你要的键。Esc 取消。", "Select an item → click “Press Key” → press the key. Esc cancels." },
                { "选中一行 → 点“按手柄键” → 按下手柄按键。", "Select a row → click “Press Pad Button” → press the pad button." },
                { "当前键盘键：", "Current key: " },
                { "当前手柄键：", "Current pad button: " },
                { "3P/4P 只接外接手柄（键盘不参与）；选中一行后按手柄键保存。", "3P/4P use external gamepads only; select a row and press a pad button." },
                { "说明：\r\n· 系统键位各机种共用；\r\n· 机种页的键盘键、手柄映射只影响本机种；\r\n· 游戏键不能带 Ctrl/Shift；\r\n· 同一页里后设置的生效；\r\n· Ctrl+F1~F12 / Shift+F1~F12\r\n  是固定存档组合，不在这里。",
                  "Notes:\r\n· System keys are shared by all platforms;\r\n· Keyboard keys and gamepad mappings on a platform page only affect that platform;\r\n· Game keys cannot use Ctrl/Shift;\r\n· Later assignments on the same page win;\r\n· Ctrl+F1~F12 / Shift+F1~F12 are fixed save-state shortcuts, not here." },
                { "说明：\r\n· 系统键位各机种共用；\r\n· 游戏键不能带 Ctrl/Shift。",
                  "Notes:\r\n· System keys are shared by all platforms;\r\n· Game keys cannot use Ctrl/Shift." },
                /* ---- 固定核心只读信息（2026-12-20） ---- */
                { "核心", "Core" },
                { "版本", "Version" },
                { "创造者", "Creator" },
                { "修改者", "Modified by" },
                { "修改内容", "Modifications" },
                { "版本未知", "version unknown" },
                { "核心未安装", "Core not installed" },
                { "（文件与登记不符，请恢复内置核心）", "(file does not match registry; restore the bundled core)" },
            };

        private static readonly Dictionary<char, char> TwChars = BuildTw();

        private static readonly Dictionary<string, string> TwPhrases =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "复制", "複製" },
                { "恢复", "恢復" },
                { "重复", "重複" },
                { "内存", "記憶體" },
                { "硬盘", "硬碟" },
                { "鼠标", "滑鼠" },
                { "默认", "預設" },
                { "设置", "設置" },
                { "信息", "資訊" },
                { "视频", "影片" },
                { "文件", "檔案" },
                { "文件夹", "資料夾" },
            };

        private static Dictionary<char, char> BuildTw()
        {
            string[] pairs =
            {
                "设設","统統","键鍵","盘盤","摇搖","杆桿","戏戲","画畫","帧幀","显顯","调調","试試",
                "闭閉","启啟","认認","检檢","确確","选選","择擇","档檔","读讀","写寫","储儲","复複",
                "制製","载載","导導","删刪","网網","络絡","联聯","机機","线線","连連","内內","记記",
                "忆憶","体體","麦麥","风風","摄攝","头頭","电電","动動","蓝藍","拟擬","发發","标標",
                "准準","视視","觉覺","语語","简簡","数數","据據","验驗","证證","软軟","驱驅","关關",
                "备備","输輸","项項","级級","专專","业業","预預","帮幫","间間","离離","缩縮","题題",
                "扫掃","听聽","钥鑰","夹夾","径徑","资資","缓緩","带帶","暂暫","继繼","锁鎖","游遊",
                "类類","时時","称稱","汇匯","讯訊","于於","侦偵","开開","应應","员員","码碼","压壓",
                "浅淺",
                "钮鈕","编編","辑輯","寻尋","图圖","录錄","签簽","为為","与與","并並","从從","个個",
                "这這","里裡","后後","现現","实實","际際","页頁","单單","双雙","译譯","说說","见見",
                "观觀","声聲","乐樂","娱娛","触觸","进進","变變","静靜","荐薦","览覽","复復","制製",
                "浅淺",
            };
            Dictionary<char, char> d = new Dictionary<char, char>();
            foreach (string p in pairs)
            {
                if (p.Length == 2 && p[0] != p[1] && !d.ContainsKey(p[0])) d[p[0]] = p[1];
            }
            return d;
        }

        public static string Code
        {
            get
            {
                switch (Current)
                {
                    case UiLanguage.TraditionalChinese: return "zh-TW";
                    case UiLanguage.English: return "en";
                    default: return "zh-CN";
                }
            }
        }

        public static void SetFromCode(string code)
        {
            string c = (code ?? "").Trim().ToLowerInvariant();
            if (c == "en" || c == "en-us" || c == "en-gb") Current = UiLanguage.English;
            else if (c == "zh-tw" || c == "zh-hant" || c == "tw") Current = UiLanguage.TraditionalChinese;
            else Current = UiLanguage.SimplifiedChinese;
        }

        public static string T(string zh)
        {
            if (string.IsNullOrEmpty(zh)) return zh ?? "";
            if (Current == UiLanguage.English)
            {
                string en;
                return En.TryGetValue(zh, out en) ? en : zh;
            }
            if (Current == UiLanguage.TraditionalChinese)
            {
                string s = zh;
                foreach (KeyValuePair<string, string> kv in TwPhrases) s = s.Replace(kv.Key, kv.Value);
                StringBuilder sb = new StringBuilder(s.Length);
                foreach (char c in s)
                {
                    char t;
                    sb.Append(TwChars.TryGetValue(c, out t) ? t : c);
                }
                return sb.ToString();
            }
            return zh;
        }

        public static string T(string zh, string en)
        {
            if (Current == UiLanguage.English) return en;
            return T(zh);
        }

        /// <summary>把控件树里所有“精确等于源字符串”的文字翻译掉；不改用户数据/路径。</summary>
        public static void Apply(Control root)
        {
            if (root == null) return;
            string t = root.Text;
            if (!string.IsNullOrEmpty(t))
            {
                string r = T(t);
                if (!string.Equals(r, t, StringComparison.Ordinal)) root.Text = r;
            }
            ComboBox combo = root as ComboBox;
            if (combo != null && combo.Items.Count > 0)
            {
                for (int i = 0; i < combo.Items.Count; i++)
                {
                    string s = combo.Items[i] as string;
                    if (s == null) continue;
                    string r = T(s);
                    if (!string.Equals(r, s, StringComparison.Ordinal)) combo.Items[i] = r;
                }
            }
            ListBox list = root as ListBox;
            if (list != null && list.Items.Count > 0)
            {
                for (int i = 0; i < list.Items.Count; i++)
                {
                    string s = list.Items[i] as string;
                    if (s == null) continue;
                    string r = T(s);
                    if (!string.Equals(r, s, StringComparison.Ordinal)) list.Items[i] = r;
                }
            }
            ToolStrip strip = root as ToolStrip;
            if (strip != null)
            {
                foreach (ToolStripItem item in strip.Items) ApplyItem(item);
            }
            foreach (Control child in root.Controls) Apply(child);
        }

        private static void ApplyItem(ToolStripItem item)
        {
            if (item == null) return;
            string t = item.Text;
            if (!string.IsNullOrEmpty(t))
            {
                string r = T(t);
                if (!string.Equals(r, t, StringComparison.Ordinal)) item.Text = r;
            }
            ToolStripMenuItem mi = item as ToolStripMenuItem;
            if (mi != null)
            {
                foreach (ToolStripItem child in mi.DropDownItems) ApplyItem(child);
            }
        }
    }
}
