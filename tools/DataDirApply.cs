using System;
using System.IO;

namespace RetroTool
{
    /// <summary>
    /// 维护工具：手动对某个机种执行数据目录 Apply（默认 程序目录\game\&lt;机种&gt;）。
    /// 用法：DataDirApply.exe ps3 [自定义目录]
    /// 不写 settings.txt；只做迁移 + junction，便于在不动主程序的情况下验收/回滚。
    /// </summary>
    internal static class DataDirApply
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length < 1)
            {
                Console.WriteLine("用法：DataDirApply.exe <psv|ps3|3ds|wiiu|ps> [自定义目录]");
                return 2;
            }
            string id = args[0];
            PlatformDataDef def = PlatformData.Find(id);
            if (def == null)
            {
                Console.WriteLine("未知机种 id：" + id);
                return 2;
            }
            string configured = (args.Length > 1 && args[1] != "-") ? args[1] : "";
            PlatformData.Set(id, configured);
            if (args.Length > 2) PlatformData.BaseDirOverride = Path.GetFullPath(args[2]);
            string message;
            bool ok = PlatformData.Apply(id, out message);
            Console.WriteLine(message);
            Console.WriteLine("root=" + PlatformData.Root(id));
            for (int i = 0; i < def.LinkSources.Length; i++)
            {
                string link = PlatformData.LinkPath(id, i);
                string target = PlatformData.ResolveLinkTarget(link);
                Console.WriteLine("link[" + i + "] " + link + " -> " + (target ?? "(not a link)"));
            }
            Console.WriteLine(ok ? "RESULT: PASS" : "RESULT: FAIL");
            return ok ? 0 : 1;
        }
    }
}
