using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    internal enum ScaleMode
    {
        Integer = 0,
        Fit = 1,
        Stretch = 2
    }

    internal enum InactiveMode
    {
        None = 0,
        Pause = 1,
        Volume20 = 2
    }

    internal static class Actions
    {
        public const string Up = "up";
        public const string Down = "down";
        public const string Left = "left";
        public const string Right = "right";
        public const string A = "a";
        public const string B = "b";
        public const string X = "x";
        public const string Y = "y";
        public const string L = "l";
        public const string R = "r";
        public const string L2 = "l2";
        public const string R2 = "r2";
        public const string L3 = "l3";
        public const string R3 = "r3";
        public const string Start = "start";
        public const string Select = "select";
        public const string C = "c";
        public const string MdX = "mdx";
        public const string MdY = "mdy";
        public const string MdZ = "mdz";
        public const string MdMode = "mdmode";
        public const string FastForward = "fastforward";
        public const string Pause = "pause";
        public const string Fullscreen = "fullscreen";
        public const string MemorySearch = "memorysearch";
        public const string FrameStep = "framestep";
        public const string Rewind = "rewind";
        public const string RewindStep = "rewindstep";
        public const string StickUp = "stickup";
        public const string StickDown = "stickdown";
        public const string StickLeft = "stickleft";
        public const string StickRight = "stickright";
        public const string Stick2Up = "stick2up";
        public const string Stick2Down = "stick2down";
        public const string Stick2Left = "stick2left";
        public const string Stick2Right = "stick2right";
        public const string MotionPitchUp = "mpitchup";
        public const string MotionPitchDown = "mpitchdown";
        public const string MotionYawLeft = "myawleft";
        public const string MotionYawRight = "myawright";
        public const string MotionRollLeft = "mrollleft";
        public const string MotionRollRight = "mrollright";
        public const string MotionLock = "mlock";
        /* 街机 1~8 号键（真机双排：上排 1/2/3/4，下排 5/6/7/8）。
           这两个值不是 libretro 的按钮位，而是“面板槽位 16..23”，
           载入游戏后由 MainForm 按核心报告的实际按键数翻成真正的按钮位。 */
        public const string Arc1 = "arc1";
        public const string Arc2 = "arc2";
        public const string Arc3 = "arc3";
        public const string Arc4 = "arc4";
        public const string Arc5 = "arc5";
        public const string Arc6 = "arc6";
        public const string Arc7 = "arc7";
        public const string Arc8 = "arc8";
        /* N-Gage 数字键里只能走核心 RETRO_DEVICE_KEYBOARD 的那几个（5/7/0 已有 RetroPad 位）。 */
        public const string Ng1 = "ng1";
        public const string Ng2 = "ng2";
        public const string Ng3 = "ng3";
        public const string Ng4 = "ng4";
        public const string Ng6 = "ng6";
        public const string Ng8 = "ng8";
        public const string Ng9 = "ng9";

        public static readonly string[] ArcActions = new string[]
        {
            Arc1, Arc2, Arc3, Arc4, Arc5, Arc6, Arc7, Arc8
        };

        public static readonly string[] CoreKeyActions = new string[]
        {
            Ng1, Ng2, Ng3, Ng4, Ng6, Ng8, Ng9
        };

        /// <summary>机型自己的游戏按键（每台掌机可以单独一套）。</summary>
        public static readonly string[] GameActions = new string[]
        {
            Up, Down, Left, Right, A, B, X, Y, L, R, L2, R2, Start, Select
        };

        /// <summary>系统功能快捷键（各机种共用一套）。</summary>
        public static readonly string[] SystemActions = new string[]
        {
            FastForward, Pause, Fullscreen, MemorySearch,
            FrameStep, Rewind, RewindStep
        };

        /// <summary>3DS 这类有原生摇杆的机种：用键盘模拟摇杆方向（可两键组合成 45°）。</summary>
        public static readonly string[] StickActions = new string[]
        {
            StickUp, StickDown, StickLeft, StickRight,
            Stick2Up, Stick2Down, Stick2Left, Stick2Right
        };

        /// <summary>3DS 6 轴模拟：俯仰 / 左右转动 / 左右滚动，用按键代替鼠标。</summary>
        public static readonly string[] MotionActions = new string[]
        {
            MotionPitchUp, MotionPitchDown, MotionYawLeft, MotionYawRight,
            MotionRollLeft, MotionRollRight, MotionLock
        };

        public static readonly string[] MotionAllActions = new string[]
        {
            MotionPitchUp, MotionPitchDown, MotionYawLeft, MotionYawRight,
            MotionRollLeft, MotionRollRight, MotionLock
        };

        public static readonly string[] All = new string[]
        {
            Up, Down, Left, Right, A, B, X, Y, L, R, L2, R2, L3, R3, Start, Select,
            C, MdX, MdY, MdZ, MdMode,
            FastForward, Pause, Fullscreen, MemorySearch,
            FrameStep, Rewind, RewindStep,
            StickUp, StickDown, StickLeft, StickRight,
            Stick2Up, Stick2Down, Stick2Left, Stick2Right,
            MotionPitchUp, MotionPitchDown, MotionYawLeft, MotionYawRight,
            MotionRollLeft, MotionRollRight,
            Arc1, Arc2, Arc3, Arc4, Arc5, Arc6, Arc7, Arc8,
            Ng1, Ng2, Ng3, Ng4, Ng6, Ng8, Ng9
        };

        public static string Label(string id)
        {
            switch (id)
            {
                case Up: return "十字键 上";
                case Down: return "十字键 下";
                case Left: return "十字键 左";
                case Right: return "十字键 右";
                case A: return "A";
                case B: return "B";
                case X: return "X";
                case Y: return "Y";
                case L: return "L";
                case R: return "R";
                case L2: return "L2";
                case R2: return "R2";
                case L3: return "L3";
                case R3: return "R3";
                case Start: return "Start";
                case Select: return "Select";
                case C: return "C";
                case MdX: return "X（MD）";
                case MdY: return "Y（MD）";
                case MdZ: return "Z（MD）";
                case MdMode: return "Mode（MD）";
                case FastForward: return "快进（按住）";
                case Pause: return "暂停 / 继续";
                case Fullscreen: return "全屏";
                case MemorySearch: return "游侠修改";
                case FrameStep: return "下一帧（单帧步进）";
                case Rewind: return "倒带（按住）";
                case RewindStep: return "上一帧（倒带步进）";
                case StickUp: return "摇杆 上（模拟）";
                case StickDown: return "摇杆 下（模拟）";
                case StickLeft: return "摇杆 左（模拟）";
                case StickRight: return "摇杆 右（模拟）";
                case Stick2Up: return "右摇杆 上（模拟）";
                case Stick2Down: return "右摇杆 下（模拟）";
                case Stick2Left: return "右摇杆 左（模拟）";
                case Stick2Right: return "右摇杆 右（模拟）";
                case MotionPitchUp: return "仰";
                case MotionPitchDown: return "俯";
                case MotionYawLeft: return "左转动";
                case MotionYawRight: return "右转动";
                case MotionRollLeft: return "左滚动";
                case MotionRollRight: return "右滚动";
                case MotionLock: return "锁定姿态（开/关）";
                case Arc1: return "1 号键（上排 1）";
                case Arc2: return "2 号键（上排 2）";
                case Arc3: return "3 号键（上排 3）";
                case Arc4: return "4 号键（上排 4）";
                case Arc5: return "5 号键（下排 1）";
                case Arc6: return "6 号键（下排 2）";
                case Arc7: return "7 号键（下排 3）";
                case Arc8: return "8 号键（下排 4）";
                case Ng1: return "1";
                case Ng2: return "2";
                case Ng3: return "3";
                case Ng4: return "4";
                case Ng6: return "6";
                case Ng8: return "8";
                case Ng9: return "9";
                default: return id;
            }
        }

        /// <summary>按机种给按键名做本地化：PSP 没有 ABXY，对应 △○×□。</summary>
        public static string LabelFor(string platformId, string id)
        {
            if (string.Equals(platformId ?? "", "md", StringComparison.OrdinalIgnoreCase))
            {
                /* MD 6 键手柄的真机丝印就是 A/B/C/X/Y/Z、MODE、START。 */
                switch (id)
                {
                    case MdX: return "X";
                    case MdY: return "Y";
                    case MdZ: return "Z";
                    case MdMode: return "MODE";
                }
            }
            if (string.Equals(platformId ?? "", "pce", StringComparison.OrdinalIgnoreCase))
            {
                switch (id)
                {
                    case A: return "I";
                    case B: return "II";
                    case Y: return "III";
                    case X: return "IV";
                    case L: return "V";
                    case R: return "VI";
                    case Start: return "Run";
                    case Select: return "Select";
                }
            }
            if (string.Equals(platformId ?? "", "ps", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(platformId ?? "", "ps2", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(platformId ?? "", "ps3", StringComparison.OrdinalIgnoreCase))
            {
                switch (id)
                {
                    case A: return "○（Circle）";
                    case B: return "×（Cross）";
                    case X: return "△（Triangle）";
                    case Y: return "□（Square）";
                    case L: return "L1";
                    case R: return "R1";
                    case L2: return "L2";
                    case R2: return "R2";
                    case L3: return "L3（左摇杆按下）";
                    case R3: return "R3（右摇杆按下）";
                }
            }
            if (string.Equals(platformId ?? "", "xbox", StringComparison.OrdinalIgnoreCase))
            {
                switch (id)
                {
                    case L: return "White";
                    case R: return "Black";
                    case L2: return "左扳机（LT）";
                    case R2: return "右扳机（RT）";
                    case L3: return "左摇杆按下（L3）";
                    case R3: return "右摇杆按下（R3）";
                    case Select: return "Back";
                    case StickUp: return "左摇杆 上（模拟）";
                    case Stick2Up: return "右摇杆 上";
                }
            }
            if (string.Equals(platformId ?? "", "x360", StringComparison.OrdinalIgnoreCase))
            {
                switch (id)
                {
                    case L: return "LB";
                    case R: return "RB";
                    case L2: return "LT";
                    case R2: return "RT";
                    case L3: return "L3（左摇杆按下）";
                    case R3: return "R3（右摇杆按下）";
                    case Select: return "Back";
                }
            }
            if (string.Equals(platformId ?? "", "psv", StringComparison.OrdinalIgnoreCase))
            {
                switch (id)
                {
                    case A: return "○（Circle）";
                    case B: return "×（Cross）";
                    case X: return "△（Triangle）";
                    case Y: return "□（Square）";
                    case L: return "L";
                    case R: return "R";
                    case StickUp: return "左摇杆 上";
                    case Stick2Up: return "右摇杆 上";
                }
            }
            if (string.Equals(platformId ?? "", "wiiu", StringComparison.OrdinalIgnoreCase))
            {
                switch (id)
                {
                    case L: return "L";
                    case R: return "R";
                    case L2: return "ZL";
                    case R2: return "ZR";
                    case L3: return "L3（左摇杆按下）";
                    case R3: return "R3（右摇杆按下）";
                    case Start: return "＋（Start）";
                    case Select: return "－（Minus）";
                }
            }
            if (string.Equals(platformId ?? "", "dc", StringComparison.OrdinalIgnoreCase))
            {
                switch (id)
                {
                    case L2: return "L（扳机）";
                    case R2: return "R（扳机）";
                    case StickUp: return "摇杆 上";
                }
            }
            if (string.Equals(platformId ?? "", "sms", StringComparison.OrdinalIgnoreCase))
            {
                if (id == A) return "1（按键 1）";
                if (id == B) return "2（按键 2）";
                if (id == Start) return "PAUSE（主机）";
            }
            if (string.Equals(platformId ?? "", "gg", StringComparison.OrdinalIgnoreCase))
            {
                if (id == A) return "1（按键 1）";
                if (id == B) return "2（按键 2）";
                if (id == Start) return "START（主机）";
            }
            if (string.Equals(platformId ?? "", "ngp", StringComparison.OrdinalIgnoreCase))
            {
                if (id == Start) return "OPTION（Start）";
            }
            if (string.Equals(platformId ?? "", "msx", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(platformId ?? "", "x68000", StringComparison.OrdinalIgnoreCase))
            {
                switch (id)
                {
                    case A: return "按键 1（Trigger 1）";
                    case B: return "按键 2（Trigger 2）";
                }
            }
            if (string.Equals(platformId ?? "", "neogeo", StringComparison.OrdinalIgnoreCase))
            {
                switch (id)
                {
                    case A: return "A";
                    case B: return "B";
                    case X: return "C";
                    case Y: return "D";
                    case Select: return "Select";
                }
            }
            if (string.Equals(platformId ?? "", "ws", StringComparison.OrdinalIgnoreCase))
            {
                if (id == Start) return "START";
            }
            if ((string.Equals(platformId ?? "", "psp", StringComparison.OrdinalIgnoreCase)))
            {
                switch (id)
                {
                    case A: return "○（Circle）";
                    case B: return "×（Cross）";
                    case X: return "△（Triangle）";
                    case Y: return "□（Square）";
                }
            }
            if (string.Equals(platformId ?? "", "3ds", StringComparison.OrdinalIgnoreCase))
            {
                switch (id)
                {
                    case L2: return "ZL";
                    case R2: return "ZR";
                    case Stick2Up: return "C 摇杆 上（New 3DS）";
                    case Stick2Down: return "C 摇杆 下（New 3DS）";
                    case Stick2Left: return "C 摇杆 左（New 3DS）";
                    case Stick2Right: return "C 摇杆 右（New 3DS）";
                }
            }
            if (string.Equals(platformId ?? "", "ss", StringComparison.OrdinalIgnoreCase))
            {
                switch (id)
                {
                    case A: return "A";
                    case B: return "B";
                    case C: return "C";
                    case X: return "X";
                    case Y: return "Y";
                    case MdZ: return "Z";
                    case L: return "L";
                    case R: return "R";
                }
            }
            if (string.Equals(platformId ?? "", "n64", StringComparison.OrdinalIgnoreCase))
            {
                switch (id)
                {
                    case A: return "A";
                    case B: return "B";
                    case MdZ: return "Z（扳机）";
                    case L: return "L（肩键）";
                    case R: return "R（肩键）";
                    case Stick2Up: return "C 上（右摇杆）";
                    case Stick2Down: return "C 下（右摇杆）";
                    case Stick2Left: return "C 左（右摇杆）";
                    case Stick2Right: return "C 右（右摇杆）";
                    case Start: return "Start";
                }
            }
            if (string.Equals(platformId ?? "", "gc", StringComparison.OrdinalIgnoreCase))
            {
                switch (id)
                {
                    case L: return "L（模拟扳机）";
                    case R: return "R（模拟扳机）";
                    case MdZ: return "Z";
                    case L3: return "L 半按（Analog）";
                    case R3: return "R 半按（Analog）";
                    case StickUp: return "摇杆 上（模拟）";
                    case Stick2Up: return "C 摇杆 上";
                    case Stick2Down: return "C 摇杆 下";
                    case Stick2Left: return "C 摇杆 左";
                    case Stick2Right: return "C 摇杆 右";
                }
            }
            if (string.Equals(platformId ?? "", "arcade", StringComparison.OrdinalIgnoreCase))
            {
                switch (id)
                {
                    case Start: return "开始（Start）";
                    case Select: return "投币（Coin）";
                }
            }
            if (string.Equals(platformId ?? "", "3do", StringComparison.OrdinalIgnoreCase))
            {
                /* 3DO 标准手柄：A/B/C + L/R 肩键 + P（Play/Pause）+ X（Stop）。 */
                switch (id)
                {
                    case A: return "A";
                    case B: return "B";
                    case C: return "C";
                    case L: return "L（肩键）";
                    case R: return "R（肩键）";
                    case Start: return "P（播放/暂停）";
                    case Select: return "X（Stop）";
                }
            }
            if (string.Equals(platformId ?? "", "atari2600", StringComparison.OrdinalIgnoreCase))
            {
                /* Atari 2600：CX40 摇杆 + 主机面板开关（Stella 的实机对应关系）。 */
                switch (id)
                {
                    case B: return "开火（Fire）";
                    case Start: return "选择（Game Select）";
                    case Select: return "重置（Game Reset）";
                    case L: return "左难度 A";
                    case L2: return "左难度 B";
                    case R: return "右难度 A";
                    case R2: return "右难度 B";
                    case L3: return "彩色（Color）";
                    case R3: return "黑白（B&W）";
                }
            }
            if (string.Equals(platformId ?? "", "ngage", StringComparison.OrdinalIgnoreCase))
            {
                /* N-Gage 真机键（EKA2L1 libretro 的输入描述符/RETRO_DEVICE_KEYBOARD 映射）。 */
                switch (id)
                {
                    case A: return "OK（中央键）";
                    case B: return "5";
                    case Y: return "7";
                    case X: return "0";
                    case L: return "左软键";
                    case R: return "右软键";
                    case L2: return "*";
                    case R2: return "#";
                    case L3: return "菜单键";
                    case R3: return "结束键（红）";
                    case Start: return "通话键（绿）";
                    case Select: return "清除键（C）";
                    case Ng1: return "1";
                    case Ng2: return "2";
                    case Ng3: return "3";
                    case Ng4: return "4";
                    case Ng6: return "6";
                    case Ng8: return "8";
                    case Ng9: return "9";
                }
            }
            return Label(id);
        }

        /// <summary>按真机手柄给每个机种列出实际存在的游戏键。</summary>
        public static string[] GameActionsFor(string platformId)
        {
            return GameActionsFor(platformId, 1);
        }

        /// <summary>
        /// 按真机手柄列游戏键（2026-12-06 逐机种核对）。
        /// 规则：只列**这个机种手柄上真实存在**的键；主机本体键（SMS PAUSE、GG START）保留并标注。
        /// 不把 RetroPad 的扩展位（Turbo/换盘/后触摸）当成手柄键。
        /// </summary>
        public static string[] GameActionsFor(string platformId, int player)
        {
            switch ((platformId ?? "").ToLowerInvariant())
            {
                case "nes":
                    /* Famicom 2P 手柄没有 Start/Select（只有 A/B + 麦克风）；NES 2P 才有。
                       本页按 FC 真机走；1P 两键 + Start/Select。 */
                    return player == 2
                        ? new string[] { Up, Down, Left, Right, A, B }
                        : new string[] { Up, Down, Left, Right, A, B, Start, Select };
                case "snes":
                    return new string[] { Up, Down, Left, Right, A, B, X, Y, L, R, Start, Select };
                case "md":
                    /* MD 6 键手柄：A/B/C + X/Y/Z + Mode + Start，没有 Select。 */
                    return new string[] { Up, Down, Left, Right, A, B, C, MdX, MdY, MdZ, MdMode, Start };
                case "pce":
                    /* PCE 两种手柄：标准 2 键（I/II）和 Avenue Pad 6（I~VI）。
                       按键设置按 6 键手柄列全；A=I、B=II、Y=III、X=IV、L=V、R=VI
                       （Beetle PCE 的 RetroPad 映射：A=I、B=II、Y=III、X=IV、L=V、R=VI）。 */
                    return new string[] { Up, Down, Left, Right, A, B, Y, X, L, R, Start, Select };
                case "ss":
                    /* Saturn 标准手柄：A/B/C + X/Y/Z + L/R + Start。
                       没有 Select；Mode 只在 3D Control Pad 上，标准手柄没有。 */
                    return new string[] { Up, Down, Left, Right, A, B, C, X, Y, MdZ, L, R, Start };
                case "n64":
                    /* N64：十字 + A/B + Z + L/R + Start + 主摇杆；C 四键用右摇杆。没有 Select。 */
                    return new string[] { Up, Down, Left, Right, A, B, MdZ, L, R, Start,
                        StickUp, StickDown, StickLeft, StickRight,
                        Stick2Up, Stick2Down, Stick2Left, Stick2Right };
                case "gc":
                    /* NGC：A/B/X/Y + Z + L/R 模拟扳机 + Start；摇杆、C 摇杆 + 半按。没有 Select。 */
                    return new string[] { Up, Down, Left, Right, A, B, X, Y, MdZ, L, R, L3, R3, Start,
                        StickUp, StickDown, StickLeft, StickRight,
                        Stick2Up, Stick2Down, Stick2Left, Stick2Right };
                case "ps":
                case "ps2":
                    /* DualShock / DualShock 2：△○×□ + L1/R1/L2/R2/L3/R3 + 双摇杆 + Start/Select。 */
                    return new string[] { Up, Down, Left, Right, X, A, B, Y, L, R, L2, R2, L3, R3, Start, Select,
                        StickUp, StickDown, StickLeft, StickRight,
                        Stick2Up, Stick2Down, Stick2Left, Stick2Right };
                case "ps3":
                    /* DualShock 3 与 DS2 同布局。 */
                    return new string[] { Up, Down, Left, Right, X, A, B, Y, L, R, L2, R2, L3, R3, Start, Select,
                        StickUp, StickDown, StickLeft, StickRight,
                        Stick2Up, Stick2Down, Stick2Left, Stick2Right };
                case "psv":
                    /* PS Vita 掌机：△○×□ + L/R（只有两个肩键）+ 双摇杆 + Start/Select。
                       没有 L2/R2；摇杆不可按下，所以没有 L3/R3。 */
                    return new string[] { Up, Down, Left, Right, X, A, B, Y, L, R, Start, Select,
                        StickUp, StickDown, StickLeft, StickRight,
                        Stick2Up, Stick2Down, Stick2Left, Stick2Right };
                case "xbox":
                    /* 初代 Xbox：A/B/X/Y + White/Black + 左右扳机 + 左右摇杆按下 + Start/Back。 */
                    return new string[] { Up, Down, Left, Right, A, B, X, Y, L, R, L2, R2, L3, R3, Start, Select,
                        StickUp, StickDown, StickLeft, StickRight,
                        Stick2Up, Stick2Down, Stick2Left, Stick2Right };
                case "x360":
                    /* Xbox 360：A/B/X/Y + LB/RB + LT/RT + L3/R3 + Start/Back；没有 White/Black。 */
                    return new string[] { Up, Down, Left, Right, A, B, X, Y, L, R, L2, R2, L3, R3, Start, Select,
                        StickUp, StickDown, StickLeft, StickRight,
                        Stick2Up, Stick2Down, Stick2Left, Stick2Right };
                case "neogeo":
                    /* NeoGeo AES/CD：A/B/C/D 四键 + Start/Select（C/D 复用 X/Y 动作位）。 */
                    return new string[] { Up, Down, Left, Right, A, B, X, Y, Start, Select };
                case "msx":
                    /* MSX 标准摇杆只有 2 个触发键；键盘的 STOP/SELECT 不是摇杆键。 */
                    return new string[] { Up, Down, Left, Right, A, B };
                case "x68000":
                    /* X68000 标准摇杆只有 TRG1/TRG2；键盘 OPT.1/OPT.2 不是摇杆键。 */
                    return new string[] { Up, Down, Left, Right, A, B };
                case "gg":
                    /* GG 手柄 1/2；START 在主机本体右侧。 */
                    return new string[] { Up, Down, Left, Right, A, B, Start };
                case "sms":
                    /* SMS 手柄 1/2；PAUSE 在主机本体上。 */
                    return new string[] { Up, Down, Left, Right, A, B, Start };
                case "ngp":
                    /* NGP/NGPC：A/B + OPTION（OPTION 就是 Start/暂停）；没有 Select。 */
                    return new string[] { Up, Down, Left, Right, A, B, Start };
                case "dc":
                    /* Dreamcast：A/B/X/Y + L/R 模拟扳机 + Start + 左摇杆；没有 Select。 */
                    return new string[] { Up, Down, Left, Right, A, B, X, Y, L2, R2, Start,
                        StickUp, StickDown, StickLeft, StickRight };
                case "wiiu":
                    /* Wii U GamePad/Pro：ABXY + L/R + ZL/ZR + L3/R3 + ＋/－ + 双摇杆。
                       Cemu libretro 的 GamePad 映射：＋=Start、－=Select（libretro.cpp），所以两个都列。 */
                    return new string[] { Up, Down, Left, Right, X, A, B, Y, L, R, L2, R2, L3, R3, Start, Select,
                        StickUp, StickDown, StickLeft, StickRight,
                        Stick2Up, Stick2Down, Stick2Left, Stick2Right };
                case "gbc":
                    /* DMG/GBC：十字 + A/B + Start/Select；没有 L/R、X/Y。 */
                    return new string[] { Up, Down, Left, Right, A, B, Start, Select };
                case "gba":
                    /* GBA：多了 L/R，没有 X/Y。 */
                    return new string[] { Up, Down, Left, Right, A, B, L, R, Start, Select };
                case "nds":
                    /* NDS：A/B/X/Y + L/R + Start/Select。 */
                    return new string[] { Up, Down, Left, Right, A, B, X, Y, L, R, Start, Select };
                case "3ds":
                    /* 3DS：ABXY + L/R + Start/Select + 摇杆 + 6 轴。
                       Azahar 默认机型是 New 3DS（citra_is_new_3ds=New 3DS），真机多 ZL/ZR 和 C 摇杆，
                       核心把 L2/R2 映射 ZL/ZR、右摇杆映射 C 摇杆（Citra libretro 输入表）。 */
                    return new string[] { Up, Down, Left, Right, X, A, B, Y, L, R, L2, R2, Start, Select,
                        StickUp, StickDown, StickLeft, StickRight,
                        Stick2Up, Stick2Down, Stick2Left, Stick2Right,
                        MotionPitchUp, MotionPitchDown, MotionYawLeft, MotionYawRight,
                        MotionRollLeft, MotionRollRight, MotionLock };
                case "psp":
                    /* PSP：十字 + △○×□ + L/R + Start/Select + 单滑杆；没有 L2/R2/L3/R3/右摇杆。 */
                    return new string[] { Up, Down, Left, Right, X, A, B, Y, L, R, Start, Select,
                        StickUp, StickDown, StickLeft, StickRight };
                case "ws":
                    /* WonderSwan/Color：A/B + START + SOUND；没有 Select。SOUND 不做成游戏键。 */
                    return new string[] { Up, Down, Left, Right, A, B, Start };
                case "arcade":
                    /* 街机：摇杆 + 开始 + 投币 + 8 个动作键。
                       真机双排：上排 1/2/3/4，下排 5/6/7/8；实际用几个键由核心在载入后报告。 */
                    return new string[] { Up, Down, Left, Right,
                        Arc1, Arc2, Arc3, Arc4, Arc5, Arc6, Arc7, Arc8, Start, Select };
                case "3do":
                    /* 3DO 标准手柄：方向 + A/B/C + L/R + P（Play/Pause）+ X（Stop）。 */
                    return new string[] { Up, Down, Left, Right, A, B, C, L, R, Start, Select };
                case "atari2600":
                    /* 1P：CX40 摇杆（方向+开火）+ 主机面板开关；
                       2P：只有自己的摇杆（方向+开火），面板开关共用在 1P 页。 */
                    return player == 2
                        ? new string[] { Up, Down, Left, Right, B }
                        : new string[] { Up, Down, Left, Right, B, Start, Select,
                            L, R, L2, R2, L3, R3 };
                case "ngage":
                    /* N-Gage：方向 + OK + 5/7/0 + 软键/菜单/结束/通话/清除 + *、#。
                       数字键 1~4、6、8、9 走核心的 RETRO_DEVICE_KEYBOARD（Actions.CoreKeyFor）。 */
                    return new string[] { Up, Down, Left, Right, A, Ng1, Ng2, Ng3, Ng4, B, Ng6, Y,
                        Ng8, Ng9, X, L2, R2, L, R, L3, R3, Start, Select };
                default:
                    return GameActions;
            }
        }

        /// <summary>哪些机种原生支持同屏 2P（不是开两个窗口）。</summary>
        public static bool SupportsTwoPlayers(string platformId)
        {
            string id = (platformId ?? "").ToLowerInvariant();
            return id == "nes" || id == "snes" || id == "md" || id == "pce" || id == "ps" || id == "ss" ||
                id == "n64" || id == "gc" || id == "ps2" || id == "xbox" ||
                id == "neogeo" || id == "msx" || id == "x68000" || id == "sms" || id == "dc" ||
                id == "ps3" || id == "x360" || id == "psv" || id == "wiiu" ||
                id == "arcade" || id == "3do" || id == "atari2600";
        }

        /// <summary>原生手柄口数：NGC 有 4 口；其余按 1P/2P。</summary>
        public static int MaxPlayers(string platformId)
        {
            string id = (platformId ?? "").ToLowerInvariant();
            if (id == "gc") return 4;
            return SupportsTwoPlayers(id) ? 2 : 1;
        }

        public static bool IsGameActionFor(string platformId, string id)
        {
            return IsGameActionFor(platformId, id, 1);
        }

        public static bool IsGameActionFor(string platformId, string id, int player)
        {
            return Array.IndexOf(GameActionsFor(platformId, player), id) >= 0;
        }

        /// <summary>键盘摇杆方向合成：上下左右单按为满偏，相邻两键为 45°（0.707 归一化）。</summary>
        public static void StickVector(bool up, bool down, bool left, bool right, out int x, out int y)
        {
            float fx = (right ? 1f : 0f) - (left ? 1f : 0f);
            float fy = (down ? 1f : 0f) - (up ? 1f : 0f);
            if (fx != 0f && fy != 0f)
            {
                fx *= 0.70710678f;
                fy *= 0.70710678f;
            }
            x = (int)Math.Round(fx * 32767f);
            y = (int)Math.Round(fy * 32767f);
        }

        public static bool IsGameAction(string id)
        {
            return LibretroId(id) >= 0 || Array.IndexOf(ArcActions, id) >= 0 ||
                Array.IndexOf(CoreKeyActions, id) >= 0;
        }

        /// <summary>
        /// 需要走 libretro RETRO_DEVICE_KEYBOARD 的动作（不是 RetroPad 按钮位）。
        /// 目前只有 N-Gage 的 1/2/3/4/6/8/9：EKA2L1 libretro 的 KEY_BINDINGS 把这几个数字键
        /// 放在 RETRO_DEVICE_KEYBOARD（RETROK_1..9）上。返回 retro_key；无则 -1。
        /// </summary>
        public static int CoreKeyFor(string platformId, string action)
        {
            if (!string.Equals(platformId ?? "", "ngage", StringComparison.OrdinalIgnoreCase)) return -1;
            switch (action)
            {
                case Ng1: return '1';
                case Ng2: return '2';
                case Ng3: return '3';
                case Ng4: return '4';
                case Ng6: return '6';
                case Ng8: return '8';
                case Ng9: return '9';
            }
            return -1;
        }

        /// <summary>按机种把动作翻译成 libretro 按钮位（MD 的 A/B/C 与 SNES 布局不同）。</summary>
        public static int LibretroIdFor(string platformId, string id)
        {
            if (string.Equals(platformId ?? "", "md", StringComparison.OrdinalIgnoreCase))
            {
                switch (id)
                {
                    case A: return 1;   // Genesis Plus GX: RetroPad Y = MD A
                    case B: return 0;   // RetroPad B = MD B
                    case C: return 8;   // RetroPad A = MD C
                    case MdX: return 10; // RetroPad L = MD X
                    case MdY: return 9;  // RetroPad X = MD Y
                    case MdZ: return 11; // RetroPad R = MD Z
                    case MdMode: return 2; // RetroPad Select = MD Mode
                }
            }
            if (string.Equals(platformId ?? "", "ss", StringComparison.OrdinalIgnoreCase))
            {
                /* Beetle Saturn 的 RetroPad 映射（见 libretro 文档）：
                   RetroPad B=A、A=B、R1=C、Y=X、X=Y、L1=Z、L2=L、R2=R、Select=Mode。 */
                switch (id)
                {
                    case A: return 0;
                    case B: return 8;
                    case C: return 11;
                    case X: return 1;
                    case Y: return 9;
                    case MdZ: return 10;
                    case L: return 12;
                    case R: return 13;
                }
            }
            if (string.Equals(platformId ?? "", "nes", StringComparison.OrdinalIgnoreCase))
            {
                /* Mesen：RetroPad B=NES A、Y=NES B；A/X 是 Turbo。不能走默认 A=8/B=0。 */
                switch (id)
                {
                    case A: return 0;   // NES A
                    case B: return 1;   // NES B
                    case Select: return 2;
                    case Start: return 3;
                }
            }
            if (string.Equals(platformId ?? "", "pce", StringComparison.OrdinalIgnoreCase))
            {
                /* Beetle PCE 的 6 键手柄（Avenue Pad 6）：
                   RetroPad B=II、A=I、Y=III、X=IV、L=V、R=VI、Select=Select、Start=Run。
                   （核心 libretro.cpp 的输入描述符原文如此；A/B 与 SNES 同向，X/Y 不要按 Xbox 习惯写反。） */
                switch (id)
                {
                    case A: return 8;   // I
                    case B: return 0;   // II
                    case Y: return 1;   // III
                    case X: return 9;   // IV
                    case L: return 10;  // V
                    case R: return 11;  // VI
                    case Select: return 2;
                    case Start: return 3;
                }
            }
            if (string.Equals(platformId ?? "", "n64", StringComparison.OrdinalIgnoreCase))
            {
                /* Mupen64Plus-Next / ParaLLEl N64 的 RetroPad 映射（libretro 文档）：
                   RetroPad B=A、Y=B、L2=Z、L1=L、R1=R；C 按键走右摇杆。 */
                switch (id)
                {
                    case A: return 0;
                    case B: return 1;
                    case MdZ: return 12;
                    case L: return 10;
                    case R: return 11;
                }
            }
            if (string.Equals(platformId ?? "", "gc", StringComparison.OrdinalIgnoreCase))
            {
                /* Dolphin（GC 手柄）的 RetroPad 映射（libretro 文档）：
                   A=A、B=B、X=X、Y=Y、R1=Z、L2=L、R2=R、L3/R3=半按 L/R。 */
                switch (id)
                {
                    case A: return 8;
                    case B: return 0;
                    case X: return 9;
                    case Y: return 1;
                    case MdZ: return 11;
                    case L: return 12;
                    case R: return 13;
                    case L3: return 14;
                    case R3: return 15;
                }
            }
            if (string.Equals(platformId ?? "", "xbox", StringComparison.OrdinalIgnoreCase))
            {
                /* xemu 的 RetroPad 映射（libretro 文档）：
                   RetroPad B=Xbox A、A=Xbox B、Y=Xbox X、X=Xbox Y、L1=White、R1=Black、
                   L2/R2=左右扳机、L3/R3=摇杆按下、Select=Back。 */
                switch (id)
                {
                    case A: return 0;
                    case B: return 8;
                    case X: return 1;
                    case Y: return 9;
                    case L: return 10;
                    case R: return 11;
                    case L2: return 12;
                    case R2: return 13;
                    case L3: return 14;
                    case R3: return 15;
                    case Select: return 2;
                }
            }
            if (string.Equals(platformId ?? "", "neogeo", StringComparison.OrdinalIgnoreCase))
            {
                /* FBNeo NeoGeo：RetroPad B=A、A=B、Y=C、X=D（C=D 的 id 极易写反）。 */
                switch (id)
                {
                    case A: return 0;
                    case B: return 8;
                    case X: return 1;   // NeoGeo C
                    case Y: return 9;   // NeoGeo D
                    case Select: return 2;
                }
            }
            if (string.Equals(platformId ?? "", "msx", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(platformId ?? "", "x68000", StringComparison.OrdinalIgnoreCase))
            {
                /* MSX/X68000 标准摇杆：RetroPad A(8)=Trigger 1、B(0)=Trigger 2；没有 Start/Select。 */
                switch (id)
                {
                    case A: return 8;
                    case B: return 0;
                }
            }
            if (string.Equals(platformId ?? "", "gg", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(platformId ?? "", "sms", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(platformId ?? "", "ngp", StringComparison.OrdinalIgnoreCase))
            {
                /* 两键机种：RetroPad B(0)=按键1、A(8)=按键2；Start 直通（NGP 的 Start=OPTION）。 */
                switch (id)
                {
                    case A: return 0;
                    case B: return 8;
                }
            }
            if (string.Equals(platformId ?? "", "x360", StringComparison.OrdinalIgnoreCase))
            {
                /* Xenia 沿用 Xbox 手柄映射：RetroPad B=A、A=B、Y=X、X=Y、L1=White、R1=Black。 */
                switch (id)
                {
                    case A: return 0;
                    case B: return 8;
                    case X: return 1;
                    case Y: return 9;
                    case L: return 10;
                    case R: return 11;
                    case L2: return 12;
                    case R2: return 13;
                    case L3: return 14;
                    case R3: return 15;
                    case Select: return 2;
                }
            }
            if (string.Equals(platformId ?? "", "dc", StringComparison.OrdinalIgnoreCase))
            {
                /* Flycast：RetroPad B=A、A=B、Y=X、X=Y；L2/R2 = DC 的 L/R 模拟扳机。 */
                switch (id)
                {
                    case A: return 0;
                    case B: return 8;
                    case X: return 1;
                    case Y: return 9;
                    case L2: return 12;
                    case R2: return 13;
                }
            }
            if (string.Equals(platformId ?? "", "arcade", StringComparison.OrdinalIgnoreCase))
            {
                /* 街机面板槽位用 16..23 表示（不是 libretro 按钮位）：载入游戏后由 MainForm
                   按核心报告的按键数翻成真正按钮位（3 键=1/2/3，6 键=1/2/3/5/6/7）。
                   投币 = RetroPad Select（FBNeo 把 coin 映射到 SELECT），开始 = Start。 */
                switch (id)
                {
                    case Arc1: return 16;
                    case Arc2: return 17;
                    case Arc3: return 18;
                    case Arc4: return 19;
                    case Arc5: return 20;
                    case Arc6: return 21;
                    case Arc7: return 22;
                    case Arc8: return 23;
                    case Select: return 2;
                    case Start: return 3;
                }
            }
            if (string.Equals(platformId ?? "", "3do", StringComparison.OrdinalIgnoreCase))
            {
                /* Opera（3DO）RetroPad 映射（libretro 文档）：
                   RetroPad B=3DO B、Y=3DO A、A=3DO C、Start=P（Play/Pause）、Select=X（Stop）、
                   L1/R1=L/R 肩键。 */
                switch (id)
                {
                    case B: return 0;
                    case A: return 1;
                    case C: return 8;
                    case Start: return 3;
                    case Select: return 2;
                    case L: return 10;
                    case R: return 11;
                }
            }
            if (string.Equals(platformId ?? "", "atari2600", StringComparison.OrdinalIgnoreCase))
            {
                /* Stella（Atari 2600）RetroPad 映射（libretro.cxx）：
                   B=Fire、Select=Game Select、Start=Game Reset、L/L2=左难度 A/B、
                   R/R2=右难度 A/B、L3=Color、R3=Black/White。 */
                switch (id)
                {
                    case B: return 0;
                    case Start: return 2;   // Game Select
                    case Select: return 3;  // Game Reset
                    case L: return 10;
                    case L2: return 12;
                    case R: return 11;
                    case R2: return 13;
                    case L3: return 14;
                    case R3: return 15;
                }
            }
            if (string.Equals(platformId ?? "", "ngage", StringComparison.OrdinalIgnoreCase))
            {
                /* EKA2L1 libretro 的 Joypad 映射（main.cpp 的 input descriptors）：
                   A=OK、B=5、Y=7、X=0、L=左软键、R=右软键、L2=*、R2=#、
                   L3=菜单、R3=结束、Start=通话、Select=清除。 */
                switch (id)
                {
                    case A: return 8;
                    case B: return 0;
                    case Y: return 1;
                    case X: return 9;
                    case L: return 10;
                    case R: return 11;
                    case L2: return 12;
                    case R2: return 13;
                    case L3: return 14;
                    case R3: return 15;
                    case Start: return 3;
                    case Select: return 2;
                }
            }
            return LibretroId(id);
        }

        public static int LibretroId(string id)
        {
            switch (id)
            {
                case B: return 0;
                case Y: return 1;
                case Select: return 2;
                case Start: return 3;
                case Up: return 4;
                case Down: return 5;
                case Left: return 6;
                case Right: return 7;
                case A: return 8;
                case X: return 9;
                case L: return 10;
                case R: return 11;
                case L2: return 12;
                case R2: return 13;
                case L3: return 14;
                case R3: return 15;
                default: return -1;
            }
        }
    }

    internal sealed class KeyBindingConfig
    {
        private readonly Dictionary<string, Keys> _map = new Dictionary<string, Keys>();

        public void Reset()
        {
            _map.Clear();
            ResetGame();
            ResetSystem();
        }

        /// <summary>只重置机型游戏键。</summary>
        public void ResetGame()
        {
            _map[Actions.Up] = Keys.Up;
            _map[Actions.Down] = Keys.Down;
            _map[Actions.Left] = Keys.Left;
            _map[Actions.Right] = Keys.Right;
            _map[Actions.A] = Keys.X;
            _map[Actions.B] = Keys.Z;
            _map[Actions.X] = Keys.U;
            _map[Actions.Y] = Keys.I;
            _map[Actions.L] = Keys.A;
            _map[Actions.R] = Keys.S;
            _map[Actions.L2] = Keys.Q;
            _map[Actions.R2] = Keys.E;
            _map[Actions.L3] = Keys.OemOpenBrackets;
            _map[Actions.R3] = Keys.OemCloseBrackets;
            _map[Actions.Start] = Keys.Enter;
            _map[Actions.Select] = Keys.RShiftKey;
            _map[Actions.C] = Keys.C;
            _map[Actions.MdX] = Keys.V;
            _map[Actions.MdY] = Keys.B;
            _map[Actions.MdZ] = Keys.N;
            _map[Actions.MdMode] = Keys.M;
            _map[Actions.StickUp] = Keys.T;
            _map[Actions.StickDown] = Keys.G;
            _map[Actions.StickLeft] = Keys.F;
            _map[Actions.StickRight] = Keys.H;
            _map[Actions.Stick2Up] = Keys.NumPad8;
            _map[Actions.Stick2Down] = Keys.NumPad5;
            _map[Actions.Stick2Left] = Keys.NumPad4;
            _map[Actions.Stick2Right] = Keys.NumPad6;
            _map[Actions.MotionPitchUp] = Keys.PageUp;
            _map[Actions.MotionPitchDown] = Keys.PageDown;
            _map[Actions.MotionYawLeft] = Keys.Home;
            _map[Actions.MotionYawRight] = Keys.End;
            _map[Actions.MotionRollLeft] = Keys.Insert;
            _map[Actions.MotionRollRight] = Keys.Delete;
            _map[Actions.MotionLock] = Keys.F8;
            /* 街机 1~8 号键：键盘按真机双排摆——上排 U I O P，下排 J K L ; */
            _map[Actions.Arc1] = Keys.U;
            _map[Actions.Arc2] = Keys.I;
            _map[Actions.Arc3] = Keys.O;
            _map[Actions.Arc4] = Keys.P;
            _map[Actions.Arc5] = Keys.J;
            _map[Actions.Arc6] = Keys.K;
            _map[Actions.Arc7] = Keys.L;
            _map[Actions.Arc8] = Keys.OemSemicolon;
            _map[Actions.Ng1] = Keys.D1;
            _map[Actions.Ng2] = Keys.D2;
            _map[Actions.Ng3] = Keys.D3;
            _map[Actions.Ng4] = Keys.D4;
            _map[Actions.Ng6] = Keys.D6;
            _map[Actions.Ng8] = Keys.D8;
            _map[Actions.Ng9] = Keys.D9;
        }

        /// <summary>只重置系统快捷键。</summary>
        public void ResetSystem()
        {
            _map[Actions.FastForward] = Keys.Tab;
            _map[Actions.Pause] = Keys.Escape;
            _map[Actions.Fullscreen] = Keys.F11;
            _map[Actions.MemorySearch] = Keys.F3;
            _map[Actions.FrameStep] = Keys.F4;
            _map[Actions.Rewind] = Keys.Back;
            _map[Actions.RewindStep] = Keys.Shift | Keys.Back;
        }

        /// <summary>按机种创建默认：先给全部默认，再把该机种不存在的键清空。</summary>
        public static KeyBindingConfig CreateDefaultFor(string platformId)
        {
            KeyBindingConfig c = CreateDefault();
            c.ResetGameFor(platformId);
            return c;
        }

        /// <summary>只重置该机种实际存在的游戏键，不存在的键设为 None。</summary>
        public void ResetGameFor(string platformId)
        {
            ResetGameFor(platformId, 1);
        }

        public void ResetGameFor(string platformId, int player)
        {
            string[] allowed = Actions.GameActionsFor(platformId, player);
            ResetGame();
            if (player == 2)
            {
                ApplyPlayer2GameDefaults();
                if (string.Equals(platformId ?? "", "ss", StringComparison.OrdinalIgnoreCase))
                {
                    /* Saturn 2P：A/B/C=1/2/3，X/Y/Z=7/9/-，避免和方向键 8/5/4/6 冲突。 */
                    _map[Actions.X] = Keys.D7;
                    _map[Actions.Y] = Keys.D9;
                    _map[Actions.MdZ] = Keys.OemMinus;
                    _map[Actions.C] = Keys.D3;
                }
            }
            string[] allGame = new string[]
            {
                Actions.Up, Actions.Down, Actions.Left, Actions.Right,
                Actions.A, Actions.B, Actions.X, Actions.Y, Actions.L, Actions.R,
                Actions.L2, Actions.R2, Actions.L3, Actions.R3,
                Actions.Start, Actions.Select, Actions.C,
                Actions.MdX, Actions.MdY, Actions.MdZ, Actions.MdMode,
                Actions.Arc1, Actions.Arc2, Actions.Arc3, Actions.Arc4,
                Actions.Arc5, Actions.Arc6, Actions.Arc7, Actions.Arc8,
                Actions.Ng1, Actions.Ng2, Actions.Ng3, Actions.Ng4,
                Actions.Ng6, Actions.Ng8, Actions.Ng9
            };
            foreach (string id in allGame)
            {
                if (Array.IndexOf(allowed, id) < 0) _map[id] = Keys.None;
            }
            bool analog = platformId != null &&
                (platformId.Equals("3ds", StringComparison.OrdinalIgnoreCase) ||
                 platformId.Equals("psp", StringComparison.OrdinalIgnoreCase) ||
                 platformId.Equals("ps", StringComparison.OrdinalIgnoreCase) ||
                 platformId.Equals("ps2", StringComparison.OrdinalIgnoreCase) ||
                 platformId.Equals("xbox", StringComparison.OrdinalIgnoreCase) ||
                 platformId.Equals("n64", StringComparison.OrdinalIgnoreCase) ||
                 platformId.Equals("gc", StringComparison.OrdinalIgnoreCase) ||
                 platformId.Equals("ps3", StringComparison.OrdinalIgnoreCase) ||
                 platformId.Equals("x360", StringComparison.OrdinalIgnoreCase) ||
                 platformId.Equals("psv", StringComparison.OrdinalIgnoreCase) ||
                 platformId.Equals("wiiu", StringComparison.OrdinalIgnoreCase) ||
                 platformId.Equals("dc", StringComparison.OrdinalIgnoreCase));
            bool rightAnalog = platformId != null &&
                (platformId.Equals("ps", StringComparison.OrdinalIgnoreCase) ||
                 platformId.Equals("ps2", StringComparison.OrdinalIgnoreCase) ||
                 platformId.Equals("3ds", StringComparison.OrdinalIgnoreCase) ||
                 platformId.Equals("xbox", StringComparison.OrdinalIgnoreCase) ||
                 platformId.Equals("n64", StringComparison.OrdinalIgnoreCase) ||
                 platformId.Equals("gc", StringComparison.OrdinalIgnoreCase) ||
                 platformId.Equals("ps3", StringComparison.OrdinalIgnoreCase) ||
                 platformId.Equals("x360", StringComparison.OrdinalIgnoreCase) ||
                 platformId.Equals("psv", StringComparison.OrdinalIgnoreCase) ||
                 platformId.Equals("wiiu", StringComparison.OrdinalIgnoreCase));
            foreach (string id in Actions.StickActions)
            {
                bool rightStick = id == Actions.Stick2Up || id == Actions.Stick2Down ||
                    id == Actions.Stick2Left || id == Actions.Stick2Right;
                if (!analog || (rightStick && !rightAnalog)) _map[id] = Keys.None;
            }
            foreach (string id in Actions.MotionAllActions)
            {
                if (!analog) _map[id] = Keys.None;
            }
        }

        /// <summary>2P 默认键盘：方向 8456，A/B/X=123，Y=9，L/R=Q/E，Start=0，Select=Back。</summary>
        private void ApplyPlayer2GameDefaults()
        {
            _map[Actions.Up] = Keys.D8;
            _map[Actions.Down] = Keys.D5;
            _map[Actions.Left] = Keys.D4;
            _map[Actions.Right] = Keys.D6;
            _map[Actions.A] = Keys.D1;
            _map[Actions.B] = Keys.D2;
            _map[Actions.X] = Keys.D3;
            _map[Actions.Y] = Keys.D9;
            _map[Actions.L] = Keys.Q;
            _map[Actions.R] = Keys.E;
            _map[Actions.L2] = Keys.D7;
            _map[Actions.R2] = Keys.D8;
            _map[Actions.L3] = Keys.OemOpenBrackets;
            _map[Actions.R3] = Keys.OemCloseBrackets;
            _map[Actions.Start] = Keys.D0;
            _map[Actions.Select] = Keys.Back;
            _map[Actions.C] = Keys.D3;
            _map[Actions.MdX] = Keys.D7;
            _map[Actions.MdY] = Keys.D9;
            _map[Actions.MdZ] = Keys.D8;
            _map[Actions.MdMode] = Keys.OemPeriod;
            _map[Actions.StickUp] = Keys.OemSemicolon;
            _map[Actions.StickDown] = Keys.OemQuotes;
            _map[Actions.StickLeft] = Keys.Oemcomma;
            _map[Actions.StickRight] = Keys.OemPeriod;
            _map[Actions.Stick2Up] = Keys.OemPipe;
            _map[Actions.Stick2Down] = Keys.Oemtilde;
            _map[Actions.Stick2Left] = Keys.OemMinus;
            _map[Actions.Stick2Right] = Keys.Oemplus;
            /* 街机 2P：数字键 1/2/3/7/9 + 小键盘 0/1/2（避开方向 8/5/4/6 与 Start=0）。 */
            _map[Actions.Arc1] = Keys.D1;
            _map[Actions.Arc2] = Keys.D2;
            _map[Actions.Arc3] = Keys.D3;
            _map[Actions.Arc4] = Keys.D7;
            _map[Actions.Arc5] = Keys.D9;
            _map[Actions.Arc6] = Keys.NumPad0;
            _map[Actions.Arc7] = Keys.NumPad1;
            _map[Actions.Arc8] = Keys.NumPad2;
        }

        public static KeyBindingConfig CreateDefaultFor(string platformId, int player)
        {
            KeyBindingConfig c = CreateDefault();
            c.ResetGameFor(platformId, player);
            return c;
        }

        public static KeyBindingConfig CreateDefault()
        {
            KeyBindingConfig c = new KeyBindingConfig();
            c.Reset();
            return c;
        }

        public Keys Get(string id)
        {
            Keys k;
            if (_map.TryGetValue(id, out k))
            {
                return k;
            }
            return Keys.None;
        }

        public void Set(string id, Keys key)
        {
            _map[id] = key;
        }

        public KeyBindingConfig Clone()
        {
            KeyBindingConfig c = new KeyBindingConfig();
            foreach (KeyValuePair<string, Keys> kv in _map)
            {
                c._map[kv.Key] = kv.Value;
            }
            return c;
        }

        public int LibretroIdFor(Keys key)
        {
            return LibretroIdFor(key, null);
        }

        public int LibretroIdFor(Keys key, string platformId)
        {
            if (key == Keys.None) return -1;
            /* 只认这个机种真机手柄上存在的动作：旧配置里残留的 PSV L2=Q 之类不会再发按钮。 */
            string[] allowed = string.IsNullOrEmpty(platformId)
                ? Actions.All
                : Actions.GameActionsFor(platformId);
            for (int i = 0; i < allowed.Length; i++)
            {
                string id = allowed[i];
                int lid = Actions.LibretroIdFor(platformId, id);
                if (lid < 0) continue;
                if (Get(id) == key) return lid;
            }
            return -1;
        }

        /// <summary>物理键盘键 → 核心 RETRO_DEVICE_KEYBOARD 的 retro_key（目前 N-Gage 数字键）。</summary>
        public int CoreKeyFor(Keys key, string platformId)
        {
            if (key == Keys.None) return -1;
            string[] allowed = string.IsNullOrEmpty(platformId)
                ? Actions.All
                : Actions.GameActionsFor(platformId);
            for (int i = 0; i < allowed.Length; i++)
            {
                string id = allowed[i];
                int rk = Actions.CoreKeyFor(platformId, id);
                if (rk < 0) continue;
                if (Get(id) == key) return rk;
            }
            return -1;
        }

        /// <summary>
        /// 把旧配置文件对齐到当前真机布局（2026-12-06）：
        ///  · 机种没有的动作 → None（例如 PSV 的 l2/r2、GBA 的 l2/l3）；
        ///  · 机种有但旧文件漏掉/为 None 的动作 → 补该机种默认键（例如 PSV 的 l/r）。
        /// 只做一次迁移；之后用户手动清空的键不会再被覆盖（Save 后不再跑迁移）。
        /// </summary>
        public void NormalizeFor(string platformId, int player)
        {
            KeyBindingConfig def = CreateDefaultFor(platformId, player);
            string[] allowed = Actions.GameActionsFor(platformId, player);
            string[] allGame = new string[]
            {
                Actions.Up, Actions.Down, Actions.Left, Actions.Right,
                Actions.A, Actions.B, Actions.X, Actions.Y, Actions.L, Actions.R,
                Actions.L2, Actions.R2, Actions.L3, Actions.R3,
                Actions.Start, Actions.Select, Actions.C,
                Actions.MdX, Actions.MdY, Actions.MdZ, Actions.MdMode,
                Actions.Arc1, Actions.Arc2, Actions.Arc3, Actions.Arc4,
                Actions.Arc5, Actions.Arc6, Actions.Arc7, Actions.Arc8,
                Actions.Ng1, Actions.Ng2, Actions.Ng3, Actions.Ng4,
                Actions.Ng6, Actions.Ng8, Actions.Ng9
            };
            foreach (string id in allGame) NormalizeOne(id, allowed, def);
            foreach (string id in Actions.StickActions) NormalizeOne(id, allowed, def);
            foreach (string id in Actions.MotionAllActions) NormalizeOne(id, allowed, def);
        }

        private void NormalizeOne(string id, string[] allowed, KeyBindingConfig def)
        {
            if (Array.IndexOf(allowed, id) < 0)
            {
                _map[id] = Keys.None;
                return;
            }
            if (Get(id) == Keys.None && def.Get(id) != Keys.None) _map[id] = def.Get(id);
        }

        public static KeyBindingConfig Load(string path)
        {
            KeyBindingConfig c = CreateDefault();
            if (!File.Exists(path)) return c;

            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;

                int eq = line.IndexOf('=');
                if (eq <= 0) continue;

                string id = line.Substring(0, eq).Trim();
                string val = line.Substring(eq + 1).Trim();
                try
                {
                    c._map[id] = (Keys)Enum.Parse(typeof(Keys), val, true);
                }
                catch
                {
                }
            }
            return c;
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < Actions.All.Length; i++)
            {
                string id = Actions.All[i];
                sb.Append(id).Append('=').Append(Get(id).ToString()).Append('\n');
            }
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }

        public static string KeyName(Keys k)
        {
            if (k == Keys.None) return "(未设置)";

            string prefix = "";
            if ((k & Keys.Control) == Keys.Control) prefix += "Ctrl+";
            if ((k & Keys.Shift) == Keys.Shift) prefix += "Shift+";
            if ((k & Keys.Alt) == Keys.Alt) prefix += "Alt+";

            Keys code = k & Keys.KeyCode;
            if (code == Keys.Next) return "PageDown";
            if (code == Keys.Prior) return "PageUp";
            string name;
            switch (code)
            {
                case Keys.Space: name = "Space"; break;
                case Keys.Back: name = "Backspace"; break;
                case Keys.RShiftKey: name = "右 Shift"; break;
                case Keys.LShiftKey: name = "左 Shift"; break;
                case Keys.RControlKey: name = "右 Ctrl"; break;
                case Keys.LControlKey: name = "左 Ctrl"; break;
                case Keys.OemOpenBrackets: name = "["; break;
                case Keys.OemCloseBrackets: name = "]"; break;
                case Keys.OemMinus: name = "-"; break;
                case Keys.Oemplus: name = "="; break;
                case Keys.Oemcomma: name = ","; break;
                case Keys.OemPeriod: name = "."; break;
                case Keys.OemSemicolon: name = ";"; break;
                case Keys.OemQuotes: name = "'"; break;
                case Keys.OemPipe: name = "\\"; break;
                case Keys.Oemtilde: name = "~"; break;
                default: name = code.ToString(); break;
            }

            return prefix + name;
        }
    }
}
