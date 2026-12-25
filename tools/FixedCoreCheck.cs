using System;
using System.Collections.Generic;
using System.IO;

namespace RetroTool
{
    /// <summary>
    /// 固定核心/只读信息登记自检（2026-12-20）：
    ///   · 每个已接入机种都能用 CoreRegistry.CorePath 找到唯一固定文件（规范 cores\&lt;机种&gt;\core\ 路径）；
    ///   · core-info.tsv 四项登记齐全（创造者/修改者非“未登记”），实际版本非空；
    ///   · 带 ttver 的自编核心修改者=RetroTool；上游原版的修改者=无（上游原版）；不允许版本与登记矛盾；
    ///   · 统计运行目录核心 DLL 数，核对预期（3DS 清理前后不同）。
    /// 用法：FixedCoreCheck.exe [expectedDllCount]
    /// </summary>
    internal static class FixedCoreCheck
    {
        private static int _rows, _bad;
        private static void Check(bool ok, string what)
        {
            if (!ok) { _bad++; Console.WriteLine("[FAIL] " + what); }
            else Console.WriteLine("[ok]   " + what);
        }
        [STAThread]
        private static void Main(string[] args)
        {
            int tabs = 0, modifiedPages = 0, unmodifiedPages = 0;
            foreach (PlatformDef def in PlatformRegistry.Platforms)
            {
                if (!def.Supported) continue;
                tabs++;
                _rows++;
                string path = CoreRegistry.CorePath(def.Id);
                string expected = CoreRegistry.ExpectedCorePath(def.Id);
                if (path == null) { Check(false, def.Id + ": CorePath null expected=" + expected); continue; }
                string idDir = Path.GetDirectoryName(Path.GetDirectoryName(path));
                CoreRegistry.CoreDisplayInfo d = CoreRegistry.GetDisplayInfo(def.Id);
                bool known = d.Installed && d.VersionKnown && !string.IsNullOrEmpty(d.Version);
                Check(known, def.Id + ": 版本已读到实际 DLL -> " + d.Name + " " + d.Version);
                bool creditOk = d.Creator != "未登记" && d.Modifier != "未登记" && !string.IsNullOrEmpty(d.Creator) && !string.IsNullOrEmpty(d.Modifier);
                Check(creditOk, def.Id + ": 创造者=" + d.Creator + " | 修改者=" + d.Modifier);
                bool ttver = d.Version.IndexOf("ttver", StringComparison.OrdinalIgnoreCase) >= 0;
                bool ours = d.Modifier.IndexOf("RetroTool", StringComparison.OrdinalIgnoreCase) >= 0;
                Check(ttver == ours, def.Id + ": ttver 标记与修改者登记一致（ttver=" + ttver + ", ours=" + ours + "）");
                Check(!d.TtverMismatch, def.Id + ": TtverMismatch=false");
                if (ttver) modifiedPages++; else unmodifiedPages++;
                Check(string.Equals(path, expected, StringComparison.OrdinalIgnoreCase), def.Id + ": 规范路径=" + path);
                Check(string.Equals(Path.GetFileName(path), CoreRegistry.CanonicalCoreFile(def.Id), StringComparison.OrdinalIgnoreCase), def.Id + ": 唯一固定文件=" + Path.GetFileName(path));
            }
            Console.WriteLine("platform_pages=" + tabs + " modified_pages=" + modifiedPages + " unmodified_pages=" + unmodifiedPages);
            Check(tabs == 31, "已接入机种页 = 31（实际 " + tabs + "）");
            Check(modifiedPages == 8, "自编 ttver 页 = 8（GB/GBA/NDS/3DS/WiiU/NEOGEO/街机/PSV；实际 " + modifiedPages + "）");
            Check(unmodifiedPages == 23, "上游原版页 = 23（实际 " + unmodifiedPages + "）");
            int dlls = 0;
            try
            {
                foreach (string p in Directory.GetFiles(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cores"), "*.dll", SearchOption.AllDirectories))
                    if (string.Equals(Path.GetFileName(Path.GetDirectoryName(p)), "core", StringComparison.OrdinalIgnoreCase)) dlls++;
            }
            catch { }
            Console.WriteLine("core_dir_dlls=" + dlls);
            if (args.Length > 0)
            {
                int expect = int.Parse(args[0]);
                Check(dlls == expect, "运行目录 core DLL 数 = " + expect + "（实际 " + dlls + "）");
            }
            Console.WriteLine("checks=" + _rows + " fails=" + _bad);
            Environment.ExitCode = _bad == 0 ? 0 : 1;
        }
    }
}
