using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace RetroTool
{
    /// <summary>街机 romset 索引里的一条：romset 短名 / 基板 / 内容签名 / 文件数 / 游戏全名。</summary>
    internal sealed class ArcadeRomEntry
    {
        public string Romset;
        public string Board;
        public ulong SignatureAll;
        public int CountAll;
        public ulong SignatureOwn;
        public int CountOwn;
        public string Description;
        /// <summary>split 集依赖的父 romset（DAT 的 romof）；空 = 自带全部 ROM。</summary>
        public string Parent;
    }

    /// <summary>区域识别索引里的一条：romset 的“自有 ROM” CRC 集合 + 最大 ROM + key 信息。</summary>
    internal sealed class ArcadeCrcSet
    {
        public string Romset;
        public string Board;
        public uint MaxCrc;
        public string KeyName;
        public string KeyCrc;
        public string M1Name;
        public long M1Size;
        public string M1Crc;
        public uint[] Crcs;
    }

    /// <summary>按内容匹配到的区域版本。</summary>
    internal sealed class ArcadeContentMatch
    {
        public ArcadeCrcSet Set;
        public double Coverage;   // 该 set 的 ROM 有多少比例出现在 zip 里
        public int Hits;
        public int Extra;         // zip 里不属于该 set 的文件数
        public bool SameName;
    }

    /// <summary>
    /// 街机 ROM 内容识别（2026-12-13）：
    ///
    /// FBNeo 只认“压缩包文件名 = romset 短名”，用户把 `sf2ce.zip` 改成
    /// `Street Fighter II.zip` 就认不出。这里用 FBNeo DAT 生成一份索引
    /// （assets\arcade\arcade-index.tsv，9,897 条 / 约 650 KB），
    /// 把 zip 内所有文件的 (size, CRC32) 排序后算 FNV-1a 64 签名，
    /// 与索引比对就能在“改名”的情况下认出 romset，再在同目录硬链接/复制一份
    /// 正确名字的 zip 给核心（`config\arcade-temp\`）。
    ///
    /// 索引由 tools\BuildArcadeIndex.exe 从 FBNeo Arcade DAT 生成；索引缺失时本类静默退化，
    /// 行为回到“只认文件名”。7z 不参与内容识别（ZipArchive 解不了 7z），仍按文件名走。
    /// </summary>
    internal static class ArcadeRomIndex
    {
        private static readonly object Lock = new object();
        private static Dictionary<string, ArcadeRomEntry> _byName;
        private static Dictionary<ulong, List<ArcadeRomEntry>> _bySig;
        private static Dictionary<string, ArcadeCrcSet> _byNameCrc;
        private static Dictionary<uint, List<ArcadeCrcSet>> _byMaxCrc;
        private static readonly Dictionary<string, KeyValuePair<long, ArcadeContentMatch>> _matchCache =
            new Dictionary<string, KeyValuePair<long, ArcadeContentMatch>>(StringComparer.OrdinalIgnoreCase);
        private static bool _loaded;
        private static bool _tempCleaned;

        /// <summary>测试用：覆盖索引路径。</summary>
        public static string IndexPathOverride;

        public static int Count
        {
            get { EnsureLoaded(); return _byName == null ? 0 : _byName.Count; }
        }

        public static string IndexPath
        {
            get
            {
                if (!string.IsNullOrEmpty(IndexPathOverride)) return IndexPathOverride;
                /* 诊断/测试：RETROTOOL_ARCADE_INDEX 可以换一份索引（例如只放一条合成的）。 */
                string env = Environment.GetEnvironmentVariable("RETROTOOL_ARCADE_INDEX");
                if (!string.IsNullOrEmpty(env)) return env;
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "arcade", "arcade-index.tsv");
            }
        }

        public static bool EnsureLoaded()
        {
            lock (Lock)
            {
                if (_loaded) return _byName != null && _byName.Count > 0;
                _loaded = true;
                string path = IndexPath;
                if (!File.Exists(path)) return false;
                Dictionary<string, ArcadeRomEntry> byName =
                    new Dictionary<string, ArcadeRomEntry>(StringComparer.OrdinalIgnoreCase);
                Dictionary<ulong, List<ArcadeRomEntry>> bySig =
                    new Dictionary<ulong, List<ArcadeRomEntry>>();
                try
                {
                    foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        string line = raw.TrimEnd('\r');
                        if (line.Length == 0 || line[0] == '#') continue;
                        string[] f = line.Split('\t');
                        if (f.Length < 5) continue;
                        ArcadeRomEntry e = new ArcadeRomEntry();
                        e.Romset = f[0];
                        e.Board = f[1];
                        ulong sigAll;
                        if (!ulong.TryParse(f[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out sigAll)) continue;
                        e.SignatureAll = sigAll;
                        int n;
                        if (!int.TryParse(f[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) continue;
                        e.CountAll = n;
                        if (f.Length >= 7)
                        {
                            ulong sigOwn;
                            if (!ulong.TryParse(f[4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out sigOwn)) continue;
                            e.SignatureOwn = sigOwn;
                            int n2;
                            if (!int.TryParse(f[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out n2)) continue;
                            e.CountOwn = n2;
                            e.Description = f[6];
                            e.Parent = f.Length >= 8 ? f[7] : "";
                        }
                        else
                        {
                            /* 旧格式（5 列）：两个签名相同。 */
                            e.SignatureOwn = sigAll;
                            e.CountOwn = n;
                            e.Description = f[4];
                            e.Parent = "";
                        }
                        byName[e.Romset] = e;
                        AddToSig(bySig, e.SignatureAll, e);
                        AddToSig(bySig, e.SignatureOwn, e);
                    }
                }
                catch
                {
                    byName.Clear();
                    bySig.Clear();
                }
                if (byName.Count > 0)
                {
                    _byName = byName;
                    _bySig = bySig;
                }
                return _byName != null && _byName.Count > 0;
            }
        }

        public static ArcadeRomEntry FindByName(string romset)
        {
            if (string.IsNullOrEmpty(romset)) return null;
            if (!EnsureLoaded()) return null;
            ArcadeRomEntry e;
            return _byName.TryGetValue(romset, out e) ? e : null;
        }

        /// <summary>测试用：清掉已加载的索引（配合 IndexPathOverride 换一份索引）。</summary>
        public static void ResetCacheForTest()
        {
            lock (Lock)
            {
                _loaded = false;
                _byName = null;
                _bySig = null;
                _byNameCrc = null;
                _byMaxCrc = null;
                _matchCache.Clear();
                _tempCleaned = false;
            }
        }

        /// <summary>按 zip 内容识别 romset；认不出返回 null（7z/非 zip 也返回 null）。</summary>
        public static ArcadeRomEntry IdentifyZip(string zipPath)
        {
            if (string.IsNullOrEmpty(zipPath)) return null;
            if (!string.Equals(Path.GetExtension(zipPath), ".zip", StringComparison.OrdinalIgnoreCase)) return null;
            if (!EnsureLoaded()) return null;
            int fileCount;
            ulong sig = SignatureOfZip(zipPath, out fileCount);
            if (sig == 0) return null;
            return Lookup(sig, fileCount);
        }

        /// <summary>按压缩包内容识别（zip 用 .NET；7z 用 7za.exe 的 CRC 列表）。</summary>
        public static ArcadeRomEntry IdentifyArchive(string archivePath)
        {
            if (string.IsNullOrEmpty(archivePath)) return null;
            string ext = Path.GetExtension(archivePath).ToLowerInvariant();
            if (ext == ".zip") return IdentifyZip(archivePath);
            if (ext == ".7z")
            {
                if (!EnsureLoaded()) return null;
                int n;
                ulong s = SignatureOf7z(archivePath, out n);
                return s == 0 ? null : Lookup(s, n);
            }
            return null;
        }

        private static ArcadeRomEntry Lookup(ulong sig, int fileCount)
        {
            List<ArcadeRomEntry> list;
            if (!_bySig.TryGetValue(sig, out list) || list.Count == 0) return null;
            if (list.Count == 1) return list[0];
            /* 内容完全相同（不同地区版本共用 ROM）时优先选文件数一致的。 */
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].CountAll == fileCount || list[i].CountOwn == fileCount) return list[i];
            }
            return list[0];
        }

        /// <summary>7z：用 7za.exe 的 `l -slt` 拿每个文件的 Size/CRC32（加密包没有 CRC，返回 0）。</summary>
        public static ulong SignatureOf7z(string archivePath, out int fileCount)
        {
            fileCount = 0;
            string seven = Find7Zip();
            if (seven == null) return 0;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(seven, "l -slt -p- \"" + archivePath + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(20000))
                    {
                        try { p.Kill(); } catch { }
                        return 0;
                    }
                    List<string> parts = new List<string>();
                    long size = -1;
                    string crc = null;
                    long total = 0;
                    foreach (string raw in stdout.Split('\n'))
                    {
                        string line = raw.TrimEnd('\r');
                        if (line.Length == 0)
                        {
                            if (crc != null && size >= 0)
                            {
                                if (size > 128L * 1024L * 1024L) return 0;
                                total += size;
                                if (total > 384L * 1024L * 1024L) return 0;
                                parts.Add(size.ToString(CultureInfo.InvariantCulture) + ":" + crc);
                                fileCount++;
                            }
                            size = -1;
                            crc = null;
                            continue;
                        }
                        if (line.StartsWith("Path = ", StringComparison.Ordinal))
                        {
                            size = -1;
                            crc = null;
                            continue;
                        }
                        if (line.StartsWith("Size = ", StringComparison.Ordinal))
                        {
                            long v;
                            long.TryParse(line.Substring(7).Trim(), NumberStyles.Integer,
                                CultureInfo.InvariantCulture, out v);
                            size = v;
                            continue;
                        }
                        if (line.StartsWith("CRC = ", StringComparison.Ordinal))
                        {
                            string c = line.Substring(6).Trim();
                            if (c.Length == 8) crc = c.ToLowerInvariant();
                        }
                    }
                    if (crc != null && size >= 0)
                    {
                        parts.Add(size.ToString(CultureInfo.InvariantCulture) + ":" + crc);
                        fileCount++;
                    }
                    if (parts.Count == 0) return 0;
                    parts.Sort(StringComparer.Ordinal);
                    return Fnv1a64(string.Join("\n", parts.ToArray()));
                }
            }
            catch
            {
                fileCount = 0;
                return 0;
            }
        }

        private static string Find7Zip()
        {
            string b = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates =
            {
                Path.Combine(b, "tools", "bin", "7za.exe"),
                Path.Combine(b, "tools", "7za.exe"),
                Path.Combine(b, "7za.exe"),
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i])) return candidates[i];
            }
            try
            {
                string pathVar = Environment.GetEnvironmentVariable("PATH") ?? "";
                foreach (string dir in pathVar.Split(';'))
                {
                    if (dir.Length == 0) continue;
                    string p = Path.Combine(dir, "7za.exe");
                    if (File.Exists(p)) return p;
                }
            }
            catch
            {
            }
            return null;
        }

        private static void AddToSig(Dictionary<ulong, List<ArcadeRomEntry>> bySig, ulong sig, ArcadeRomEntry e)
        {
            List<ArcadeRomEntry> list;
            if (!bySig.TryGetValue(sig, out list))
            {
                list = new List<ArcadeRomEntry>();
                bySig[sig] = list;
            }
            for (int i = 0; i < list.Count; i++) if (ReferenceEquals(list[i], e)) return;
            list.Add(e);
        }

        /// <summary>zip 内所有文件的 “size:crc32” 排序后算签名；读不了/太大返回 0。</summary>
        public static ulong SignatureOfZip(string zipPath, out int fileCount)
        {
            fileCount = 0;
            try
            {
                using (FileStream fs = File.OpenRead(zipPath))
                using (ZipArchive za = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    List<string> parts = new List<string>();
                    long total = 0;
                    foreach (ZipArchiveEntry entry in za.Entries)
                    {
                        if (entry.FullName.EndsWith("/", StringComparison.Ordinal)) continue;
                        long len = entry.Length;
                        if (len > 128L * 1024L * 1024L) return 0;
                        total += len;
                        if (total > 384L * 1024L * 1024L) return 0;
                        uint crc;
                        using (Stream s = entry.Open()) crc = Crc32OfStream(s);
                        parts.Add(len.ToString(CultureInfo.InvariantCulture) + ":" + crc.ToString("x8"));
                        fileCount++;
                    }
                    if (parts.Count == 0) return 0;
                    parts.Sort(StringComparer.Ordinal);
                    return Fnv1a64(string.Join("\n", parts.ToArray()));
                }
            }
            catch
            {
                fileCount = 0;
                return 0;
            }
        }

        /// <summary>
        /// 把（已被改名的）ROM 映射成 `<romset>.zip` 交给核心。
        /// 优先在同一卷上建硬链接（不复制几十 MB），失败再复制。
        /// </summary>
        public static string MapToRomsetName(string originalPath, string romset)
        {
            if (string.IsNullOrEmpty(originalPath) || string.IsNullOrEmpty(romset)) return null;
            try
            {
                CleanupTempOnce();
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config", "arcade-temp");
                Directory.CreateDirectory(dir);
                string ext = Path.GetExtension(originalPath);
                string dest = Path.Combine(dir, romset + ext);
                return LinkOrCopy(originalPath, dest) ? dest : null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 连父 ROM 一起映射：split 集的子集 zip 需要父 zip 在同一个目录里，FBNeo 才能找到
        /// （映射到 config\arcade-temp 后原目录的父 zip 就不在旁边了）。
        /// </summary>
        public static string MapToRomsetName(string originalPath, ArcadeRomEntry entry)
        {
            if (entry == null) return null;
            string dest = MapToRomsetName(originalPath, entry.Romset);
            if (dest == null) return null;
            if (string.IsNullOrEmpty(entry.Parent) ||
                string.Equals(entry.Parent, entry.Romset, StringComparison.OrdinalIgnoreCase))
            {
                return dest;
            }
            try
            {
                string srcDir = Path.GetDirectoryName(Path.GetFullPath(originalPath));
                string destDir = Path.GetDirectoryName(dest);
                string[] exts = { Path.GetExtension(originalPath), ".zip", ".7z" };
                for (int i = 0; i < exts.Length; i++)
                {
                    string parentSrc = Path.Combine(srcDir, entry.Parent + exts[i]);
                    if (!File.Exists(parentSrc)) continue;
                    LinkOrCopy(parentSrc, Path.Combine(destDir, entry.Parent + exts[i]));
                    break;
                }
            }
            catch
            {
            }
            return dest;
        }

        /* ------------------------------------------------------------------
         * 区域自动识别（2026-12-13）
         *
         * assets\arcade\arcade-crc.tsv 由 BuildArcadeIndex 生成：
         *   romset <TAB> board <TAB> maxCrc <TAB> keyName <TAB> keyCrc <TAB> crc,crc,...
         * 载入 zip 时先算“最大文件”的 CRC 作为锚点，找出 maxCrc 相同的候选 romset，
         * 再按“候选 ROM 在 zip 里的覆盖率”打分；覆盖率高且不是同名时，映射成候选名。
         * CPS2 候选如果带 key，就从 cores\ARCADE\keys\<keyName> 取 20 字节 key，
         * 复制一份 zip 到 config\arcade-temp\ 并注入 key（原 zip 不改）。
         * ------------------------------------------------------------------ */

        /// <summary>测试用：覆盖区域索引路径。</summary>
        public static string CrcIndexPathOverride;

        public static string CrcIndexPath
        {
            get
            {
                if (!string.IsNullOrEmpty(CrcIndexPathOverride)) return CrcIndexPathOverride;
                string env = Environment.GetEnvironmentVariable("RETROTOOL_ARCADE_CRC_INDEX");
                if (!string.IsNullOrEmpty(env)) return env;
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "arcade", "arcade-crc.tsv");
            }
        }

        private static bool EnsureCrcLoaded()
        {
            lock (Lock)
            {
                if (_byNameCrc != null) return _byNameCrc.Count > 0;
                _byNameCrc = new Dictionary<string, ArcadeCrcSet>(StringComparer.OrdinalIgnoreCase);
                _byMaxCrc = new Dictionary<uint, List<ArcadeCrcSet>>();
                string path = CrcIndexPath;
                if (!File.Exists(path)) return false;
                try
                {
                    foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        string line = raw.TrimEnd('\r');
                        if (line.Length == 0 || line[0] == '#') continue;
                        string[] f = line.Split('\t');
                        if (f.Length < 6) continue;
                        ArcadeCrcSet s = new ArcadeCrcSet();
                        s.Romset = f[0];
                        s.Board = f[1];
                        uint maxCrc;
                        if (!uint.TryParse(f[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out maxCrc)) continue;
                        s.MaxCrc = maxCrc;
                        s.KeyName = f[3];
                        s.KeyCrc = f[4];
                        int crcCol = 5;
                        if (f.Length >= 9)
                        {
                            s.M1Name = f[5];
                            long m1s;
                            long.TryParse(f[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out m1s);
                            s.M1Size = m1s;
                            s.M1Crc = f[7];
                            crcCol = 8;
                        }
                        string[] parts = f[crcCol].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                        uint[] crcs = new uint[parts.Length];
                        bool ok = true;
                        for (int i = 0; i < parts.Length; i++)
                        {
                            if (!uint.TryParse(parts[i], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out crcs[i])) { ok = false; break; }
                        }
                        if (!ok || crcs.Length == 0) continue;
                        s.Crcs = crcs;
                        _byNameCrc[s.Romset] = s;
                        List<ArcadeCrcSet> list;
                        if (!_byMaxCrc.TryGetValue(s.MaxCrc, out list))
                        {
                            list = new List<ArcadeCrcSet>();
                            _byMaxCrc[s.MaxCrc] = list;
                        }
                        list.Add(s);
                    }
                }
                catch
                {
                    _byNameCrc = null;
                    _byMaxCrc = null;
                }
                return _byNameCrc != null && _byNameCrc.Count > 0;
            }
        }

        public static ArcadeCrcSet FindCrcSet(string romset)
        {
            if (string.IsNullOrEmpty(romset)) return null;
            if (!EnsureCrcLoaded()) return null;
            ArcadeCrcSet s;
            return _byNameCrc.TryGetValue(romset, out s) ? s : null;
        }

        /// <summary>zip 里最大文件的 CRC（快速锚点）。读不了返回 false。</summary>
        public static bool TryGetLargestZipCrc(string zipPath, out uint crc, out long length)
        {
            crc = 0; length = -1;
            try
            {
                using (FileStream fs = File.OpenRead(zipPath))
                using (ZipArchive za = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    ZipArchiveEntry best = null;
                    long total = 0;
                    foreach (ZipArchiveEntry e in za.Entries)
                    {
                        if (e.FullName.EndsWith("/", StringComparison.Ordinal)) continue;
                        total += e.Length;
                        if (total > 768L * 1024L * 1024L) return false;
                        if (best == null || e.Length > best.Length) best = e;
                    }
                    if (best == null) return false;
                    using (Stream s = best.Open()) crc = Crc32OfStream(s);
                    length = best.Length;
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool ZipHasEntry(string zipPath, string entryName)
        {
            if (string.IsNullOrEmpty(entryName)) return true;
            try
            {
                using (FileStream fs = File.OpenRead(zipPath))
                using (ZipArchive za = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    foreach (ZipArchiveEntry e in za.Entries)
                    {
                        if (string.Equals(e.FullName, entryName, StringComparison.OrdinalIgnoreCase)) return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        /// <summary>
        /// 按内容识别 zip 属于哪个区域 romset。锚点 = 最大文件 CRC，候选 = 同 maxCrc 的 set，
        /// 覆盖率 &gt;= 0.95 且文件数合理的候选胜出。
        /// </summary>
        public static bool TryMatchZip(string zipPath, out ArcadeContentMatch match)
        {
            match = null;
            if (string.IsNullOrEmpty(zipPath)) return false;
            if (!string.Equals(Path.GetExtension(zipPath), ".zip", StringComparison.OrdinalIgnoreCase)) return false;
            if (!EnsureCrcLoaded()) return false;
            string cacheKey = null;
            long cacheStamp = 0;
            try
            {
                FileInfo fi = new FileInfo(zipPath);
                cacheKey = fi.FullName;
                cacheStamp = fi.Length ^ fi.LastWriteTimeUtc.Ticks;
                KeyValuePair<long, ArcadeContentMatch> kv;
                if (_matchCache.TryGetValue(cacheKey, out kv) && kv.Key == cacheStamp)
                {
                    match = kv.Value;
                    return match != null;
                }
            }
            catch
            {
            }
            try
            {
                List<KeyValuePair<uint, long>> entries = new List<KeyValuePair<uint, long>>();
                long total = 0;
                using (FileStream fs = File.OpenRead(zipPath))
                using (ZipArchive za = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    foreach (ZipArchiveEntry e in za.Entries)
                    {
                        if (e.FullName.EndsWith("/", StringComparison.Ordinal)) continue;
                        total += e.Length;
                        if (total > 768L * 1024L * 1024L) return false;
                        uint c;
                        using (Stream s = e.Open()) c = Crc32OfStream(s);
                        entries.Add(new KeyValuePair<uint, long>(c, e.Length));
                    }
                }
                if (entries.Count == 0) return false;
                Dictionary<uint, bool> have = new Dictionary<uint, bool>(entries.Count);
                for (int i = 0; i < entries.Count; i++) have[entries[i].Key] = true;
                string fileName = Path.GetFileNameWithoutExtension(zipPath);
                ArcadeCrcSet named;
                _byNameCrc.TryGetValue(fileName, out named);
                ArcadeCrcSet bestExact = null;
                ArcadeCrcSet bestCover = null;
                double bestCov = -1;
                foreach (ArcadeCrcSet s in _byNameCrc.Values)
                {
                    int hits = 0;
                    for (int i = 0; i < s.Crcs.Length; i++) if (have.ContainsKey(s.Crcs[i])) hits++;
                    double cov = hits / (double)s.Crcs.Length;
                    if (hits == s.Crcs.Length)
                    {
                        if (bestExact == null || PreferExact(s, bestExact, named)) bestExact = s;
                    }
                    if (cov > bestCov || (Math.Abs(cov - bestCov) < 1e-9 &&
                        bestCover != null && s.Crcs.Length > bestCover.Crcs.Length))
                    {
                        bestCover = s;
                        bestCov = cov;
                    }
                }
                ArcadeCrcSet pick = null;
                if (named != null && IsExact(named, have)) pick = named;
                else if (bestExact != null) pick = bestExact;
                else if (bestCover != null && bestCov >= 0.95) pick = bestCover;
                if (pick == null) return false;
                int pickHits = 0;
                for (int i = 0; i < pick.Crcs.Length; i++) if (have.ContainsKey(pick.Crcs[i])) pickHits++;
                ArcadeContentMatch m = new ArcadeContentMatch();
                m.Set = pick;
                m.Coverage = pickHits / (double)pick.Crcs.Length;
                m.Hits = pickHits;
                m.Extra = entries.Count - pickHits;
                m.SameName = string.Equals(pick.Romset, fileName, StringComparison.OrdinalIgnoreCase);
                match = m;
                if (cacheKey != null) _matchCache[cacheKey] = new KeyValuePair<long, ArcadeContentMatch>(cacheStamp, m);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool Better(ArcadeContentMatch a, ArcadeContentMatch b)
        {
            if (a.Coverage != b.Coverage) return a.Coverage > b.Coverage;
            if (a.Extra != b.Extra) return a.Extra < b.Extra;
            if (a.SameName != b.SameName) return a.SameName;
            return false;
        }

        private static bool IsExact(ArcadeCrcSet s, Dictionary<uint, bool> have)
        {
            for (int i = 0; i < s.Crcs.Length; i++) if (!have.ContainsKey(s.Crcs[i])) return false;
            return true;
        }

        /// <summary>两个候选都“完全命中”时，优先：同名 &gt; 名字前缀相关 &gt; CRCs 更多 &gt; 名字序。</summary>
        private static bool PreferExact(ArcadeCrcSet a, ArcadeCrcSet b, ArcadeCrcSet named)
        {
            string name = named != null ? named.Romset : "";
            bool an = name.Length > 0 && string.Equals(a.Romset, name, StringComparison.OrdinalIgnoreCase);
            bool bn = name.Length > 0 && string.Equals(b.Romset, name, StringComparison.OrdinalIgnoreCase);
            if (an != bn) return an;
            bool ar = Related(a.Romset, name);
            bool br = Related(b.Romset, name);
            if (ar != br) return ar;
            if (a.Crcs.Length != b.Crcs.Length) return a.Crcs.Length > b.Crcs.Length;
            return string.CompareOrdinal(a.Romset, b.Romset) < 0;
        }

        private static bool Related(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            return a.StartsWith(b, StringComparison.OrdinalIgnoreCase) ||
                   b.StartsWith(a, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// FBNeo 的“patched romset”兜底：如果 zip 里没有目标 M1（名字/大小/CRC 都对），
        /// 但有一个更短的 Kawaks 版 M1（*-m1.bin / *_decrypted.bin），就把它重复拼到目标
        /// 大小，写成 cores\ARCADE\bios\fbneo\patched\&lt;romset&gt;.zip，配合
        /// fbneo-allow-patched-romsets 让核心忽略 CRC 使用它。
        /// 已经有正确 M1 时返回 false（不生成）。
        /// </summary>
        public static bool TryBuildPatchedM1(string zipPath, ArcadeCrcSet set, out string patchedZip)
        {
            patchedZip = null;
            if (set == null || string.IsNullOrEmpty(set.M1Name) || set.M1Size <= 0) return false;
            try
            {
                byte[] candidate = null;
                using (FileStream fs = File.OpenRead(zipPath))
                using (ZipArchive za = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    ZipArchiveEntry best = null;
                    long bestScore = long.MinValue;
                    foreach (ZipArchiveEntry e in za.Entries)
                    {
                        if (e.FullName.EndsWith("/", StringComparison.Ordinal)) continue;
                        if (string.Equals(e.FullName, set.M1Name, StringComparison.OrdinalIgnoreCase))
                        {
                            if (e.Length == set.M1Size)
                            {
                                using (Stream s = e.Open())
                                {
                                    if (Crc32OfStream(s).ToString("x8") == set.M1Crc) return false;
                                }
                            }
                        }
                        string n = e.FullName.ToLowerInvariant();
                        bool isM1 = n.EndsWith("-m1.bin") || n.EndsWith("_decrypted.bin") || n.EndsWith("-m1.m1");
                        if (!isM1 || e.Length <= 0 || e.Length >= set.M1Size) continue;
                        // Kawaks sets often ship both the encrypted "*-m1.bin" and a plain
                        // "*_decrypted.bin" of the same size; the plain one is what the Z80
                        // must execute, so prefer it over any same-size encrypted file.
                        long score = (n.EndsWith("_decrypted.bin") ? (1L << 40) : 0L) + e.Length;
                        if (best == null || score > bestScore)
                        {
                            best = e;
                            bestScore = score;
                        }
                    }
                    if (best == null) return false;
                    using (Stream s = best.Open())
                    using (MemoryStream ms = new MemoryStream())
                    {
                        s.CopyTo(ms);
                        candidate = ms.ToArray();
                    }
                }
                if (candidate == null || candidate.Length == 0) return false;
                if (set.M1Size % candidate.Length != 0) return false;
                int rep = (int)(set.M1Size / candidate.Length);
                byte[] buf = new byte[set.M1Size];
                for (int i = 0; i < rep; i++) Buffer.BlockCopy(candidate, 0, buf, i * candidate.Length, candidate.Length);
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cores", "ARCADE", "bios", "fbneo", "patched");
                Directory.CreateDirectory(dir);
                string dest = Path.Combine(dir, set.Romset + ".zip");
                if (File.Exists(dest)) File.Delete(dest);
                using (FileStream zfs = new FileStream(dest, FileMode.CreateNew))
                using (ZipArchive z = new ZipArchive(zfs, ZipArchiveMode.Create))
                {
                    ZipArchiveEntry e = z.CreateEntry(set.M1Name);
                    using (Stream s = e.Open()) s.Write(buf, 0, buf.Length);
                }
                patchedZip = dest;
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>本地 key 仓库：cores\ARCADE\keys\&lt;keyName&gt;。</summary>
        public static string FindKeyFile(string keyName)
        {
            if (string.IsNullOrEmpty(keyName)) return null;
            try
            {
                string p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cores", "ARCADE", "keys", keyName);
                if (File.Exists(p)) return p;
            }
            catch
            {
            }
            return null;
        }

        /// <summary>
        /// 把 zip 复制成 &lt;romset&gt;.zip 并注入 key（原 zip 不动）。
        /// config\arcade-temp 里已有且不比源旧时直接复用。
        /// </summary>
        public static string MapWithKey(string originalPath, ArcadeCrcSet set, string keyName)
        {
            if (set == null || string.IsNullOrEmpty(set.Romset)) return null;
            try
            {
                CleanupTempOnce();
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config", "arcade-temp");
                Directory.CreateDirectory(dir);
                string dest = Path.Combine(dir, set.Romset + ".zip");
                string keyFile = FindKeyFile(keyName);
                bool needKey = !string.IsNullOrEmpty(keyName) && keyFile != null && !ZipHasEntry(originalPath, keyName);
                FileInfo src = new FileInfo(originalPath);
                FileInfo dst = new FileInfo(dest);
                bool fresh = dst.Exists && dst.Length > 0 &&
                    dst.LastWriteTimeUtc >= src.LastWriteTimeUtc &&
                    (!needKey || ZipHasEntry(dest, keyName));
                if (!fresh)
                {
                    File.Copy(originalPath, dest, true);
                    if (needKey)
                    {
                        byte[] kb = File.ReadAllBytes(keyFile);
                        using (FileStream zfs = new FileStream(dest, FileMode.Open, FileAccess.ReadWrite))
                        using (ZipArchive za = new ZipArchive(zfs, ZipArchiveMode.Update))
                        {
                            ZipArchiveEntry e = za.CreateEntry(keyName);
                            using (Stream s = e.Open()) s.Write(kb, 0, kb.Length);
                        }
                    }
                    File.SetLastWriteTimeUtc(dest, DateTime.UtcNow);
                }
                return dest;
            }
            catch
            {
                return null;
            }
        }

        private static bool LinkOrCopy(string src, string dest)
        {
            try
            {
                FileInfo s = new FileInfo(src);
                FileInfo d = new FileInfo(dest);
                if (d.Exists && d.Length == s.Length) return true;
                if (d.Exists) File.Delete(dest);
                if (!CreateHardLink(dest, s.FullName, IntPtr.Zero))
                {
                    File.Copy(s.FullName, dest, true);
                }
                return File.Exists(dest);
            }
            catch
            {
                return false;
            }
        }

        private static void CleanupTempOnce()
        {
            if (_tempCleaned) return;
            _tempCleaned = true;
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config", "arcade-temp");
                if (!Directory.Exists(dir)) return;
                DateTime cutoff = DateTime.UtcNow.AddDays(-30);
                foreach (string f in Directory.GetFiles(dir))
                {
                    try { if (File.GetLastWriteTimeUtc(f) < cutoff) File.Delete(f); } catch { }
                }
            }
            catch
            {
            }
        }

        private static uint Crc32OfStream(Stream s)
        {
            uint crc = 0xFFFFFFFFu;
            byte[] buf = new byte[64 * 1024];
            int n;
            while ((n = s.Read(buf, 0, buf.Length)) > 0)
            {
                for (int i = 0; i < n; i++)
                {
                    crc = (crc >> 8) ^ CrcTable[(crc ^ buf[i]) & 0xFF];
                }
            }
            return crc ^ 0xFFFFFFFFu;
        }

        private static readonly uint[] CrcTable = BuildCrcTable();

        private static uint[] BuildCrcTable()
        {
            uint[] table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++)
                {
                    c = (c & 1) != 0 ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
                }
                table[i] = c;
            }
            return table;
        }

        private static ulong Fnv1a64(string s)
        {
            ulong h = 14695981039346656037UL;
            byte[] b = Encoding.UTF8.GetBytes(s);
            for (int i = 0; i < b.Length; i++)
            {
                h ^= b[i];
                h *= 1099511628211UL;
            }
            return h;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateHardLink(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);
    }
}
