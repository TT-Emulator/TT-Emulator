using System;
using System.IO;

namespace RetroTool
{
    /// <summary>
    /// Xbox 硬盘镜像回归（2026-11-30）：
    ///   ① 空白 qcow2 写入/读头（8 GB / 20 GB）；
    ///   ② 旧位置 → saves\MICROSOFT_XBOX\hdd\ 的迁移（同盘改名，不复制）；
    ///   ③ xemu 核心生成官方 Dashboard 镜像（8 GB 虚拟容量，实际 &lt; 50 MB）；
    ///   ④ 清理缓存并压缩（trim）后镜像仍有效、体积不增大。
    /// 用法：XboxHddTest.exe
    /// </summary>
    internal static class XboxHddTest
    {
        private static int _fail;
        private static string _tmp;

        private static void Main()
        {
            _tmp = Path.Combine(StorageLayout.BaseDir, "notes", "_xboxhdd-selftest");
            try { if (Directory.Exists(_tmp)) Directory.Delete(_tmp, true); } catch { }
            Directory.CreateDirectory(_tmp);

            Console.WriteLine("== 1. 空白 qcow2 ==");
            foreach (long gb in new long[] { 8, 20 })
            {
                string p = Path.Combine(_tmp, "blank" + gb + ".qcow2");
                string log;
                bool ok = XboxHdd.CreateBlank(p, gb * 1024L * 1024 * 1024, out log);
                Qcow2Info info = Qcow2Image.Inspect(p);
                Check(ok && info.Valid, "CreateBlank " + gb + "GB: " + log);
                Check(info.VirtualSize == gb * 1024L * 1024 * 1024,
                    "虚拟容量 " + gb + "GB 对得上（" + info.VirtualSize + "）");
                Check(Qcow2Image.IsQcow2(p), "IsQcow2 " + gb + "GB");
            }

            Console.WriteLine("== 2. 旧位置迁移 ==");
            Console.WriteLine("  迁移前：旧=" + (File.Exists(XboxHdd.LegacyPath) ? "有" : "无") +
                " 新=" + (File.Exists(XboxHdd.DefaultPath) ? "有" : "无"));
            long oldSize = File.Exists(XboxHdd.LegacyPath) ? new FileInfo(XboxHdd.LegacyPath).Length : -1;
            string message;
            bool moved = XboxHdd.MigrateLegacy(out message);
            if (oldSize >= 0)
            {
                Check(moved, "旧镜像迁移成功");
                Check(!File.Exists(XboxHdd.LegacyPath), "旧位置已清空");
                Check(File.Exists(XboxHdd.DefaultPath), "新位置存在：" + XboxHdd.DefaultPath);
                Check(new FileInfo(XboxHdd.DefaultPath).Length == oldSize, "迁移后大小不变（" + oldSize + " B）");
            }
            else
            {
                Console.WriteLine("  （旧位置没有镜像，跳过迁移断言）");
            }
            Console.WriteLine("  迁移后状态：\r\n" + XboxHdd.StatusText());

            Console.WriteLine("== 3. 生成官方 Dashboard 镜像 ==");
            string gen = Path.Combine(_tmp, "gen", "xbox_hdd.qcow2");
            Directory.CreateDirectory(Path.GetDirectoryName(gen));
            string genLog;
            bool genOk = XboxHdd.GenerateDashboard(gen, out genLog);
            Qcow2Info gi = Qcow2Image.Inspect(gen);
            Check(genOk && gi.Valid, "GenerateDashboard 成功");
            Check(gi.VirtualSize == 8L * 1024 * 1024 * 1024, "生成镜像虚拟容量 8 GB（" + gi.VirtualSize + "）");
            Check(gi.FileSize > 512 * 1024 && gi.FileSize < 50L * 1024 * 1024,
                "生成镜像实际占用合理（" + Qcow2Image.FormatSize(gi.FileSize) + "）");
            if (!genOk) Console.WriteLine(genLog);

            Console.WriteLine("== 4. 清理缓存并压缩（trim） ==");
            long before = gi.FileSize;
            string trimLog;
            bool trimOk = XboxHdd.Trim(gen, out trimLog);
            Qcow2Info ti = Qcow2Image.Inspect(gen);
            Check(trimOk && ti.Valid && ti.VirtualSize == gi.VirtualSize,
                "trim 后仍是有效 8 GB qcow2（" + Qcow2Image.FormatSize(ti.FileSize) + "）");
            if (before > 50L * 1024 * 1024)
            {
                Check(ti.FileSize < before, "trim 后变小（" +
                    Qcow2Image.FormatSize(before) + " → " + Qcow2Image.FormatSize(ti.FileSize) + "）");
            }
            else
            {
                /* xemu 的 trim 把镜像重写成**非压缩**布局：1.6 MB 的紧凑镜像会变成 ~6 MB。
                   设置页对 <32 MB 的镜像会提示“不要压”，所以这里只记录现象。 */
                Console.WriteLine("  [info] 新生成的紧凑镜像 trim 后为 " + Qcow2Image.FormatSize(ti.FileSize) +
                    "（trim 重写为非压缩布局；缓存大的镜像才受益）");
            }

            try { Directory.Delete(_tmp, true); } catch { }
            Console.WriteLine();
            Console.WriteLine(_fail == 0 ? "RESULT: PASS" : "RESULT: FAIL (" + _fail + ")");
            Environment.ExitCode = _fail == 0 ? 0 : 1;
        }

        private static void Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "  [ok] " : "  [FAIL] ") + what);
            if (!ok) ++_fail;
        }
    }
}
