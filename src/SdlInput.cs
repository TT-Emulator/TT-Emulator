using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace RetroTool
{
    /// <summary>
    /// SDL2 手柄后端：统一按键/摇杆/扳机、6 轴传感器、触摸板、震动。
    /// 主程序优先用它；SDL 不可用或没手柄时回退 XInput。
    /// </summary>
    internal static class SdlInput
    {
        private const uint SDL_INIT_GAMECONTROLLER = 0x00002000;
        private const int SDL_SENSOR_ACCEL = 1;
        private const int SDL_SENSOR_GYRO = 2;

        [DllImport("SDL2.dll")] private static extern int SDL_Init(uint flags);
        [DllImport("SDL2.dll")] private static extern int SDL_NumJoysticks();
        [DllImport("SDL2.dll")] private static extern int SDL_IsGameController(int index);
        [DllImport("SDL2.dll")] private static extern IntPtr SDL_GameControllerOpen(int index);
        [DllImport("SDL2.dll")] private static extern void SDL_GameControllerClose(IntPtr c);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerGetAttached(IntPtr c);
        [DllImport("SDL2.dll")] private static extern byte SDL_GameControllerGetButton(IntPtr c, int button);
        [DllImport("SDL2.dll")] private static extern short SDL_GameControllerGetAxis(IntPtr c, int axis);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerHasSensor(IntPtr c, int type);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerSetSensorEnabled(IntPtr c, int type, int enabled);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerGetSensorData(IntPtr c, int type, float[] data, int count);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerSetLED(IntPtr c, byte r, byte g, byte b);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerGetNumTouchpads(IntPtr c);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerGetTouchpadFinger(IntPtr c, int touchpad, int finger,
            out byte state, out float x, out float y, out float pressure);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerRumble(IntPtr c, ushort low, ushort high, uint ms);
        [DllImport("user32.dll")] private static extern uint GetGuiResources(IntPtr hProcess, uint uiFlags);
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
        private static uint UserObjects() { return GetGuiResources(GetCurrentProcess(), 1); }

        /// <summary>当前进程的 USER 对象数（诊断句柄泄漏用；每个进程上限 10000）。</summary>
        internal static uint UserObjectCount() { return UserObjects(); }
        [DllImport("SDL2.dll")] private static extern void SDL_GameControllerUpdate();
        [DllImport("SDL2.dll")] private static extern void SDL_Quit();

        private static bool _triedInit;
        private static bool _ok;
        private static readonly Dictionary<int, IntPtr> _handles = new Dictionary<int, IntPtr>();

        internal static bool Available
        {
            get
            {
                EnsureInit();
                return _ok;
            }
        }

        private static void EnsureInit()
        {
            if (_triedInit) return;
            _triedInit = true;
            try
            {
                _ok = SDL_Init(SDL_INIT_GAMECONTROLLER) == 0;
            }
            catch
            {
                _ok = false;
            }
        }

        private static IntPtr Handle(int index)
        {
            EnsureInit();
            if (!_ok || index < 0) return IntPtr.Zero;
            IntPtr h;
            if (_handles.TryGetValue(index, out h) && h != IntPtr.Zero)
            {
                /* 手柄掉线/重连（USB 拔插、蓝牙切换）后旧句柄会变成"挂着但没数据"，
                   以前会一直读它 → 整局手柄都没反应。这里检查 attached，失效就重开。 */
                if (SDL_GameControllerGetAttached(h) != 0) return h;
                try { SDL_GameControllerClose(h); } catch { }
                _handles.Remove(index);
            }
            int count = SDL_NumJoysticks();
            if (index >= count) return IntPtr.Zero;
            if (SDL_IsGameController(index) != 1) return IntPtr.Zero;
            h = SDL_GameControllerOpen(index);
            if (h == IntPtr.Zero) return IntPtr.Zero;
            _handles[index] = h;
            /* 蓝牙下 DualSense 的关键一步：主机必须先发一次输出报告（rumble/LED），
               手柄才会切到"扩展报告"模式；不开这一步，输入报告里根本没有触摸板和六轴
               （用户实测：有线正常，切蓝牙后按键/摇杆正常但触摸板+六轴全失效）。 */
            try { SDL_GameControllerRumble(h, 0, 0, 100); } catch { }
            try { SDL_GameControllerSetLED(h, 0, 0, 255); } catch { }
            // 有传感器就打开（3DS/Wii/WiiU 核心会查询）
            if (SDL_GameControllerHasSensor(h, SDL_SENSOR_ACCEL) == 1) SDL_GameControllerSetSensorEnabled(h, SDL_SENSOR_ACCEL, 1);
            if (SDL_GameControllerHasSensor(h, SDL_SENSOR_GYRO) == 1) SDL_GameControllerSetSensorEnabled(h, SDL_SENSOR_GYRO, 1);
            return h;
        }

        /// <summary>
        /// 蓝牙下传感器/触摸板可能"晚一点才出现"：打开时 HasSensor 还是 0，切到扩展报告后才有。
        /// 每秒调一次（很便宜），一旦发现有了就立刻使能，避免整局六轴都死。
        /// </summary>
        internal static void RefreshSensors(int index)
        {
            IntPtr h = Handle(index);
            if (h == IntPtr.Zero) return;
            try
            {
                if (SDL_GameControllerHasSensor(h, SDL_SENSOR_ACCEL) == 1) SDL_GameControllerSetSensorEnabled(h, SDL_SENSOR_ACCEL, 1);
                if (SDL_GameControllerHasSensor(h, SDL_SENSOR_GYRO) == 1) SDL_GameControllerSetSensorEnabled(h, SDL_SENSOR_GYRO, 1);
            }
            catch { }
        }

        /// <summary>诊断：这个手柄 SDL 认得哪些能力（触摸板/加速度/陀螺仪）。给 bt-check 与日志用。</summary>
        internal static string Describe(int index)
        {
            IntPtr h = Handle(index);
            if (h == IntPtr.Zero) return "no-handle";
            try
            {
                int touchpads = SDL_GameControllerGetNumTouchpads(h);
                bool acc = SDL_GameControllerHasSensor(h, SDL_SENSOR_ACCEL) == 1;
                bool gyro = SDL_GameControllerHasSensor(h, SDL_SENSOR_GYRO) == 1;
                return "touchpads=" + touchpads + " accel=" + (acc ? 1 : 0) + " gyro=" + (gyro ? 1 : 0);
            }
            catch
            {
                return "describe-failed";
            }
        }

        internal static bool Poll(int index, out Gamepad.State state)
        {
            state = new Gamepad.State();
            IntPtr h = Handle(index);
            if (h == IntPtr.Zero) return false;
            SDL_GameControllerUpdate();

            ushort b = 0;
            if (SDL_GameControllerGetButton(h, 0) != 0) b |= Gamepad.A;          // A
            if (SDL_GameControllerGetButton(h, 1) != 0) b |= Gamepad.B;          // B
            if (SDL_GameControllerGetButton(h, 2) != 0) b |= Gamepad.X;          // X
            if (SDL_GameControllerGetButton(h, 3) != 0) b |= Gamepad.Y;          // Y
            if (SDL_GameControllerGetButton(h, 4) != 0) b |= Gamepad.Back;
            if (SDL_GameControllerGetButton(h, 6) != 0) b |= Gamepad.Start;
            if (SDL_GameControllerGetButton(h, 7) != 0) b |= Gamepad.LeftThumb;
            if (SDL_GameControllerGetButton(h, 8) != 0) b |= Gamepad.RightThumb;
            if (SDL_GameControllerGetButton(h, 9) != 0) b |= Gamepad.LeftShoulder;
            if (SDL_GameControllerGetButton(h, 10) != 0) b |= Gamepad.RightShoulder;
            if (SDL_GameControllerGetButton(h, 11) != 0) b |= Gamepad.DPadUp;
            if (SDL_GameControllerGetButton(h, 12) != 0) b |= Gamepad.DPadDown;
            if (SDL_GameControllerGetButton(h, 13) != 0) b |= Gamepad.DPadLeft;
            if (SDL_GameControllerGetButton(h, 14) != 0) b |= Gamepad.DPadRight;

            float lx = SDL_GameControllerGetAxis(h, 0) / 32767f;
            float ly = -SDL_GameControllerGetAxis(h, 1) / 32767f;
            float rx = SDL_GameControllerGetAxis(h, 2) / 32767f;
            float ry = -SDL_GameControllerGetAxis(h, 3) / 32767f;
            byte lt = (byte)Math.Max(0, Math.Min(255, Math.Max(0, (int)SDL_GameControllerGetAxis(h, 4)) * 255 / 32767));
            byte rt = (byte)Math.Max(0, Math.Min(255, Math.Max(0, (int)SDL_GameControllerGetAxis(h, 5)) * 255 / 32767));

            state.Connected = true;
            state.Buttons = b;
            state.LX = lx; state.LY = ly;
            state.RX = rx; state.RY = ry;
            state.LT = lt; state.RT = rt;
            /* 触摸板 click（DualSense/DS4）：SDL 的按钮 20，不占 Buttons 的位。 */
            state.TouchpadClick = SDL_GameControllerGetButton(h, 20) != 0;
            return true;
        }

        internal static bool SetRumble(int index, ushort left, ushort right)
        {
            IntPtr h = Handle(index);
            if (h == IntPtr.Zero) return false;
            try
            {
                return SDL_GameControllerRumble(h, left, right, 100) == 0;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>灯条（DualSense/DS4）：玩家配色，纯装饰，SDLError 时静默返回 false。</summary>
        internal static bool SetLed(int index, byte r, byte g, byte b)
        {
            IntPtr h = Handle(index);
            if (h == IntPtr.Zero) return false;
            try
            {
                return SDL_GameControllerSetLED(h, r, g, b) == 0;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>取 6 轴：加速度单位 m/s²（SDL 原生），陀螺仪 rad/s。返回 false 表示该手柄没有传感器。</summary>
        internal static bool GetMotion(int index, out float ax, out float ay, out float az, out float gx, out float gy, out float gz)
        {
            ax = ay = az = gx = gy = gz = 0f;
            IntPtr h = Handle(index);
            if (h == IntPtr.Zero) return false;
            bool hasAcc = SDL_GameControllerHasSensor(h, SDL_SENSOR_ACCEL) == 1;
            bool hasGyro = SDL_GameControllerHasSensor(h, SDL_SENSOR_GYRO) == 1;
            if (hasAcc)
            {
                float[] a = new float[3];
                if (SDL_GameControllerGetSensorData(h, SDL_SENSOR_ACCEL, a, 3) == 0)
                {
                    ax = a[0]; ay = a[1]; az = a[2];
                }
            }
            if (hasGyro)
            {
                float[] g = new float[3];
                if (SDL_GameControllerGetSensorData(h, SDL_SENSOR_GYRO, g, 3) == 0)
                {
                    gx = g[0]; gy = g[1]; gz = g[2];
                }
            }
            return hasAcc || hasGyro;
        }

        /// <summary>触摸板：归一化 0..1，down=按下/有手指。返回 false 表示该手柄没有触摸板。</summary>
        internal static bool GetTouchpad(int index, out float x, out float y, out bool down)
        {
            x = y = 0f;
            down = false;
            IntPtr h = Handle(index);
            if (h == IntPtr.Zero) return false;
            if (SDL_GameControllerGetNumTouchpads(h) <= 0) return false;
            byte state;
            float px, py, pressure;
            if (SDL_GameControllerGetTouchpadFinger(h, 0, 0, out state, out px, out py, out pressure) != 0) return false;
            x = px; y = py;
            down = state != 0 || pressure > 0.01f;
            return true;
        }
    }
}
