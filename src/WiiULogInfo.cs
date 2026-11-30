using System;
using System.IO;
using System.Text.RegularExpressions;

namespace RetroTool
{
    /// <summary>从 Cemu 的 log.txt 里解析“Loaded title”信息（标题名、TitleId、版本、区域）。</summary>
    internal sealed class WiiULogInfo
    {
        public string Name;
        public string TitleId;
        public string Version;
        public string Region;

        public static WiiULogInfo Parse(string logPath)
        {
            try
            {
                if (!File.Exists(logPath)) return null;
                string[] lines = File.ReadAllLines(logPath);
                int start = -1;
                for (int i = lines.Length - 1; i >= 0; i--)
                {
                    if (lines[i].IndexOf("Loaded title", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        start = i;
                        break;
                    }
                }
                if (start < 0) return null;
                WiiULogInfo info = new WiiULogInfo();
                for (int i = start; i < lines.Length; i++)
                {
                    string line = lines[i];
                    if (i > start && line.IndexOf("Run title", StringComparison.OrdinalIgnoreCase) >= 0) break;
                    Match m = Regex.Match(line, @"TitleId:\s*([0-9A-Fa-f-]{8,})");
                    if (m.Success && string.IsNullOrEmpty(info.TitleId)) info.TitleId = m.Groups[1].Value;
                    m = Regex.Match(line, @"TitleVersion:\s*v?(\d+)");
                    if (m.Success && string.IsNullOrEmpty(info.Version)) info.Version = m.Groups[1].Value;
                    m = Regex.Match(line, @"TitleRegion:\s*(\w+)");
                    if (m.Success && string.IsNullOrEmpty(info.Region)) info.Region = m.Groups[1].Value;
                    m = Regex.Match(line, @"saves[\\/]+NINTENDO_WII_U[\\/]+([^\\/]+)[\\/]+Cemu");
                    if (m.Success && string.IsNullOrEmpty(info.Name)) info.Name = m.Groups[1].Value;
                }
                if (string.IsNullOrEmpty(info.TitleId) && string.IsNullOrEmpty(info.Name)) return null;
                if (string.IsNullOrEmpty(info.Version)) info.Version = "0";
                if (string.IsNullOrEmpty(info.Region)) info.Region = "??";
                if (string.IsNullOrEmpty(info.Name)) info.Name = "Unknown";
                return info;
            }
            catch
            {
                return null;
            }
        }
    }
}
