using System;
using System.IO;

namespace RetroTool
{
    internal static class WiiUKeyInfoTest
    {
        private static void Main(string[] args)
        {
            if (args.Length > 1 && args[0] == "--import")
            {
                string libPath = WiiUKeyLibrary.Path;
                string bakFile = libPath + ".testbak";
                File.Copy(libPath, bakFile, true);
                int added, named, skipped;
                string error;
                bool imported = WiiUKeyLibrary.ImportFile(args[1], out added, out named, out skipped, out error);
                Console.WriteLine("import ok=" + imported + " added=" + added + " named=" + named +
                    " skipped=" + skipped + " error=" + (error ?? ""));
                var before = new System.Collections.Generic.HashSet<string>(File.ReadAllLines(bakFile));
                foreach (string line in File.ReadLines(libPath))
                {
                    if (!before.Contains(line)) Console.WriteLine("  + " + line);
                }
                File.Copy(bakFile, libPath, true);
                File.Delete(bakFile);
                WiiUKeyLibrary.SyncToCemu();
                Console.WriteLine(imported ? "RESULT: PASS" : "RESULT: FAIL");
                return;
            }
            if (args.Length > 0)
            {
                string id, ver;
                bool parsed = WiiUArchiveInfo.TryReadTitle(args[0], out id, out ver);
                Console.WriteLine(parsed ? ("wua title_id=" + id + " version=" + ver) : "wua parse FAIL");
                return;
            }
            string log = Path.Combine(FirmwareCheck.Root("wiiu"), "log.txt");
            WiiULogInfo info = WiiULogInfo.Parse(log);
            if (info == null)
            {
                Console.WriteLine("PARSE FAIL: " + log);
            }
            else
            {
                Console.WriteLine("parsed name=\"" + info.Name + "\" id=" + info.TitleId +
                    " region=" + info.Region + " ver=" + info.Version);
            }

            string lib = WiiUKeyLibrary.Path;
            WiiUKeyLibrary.Ensure();
            string bak = lib + ".testbak";
            File.Copy(lib, bak, true);
            string key = null;
            foreach (string line in File.ReadLines(lib))
            {
                string s = line.Trim();
                int hash = s.IndexOf('#');
                string part = (hash >= 0 ? s.Substring(0, hash) : s).Trim();
                if (part.Length == 32 && WiiUKeyLibrary.IsHex(part)) { key = part; break; }
            }
            bool ok = false;
            bool seen = false;
            if (key != null)
            {
                string comment = "TEST NAME [" + (info == null ? "00050000-00000000" : info.TitleId) + " " +
                    (info == null ? "JP" : info.Region) + " v" + (info == null ? "0" : info.Version) + "]";
                ok = WiiUKeyLibrary.UpdateComment(key, comment);
                seen = File.ReadAllText(lib).Contains(comment);
                Console.WriteLine("update=" + ok + " seen=" + seen + " key=" + key.Substring(0, 8) + "...");
            }
            else
            {
                Console.WriteLine("no key in library");
            }
            File.Copy(bak, lib, true);
            File.Delete(bak);
            WiiUKeyLibrary.SyncToCemu();
            Console.WriteLine(ok && seen ? "RESULT: PASS" : "RESULT: FAIL");
        }
    }
}
