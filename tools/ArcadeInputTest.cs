using System;
using System.Collections.Generic;

namespace RetroTool
{
    /// <summary>
    /// 街机面板映射回归（2026-12-13）：
    /// 1) 按键数 → 面板槽位：3 键=1/2/3，4 键=1/2/3/4，6 键=1/2/3/5/6/7，8 键=1~8；
    /// 2) 核心描述里的名字能认出按键号时按名字排（Weak/Medium/Strong Punch/Kick、Button A~D、Button N/Fire N）；
    /// 3) 方向/开始/投币（RetroPad 2~7）不算动作键；
    /// 4) 核心没报按键时退回 FBNeo 通用顺序 B A Y X R L R2 L2。
    /// </summary>
    internal static class ArcadeInputTest
    {
        private static int _checks;
        private static int _fails;

        private static void Check(bool ok, string name)
        {
            _checks++;
            if (ok) Console.WriteLine("[ok]   " + name);
            else { _fails++; Console.WriteLine("[FAIL] " + name); }
        }

        private static InputDescriptor D(int port, int id, string desc, int device = 1)
        {
            return new InputDescriptor { Port = port, Device = device, Index = 0, Id = id, Description = desc };
        }

        private static string Panel(int[] p)
        {
            return ArcadeInputMap.DescribePanel(p);
        }

        [STAThread]
        private static void Main()
        {
            /* ---- 槽位规则（用户 2026-12-13 指定的真机双排） ---- */
            Check(ArcadeInputMap.SlotFor(1, 3) == 0 && ArcadeInputMap.SlotFor(2, 3) == 1 && ArcadeInputMap.SlotFor(3, 3) == 2,
                "3 键 → 面板 1/2/3");
            Check(ArcadeInputMap.SlotFor(1, 4) == 0 && ArcadeInputMap.SlotFor(4, 4) == 3,
                "4 键 → 面板 1/2/3/4");
            Check(ArcadeInputMap.SlotFor(1, 6) == 0 && ArcadeInputMap.SlotFor(3, 6) == 2 &&
                ArcadeInputMap.SlotFor(4, 6) == 4 && ArcadeInputMap.SlotFor(6, 6) == 6,
                "6 键 → 面板 1/2/3 + 5/6/7（4、8 空）");
            Check(ArcadeInputMap.SlotFor(7, 8) == 6 && ArcadeInputMap.SlotFor(8, 8) == 7,
                "8 键 → 面板 1~8");

            /* ---- 3 键（CPS1） ---- */
            List<InputDescriptor> cps1 = new List<InputDescriptor>
            {
                D(0, 4, "P1 Up"), D(0, 5, "P1 Down"), D(0, 6, "P1 Left"), D(0, 7, "P1 Right"),
                D(0, 2, "P1 Coin"), D(0, 3, "P1 Start"),
                D(0, 0, "P1 Button 1"), D(0, 8, "P1 Button 2"), D(0, 1, "P1 Button 3"),
            };
            List<InputDescriptor> b3 = ArcadeInputMap.CollectButtons(cps1, 0);
            Check(b3.Count == 3, "3 键游戏只收集到 3 个动作键（实际 " + b3.Count + "）");
            Check(Panel(ArcadeInputMap.BuildPanel(b3)) == "1:0 2:8 3:1 4:- 5:- 6:- 7:- 8:-",
                "CPS1 三键映射（实际 " + Panel(ArcadeInputMap.BuildPanel(b3)) + "）");

            /* ---- 6 键（CPS2 街霸布局，描述顺序故意打乱） ---- */
            List<InputDescriptor> cps2 = new List<InputDescriptor>
            {
                D(0, 11, "P1 Strong Punch"),
                D(0, 0, "P1 Weak Kick"),
                D(0, 9, "P1 Medium Punch"),
                D(0, 13, "P1 Strong Kick"),
                D(0, 1, "P1 Weak Punch"),
                D(0, 8, "P1 Medium Kick"),
            };
            List<InputDescriptor> b6 = ArcadeInputMap.CollectButtons(cps2, 0);
            int[] p6 = ArcadeInputMap.BuildPanel(b6);
            Check(Panel(p6) == "1:1 2:9 3:11 4:- 5:0 6:8 7:13 8:-",
                "CPS2 六键按“拳上排/脚下排”落位（实际 " + Panel(p6) + "）");

            /* ---- 4 键（NeoGeo A/B/C/D） ---- */
            List<InputDescriptor> neo = new List<InputDescriptor>
            {
                D(0, 3, "P1 Start"), D(0, 2, "P1 Select"),
                D(0, 0, "P1 Button A"), D(0, 8, "P1 Button B"),
                D(0, 1, "P1 Button C"), D(0, 9, "P1 Button D"),
            };
            int[] p4 = ArcadeInputMap.BuildPanel(ArcadeInputMap.CollectButtons(neo, 0));
            Check(Panel(p4) == "1:0 2:8 3:1 4:9 5:- 6:- 7:- 8:-",
                "NeoGeo 四键 = 面板 1~4（实际 " + Panel(p4) + "）");

            /* ---- 8 键（通用 Button 1..8） ---- */
            List<InputDescriptor> b8 = new List<InputDescriptor>();
            int[] fireIds = { 0, 8, 1, 9, 10, 11, 12, 13 };
            for (int i = 1; i <= 8; i++) b8.Add(D(0, fireIds[i - 1], "P1 Button " + i));
            int[] p8 = ArcadeInputMap.BuildPanel(ArcadeInputMap.CollectButtons(b8, 0));
            Check(p8[0] == 0 && p8[7] == 13, "8 键游戏 1~8 号槽位全部有值（" + Panel(p8) + "）");

            /* ---- 方向/开始/投币/模拟轴不算动作键 ---- */
            List<InputDescriptor> mixed = new List<InputDescriptor>
            {
                D(0, 4, "P1 Up"), D(0, 5, "P1 Down"), D(0, 6, "P1 Left"), D(0, 7, "P1 Right"),
                D(0, 2, "P1 Coin"), D(0, 3, "P1 Start"),
                D(0, 0, "P1 Fire 1"), D(0, 8, "P1 Fire 2"),
                D(0, 0, "P1 Paddle", 5),
                D(1, 0, "P2 Fire 1"), D(1, 8, "P2 Fire 2"),
            };
            Check(ArcadeInputMap.CollectButtons(mixed, 0).Count == 2, "P1 只算 2 个动作键（方向/投币/开始/模拟轴都排除）");
            Check(ArcadeInputMap.CollectButtons(mixed, 1).Count == 2, "P2 独立一套动作键");

            /* ---- 名字认不出时按核心报告顺序 ---- */
            List<InputDescriptor> odd = new List<InputDescriptor>
            {
                D(0, 0, "P1 Punch"), D(0, 8, "P1 Kick"), D(0, 1, "P1 Special"),
            };
            int[] po = ArcadeInputMap.BuildPanel(odd);
            Check(po[0] == 0 && po[1] == 8 && po[2] == 1, "名字认不出时按报告顺序落到 1/2/3（" + Panel(po) + "）");

            /* ---- 核心没报按键的兜底 ---- */
            int[] def = ArcadeInputMap.DefaultPanel();
            Check(Panel(def) == "1:0 2:8 3:1 4:9 5:11 6:10 7:13 8:12",
                "兜底面板 = FBNeo 通用顺序 B A Y X R L R2 L2（" + Panel(def) + "）");

            /* ---- FBNeo 真实日志（sf2ce 实测原文）：这一版核心只发 SET_CONTROLLER_INFO，
                    按键表在 `nSwitchCode 0x.. : P1 <名字>` 调试行里。 ---- */
            string[] sf2ce =
            {
                "[FBNeo] Romset description: Street Fighter II': Champion Edition (World 920513)",
                "[FBNeo] nSwitchCode 0x00 : P1 Coin",
                "[FBNeo] nSwitchCode 0x01 : P1 Start",
                "[FBNeo] nSwitchCode 0x02 : P1 Up",
                "[FBNeo] nSwitchCode 0x03 : P1 Down",
                "[FBNeo] nSwitchCode 0x04 : P1 Left",
                "[FBNeo] nSwitchCode 0x05 : P1 Right",
                "[FBNeo] nSwitchCode 0x06 : P1 Weak Punch",
                "[FBNeo] nSwitchCode 0x07 : P1 Medium Punch",
                "[FBNeo] nSwitchCode 0x08 : P1 Strong Punch",
                "[FBNeo] nSwitchCode 0x09 : P1 Weak Kick",
                "[FBNeo] nSwitchCode 0x0A : P1 Medium Kick",
                "[FBNeo] nSwitchCode 0x0B : P1 Strong Kick",
                "[FBNeo] nSwitchCode 0x0C : P2 Start",
                "[FBNeo] nSwitchCode 0x18 : P1 Buttons 3x Punch",
                "[FBNeo] nSwitchCode 0x19 : P1 Buttons 3x Kick",
            };
            List<ArcadeInputMap.CoreButton> sf1;
            int[] psf = ArcadeInputMap.BuildPanelFromLog(sf2ce, 1, out sf1);
            Check(sf1.Count == 6, "sf2ce 日志解析出 6 个动作键（实际 " + sf1.Count + "：" + ArcadeInputMap.DescribeButtons(sf1) + "）");
            Check(Panel(psf) == "1:1 2:9 3:11 4:- 5:0 6:8 7:13 8:-",
                "sf2ce 面板 = 上排 1/2/3 + 下排 5/6/7（" + Panel(psf) + "）");
            Check(ArcadeInputMap.IsStreetFighterLayout(sf1), "识别为街霸布局（拳上排 / 脚下排）");
            Check(ArcadeInputMap.RomsetDescription(sf2ce) == "Street Fighter II': Champion Edition (World 920513)",
                "从日志取到 romset 全名（标题栏显示用）");

            string[] cps1Log =
            {
                "[FBNeo] nSwitchCode 0x00 : P1 Coin",
                "[FBNeo] nSwitchCode 0x01 : P1 Start",
                "[FBNeo] nSwitchCode 0x02 : P1 Up",
                "[FBNeo] nSwitchCode 0x03 : P1 Down",
                "[FBNeo] nSwitchCode 0x04 : P1 Left",
                "[FBNeo] nSwitchCode 0x05 : P1 Right",
                "[FBNeo] nSwitchCode 0x06 : P1 Button 1",
                "[FBNeo] nSwitchCode 0x07 : P1 Button 2",
                "[FBNeo] nSwitchCode 0x08 : P1 Button 3",
            };
            List<ArcadeInputMap.CoreButton> c1;
            int[] pc1 = ArcadeInputMap.BuildPanelFromLog(cps1Log, 1, out c1);
            Check(Panel(pc1) == "1:0 2:8 3:1 4:- 5:- 6:- 7:- 8:-", "CPS1 三键 = 面板 1/2/3（" + Panel(pc1) + "）");

            string[] neoLog =
            {
                "[FBNeo] nSwitchCode 0x00 : P1 Start",
                "[FBNeo] nSwitchCode 0x01 : P1 Select",
                "[FBNeo] nSwitchCode 0x02 : P1 Up",
                "[FBNeo] nSwitchCode 0x03 : P1 Down",
                "[FBNeo] nSwitchCode 0x04 : P1 Left",
                "[FBNeo] nSwitchCode 0x05 : P1 Right",
                "[FBNeo] nSwitchCode 0x06 : P1 Button A",
                "[FBNeo] nSwitchCode 0x07 : P1 Button B",
                "[FBNeo] nSwitchCode 0x08 : P1 Button C",
                "[FBNeo] nSwitchCode 0x09 : P1 Button D",
            };
            List<ArcadeInputMap.CoreButton> nb;
            int[] pn = ArcadeInputMap.BuildPanelFromLog(neoLog, 1, out nb);
            Check(Panel(pn) == "1:0 2:8 3:1 4:9 5:- 6:- 7:- 8:-", "NeoGeo A/B/C/D = 面板 1~4（" + Panel(pn) + "）");
            Check(ArcadeInputMap.ButtonsFromLog(neoLog, 2).Count == 0, "P2 没有按键时不会串到 P1 的表");

            /* Targ 实测坑：输入名带编号（"P1 Coin 1"），不能把投币当成动作键。 */
            string[] targLog =
            {
                "[FBNeo] nSwitchCode 0x00 : P1 Coin 1",
                "[FBNeo] nSwitchCode 0x01 : P1 Button 1",
                "[FBNeo] nSwitchCode 0x02 : P2 Coin 2",
            };
            List<ArcadeInputMap.CoreButton> tb;
            int[] pt = ArcadeInputMap.BuildPanelFromLog(targLog, 1, out tb);
            Check(tb.Count == 1 && tb[0].Name == "Button 1", "Targ：Coin 1 不算动作键（实际 " + ArcadeInputMap.DescribeButtons(tb) + "）");
            Check(Panel(pt) == "1:0 2:- 3:- 4:- 5:- 6:- 7:- 8:-", "Targ：只有 1 个动作键 → 面板 1（" + Panel(pt) + "）");
            Check(ArcadeInputMap.PortMentioned(targLog, 1) && ArcadeInputMap.PortMentioned(targLog, 2),
                "Targ：P1/P2 都在日志里出现");
            Check(ArcadeInputMap.ButtonsFromLog(targLog, 2).Count == 0,
                "Targ：P2 只有投币 → 没有动作键（不会被兜底成 8 键）");
            Check(!ArcadeInputMap.PortMentioned(targLog, 3), "没出现的玩家 = 日志缺失（可兜底）");

            /* Robot Bowl 实测坑：轨迹球被核心映射成 JOYPAD 位，名字是 "Left/Right (Right Stick)"。 */
            string[] robotLog =
            {
                "[FBNeo] nSwitchCode 0x00 : P1 Left/Right (Right Stick)",
                "[FBNeo] nSwitchCode 0x01 : P1 Left/Right (Right Stick)",
                "[FBNeo] nSwitchCode 0x02 : P1 Button 1",
                "[FBNeo] nSwitchCode 0x03 : P1 Button 2",
            };
            List<ArcadeInputMap.CoreButton> rb;
            int[] pr = ArcadeInputMap.BuildPanelFromLog(robotLog, 1, out rb);
            Check(rb.Count == 2, "Robot Bowl：轨迹球/摇杆名不算动作键（实际 " + ArcadeInputMap.DescribeButtons(rb) + "）");
            Check(Panel(pr) == "1:0 2:8 3:- 4:- 5:- 6:- 7:- 8:-", "Robot Bowl：2 键落在面板 1/2（" + Panel(pr) + "）");

            Console.WriteLine("checks=" + _checks + " fails=" + _fails);
            Environment.ExitCode = _fails == 0 ? 0 : 1;
        }
    }
}
