using System;
using System.IO;

namespace RetroTool
{
    /// <summary>机种/核心解析诊断：打印 Detect → TabId → CorePath → 存档目录，定位“载入时找不到核心”。</summary>
    internal static class PlatformProbe
    {
        private static void Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.WriteLine("usage: PlatformProbe <rom>");
                return;
            }
            string rom = Path.GetFullPath(args[0]);
            Console.WriteLine("rom=" + rom + " exists=" + File.Exists(rom));
            RetroPlatform p = Platforms.Detect(rom);
            DiscEvidence ev;
            RetroPlatform disc = DiscIdentifier.Identify(rom, out ev);
            Console.WriteLine("disc=" + Platforms.Name(disc) + " | " + ev);
            string id = PlatformRegistry.TabIdFor(p);
            Console.WriteLine("platform=" + Platforms.Name(p) + " tab=" + id);
            Console.WriteLine("corePath=" + (CoreRegistry.CorePath(id) ?? "(null)"));
            Console.WriteLine("hasCore=" + CoreRegistry.HasCore(id));
            Console.WriteLine("isKnownRom=" + Platforms.IsKnownRom(rom));
            foreach (CoreRegistry.CoreChoice c in CoreRegistry.ScanCores(id))
            {
                Console.WriteLine("  choice: " + c.FileName + " | " + c.Label + " " + c.Version + " supported=" + c.Supported);
            }
            Console.WriteLine("saveDir=" + StorageLayout.GameSaveDir(p, Path.GetFileNameWithoutExtension(rom)));
            PlatformDef def = PlatformRegistry.Find(id);
            Console.WriteLine("def=" + (def == null ? "(null)" : def.Label + " full=" + def.FullName + " supported=" + def.Supported));
        }
    }
}
