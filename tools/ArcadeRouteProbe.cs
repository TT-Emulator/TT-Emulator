using System;
using System.Collections.Generic;
using System.IO;

namespace RetroTool
{
    /// <summary>
    /// 街机接入探针（2026-12-13）：
    /// 1) .zip / .7z 是否自动判成“街机”；
    /// 2) 街机页是否真的找到 FBNeo（与 NEOGEO 共用 cores\SNK_NEO_GEO\core\）；
    /// 3) 核心能不能被前端加载，以及“假 romset”载入失败时是否留下可读日志（给用户看的诊断）；
    /// 4) 街机 BIOS 目录 / 存档目录布局。
    /// 不需要真实街机 ROM；真实 ROM 验收由用户提供后另做。
    /// </summary>
    internal static class ArcadeRouteProbe
    {
        private static int _checks;
        private static int _fails;

        private static void Check(bool ok, string name)
        {
            _checks++;
            if (ok) Console.WriteLine("[ok]   " + name);
            else { _fails++; Console.WriteLine("[FAIL] " + name); }
        }

        [STAThread]
        private static void Main()
        {
            string root = Root();
            Console.WriteLine("root=" + root);
            string temp = Path.Combine(Path.GetTempPath(), "rt-arcade-probe");
            Directory.CreateDirectory(temp);
            string zip = Path.Combine(temp, "sf2ce.zip");
            try
            {
                if (File.Exists(zip)) File.Delete(zip);
                using (FileStream fs = File.Create(zip))
                using (System.IO.Compression.ZipArchive za =
                    new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create))
                {
                    System.IO.Compression.ZipArchiveEntry e = za.CreateEntry("dummy.bin");
                    using (Stream s = e.Open()) s.WriteByte(0);
                }
            }
            catch { }

            Check(Platforms.Detect(zip) == RetroPlatform.Arcade, "sf2ce.zip → 街机（实际 " + Platforms.Detect(zip) + "）");
            string seven = Path.Combine(temp, "kov.7z");
            try { using (FileStream fs = File.Create(seven)) { } } catch { }
            Check(Platforms.Detect(seven) == RetroPlatform.Arcade, "kov.7z → 街机");
            Check(PlatformRegistry.TabIdFor(RetroPlatform.Arcade) == PlatformRegistry.ArcadeId,
                "街机 TabId = " + PlatformRegistry.TabIdFor(RetroPlatform.Arcade));
            Check(Platforms.Name(RetroPlatform.Arcade) == "ARCADE", "机种短名 = ARCADE");

            Check(CoreRegistry.HasCore(PlatformRegistry.ArcadeId), "设置页能识别街机核心");
            string corePath = CoreRegistry.CorePath(PlatformRegistry.ArcadeId);
            Check(corePath != null && corePath.EndsWith("fbneo_libretro.dll", StringComparison.OrdinalIgnoreCase),
                "街机核心 = " + corePath);
            List<CoreRegistry.CoreChoice> choices = CoreRegistry.ScanCores(PlatformRegistry.ArcadeId);
            Check(choices.Count > 0 && choices[0].Supported, "核心下拉里有可用的 FBNeo（" + choices.Count + " 个）");
            /* 街机页“添加核心…”：同一个 FBNeo 按内容识别成 NEOGEO，但必须允许装到街机页（共用目录）。 */
            if (corePath != null)
            {
                string importMsg;
                bool importOk = CoreRegistry.ImportCore(corePath, PlatformRegistry.ArcadeId, out importMsg);
                Check(importOk && (importMsg ?? "").Contains("已经是当前核心"),
                    "街机页“添加核心…”接受同一个 FBNeo（" + importMsg + "）");
            }

            Check(StorageLayout.BiosDir(PlatformRegistry.ArcadeId) ==
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cores", "ARCADE", "bios"),
                "街机 BIOS 目录 = " + StorageLayout.BiosDir(PlatformRegistry.ArcadeId));
            Check(StorageLayout.SaveFolder(RetroPlatform.Arcade) == "ARCADE", "街机存档目录 = ARCADE");

            /* 真核心载入不在这里做：在本进程 Load FBNeo 后再 retro_load_game 会 0xC0000005
               （同一 DLL 在控制台探针里稳定复现；应用内 `--smoke` 正常）。真实载入链路
               由 `RetroTool.exe --smoke <zip>` 验证：platform=ARCADE、exit 0、
               notes\arcade-input.log 里有按键表与面板映射。 */

            Console.WriteLine("checks=" + _checks + " fails=" + _fails);
            Environment.ExitCode = _fails == 0 ? 0 : 1;
        }

        private static string Root()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (args.Length > 1 && Directory.Exists(Path.Combine(args[1], "cores"))) return Path.GetFullPath(args[1]);
            string b = AppDomain.CurrentDomain.BaseDirectory;
            if (Directory.Exists(Path.Combine(b, "cores")) && Directory.Exists(Path.Combine(b, "src"))) return b;
            string up = Path.GetFullPath(Path.Combine(b, "..", ".."));
            if (Directory.Exists(Path.Combine(up, "cores"))) return up;
            return Environment.CurrentDirectory;
        }
    }
}
