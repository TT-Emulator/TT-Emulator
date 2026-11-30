using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace RetroTool
{
    /// <summary>用 SDL2 打开第一个手柄，打印 6 轴传感器（加速度/陀螺仪）读数。</summary>
    internal static class SdlSensorProbe
    {
        private const uint SDL_INIT_GAMECONTROLLER = 0x00002000;
        private const int SDL_SENSOR_ACCEL = 1;
        private const int SDL_SENSOR_GYRO = 2;

        [DllImport("SDL2.dll")]
        private static extern int SDL_Init(uint flags);

        [DllImport("SDL2.dll")]
        private static extern int SDL_NumJoysticks();

        [DllImport("SDL2.dll", CharSet = CharSet.Ansi)]
        private static extern IntPtr SDL_GameControllerOpen(int joystickIndex);

        [DllImport("SDL2.dll", CharSet = CharSet.Ansi)]
        private static extern IntPtr SDL_GameControllerName(IntPtr controller);

        [DllImport("SDL2.dll")]
        private static extern int SDL_GameControllerHasSensor(IntPtr controller, int type);

        [DllImport("SDL2.dll")]
        private static extern int SDL_GameControllerSetSensorEnabled(IntPtr controller, int type, int enabled);

        [DllImport("SDL2.dll")]
        private static extern int SDL_GameControllerGetSensorData(IntPtr controller, int type, float[] data, int numValues);

        [DllImport("SDL2.dll")]
        private static extern float SDL_GameControllerGetSensorDataRate(IntPtr controller, int type);

        [DllImport("SDL2.dll")]
        private static extern void SDL_GameControllerUpdate();

        [DllImport("SDL2.dll")]
        private static extern void SDL_Quit();

        private static void Main(string[] args)
        {
            int secs = 10;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--secs") int.TryParse(args[i + 1], out secs);
            }
            if (SDL_Init(SDL_INIT_GAMECONTROLLER) != 0)
            {
                Console.WriteLine("SDL_Init failed");
                return;
            }
            int n = SDL_NumJoysticks();
            Console.WriteLine("joysticks=" + n);
            IntPtr c = SDL_GameControllerOpen(0);
            Console.WriteLine("open ptr=" + c);
            if (c == IntPtr.Zero)
            {
                Console.WriteLine("no controller");
                SDL_Quit();
                return;
            }
            Console.WriteLine("name=" + Marshal.PtrToStringAnsi(SDL_GameControllerName(c)));
            bool hasAccel = SDL_GameControllerHasSensor(c, SDL_SENSOR_ACCEL) == 1;
            bool hasGyro = SDL_GameControllerHasSensor(c, SDL_SENSOR_GYRO) == 1;
            Console.WriteLine("accel=" + hasAccel + " gyro=" + hasGyro);
            if (hasAccel) SDL_GameControllerSetSensorEnabled(c, SDL_SENSOR_ACCEL, 1);
            if (hasGyro) SDL_GameControllerSetSensorEnabled(c, SDL_SENSOR_GYRO, 1);
            float[] accel = new float[3];
            float[] gyro = new float[3];
            for (int t = 0; t < secs * 5; t++)
            {
                SDL_GameControllerUpdate();
                Thread.Sleep(200);
                string line = "t=" + (t * 0.2).ToString("0.0") + "s";
                if (hasAccel && SDL_GameControllerGetSensorData(c, SDL_SENSOR_ACCEL, accel, 3) == 0)
                {
                    line += string.Format(" acc=({0:0.000},{1:0.000},{2:0.000}) rate={3:0.0}Hz",
                        accel[0], accel[1], accel[2], SDL_GameControllerGetSensorDataRate(c, SDL_SENSOR_ACCEL));
                }
                if (hasGyro && SDL_GameControllerGetSensorData(c, SDL_SENSOR_GYRO, gyro, 3) == 0)
                {
                    line += string.Format(" gyro=({0:0.000},{1:0.000},{2:0.000}) rate={3:0.0}Hz",
                        gyro[0], gyro[1], gyro[2], SDL_GameControllerGetSensorDataRate(c, SDL_SENSOR_GYRO));
                }
                Console.WriteLine(line);
            }
            SDL_Quit();
        }
    }
}
