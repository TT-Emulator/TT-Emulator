using System;
using System.Collections.Generic;
using System.IO;

namespace RetroTool
{
    /// <summary>
    /// “这张记忆卡正在被某个核心占用”的进程内登记表。
    /// MainForm 在载入/关闭游戏时 Mark/Release；记忆卡管理器据此把卡切成只读模式。
    /// </summary>
    internal static class CardUsage
    {
        private static readonly object Lock = new object();
        private static readonly Dictionary<string, string> Owners =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static void Clear()
        {
            lock (Lock) Owners.Clear();
        }

        public static void Mark(string path, string owner)
        {
            if (string.IsNullOrEmpty(path)) return;
            string key;
            try { key = Path.GetFullPath(path); } catch { key = path; }
            lock (Lock) Owners[key] = string.IsNullOrEmpty(owner) ? "核心" : owner;
        }

        public static void Release(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            string key;
            try { key = Path.GetFullPath(path); } catch { key = path; }
            lock (Lock) Owners.Remove(key);
        }

        public static bool IsInUse(string path, out string owner)
        {
            owner = null;
            if (string.IsNullOrEmpty(path)) return false;
            string key;
            try { key = Path.GetFullPath(path); } catch { key = path; }
            lock (Lock) return Owners.TryGetValue(key, out owner);
        }

        public static string[] OwnersSnapshot()
        {
            lock (Lock) return new List<string>(Owners.Keys).ToArray();
        }
    }
}
