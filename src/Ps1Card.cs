using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>PS1 记忆卡里的一个存档（首块 0x51 + 后续 0x52/0x53 链）。</summary>
    internal sealed class Ps1Save
    {
        public string Name;
        public int FirstBlock;
        public int Blocks;
        public uint Size;
        public List<int> Chain = new List<int>();

        public override string ToString()
        {
            return string.Format("{0}  ({1} 块, {2} KB)", Name, Blocks, (Size + 1023) / 1024);
        }
    }

    /// <summary>
    /// PS1 记忆卡（128 KB）文件系统：
    ///   块 0 = 头 + 15 个目录项（每项 128 B，偏移 0x80 + (block-1)*128）；
    ///   块 1..15 = 数据块（每块 8 KB）；
    ///   目录项：flag 0x51 首块 / 0x52 中间 / 0x53 末块 / 0xA0 空闲；
    ///   +0x04 size(4B LE)、+0x08 next block(2B LE)、+0x0A 名字(20B)。
    /// .mcs = 128 B 目录项 + 各数据块 8 KB（按链顺序）。
    /// </summary>
    internal static class Ps1Card
    {
        public const int CardSize = 128 * 1024;
        public const int BlockSize = 8192;
        public const int DirOffset = 0x80;
        public const int Blocks = 15;

        public static bool IsPs1Card(byte[] data)
        {
            return data != null && data.Length == CardSize &&
                data[0] == (byte)'M' && data[1] == (byte)'C';
        }

        private static int EntryOffset(int block) { return DirOffset + (block - 1) * 128; }

        private static int NextBlock(byte[] data, int block)
        {
            int o = EntryOffset(block);
            return data[o + 8] | (data[o + 9] << 8);
        }

        private static string EntryName(byte[] data, int block)
        {
            int o = EntryOffset(block);
            int n = 0;
            while (n < 20 && data[o + 10 + n] != 0) n++;
            return Encoding.ASCII.GetString(data, o + 10, n).Trim();
        }

        public static List<Ps1Save> ListSaves(byte[] data)
        {
            var list = new List<Ps1Save>();
            if (!IsPs1Card(data)) return list;
            for (int b = 1; b <= Blocks; b++)
            {
                int o = EntryOffset(b);
                if (data[o] != 0x51) continue;
                var s = new Ps1Save
                {
                    FirstBlock = b,
                    Name = EntryName(data, b),
                    Size = (uint)(data[o + 4] | (data[o + 5] << 8) | (data[o + 6] << 16) | (data[o + 7] << 24)),
                };
                int cur = b;
                for (int guard = 0; guard < Blocks; guard++)
                {
                    s.Chain.Add(cur);
                    if (data[EntryOffset(cur)] == 0x53) break;
                    int next = NextBlock(data, cur);
                    if (next < 1 || next > Blocks || s.Chain.Contains(next)) break;
                    cur = next;
                }
                s.Blocks = s.Chain.Count;
                list.Add(s);
            }
            return list;
        }

        public static int FreeBlocks(byte[] data)
        {
            int n = 0;
            for (int b = 1; b <= Blocks; b++)
            {
                if (data[EntryOffset(b)] == 0xA0) n++;
            }
            return n;
        }

        /// <summary>
        /// 把 PS1 存档的 16×16 图标（首块 0x80 起的 4bpp 帧 + 0x60 的 16 色 CLUT）画成 bitmap。
        /// scale=4 → 64×64。没有 SC/图标时返回 null。
        /// </summary>
        public static System.Drawing.Bitmap IconBitmap(byte[] card, Ps1Save save, int scale)
        {
            try
            {
                if (card == null || save == null || save.FirstBlock < 1 || save.FirstBlock > Blocks) return null;
                int off = save.FirstBlock * BlockSize;
                if (card[off] != 0x53 || card[off + 1] != 0x43) return null;   // "SC"
                int frames = card[off + 2] & 0x0F;
                if (frames <= 0) return null;
                int pal = off + 0x60;
                int frame = off + 0x80;
                if (scale < 1) scale = 1;
                System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(16 * scale, 16 * scale);
                using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bmp))
                {
                    g.Clear(System.Drawing.Color.Transparent);
                    for (int y = 0; y < 16; y++)
                    {
                        for (int x = 0; x < 16; x++)
                        {
                            int b = card[frame + y * 8 + (x / 2)];
                            int idx = (x % 2 == 0) ? (b & 0x0F) : (b >> 4);
                            if (idx == 0) continue;   // 0 = 透明
                            int c = card[pal + idx * 2] | (card[pal + idx * 2 + 1] << 8);
                            int r = ((c & 0x1F) * 255) / 31;
                            int gg = (((c >> 5) & 0x1F) * 255) / 31;
                            int bb = (((c >> 10) & 0x1F) * 255) / 31;
                            using (System.Drawing.SolidBrush br = new System.Drawing.SolidBrush(
                                System.Drawing.Color.FromArgb(r, gg, bb)))
                            {
                                g.FillRectangle(br, x * scale, y * scale, scale, scale);
                            }
                        }
                    }
                }
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>删除存档：链上所有目录项置 0xA0，数据块清零。</summary>
        public static byte[] DeleteSave(byte[] card, Ps1Save save)
        {
            byte[] copy = (byte[])card.Clone();
            foreach (int b in save.Chain)
            {
                if (b < 1 || b > Blocks) continue;
                int e = EntryOffset(b);
                Array.Clear(copy, e, 128);
                copy[e] = 0xA0;
                Array.Clear(copy, b * BlockSize, BlockSize);
            }
            return copy;
        }

        /// <summary>导出单个存档为 .mcs（128 B 目录项 + 数据块）。</summary>
        public static byte[] ExportMcs(byte[] card, Ps1Save save)
        {
            int blocks = Math.Max(1, save.Blocks);
            byte[] mcs = new byte[128 + blocks * BlockSize];
            Buffer.BlockCopy(card, EntryOffset(save.FirstBlock), mcs, 0, 128);
            mcs[0] = (byte)'M'; mcs[1] = (byte)'C';
            for (int i = 0; i < blocks && i < save.Chain.Count; i++)
            {
                Buffer.BlockCopy(card, save.Chain[i] * BlockSize, mcs, 128 + i * BlockSize, BlockSize);
            }
            return mcs;
        }

        /// <summary>
        /// 把 .mcs 导入卡：检查同名、空闲块数，按顺序分配空闲块。
        /// 返回新卡数据；失败时 message 说明原因，card 不变。
        /// </summary>
        public static bool ImportMcs(byte[] card, byte[] mcs, out byte[] result, out string message)
        {
            result = card;
            message = null;
            if (!IsPs1Card(card)) { message = "不是 128 KB PS1 记忆卡。"; return false; }
            if (mcs == null || mcs.Length < 128 || mcs[0] != (byte)'M' || mcs[1] != (byte)'C')
            {
                message = "不是有效的 .mcs 存档（缺少 MC 头）。";
                return false;
            }
            int o = 0;
            bool mcMagic = mcs[0] == (byte)'M' && mcs[1] == (byte)'C';
            if (!mcMagic && mcs[0] != 0x51)
            {
                message = "不是有效的 .mcs 存档（缺少 MC 头/0x51）。";
                return false;
            }
            uint size = (uint)(mcs[o + 4] | (mcs[o + 5] << 8) | (mcs[o + 6] << 16) | (mcs[o + 7] << 24));
            int need = (int)((size + BlockSize - 1) / BlockSize);
            if (need <= 0 || need > Blocks) { message = "存档大小异常：" + size + " B。"; return false; }
            if (mcs.Length < 128 + need * BlockSize)
            {
                message = "存档文件不完整：需要 " + (128 + need * BlockSize) + " B，实际 " + mcs.Length + " B。";
                return false;
            }
            int n = 0;
            while (n < 20 && mcs[o + 10 + n] != 0) n++;
            string name = Encoding.ASCII.GetString(mcs, o + 10, n).Trim();
            foreach (Ps1Save s in ListSaves(card))
            {
                if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    message = "卡里已有同名存档“" + name + "”。请先导出/删除旧存档，或换一张卡；不会自动覆盖。";
                    return false;
                }
            }
            int free = FreeBlocks(card);
            if (free < need)
            {
                message = "空间不足：需要 " + need + " 个 8 KB 块，卡内只剩 " + free + " 块。";
                return false;
            }
            /* 找空闲块并按顺序串起来 */
            var blocks = new List<int>();
            for (int b = 1; b <= Blocks && blocks.Count < need; b++)
            {
                if (card[EntryOffset(b)] == 0xA0) blocks.Add(b);
            }
            if (blocks.Count < need) { message = "没有足够的连续空闲块。"; return false; }

            byte[] copy = (byte[])card.Clone();
            for (int i = 0; i < need; i++)
            {
                int b = blocks[i];
                Buffer.BlockCopy(mcs, 128 + i * BlockSize, copy, b * BlockSize, BlockSize);
                int e = EntryOffset(b);
                /* 目录项：首块 0x51，中间 0x52，末块 0x53 */
                copy[e] = (byte)(i == 0 ? 0x51 : (i == need - 1 ? 0x53 : 0x52));
                copy[e + 1] = 0; copy[e + 2] = 0; copy[e + 3] = 0;
                copy[e + 4] = (byte)(size & 0xFF); copy[e + 5] = (byte)((size >> 8) & 0xFF);
                copy[e + 6] = (byte)((size >> 16) & 0xFF); copy[e + 7] = (byte)((size >> 24) & 0xFF);
                int next = (i + 1 < need) ? blocks[i + 1] : 0xFFFF;
                copy[e + 8] = (byte)(next & 0xFF); copy[e + 9] = (byte)((next >> 8) & 0xFF);
                /* 名字只写在首块（后续块留空，避免重复列出） */
                for (int k = 0; k < 20; k++) copy[e + 10 + k] = 0;
                if (i == 0)
                {
                    for (int k = 0; k < 20 && k < name.Length; k++) copy[e + 10 + k] = (byte)name[k];
                }
                /* 首块数据在 mcs 的 128 B 之后（SC/icon/title），上面已整块复制；目录项不要覆盖。 */
            }
            result = copy;
            message = "已导入“" + name + "”（" + need + " 块）。";
            return true;
        }
    }
}
