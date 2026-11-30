using System;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// WiiU 光盘密钥库（唯一真源）：cores\&lt;WIIU&gt;\bios\key\keys.txt。
    /// Cemu 自己只认 bios\Cemu\keys.txt，所以每次加载/转换前把库同步过去（复制）。
    /// </summary>
    internal static class WiiUKeyLibrary
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        /// <summary>库目录：cores\NINTENDO_WII_U\bios\key。</summary>
        public static string Dir
        {
            get { return System.IO.Path.Combine(StorageLayout.BiosDir(PlatformRegistry.WiiuId), "key"); }
        }

        /// <summary>库文件：cores\NINTENDO_WII_U\bios\key\keys.txt。</summary>
        public static string Path
        {
            get { return System.IO.Path.Combine(Dir, "keys.txt"); }
        }

        /// <summary>Cemu 实际读取的文件：cores\NINTENDO_WII_U\bios\Cemu\keys.txt。</summary>
        public static string CemuKeysPath
        {
            get { return System.IO.Path.Combine(FirmwareCheck.Root("wiiu"), "keys.txt"); }
        }

        /// <summary>确保库存在；首次运行从 Cemu 的 keys.txt 迁移过来（如果有内容）。</summary>
        public static void Ensure()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                if (File.Exists(Path)) return;
                if (File.Exists(CemuKeysPath) && new FileInfo(CemuKeysPath).Length > 0)
                {
                    File.Copy(CemuKeysPath, Path, true);
                    return;
                }
                File.WriteAllText(Path,
                    "# RetroTool WiiU disc key library\r\n" +
                    "# 每行一个 32 位十六进制 disc key，# 后面是注释；也可放 Wii U Common Key。\r\n", Utf8);
            }
            catch
            {
            }
        }

        /// <summary>把库同步到 Cemu 的 keys.txt（Cemu 只认这个路径）。</summary>
        public static void SyncToCemu()
        {
            try
            {
                Ensure();
                string cemuDir = System.IO.Path.GetDirectoryName(CemuKeysPath);
                if (!string.IsNullOrEmpty(cemuDir)) Directory.CreateDirectory(cemuDir);
                File.Copy(Path, CemuKeysPath, true);
            }
            catch
            {
            }
        }

        public static int CountKeys()
        {
            Ensure();
            int n = 0;
            try
            {
                foreach (string line in File.ReadLines(Path))
                {
                    string s = line.Trim();
                    int hash = s.IndexOf('#');
                    if (hash >= 0) s = s.Substring(0, hash).Trim();
                    if (s.Length == 32 && IsHex(s)) n++;
                }
            }
            catch
            {
            }
            return n;
        }

        public static bool HasAnyKey()
        {
            return CountKeys() > 0;
        }

        public static bool IsHex(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex) return false;
            }
            return true;
        }

        /// <summary>改写某条密钥的注释（用于回填真实游戏名/地区/版本）；找不到该 key 返回 false。</summary>
        public static bool UpdateComment(string key, string comment)
        {
            Ensure();
            string norm = (key ?? "").Trim().ToLowerInvariant();
            if (norm.Length != 32 || !IsHex(norm)) return false;
            try
            {
                string[] lines = File.ReadAllLines(Path);
                bool changed = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string s = lines[i].Trim();
                    int hash = s.IndexOf('#');
                    string keyPart = (hash >= 0 ? s.Substring(0, hash) : s).Trim();
                    if (!string.Equals(keyPart, norm, StringComparison.OrdinalIgnoreCase)) continue;
                    lines[i] = norm + (string.IsNullOrEmpty(comment) ? "" : " # " + comment);
                    changed = true;
                    break;
                }
                if (changed)
                {
                    File.WriteAllLines(Path, lines, Utf8);
                    SyncToCemu();
                }
                return changed;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>追加一条密钥并立刻同步给 Cemu；已存在同一密钥则不重复添加，返回 false。</summary>
        public static bool Append(string key, string comment)
        {
            Ensure();
            string norm = (key ?? "").Trim().ToLowerInvariant();
            if (norm.Length != 32 || !IsHex(norm)) return false;
            try
            {
                foreach (string line in File.ReadLines(Path))
                {
                    string s = line.Trim();
                    int hash = s.IndexOf('#');
                    if (hash >= 0) s = s.Substring(0, hash).Trim();
                    if (string.Equals(s, norm, StringComparison.OrdinalIgnoreCase)) return false;
                }
            }
            catch
            {
            }
            string text = norm + (string.IsNullOrEmpty(comment) ? "" : " # " + comment);
            bool needNewline = File.Exists(Path) && new FileInfo(Path).Length > 0;
            File.AppendAllText(Path, (needNewline ? "\r\n" : "") + text + "\r\n", Utf8);
            SyncToCemu();
            return true;
        }
    }
}
