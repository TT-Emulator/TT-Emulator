using System;
using System.IO;

namespace RetroTool
{
    /// <summary>
    /// 新机种（3DO / Atari 2600 / N-Gage）识别与核心探测。
    /// 用法：NewPlatformProbe.exe &lt;文件或目录&gt; [更多...]
    /// 打印：扩展名、大小、Platforms.Detect、盘面识别证据。
    /// </summary>
    internal static class NewPlatformProbe
    {
        [STAThread]
        private static void Main(string[] args)
        {
            if (args.Length == 0)
            {
                Console.WriteLine("usage: NewPlatformProbe <file-or-dir> [...]");
                return;
            }
            foreach (string arg in args)
            {
                if (Directory.Exists(arg))
                {
                    foreach (string f in Directory.GetFiles(arg, "*", SearchOption.TopDirectoryOnly))
                    {
                        Probe(f);
                    }
                }
                else
                {
                    Probe(arg);
                }
            }
        }

        private static void Probe(string path)
        {
            Console.WriteLine("------------------------------------------------------------");
            string ext = Path.GetExtension(path).ToLowerInvariant();
            long len = new FileInfo(path).Length;
            RetroPlatform p = Platforms.Detect(path);
            Console.WriteLine("file : " + path);
            Console.WriteLine("ext  : " + ext + "  size=" + len + "  Detect=" + p);
            if (DiscImage.IsDiscExtension(ext) || ext == ".chd")
            {
                DiscEvidence ev;
                RetroPlatform dp = DiscIdentifier.Identify(path, out ev);
                Console.WriteLine("disc : " + dp + "  " + ev);
            }
        }
    }
}
