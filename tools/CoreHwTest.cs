using System;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// 硬件渲染核心冒烟：不经过 MainForm，直接 LibretroCore 加载核心/ROM，跑 N 帧，
    /// 报告：是否要求 HW 渲染、GL 上下文、帧尺寸、核心消息。
    /// 用法：CoreHwTest.exe &lt;core.dll&gt; &lt;rom&gt; [frames]
    /// </summary>
    internal static class CoreHwTest
    {
        private static readonly StringBuilder Log = new StringBuilder();

        private static void Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("usage: CoreHwTest <core.dll> <rom> [frames]");
                return;
            }

            int frames = args.Length > 2 ? int.Parse(args[2]) : 30;
            LibretroCore core = new LibretroCore();
            core.CoreMessage += delegate(string msg) { Log.AppendLine("[core] " + msg); Console.WriteLine("[core] " + msg); };

            try
            {
                core.Load(Path.GetFullPath(args[0]));
                Log.AppendLine("core=" + core.CoreName + " " + core.CoreVersion);
                core.SaveDirectory = Path.Combine(Path.GetTempPath(), "rt-hw-save");
                core.Init();

                bool loaded = core.LoadGame(Path.GetFullPath(args[1]));
                Log.AppendLine("loaded=" + loaded + " hwRequested=" + core.HwRenderRequested);

                for (int i = 0; i < frames; i++)
                {
                    core.Run();
                }

                Log.AppendLine("after " + frames + " frames: hasGame=" + core.HasGame +
                    " frame=" + (core.FrameBitmap == null ? "(null)" : core.FrameBitmap.Width + "x" + core.FrameBitmap.Height) +
                    " gl=" + core.GlInfo);
                Log.AppendLine("av=" + core.AvInfo.geometry.base_width + "x" + core.AvInfo.geometry.base_height +
                    " @" + core.AvInfo.timing.fps.ToString("0.000") + "fps");
            }
            catch (Exception ex)
            {
                Log.AppendLine("EX " + ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "core-hw-test.txt"), Log.ToString(), Encoding.UTF8);
                Console.Write(Log.ToString());
                try { core.Dispose(); } catch { }
            }
        }
    }
}
