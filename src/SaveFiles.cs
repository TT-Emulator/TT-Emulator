using System;
using System.Collections.Generic;
using System.IO;

namespace RetroTool
{
    /// <summary>一份候选原生存档（游戏文件夹下的 .sav/.srm）。</summary>
    internal sealed class SaveCandidate
    {
        public string Path;
        public string Name;
        public long Length;
        public int Index;      // 展示用的“存档 N”
        public bool Valid;
        public bool Blank;          // 全 0/全 FF：空存档（不是损坏）
        public string InvalidReason;

        public override string ToString()
        {
            string tag = Valid ? "有效" : "无效";
            return string.Format("存档 {0}  {1}  ({2}, {3})", Index, Name, FormatSize(Length), tag);
        }

        private static string FormatSize(long n)
        {
            if (n < 1024) return n + " B";
            if (n < 1024 * 1024) return (n / 1024.0).ToString("0.#") + " KB";
            return (n / (1024.0 * 1024.0)).ToString("0.#") + " MB";
        }
    }

    /// <summary>
    /// 原生存档的扫描与有效性判断：按机种允许的尺寸 + 非全 0/全 FF。
    /// 游戏文件夹名直接来自 ROM 名；同目录多份存档时由界面让用户选，选中哪份就写回哪份。
    /// </summary>
    internal static class SaveFiles
    {
        public static List<SaveCandidate> Scan(RetroPlatform platform, string dir)
        {
            var list = new List<SaveCandidate>();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return list;
            string[] files;
            try { files = Directory.GetFiles(dir); }
            catch { return list; }
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (string f in files)
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext != ".sav" && ext != ".srm") continue;
                string name = Path.GetFileName(f);
                if (name.IndexOf(".invalid_", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (name.IndexOf(".bak_", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                var c = new SaveCandidate { Path = f, Name = name, Length = new FileInfo(f).Length };
                string why;
                c.Valid = IsValid(platform, c, out why);
                c.InvalidReason = why;
                c.Index = list.Count + 1;
                list.Add(c);
            }
            return list;
        }

        public static bool IsValid(RetroPlatform platform, SaveCandidate c, out string reason)
        {
            reason = null;
            long n = c.Length;
            if (n <= 0) { reason = "文件为空"; return false; }
            if (!SizeOk(platform, n)) { reason = "大小 " + n + " B 不符合该机种存档尺寸"; return false; }
            c.Blank = AllSame(c.Path);
            return true;
        }

        public static bool SizeOk(RetroPlatform platform, long n)
        {
            switch (platform)
            {
                case RetroPlatform.GB:
                    return n == 2048 || n == 8192 || n == 32768 || n == 65536;
                case RetroPlatform.GBC:
                    return n == 8192 || n == 32768 || n == 65536;
                case RetroPlatform.GBA:
                    return n == 512 || n == 8192 || n == 32768 || n == 65536 || n == 131072;
                case RetroPlatform.NDS:
                    return n >= 512 && n <= 1024 * 1024 && (n % 512 == 0);
                case RetroPlatform.FC:
                    return n == 2048 || n == 8192 || n == 32768;
                case RetroPlatform.SFC:
                    return n == 2048 || n == 8192 || n == 32768 || n == 65536 || n == 131072;
                case RetroPlatform.MD:
                    return n == 8192 || n == 16384 || n == 32768 || n == 65536 || n == 131072;
                case RetroPlatform.Pce:
                    return n == 2048 || n == 8192;
                case RetroPlatform.PceCd:
                    return n == 2048;
                case RetroPlatform.SS:
                    return n == 32768;
                case RetroPlatform.PS:
                    return n == 131072;
                default:
                    return n > 0;
            }
        }

        private static bool AllSame(string path)
        {
            try
            {
                using (FileStream fs = File.OpenRead(path))
                {
                    byte[] buf = new byte[65536];
                    int n = fs.Read(buf, 0, buf.Length);
                    if (n <= 0) return true;
                    byte first = buf[0];
                    for (int i = 0; i < n; i++) if (buf[i] != first) return false;
                    /* 只检查前 64 KB 足以识别空卡；后面正常存档不会全 0/FF。 */
                    return true;
                }
            }
            catch { return false; }
        }

        /// <summary>默认存档名：save1.sav；已存在则找 saveN.sav 空位（不覆盖已有文件）。</summary>
        public static string DefaultPath(string dir)
        {
            Directory.CreateDirectory(dir);
            for (int i = 1; i < 1000; i++)
            {
                string p = Path.Combine(dir, "save" + i + ".sav");
                if (!File.Exists(p)) return p;
            }
            return Path.Combine(dir, "save1.sav");
        }

        public static string RtcPath(string savePath)
        {
            return Path.ChangeExtension(savePath, ".rtc");
        }
    }
}
