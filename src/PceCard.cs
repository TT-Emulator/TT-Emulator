using System;
using System.Collections.Generic;
using System.Text;

namespace RetroTool
{
    /// <summary>PCE CD 备份内存（BRAM）里的一个条目。</summary>
    internal sealed class PceSave
    {
        public ushort Id;
        public string Name;
        public int Size;          // 含 16 B 头
        public byte[] Entry;      // 原始条目（含头，不含 2 B 尾）
        public bool ChecksumOk;

        public override string ToString()
        {
            return string.Format("{0} (0x{1:X4})  {2} B", Name, Id, Math.Max(0, Size - 18));
        }
    }

    /// <summary>
    /// PCE CD / Tennokoe 2 备份内存（标准 2 KB，可到 8 KB）：
    ///   头 16 B："HUBM"、0x04 结束指针、0x06 下一个空位指针；
    ///   条目：0x00 size u16（含 16 B 头）、0x02 checksum u16（从 0x04 到条目尾的和的相反数）、
    ///         0x04 名字 12 B（u16 ID + 10 B ASCII）、数据、2 B 全零尾。
    /// </summary>
    internal static class PceCard
    {
        public const int HeaderSize = 16;
        public const int MinSize = 2048;

        public static bool IsPce(byte[] data)
        {
            if (data == null) return false;
            return data.Length == 2048 || data.Length == 4096 || data.Length == 8192;
        }

        public static bool IsFormatted(byte[] data)
        {
            return data != null && data.Length >= HeaderSize &&
                data[0] == (byte)'H' && data[1] == (byte)'U' && data[2] == (byte)'B' && data[3] == (byte)'M';
        }

        public static byte[] BuildBlank(int size)
        {
            byte[] d = new byte[size];
            d[0] = (byte)'H'; d[1] = (byte)'U'; d[2] = (byte)'B'; d[3] = (byte)'M';
            Put16(d, 4, size);
            Put16(d, 6, HeaderSize);
            return d;
        }

        public static List<PceSave> ListSaves(byte[] data)
        {
            var list = new List<PceSave>();
            if (!IsFormatted(data)) return list;
            int end = U16(data, 4);
            if (end <= HeaderSize || end > data.Length) end = data.Length;
            int off = HeaderSize;
            int guard = 0;
            while (off + HeaderSize <= end && guard++ < 256)
            {
                int size = U16(data, off);
                if (size < HeaderSize || off + size + 2 > end) break;
                var s = new PceSave
                {
                    Size = size,
                    Entry = new byte[size],
                    Id = (ushort)U16(data, off + 4),
                    Name = AsciiTrim(data, off + 6, 10),
                    ChecksumOk = ChecksumOf(data, off, size) == 0,
                };
                Buffer.BlockCopy(data, off, s.Entry, 0, size);
                list.Add(s);
                off += size + 2;
            }
            return list;
        }

        /// <summary>追加一个条目；entry 可来自导出文件（会重算 checksum）。</summary>
        public static bool AddEntry(byte[] card, byte[] entry, out string message)
        {
            message = null;
            if (!IsFormatted(card)) { message = "BRAM 未格式化（缺少 HUBM 头）。"; return false; }
            if (entry == null || entry.Length < HeaderSize + 2)
            {
                message = "存档条目不完整。";
                return false;
            }
            int size = Math.Min(entry.Length, card.Length - HeaderSize - 2);
            int end = U16(card, 4);
            if (end <= HeaderSize || end > card.Length) end = card.Length;
            int next = U16(card, 6);
            if (next < HeaderSize || next + size + 2 > end)
            {
                message = "BRAM 空间不足（需要 " + (size + 2) + " B，剩余 " + Math.Max(0, end - next) + " B）。";
                return false;
            }
            Buffer.BlockCopy(entry, 0, card, next, size);
            Put16(card, next, size);
            Put16(card, next + 2, 0);
            ushort sum = 0;
            for (int i = 4; i < size; i++) sum += card[next + i];
            Put16(card, next + 2, (ushort)(0 - sum));
            card[next + size] = 0;
            card[next + size + 1] = 0;
            Put16(card, 6, next + size + 2);
            return true;
        }

        /// <summary>删除条目：重建整块 BRAM（保留顺序、重算下一个空位指针）。</summary>
        public static byte[] Delete(byte[] card, PceSave save)
        {
            byte[] result = new byte[card.Length];
            Buffer.BlockCopy(card, 0, result, 0, HeaderSize);
            int next = HeaderSize;
            foreach (PceSave s in ListSaves(card))
            {
                if (ReferenceEquals(s, save) || (s.Id == save.Id && s.Name == save.Name && s.Size == save.Size && Same(s.Entry, save.Entry)))
                {
                    continue;
                }
                Buffer.BlockCopy(s.Entry, 0, result, next, s.Size);
                ushort sum = 0;
                for (int i = 4; i < s.Size; i++) sum += result[next + i];
                Put16(result, next + 2, (ushort)(0 - sum));
                next += s.Size + 2;
            }
            Put16(result, 4, card.Length);
            Put16(result, 6, next);
            return result;
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static ushort ChecksumOf(byte[] data, int off, int size)
        {
            ushort sum = 0;
            for (int i = 4; i < size; i++) sum += data[off + i];
            return (ushort)(sum + U16(data, off + 2));
        }

        private static string AsciiTrim(byte[] d, int off, int len)
        {
            int n = 0;
            while (n < len && d[off + n] != 0) n++;
            string s = Encoding.ASCII.GetString(d, off, n).Trim();
            return s;
        }

        private static int U16(byte[] d, int o) { return d[o] | (d[o + 1] << 8); }
        private static void Put16(byte[] d, int o, int v)
        {
            d[o] = (byte)(v & 0xFF);
            d[o + 1] = (byte)((v >> 8) & 0xFF);
        }
    }
}
