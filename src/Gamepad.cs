using System;
using System.Runtime.InteropServices;

namespace RetroTool
{
    /// <summary>
    /// Xbox 兼容手柄（XInput）：轮询按键/摇杆。
    /// 摇杆映射到十字键时只取“明显占优”的那个方向，稍微偏一点不会误触另一个方向；
    /// 原生支持摇杆的机种（3DS 圆盘摇杆）直接走模拟量。
    /// </summary>
    internal static class Gamepad
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct XINPUT_GAMEPAD
        {
            public ushort wButtons;
            public byte bLeftTrigger;
            public byte bRightTrigger;
            public short sThumbLX;
            public short sThumbLY;
            public short sThumbRX;
            public short sThumbRY;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct XINPUT_STATE
        {
            public uint dwPacketNumber;
            public XINPUT_GAMEPAD Gamepad;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct XINPUT_VIBRATION
        {
            public ushort wLeftMotorSpeed;
            public ushort wRightMotorSpeed;
        }

        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
        private static extern int XInputGetState14(int index, out XINPUT_STATE state);

        [DllImport("xinput1_3.dll", EntryPoint = "XInputGetState")]
        private static extern int XInputGetState13(int index, out XINPUT_STATE state);

        [DllImport("xinput1_4.dll", EntryPoint = "XInputSetState")]
        private static extern int XInputSetState14(int index, ref XINPUT_VIBRATION vibration);

        [DllImport("xinput1_3.dll", EntryPoint = "XInputSetState")]
        private static extern int XInputSetState13(int index, ref XINPUT_VIBRATION vibration);

        public const ushort DPadUp = 0x0001;
        public const ushort DPadDown = 0x0002;
        public const ushort DPadLeft = 0x0004;
        public const ushort DPadRight = 0x0008;
        public const ushort Start = 0x0010;
        public const ushort Back = 0x0020;
        public const ushort LeftThumb = 0x0040;
        public const ushort RightThumb = 0x0080;
        public const ushort LeftShoulder = 0x0100;
        public const ushort RightShoulder = 0x0200;
        public const ushort A = 0x1000;
        public const ushort B = 0x2000;
        public const ushort X = 0x4000;
        public const ushort Y = 0x8000;

        /// <summary>摇杆死区：低于这个值视为没推。</summary>
        public const float DeadZone = 0.38f;
        /// <summary>主方向必须比另一轴大这么多倍，才算“明确的单方向”，避免斜推误触。</summary>
        public const float Dominance = 1.45f;
        /// <summary>扳机按下的阈值。</summary>
        public const byte TriggerThreshold = 96;

        public sealed class State
        {
            public bool Connected;
            public ushort Buttons;
            public float LX, LY, RX, RY;
            public byte LT, RT;
            /// <summary>触摸板被按下（DualSense/DS4 的触摸板 click，SDL 按钮 20）。</summary>
            public bool TouchpadClick;
        }

        public static State Poll()
        {
            return Poll(0);
        }

        /// <summary>index 0 = 1P 手柄，index 1 = 2P 手柄（XInput 编号）。</summary>
        public static State Poll(int index)
        {
            Gamepad.State sdlState;
            if (SdlInput.Poll(index, out sdlState)) return sdlState;
            return PollXInput(index);
        }

        private static State PollXInput(int index)
        {
            State s = new State();
            XINPUT_STATE raw;
            int rc;
            try { rc = XInputGetState14(index, out raw); }
            catch (DllNotFoundException)
            {
                try { rc = XInputGetState13(index, out raw); }
                catch { return s; }
            }
            catch { return s; }
            if (rc != 0) return s;
            s.Connected = true;
            s.Buttons = raw.Gamepad.wButtons;
            s.LX = raw.Gamepad.sThumbLX / 32767f;
            s.LY = raw.Gamepad.sThumbLY / 32767f;
            s.RX = raw.Gamepad.sThumbRX / 32767f;
            s.RY = raw.Gamepad.sThumbRY / 32767f;
            s.LT = raw.Gamepad.bLeftTrigger;
            s.RT = raw.Gamepad.bRightTrigger;
            return s;
        }

        /// <summary>设置 XInput 手柄震动；left=强马达，right=弱马达。返回 false 表示未连接/失败。</summary>
        public static bool SetVibration(int index, ushort left, ushort right)
        {
            if (SdlInput.Available && SdlInput.SetRumble(index, left, right)) return true;
            XINPUT_VIBRATION v = new XINPUT_VIBRATION { wLeftMotorSpeed = left, wRightMotorSpeed = right };
            try { return XInputSetState14(index, ref v) == 0; }
            catch (DllNotFoundException)
            {
                try { return XInputSetState13(index, ref v) == 0; }
                catch { return false; }
            }
            catch { return false; }
        }

        /// 返回 false 表示在死区/方向不明确（此时四个方向都不按）。
        /// </summary>
        /// <summary>Left stick to D-pad direction (dominant axis only).</summary>
        public static bool StickToDPad(float x, float y, out bool up, out bool down, out bool left, out bool right)
        {
            up = down = left = right = false;
            float ax = Math.Abs(x);
            float ay = Math.Abs(y);
            if (Math.Max(ax, ay) < DeadZone) return false;
            if (ax >= ay * Dominance)
            {
                if (x > 0) right = true; else left = true;
                return true;
            }
            if (ay >= ax * Dominance)
            {
                if (y > 0) down = true; else up = true;
                return true;
            }
            /* 只有接近 45°（两轴差不多大）才认成斜向；轻微偏斜仍只算主方向。 */
            if (ax >= DeadZone * 0.7f && ay >= DeadZone * 0.7f)
            {
                if (x > 0) right = true; else left = true;
                if (y > 0) down = true; else up = true;
                return true;
            }
            return false;
        }

        /// <summary>该机种是否有原生摇杆（3DS 圆盘摇杆 / PSP 滑杆 / N64 控制杆 / NGC 摇杆）。</summary>
        public static bool GetMotion(int index, out float ax, out float ay, out float az,
            out float gx, out float gy, out float gz)
        {
            return SdlInput.GetMotion(index, out ax, out ay, out az, out gx, out gy, out gz);
        }

        public static bool GetTouchpad(int index, out float x, out float y, out bool down)
        {
            return SdlInput.GetTouchpad(index, out x, out y, out down);
        }

        /// <summary>灯条颜色（DualSense/DS4）；不支持的手柄静默失败。</summary>
        public static bool SetLed(int index, byte r, byte g, byte b)
        {
            return SdlInput.SetLed(index, r, g, b);
        }

        public static bool HasNativeAnalog(RetroPlatform platform)
        {
            return platform == RetroPlatform.ThreeDS || platform == RetroPlatform.PSP ||
                platform == RetroPlatform.PS || platform == RetroPlatform.N64 ||
                platform == RetroPlatform.GameCube || platform == RetroPlatform.Wii ||
                platform == RetroPlatform.PS2 || platform == RetroPlatform.Xbox ||
                platform == RetroPlatform.PS3 || platform == RetroPlatform.Xbox360 ||
                platform == RetroPlatform.PSV || platform == RetroPlatform.WiiU ||
                platform == RetroPlatform.Dreamcast;
        }
    }
}
