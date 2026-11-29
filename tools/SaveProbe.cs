using System;
using System.IO;

namespace RetroTool
{
    /// <summary>
    /// 存档布局探针：指定核心、ROM、存档目录和若干核心选项，跑 N 帧后列出存档目录树。
    /// 用法：SaveProbe &lt;core&gt; &lt;rom&gt; &lt;saveDir&gt; [--frames N] [--opt key=value]...
    /// </summary>
    internal static class SaveProbe
    {
        private static void Main(string[] args)
        {
            if (args.Length < 3)
            {
                Console.WriteLine("usage: SaveProbe <core> <rom> <saveDir> [--frames N] [--opt key=value]...");
                return;
            }
            string corePath = args[0];
            string rom = args[1];
            string saveDir = Path.GetFullPath(args[2]);
            int frames = 600; string systemDir = null;
            var options = new System.Collections.Generic.Dictionary<string, string>();
            for (int i = 3; i < args.Length; i++)
            {
                if (args[i] == "--frames" && i + 1 < args.Length) int.TryParse(args[i + 1], out frames);
                else if (args[i] == "--opt" && i + 1 < args.Length)
                {
                    int eq = args[i + 1].IndexOf('=');
                    if (eq > 0) options[args[i + 1].Substring(0, eq)] = args[i + 1].Substring(eq + 1);
                }
            }
            Directory.CreateDirectory(saveDir);
            using (LibretroCore core = new LibretroCore())
            {
                core.UseAudio = false;
                core.Load(corePath);
                core.SaveDirectory = saveDir;
                if (!string.IsNullOrEmpty(systemDir)) core.SystemDirectory = systemDir;
                foreach (var kv in options) core.SetCoreOption(kv.Key, kv.Value);
                core.Init();
                if (!core.LoadGame(rom)) { Console.WriteLine("[fail] load"); return; }
                for (int i = 0; i < frames; i++) core.Run();
                Console.WriteLine("core=" + core.CoreName + " saveRam=" + core.GetSaveRamSize() + " saveDir=" + saveDir);
                core.UnloadGame();
            }
            System.Threading.Thread.Sleep(500);
            foreach (string f in Directory.GetFiles(saveDir, "*", SearchOption.AllDirectories))
            {
                Console.WriteLine("FILE " + f.Substring(saveDir.Length).TrimStart('\\') + "  " + new FileInfo(f).Length);
            }
            foreach (string d in Directory.GetDirectories(saveDir, "*", SearchOption.AllDirectories))
            {
                Console.WriteLine("DIR  " + d.Substring(saveDir.Length).TrimStart('\\'));
            }
        }
    }
}
