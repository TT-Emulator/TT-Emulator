using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace RetroTool
{
    /// <summary>
    /// 手柄能力探针（独立进程）：一口气回答"蓝牙下触摸板/六轴到底能不能读到"。
    ///
    /// 关键实验：先打印 SDL 报告的触摸板数/加速度/陀螺仪，然后**主动发一次 rumble+LED 输出报告**
    /// （DS5 在蓝牙下要靠这个才会切到"扩展报告"），再打印一次 —— 前后对比就能证明/否证
    /// "蓝牙必须先发输出报告才有触摸板+六轴"这个假设。
    ///
    /// 用法：PadCapsProbe.exe [秒数]
    ///   运行过程中：按一下触摸板、把手里转一转，工具会打印读到的触摸/六轴数据。
    /// </summary>
    internal static class PadCapsProbe
    {
        [DllImport("SDL2.dll")] private static extern int SDL_Init(uint flags);
        [DllImport("SDL2.dll")] private static extern void SDL_Quit();
        [DllImport("SDL2.dll")] private static extern int SDL_NumJoysticks();
        [DllImport("SDL2.dll")] private static extern IntPtr SDL_GameControllerOpen(int index);
        [DllImport("SDL2.dll")] private static extern IntPtr SDL_GameControllerName(IntPtr c);
        [DllImport("SDL2.dll")] private static extern void SDL_GameControllerUpdate();
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerHasSensor(IntPtr c, int type);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerSetSensorEnabled(IntPtr c, int type, int enabled);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerGetSensorData(IntPtr c, int type, float[] data, int count);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerGetNumTouchpads(IntPtr c);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerGetNumTouchpadFingers(IntPtr c, int touchpad);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerGetTouchpadFinger(IntPtr c, int touchpad, int finger, out byte state, out float x, out float y, out float pressure);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerRumble(IntPtr c, ushort low, ushort high, uint ms);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerSetLED(IntPtr c, byte r, byte g, byte b);

        private const uint SDL_INIT_GAMECONTROLLER = 0x00002000;
        private const int SDL_SENSOR_ACCEL = 1;
        private const int SDL_SENSOR_GYRO = 2;

        private static void Caps(IntPtr c, string when)
        {
            int touchpads = SDL_GameControllerGetNumTouchpads(c);
            int fingers = touchpads > 0 ? SDL_GameControllerGetNumTouchpadFingers(c, 0) : 0;
            bool acc = SDL_GameControllerHasSensor(c, SDL_SENSOR_ACCEL) == 1;
            bool gyro = SDL_GameControllerHasSensor(c, SDL_SENSOR_GYRO) == 1;
            Console.WriteLine(string.Format("[{0}] touchpads={1} fingers={2} accel={3} gyro={4}",
                when, touchpads, fingers, acc ? 1 : 0, gyro ? 1 : 0));
        }

        [STAThread]
        private static int Main(string[] args)
        {
            int secs = 8;
            if (args.Length > 0) int.TryParse(args[0], out secs);

            GamepadTransport.Info t = GamepadTransport.Detect();
            Console.WriteLine("连接方式=" + GamepadTransport.Describe(t.Kind)
                + " vid=" + t.VendorId.ToString("X4") + " pid=" + t.ProductId.ToString("X4"));
            if (!string.IsNullOrEmpty(t.Path)) Console.WriteLine("hid=" + t.Path);

            if (SDL_Init(SDL_INIT_GAMECONTROLLER) != 0) { Console.WriteLine("SDL_Init 失败"); return 1; }
            int n = SDL_NumJoysticks();
            Console.WriteLine("joysticks=" + n);
            if (n <= 0) { SDL_Quit(); return 2; }
            IntPtr c = SDL_GameControllerOpen(0);
            if (c == IntPtr.Zero) { Console.WriteLine("SDL_GameControllerOpen 失败"); SDL_Quit(); return 3; }
            Console.WriteLine("name=" + Marshal.PtrToStringAnsi(SDL_GameControllerName(c)));
            Caps(c, "打开后");

            /* 关键一步：发一次输出报告（rumble + LED），蓝牙 DS5 靠它切"扩展报告" */
            int rr = SDL_GameControllerRumble(c, 0, 0, 50);
            int rl = SDL_GameControllerSetLED(c, 0, 0, 255);
            Console.WriteLine("触发输出报告: rumble_ret=" + rr + " led_ret=" + rl);
            for (int i = 0; i < 30; i++) { SDL_GameControllerUpdate(); Thread.Sleep(20); }
            Caps(c, "发过输出报告后");

            if (SDL_GameControllerHasSensor(c, SDL_SENSOR_ACCEL) == 1) SDL_GameControllerSetSensorEnabled(c, SDL_SENSOR_ACCEL, 1);
            if (SDL_GameControllerHasSensor(c, SDL_SENSOR_GYRO) == 1) SDL_GameControllerSetSensorEnabled(c, SDL_SENSOR_GYRO, 1);

            Console.WriteLine("现在请：按一下触摸板、把手柄转一转（" + secs + " 秒）");
            DateTime end = DateTime.Now.AddSeconds(secs);
            int lastTouchpads = -1;
            bool sawTouch = false, sawMotion = false;
            float minX = 9f, maxX = -9f, minY = 9f, maxY = -9f;
            while (DateTime.Now < end)
            {
                SDL_GameControllerUpdate();
                int touchpads = SDL_GameControllerGetNumTouchpads(c);
                if (touchpads != lastTouchpads)
                {
                    lastTouchpads = touchpads;
                    Caps(c, "运行中变化");
                }
                if (touchpads > 0)
                {
                    byte state; float x, y, p;
                    if (SDL_GameControllerGetTouchpadFinger(c, 0, 0, out state, out x, out y, out p) == 0)
                    {
                        if (state != 0 || p > 0.01f)
                        {
                            Console.WriteLine(string.Format("  触摸: state={0} x={1:0.000} y={2:0.000} p={3:0.00}", state, x, y, p));
                            if (x < minX) minX = x; if (x > maxX) maxX = x;
                            if (y < minY) minY = y; if (y > maxY) maxY = y;
                            sawTouch = true;
                        }
                    }
                }
                float[] acc = new float[3];
                if (SDL_GameControllerHasSensor(c, SDL_SENSOR_ACCEL) == 1 &&
                    SDL_GameControllerGetSensorData(c, SDL_SENSOR_ACCEL, acc, 3) == 0)
                {
                    if (Math.Abs(acc[0]) > 0.5f || Math.Abs(acc[1]) > 0.5f || Math.Abs(acc[2]) > 0.5f)
                    {
                        Console.WriteLine(string.Format("  加速度: {0:0.00} {1:0.00} {2:0.00} m/s²", acc[0], acc[1], acc[2]));
                        sawMotion = true;
                    }
                }
                float[] gyro = new float[3];
                if (SDL_GameControllerHasSensor(c, SDL_SENSOR_GYRO) == 1 &&
                    SDL_GameControllerGetSensorData(c, SDL_SENSOR_GYRO, gyro, 3) == 0)
                {
                    if (Math.Abs(gyro[0]) > 0.2f || Math.Abs(gyro[1]) > 0.2f || Math.Abs(gyro[2]) > 0.2f)
                    {
                        Console.WriteLine(string.Format("  陀螺仪: {0:0.00} {1:0.00} {2:0.00} rad/s", gyro[0], gyro[1], gyro[2]));
                        sawMotion = true;
                    }
                }
                Thread.Sleep(16);
            }
            Console.WriteLine(string.Format("触摸原始范围: X=[{0:0.000},{1:0.000}] Y=[{2:0.000},{3:0.000}]（摸到四边时应该接近 0 和 1；差多少就是校准量）", minX, maxX, minY, maxY));
            Console.WriteLine("结论：触摸=" + (sawTouch ? "读到了" : "没读到") + " 六轴=" + (sawMotion ? "读到了" : "没读到"));
            SDL_Quit();
            return 0;
        }
    }
}
