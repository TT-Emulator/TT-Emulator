using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace RetroTool
{
    /// <summary>
    /// 只读 ZArchive（Cemu 的 .wua）目录，取顶层文件夹名 <c>&lt;titleid&gt;_v&lt;version&gt;</c>。
    /// 不启动 Cemu / 不跑游戏，纯后台解析（WUA 尾部 footer 指向 name table 与 file tree）。
    /// </summary>
    internal static class WiiUArchiveInfo
    {
        private const uint Magic = 0x169F52D6;
        private const int FooterSize = 144;

        /// <summary>解析失败返回 false。</summary>
        public static bool TryReadTitle(string wuaPath, out string titleId, out string version)
        {
            titleId = null;
            version = null;
            try
            {
                using (FileStream fs = new FileStream(wuaPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (fs.Length < FooterSize) return false;
                    byte[] footer = new byte[FooterSize];
                    fs.Seek(-FooterSize, SeekOrigin.End);
                    ReadExact(fs, footer, FooterSize);
                    if (U32(footer, FooterSize - 4) != Magic) return false;

                    long namesOff = (long)U64(footer, 32);
                    long namesLen = (long)U64(footer, 40);
                    long treeOff = (long)U64(footer, 48);
                    long treeLen = (long)U64(footer, 56);
                    if (namesLen <= 0 || treeLen <= 0 || namesLen > 64L * 1024 * 1024 || treeLen > 64L * 1024 * 1024)
                    {
                        return false;
                    }
                    if (namesOff < 0 || treeOff < 0 || namesOff + namesLen > fs.Length || treeOff + treeLen > fs.Length)
                    {
                        return false;
                    }

                    byte[] names = ReadRange(fs, namesOff, (int)namesLen);
                    byte[] tree = ReadRange(fs, treeOff, (int)treeLen);
                    int nodes = tree.Length / 16;
                    for (int i = 0; i < nodes; i++)
                    {
                        uint word0 = U32(tree, i * 16);
                        if ((word0 & 0x80000000u) != 0) continue; // 文件
                        if (word0 == 0x7FFFFFFFu) continue;       // 根
                        string name = NameAt(names, word0);
                        if (name == null) continue;
                        Match m = Regex.Match(name, "^([0-9A-Fa-f]{16})_v(\\d+)$");
                        if (!m.Success) continue;
                        titleId = m.Groups[1].Value.ToLowerInvariant();
                        version = m.Groups[2].Value;
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private static string NameAt(byte[] names, uint offset)
        {
            try
            {
                int at = (int)offset;
                if (at < 0 || at >= names.Length) return null;
                int len = names[at];
                int pos = at + 1;
                if ((len & 0x80) != 0)
                {
                    if (pos >= names.Length) return null;
                    len = (len & 0x7F) | (names[pos] << 7);
                    pos++;
                }
                if (len <= 0 || pos + len > names.Length) return null;
                return Encoding.UTF8.GetString(names, pos, len);
            }
            catch
            {
                return null;
            }
        }

        private static byte[] ReadRange(FileStream fs, long offset, int count)
        {
            byte[] buf = new byte[count];
            fs.Seek(offset, SeekOrigin.Begin);
            ReadExact(fs, buf, count);
            return buf;
        }

        private static void ReadExact(Stream s, byte[] buf, int count)
        {
            int got = 0;
            while (got < count)
            {
                int n = s.Read(buf, got, count - got);
                if (n <= 0) throw new EndOfStreamException();
                got += n;
            }
        }

        private static uint U32(byte[] b, int at)
        {
            return (uint)(b[at] << 24 | b[at + 1] << 16 | b[at + 2] << 8 | b[at + 3]);
        }

        private static ulong U64(byte[] b, int at)
        {
            ulong hi = U32(b, at);
            ulong lo = U32(b, at + 4);
            return (hi << 32) | lo;
        }
    }
}
