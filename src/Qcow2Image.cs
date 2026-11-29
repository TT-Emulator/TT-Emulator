using System;
using System.IO;

namespace RetroTool
{
    /// <summary>qcow2 头信息（只读解析，够 xemu HDD 状态显示用）。</summary>
    internal sealed class Qcow2Info
    {
        public bool Valid;
        public long VirtualSize;
        public long FileSize;
        public int ClusterSize;
        public int Version;
    }

    /// <summary>
    /// 最小 qcow2 工具（2026-11-30）：只做两件事——
    ///   ① 读头（虚拟容量 / 实际文件大小），给设置页显示 HDD 状态；
    ///   ② 写一个**空白** qcow2（虚拟容量可选）。
    /// 不解析 guest 数据、不做压缩；xemu 自带 Dashboard 的镜像由核心自己写出。
    /// 格式按 QEMU qcow2 v3：cluster=64 KB，cluster 0=头，1=refcount table，
    /// 2=refcount block，3=L1 表，其余全部未分配（读出来是 0）。
    /// </summary>
    internal static class Qcow2Image
    {
        public const int ClusterBits = 16;
        public const int ClusterSize = 1 << ClusterBits;

        public static bool IsQcow2(string path)
        {
            try
            {
                if (!File.Exists(path)) return false;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] magic = new byte[4];
                    if (fs.Read(magic, 0, 4) != 4) return false;
                    return magic[0] == (byte)'Q' && magic[1] == (byte)'F' && magic[2] == (byte)'I' && magic[3] == 0xFB;
                }
            }
            catch
            {
                return false;
            }
        }

        public static Qcow2Info Inspect(string path)
        {
            Qcow2Info info = new Qcow2Info();
            try
            {
                if (!File.Exists(path)) return info;
                info.FileSize = new FileInfo(path).Length;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] head = new byte[104];
                    if (fs.Read(head, 0, head.Length) != head.Length) return info;
                    if (head[0] != (byte)'Q' || head[1] != (byte)'F' || head[2] != (byte)'I' || head[3] != 0xFB)
                    {
                        return info;
                    }
                    info.Version = (int)ReadBe32(head, 4);
                    info.ClusterSize = 1 << (int)ReadBe32(head, 20);
                    info.VirtualSize = (long)ReadBe64(head, 24);
                    info.Valid = info.ClusterSize >= 512 && info.VirtualSize > 0;
                }
            }
            catch
            {
                info.Valid = false;
            }
            return info;
        }

        /// <summary>写一个空白 qcow2（未格式化，Xbox 里看到的是空盘）。</summary>
        public static void CreateBlank(string path, long virtualSize)
        {
            if (virtualSize <= 0) throw new ArgumentOutOfRangeException("virtualSize");
            if (virtualSize % ClusterSize != 0) virtualSize = (virtualSize + ClusterSize - 1) / ClusterSize * ClusterSize;

            int l2Entries = ClusterSize / 8;
            long perL1 = (long)l2Entries * ClusterSize;
            long l1SizeLong = (virtualSize + perL1 - 1) / perL1;
            if (l1SizeLong > l2Entries) throw new ArgumentOutOfRangeException("virtualSize", "虚拟容量过大");
            uint l1Size = (uint)l1SizeLong;
            uint l1Offset = 3u * ClusterSize;
            uint refTableOffset = 1u * ClusterSize;

            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            byte[] header = new byte[ClusterSize];
            header[0] = (byte)'Q'; header[1] = (byte)'F'; header[2] = (byte)'I'; header[3] = 0xFB;
            WriteBe32(header, 4, 3);                 // version 3
            WriteBe64(header, 8, 0);                 // backing file offset
            WriteBe32(header, 16, 0);                // backing file size
            WriteBe32(header, 20, ClusterBits);      // cluster_bits
            WriteBe64(header, 24, (ulong)virtualSize);
            WriteBe32(header, 32, 0);                // crypt method
            WriteBe32(header, 36, l1Size);
            WriteBe64(header, 40, l1Offset);
            WriteBe64(header, 48, refTableOffset);
            WriteBe32(header, 56, 1);                // refcount table clusters
            WriteBe32(header, 60, 0);                // nb snapshots
            WriteBe64(header, 64, 0);                // snapshots offset
            WriteBe64(header, 72, 0);                // incompatible features
            WriteBe64(header, 80, 0);                // compatible features
            WriteBe64(header, 88, 0);                // autoclear features
            WriteBe32(header, 96, 4);                // refcount order
            WriteBe32(header, 100, 104);             // header length

            byte[] refTable = new byte[ClusterSize];
            WriteBe64(refTable, 0, 2u * ClusterSize); // refcount block 在 cluster 2

            byte[] refBlock = new byte[ClusterSize];
            /* cluster 0..3 各被引用一次（u16 大端，refcount_bits=16）。 */
            for (int i = 0; i < 4; i++) WriteBe16(refBlock, i * 2, 1);

            byte[] l1 = new byte[ClusterSize];

            using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(header, 0, header.Length);
                fs.Write(refTable, 0, refTable.Length);
                fs.Write(refBlock, 0, refBlock.Length);
                fs.Write(l1, 0, l1.Length);
            }
        }

        public static string FormatSize(long bytes)
        {
            if (bytes >= 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024 * 1024)).ToString("0.##") + " GB";
            if (bytes >= 1024L * 1024) return (bytes / (1024.0 * 1024)).ToString("0.#") + " MB";
            if (bytes >= 1024) return (bytes / 1024.0).ToString("0.#") + " KB";
            return bytes + " B";
        }

        private static uint ReadBe32(byte[] b, int o)
        {
            return ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3];
        }

        private static ulong ReadBe64(byte[] b, int o)
        {
            return ((ulong)ReadBe32(b, o) << 32) | ReadBe32(b, o + 4);
        }

        private static void WriteBe16(byte[] b, int o, ushort v)
        {
            b[o] = (byte)(v >> 8);
            b[o + 1] = (byte)v;
        }

        private static void WriteBe32(byte[] b, int o, uint v)
        {
            b[o] = (byte)(v >> 24);
            b[o + 1] = (byte)(v >> 16);
            b[o + 2] = (byte)(v >> 8);
            b[o + 3] = (byte)v;
        }

        private static void WriteBe64(byte[] b, int o, ulong v)
        {
            WriteBe32(b, o, (uint)(v >> 32));
            WriteBe32(b, o + 4, (uint)v);
        }
    }
}
