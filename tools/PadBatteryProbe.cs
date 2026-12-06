using System;
using System.Runtime.InteropServices;

namespace RetroTool
{
    /// <summary>手柄电量探针：走 SDL 的 SDL_JoystickCurrentPowerLevel（USB/蓝牙都支持）。</summary>
    internal static class PadBatteryProbe
    {
        [DllImport("SDL2.dll")] private static extern int SDL_Init(uint flags);
        [DllImport("SDL2.dll")] private static extern int SDL_NumJoysticks();
        [DllImport("SDL2.dll")] private static extern IntPtr SDL_GameControllerOpen(int index);
        [DllImport("SDL2.dll")] private static extern IntPtr SDL_GameControllerGetJoystick(IntPtr c);
        [DllImport("SDL2.dll")] private static extern int SDL_JoystickCurrentPowerLevel(IntPtr j);
        [DllImport("SDL2.dll")] private static extern IntPtr SDL_GameControllerName(IntPtr c);
        [DllImport("SDL2.dll")] private static extern void SDL_Quit();

        private static string LevelName(int v)
        {
            switch (v)
            {
                case 0: return "空 (EMPTY)";
                case 1: return "低 (LOW)";
                case 2: return "中 (MEDIUM)";
                case 3: return "满 (FULL)";
                case 4: return "有线供电 (WIRED)";
                case 5: return "最大 (MAX)";
                default: return "未知 (" + v + ")";
            }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            int secs = 5;
            if (args.Length > 0) int.TryParse(args[0], out secs);
            if (SDL_Init(0x00002000 /*GAMECONTROLLER*/) != 0) { Console.WriteLine("SDL_Init 失败"); return 1; }
            if (SDL_NumJoysticks() <= 0) { Console.WriteLine("没有手柄"); SDL_Quit(); return 2; }
            IntPtr c = SDL_GameControllerOpen(0);
            if (c == IntPtr.Zero) { Console.WriteLine("打不开手柄"); SDL_Quit(); return 3; }
            Console.WriteLine("手柄=" + Marshal.PtrToStringAnsi(SDL_GameControllerName(c)));
            IntPtr j = SDL_GameControllerGetJoystick(c);
            int last = -999;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < secs)
            {
                int lvl = SDL_JoystickCurrentPowerLevel(j);
                if (lvl != last)
                {
                    Console.WriteLine(string.Format("  {0:0.0}s 电量={1}", sw.Elapsed.TotalSeconds, LevelName(lvl)));
                    last = lvl;
                }
                System.Threading.Thread.Sleep(300);
            }
            SDL_Quit();
            return 0;
        }
    }
}
