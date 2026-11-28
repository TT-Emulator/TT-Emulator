using System;
using System.Collections.Generic;
using System.IO;

namespace RetroTool
{
    /// <summary>
    /// PS1 / PS2 记忆卡文件管理。PS1 单卡固定 128 KB；PS2 以后用同一目录的不同卡槽文件即可。
    /// 前端对 Beetle/Swan 直接读写这张卡；对 PCSX 在其按游戏生成的 .sav 与这张卡之间同步。
    /// </summary>
    internal static class MemoryCardManager
    {
        public const int Ps1CardSize = 128 * 1024;

        public static string CardDirectory
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "saves", "MemoryCards", "PS"); }
        }

        public static string DefaultCardPath
        {
            get { return Path.Combine(CardDirectory, "ps-card1.mcd"); }
        }

        public static string Ensure(string path)
        {
            string p = string.IsNullOrEmpty(path) ? DefaultCardPath : Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            if (!File.Exists(p)) Create(p, false);
            return p;
        }

        public static bool IsValidSize(string path, out long size)
        {
            size = 0;
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
                size = new FileInfo(path).Length;
                return size == Ps1CardSize;
            }
            catch
            {
                return false;
            }
        }

        public static void Create(string path, bool backupExisting)
        {
            string p = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            if (File.Exists(p))
            {
                if (!backupExisting) return;
                File.Copy(p, p + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), true);
            }
            byte[] blank = new byte[Ps1CardSize];
            File.WriteAllBytes(p, blank);
        }

        public static void Clear(string path)
        {
            Create(path, true);
        }

        public static List<string> FindCards()
        {
            List<string> list = new List<string>();
            try
            {
                if (!Directory.Exists(CardDirectory)) return list;
                foreach (string f in Directory.GetFiles(CardDirectory))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext == ".mcd" || ext == ".mcr" || ext == ".sav") list.Add(f);
                }
            }
            catch { }
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        /// <summary>PCSX 每次启动前把共享卡复制成它要读的 .sav；退出/保存后再同步回来。</summary>
        public static void CopyToGame(string cardPath, string gameSavePath)
        {
            try
            {
                if (!IsValidSize(cardPath, out long _)) return;
                Directory.CreateDirectory(Path.GetDirectoryName(gameSavePath));
                File.Copy(cardPath, gameSavePath, true);
            }
            catch { }
        }

        public static void CopyFromGame(string gameSavePath, string cardPath)
        {
            try
            {
                if (!IsValidSize(gameSavePath, out long _)) return;
                Directory.CreateDirectory(Path.GetDirectoryName(cardPath));
                File.Copy(gameSavePath, cardPath, true);
            }
            catch { }
        }
    }
}
