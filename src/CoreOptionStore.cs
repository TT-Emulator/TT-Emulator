using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>按机种保存“专业核心选项”覆盖值；文件在 config\core-options\&lt;tabId&gt;.txt。</summary>
    internal static class CoreOptionStore
    {
        public static string Dir
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config", "core-options"); }
        }

        public static string PathFor(string tabId)
        {
            return Path.Combine(Dir, (tabId ?? "unknown") + ".txt");
        }

        public static Dictionary<string, string> Load(string tabId)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                string p = PathFor(tabId);
                if (!File.Exists(p)) return map;
                foreach (string raw in File.ReadAllLines(p, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    map[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
            }
            catch { }
            return map;
        }

        public static void Save(string tabId, Dictionary<string, string> map)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var sb = new StringBuilder();
                sb.AppendLine("# RetroTool 专业核心选项（key=value；删除本文件或清空即恢复核心默认）");
                foreach (var kv in map)
                {
                    if (string.IsNullOrEmpty(kv.Key)) continue;
                    sb.Append(kv.Key).Append('=').Append(kv.Value ?? "").AppendLine();
                }
                File.WriteAllText(PathFor(tabId), sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }
    }
}
