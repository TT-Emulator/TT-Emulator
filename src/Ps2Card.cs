using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace RetroTool
{
    /// <summary>PS2 记忆卡里的一个文件（icon.sys / .ico / 游戏数据）。</summary>
    internal sealed class Ps2SaveFile
    {
        public string Name;
        public byte[] Dirent;   // 512 B，原样保留（时间戳/权限位是游戏的）
        public byte[] Data;
    }

    /// <summary>PS2 记忆卡里的一个存档 = 一个目录（如 BASLUS-20312），里面若干文件。</summary>
    internal sealed class Ps2Save
    {
        public string Name;
        public byte[] Dirent;
        public List<Ps2SaveFile> Files = new List<Ps2SaveFile>();

        public long Bytes
        {
            get
            {
                long n = 0;
                foreach (Ps2SaveFile f in Files) n += f.Data == null ? 0 : f.Data.Length;
                return n;
            }
        }

        public Ps2Save Clone()
        {
            var s = new Ps2Save { Name = Name, Dirent = Dirent == null ? null : (byte[])Dirent.Clone() };
            foreach (Ps2SaveFile f in Files)
            {
                s.Files.Add(new Ps2SaveFile
                {
                    Name = f.Name,
                    Dirent = f.Dirent == null ? null : (byte[])f.Dirent.Clone(),
                    Data = f.Data == null ? new byte[0] : (byte[])f.Data.Clone(),
                });
            }
            return s;
        }
    }

    /// <summary>
    /// PS2 记忆卡（McFS）读写。结构：512 B 页（硬件 dump 每页 +16 B ECC = 528 B）、
    /// 2 页/簇（1024 B）、16 页/块；超级块 0x00 起 "Sony PS2 Memory Card Format "，
    /// FAT 经两级间接（超级块 0x50 的 IFC 列表 → FAT 簇 → 条目），目录项 512 B
    /// （mode u16@0、长度 u32@4、簇 u32@16、名字 32 B@0x40）。
    /// 写入时整卡重建（FAT/目录/超级块/ECC 全部重排），存档目录项本身原样保留。
    /// 参考格式：ps2_memcard 0.11（Rust，MIT/Apache）与 PS2 记忆卡文件系统文档。
    /// </summary>
    internal static class Ps2Card
    {
        public const int Page = 512;
        public const int Spare = 16;
        public const int RawPage = Page + Spare;
        public const int Entry = 512;
        public const int Cluster = Page * 2;
        public const int PagesPerBlock = 16;
        public const int Data8Mb = 8 * 1024 * 1024;
        public const int Raw8Mb = 8650752;

        public const uint Allocated = 0x80000000u;
        public const uint ChainEnd = 0x7FFFFFFFu;

        private const ushort ModeFile = 0x0010;
        private const ushort ModeDir = 0x0020;
        private const ushort ModeExists = 0x8000;
        private const ushort NewDir = 0x8427;
        private const ushort NewFile = 0x8497;
        private const ushort RootParent = 0xA426;

        public static readonly byte[] Magic = Encoding.ASCII.GetBytes("Sony PS2 Memory Card Format ");

        public sealed class Card
        {
            public byte[] Data;              // 去掉 ECC 的纯数据
            public bool HadSpare;
            public int PageSize = Page;
            public int PagesPerCluster = 2;
            public int PagesPerBlock = 16;
            public int Clusters;
            public int AllocOffset;
            public int AllocEnd;
            public int RootCluster;
            public uint[] IfcList = new uint[32];
            public byte CardType;
            public byte CardFlags;
            public int ClusterSize { get { return PageSize * PagesPerCluster; } }
            public int EntriesPerCluster { get { return ClusterSize / 4; } }
            public List<Ps2Save> Saves = new List<Ps2Save>();

            public int CapacityBytes { get { return Clusters * ClusterSize; } }
        }

        /* ------------------------------------------------------------- 识别 */

        public static bool LooksLikePs2(byte[] raw)
        {
            if (raw == null) return false;
            if (raw.Length == Raw8Mb || raw.Length == Data8Mb) return true;
            if (raw.Length > 0 && raw.Length % Page == 0 && raw.Length >= Data8Mb)
            {
                int magicAt = raw.Length % RawPage == 0 ? RawPage : Page;
                return HasMagic(raw, 0) || (magicAt < raw.Length && HasMagic(raw, magicAt));
            }
            return false;
        }

        public static bool IsUnformatted(byte[] raw)
        {
            if (raw == null || raw.Length < Page) return true;
            if (!HasMagic(raw, 0)) return true;
            return false;
        }

        private static bool HasMagic(byte[] raw, int at)
        {
            if (at + Magic.Length > raw.Length) return false;
            for (int i = 0; i < Magic.Length; i++) if (raw[at + i] != Magic[i]) return false;
            return true;
        }

        /* ------------------------------------------------------------- 读取 */

        public static bool Parse(byte[] raw, out Card card, out string error)
        {
            card = null;
            error = null;
            try
            {
                byte[] data;
                bool spare;
                if (!StripSpare(raw, out data, out spare)) { error = "不是有效的 PS2 记忆卡镜像。"; return false; }
                if (!HasMagic(data, 0)) { error = "记忆卡未格式化（没有 Sony PS2 超级块）。"; return false; }
                Card c = new Card { Data = data, HadSpare = spare };
                c.PageSize = U16(data, 0x28);
                c.PagesPerCluster = U16(data, 0x2A);
                c.PagesPerBlock = U16(data, 0x2C);
                c.Clusters = (int)U32(data, 0x30);
                c.AllocOffset = (int)U32(data, 0x34);
                c.AllocEnd = (int)U32(data, 0x38);
                c.RootCluster = (int)U32(data, 0x3C);
                for (int i = 0; i < 32; i++) c.IfcList[i] = U32(data, 0x50 + i * 4);
                c.CardType = data[0x150];
                c.CardFlags = data[0x151];
                if (c.PageSize < 512 || c.PagesPerCluster < 1 ||
                    (long)c.Clusters * c.ClusterSize > data.Length)
                {
                    error = "超级块几何参数异常。";
                    return false;
                }
                c.Saves = ReadSaves(c);
                card = c;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool StripSpare(byte[] raw, out byte[] data, out bool spare)
        {
            data = null;
            spare = false;
            if (raw == null || raw.Length < Page) return false;
            bool rawAligned = raw.Length % RawPage == 0;
            bool pageAligned = raw.Length % Page == 0;
            if (rawAligned && (!pageAligned || raw.Length == Raw8Mb))
            {
                data = new byte[raw.Length / RawPage * Page];
                for (int p = 0, o = 0; o + RawPage <= raw.Length; p++, o += RawPage)
                {
                    Buffer.BlockCopy(raw, o, data, p * Page, Page);
                }
                spare = true;
                return true;
            }
            if (pageAligned)
            {
                /* 8 MB 既能被 512 也能被 528 整除：看第二页开头是不是magic决定。 */
                bool secondPageMagic = HasMagic(raw, Page);
                bool secondRawMagic = HasMagic(raw, RawPage);
                if (rawAligned && !secondPageMagic && secondRawMagic)
                {
                    data = new byte[raw.Length / RawPage * Page];
                    for (int p = 0, o = 0; o + RawPage <= raw.Length; p++, o += RawPage)
                    {
                        Buffer.BlockCopy(raw, o, data, p * Page, Page);
                    }
                    spare = true;
                    return true;
                }
                data = raw;
                return true;
            }
            return false;
        }

        private static List<Ps2Save> ReadSaves(Card c)
        {
            var saves = new List<Ps2Save>();
            int rootCount = (int)EntryLength(c, c.RootCluster, 0);
            List<DirEntry> root = ReadDirectory(c, c.RootCluster, rootCount);
            foreach (DirEntry e in root)
            {
                if ((e.Mode & ModeDir) == 0 || e.Name == "." || e.Name == "..") continue;
                var save = new Ps2Save { Name = e.Name, Dirent = e.Raw };
                foreach (DirEntry f in ReadDirectory(c, (int)e.Cluster, (int)e.Length))
                {
                    if ((f.Mode & ModeFile) == 0 || f.Name == "." || f.Name == "..") continue;
                    save.Files.Add(new Ps2SaveFile
                    {
                        Name = f.Name,
                        Dirent = f.Raw,
                        Data = ReadChain(c, (int)f.Cluster, (int)f.Length),
                    });
                }
                saves.Add(save);
            }
            return saves;
        }

        private sealed class DirEntry
        {
            public ushort Mode;
            public uint Length;
            public uint Cluster;
            public string Name;
            public byte[] Raw;
        }

        private static uint EntryLength(Card c, int cluster, int index)
        {
            byte[] raw = ReadChain(c, cluster, (index + 1) * Entry);
            return U32(raw, index * Entry + 4);
        }

        private static List<DirEntry> ReadDirectory(Card c, int cluster, int count)
        {
            var list = new List<DirEntry>();
            if (count <= 0 || count > c.AllocEnd) return list;
            byte[] bytes = ReadChain(c, cluster, count * Entry);
            for (int i = 0; i < count; i++)
            {
                int o = i * Entry;
                if (o + Entry > bytes.Length) break;
                ushort mode = (ushort)(bytes[o] | (bytes[o + 1] << 8));
                if ((mode & ModeExists) == 0) continue;
                string name = AsciiZ(bytes, o + 0x40, 32);
                var e = new DirEntry
                {
                    Mode = mode,
                    Length = U32(bytes, o + 4),
                    Cluster = U32(bytes, o + 16),
                    Name = name,
                    Raw = new byte[Entry],
                };
                Buffer.BlockCopy(bytes, o, e.Raw, 0, Entry);
                list.Add(e);
            }
            return list;
        }

        private static byte[] ReadChain(Card c, int start, int length)
        {
            if (length < 0 || length > c.CapacityBytes) throw new InvalidDataException("存档长度异常：" + length);
            byte[] outData = new byte[length];
            int written = 0;
            int cluster = start;
            var seen = new HashSet<int>();
            while (written < length)
            {
                if (cluster < 0 || cluster >= c.AllocEnd) throw new InvalidDataException("簇越界：" + cluster);
                if (!seen.Add(cluster)) throw new InvalidDataException("FAT 链成环。");
                int off = (c.AllocOffset + cluster) * c.ClusterSize;
                int take = Math.Min(c.ClusterSize, length - written);
                if (off < 0 || off + take > c.Data.Length) throw new InvalidDataException("簇超出镜像范围。");
                Buffer.BlockCopy(c.Data, off, outData, written, take);
                written += take;
                if (written >= length) break;
                int next;
                if (!FatNext(c, cluster, out next)) throw new InvalidDataException("FAT 链提前结束。");
                cluster = next;
            }
            return outData;
        }

        private static bool FatNext(Card c, int cluster, out int next)
        {
            next = -1;
            int per = c.EntriesPerCluster;
            int indirectIndex = cluster / per;
            int indirectSlot = indirectIndex / per;
            if (indirectSlot < 0 || indirectSlot >= c.IfcList.Length) return false;
            uint ifc = c.IfcList[indirectSlot];
            if (ifc == 0) return false;
            uint fatCluster = RawU32(c, (int)ifc, indirectIndex % per);
            uint entry = RawU32(c, (int)fatCluster, cluster % per);
            if ((entry & Allocated) == 0) return false;
            uint n = entry & ~Allocated;
            if (n == ChainEnd) return false;
            next = (int)n;
            return true;
        }

        private static uint RawU32(Card c, int cluster, int index)
        {
            int off = cluster * c.ClusterSize + index * 4;
            if (off < 0 || off + 4 > c.Data.Length) throw new InvalidDataException("FAT 越界。");
            return U32(c.Data, off);
        }

        /* ------------------------------------------------------------- 写入（重建整卡） */

        public static byte[] Build(IList<Ps2Save> saves, int dataBytes, bool withSpare)
        {
            int clusters = dataBytes / Cluster;
            int reservedTail = 2 * (PagesPerBlock / 2);
            int ifcCluster = 8;
            int fatClusters = 1;
            int allocOffset, allocEnd;
            while (true)
            {
                allocOffset = ifcCluster + 1 + fatClusters;
                allocEnd = clusters - allocOffset - reservedTail;
                int needed = (allocEnd + 255) / 256;
                if (needed <= fatClusters) break;
                fatClusters = needed;
            }

            byte[] card = new byte[clusters * Cluster];
            for (int i = 0; i < card.Length; i++) card[i] = 0xFF;
            uint[] fat = new uint[allocEnd];
            for (int i = 0; i < fat.Length; i++) fat[i] = ChainEnd;
            int next = 0;

            int rootEntries = 2 + saves.Count;
            int rootStart = next;
            next += ClustersFor(rootEntries * Entry);

            var root = new List<byte>();
            root.AddRange(DotEntry(".", NewDir, rootEntries, rootStart, 0));
            root.AddRange(DotEntry("..", RootParent, 0, rootStart, 0));

            var runs = new List<KeyValuePair<int, byte[]>>();
            for (int si = 0; si < saves.Count; si++)
            {
                Ps2Save save = saves[si];
                int entries = 2 + save.Files.Count;
                int dirStart = next;
                next += ClustersFor(entries * Entry);
                var dir = new List<byte>();
                dir.AddRange(DotEntry(".", NewDir, 0, rootStart, 2 + si));
                dir.AddRange(DotEntry("..", NewDir, 0, rootStart, 0));
                foreach (Ps2SaveFile f in save.Files)
                {
                    int start = next;
                    next += ClustersFor(f.Data == null ? 0 : f.Data.Length);
                    dir.AddRange(EntryFor(f.Dirent, f.Name, NewFile, f.Data == null ? 0 : f.Data.Length, start));
                    runs.Add(new KeyValuePair<int, byte[]>(start, f.Data ?? new byte[0]));
                }
                root.AddRange(EntryFor(save.Dirent, save.Name, NewDir, entries, dirStart));
                runs.Add(new KeyValuePair<int, byte[]>(dirStart, dir.ToArray()));
            }
            runs.Add(new KeyValuePair<int, byte[]>(rootStart, root.ToArray()));
            if (next > allocEnd) throw new InvalidDataException("记忆卡空间不足（需要 " + next + " 簇，只有 " + allocEnd + " 簇）。");

            foreach (KeyValuePair<int, byte[]> run in runs)
            {
                byte[] bytes = run.Value;
                int need = ClustersFor(bytes.Length);
                for (int step = 0; step < need; step++)
                {
                    int cluster = run.Key + step;
                    int from = step * Cluster;
                    int to = Math.Min(from + Cluster, bytes.Length);
                    if (from < bytes.Length)
                    {
                        int off = (allocOffset + cluster) * Cluster;
                        Buffer.BlockCopy(bytes, from, card, off, to - from);
                    }
                    fat[cluster] = step + 1 == need ? (Allocated | ChainEnd) : (Allocated | (uint)(cluster + 1));
                }
            }

            WriteSuperblock(card, clusters, allocOffset, allocEnd, ifcCluster, fatClusters);
            int backup = (clusters / (PagesPerBlock / 2) - 1) * PagesPerBlock * Page;
            Buffer.BlockCopy(card, 0, card, backup, Page);
            WriteFat(card, allocOffset, allocEnd, ifcCluster, fatClusters, fat);
            if (!withSpare) return card;
            return AddSpare(card);
        }

        public static byte[] BuildBlank(int dataBytes, bool withSpare)
        {
            return Build(new List<Ps2Save>(), dataBytes, withSpare);
        }

        private static int ClustersFor(int bytes)
        {
            return Math.Max(1, (bytes + Cluster - 1) / Cluster);
        }

        private static byte[] DotEntry(string name, ushort mode, int length, int cluster, int dirEntry)
        {
            byte[] e = new byte[Entry];
            e[0] = (byte)(mode & 0xFF); e[1] = (byte)(mode >> 8);
            Put32(e, 4, (uint)length);
            Put32(e, 16, (uint)cluster);
            Put32(e, 20, (uint)dirEntry);
            byte[] n = Encoding.ASCII.GetBytes(name);
            Buffer.BlockCopy(n, 0, e, 0x40, Math.Min(n.Length, 32));
            return e;
        }

        private static byte[] EntryFor(byte[] existing, string name, ushort defaultMode, int length, int cluster)
        {
            ushort supplied = existing != null && existing.Length >= Entry
                ? (ushort)(existing[0] | (existing[1] << 8)) : (ushort)0;
            byte[] e;
            if ((supplied & ModeExists) != 0)
            {
                e = new byte[Entry];
                Buffer.BlockCopy(existing, 0, e, 0, Entry);
                ushort corrected = (ushort)(supplied | (defaultMode & (ModeFile | ModeDir)));
                e[0] = (byte)(corrected & 0xFF); e[1] = (byte)(corrected >> 8);
            }
            else
            {
                e = new byte[Entry];
                e[0] = (byte)(defaultMode & 0xFF); e[1] = (byte)(defaultMode >> 8);
                byte[] n = Encoding.ASCII.GetBytes(name ?? "");
                Buffer.BlockCopy(n, 0, e, 0x40, Math.Min(n.Length, 32));
            }
            Put32(e, 4, (uint)length);
            Put32(e, 16, (uint)cluster);
            return e;
        }

        private static void WriteSuperblock(byte[] card, int clusters, int allocOffset, int allocEnd,
            int ifcCluster, int fatClusters)
        {
            Array.Clear(card, 0, 0x17C);
            Buffer.BlockCopy(Magic, 0, card, 0, Magic.Length);
            byte[] ver = Encoding.ASCII.GetBytes("1.2.0.0");
            Buffer.BlockCopy(ver, 0, card, 0x1C, ver.Length);
            Put16(card, 0x28, Page);
            Put16(card, 0x2A, 2);
            Put16(card, 0x2C, PagesPerBlock);
            Put16(card, 0x2E, 0xFF00);
            Put32(card, 0x30, (uint)clusters);
            Put32(card, 0x34, (uint)allocOffset);
            Put32(card, 0x38, (uint)allocEnd);
            Put32(card, 0x3C, 0);
            Put32(card, 0x40, (uint)(clusters / (PagesPerBlock / 2) - 1));
            Put32(card, 0x44, (uint)(clusters / (PagesPerBlock / 2) - 2));
            for (int i = 0; i < 32; i++) Put32(card, 0x50 + i * 4, i == 0 ? (uint)ifcCluster : 0);
            for (int i = 0; i < 32; i++) Put32(card, 0xD0 + i * 4, 0xFFFFFFFF);
            card[0x150] = 2;
            card[0x151] = 0x2B;
            Put32(card, 0x154, (uint)Cluster);
            Put32(card, 0x158, (uint)(Cluster / 4));
            Put32(card, 0x15C, (uint)(PagesPerBlock / 2));
            Put32(card, 0x160, 0xFFFFFFFF);
            int allocatable = clusters / 1000 * 1000 + 1;
            int room = clusters - allocOffset;
            Put32(card, 0x170, (uint)Math.Min(allocatable, room));
        }

        private static void WriteFat(byte[] card, int allocOffset, int allocEnd, int ifcCluster,
            int fatClusters, uint[] fat)
        {
            int firstFat = ifcCluster + 1;
            for (int i = 0; i < fatClusters; i++) Put32(card, ifcCluster * Cluster + i * 4, (uint)(firstFat + i));
            for (int cluster = 0; cluster < fat.Length; cluster++)
            {
                int fatCluster = firstFat + cluster / 256;
                int at = fatCluster * Cluster + (cluster % 256) * 4;
                Put32(card, at, fat[cluster]);
            }
        }

        /* ------------------------------------------------------------- ECC / 工具 */

        private static readonly byte[] ParityTable = BuildParity();
        private static readonly byte[] ColumnTable = BuildColumn();

        private static byte[] BuildParity()
        {
            byte[] t = new byte[256];
            for (int i = 0; i < 256; i++)
            {
                int b = i; b ^= b >> 1; b ^= b >> 2; b ^= b >> 4;
                t[i] = (byte)(b & 1);
            }
            return t;
        }

        private static byte[] BuildColumn()
        {
            byte[] masks = new byte[] { 0x55, 0x33, 0x0F, 0x00, 0xAA, 0xCC, 0xF0 };
            byte[] t = new byte[256];
            for (int i = 0; i < 256; i++)
            {
                int mask = 0;
                for (int k = 0; k < 7; k++)
                {
                    int b = i & masks[k]; b ^= b >> 1; b ^= b >> 2; b ^= b >> 4;
                    mask |= (b & 1) << k;
                }
                t[i] = (byte)mask;
            }
            return t;
        }

        private static byte[] Ecc(byte[] data, int off)
        {
            int column = 0x77;
            int lineComplement = 0x7F;
            int line = 0x7F;
            for (int i = 0; i < 128; i++)
            {
                int b = data[off + i];
                column ^= ColumnTable[b];
                if (ParityTable[b] == 1)
                {
                    lineComplement ^= (~i) & 0xFF;
                    line ^= i & 0xFF;
                }
            }
            return new byte[] { (byte)column, (byte)(lineComplement & 0x7F), (byte)(line & 0x7F) };
        }

        private static byte[] AddSpare(byte[] data)
        {
            byte[] outp = new byte[data.Length / Page * RawPage];
            int blockPages = PagesPerBlock;
            for (int block = 0; block * Page * blockPages < data.Length; block++)
            {
                int blockStart = block * Page * blockPages;
                int blockLen = Math.Min(Page * blockPages, data.Length - blockStart);
                bool erased = true;
                for (int i = 0; i < blockLen; i++) if (data[blockStart + i] != 0xFF) { erased = false; break; }
                for (int p = 0; p < blockLen / Page; p++)
                {
                    int src = blockStart + p * Page;
                    int dst = (blockStart / Page + p) * RawPage;
                    Buffer.BlockCopy(data, src, outp, dst, Page);
                    if (erased)
                    {
                        for (int i = 0; i < Spare; i++) outp[dst + Page + i] = 0xFF;
                    }
                    else
                    {
                        for (int chunk = 0; chunk < 4; chunk++)
                        {
                            byte[] code = Ecc(data, src + chunk * 128);
                            Buffer.BlockCopy(code, 0, outp, dst + Page + chunk * 3, 3);
                        }
                    }
                }
            }
            return outp;
        }

        private static int U16(byte[] d, int o) { return d[o] | (d[o + 1] << 8); }
        private static uint U32(byte[] d, int o)
        {
            return (uint)(d[o] | (d[o + 1] << 8) | (d[o + 2] << 16) | (d[o + 3] << 24));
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
        private static string AsciiZ(byte[] d, int o, int len)
        {
            int n = 0;
            while (n < len && d[o + n] != 0) n++;
            return Encoding.ASCII.GetString(d, o, n).Trim();
        }
    }
}
