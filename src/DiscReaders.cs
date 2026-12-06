using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// PSP/PS2 的 CSO（CISO）随机读取。块内是 raw deflate；未压缩块看 bit31。
    /// ZSO 用 zstd，.NET Framework 没有自带解码器——但 .zso 只用于 PS2，
    /// 识别层看到 ZISO 头就直接判 PS2，不需要解块。
    /// </summary>
    internal sealed class CsoReader : IDisposable
    {
        private FileStream _fs;
        private uint[] _index;
        private int _headerSize;
        private int _blockSize;
        private int _align;
        private long _total;
        private byte[] _cache;
        private int _cacheBlock = -1;
        private bool _zso;

        public string Container { get { return _zso ? "ZSO" : "CSO"; } }
        public long TotalBytes { get { return _total; } }

        public static CsoReader Open(string path, out string error)
        {
            error = null;
            try
            {
                FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                byte[] h = new byte[24];
                if (fs.Read(h, 0, 24) != 24) { fs.Dispose(); error = "CSO 头不完整"; return null; }
                string magic = Encoding.ASCII.GetString(h, 0, 4);
                if (magic != "CISO" && magic != "ZISO") { fs.Dispose(); error = "不是 CSO/ZSO"; return null; }
                CsoReader r = new CsoReader();
                r._fs = fs;
                r._zso = magic == "ZISO";
                r._headerSize = (int)LE32(h, 4);
                r._total = (long)LE64(h, 8);
                r._blockSize = (int)LE32(h, 16);
                r._align = h[21];
                if (r._headerSize < 24 || r._blockSize <= 0) { r.Dispose(); error = "CSO 头字段无效"; return null; }
                long blocks = r._total / r._blockSize + 1;
                if (blocks <= 0 || blocks > 32L * 1024 * 1024) { r.Dispose(); error = "CSO 块数异常"; return null; }
                byte[] ib = new byte[blocks * 4];
                fs.Seek(r._headerSize, SeekOrigin.Begin);
                int got = 0;
                while (got < ib.Length)
                {
                    int n = fs.Read(ib, got, ib.Length - got);
                    if (n <= 0) break;
                    got += n;
                }
                if (got != ib.Length) { r.Dispose(); error = "CSO 索引不完整"; return null; }
                r._index = new uint[blocks];
                for (int i = 0; i < blocks; i++) r._index[i] = LE32(ib, i * 4);
                return r;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                return null;
            }
        }

        public bool ReadSector(long lba, byte[] dst)
        {
            if (_index == null || _zso) return false;
            long off = lba * 2048L;
            if (off < 0 || off + 2048 > _total) return false;
            int block = (int)(off / _blockSize);
            int inBlock = (int)(off % _blockSize);
            if (!LoadBlock(block)) return false;
            if (inBlock + 2048 > _cache.Length) return false;
            Buffer.BlockCopy(_cache, inBlock, dst, 0, 2048);
            return true;
        }

        private bool LoadBlock(int block)
        {
            if (block == _cacheBlock) return true;
            if (block < 0 || block + 1 >= _index.Length) return false;
            uint e = _index[block];
            bool plain = (e & 0x80000000u) != 0;
            long start = (long)(e & 0x7FFFFFFFu) << _align;
            long next = (long)(_index[block + 1] & 0x7FFFFFFFu) << _align;
            long len = next - start;
            if (len <= 0 || len > 64L * 1024 * 1024) return false;
            byte[] raw = new byte[len];
            _fs.Seek(start, SeekOrigin.Begin);
            int got = 0;
            while (got < len)
            {
                int n = _fs.Read(raw, got, raw.Length - got);
                if (n <= 0) break;
                got += n;
            }
            if (got != len) return false;
            if (plain)
            {
                _cache = raw;
            }
            else
            {
                try
                {
                    using (MemoryStream input = new MemoryStream(raw))
                    using (DeflateStream ds = new DeflateStream(input, CompressionMode.Decompress))
                    using (MemoryStream output = new MemoryStream(_blockSize))
                    {
                        byte[] buf = new byte[64 * 1024];
                        int n;
                        while ((n = ds.Read(buf, 0, buf.Length)) > 0) output.Write(buf, 0, n);
                        _cache = output.ToArray();
                    }
                }
                catch { return false; }
            }
            _cacheBlock = block;
            return _cache.Length > 0;
        }

        public void Dispose()
        {
            if (_fs != null) { try { _fs.Dispose(); } catch { } _fs = null; }
        }

        private static uint LE32(byte[] b, int o)
        {
            return (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));
        }

        private static ulong LE64(byte[] b, int o)
        {
            return ((ulong)LE32(b, o + 4) << 32) | LE32(b, o);
        }
    }

    /// <summary>PS2 的 .gz（gzip 压缩的 ISO）——识别只需要前几十 MB，解到内存里。</summary>
    internal sealed class GzReader : IDisposable
    {
        private byte[] _data;

        public GzReader(string path)
        {
            using (FileStream fs = File.OpenRead(path))
            using (GZipStream gz = new GZipStream(fs, CompressionMode.Decompress))
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buf = new byte[1024 * 1024];
                while (ms.Length < 32L * 1024 * 1024)
                {
                    int n = gz.Read(buf, 0, buf.Length);
                    if (n <= 0) break;
                    ms.Write(buf, 0, n);
                }
                _data = ms.ToArray();
            }
        }

        public bool ReadSector(long lba, byte[] dst)
        {
            long off = lba * 2048L;
            if (off < 0 || off + 2048 > _data.Length) return false;
            Buffer.BlockCopy(_data, (int)off, dst, 0, 2048);
            return true;
        }

        public void Dispose()
        {
            _data = null;
        }
    }

    /// <summary>
    /// CHD v5 的**只读、按需**解码：只解前几个 hunk（约 100 KB）用来读盘面标识。
    /// 支持 codec = 无压缩 / zlib；LZMA、CD 专用 cdzl/cdlz 不支持时返回 false，
    /// 由识别层给出“需要 chdman / 转 CUE”的 Unknown，而不是猜机种。
    /// </summary>
    internal sealed class ChdReader : IDisposable
    {
        private FileStream _fs;
        private long _logicalBytes;
        private long _mapOffset;
        private int _hunkBytes;
        private int _unitBytes;
        private string[] _codecs = new string[4];
        private int _sectorUserOffset;
        private byte[] _hunk;
        private int _hunkIndex = -1;
        private byte[] _mapEntry = new byte[12];
        private bool _compressedMap;

        public long SectorCount { get { return _unitBytes <= 0 ? 0 : _logicalBytes / _unitBytes; } }
        public string Codecs { get { return string.Join(",", _codecs); } }

        public static ChdReader Open(string path, out string error)
        {
            error = null;
            try
            {
                FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                byte[] h = new byte[124];
                if (fs.Read(h, 0, 124) != 124) { fs.Dispose(); error = "CHD 头不完整"; return null; }
                if (Encoding.ASCII.GetString(h, 0, 8) != "MComprHD") { fs.Dispose(); error = "不是 CHD"; return null; }
                uint version = BE32(h, 12);
                if (version != 5)
                {
                    fs.Dispose();
                    error = "CHD v" + version + " 暂不支持（只支持 v5）";
                    return null;
                }
                ChdReader r = new ChdReader();
                r._fs = fs;
                for (int i = 0; i < 4; i++)
                {
                    string c = Encoding.ASCII.GetString(h, 16 + i * 4, 4).TrimEnd('\0');
                    r._codecs[i] = c;
                }
                r._logicalBytes = (long)BE64(h, 32);
                r._mapOffset = (long)BE64(h, 40);
                r._hunkBytes = (int)BE32(h, 56);
                r._unitBytes = (int)BE32(h, 60);
                if (r._hunkBytes <= 0 || r._unitBytes <= 0 || r._logicalBytes <= 0)
                {
                    r.Dispose(); error = "CHD 头字段无效"; return null;
                }
                r._sectorUserOffset = r._unitBytes == 2448 ? 16 : 0;
                r._compressedMap = !string.IsNullOrEmpty(r._codecs[0]) ||
                    !string.IsNullOrEmpty(r._codecs[1]) ||
                    !string.IsNullOrEmpty(r._codecs[2]) ||
                    !string.IsNullOrEmpty(r._codecs[3]);
                return r;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                return null;
            }
        }

        public bool ReadSector(long lba, byte[] dst)
        {
            if (_fs == null) return false;
            if (lba < 0 || lba >= SectorCount) return false;
            if (_unitBytes == 2448)
            {
                long frame = lba * 2448L;
                int hunk = (int)(frame / _hunkBytes);
                int inHunk = (int)(frame % _hunkBytes);
                if (!LoadHunk(hunk)) return false;
                if (inHunk + 2352 > _hunk.Length) return false;
                int user = _hunk[inHunk + 15] == 2 ? 24 : 16;
                Buffer.BlockCopy(_hunk, inHunk + user, dst, 0, 2048);
                return true;
            }
            long off = lba * (long)_unitBytes;
            int hk = (int)(off / _hunkBytes);
            int ih = (int)(off % _hunkBytes);
            if (!LoadHunk(hk)) return false;
            if (ih + 2048 > _hunk.Length) return false;
            Buffer.BlockCopy(_hunk, ih, dst, 0, 2048);
            return true;
        }

        private bool LoadHunk(int hunk)
        {
            if (hunk == _hunkIndex) return true;
            if (hunk < 0 || _mapOffset <= 0) return false;
            if (!_compressedMap)
            {
                /* 全不压缩的 CHD：map 是 4 B/条，值是 hunk 序号。 */
                byte[] me = new byte[4];
                _fs.Seek(_mapOffset + hunk * 4L, SeekOrigin.Begin);
                if (_fs.Read(me, 0, 4) != 4) return false;
                long offRaw = (long)BE32(me, 0) * _hunkBytes;
                _hunk = new byte[_hunkBytes];
                _fs.Seek(offRaw, SeekOrigin.Begin);
                if (_fs.Read(_hunk, 0, _hunk.Length) != _hunk.Length) return false;
                _hunkIndex = hunk;
                return true;
            }
            _fs.Seek(_mapOffset + hunk * 12L, SeekOrigin.Begin);
            if (_fs.Read(_mapEntry, 0, 12) != 12) return false;
            int type = _mapEntry[0];
            long len = ((long)_mapEntry[1] << 16) | ((long)_mapEntry[2] << 8) | _mapEntry[3];
            long fileOff = ((long)_mapEntry[4] << 40) | ((long)_mapEntry[5] << 32) |
                ((long)_mapEntry[6] << 24) | ((long)_mapEntry[7] << 16) |
                ((long)_mapEntry[8] << 8) | _mapEntry[9];
            if (type == 4 || len == _hunkBytes)
            {
                /* 未压缩 */
                _hunk = new byte[len];
                _fs.Seek(fileOff, SeekOrigin.Begin);
                if (_fs.Read(_hunk, 0, _hunk.Length) != _hunk.Length) return false;
                _hunkIndex = hunk;
                return true;
            }
            if (type < 0 || type > 3) return false;
            string codec = _codecs[type];
            if (!string.Equals(codec, "zlib", StringComparison.OrdinalIgnoreCase)) return false;
            byte[] raw = new byte[len];
            _fs.Seek(fileOff, SeekOrigin.Begin);
            if (_fs.Read(raw, 0, raw.Length) != raw.Length) return false;
            try
            {
                /* CHD 的 zlib hunk 带 2 字节 zlib 头；DeflateStream 吃 raw deflate。 */
                int start = 2;
                using (MemoryStream input = new MemoryStream(raw, start, raw.Length - start))
                using (DeflateStream ds = new DeflateStream(input, CompressionMode.Decompress))
                {
                    byte[] outp = new byte[_hunkBytes];
                    int got = 0;
                    int n;
                    while (got < outp.Length && (n = ds.Read(outp, got, outp.Length - got)) > 0) got += n;
                    if (got == 0) return false;
                    _hunk = outp;
                }
            }
            catch { return false; }
            _hunkIndex = hunk;
            return true;
        }

        public void Dispose()
        {
            if (_fs != null) { try { _fs.Dispose(); } catch { } _fs = null; }
        }

        private static uint BE32(byte[] b, int o)
        {
            return (uint)((b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]);
        }

        private static ulong BE64(byte[] b, int o)
        {
            return ((ulong)BE32(b, o) << 32) | BE32(b, o + 4);
        }
    }
}
