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

            Set("pce", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B, S, Se },
                "2 键 I/II + Run/Select");
            Id("pce", Actions.A, 8, "PCE I = RetroPad A");
            Id("pce", Actions.B, 0, "PCE II = RetroPad B");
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
                Actions.L, Actions.R, Actions.L2, Actions.R2, Actions.L3, Actions.R3, S,
                Actions.StickUp, Actions.StickDown, Actions.StickLeft, Actions.StickRight,
                Actions.Stick2Up, Actions.Stick2Down, Actions.Stick2Left, Actions.Stick2Right },
                "ABXY + L/R + ZL/ZR + L3/R3 + ＋（Cemu 未映射 －）");
            Check(Actions.LabelFor("wiiu", Actions.L2) == "ZL", "WiiU L2 显示 ZL");
            Check(Actions.LabelFor("wiiu", Actions.R2) == "ZR", "WiiU R2 显示 ZR");
            Check(Array.IndexOf(Actions.GameActionsFor("wiiu"), Se) < 0, "WiiU 不列 Select（Cemu 未映射 －）");

            Set("gbc", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B, S, Se },
                "十字 + A/B + Start/Select（无 L/R/X/Y）");
            Set("gba", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B, Actions.L, Actions.R, S, Se },
                "十字 + A/B + L/R + Start/Select（无 X/Y）");
            Set("nds", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B, Actions.X, Actions.Y, Actions.L, Actions.R, S, Se },
                "ABXY + L/R + Start/Select");
            Set("3ds", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.X, Actions.A, Actions.B, Actions.Y, Actions.L, Actions.R, S, Se,
                Actions.StickUp, Actions.StickDown, Actions.StickLeft, Actions.StickRight,
                Actions.MotionPitchUp, Actions.MotionPitchDown, Actions.MotionYawLeft, Actions.MotionYawRight,
                Actions.MotionRollLeft, Actions.MotionRollRight, Actions.MotionLock },
                "原版 3DS：ABXY + L/R + Start/Select + 左摇杆 + 6 轴（无 ZL/ZR/右摇杆）");
            Check(Array.IndexOf(Actions.GameActionsFor("3ds"), Actions.Stick2Up) < 0, "原版 3DS 没有右摇杆（C 摇杆）");
            Set("psp", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.X, Actions.A, Actions.B, Actions.Y, Actions.L, Actions.R, S, Se,
                Actions.StickUp, Actions.StickDown, Actions.StickLeft, Actions.StickRight },
                "△○×□ + L/R + Start/Select + 单滑杆（无 L2/R2/L3/R3/右摇杆）");
            Check(Array.IndexOf(Actions.GameActionsFor("psp"), Actions.L2) < 0, "PSP 没有 L2");
            Check(Array.IndexOf(Actions.GameActionsFor("psp"), Actions.R2) < 0, "PSP 没有 R2");

            Set("ws", new[] { Actions.Up, Actions.Down, Actions.Left, Actions.Right, Actions.A, Actions.B, S },
                "A/B + START（无 Select；SOUND 不做游戏键）");
            Check(Array.IndexOf(Actions.GameActionsFor("ws"), Se) < 0, "WonderSwan 没有 Select");

            Check(Actions.LabelFor("pce", Actions.A) == "I" && Actions.LabelFor("pce", Actions.B) == "II", "PCE A/B 显示 I/II");
            Check(Actions.LabelFor("pce", S) == "Run", "PCE Start 显示 Run");
            Check(Actions.LabelFor("neogeo", Actions.X) == "C" && Actions.LabelFor("neogeo", Actions.Y) == "D", "NeoGeo X/Y 显示 C/D");

            Console.WriteLine("checks=" + _checks + " fails=" + _fails);
            Environment.ExitCode = _fails == 0 ? 0 : 1;
        }
    }
}
