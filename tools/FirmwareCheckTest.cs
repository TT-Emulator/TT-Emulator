using System;
using System.IO;

namespace RetroTool
{
    /// <summary>
    /// 四个高级机种的“系统文件”检测回归（2026-11-30）：
    ///   PS3：PS3UPDAT.PUP → pending，dev_flash 有文件 → ready；
    ///   PSV：PSVUPDAT.PUP → pending，os0 有文件 → ready；
    ///   WiiU：只有示例键 → pending，填入 32 位键 → ready；
    ///   X360：不需要固件（nofw）。
    /// 用法：FirmwareCheckTest.exe
    /// </summary>
    internal static class FirmwareCheckTest
    {
        private static int _fail;

        private static void Main()
        {
            Console.WriteLine("== 初始状态 ==");
            string ps3Initial = FirmwareCheck.State("ps3");
            string psvInitial = FirmwareCheck.State("psv");
            string wiiuInitial = FirmwareCheck.State("wiiu");
            foreach (string id in new[] { "ps3", "psv", "wiiu", "x360" })
            {
                Console.WriteLine("  " + id + " : " + FirmwareCheck.State(id));
                FirmwareCheck.EnsureFolders(id);
                Console.WriteLine("    根目录 " + FirmwareCheck.Root(id));
            }

            Console.WriteLine("== PS3：pup → pending，dev_flash → ready ==");
            string ps3 = FirmwareCheck.Root("ps3");
            string pup = Path.Combine(ps3, "PS3UPDAT.PUP");
            string flashFile = Path.Combine(ps3, "dev_flash", "__firmware_check_test.txt");
            if (ps3Initial == "ready")
            {
                Console.WriteLine("  [skip] 本机已装 PS3 固件（dev_flash 有文件），跳过 transition 断言");
            }
            else
            {
                Cleanup(pup, flashFile);
                Check(FirmwareCheck.State("ps3") == "missing", "无固件 = missing");
                File.WriteAllBytes(pup, new byte[1024]);
                Check(FirmwareCheck.State("ps3") == "pending", "放了 PS3UPDAT.PUP = pending");
                Directory.CreateDirectory(Path.GetDirectoryName(flashFile));
                File.WriteAllText(flashFile, "test");
                Check(FirmwareCheck.State("ps3") == "ready", "dev_flash 有文件 = ready");
                Cleanup(pup, flashFile);
                Check(FirmwareCheck.State("ps3") == "missing", "清理后回到 missing");
            }

            Console.WriteLine("== PSV：pup → pending，os0 → ready ==");
            string psv = FirmwareCheck.Root("psv");
            string vpup = Path.Combine(psv, "PSVUPDAT.PUP");
            string os0 = Path.Combine(psv, "os0", "__firmware_check_test.txt");
            if (psvInitial == "ready")
            {
                Console.WriteLine("  [skip] 本机已装 PSV 固件（os0/vs0 有文件），跳过 transition 断言");
            }
            else
            {
                Cleanup(vpup, os0);
                Check(FirmwareCheck.State("psv") == "missing", "无固件 = missing");
                File.WriteAllBytes(vpup, new byte[1024]);
                Check(FirmwareCheck.State("psv") == "pending", "放了 PSVUPDAT.PUP = pending");
                Directory.CreateDirectory(Path.GetDirectoryName(os0));
                File.WriteAllText(os0, "test");
                Check(FirmwareCheck.State("psv") == "ready", "os0 有文件 = ready");
                Cleanup(vpup, os0);
                Check(FirmwareCheck.State("psv") == "missing", "清理后回到 missing");
            }

            Console.WriteLine("== WiiU：示例键 vs 用户键 ==");
            string wiiu = FirmwareCheck.Root("wiiu");
            string keys = Path.Combine(wiiu, "keys.txt");
            FirmwareCheck.EnsureFolders("wiiu");
            if (!File.Exists(keys))
            {
                File.WriteAllText(keys, "# test\n541b9889519b27d363cd21604b97c67a # example key (can be deleted)\n");
            }
            string original = File.ReadAllText(keys);
            if (wiiuInitial == "ready")
            {
                Console.WriteLine("  [skip] keys.txt 已有用户键，跳过示例键断言");
            }
            else
            {
                Check(FirmwareCheck.State("wiiu") == "pending", "只有示例键 = pending");
                File.WriteAllText(keys, original + "0123456789abcdef0123456789abcdef\n");
                Check(FirmwareCheck.State("wiiu") == "ready", "填入 32 位用户键 = ready");
                File.WriteAllText(keys, original);
                Console.WriteLine("  keys.txt 已还原");
            }

            Console.WriteLine("== X360 ==");
            Check(FirmwareCheck.State("x360") == "nofw", "不需要固件（nofw）");

            Console.WriteLine();
            Console.WriteLine(_fail == 0 ? "RESULT: PASS" : "RESULT: FAIL (" + _fail + ")");
            Environment.ExitCode = _fail == 0 ? 0 : 1;
        }

        private static void Cleanup(string a, string b)
        {
            try { if (File.Exists(a)) File.Delete(a); } catch { }
            try { if (File.Exists(b)) File.Delete(b); } catch { }
        }

        private static void Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "  [ok] " : "  [FAIL] ") + what);
            if (!ok) ++_fail;
        }
    }
}
