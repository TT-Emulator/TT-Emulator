using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace RetroTool
{
    /// <summary>
    /// SDL 手柄轴读数探针（独立进程）：列出 SDL 认到的手柄，逐帧打印 6 个轴 + 按键位。
    /// 用途：判断"右摇杆无效"是 **SDL 根本没读到轴** 还是 前端/核心映射问题。
    /// 不写任何设置、不改游戏状态；可以与正在运行的游戏同时开（HID 读共享）。
    ///
    /// 用法：SdlAxisProbe.exe [秒数]
    /// </summary>
    internal static class SdlAxisProbe
    {
        [DllImport("SDL2.dll")] private static extern int SDL_Init(uint flags);
        [DllImport("SDL2.dll")] private static extern void SDL_Quit();
        [DllImport("SDL2.dll")] private static extern int SDL_NumJoysticks();
        [DllImport("SDL2.dll")] private static extern IntPtr SDL_GameControllerOpen(int index);
        [DllImport("SDL2.dll")] private static extern void SDL_GameControllerClose(IntPtr c);
        [DllImport("SDL2.dll")] private static extern void SDL_GameControllerUpdate();
        [DllImport("SDL2.dll")] private static extern short SDL_GameControllerGetAxis(IntPtr c, int axis);
        [DllImport("SDL2.dll")] private static extern int SDL_GameControllerGetButton(IntPtr c, int button);
        [DllImport("SDL2.dll")] private static extern IntPtr SDL_GameControllerName(IntPtr c);
        [DllImport("SDL2.dll")] private static extern IntPtr SDL_GetError();

        private const uint SDL_INIT_GAMECONTROLLER = 0x00002000;

        [STAThread]
        private static int Main(string[] args)
        {
            int secs = 10;
            if (args.Length > 0) int.TryParse(args[0], out secs);
            if (SDL_Init(SDL_INIT_GAMECONTROLLER) != 0)
            {
                Console.WriteLine("SDL_Init failed: " + Marshal.PtrToStringAnsi(SDL_GetError()));
                return 1;
            }
            int n = SDL_NumJoysticks();
            Console.WriteLine("joysticks=" + n);
            if (n <= 0) { SDL_Quit(); return 2; }
            IntPtr c = SDL_GameControllerOpen(0);
            if (c == IntPtr.Zero)
            {
                Console.WriteLine("open failed: " + Marshal.PtrToStringAnsi(SDL_GetError()));
                SDL_Quit();
                return 3;
            }
            Console.WriteLine("name=" + Marshal.PtrToStringAnsi(SDL_GameControllerName(c)));
            Console.WriteLine("axis: LX LY RX RY LT RT (原始 SDL 值 -32768..32767)");
            DateTime end = DateTime.Now.AddSeconds(secs);
            short maxRx = 0, minRx = 0, maxRy = 0, minRy = 0;
            int frames = 0;
            StringBuilder line = new StringBuilder();
            while (DateTime.Now < end)
            {
                SDL_GameControllerUpdate();
                short ax0 = SDL_GameControllerGetAxis(c, 0), ax1 = SDL_GameControllerGetAxis(c, 1);
                short ax2 = SDL_GameControllerGetAxis(c, 2), ax3 = SDL_GameControllerGetAxis(c, 3);
                short ax4 = SDL_GameControllerGetAxis(c, 4), ax5 = SDL_GameControllerGetAxis(c, 5);
                if (ax2 > maxRx) maxRx = ax2;
                if (ax2 < minRx) minRx = ax2;
                if (ax3 > maxRy) maxRy = ax3;
                if (ax3 < minRy) minRy = ax3;
                frames++;
                /* 每 10 帧打一行，别刷屏 */
                if (frames % 10 == 0)
                {
                    line.Clear();
                    line.Append(string.Format("{0,6} {1,6} {2,6} {3,6} {4,4} {5,4}", ax0, ax1, ax2, ax3, ax4, ax5));
                    Console.WriteLine(line.ToString());
                }
                Thread.Sleep(16);
            }
            Console.WriteLine(string.Format("frames={0} RX range=[{1},{2}] RY range=[{3},{4}]",
                frames, minRx, maxRx, minRy, maxRy));
            SDL_GameControllerClose(c);
            SDL_Quit();
            return 0;
        }
    }
}
