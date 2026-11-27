using System;
using System.Diagnostics;
using System.Threading;

namespace RetroTool
{
    /// <summary>
    /// 联机冒烟测试：加载核心 + ROM，按毫秒级节奏跑一段时间，
    /// 便于两个进程同时存在、完成 TCP 握手。
    /// 用法：LinkProbe &lt;core.dll&gt; &lt;rom&gt; [seconds]
    /// 环境变量：RETROTOOL_LINK_MODE=host|join、RETROTOOL_LINK_PORT、RETROTOOL_LINK_ADDRESS
    /// </summary>
    internal static class LinkProbe
    {
        private static void Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("usage: LinkProbe <core.dll> <rom> [seconds]");
                return;
            }

            double seconds = 6.0;
            if (args.Length > 2)
            {
                double.TryParse(args[2], out seconds);
            }

            string mode = Environment.GetEnvironmentVariable("RETROTOOL_LINK_MODE");
            string port = Environment.GetEnvironmentVariable("RETROTOOL_LINK_PORT");
            string address = Environment.GetEnvironmentVariable("RETROTOOL_LINK_ADDRESS");

            LibretroCore core = new LibretroCore();
            core.UseAudio = false;
            core.CoreMessage += delegate(string text)
            {
                Console.WriteLine("[msg] " + text);
            };
            core.Load(args[0]);
            core.Init();

            if (!string.IsNullOrEmpty(mode))
            {
                core.SetCoreOption("retrotool_link_mode", mode);
            }
            if (!string.IsNullOrEmpty(port))
            {
                core.SetCoreOption("retrotool_link_port", port);
            }
            if (!string.IsNullOrEmpty(address))
            {
                core.SetCoreOption("retrotool_link_address", address);
            }

            if (!core.LoadGame(args[1]))
            {
                Console.WriteLine("[fail] load_game");
                return;
            }

            Console.WriteLine("[ok] loaded core=" + core.CoreName + " mode=" + mode + " port=" + port);

            Stopwatch sw = Stopwatch.StartNew();
            int frames = 0;
            while (sw.Elapsed.TotalSeconds < seconds)
            {
                core.Run();
                frames++;
                Thread.Sleep(2);
            }

            Console.WriteLine("[ok] ran " + frames + " frames in " + sw.Elapsed.TotalSeconds.ToString("0.0") + "s");
            core.Dispose();
        }
    }
}
