using System;
using System.IO;
using System.IO.Compression;

namespace RetroTool
{
    internal static class RewindEstimate
    {
        private static void Main(string[] args)
        {
            if (args.Length < 2) { Console.WriteLine("RewindEstimate <core> <rom>"); return; }
            using (LibretroCore core = new LibretroCore())
            {
                core.UseAudio = false;
                core.Load(args[0]);
                core.Init();
                if (!core.LoadGame(args[1])) { Console.WriteLine("[fail] load"); return; }
                for (int i = 0; i < 60; i++) core.Run();
                byte[] raw = core.Serialize();
                if (raw == null) { Console.WriteLine("[fail] serialize"); return; }
                byte[] comp;
                using (var ms = new MemoryStream())
                {
                    using (var gz = new GZipStream(ms, CompressionLevel.Optimal, true)) gz.Write(raw, 0, raw.Length);
                    comp = ms.ToArray();
                }
                Console.WriteLine("raw=" + raw.Length + " gzip=" + comp.Length + " ratio=" + (comp.Length * 100.0 / raw.Length).ToString("0.0") + "%");
            }
        }
    }
}
