using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace RetroTool
{
    /// <summary>RetroTool 统一单存档容器（.rtsave）。</summary>
    internal sealed class SaveBlob
    {
        public int Kind;            // SaveContainer.KindPs1 ... KindPce
        public string Name;         // 存档显示名（PS1 名字 / PS2 目录名 / DC 文件名）
        public string RawId;        // 卡内原始 ID（PS1 名字 / PS2 目录名 / DC 文件名）
        public string SourceCard;   // 导出时的卡文件名（仅参考）
        public DateTime Time;
        public byte[] Payload;      // 原生单存档（.mcs/.BUP/.dci）或 PS2 文件集
        public bool PayloadIsFileSet;
    }

    /// <summary>
    /// 统一容器格式（512 B 头 + 压缩后的 payload）：
    ///   0x00 magic "RTSAVE01"；0x08 版本 u16；0x0A 主机类型 u16；0x0C 压缩 u16(0/1)；
    ///   0x0E payload 类型 u16(0=原生单文件,1=PS2 文件集)；0x10 原始长度 u32；0x14 存储长度 u32；
    ///   0x18 原始数据 CRC32 u32；0x1C 时间 u64(unix)；0x24 头 CRC32 u32；0x28 名字 UTF8[128]；
    ///   0xA8 原始 ID[64]；0xE8 来源卡名 UTF8[256]；payload 从 0x200 开始。
    /// 主机类型同时用于“文件特征”：管理器据此判断能否导入当前打开的卡。
    /// </summary>
    internal static class SaveContainer
    {
        public const int KindPs1 = 1;
        public const int KindSaturn = 2;
        public const int KindDcVmu = 3;
        public const int KindPs2 = 4;
        public const int KindPce = 5;

        public const string Extension = ".rtsave";
        public static readonly byte[] Magic = Encoding.ASCII.GetBytes("RTSAVE01");
        private const int HeaderSize = 0x200;

        public static string KindName(int kind)
        {
            switch (kind)
            {
                case KindPs1: return "PS1";
                case KindSaturn: return "Saturn";
                case KindDcVmu: return "Dreamcast VMU";
                case KindPs2: return "PS2";
                case KindPce: return "PCE CD";
                default: return "未知";
            }
        }

        public static int KindOf(byte[] data)
        {
            if (data == null || data.Length < 2) return 0;
            if (data.Length == Ps1Card.CardSize && data[0] == (byte)'M' && data[1] == (byte)'C') return KindPs1;
            if (SaturnCard.IsSaturn(data)) return KindSaturn;
            if (Ps2Card.LooksLikePs2(data)) return KindPs2;
            return 0;
        }

        /* ------------------------------------------------------------ 写 */

        public static void Write(string path, SaveBlob blob)
        {
            if (blob == null || blob.Payload == null) throw new ArgumentException("payload 为空");
            byte[] stored;
            int codec;
            using (MemoryStream ms = new MemoryStream())
            {
                using (DeflateStream ds = new DeflateStream(ms, CompressionLevel.Optimal, true))
                {
                    ds.Write(blob.Payload, 0, blob.Payload.Length);
                }
                stored = ms.ToArray();
                codec = 1;
            }
            /* 压缩反而更大就存原始数据 */
            if (stored.Length >= blob.Payload.Length)
            {
                stored = blob.Payload;
                codec = 0;
            }

            byte[] header = new byte[HeaderSize];
            Buffer.BlockCopy(Magic, 0, header, 0, Magic.Length);
            Put16(header, 0x08, 1);
            Put16(header, 0x0A, blob.Kind);
            Put16(header, 0x0C, codec);
            Put16(header, 0x0E, blob.PayloadIsFileSet ? 1 : 0);
            Put32(header, 0x10, (uint)blob.Payload.Length);
            Put32(header, 0x14, (uint)stored.Length);
            Put32(header, 0x18, Crc32(blob.Payload, 0, blob.Payload.Length));
            ulong unix = (ulong)(blob.Time == default(DateTime)
                ? DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                : new DateTimeOffset(blob.Time.ToUniversalTime()).ToUnixTimeSeconds());
            Put64(header, 0x1C, unix);
            PutText(header, 0x28, 128, blob.Name);
            PutText(header, 0xA8, 64, blob.RawId);
            PutText(header, 0xE8, 256, blob.SourceCard);
            Put32(header, 0x24, 0);
            Put32(header, 0x24, Crc32(header, 0, HeaderSize));

            using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            {
                fs.Write(header, 0, header.Length);
                fs.Write(stored, 0, stored.Length);
            }
        }

        /* ------------------------------------------------------------ 读 */

        public static bool TryRead(string path, out SaveBlob blob, out string error)
        {
            blob = null;
            error = null;
            try
            {
                byte[] data = File.ReadAllBytes(path);
                return TryParse(data, out blob, out error);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool IsContainer(byte[] data)
        {
            if (data == null || data.Length < HeaderSize) return false;
            for (int i = 0; i < Magic.Length; i++) if (data[i] != Magic[i]) return false;
            return true;
        }

        public static bool TryParse(byte[] data, out SaveBlob blob, out string error)
        {
            blob = null;
            error = null;
            if (!IsContainer(data)) { error = "不是 .rtsave 文件（缺少 RTSAVE01 头）。"; return false; }
            uint crc = U32(data, 0x24);
            byte[] headerCopy = new byte[HeaderSize];
            Buffer.BlockCopy(data, 0, headerCopy, 0, HeaderSize);
            Put32(headerCopy, 0x24, 0);
            uint calc = Crc32(headerCopy, 0, HeaderSize);
            if (crc != calc) { error = "文件头校验失败（文件可能损坏）。"; return false; }

            int version = U16(data, 0x08);
            if (version != 1) { error = "不支持的 .rtsave 版本：" + version + "。"; return false; }
            int kind = U16(data, 0x0A);
            int codec = U16(data, 0x0C);
            int payloadKind = U16(data, 0x0E);
            int rawLen = (int)U32(data, 0x10);
            int storedLen = (int)U32(data, 0x14);
            uint rawCrc = U32(data, 0x18);
            if (rawLen <= 0 || rawLen > 64 * 1024 * 1024 || storedLen <= 0 ||
                storedLen > 64 * 1024 * 1024 || HeaderSize + storedLen > data.Length)
            {
                error = "文件长度字段异常。";
                return false;
            }
            byte[] payload;
            if (codec == 0)
            {
                payload = new byte[storedLen];
                Buffer.BlockCopy(data, HeaderSize, payload, 0, storedLen);
            }
            else if (codec == 1)
            {
                using (MemoryStream input = new MemoryStream(data, HeaderSize, storedLen))
                using (DeflateStream ds = new DeflateStream(input, CompressionMode.Decompress))
                using (MemoryStream output = new MemoryStream(rawLen))
                {
                    byte[] buffer = new byte[8192];
                    int n;
                    while ((n = ds.Read(buffer, 0, buffer.Length)) > 0) output.Write(buffer, 0, n);
                    payload = output.ToArray();
                }
            }
            else { error = "未知的压缩方式：" + codec + "。"; return false; }
            if (payload.Length != rawLen) { error = "解压后长度不符。"; return false; }
            if (Crc32(payload, 0, payload.Length) != rawCrc) { error = "数据校验失败（文件可能损坏）。"; return false; }

            blob = new SaveBlob
            {
                Kind = kind,
                Name = GetText(data, 0x28, 128),
                RawId = GetText(data, 0xA8, 64),
                SourceCard = GetText(data, 0xE8, 256),
                Time = DateTimeOffset.FromUnixTimeSeconds((long)U64(data, 0x1C)).LocalDateTime,
                Payload = payload,
                PayloadIsFileSet = payloadKind == 1,
            };
            return true;
        }

        /* ------------------------------------------------------------ PS2 文件集 */

        public static byte[] PackFileSet(IList<Ps2SaveFile> files)
        {
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(ms, Encoding.UTF8, true))
            {
                w.Write((ushort)files.Count);
                foreach (Ps2SaveFile f in files)
                {
                    byte[] name = Encoding.UTF8.GetBytes(f.Name ?? "");
                    w.Write((ushort)Math.Min(name.Length, 255));
                    w.Write(name, 0, Math.Min(name.Length, 255));
                    w.Write((uint)(f.Data == null ? 0 : f.Data.Length));
                    if (f.Data != null) w.Write(f.Data);
                }
                w.Flush();
                return ms.ToArray();
            }
        }

        public static List<Ps2SaveFile> UnpackFileSet(byte[] payload)
        {
            var list = new List<Ps2SaveFile>();
            using (MemoryStream ms = new MemoryStream(payload))
            using (BinaryReader r = new BinaryReader(ms, Encoding.UTF8))
            {
                int count = r.ReadUInt16();
                for (int i = 0; i < count; i++)
                {
                    int nameLen = r.ReadUInt16();
                    string name = Encoding.UTF8.GetString(r.ReadBytes(nameLen));
                    int dataLen = (int)r.ReadUInt32();
                    list.Add(new Ps2SaveFile { Name = name, Data = r.ReadBytes(dataLen) });
                }
            }
            return list;
        }

        /* ------------------------------------------------------------ 工具 */

        private static void PutText(byte[] buf, int off, int size, string s)
        {
            Array.Clear(buf, off, size);
            byte[] bytes = Encoding.UTF8.GetBytes(s ?? "");
            Buffer.BlockCopy(bytes, 0, buf, off, Math.Min(bytes.Length, size - 1));
        }

        private static string GetText(byte[] buf, int off, int size)
        {
            int n = 0;
            while (n < size && buf[off + n] != 0) n++;
            return Encoding.UTF8.GetString(buf, off, n);
        }

        private static int U16(byte[] d, int o) { return d[o] | (d[o + 1] << 8); }
        private static uint U32(byte[] d, int o)
        {
            return (uint)(d[o] | (d[o + 1] << 8) | (d[o + 2] << 16) | (d[o + 3] << 24));
        }
        private static ulong U64(byte[] d, int o)
        {
            return (ulong)U32(d, o) | ((ulong)U32(d, o + 4) << 32);
        }
        private static void Put16(byte[] d, int o, int v)
        {
            d[o] = (byte)(v & 0xFF); d[o + 1] = (byte)((v >> 8) & 0xFF);
        }
        private static void Put32(byte[] d, int o, uint v)
        {
            d[o] = (byte)(v & 0xFF); d[o + 1] = (byte)((v >> 8) & 0xFF);
            d[o + 2] = (byte)((v >> 16) & 0xFF); d[o + 3] = (byte)((v >> 24) & 0xFF);
        }
        private static void Put64(byte[] d, int o, ulong v)
        {
            Put32(d, o, (uint)(v & 0xFFFFFFFF));
            Put32(d, o + 4, (uint)(v >> 32));
        }

        private static uint[] _crcTable;

        public static uint Crc32(byte[] data, int offset, int length)
        {
            if (_crcTable == null)
            {
                uint[] table = new uint[256];
                for (uint i = 0; i < 256; i++)
                {
                    uint c = i;
                    for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                    table[i] = c;
                }
                _crcTable = table;
            }
            uint crc = 0xFFFFFFFFu;
            for (int i = 0; i < length; i++)
            {
                crc = _crcTable[(crc ^ data[offset + i]) & 0xFF] ^ (crc >> 8);
            }
            return crc ^ 0xFFFFFFFFu;
        }
    }
}
