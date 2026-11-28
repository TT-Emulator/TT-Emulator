using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// 光盘镜像转换：把 MDX / ISO / Cue+Bin / CCD / CHD 转成核心能直接读的
    /// ISO 或 Cue+Bin；有 chdman.exe 时可再转 CHD。
    ///
    /// 关键点：
    /// - MDX（Daemon Tools Media Descriptor）是“64 字节头 + 2048 字节 ISO 数据 + 尾部元数据”，
    ///   核心不认这个容器，所以先剥离成 ISO；
    /// - PS1/Saturn 如果含 CD 音轨，ISO 会丢音轨，必须用 Cue+Bin/CHD；
    /// - 转换不做 ECC 重算：源是 2048 时输出 2048 的 Cue/Bin（MODE1/2048），
    ///   源是 2352 时原样复制扇区。
    /// </summary>
    internal static class DiscImageConverter
    {
        internal sealed class Track
        {
            public string FilePath;
            public long Offset;
            public long Length;
            public string Mode;          // AUDIO / MODE1/2352 / MODE1/2048 / MODE2/2352
            public int Number;

            public bool IsAudio { get { return Mode.StartsWith("AUDIO", StringComparison.OrdinalIgnoreCase); } }
            public int SectorSize { get { return Mode.EndsWith("/2048", StringComparison.OrdinalIgnoreCase) ? 2048 : 2352; } }
            public int DataOffset
            {
                get
                {
                    if (SectorSize == 2048) return 0;
                    if (Mode.StartsWith("MODE1", StringComparison.OrdinalIgnoreCase)) return 16;
                    if (Mode.StartsWith("MODE2", StringComparison.OrdinalIgnoreCase)) return 24; // Mode2/Form1
                    return 0;
                }
            }
        }

        internal sealed class Layout
        {
            public string SourcePath;
            public string Format;
            public string TempDir;
            public readonly List<Track> Tracks = new List<Track>();
            public long TotalBytes;
            public string Warning;
        }

        public static readonly string[] SourceExtensions = { ".mdx", ".iso", ".cue", ".bin", ".ccd", ".chd", ".img" };
        public static readonly string[] TargetFormats = { "ISO", "CUE/BIN", "CHD" };

        public static string FormatName(string path)
        {
            string ext = Path.GetExtension(path ?? "").ToLowerInvariant();
            switch (ext)
            {
                case ".mdx": return "MDX（Daemon Tools）";
                case ".iso": return "ISO（2048）";
                case ".cue": return "Cue/Bin";
                case ".bin": return "Bin（需同名 .cue）";
                case ".ccd": return "CCD/IMG";
                case ".img": return "IMG（原始 2352）";
                case ".chd": return "CHD";
                default: return "未知";
            }
        }

        public static Layout Inspect(string source)
        {
            string ext = Path.GetExtension(source ?? "").ToLowerInvariant();
            if (ext == ".cue") return ParseCue(source);
            if (ext == ".bin")
            {
                string cue = Path.ChangeExtension(source, ".cue");
                if (!File.Exists(cue)) throw new NotSupportedException("单独的 .bin 没有同名 .cue，无法知道轨道布局；请提供 .cue 或 .mdx/.iso。");
                return ParseCue(cue);
            }
            if (ext == ".mdx") return ParseMdx(source);
            if (ext == ".iso") return ParseIso(source);
            if (ext == ".ccd") return ParseCcd(source);
            if (ext == ".img") return ParseImg(source);
            if (ext == ".chd") return ExtractChd(source);
            throw new NotSupportedException("不认识的镜像扩展名：" + ext);
        }

        /// <summary>目标格式：ISO / CUE/BIN / CHD；返回实际输出文件（主文件）。</summary>
        public static string Convert(string source, string targetFormat, string destPath, Action<int, string> progress)
        {
            Layout layout = Inspect(source);
            try
            {
                switch ((targetFormat ?? "").ToUpperInvariant())
                {
                    case "ISO":
                        return WriteIso(layout, destPath, progress);
                    case "CUE/BIN":
                    case "CUE":
                        return WriteCueBin(layout, destPath, progress);
                    case "CHD":
                        return WriteChd(layout, destPath, progress);
                    default:
                        throw new NotSupportedException("目标格式只支持 ISO / CUE/BIN / CHD。");
                }
            }
            finally
            {
                if (!string.IsNullOrEmpty(layout.TempDir))
                {
                    try { Directory.Delete(layout.TempDir, true); } catch { }
                }
            }
        }

        // ---------------------------------------------------------------- 解析

        private static Layout ParseIso(string path)
        {
            long len = new FileInfo(path).Length;
            if (len <= 0 || len % 2048 != 0)
                throw new InvalidDataException("ISO 大小不是 2048 的整数倍，可能不是数据 ISO。");
            Layout l = new Layout { SourcePath = path, Format = "ISO", TotalBytes = len };
            l.Tracks.Add(new Track { FilePath = path, Offset = 0, Length = len, Mode = "MODE1/2048", Number = 1 });
            return l;
        }

        private static Layout ParseMdx(string path)
        {
            long len = new FileInfo(path).Length;
            if (len < 64 + 2048) throw new InvalidDataException("MDX 文件太小。");
            byte[] head = new byte[64];
            using (FileStream fs = File.OpenRead(path)) fs.Read(head, 0, 64);
            string tag = Encoding.ASCII.GetString(head).TrimEnd('\0');
            if (tag.IndexOf("MEDIA DESCRIPTOR", StringComparison.OrdinalIgnoreCase) < 0)
                throw new InvalidDataException("不是 Daemon Tools MDX（缺少 MEDIA DESCRIPTOR 头）。");
            // 7-Zip 的 MDX 解析结果：Offset 64，物理 ISO 大小 = 文件大小 - 64 - 尾部元数据。
            // 尾部通常是 0~20 KB 的 MDX 元数据；只取 2048 整数倍部分。
            long payload = len - 64;
            long isoLen = payload - (payload % 2048);
            /* MDX 尾部可能有 0~20 KB 元数据；用 ISO9660 PVD 的 volume_space_size 精确截断，
               否则尾部会被当成第 206042 个扇区写进 ISO。 */
            try
            {
                using (FileStream fs = File.OpenRead(path))
                {
                    fs.Seek(64 + 16 * 2048 + 80, SeekOrigin.Begin);
                    byte[] sizeBuf = new byte[4];
                    if (fs.Read(sizeBuf, 0, 4) == 4)
                    {
                        uint sectors = BitConverter.ToUInt32(sizeBuf, 0);
                        long byPvd = (long)sectors * 2048L;
                        if (byPvd > 0 && byPvd <= payload) isoLen = byPvd;
                    }
                }
            }
            catch { }
            if (isoLen <= 0) throw new InvalidDataException("MDX 中没有 2048 字节 ISO 数据。");
            Layout l = new Layout
            {
                SourcePath = path,
                Format = "MDX",
                TotalBytes = isoLen,
                Warning = "MDX 按数据 ISO 处理；若原盘含 CD 音轨，ISO 会丢失音轨。"
            };
            l.Tracks.Add(new Track { FilePath = path, Offset = 64, Length = isoLen, Mode = "MODE1/2048", Number = 1 });
            return l;
        }

        private static Layout ParseCue(string path)
        {
            string text = ReadCueText(path);

            Layout l = new Layout { SourcePath = path, Format = "Cue/Bin" };
            string dir = Path.GetDirectoryName(Path.GetFullPath(path));
            string currentFile = null;
            Track current = null;
            string[] lines = text.Replace("\r", "").Split('\n');
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("REM", StringComparison.OrdinalIgnoreCase)) continue;
                if (line.StartsWith("FILE ", StringComparison.OrdinalIgnoreCase))
                {
                    currentFile = CueQuote(line.Substring(5).Trim());
                    if (currentFile == null) throw new InvalidDataException("CUE FILE 行格式错误。");
                    currentFile = Path.Combine(dir, currentFile);
                    continue;
                }
                if (line.StartsWith("TRACK ", StringComparison.OrdinalIgnoreCase))
                {
                    string[] p = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length < 3) continue;
                    int number;
                    if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) continue;
                    current = new Track { FilePath = currentFile, Mode = p[2].ToUpperInvariant(), Number = number };
                    current.Offset = 0;
                    l.Tracks.Add(current);
                    continue;
                }
                if (line.StartsWith("INDEX ", StringComparison.OrdinalIgnoreCase) && current != null)
                {
                    string[] p = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length < 3) continue;
                    if (p[1] != "01") continue; // 只关心轨道起始
                    current.Offset = FramesToBytes(p[2], current.SectorSize);
                }
            }
            if (l.Tracks.Count == 0) throw new InvalidDataException("CUE 中没有 TRACK。");
            foreach (Track t in l.Tracks)
            {
                if (string.IsNullOrEmpty(t.FilePath) || !File.Exists(t.FilePath))
                    throw new FileNotFoundException("CUE 引用的文件不存在：" + (t.FilePath ?? "(空)"));
            }
            for (int i = 0; i < l.Tracks.Count; i++)
            {
                Track t = l.Tracks[i];
                long fileLen = new FileInfo(t.FilePath).Length;
                long end = fileLen;
                if (i + 1 < l.Tracks.Count && string.Equals(l.Tracks[i + 1].FilePath, t.FilePath, StringComparison.OrdinalIgnoreCase))
                    end = l.Tracks[i + 1].Offset;
                t.Length = Math.Max(0, end - t.Offset);
                if (t.SectorSize > 0 && t.Length % t.SectorSize != 0)
                    l.Warning = "轨道 " + t.Number + " 不是完整扇区长度，已按整数扇区处理。";
            }
            l.TotalBytes = 0;
            foreach (Track t in l.Tracks) l.TotalBytes += t.Length;
            return l;
        }

        private static string ReadCueText(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch
            {
                try { return Encoding.GetEncoding(936).GetString(bytes); }
                catch { return Encoding.Default.GetString(bytes); }
            }
        }

        private static string CueQuote(string value)
        {
            if (value.Length == 0) return null;
            if (value[0] == '"')
            {
                int end = value.IndexOf('"', 1);
                if (end < 0) return null;
                return value.Substring(1, end - 1);
            }
            int sp = value.IndexOf(' ');
            return sp < 0 ? value : value.Substring(0, sp);
        }

        private static long FramesToBytes(string mmssff, int sectorSize)
        {
            string[] p = mmssff.Split(':');
            if (p.Length != 3) throw new InvalidDataException("CUE INDEX 时间格式错误：" + mmssff);
            int m = int.Parse(p[0], CultureInfo.InvariantCulture);
            int s = int.Parse(p[1], CultureInfo.InvariantCulture);
            int f = int.Parse(p[2], CultureInfo.InvariantCulture);
            return ((long)m * 60L * 75L + (long)s * 75L + f) * sectorSize;
        }

        private static Layout ParseImg(string path)
        {
            long len = new FileInfo(path).Length;
            if (len <= 0 || len % 2352 != 0)
                throw new InvalidDataException("IMG 大小不是 2352 的整数倍；若它是 2048 数据 ISO，请改扩展名 .iso。");
            string mode = "MODE2/2352";
            using (FileStream fs = File.OpenRead(path))
            {
                byte[] h = new byte[16];
                fs.Read(h, 0, 16);
                if (h[0] == 0 && h[1] == 0xFF && h[11] == 0 && h[15] == 1) mode = "MODE1/2352";
                else if (h[0] == 0 && h[1] == 0xFF && h[11] == 0 && h[15] == 2) mode = "MODE2/2352";
            }
            Layout l = new Layout
            {
                SourcePath = path,
                Format = "IMG",
                TotalBytes = len,
                Warning = "裸 IMG 没有 TOC；整段按一条数据轨处理，若含 CD 音轨请优先找原 .cue/.ccd。"
            };
            l.Tracks.Add(new Track { FilePath = path, Offset = 0, Length = len, Mode = mode, Number = 1 });
            return l;
        }

        private static Layout ParseCcd(string path)
        {
            string text = ReadCueText(path);
            string dir = Path.GetDirectoryName(Path.GetFullPath(path));
            string img = Path.ChangeExtension(path, ".img");
            if (!File.Exists(img)) img = Path.ChangeExtension(path, ".IMG");
            if (!File.Exists(img)) throw new FileNotFoundException("CCD 缺少同名 .img：" + img);
            long imgLen = new FileInfo(img).Length;
            Layout l = new Layout { SourcePath = path, Format = "CCD/IMG" };
            Track current = null;
            foreach (string raw in text.Replace("\r", "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("[Track", StringComparison.OrdinalIgnoreCase))
                {
                    current = new Track { FilePath = img, Mode = "MODE1/2352", Number = l.Tracks.Count + 1 };
                    l.Tracks.Add(current);
                    continue;
                }
                if (current == null) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToUpperInvariant();
                string value = line.Substring(eq + 1).Trim();
                int n;
                if (key == "MODE" && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                {
                    if (n == 0) current.Mode = "AUDIO";
                    else if (n == 2) current.Mode = "MODE2/2352";
                    else current.Mode = "MODE1/2352";
                }
                else if ((key == "INDEX 1" || key == "INDEX 01") &&
                    int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                {
                    current.Offset = (long)n * 2352L;
                }
            }
            if (l.Tracks.Count == 0) throw new InvalidDataException("CCD 中没有 [Track] 段。");
            for (int i = 0; i < l.Tracks.Count; i++)
            {
                Track t = l.Tracks[i];
                long end = imgLen;
                if (i + 1 < l.Tracks.Count && l.Tracks[i + 1].Offset > t.Offset)
                    end = l.Tracks[i + 1].Offset;
                t.Length = Math.Max(0, end - t.Offset);
            }
            l.TotalBytes = 0;
            foreach (Track t in l.Tracks) l.TotalBytes += t.Length;
            l.Warning = "CCD 按标准 CloneCD MODE=0/1/2 解析；异常 CCD 请先转 CUE。";
            return l;
        }

        // ---------------------------------------------------------------- 输出

        private static string WriteIso(Layout l, string dest, Action<int, string> progress)
        {
            Track data = null;
            foreach (Track t in l.Tracks) if (!t.IsAudio) { data = t; break; }
            if (data == null) throw new NotSupportedException("没有数据轨，不能输出 ISO（纯音频盘请用 CUE/BIN）。");
            if (l.Tracks.Count > 1)
                l.Warning = (l.Warning == null ? "" : l.Warning + " ") + "已忽略音频轨，ISO 只保留第一条数据轨。";
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(dest)));
            long total = data.Length / data.SectorSize;
            using (FileStream input = File.OpenRead(data.FilePath))
            using (FileStream output = File.Create(dest))
            {
                input.Seek(data.Offset, SeekOrigin.Begin);
                byte[] buf = new byte[1024 * 1024];
                long done = 0;
                int dataOffset = data.DataOffset;
                long remaining = data.Length;
                while (done < total && remaining > 0)
                {
                    int n = input.Read(buf, 0, (int)Math.Min(buf.Length, remaining));
                    if (n <= 0) break;
                    remaining -= n;
                    int sectors = n / data.SectorSize;
                    byte[] outBuf = new byte[sectors * 2048];
                    for (int i = 0; i < sectors; i++)
                        Buffer.BlockCopy(buf, i * data.SectorSize + dataOffset, outBuf, i * 2048, Math.Min(2048, n - i * data.SectorSize - dataOffset));
                    output.Write(outBuf, 0, outBuf.Length);
                    done += sectors;
                    if (progress != null) progress((int)(done * 100 / total), "写入 ISO " + done + "/" + total + " 扇区");
                }
            }
            if (l.Warning != null && progress != null) progress(100, l.Warning);
            return dest;
        }

        private static string WriteCueBin(Layout l, string dest, Action<int, string> progress)
        {
            string cuePath = dest;
            if (!cuePath.EndsWith(".cue", StringComparison.OrdinalIgnoreCase))
                cuePath = Path.ChangeExtension(cuePath, ".cue");
            string dir = Path.GetDirectoryName(Path.GetFullPath(cuePath));
            string baseName = Path.GetFileNameWithoutExtension(cuePath);
            Directory.CreateDirectory(dir);
            StringBuilder cue = new StringBuilder();
            long total = l.TotalBytes <= 0 ? 1 : l.TotalBytes;
            long done = 0;
            for (int i = 0; i < l.Tracks.Count; i++)
            {
                Track t = l.Tracks[i];
                string binName = l.Tracks.Count == 1 ? baseName + ".bin" : baseName + " (Track " + (i + 1) + ").bin";
                string binPath = Path.Combine(dir, binName);
                using (FileStream input = File.OpenRead(t.FilePath))
                using (FileStream output = File.Create(binPath))
                {
                    input.Seek(t.Offset, SeekOrigin.Begin);
                    byte[] buf = new byte[1024 * 1024];
                    long left = t.Length;
                    while (left > 0)
                    {
                        int n = input.Read(buf, 0, (int)Math.Min(buf.Length, left));
                        if (n <= 0) break;
                        output.Write(buf, 0, n);
                        left -= n;
                        done += n;
                        if (progress != null) progress((int)(done * 100 / total), "复制轨道 " + (i + 1) + "…");
                    }
                }
                cue.AppendLine("FILE \"" + binName + "\" BINARY");
                cue.AppendLine("  TRACK " + (i + 1).ToString("00") + " " + t.Mode);
                cue.AppendLine("    INDEX 01 00:00:00");
            }
            File.WriteAllText(cuePath, cue.ToString(), Encoding.UTF8);
            if (l.Warning != null && progress != null) progress(100, l.Warning);
            return cuePath;
        }

        private static string WriteChd(Layout l, string dest, Action<int, string> progress)
        {
            string chdman = FindChdman();
            if (chdman == null)
                throw new NotSupportedException("没有找到 chdman.exe。请把 chdman.exe 放到程序目录或 tools\\ 下，或先转成 CUE/BIN。");
            string temp = Path.Combine(Path.GetTempPath(), "retrotool-chd-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                string cue = WriteCueBin(l, Path.Combine(temp, "disc.cue"), progress);
                RunProcess(chdman, "createcd -i \"" + cue + "\" -o \"" + dest + "\" -f");
                return dest;
            }
            finally
            {
                try { Directory.Delete(temp, true); } catch { }
            }
        }

        private static Layout ExtractChd(string path)
        {
            string chdman = FindChdman();
            if (chdman == null)
                throw new NotSupportedException("没有找到 chdman.exe，无法读取 CHD。请把 chdman.exe 放到程序目录或 tools\\ 下。");
            string temp = Path.Combine(Path.GetTempPath(), "retrotool-chd-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            string cue = Path.Combine(temp, "disc.cue");
            RunProcess(chdman, "extractcd -i \"" + path + "\" -o \"" + cue + "\" -f");
            Layout l = ParseCue(cue);
            l.TempDir = temp;
            l.Format = "CHD";
            return l;
        }

        internal static string FindChdman()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates =
            {
                Path.Combine(baseDir, "chdman.exe"),
                Path.Combine(baseDir, "tools", "chdman.exe"),
                Path.Combine(baseDir, "tools", "mame", "chdman.exe")
            };
            foreach (string c in candidates) if (File.Exists(c)) return c;
            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string d in path.Split(';'))
            {
                try
                {
                    string p = Path.Combine(d.Trim(), "chdman.exe");
                    if (File.Exists(p)) return p;
                }
                catch { }
            }
            return null;
        }

        private static void RunProcess(string exe, string args)
        {
            ProcessStartInfo psi = new ProcessStartInfo(exe, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (Process p = Process.Start(psi))
            {
                string so = p.StandardOutput.ReadToEnd();
                string se = p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0)
                    throw new InvalidOperationException("chdman 失败（" + p.ExitCode + "）：" + (se + so).Trim());
            }
        }
    }
}
