using System;
using System.Collections.Generic;
using System.Text;

namespace RetroTool
{
    internal sealed class SaturnSave
    {
        public string Name;
        public string Comment;
        public int FirstBlock;
        public int Blocks;
        public int Size;
        public List<int> Chain = new List<int>();

        public override string ToString()
        {
            return string.Format("{0}  {1}  ({2} 块, {3} KB)", Name, Comment, Blocks, (Size + 1023) / 1024);
        }
    }

    /// <summary>
    /// Saturn 后备内存（32 KB 内置 / 512 KB～4 MB 扩展卡）文件系统：
    ///   卷头 "BackUpRam Format" 重复填满块 0；块大小 = 重复次数 × 16；
    ///   0、1 块保留；每个存档首块 tag 80 00 00 00，名字 11 B @0x04，语言 @0x0F，
    ///   注释 10 B @0x10，时间 4 B @0x1A（大端，1980 起的分钟），长度 4 B @0x1E，
    ///   块列表 @0x22（大端 u16，0 结束，可跨块）；数据从列表结束处开始，后续块 tag 0。
    /// .BUP = 64 B 头（首块前 64 B）+ 存档数据。
    /// </summary>
    internal static class SaturnCard
    {
        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("BackUpRam Format");
        private static readonly byte[] SaveTag = { 0x80, 0, 0, 0 };

        public static bool IsSaturn(byte[] data)
        {
            return Geometry(data) != null;
        }

        public sealed class Geo
        {
            public int Block;
            public int Blocks;
            public int Size { get { return Block * Blocks; } }
            public int Free(byte[] data, List<SaturnSave> saves)
            {
                int used = 0;
                foreach (SaturnSave s in saves) used += s.Blocks;
                return Blocks - 2 - used;
            }
        }

        public static Geo Geometry(byte[] data)
        {
            if (data == null || data.Length < 64) return null;
            int repeats = 0;
            for (int i = 0; i + 16 <= data.Length; i += 16)
            {
                bool ok = true;
                for (int k = 0; k < 16; k++) if (data[i + k] != Magic[k]) { ok = false; break; }
                if (!ok) break;
                repeats++;
            }
            if (repeats == 0) return null;
            int block = repeats * 16;
            if (block < 64 || data.Length % block != 0) return null;
            int blocks = data.Length / block;
            if (blocks <= 2) return null;
            return new Geo { Block = block, Blocks = blocks };
        }

        public static List<SaturnSave> ListSaves(byte[] data)
        {
            var list = new List<SaturnSave>();
            Geo g = Geometry(data);
            if (g == null) return list;
            for (int b = 2; b < g.Blocks; b++)
            {
                int off = b * g.Block;
                if (!TagAt(data, off, SaveTag)) continue;
                SaturnSave s = ReadSave(data, g, b);
                if (s != null) list.Add(s);
            }
            return list;
        }

        private static bool TagAt(byte[] d, int off, byte[] tag)
        {
            return d[off] == tag[0] && d[off + 1] == tag[1] && d[off + 2] == tag[2] && d[off + 3] == tag[3];
        }

        private static string Text(byte[] d, int off, int len)
        {
            int n = 0;
            while (n < len && d[off + n] != 0) n++;
            return Encoding.ASCII.GetString(d, off, n).TrimEnd();
        }

        private static SaturnSave ReadSave(byte[] data, Geo g, int first)
        {
            int off = first * g.Block;
            var s = new SaturnSave
            {
                Name = Text(data, off + 4, 11),
                Comment = Text(data, off + 0x10, 10),
                Size = (int)((data[off + 0x1E] << 24) | (data[off + 0x1F] << 16) | (data[off + 0x20] << 8) | data[off + 0x21]),
                FirstBlock = first,
            };
            /* 读块列表：从首块 0x22 开始，跨块继续 */
            var bytes = new List<byte>();
            int block = first;
            int pos = off + 0x22;
            while (true)
            {
                if (pos >= (block + 1) * g.Block)
                {
                    block++;
                    if (block >= g.Blocks) return s;
                    pos = block * g.Block + 4;   // 跳过后续块 tag
                }
                if (pos + 1 >= (block + 1) * g.Block)
                {
                    block++;
                    if (block >= g.Blocks) return s;
                    pos = block * g.Block + 4;
                }
                int v = (data[pos] << 8) | data[pos + 1];
                pos += 2;
                if (v == 0) break;
                if (v < 2 || v >= g.Blocks) return s;
                s.Chain.Add(v);
            }
            s.Chain.Insert(0, first);
            s.Blocks = s.Chain.Count;
            return s;
        }

        /// <summary>删除存档：首块与链上所有块清零（Saturn 的空闲块就是全 0）。</summary>
        public static byte[] DeleteSave(byte[] data, SaturnSave save)
        {
            Geo g = Geometry(data);
            if (g == null || save == null) return data;
            byte[] copy = (byte[])data.Clone();
            foreach (int b in save.Chain)
            {
                if (b < 2 || b >= g.Blocks) continue;
                Array.Clear(copy, b * g.Block, g.Block);
            }
            return copy;
        }

        public static byte[] ExportBup(byte[] data, SaturnSave save)
        {
            Geo g = Geometry(data);
            if (g == null) return null;
            int off = save.FirstBlock * g.Block;
            byte[] bup = new byte[64 + save.Size];
            Buffer.BlockCopy(data, off, bup, 0, 64);
            int written = 0;
            int firstOff = off + 0x22;
            /* 数据起点：块列表结束处（可能跨块） */
            int block = save.FirstBlock;
            int pos = firstOff;
            while (true)
            {
                if (pos + 1 >= (block + 1) * g.Block)
                {
                    block++;
                    if (block >= g.Blocks) break;
                    pos = block * g.Block + 4;
                }
                int v = (data[pos] << 8) | data[pos + 1]; pos += 2;
                if (v == 0) break;
            }
            pos += 0;
            /* 从当前 block 的 pos 开始，读满 size */
            while (written < save.Size && block < g.Blocks)
            {
                int end = (block + 1) * g.Block;
                int n = Math.Min(end - pos, save.Size - written);
                Buffer.BlockCopy(data, pos, bup, 64 + written, n);
                written += n;
                block++;
                pos = block * g.Block + 4;
            }
            return bup;
        }

        /// <summary>导入 .BUP：同名拒绝、空闲块不足拒绝；返回新卷。</summary>
        public static bool ImportBup(byte[] data, byte[] bup, out byte[] result, out string message)
        {
            result = data;
            message = null;
            Geo g = Geometry(data);
            if (g == null) { message = "不是 Saturn 后备内存卷。"; return false; }
            if (bup == null || bup.Length < 64) { message = ".BUP 文件太短。"; return false; }
            string name = Text(bup, 4, 11);
            int size = (int)((bup[0x1E] << 24) | (bup[0x1F] << 16) | (bup[0x20] << 8) | bup[0x21]);
            if (size <= 0 || bup.Length < 64 + size) { message = "存档大小异常：" + size + " B。"; return false; }
            var saves = ListSaves(data);
            foreach (SaturnSave s in saves)
            {
                if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    message = "卡里已有同名存档“" + name + "”，不覆盖。";
                    return false;
                }
            }
            /* 需要块数：每块可用 block-4 字节；首块还要放 entry+list */
            int need = 1;
            while (true)
            {
                int listBytes = need * 2 + 2;
                int overhead = 0x22 - 4 + listBytes;
                if (need * (g.Block - 4) >= overhead + size) break;
                need++;
                if (need > g.Blocks) { message = "存档过大。"; return false; }
            }
            int free = g.Free(data, saves);
            if (free < need) { message = "空间不足：需要 " + need + " 块，只剩 " + free + " 块。"; return false; }
            var freeBlocks = new List<int>();
            for (int b = 2; b < g.Blocks && freeBlocks.Count < need; b++)
            {
                if (data[b * g.Block] == 0 && data[b * g.Block + 1] == 0 && data[b * g.Block + 2] == 0 && data[b * g.Block + 3] == 0)
                    freeBlocks.Add(b);
            }
            if (freeBlocks.Count < need) { message = "找不到足够空闲块。"; return false; }

            byte[] copy = (byte[])data.Clone();
            /* 清空将占用的块 */
            foreach (int b in freeBlocks) Array.Clear(copy, b * g.Block, g.Block);
            /* 首块头：tag + 名字/语言/注释/时间/长度 + 块列表 */
            int first = freeBlocks[0];
            Buffer.BlockCopy(bup, 0, copy, first * g.Block, 64);
            copy[first * g.Block] = 0x80; copy[first * g.Block + 1] = 0; copy[first * g.Block + 2] = 0; copy[first * g.Block + 3] = 0;
            int p = first * g.Block + 0x22;
            for (int i = 1; i < need; i++)
            {
                copy[p++] = (byte)(freeBlocks[i] >> 8);
                copy[p++] = (byte)(freeBlocks[i] & 0xFF);
            }
            copy[p++] = 0; copy[p++] = 0;
            /* 数据：首块从 p 开始，后续块从 +4 开始 */
            int written = 0, block = first, pos = p;
            while (written < size)
            {
                int end = (block + 1) * g.Block;
                int n = Math.Min(end - pos, size - written);
                Buffer.BlockCopy(bup, 64 + written, copy, pos, n);
                written += n;
                int idx = freeBlocks.IndexOf(block);
                if (idx >= 0 && idx + 1 < need) block = freeBlocks[idx + 1]; else block++;
                pos = block * g.Block + 4;
            }
            result = copy;
            message = "已导入“" + name + "”（" + need + " 块）。";
            return true;
        }
    }
}
