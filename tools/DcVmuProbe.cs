using System;
using System.IO;

namespace RetroTool
{
    /// <summary>
    /// 确认 Flycast 的 VMU 文件落在哪个目录：给核心一个临时 SaveDirectory，跑 15 秒，
    /// 然后列出 save 目录 / system 目录里的 vmu_save*。
    /// 用法：DcVmuProbe &lt;core.dll&gt; &lt;game.cue&gt; [frames]
    /// </summary>
    internal static class DcVmuProbe
    {
        private static void Main(string[] args)
        {
            if (args.Length < 2) { Console.WriteLine("usage: DcVmuProbe <core.dll> <game> [frames]"); return; }
            int frames = args.Length > 2 ? int.Parse(args[2]) : 900;
            string save = Path.Combine(Path.GetTempPath(), "dc-vmu-probe-" + DateTime.Now.ToString("HHmmss"));
            Directory.CreateDirectory(save);
            Console.WriteLine("[save] " + save);
            using (LibretroCore c = new LibretroCore())
            {
                c.UseAudio = false;
                c.Platform = RetroPlatform.Dreamcast;
                c.SaveDirectory = save;
                c.SetCoreOption("reicast_device_port1_slot1", "VMU");
                c.Load(args[0]);
                c.Init();
                if (!c.LoadGame(args[1])) { Console.WriteLine("[fail] load"); return; }
                for (int i = 0; i < frames; i++) c.Run();
                Console.WriteLine("[run] " + frames + " frames, sys=" + c.SystemDirectory + " save=" + c.SaveDirectory);
            }
            foreach (string dir in new string[] { save, Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(args[0])), "bios"), Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(args[0])), "bios", "dc") })
            {
                Console.WriteLine("---- " + dir);
                if (!Directory.Exists(dir)) { Console.WriteLine("(missing)"); continue; }
                foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    FileInfo fi = new FileInfo(f);
                    Console.WriteLine(string.Format("  {0,10} {1:HH:mm:ss} {2}", fi.Length, fi.LastWriteTime, f.Substring(dir.Length)));
                }
            }
        }
    }
}
