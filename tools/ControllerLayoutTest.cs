using System;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 真机手柄布局回归（2026-12-06）：
    /// 1) 每个机种按键设置里出现的动作，必须和真机手柄一致（多一个/少一个都红）；
    /// 2) 动作 → libretro 按钮位必须正确（NES A/B、NeoGeo C/D、MSX/X68000 Trigger 1/2 等）；
    /// 3) 默认键里不该出现的键必须是 None（PSV 没有 L2/R2/L3/R3）。
    /// </summary>
    internal static class ControllerLayoutTest
    {
        private static int _checks;
        private static int _fails;

        private static void Check(bool ok, string name)
        {
            _checks++;
            if (ok) Console.WriteLine("[ok]   " + name);
            else { _fails++; Console.WriteLine("[FAIL] " + name); }
        }

        private static void Set(string platform, string[] expected, string note)
        {
            Set(platform, 1, expected, note);
        }

        private static void Set(string platform, int player, string[] expected, string note)
        {
            string[] actual = Actions.GameActionsFor(platform, player);
            bool ok = actual.Length == expected.Length;
            if (ok)
            {
                for (int i = 0; i < expected.Length; i++)
                {
                    if (Array.IndexOf(actual, expected[i]) < 0) { ok = false; break; }
                }
            }
            Check(ok, platform + (player == 2 ? " 2P" : "") + " 键位 = " + note + "（实际 " + actual.Length + " 项：" + string.Join(",", actual) + "）");
        }

        private static void Id(string platform, string action, int expected, string note)
        {
            int actual = Actions.LibretroIdFor(platform, action);
            Check(actual == expected, platform + "." + action + " → libretro " + expected + "（" + note + "，实际 " + actual + "）");
        }

        [STAThread]
        private static void Main()
        {
            string[] U = { Actions.Up, Actions.Down, Actions.Left, Actions.Right };
            string S = Actions.Start;
            string Se = Actions.Select;

            Set("nes", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B, S, Se },
                "1P 十字 + A/B + Start/Select");
            Set("nes", 2, new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B },
                "Famicom 2P 十字 + A/B（无 Start/Select）");
            Check(Actions.LibretroIdFor("nes", Actions.A) == 0, "NES A = RetroPad 0（不是 Turbo A）");
            Check(Actions.LibretroIdFor("nes", Actions.B) == 1, "NES B = RetroPad 1");
            Check(Actions.LibretroIdFor("nes", Actions.Start) == 3, "NES Start = RetroPad 3");
            Check(Actions.LibretroIdFor("nes", Actions.Select) == 2, "NES Select = RetroPad 2");

            Set("snes", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B, Actions.X, Actions.Y, Actions.L, Actions.R, S, Se },
                "ABXY + L/R + Start/Select");

            Set("md", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B, Actions.C, Actions.MdX, Actions.MdY, Actions.MdZ, Actions.MdMode, S },
                "6 键 A/B/C/X/Y/Z/Mode + Start（无 Select）");
            Id("md", Actions.A, 1, "MD A = RetroPad Y");
            Id("md", Actions.B, 0, "MD B = RetroPad B");
            Id("md", Actions.C, 8, "MD C = RetroPad A");
            Id("md", Actions.MdMode, 2, "MD Mode = RetroPad Select");
            Check(Actions.LabelFor("md", Actions.MdX) == "X" && Actions.LabelFor("md", Actions.MdY) == "Y" &&
                Actions.LabelFor("md", Actions.MdZ) == "Z" && Actions.LabelFor("md", Actions.MdMode) == "MODE",
                "MD 六键显示 X/Y/Z/MODE（真机丝印）");

            Set("pce", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right,
                    Actions.A, Actions.B, Actions.Y, Actions.X, Actions.L, Actions.R, S, Se },
                "6 键 I~VI + Run/Select（Avenue Pad 6）");
            Id("pce", Actions.A, 8, "PCE I = RetroPad A");
            Id("pce", Actions.B, 0, "PCE II = RetroPad B");
            Id("pce", Actions.Y, 1, "PCE III = RetroPad Y");
            Id("pce", Actions.X, 9, "PCE IV = RetroPad X");
            Id("pce", Actions.L, 10, "PCE V = RetroPad L");
            Id("pce", Actions.R, 11, "PCE VI = RetroPad R");
            Id("pce", S, 3, "PCE Run = RetroPad Start");
            Id("pce", Se, 2, "PCE Select = RetroPad Select");

            Set("ss", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B, Actions.C, Actions.X, Actions.Y, Actions.MdZ, Actions.L, Actions.R, S },
                "标准手柄 A/B/C + X/Y/Z + L/R + Start（无 Select/Mode）");
            Id("ss", Actions.A, 0, "SS A = RetroPad B");
            Id("ss", Actions.B, 8, "SS B = RetroPad A");
            Id("ss", Actions.C, 11, "SS C = RetroPad R");
            Id("ss", Actions.MdZ, 10, "SS Z = RetroPad L");

            Set("n64", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B, Actions.MdZ, Actions.L, Actions.R, S,
                Actions.StickUp, Actions.StickDown, Actions.StickLeft, Actions.StickRight,
                Actions.Stick2Up, Actions.Stick2Down, Actions.Stick2Left, Actions.Stick2Right },
                "A/B + Z + L/R + Start + 主摇杆/C 右摇杆（无 Select）");
            Id("n64", Actions.MdZ, 12, "N64 Z = RetroPad L2");
            Id("n64", Actions.L, 10, "N64 L = RetroPad L1");
            Id("n64", Actions.R, 11, "N64 R = RetroPad R1");

            Set("gc", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B, Actions.X, Actions.Y, Actions.MdZ, Actions.L, Actions.R, Actions.L3, Actions.R3, S,
                Actions.StickUp, Actions.StickDown, Actions.StickLeft, Actions.StickRight,
                Actions.Stick2Up, Actions.Stick2Down, Actions.Stick2Left, Actions.Stick2Right },
                "ABXY + Z + L/R 模拟扳机 + Start + 双摇杆/半按（无 Select）");
            Id("gc", Actions.A, 8, "GC A = RetroPad A");
            Id("gc", Actions.B, 0, "GC B = RetroPad B");
            Id("gc", Actions.MdZ, 11, "GC Z = RetroPad R1");
            Id("gc", Actions.L, 12, "GC L = RetroPad L2");
            Id("gc", Actions.R, 13, "GC R = RetroPad R2");
            Id("gc", Actions.L3, 14, "GC L 半按 = RetroPad L3");

            string[] fullPs = { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.X, Actions.A, Actions.B, Actions.Y,
                Actions.L, Actions.R, Actions.L2, Actions.R2, Actions.L3, Actions.R3, S, Se,
                Actions.StickUp, Actions.StickDown, Actions.StickLeft, Actions.StickRight,
                Actions.Stick2Up, Actions.Stick2Down, Actions.Stick2Left, Actions.Stick2Right };
            Set("ps", fullPs, "DualShock 全键 + 双摇杆");
            Set("ps2", fullPs, "DualShock 2 同 PS1");
            Set("ps3", fullPs, "DualShock 3 同 DS2");
            Id("ps", Actions.A, 8, "PS ○ = RetroPad A");
            Id("ps", Actions.B, 0, "PS × = RetroPad B");
            Id("ps", Actions.X, 9, "PS △ = RetroPad X");
            Id("ps", Actions.Y, 1, "PS □ = RetroPad Y");
            Id("ps3", Actions.L2, 12, "PS3 L2 = RetroPad L2");
            Id("ps3", Actions.R3, 15, "PS3 R3 = RetroPad R3");

            Set("psv", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.X, Actions.A, Actions.B, Actions.Y,
                Actions.L, Actions.R, S, Se,
                Actions.StickUp, Actions.StickDown, Actions.StickLeft, Actions.StickRight,
                Actions.Stick2Up, Actions.Stick2Down, Actions.Stick2Left, Actions.Stick2Right },
                "△○×□ + L/R + 双摇杆 + Start/Select（无 L2/R2/L3/R3）");
            Check(Array.IndexOf(Actions.GameActionsFor("psv"), Actions.L2) < 0, "PSV 没有 L2");
            Check(Array.IndexOf(Actions.GameActionsFor("psv"), Actions.R2) < 0, "PSV 没有 R2");
            Check(Array.IndexOf(Actions.GameActionsFor("psv"), Actions.L3) < 0, "PSV 摇杆不可按下，没有 L3");
            Check(Array.IndexOf(Actions.GameActionsFor("psv"), Actions.R3) < 0, "PSV 摇杆不可按下，没有 R3");
            Check(!Actions.LabelFor("psv", Actions.L).Contains("L2") && Actions.LabelFor("psv", Actions.L) == "L", "PSV L 键显示为 L");
            KeyBindingConfig psv = KeyBindingConfig.CreateDefaultFor("psv");
            Check(psv.Get(Actions.L) == Keys.A && psv.Get(Actions.R) == Keys.S, "PSV 默认 L=A / R=S");
            Check(psv.Get(Actions.L2) == Keys.None && psv.Get(Actions.R2) == Keys.None, "PSV 默认 L2/R2 = None");
            Check(psv.LibretroIdFor(Keys.Q, "psv") < 0, "PSV 按 Q（旧 L2 键）不再发送任何按钮");
            Check(psv.LibretroIdFor(Keys.A, "psv") == 10, "PSV 按 A 发送 L1");

            Set("xbox", fullPs, "初代 Xbox：White/Black + LT/RT + L3/R3 + 双摇杆");
            Id("xbox", Actions.L, 10, "Xbox White = RetroPad L1");
            Id("xbox", Actions.R, 11, "Xbox Black = RetroPad R1");
            Id("xbox", Actions.L2, 12, "Xbox LT = RetroPad L2");
            Id("xbox", Actions.Select, 2, "Xbox Back = RetroPad Select");

            Set("x360", fullPs, "Xbox 360：LB/RB + LT/RT + L3/R3 + Back（无 White/Black）");
            Id("x360", Actions.L, 10, "X360 LB = RetroPad L1");
            Id("x360", Actions.R, 11, "X360 RB = RetroPad R1");
            Id("x360", Actions.L2, 12, "X360 LT = RetroPad L2");
            Check(Actions.LabelFor("x360", Actions.L) == "LB", "X360 L 显示为 LB（不是 White）");
            Check(Actions.LabelFor("x360", Actions.R) == "RB", "X360 R 显示为 RB（不是 Black）");

            Set("neogeo", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B, Actions.X, Actions.Y, S, Se },
                "A/B/C/D 四键 + Start/Select");
            Id("neogeo", Actions.A, 0, "NeoGeo A = RetroPad B");
            Id("neogeo", Actions.B, 8, "NeoGeo B = RetroPad A");
            Id("neogeo", Actions.X, 1, "NeoGeo C = RetroPad Y");
            Id("neogeo", Actions.Y, 9, "NeoGeo D = RetroPad X");

            Set("msx", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B },
                "标准摇杆只有 2 个触发键（无 Start/Select）");
            Id("msx", Actions.A, 8, "MSX Trigger 1 = RetroPad A");
            Id("msx", Actions.B, 0, "MSX Trigger 2 = RetroPad B");
            Set("x68000", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B },
                "标准摇杆只有 TRG1/TRG2（无 Start/Select）");
            Id("x68000", Actions.A, 8, "X68000 TRG1 = RetroPad A");
            Id("x68000", Actions.B, 0, "X68000 TRG2 = RetroPad B");

            Set("gg", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B, S },
                "1/2 + START（主机）");
            Id("gg", S, 3, "GG START = RetroPad Start");
            Set("sms", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B, S },
                "1/2 + PAUSE（主机）");
            Id("sms", S, 3, "SMS PAUSE = RetroPad Start");
            Check(Actions.LabelFor("sms", S).Contains("PAUSE"), "SMS Start 标成 PAUSE（主机）");
            Check(Actions.LabelFor("gg", S).Contains("START"), "GG Start 标成 START（主机）");
            Check(Actions.LabelFor("sms", Actions.A).StartsWith("1") && Actions.LabelFor("sms", Actions.B).StartsWith("2"),
                "SMS 按键显示 1/2（真机丝印）");
            Check(Actions.LabelFor("gg", Actions.A).StartsWith("1") && Actions.LabelFor("gg", Actions.B).StartsWith("2"),
                "GG 按键显示 1/2（真机丝印）");

            Set("ngp", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B, S },
                "A/B + OPTION（无 Select）");
            Id("ngp", S, 3, "NGP OPTION = RetroPad Start");
            Check(Array.IndexOf(Actions.GameActionsFor("ngp"), Se) < 0, "NGP 没有 Select");
            Check(Actions.LabelFor("ngp", S).Contains("OPTION"), "NGP Start 标成 OPTION");

            Set("dc", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B, Actions.X, Actions.Y, Actions.L2, Actions.R2, S,
                Actions.StickUp, Actions.StickDown, Actions.StickLeft, Actions.StickRight },
                "A/B/X/Y + L/R 扳机 + Start + 左摇杆（无 Select）");
            Id("dc", Actions.L2, 12, "DC L 扳机 = RetroPad L2");
            Id("dc", Actions.R2, 13, "DC R 扳机 = RetroPad R2");
            Check(Actions.LabelFor("dc", Actions.L2).Contains("L（扳机）"), "DC L2 显示为 L（扳机）");

            Set("wiiu", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.X, Actions.A, Actions.B, Actions.Y,
                Actions.L, Actions.R, Actions.L2, Actions.R2, Actions.L3, Actions.R3, S, Se,
                Actions.StickUp, Actions.StickDown, Actions.StickLeft, Actions.StickRight,
                Actions.Stick2Up, Actions.Stick2Down, Actions.Stick2Left, Actions.Stick2Right },
                "ABXY + L/R + ZL/ZR + L3/R3 + ＋/－");
            Check(Actions.LabelFor("wiiu", Actions.L2) == "ZL", "WiiU L2 显示 ZL");
            Check(Actions.LabelFor("wiiu", Actions.R2) == "ZR", "WiiU R2 显示 ZR");
            Check(Actions.LabelFor("wiiu", Se).Contains("Minus"), "WiiU Select 显示 －（Minus）");
            Id("wiiu", Se, 2, "WiiU － = RetroPad Select");

            Set("gbc", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B, S, Se },
                "十字 + A/B + Start/Select（无 L/R/X/Y）");
            Set("gba", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B, Actions.L, Actions.R, S, Se },
                "十字 + A/B + L/R + Start/Select（无 X/Y）");
            Set("nds", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B, Actions.X, Actions.Y, Actions.L, Actions.R, S, Se },
                "ABXY + L/R + Start/Select");
            Set("3ds", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.X, Actions.A, Actions.B, Actions.Y, Actions.L, Actions.R, Actions.L2, Actions.R2, S, Se,
                Actions.StickUp, Actions.StickDown, Actions.StickLeft, Actions.StickRight,
                Actions.Stick2Up, Actions.Stick2Down, Actions.Stick2Left, Actions.Stick2Right,
                Actions.MotionPitchUp, Actions.MotionPitchDown, Actions.MotionYawLeft, Actions.MotionYawRight,
                Actions.MotionRollLeft, Actions.MotionRollRight, Actions.MotionLock },
                "3DS（New 3DS 默认）：ABXY + L/R + ZL/ZR + Start/Select + 双摇杆 + 6 轴");
            Id("3ds", Actions.L2, 12, "3DS ZL = RetroPad L2");
            Id("3ds", Actions.R2, 13, "3DS ZR = RetroPad R2");
            Check(Actions.LabelFor("3ds", Actions.Stick2Up).Contains("C 摇杆"), "3DS 右摇杆显示 C 摇杆（New 3DS）");
            Set("psp", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.X, Actions.A, Actions.B, Actions.Y, Actions.L, Actions.R, S, Se,
                Actions.StickUp, Actions.StickDown, Actions.StickLeft, Actions.StickRight },
                "△○×□ + L/R + Start/Select + 单滑杆（无 L2/R2/L3/R3/右摇杆）");
            Check(Array.IndexOf(Actions.GameActionsFor("psp"), Actions.L2) < 0, "PSP 没有 L2");
            Check(Array.IndexOf(Actions.GameActionsFor("psp"), Actions.R2) < 0, "PSP 没有 R2");

            Set("ws", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B, S },
                "A/B + START（无 Select；SOUND 不做游戏键）");
            Check(Array.IndexOf(Actions.GameActionsFor("ws"), Se) < 0, "WonderSwan 没有 Select");

            Check(Actions.LabelFor("pce", Actions.A) == "I" && Actions.LabelFor("pce", Actions.B) == "II", "PCE A/B 显示 I/II");
            Check(Actions.LabelFor("pce", Actions.Y) == "III" && Actions.LabelFor("pce", Actions.X) == "IV" &&
                Actions.LabelFor("pce", Actions.L) == "V" && Actions.LabelFor("pce", Actions.R) == "VI",
                "PCE 6 键显示 III/IV/V/VI");
            Check(Actions.LabelFor("pce", S) == "Run", "PCE Start 显示 Run");
            Check(Actions.LabelFor("neogeo", Actions.X) == "C" && Actions.LabelFor("neogeo", Actions.Y) == "D", "NeoGeo X/Y 显示 C/D");

            /* 街机（2026-12-13）：统一摇杆 + 开始 + 投币 + 1~8 号双排键。 */
            Set("arcade", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right,
                Actions.Arc1, Actions.Arc2, Actions.Arc3, Actions.Arc4,
                Actions.Arc5, Actions.Arc6, Actions.Arc7, Actions.Arc8, S, Se },
                "摇杆 + 1~8 号键 + 开始 + 投币");
            Check(Actions.LibretroIdFor("arcade", Actions.Arc1) == 16 &&
                Actions.LibretroIdFor("arcade", Actions.Arc4) == 19 &&
                Actions.LibretroIdFor("arcade", Actions.Arc8) == 23,
                "街机 1~8 号键 = 面板槽位 16..23（载入后按核心按键表翻转）");
            Id("arcade", S, 3, "开始 = RetroPad Start");
            Id("arcade", Se, 2, "投币 = RetroPad Select（FBNeo 的 coin）");
            Check(Actions.LabelFor("arcade", Se).Contains("投币"), "街机 Select 显示“投币（Coin）”");
            Check(Actions.LabelFor("arcade", S).Contains("开始"), "街机 Start 显示“开始（Start）”");
            Check(Actions.LabelFor("arcade", Actions.Arc6).Contains("下排"), "6 号键标注为下排");
            Check(Actions.SupportsTwoPlayers("arcade") && Actions.MaxPlayers("arcade") == 2, "街机原生 1P/2P");
            Check(Array.IndexOf(Actions.GameActionsFor("arcade"), Actions.A) < 0, "街机不再列 A/B/X/Y（统一成 1~8 号键）");

            /* 2026-12-15：3DO / Atari 2600 / N-Gage（真机按键 + 核心输入表）。 */
            Set("3do", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right,
                    Actions.A, Actions.B, Actions.C, Actions.L, Actions.R, S, Se },
                "3DO：A/B/C + L/R 肩键 + P（Start）+ X（Stop）");
            Id("3do", Actions.A, 1, "3DO A = RetroPad Y");
            Id("3do", Actions.B, 0, "3DO B = RetroPad B");
            Id("3do", Actions.C, 8, "3DO C = RetroPad A");
            Id("3do", S, 3, "3DO P（Play/Pause） = RetroPad Start");
            Id("3do", Se, 2, "3DO X（Stop） = RetroPad Select");
            Id("3do", Actions.L, 10, "3DO L = RetroPad L1");
            Id("3do", Actions.R, 11, "3DO R = RetroPad R1");
            Check(Actions.LabelFor("3do", S) == "P（播放/暂停）" && Actions.LabelFor("3do", Se) == "X（Stop）",
                "3DO P/X 用真机标签（不是 Start/Select）");
            Check(Actions.SupportsTwoPlayers("3do") && Actions.MaxPlayers("3do") == 2, "3DO 原生 1P/2P");

            Set("atari2600", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right,
                    Actions.B, S, Se, Actions.L, Actions.R, Actions.L2, Actions.R2, Actions.L3, Actions.R3 },
                "Atari 2600 1P：摇杆方向+开火 + Game Select/Reset + 难度/彩色开关");
            Set("atari2600", 2, new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.B },
                "Atari 2600 2P：只有摇杆方向+开火");
            Id("atari2600", Actions.B, 0, "Atari 开火 = RetroPad B");
            Id("atari2600", S, 2, "Atari Game Select = RetroPad Select");
            Id("atari2600", Se, 3, "Atari Game Reset = RetroPad Start");
            Id("atari2600", Actions.L, 10, "Atari 左难度 A = RetroPad L");
            Id("atari2600", Actions.L2, 12, "Atari 左难度 B = RetroPad L2");
            Id("atari2600", Actions.R, 11, "Atari 右难度 A = RetroPad R");
            Id("atari2600", Actions.R2, 13, "Atari 右难度 B = RetroPad R2");
            Id("atari2600", Actions.L3, 14, "Atari Color = RetroPad L3");
            Id("atari2600", Actions.R3, 15, "Atari Black/White = RetroPad R3");
            Check(Actions.LabelFor("atari2600", Actions.B).Contains("开火") &&
                Actions.LabelFor("atari2600", S).Contains("Game Select") &&
                Actions.LabelFor("atari2600", Se).Contains("Game Reset"),
                "Atari 标签为真机开关名（不写 A/B/Start/Select）");
            Check(Actions.SupportsTwoPlayers("atari2600") && Actions.MaxPlayers("atari2600") == 2,
                "Atari 2600 原生 1P/2P");

            Set("ngage", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right,
                    Actions.A, Actions.Ng1, Actions.Ng2, Actions.Ng3, Actions.Ng4, Actions.B, Actions.Ng6,
                    Actions.Y, Actions.Ng8, Actions.Ng9, Actions.X, Actions.L2, Actions.R2,
                    Actions.L, Actions.R, Actions.L3, Actions.R3, S, Se },
                "N-Gage：方向 + OK + 数字键 0~9 + * # + 软键/通话/结束/菜单/清除");
            Id("ngage", Actions.A, 8, "N-Gage OK（中央键） = RetroPad A");
            Id("ngage", Actions.B, 0, "N-Gage 5 = RetroPad B");
            Id("ngage", Actions.Y, 1, "N-Gage 7 = RetroPad Y");
            Id("ngage", Actions.X, 9, "N-Gage 0 = RetroPad X");
            Id("ngage", Actions.L, 10, "N-Gage 左软键 = RetroPad L1");
            Id("ngage", Actions.R, 11, "N-Gage 右软键 = RetroPad R1");
            Id("ngage", Actions.L2, 12, "N-Gage * = RetroPad L2");
            Id("ngage", Actions.R2, 13, "N-Gage # = RetroPad R2");
            Id("ngage", Actions.L3, 14, "N-Gage 菜单键 = RetroPad L3");
            Id("ngage", Actions.R3, 15, "N-Gage 结束键 = RetroPad R3");
            Id("ngage", S, 3, "N-Gage 通话键 = RetroPad Start");
            Id("ngage", Se, 2, "N-Gage 清除键 = RetroPad Select");
            Check(Actions.CoreKeyFor("ngage", Actions.Ng1) == '1' &&
                Actions.CoreKeyFor("ngage", Actions.Ng4) == '4' &&
                Actions.CoreKeyFor("ngage", Actions.Ng9) == '9',
                "N-Gage 数字键 1/2/3/4/6/8/9 走 RETRO_DEVICE_KEYBOARD（RETROK_1..9）");
            Check(Actions.LibretroIdFor("ngage", Actions.Ng1) < 0, "N-Gage 数字键 1 不占 RetroPad 按钮位");
            KeyBindingConfig ng = KeyBindingConfig.CreateDefaultFor("ngage");
            Check(ng.CoreKeyFor(Keys.D1, "ngage") == '1' && ng.CoreKeyFor(Keys.D9, "ngage") == '9',
                "N-Gage 默认键盘 1/9 映射到核心键盘键");
            Check(ng.Get(Actions.Ng1) == Keys.D1 && ng.Get(Actions.Ng9) == Keys.D9,
                "N-Gage 数字键默认键 = 主键盘 1/9");
            Check(Actions.LabelFor("ngage", Actions.A).Contains("OK") &&
                Actions.LabelFor("ngage", Actions.B) == "5" &&
                Actions.LabelFor("ngage", Actions.Y) == "7" &&
                Actions.LabelFor("ngage", S).Contains("通话") &&
                Actions.LabelFor("ngage", Se).Contains("清除"),
                "N-Gage 标签用真机键名（不是 Start/Select/A/B）");
            Check(!Actions.SupportsTwoPlayers("ngage") && Actions.MaxPlayers("ngage") == 1, "N-Gage 只有 1P");

            Console.WriteLine("checks=" + _checks + " fails=" + _fails);
            Environment.ExitCode = _fails == 0 ? 0 : 1;
        }
    }
}
