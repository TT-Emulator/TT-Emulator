using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// 街机面板（摇杆 + 开始 + 投币 + 1~8 号键）到核心按钮的映射。
    ///
    /// 依据：FBNeo 在载入游戏时通过 SET_INPUT_DESCRIPTORS 报告这个游戏实际有哪些键，
    /// 以及每个键绑到 RetroPad 的哪个按钮位（不同基板/不同游戏不一样）。
    /// 这里只做纯逻辑（不碰 UI / 核心），便于自动化测试：
    ///   · 第 k 个动作键 → 面板槽位（2 排 4 列，上排 1/2/3/4，下排 5/6/7/8）：
    ///       3 键 → 1/2/3；4 键 → 1/2/3/4；6 键 → 1/2/3/5/6/7；7/8 键 → 依次填满。
    ///   · 槽位 → RetroPad 按钮位（描述符里的 id）。
    /// 没有描述符时（核心没报）退回 FBNeo“通用顺序”：
    ///   fire1..8 = B(0) A(8) Y(1) X(9) R(11) L(10) R2(13) L2(12)。
    /// </summary>
    internal static class ArcadeInputMap
    {
        public const int PanelCount = 8;
        public const int ArcadeFirstActionId = 16;   // Actions.LibretroIdFor("arcade","arc1") = 16

        /// <summary>方向 / 开始 / 投币 / Select 的 RetroPad 位：不算动作键。</summary>
        private static bool IsNonActionId(int id)
        {
            return id == 2 || id == 3 || id == 4 || id == 5 || id == 6 || id == 7;
        }

        /// <summary>取出某个玩家实际可用的动作键（保持核心报告的顺序）。</summary>
        public static List<InputDescriptor> CollectButtons(IList<InputDescriptor> all, int port)
        {
            List<InputDescriptor> list = new List<InputDescriptor>();
            if (all == null) return list;
            for (int i = 0; i < all.Count; i++)
            {
                InputDescriptor d = all[i];
                if (d == null) continue;
                if (d.Port != port) continue;
                if (d.Device != 1) continue;          // RETRO_DEVICE_JOYPAD
                if (IsNonActionId(d.Id)) continue;
                if (d.Id < 0 || d.Id > 15) continue;
                list.Add(d);
            }
            return list;
        }

        /// <summary>第 k 个动作键（1 起）在面板上的槽位（0..7）。</summary>
        public static int SlotFor(int k, int buttonCount)
        {
            if (k < 1) return -1;
            if (buttonCount <= 0) return -1;
            if (buttonCount <= 4) return k - 1;
            int cols = (buttonCount + 1) / 2;
            if (cols > 4) cols = 4;
            int row = (k - 1) / cols;
            int col = (k - 1) % cols;
            int slot = row * 4 + col;
            return slot < PanelCount ? slot : -1;
        }

        /// <summary>把描述符顺序整理成“游戏第 1..N 个键”的顺序（名字能认出来就按名字，否则按报告顺序）。</summary>
        public static List<InputDescriptor> OrderByButtonNumber(IList<InputDescriptor> buttons)
        {
            if (buttons == null || buttons.Count == 0) return new List<InputDescriptor>();
            InputDescriptor[] byNumber = new InputDescriptor[buttons.Count];
            int matched = 0;
            for (int i = 0; i < buttons.Count; i++)
            {
                int n = ButtonNumber(buttons[i].Description);
                if (n >= 1 && n <= buttons.Count && byNumber[n - 1] == null)
                {
                    byNumber[n - 1] = buttons[i];
                    matched++;
                }
            }
            if (matched == buttons.Count)
            {
                return new List<InputDescriptor>(byNumber);
            }
            return new List<InputDescriptor>(buttons);
        }

        /// <summary>从核心给的描述里认出按键号（1 起）；认不出返回 0。</summary>
        public static int ButtonNumber(string description)
        {
            string s = Normalize(description);
            if (s.Length == 0) return 0;

            /* 格斗 6 键（CPS2 等）：拳上排 1/2/3，脚下排 4/5/6。 */
            if (s.Contains("weak punch")) return 1;
            if (s.Contains("medium punch")) return 2;
            if (s.Contains("strong punch")) return 3;
            if (s.Contains("weak kick")) return 4;
            if (s.Contains("medium kick")) return 5;
            if (s.Contains("strong kick")) return 6;
            if (s.Contains("jab punch")) return 1;
            if (s.Contains("strong punch")) return 3;

            /* NeoGeo：Button A/B/C/D。 */
            if (s.Contains("button a")) return 1;
            if (s.Contains("button b")) return 2;
            if (s.Contains("button c")) return 3;
            if (s.Contains("button d")) return 4;

            /* 通用：Button N / Fire N / Buttons N。 */
            int n = NumberAfter(s, "button ");
            if (n > 0) return n;
            n = NumberAfter(s, "fire ");
            if (n > 0) return n;
            return 0;
        }

        private static int NumberAfter(string s, string token)
        {
            int at = s.IndexOf(token, StringComparison.Ordinal);
            if (at < 0) return 0;
            int i = at + token.Length;
            int val = 0, digits = 0;
            while (i < s.Length && s[i] >= '0' && s[i] <= '9')
            {
                val = val * 10 + (s[i] - '0');
                i++;
                digits++;
                if (digits > 2) break;
            }
            return digits == 0 ? 0 : val;
        }

        private static string Normalize(string description)
        {
            string s = (description ?? "").ToLowerInvariant().Trim();
            /* 去掉 "p1 " / "p2 " 前缀。 */
            if (s.Length > 3 && s[0] == 'p' && s[1] >= '1' && s[1] <= '4' && s[2] == ' ')
            {
                s = s.Substring(3).Trim();
            }
            return s;
        }

        /// <summary>
        /// 生成 1~8 号面板键对应的 RetroPad 按钮位；-1 = 这个槽位本游戏不用。
        /// </summary>
        public static int[] BuildPanel(IList<InputDescriptor> buttons)
        {
            int[] panel = new int[PanelCount];
            for (int i = 0; i < panel.Length; i++) panel[i] = -1;
            if (buttons == null || buttons.Count == 0) return panel;

            List<InputDescriptor> ordered = OrderByButtonNumber(buttons);
            int n = ordered.Count;
            for (int k = 1; k <= n; k++)
            {
                int slot = SlotFor(k, n);
                if (slot < 0) continue;
                panel[slot] = ordered[k - 1].Id;
            }
            return panel;
        }

        /// <summary>核心没报告按键时的兜底：按 FBNeo 通用顺序。</summary>
        public static int[] DefaultPanel()
        {
            return new int[] { 0, 8, 1, 9, 11, 10, 13, 12 };
        }

        /// <summary>一个游戏动作键：名字（核心报的 P1/P2 输入名）+ FBNeo 实际读取的 RetroPad 按钮位。</summary>
        internal sealed class CoreButton
        {
            public string Name;
            public int Id;
        }

        /* FBNeo 的通用顺序（非街霸布局）：fire1..10 = B A Y X R L R2 L2 R3 L3。
           来源：libretro/FBNeo src/burner/libretro/retro_input.cpp 的 FIRE01..FIRE10 宏
           （classic RetroPad 设备，第 3/4 列的上下排分别是 R/L 与 R2/L2）。 */
        private static readonly int[] GenericFireIds = { 0, 8, 1, 9, 11, 10, 13, 12, 14, 15 };

        /* 街霸布局：1/2/3 上排 = Y X R，4/5/6 下排 = B A R2。 */
        private static readonly int[] StreetFighterIds = { 1, 9, 11, 0, 8, 13 };

        private static readonly string[] NonButtonNames =
        {
            "coin", "start", "select", "up", "down", "left", "right",
            "service", "test", "reset", "tilt", "pause", "volume", "key", "mah"
        };

        /// <summary>
        /// 从 FBNeo 载入时的调试日志里取出某个玩家的动作键（按 nSwitchCode 顺序）。
        /// 这一版 FBNeo 不再发 SET_INPUT_DESCRIPTORS（实测只发 SET_CONTROLLER_INFO），
        /// 但它在载入时会把每个输入打一行：`nSwitchCode 0x06 : P1 Weak Punch`。
        /// 这行就是“这个游戏到底有几个键、每个键叫什么”的真值。
        /// </summary>
        public static List<CoreButton> ButtonsFromLog(string[] log, int port)
        {
            List<CoreButton> list = new List<CoreButton>();
            if (log == null) return list;
            string prefix = "P" + port + " ";
            for (int i = 0; i < log.Length; i++)
            {
                string line = log[i] ?? "";
                int at = line.IndexOf("nSwitchCode", StringComparison.OrdinalIgnoreCase);
                if (at < 0) continue;
                int colon = line.IndexOf(':', at);
                if (colon < 0) continue;
                string name = line.Substring(colon + 1).Trim();
                if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                name = name.Substring(prefix.Length).Trim();
                if (name.Length == 0) continue;
                if (IsNonButton(name)) continue;
                list.Add(new CoreButton { Name = name, Id = 0 });
            }
            return list;
        }

        private static bool IsNonButton(string name)
        {
            string s = name.ToLowerInvariant();
            if (s.StartsWith("buttons ", StringComparison.Ordinal)) return true;  // 宏
            for (int i = 0; i < NonButtonNames.Length; i++)
            {
                /* "Coin 1" / "Start 1" 这类带编号的也不是动作键（Targ 实测：P1 Coin 1）。 */
                if (s == NonButtonNames[i]) return true;
                if (s.StartsWith(NonButtonNames[i] + " ", StringComparison.Ordinal)) return true;
            }
            /* "Up 2" / "Right Stick Up" 这类双摇杆方向也排除。 */
            if (s.StartsWith("up ", StringComparison.Ordinal) ||
                s.StartsWith("down ", StringComparison.Ordinal) ||
                s.StartsWith("left ", StringComparison.Ordinal) ||
                s.StartsWith("right ", StringComparison.Ordinal))
            {
                return true;
            }
            /* 轨迹球/转盘/模拟摇杆被核心映射成 JOYPAD 位时的名字（Robot Bowl 实测：
               "Left/Right (Right Stick)" 被当成动作键，把 Button 1/2 挤到 3/4 号槽）。 */
            if (s.Contains("stick") || s.Contains("left/right") || s.Contains("up/down") ||
                s.Contains("paddle") || s.Contains("trackball") || s.Contains("spinner") ||
                s.Contains("dial") || s.Contains("wheel") || s.Contains("analog") ||
                s.Contains("pedal"))
            {
                return true;
            }
            return false;
        }

        /// <summary>日志里有没有这个玩家的任何输入行（用来区分“没有动作键”和“日志没打出来”）。</summary>
        public static bool PortMentioned(string[] log, int port)
        {
            if (log == null) return false;
            string prefix = "P" + port + " ";
            for (int i = 0; i < log.Length; i++)
            {
                string line = log[i] ?? "";
                int at = line.IndexOf("nSwitchCode", StringComparison.OrdinalIgnoreCase);
                if (at < 0) continue;
                int colon = line.IndexOf(':', at);
                if (colon < 0) continue;
                if (line.Substring(colon + 1).Trim().StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>六个键是否就是街霸的 弱/中/强拳 + 弱/中/强脚。</summary>
        public static bool IsStreetFighterLayout(IList<CoreButton> buttons)
        {
            if (buttons == null || buttons.Count != 6) return false;
            bool[] seen = new bool[7];
            for (int i = 0; i < buttons.Count; i++)
            {
                int n = ButtonNumber(buttons[i].Name);
                if (n >= 1 && n <= 6) seen[n] = true;
            }
            for (int i = 1; i <= 6; i++) if (!seen[i]) return false;
            return true;
        }

        /// <summary>把日志里的按键表翻成 1~8 号面板：槽位 → RetroPad 按钮位（-1 = 不用）。</summary>
        public static int[] BuildPanelFromLog(string[] log, int port, out List<CoreButton> buttons)
        {
            buttons = ButtonsFromLog(log, port);
            return BuildPanel(buttons);
        }

        /// <summary>按“核心报的按键表”生成面板（与 BuildPanel(IList&lt;InputDescriptor&gt;) 同规则）。</summary>
        public static int[] BuildPanel(IList<CoreButton> buttons)
        {
            int[] panel = new int[PanelCount];
            for (int i = 0; i < panel.Length; i++) panel[i] = -1;
            if (buttons == null || buttons.Count == 0) return panel;

            int n = buttons.Count;
            bool sf = IsStreetFighterLayout(buttons);
            CoreButton[] ordered = new CoreButton[n];
            if (sf)
            {
                for (int i = 0; i < n; i++)
                {
                    int num = ButtonNumber(buttons[i].Name);
                    if (num >= 1 && num <= n) ordered[num - 1] = buttons[i];
                }
            }
            else
            {
                for (int i = 0; i < n; i++) ordered[i] = buttons[i];
            }

            for (int k = 1; k <= n; k++)
            {
                CoreButton b = ordered[k - 1];
                if (b == null) continue;
                int id = sf ? StreetFighterIds[k - 1]
                    : GenericFireIds[Math.Min(k - 1, GenericFireIds.Length - 1)];
                int slot = SlotFor(k, n);
                if (slot < 0) continue;
                panel[slot] = id;
            }
            return panel;
        }

        public static string DescribeButtons(IList<CoreButton> buttons)
        {
            if (buttons == null || buttons.Count == 0) return "(无按键)";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < buttons.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(buttons[i].Name);
            }
            return sb.ToString();
        }

        /// <summary>从核心日志里取 romset 全名（FBNeo：`[FBNeo] Romset description: ...`）。</summary>
        public static string RomsetDescription(string[] log)
        {
            if (log == null) return "";
            for (int i = 0; i < log.Length; i++)
            {
                string line = log[i] ?? "";
                int at = line.IndexOf("Romset description:", StringComparison.OrdinalIgnoreCase);
                if (at < 0) continue;
                string s = line.Substring(at + "Romset description:".Length).Trim();
                if (s.Length > 0) return s;
            }
            return "";
        }

        /// <summary>调试/证据用的一行描述。</summary>
        public static string Describe(IList<InputDescriptor> buttons)
        {
            if (buttons == null || buttons.Count == 0) return "(无按键描述)";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < buttons.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(buttons[i].Description).Append("=id").Append(buttons[i].Id);
            }
            return sb.ToString();
        }

        public static string DescribePanel(int[] panel)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < panel.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(i + 1).Append(':').Append(panel[i] < 0 ? "-" : panel[i].ToString());
            }
            return sb.ToString();
        }
    }
}
