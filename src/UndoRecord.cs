using System;
using System.IO;
using System.Text;

namespace RetroTool
{
    internal static class UndoKind
    {
        public const int Save = 1;
        public const int Load = 2;
    }

    /// <summary>
    /// 隐藏槽位里保存的撤销记录：上一次存档/读档前的游戏状态，以及（存档时）被覆盖槽位的旧内容。
    /// </summary>
    internal sealed class UndoRecord
    {
        private const string Magic = "UNDO1";
        private const int Version = 1;
        private const int MaxBlob = 64 * 1024 * 1024;

        public int Kind;
        public int Slot;
        public bool HadOld;
        public byte[] OldData;
        public byte[] OldThumbnail;
        public string OldNote = "";
        public byte[] State;

        public byte[] Serialize()
        {
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter bw = new BinaryWriter(ms, Encoding.UTF8))
            {
                bw.Write(Encoding.ASCII.GetBytes(Magic));
                bw.Write(Version);
                bw.Write(Kind);
                bw.Write(Slot);
                bw.Write(HadOld);
                bw.Write(OldNote == null ? "" : OldNote);

                WriteBlob(bw, OldData);
                WriteBlob(bw, OldThumbnail);
                WriteBlob(bw, State);

                return ms.ToArray();
            }
        }

        public static UndoRecord TryParse(byte[] data)
        {
            if (data == null || data.Length < 5 + 4 || data.Length > MaxBlob) return null;

            try
            {
                using (MemoryStream ms = new MemoryStream(data))
                using (BinaryReader br = new BinaryReader(ms, Encoding.UTF8))
                {
                    byte[] magic = br.ReadBytes(5);
                    if (magic.Length != 5 || Encoding.ASCII.GetString(magic) != Magic) return null;

                    int version = br.ReadInt32();
                    if (version != Version) return null;

                    UndoRecord rec = new UndoRecord();
                    rec.Kind = br.ReadInt32();
                    rec.Slot = br.ReadInt32();
                    rec.HadOld = br.ReadBoolean();
                    rec.OldNote = ReadStringSafe(br, 4096);

                    rec.OldData = ReadBlob(br);
                    rec.OldThumbnail = ReadBlob(br);
                    rec.State = ReadBlob(br);

                    return rec;
                }
            }
            catch
            {
                return null;
            }
        }

        private static void WriteBlob(BinaryWriter bw, byte[] data)
        {
            if (data == null)
            {
                bw.Write(0);
                return;
            }

            bw.Write(data.Length);
            bw.Write(data);
        }

        private static byte[] ReadBlob(BinaryReader br)
        {
            int length = br.ReadInt32();
            if (length < 0 || length > MaxBlob) throw new InvalidDataException("undo blob length");

            byte[] data = br.ReadBytes(length);
            if (data.Length != length) throw new EndOfStreamException();
            return data;
        }

        private static string ReadStringSafe(BinaryReader br, int maxBytes)
        {
            int length = 0;
            int shift = 0;

            while (true)
            {
                byte b = br.ReadByte();
                length |= (b & 0x7F) << shift;
                if ((b & 0x80) == 0) break;
                shift += 7;
                if (shift > 28) throw new InvalidDataException("undo string length");
            }

            if (length < 0 || length > maxBytes) throw new InvalidDataException("undo string size");

            byte[] buffer = br.ReadBytes(length);
            if (buffer.Length != length) throw new EndOfStreamException();
            return Encoding.UTF8.GetString(buffer);
        }
    }
}
