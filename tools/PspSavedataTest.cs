using System;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// PSP 存档（memstick SAVEDATA）可复现验收：
    ///   1) 起 savedata.elf，按 ×（libretro B）走“保存”对话框 → 应写出 PSP\SAVEDATA\*\DATA.BIN 等；
    ///   2) 关掉核心，用同一个存档目录重新起一个核心，按 ○（libretro A）走“读取”对话框；
    ///   3) 文件应还在且不被覆盖，核心仍在跑、画面 480×272。
    /// 用法：PspSavedataTest.exe &lt;core.dll&gt; &lt;savedata.elf&gt; [saveDir]
    /// </summary>
    internal static class PspSavedataTest
    {
        private static readonly StringBuilder Log = new StringBuilder();
        private static int _fail;

        private static void Check(bool ok, string what)
        {
            Log.AppendLine((ok ? "[ok] " : "[FAIL] ") + what);
            if (!ok) _fail++;
        }

        private static LibretroCore Open(string corePath, string rom, string saveDir)
        {
            LibretroCore core = new LibretroCore();
            core.SaveDirectory = saveDir;
            core.SetCoreOption("ppsspp_cpu_core", "JIT");
            core.SetCoreOption("ppsspp_internal_resolution", "480x272");
            core.SetCoreOption("ppsspp_backend", "opengl");
            core.SetCoreOption("ppsspp_cropto16x9", "disabled");
            core.SetCoreOption("ppsspp_frameskip", "disabled");
            core.SetCoreOption("ppsspp_auto_frameskip", "disabled");
            core.Load(corePath);
            core.Init();
            if (!core.LoadGame(rom))
            {
                throw new Exception("LoadGame failed");
            }
            return core;
        }

        private static void RunPress(LibretroCore core, int frames, int button)
        {
            for (int i = 1; i <= frames; i++)
            {
                if (i >= 150 && i < 420)
                {
                    core.SetButton(button, ((i - 150) % 60) < 12);
                }
                core.Run();
            }
        }

        private static void Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("usage: PspSavedataTest <core.dll> <savedata.elf> [saveDir]");
                return;
            }
            string corePath = Path.GetFullPath(args[0]);
            string rom = Path.GetFullPath(args[1]);
            string saveDir = args.Length > 2 ? args[2] : Path.Combine(Path.GetTempPath(), "rt-psp-savedata-test");
            if (Directory.Exists(saveDir)) Directory.Delete(saveDir, true);

            LibretroCore core = null;
            try
            {
                Log.AppendLine("saveDir=" + saveDir);

                // 1) 保存
                core = Open(corePath, rom, saveDir);
                RunPress(core, 480, 0);   // PSP × = libretro B
                string data = Path.Combine(saveDir, "PSP", "SAVEDATA", "DEMO111110000", "DATA.BIN");
                string sfo = Path.Combine(saveDir, "PSP", "SAVEDATA", "DEMO111110000", "PARAM.SFO");
                Check(File.Exists(data), "保存后 DATA.BIN 存在：" + data);
                Check(File.Exists(sfo), "保存后 PARAM.SFO 存在");
                long size = File.Exists(data) ? new FileInfo(data).Length : -1;
                DateTime savedAt = File.Exists(data) ? File.GetLastWriteTimeUtc(data) : DateTime.MinValue;
                Check(size > 0, "DATA.BIN 大小 = " + size + " B");
                Check(core.HasGame, "保存阶段核心仍在运行");
                Log.AppendLine("save-stage frame=" + (core.FrameBitmap == null ? "(null)" :
                    core.FrameBitmap.Width + "x" + core.FrameBitmap.Height));
                core.Dispose();
                core = null;

                // 2) 关掉核心后重新读档（同一个存档目录 = 模拟“重启后再玩”）
                core = Open(corePath, rom, saveDir);
                RunPress(core, 480, 8);   // PSP ○ = libretro A
                Check(File.Exists(data), "读档阶段存档文件仍在");
                long size2 = File.Exists(data) ? new FileInfo(data).Length : -1;
                DateTime savedAt2 = File.Exists(data) ? File.GetLastWriteTimeUtc(data) : DateTime.MinValue;
                Check(size2 == size, "读档没有破坏 DATA.BIN（大小 " + size2 + " B）");
                Check(savedAt2 == savedAt, "读档没有覆盖存档（mtime 未变）");
                Check(core.HasGame, "读档阶段核心仍在运行");
                Check(core.FrameBitmap != null && core.FrameBitmap.Width == 480 && core.FrameBitmap.Height == 272,
                    "读档后画面 = " + (core.FrameBitmap == null ? "(null)" :
                        core.FrameBitmap.Width + "x" + core.FrameBitmap.Height));
            }
            catch (Exception ex)
            {
                Log.AppendLine("[EX] " + ex.GetType().Name + ": " + ex.Message);
                _fail++;
            }
            finally
            {
                try { if (core != null) core.Dispose(); } catch { }
            }

            Log.AppendLine(_fail == 0 ? "RESULT: PASS" : ("RESULT: FAIL (" + _fail + ")"));
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "psp-savedata-report.txt"),
                Log.ToString(), Encoding.UTF8);
            Console.Write(Log.ToString());
        }
    }
}
