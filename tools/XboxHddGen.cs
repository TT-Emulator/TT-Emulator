using System;
using System.Drawing;
using System.IO;
using System.Threading;

namespace RetroTool
{
    /// <summary>
    /// Xbox 硬盘镜像生成/压缩器（2026-11-30）。由 RetroTool 设置页以**子进程**调用，
    /// 避免在已经载入核心的进程里再 LoadLibrary xemu。
    ///
    /// 用法：
    ///   XboxHddGen &lt;core.dll&gt; &lt;systemDir&gt; &lt;hddPath&gt; dashboard
    ///       在 hddPath 不存在时让核心写出自带的官方 Dashboard 镜像
    ///       （8 GB 虚拟容量，实际约 1.6 MB；DoA3 实测可启动 59.9fps）。
    ///   XboxHddGen &lt;core.dll&gt; &lt;systemDir&gt; &lt;hddPath&gt; trim
    ///       打开现有镜像 → 让核心在关游戏时清空缓存分区 X/Y/Z 并重写镜像
    ///       （实测 985 MB → 5.4 MB；Dashboard 与 C/E 存档保留）。
    ///   XboxHddGen &lt;core.dll&gt; &lt;systemDir&gt; &lt;hddPath&gt; blank [sizeGB]
    ///       写一个空白 qcow2（未格式化，需自备 Dashboard 才能启动）。
    /// </summary>
    internal static class XboxHddGen
    {
        private static int Main(string[] args)
        {
            if (args.Length < 4)
            {
                Console.WriteLine("usage: XboxHddGen <core.dll> <systemDir> <hddPath> <dashboard|trim|blank> [sizeGB]");
                return 2;
            }
            string corePath = args[0];
            string systemDir = args[1];
            string hddPath = args[2];
            string mode = args[3].ToLowerInvariant();

            try
            {
                if (mode == "blank")
                {
                    double gb = 8;
                    if (args.Length >= 5) double.TryParse(args[4], out gb);
                    Qcow2Image.CreateBlank(hddPath, (long)(gb * 1024 * 1024 * 1024));
                    Qcow2Info bi = Qcow2Image.Inspect(hddPath);
                    Console.WriteLine("[blank] ok path=" + hddPath + " virtual=" + bi.VirtualSize + " file=" + bi.FileSize);
                    return bi.Valid ? 0 : 3;
                }
                if (mode != "dashboard" && mode != "trim")
                {
                    Console.WriteLine("[fail] unknown mode " + mode);
                    return 2;
                }
                if (mode == "trim" && !File.Exists(hddPath))
                {
                    Console.WriteLine("[fail] trim: image not found " + hddPath);
                    return 2;
                }
                if (mode == "dashboard" && File.Exists(hddPath))
                {
                    Console.WriteLine("[fail] dashboard: target already exists " + hddPath);
                    return 2;
                }

                long before = File.Exists(hddPath) ? new FileInfo(hddPath).Length : -1;

                LibretroCore core = new LibretroCore();
                core.UseAudio = false;
                core.CoreMessage += delegate(string text) { Console.WriteLine("[msg] " + text); };
                core.SystemDirectory = systemDir;
                core.Load(corePath);
                core.SetCoreOption("xemu_renderer", "opengl");
                core.SetCoreOption("xemu_hdd_path", hddPath);
                core.SetCoreOption("xemu_skip_boot_anim", "enabled");
                core.SetCoreOption("xemu_avpack", "hdtv");
                core.SetCoreOption("xemu_video_aspect", "4:3");
                core.SetCoreOption("xemu_hdd_trim", mode == "trim" ? "enabled" : "disabled");
                if (mode == "trim") core.SetCoreOption("xemu_eeprom_path", Path.Combine(systemDir, "xbox_eeprom.bin"));
                core.Init();
                Console.WriteLine("[ok] core init, mode=" + mode);

                if (!core.LoadNoGame())
                {
                    Console.WriteLine("[fail] load_game(null) returned false");
                    core.Dispose();
                    return 3;
                }
                Console.WriteLine("[ok] boot empty tray");
                if (mode == "dashboard")
                {
                    /* 核心在 load_game 时写出镜像；再跑几帧确认没有后续写入，避免拿着半个文件。 */
                    DateTime deadline = DateTime.UtcNow.AddSeconds(30);
                    DateTime next = DateTime.UtcNow.AddMilliseconds(250);
                    long lastLen = -1;
                    int stable = 0;
                    while (DateTime.UtcNow < deadline)
                    {
                        core.Run();
                        if (DateTime.UtcNow >= next)
                        {
                            next = DateTime.UtcNow.AddMilliseconds(250);
                            long len = File.Exists(hddPath) ? new FileInfo(hddPath).Length : -1;
                            if (len > 0 && len == lastLen) ++stable; else stable = 0;
                            lastLen = len;
                            if (stable >= 4) break;
                        }
                        Thread.Sleep(1);
                    }
                }
                else
                {
                    /* trim：让核心跑几秒再正常 Dispose（trim 在关游戏时执行）。 */
                    DateTime end = DateTime.UtcNow.AddSeconds(4);
                    while (DateTime.UtcNow < end)
                    {
                        core.Run();
                        Thread.Sleep(1);
                    }
                }
                core.Dispose();
                Console.WriteLine("[ok] core disposed");

                foreach (string leftover in new[] { hddPath + ".trim", hddPath + ".untrimmed" })
                {
                    if (File.Exists(leftover))
                    {
                        Console.WriteLine("[warn] leftover " + leftover + " size=" + new FileInfo(leftover).Length);
                    }
                }

                long after = File.Exists(hddPath) ? new FileInfo(hddPath).Length : -1;
                Qcow2Info info = Qcow2Image.Inspect(hddPath);
                Console.WriteLine("[out] mode=" + mode + " before=" + before + " after=" + after +
                    " virtual=" + info.VirtualSize + " valid=" + info.Valid);
                bool ok = File.Exists(hddPath) && info.Valid &&
                    (mode == "trim" ? after > 0 : after > 0);
                if (!ok) Console.WriteLine("[fail] output not a usable qcow2");
                return ok ? 0 : 3;
            }
            catch (Exception ex)
            {
                Console.WriteLine("[fail] " + ex);
                return 3;
            }
        }
    }
}
