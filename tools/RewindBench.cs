using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;

namespace RetroTool
{
    internal static class RewindBench
    {
        private static void Main(string[] args)
        {
            if (args.Length < 2) { Console.WriteLine("usage: RewindBench <core> <cue>"); return; }
            LibretroCore c = new LibretroCore();
            c.UseAudio = false;
            c.SystemDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "system");
            c.SaveDirectory = Path.Combine(Path.GetTempPath(), "rewind-bench");
            c.Platform = RetroPlatform.PS;
            c.Load(args[0]);
            c.Init();
            if (!c.LoadGame(args[1])) { Console.WriteLine("load failed"); return; }
            for (int i = 0; i < 120; i++) c.Run();
            for (int n = 0; n < 5; n++)
            {
                Stopwatch sw = Stopwatch.StartNew();
                byte[] raw = c.Serialize();
                sw.Stop();
                long sz = raw == null ? 0 : raw.Length;
                Stopwatch zip = Stopwatch.StartNew();
                byte[] packed = null;
                if (raw != null)
                {
                    using (MemoryStream ms = new MemoryStream())
                    {
                        using (DeflateStream ds = new DeflateStream(ms, CompressionMode.Compress, true))
                            ds.Write(raw, 0, raw.Length);
                        packed = ms.ToArray();
                    }
                }
                zip.Stop();
                Console.WriteLine("raw_ms=" + sw.Elapsed.TotalMilliseconds.ToString("0.0") +
                    " raw_size=" + sz + " zip_ms=" + zip.Elapsed.TotalMilliseconds.ToString("0.0") +
                    " zip_size=" + (packed == null ? 0 : packed.Length));
            }
            c.Dispose();
        }
    }
}
