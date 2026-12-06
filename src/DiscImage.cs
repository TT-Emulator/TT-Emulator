using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>识别证据：给日志/测试用，记录读到了什么、匹配了哪条规则。</summary>
    internal sealed class DiscEvidence
    {
        public string Container = "";
        public string VolumeId = "";
        public string SystemId = "";
        public string RootEntries = "";
        public string Match = "";
        public int Confidence;
        public long Size;

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "{0} size={1} vol=[{2}] sys=[{3}] root=[{4}] match={5} conf={6}",
                Container, Size, VolumeId, SystemId, RootEntries, Match, Confidence);
        }
    }

    /// <summary>一条轨道：文件 + 起始偏移 + 长度 + 扇区布局。</summary>
    internal sealed class DiscTrack
    {
        public string FilePath = "";
        public long Offset;
        public long Length;
        public int SectorSize = 2048;
        public int UserOffset;
        public bool IsAudio;
        public int Number;

        public long Sectors { get { return SectorSize <= 0 ? 0 : Length / SectorSize; } }
    }

    /// <summary>
    /// 一个可随机读 2048 字节用户扇区的光盘镜像。
    /// 直接文件（ISO/CUE/CCD/GDI/MDX）走偏移；CSO/GZ/CHD 走各自的解码器。
    /// 只负责“容器 → 扇区”，不做机种判断（判断在 DiscIdentifier）。
    /// </summary>
    internal sealed class DiscImage : IDisposable
    {
        private readonly string _path;
        private readonly List<DiscTrack> _tracks = new List<DiscTrack>();
        private DiscTrack _data;
        private FileStream _file;
        private CsoReader _cso;
        private GzReader _gz;
        private ChdReader _chd;
        private long _sectors;

        public string Path { get { return _path; } }
        public string Container { get; private set; }
        public DiscTrack DataTrack { get { return _data; } }
        public IList<DiscTrack> Tracks { get { return _tracks; } }
        public long SectorCount { get { return _sectors; } }

        private DiscImage(string path, string container)
        {
            _path = path;
            Container = container ?? "";
        }

        public void Dispose()
        {
            if (_file != null) { try { _file.Dispose(); } catch { } _file = null; }
            if (_cso != null) { _cso.Dispose(); _cso = null; }
            if (_gz != null) { _gz.Dispose(); _gz = null; }
            if (_chd != null) { _chd.Dispose(); _chd = null; }
        }

        public static DiscImage Open(string path, out string error)
        {
            error = null;
            try
            {
                string ext = System.IO.Path.GetExtension(path ?? "").ToLowerInvariant();
                if (ext == ".m3u") return OpenM3u(path, out error);
                if (ext == ".cue") return OpenCue(path, out error);
                if (ext == ".ccd") return OpenCcd(path, out error);
                if (ext == ".gdi") return OpenGdi(path, out error);
                if (ext == ".cdi") return OpenCdi(path, out error);
                if (ext == ".mdx") return OpenMdx(path, out error);
                if (ext == ".cso" || ext == ".zso") return OpenCso(path, out error);
                if (ext == ".gz") return OpenGz(path, out error);
                if (ext == ".chd") return OpenChd(path, out error);
                if (ext == ".bin" || ext == ".img" || ext == ".iso" ||
                    ext == ".gcm" || ext == ".wbfs" || ext == ".rvz")
                {
                    return OpenRaw(path, out error);
                }
                error = "不支持的镜像扩展名：" + ext;
                return null;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                return null;
            }
        }

        public static bool IsDiscExtension(string ext)
        {
            switch ((ext ?? "").ToLowerInvariant())
            {
                case ".iso":
                case ".cue":
                case ".bin":
                case ".img":
                case ".ccd":
                case ".gdi":
                case ".cdi":
                case ".mdx":
                case ".cso":
                case ".zso":
                case ".gz":
                case ".chd":
                case ".m3u":
                case ".pbp":
                case ".xiso":
                case ".gcm":
                case ".rvz":
                case ".wbfs":
                case ".ciso":
                case ".gcz":
                case ".wad":
                case ".wud":
                case ".wux":
                case ".wua":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>读 2048 字节用户扇区；越界返回 false。</summary>
        public bool ReadSector(long lba, byte[] dst)
        {
            if (dst == null || dst.Length < 2048 || lba < 0) return false;
            if (_cso != null) return _cso.ReadSector(lba, dst);
            if (_gz != null) return _gz.ReadSector(lba, dst);
            if (_chd != null) return _chd.ReadSector(lba, dst);
            if (_data == null || _file == null) return false;
            if (lba >= _sectors) return false;
            long off = _data.Offset + lba * (long)_data.SectorSize + _data.UserOffset;
            if (off < 0 || off + 2048 > _data.Offset + _data.Length) return false;
            _file.Seek(off, SeekOrigin.Begin);
            int n = _file.Read(dst, 0, 2048);
            return n == 2048;
        }

        // ------------------------------------------------------------------ 容器

        private static DiscImage OpenRaw(string path, out string error)
        {
            error = null;
            long len = new FileInfo(path).Length;
            DiscImage img = new DiscImage(path, "RAW");
            img._file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            int geo = DetectGeometry(img._file, len);
            int sectorSize = geo == 0 ? 2048 : 2352;
            int userOff = 0;
            if (geo == 1) userOff = 16;
            else if (geo == 2) userOff = 24;
            DiscTrack t = new DiscTrack
            {
                FilePath = path,
                Offset = 0,
                Length = len,
                SectorSize = sectorSize,
                UserOffset = userOff,
                Number = 1
            };
            img._tracks.Add(t);
            img._data = t;
            img._sectors = t.Sectors;
            img.Container = geo == 0 ? "ISO/2048" : (geo == 2 ? "RAW/MODE2-2352" : "RAW/MODE1-2352");
            return img;
        }

        /// <summary>0=2048；1=2352 Mode1；2=2352 Mode2；-1=未知（先按 2048）。</summary>
        internal static int DetectGeometry(FileStream fs, long len)
        {
            try
            {
                if (len >= 2352)
                {
                    fs.Seek(15, SeekOrigin.Begin);
                    int mode = fs.ReadByte();
                    fs.Seek(0, SeekOrigin.Begin);
                    byte[] s = new byte[16];
                    if (fs.Read(s, 0, 16) == 16 &&
                        s[0] == 0 && s[1] == 0xFF && s[2] == 0xFF && s[3] == 0xFF &&
                        s[4] == 0xFF && s[5] == 0xFF && s[6] == 0xFF && s[7] == 0xFF &&
                        s[8] == 0xFF && s[9] == 0xFF && s[10] == 0xFF && s[11] == 0 &&
                        (mode == 1 || mode == 2))
                    {
                        return mode == 2 ? 2 : 1;
                    }
                }
                if (len % 2048 != 0)
                {
                    /* 没有同步头但长度是 2352 的整数倍：仍按 2352 试。 */
                    if (len % 2352 == 0) return 1;
                }
            }
            catch { }
            return 0;
        }

        private static DiscImage OpenCue(string path, out string error)
        {
            error = null;
            string text = ReadText(path);
            string dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)) ?? "";
            DiscImage img = new DiscImage(path, "CUE");
            string currentFile = null;
            DiscTrack current = null;
            List<DiscTrack> tracks = new List<DiscTrack>();
            string[] lines = text.Replace("\r", "").Split('\n');
            foreach (string raw in lines)
            {
                string line = raw.Trim().TrimStart('\uFEFF');
                if (line.Length == 0 || line.StartsWith("REM", StringComparison.OrdinalIgnoreCase)) continue;
                if (line.StartsWith("FILE ", StringComparison.OrdinalIgnoreCase))
                {
                    string name = CueQuoted(line.Substring(5).Trim());
                    if (name == null) { error = "CUE FILE 行格式错误"; return null; }
                    currentFile = System.IO.Path.IsPathRooted(name) ? name : System.IO.Path.Combine(dir, name);
                    continue;
                }
                if (line.StartsWith("TRACK ", StringComparison.OrdinalIgnoreCase))
                {
                    string[] p = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length < 3) continue;
                    int no;
                    int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out no);
                    current = new DiscTrack { FilePath = currentFile, Number = no };
                    DiscTrackCue.Apply(current, p[2]);
                    tracks.Add(current);
                    continue;
                }
                if (line.StartsWith("INDEX ", StringComparison.OrdinalIgnoreCase) && current != null)
                {
                    string[] p = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length < 3 || p[1] != "01") continue;
                    current.Offset = MsfToFrames(p[2]) * current.SectorSize;
                }
            }
            if (tracks.Count == 0) { error = "CUE 中没有 TRACK"; return null; }
            for (int i = 0; i < tracks.Count; i++)
            {
                DiscTrack t = tracks[i];
                if (string.IsNullOrEmpty(t.FilePath) || !File.Exists(t.FilePath))
                {
                    error = "CUE 引用的文件不存在：" + (t.FilePath ?? "(空)");
                    return null;
                }
                long fileLen = new FileInfo(t.FilePath).Length;
                long end = fileLen;
                if (i + 1 < tracks.Count &&
                    string.Equals(tracks[i + 1].FilePath, t.FilePath, StringComparison.OrdinalIgnoreCase))
                {
                    end = tracks[i + 1].Offset;
                }
                t.Length = Math.Max(0, end - t.Offset);
                img._tracks.Add(t);
            }
            /* 多轨盘（DC GD-ROM、PCE CD、PS1）用“最长数据轨”当主数据轨：
               第一轨常常是低密度区/前导数据，IP.BIN 和 PVD 在主数据轨上。 */
            img._data = LargestDataTrack(img._tracks);
            return Finish(img, error, "CUE");
        }

        private static DiscImage OpenCcd(string path, out string error)
        {
            error = null;
            string text = ReadText(path);
            string imgPath = System.IO.Path.ChangeExtension(path, ".img");
            if (!File.Exists(imgPath)) imgPath = System.IO.Path.ChangeExtension(path, ".IMG");
            if (!File.Exists(imgPath)) { error = "CCD 缺少同名 .img"; return null; }
            DiscImage img = new DiscImage(path, "CCD/IMG");
            long len = new FileInfo(imgPath).Length;
            List<DiscTrack> tracks = new List<DiscTrack>();
            DiscTrack current = null;
            foreach (string raw in text.Replace("\r", "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("[Track", StringComparison.OrdinalIgnoreCase))
                {
                    current = new DiscTrack
                    {
                        FilePath = imgPath,
                        Number = tracks.Count + 1,
                        SectorSize = 2352,
                        UserOffset = 16
                    };
                    tracks.Add(current);
                    continue;
                }
                if (current == null) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToUpperInvariant();
                string val = line.Substring(eq + 1).Trim();
                int n;
                if (key == "MODE" && int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                {
                    if (n == 0) { current.IsAudio = true; current.SectorSize = 2352; current.UserOffset = 0; }
                    else if (n == 2) { current.SectorSize = 2352; current.UserOffset = 24; }
                    else { current.SectorSize = 2352; current.UserOffset = 16; }
                }
                else if ((key == "INDEX 1" || key == "INDEX 01") &&
                    int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                {
                    current.Offset = (long)n * 2352L;
                }
            }
            if (tracks.Count == 0) { error = "CCD 中没有 [Track] 段"; return null; }
            for (int i = 0; i < tracks.Count; i++)
            {
                DiscTrack t = tracks[i];
                long end = len;
                if (i + 1 < tracks.Count && tracks[i + 1].Offset > t.Offset) end = tracks[i + 1].Offset;
                t.Length = Math.Max(0, end - t.Offset);
                img._tracks.Add(t);
            }
            img._data = LargestDataTrack(img._tracks);
            return Finish(img, error, "CCD/IMG");
        }

        private static DiscImage OpenGdi(string path, out string error)
        {
            error = null;
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length < 2) { error = "GDI 为空"; return null; }
            string dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)) ?? "";
            DiscImage img = new DiscImage(path, "GDI");
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                string[] p = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 6) continue;
                int no, type, sectorSize;
                long fileOff;
                int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out no);
                int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out type);
                int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out sectorSize);
                long.TryParse(p[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out fileOff);
                string name = p[4];
                string fp = System.IO.Path.IsPathRooted(name) ? name : System.IO.Path.Combine(dir, name);
                if (!File.Exists(fp)) { error = "GDI 引用的文件不存在：" + fp; return null; }
                DiscTrack t = new DiscTrack
                {
                    FilePath = fp,
                    Offset = fileOff,
                    Length = new FileInfo(fp).Length - fileOff,
                    SectorSize = sectorSize > 0 ? sectorSize : 2352,
                    UserOffset = type == 4 ? 16 : 0,
                    IsAudio = type != 4,
                    Number = no
                };
                if (!t.IsAudio && type == 4) t.UserOffset = ProbeUserOffset(fp, fileOff);
                img._tracks.Add(t);
            }
            img._data = LargestDataTrack(img._tracks);
            if (img._data == null) { error = "GDI 中没有数据轨"; return null; }
            return Finish(img, error, "GDI");
        }

        private static DiscImage OpenCdi(string path, out string error)
        {
            /* DiscJuggler：0 偏移没有 magic，尾部 size-8 是版本、size-4 是描述符长度。
               本机没有真实 CDI 样盘，所以只做“整盘按 2352 扫 IP.BIN”，
               扫不到就交给上层返回 Unknown，不按扩展名硬猜 Dreamcast。 */
            error = null;
            DiscImage img = new DiscImage(path, "CDI");
            img._file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            img._sectors = img._file.Length / 2352;
            img._data = new DiscTrack
            {
                FilePath = path,
                Offset = 0,
                Length = img._file.Length,
                SectorSize = 2352,
                UserOffset = 16
            };
            img._tracks.Add(img._data);
            return img;
        }

        private static DiscImage OpenMdx(string path, out string error)
        {
            error = null;
            byte[] head = new byte[64];
            using (FileStream fs = File.OpenRead(path))
            {
                if (fs.Read(head, 0, 64) != 64) { error = "MDX 头不完整"; return null; }
            }
            string tag = Encoding.ASCII.GetString(head, 0, 16).TrimEnd('\0');
            if (tag.IndexOf("MEDIA DESCRIPTOR", StringComparison.OrdinalIgnoreCase) < 0)
            {
                error = "不是 Daemon Tools MDX";
                return null;
            }
            long footerOffset = BitConverter.ToInt64(head, 0x30);
            long len = new FileInfo(path).Length;
            if (footerOffset < 64 || footerOffset > len) { error = "MDX footer 偏移不合理"; return null; }
            DiscImage img = new DiscImage(path, "MDX");
            img._file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            img._file.Seek(64, SeekOrigin.Begin);
            byte[] sync = new byte[16];
            img._file.Read(sync, 0, 16);
            bool raw = sync[0] == 0 && sync[1] == 0xFF && sync[11] == 0;
            int userOff = raw ? (sync[15] == 2 ? 24 : 16) : 0;
            DiscTrack t = new DiscTrack
            {
                FilePath = path,
                Offset = 64,
                Length = footerOffset - 64,
                SectorSize = raw ? 2352 : 2048,
                UserOffset = userOff,
                Number = 1
            };
            img._tracks.Add(t);
            img._data = t;
            return Finish(img, error, "MDX");
        }

        private static DiscImage OpenCso(string path, out string error)
        {
            error = null;
            CsoReader r = CsoReader.Open(path, out error);
            if (r == null) return null;
            DiscImage img = new DiscImage(path, r.Container);
            img._cso = r;
            img._sectors = r.TotalBytes / 2048;
            img._data = new DiscTrack { FilePath = path, Number = 1, SectorSize = 2048 };
            img._tracks.Add(img._data);
            return img;
        }

        private static DiscImage OpenGz(string path, out string error)
        {
            error = null;
            GzReader r;
            try { r = new GzReader(path); }
            catch (Exception ex) { error = "gzip 解压失败：" + ex.Message; return null; }
            DiscImage img = new DiscImage(path, "GZ");
            img._gz = r;
            img._sectors = long.MaxValue;
            img._data = new DiscTrack { FilePath = path, Number = 1, SectorSize = 2048 };
            img._tracks.Add(img._data);
            return img;
        }

        private static DiscImage OpenChd(string path, out string error)
        {
            error = null;
            ChdReader r = ChdReader.Open(path, out error);
            if (r == null) return null;
            DiscImage img = new DiscImage(path, "CHD");
            img._chd = r;
            img._sectors = r.SectorCount;
            img._data = new DiscTrack { FilePath = path, Number = 1, SectorSize = 2048 };
            img._tracks.Add(img._data);
            return img;
        }

        private static DiscImage OpenM3u(string path, out string error)
        {
            error = null;
            string dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)) ?? "";
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim().TrimStart('\uFEFF');
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                string fp = System.IO.Path.IsPathRooted(line) ? line : System.IO.Path.Combine(dir, line);
                if (!File.Exists(fp)) { error = "m3u 引用的文件不存在：" + fp; return null; }
                DiscImage img = Open(fp, out error);
                if (img != null) { img.Container = "M3U/" + img.Container; return img; }
                return null;
            }
            error = "m3u 为空";
            return null;
        }

        private static DiscTrack LargestDataTrack(IList<DiscTrack> tracks)
        {
            DiscTrack best = null;
            foreach (DiscTrack t in tracks)
            {
                if (t.IsAudio || t.SectorSize <= 0 || t.Length <= 0) continue;
                if (best == null || t.Length > best.Length) best = t;
            }
            return best;
        }

        private static DiscImage Finish(DiscImage img, string error, string container)
        {
            if (img._data == null) return null;
            img._file = new FileStream(img._data.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            img._sectors = img._data.Sectors;
            img.Container = container;
            return img;
        }

        private static string CueQuoted(string value)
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

        private static long MsfToFrames(string msf)
        {
            string[] p = msf.Split(':');
            if (p.Length != 3) return 0;
            int m, s, f;
            int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out m);
            int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out s);
            int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out f);
            return (long)m * 60L * 75L + (long)s * 75L + f;
        }

        private static string ReadText(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            try { return new UTF8Encoding(false, true).GetString(bytes); }
            catch
            {
                try { return Encoding.GetEncoding(936).GetString(bytes); }
                catch { return Encoding.Default.GetString(bytes); }
            }
        }

        private static int ProbeUserOffset(string path, long fileOffset)
        {
            try
            {
                using (FileStream fs = File.OpenRead(path))
                {
                    fs.Seek(fileOffset + 15, SeekOrigin.Begin);
                    int mode = fs.ReadByte();
                    return mode == 2 ? 24 : 16;
                }
            }
            catch { return 16; }
        }
    }

    /// <summary>把 CUE 的 TRACK 模式套到轨道上。</summary>
    internal static class DiscTrackCue
    {
        public static void Apply(DiscTrack t, string mode)
        {
            switch ((mode ?? "").ToUpperInvariant())
            {
                case "AUDIO":
                    t.IsAudio = true;
                    t.SectorSize = 2352;
                    t.UserOffset = 0;
                    break;
                case "MODE1/2048":
                case "MODE2/2048":
                    t.SectorSize = 2048;
                    t.UserOffset = 0;
                    break;
                case "MODE1/2352":
                    t.SectorSize = 2352;
                    t.UserOffset = 16;
                    break;
                case "MODE2/2352":
                    t.SectorSize = 2352;
                    t.UserOffset = 24;
                    break;
                default:
                    t.SectorSize = 2352;
                    t.UserOffset = 16;
                    break;
            }
        }
    }
}
