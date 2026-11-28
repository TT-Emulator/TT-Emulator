using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace RetroTool
{
    internal sealed class StateFileException : Exception
    {
        public StateFileException(string message)
            : base(message)
        {
        }
    }

    internal sealed class StateSlot
    {
        public int Index;
        public DateTime SavedAt;
        public byte[] Data;
        public byte[] Thumbnail;
        public string Note = "";
        /// <summary>存档时的 Slot-2 GBA 卡路径（空 = 没插卡）。melonDS 的卡带配置变了再读档会崩，
        /// 所以把当时的配置记下来，读档前比对。</summary>
        public string Slot2 = "";
    }

    /// <summary>
    /// 单个 ROM 的所有即时存档位，保存在 ROM 同目录、与 ROM 同名的 .rhs 文件里。
    /// 文件里同时记录 ROM 的 SHA-256，用来在载入时判断存档是否属于这个 ROM。
    /// </summary>
    internal sealed class StateSlotFile
    {
        public const int DefaultCapacity = 5;
        public const int MaxCapacity = 30;
        public const int HiddenSlot = 31;
        public const int MaxSlotsPerPage = 10;

        private const string Magic = "RHS2";
        private const uint FormatVersion = 4;
        private const uint MinFormatVersion = 2;   // v4 起每个槽位多记 Slot-2 GBA 卡路径
        private const int MaxEntryBytes = 256 * 1024 * 1024;   // PSP/3DS 状态可达 100 MB+
        private const int MaxThumbBytes = 4 * 1024 * 1024;
        private const int MaxNoteBytes = 2048;

        public string FilePath;
        public string RomPath;
        public string RomName;
        public long RomSize;
        public string RomHash = "";
        public string HashAlg = "sha256";
        public string CoreName = "";
        public string Platform = "";
        public int Capacity = DefaultCapacity;

        private readonly SortedDictionary<int, StateSlot> _slots = new SortedDictionary<int, StateSlot>();

        public int SlotCount
        {
            get { return _slots.Count; }
        }

        public bool HasAnySlot
        {
            get { return _slots.Count > 0; }
        }

        public static string PathForRom(string romPath)
        {
            return PathForRom(romPath, null);
        }

        /// <summary>
        /// ROM 同目录、同名的 .rhs；suffix 用于联机第二台机（例如 "_P2"），
        /// 避免两个实例写同一个文件。
        /// </summary>
        public static string PathForRom(string romPath, string suffix)
        {
            if (string.IsNullOrEmpty(romPath)) return null;

            string full = Path.GetFullPath(romPath);
            string dir = Path.GetDirectoryName(full);
            string name = Path.GetFileNameWithoutExtension(full);
            return Path.Combine(dir, name + (suffix == null ? "" : suffix) + ".rhs");
        }

        public static string HashBytes(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(data);
                return ToHex(hash);
            }
        }

        public static string HashFile(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(fs);
                return ToHex(hash);
            }
        }

        private static string ToHex(byte[] hash)
        {
            StringBuilder sb = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++)
            {
                sb.Append(hash[i].ToString("x2"));
            }
            return sb.ToString();
        }

        public static StateSlotFile Create(string romPath, string romHash, long romSize, string coreName, string platform)
        {
            return Create(romPath, romHash, romSize, coreName, platform, null);
        }

        public static StateSlotFile Create(string romPath, string romHash, long romSize, string coreName,
                                          string platform, string suffix)
        {
            StateSlotFile f = new StateSlotFile();
            f.FilePath = PathForRom(romPath, suffix);
            f.RomPath = Path.GetFullPath(romPath);
            f.RomName = Path.GetFileName(romPath);
            f.RomHash = romHash == null ? "" : romHash;
            f.RomSize = romSize;
            f.CoreName = coreName == null ? "" : coreName;
            f.Platform = platform == null ? "" : platform;
            f.Capacity = DefaultCapacity;
            return f;
        }

        public static StateSlotFile Load(string path, string romPath, string romHash, long romSize,
                                         string coreName, string platform)
        {
            StateSlotFile f = new StateSlotFile();
            f.FilePath = path;
            f.RomPath = Path.GetFullPath(romPath);

            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (BinaryReader br = new BinaryReader(fs))
            {
                byte[] magic = br.ReadBytes(4);
                if (magic.Length != 4 || magic[0] != (byte)'R' || magic[1] != (byte)'H' ||
                    magic[2] != (byte)'S' || magic[3] != (byte)'2')
                {
                    throw new StateFileException("不是有效的即时存档文件（文件头不正确）。");
                }

                uint version = br.ReadUInt32();
                if (version < MinFormatVersion || version > FormatVersion)
                {
                    throw new StateFileException("不支持的即时存档格式版本：" + version + "（当前程序支持 " + MinFormatVersion + " - " + FormatVersion + "）。");
                }

                bool hasSnapshotAndNote = version >= 3;

                f.Platform = ReadStringSafe(br, 64);
                f.RomName = ReadStringSafe(br, 512);
                f.RomSize = br.ReadInt64();
                f.HashAlg = ReadStringSafe(br, 32);
                f.RomHash = ReadStringSafe(br, 128);
                f.CoreName = ReadStringSafe(br, 256);

                int capacity = br.ReadInt32();
                int count = br.ReadInt32();
                if (count < 0 || count > HiddenSlot)
                {
                    throw new StateFileException("即时存档里的槽位数量无效：" + count);
                }

                f.Capacity = Math.Max(DefaultCapacity, Math.Min(MaxCapacity, capacity));

                for (int i = 0; i < count; i++)
                {
                    int index = br.ReadInt32();
                    long savedAt = br.ReadInt64();

                    string note = "";
                    byte[] thumbnail = null;
                    string slot2 = "";

                    if (hasSnapshotAndNote)
                    {
                        note = ReadStringSafe(br, MaxNoteBytes);

                        int thumbLength = br.ReadInt32();
                        if (thumbLength < 0 || thumbLength > MaxThumbBytes)
                        {
                            throw new StateFileException("即时存档里的快照长度无效：" + thumbLength);
                        }
                        if (thumbLength > 0)
                        {
                            thumbnail = br.ReadBytes(thumbLength);
                            if (thumbnail.Length != thumbLength)
                            {
                                throw new StateFileException("即时存档文件不完整（槽位 " + index + " 的快照）。");
                            }
                        }
                    }

                    if (version >= 4)
                    {
                        slot2 = ReadStringSafe(br, 1024);
                    }

                    int length = br.ReadInt32();
                    if (length < 0 || length > MaxEntryBytes)
                    {
                        throw new StateFileException("即时存档里的槽位数据长度无效：" + length);
                    }

                    byte[] data = br.ReadBytes(length);
                    if (data.Length != length)
                    {
                        throw new StateFileException("即时存档文件不完整（槽位 " + index + "）。");
                    }

                    if (index < 1 || index > HiddenSlot) continue;
                    if (length == 0) continue;

                    StateSlot slot = new StateSlot();
                    slot.Index = index;
                    slot.SavedAt = DateTime.FromBinary(savedAt);
                    slot.Data = data;
                    slot.Thumbnail = thumbnail;
                    slot.Note = note;
                    slot.Slot2 = version >= 4 ? (slot2 ?? "") : null;   // v3 及更早没记录 = 不知道（null，不做校验）
                    f._slots[index] = slot;

                    if (index <= MaxCapacity && index > f.Capacity)
                    {
                        f.Capacity = index;
                    }
                }
            }

            f.CheckCompatibility(romPath, romHash, romSize);
            return f;
        }

        private void CheckCompatibility(string romPath, string romHash, long romSize)
        {
            string currentName = Path.GetFileName(romPath);

            if (string.Equals(HashAlg, "sha256", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrEmpty(RomHash) && !string.IsNullOrEmpty(romHash))
            {
                if (!string.Equals(RomHash, romHash, StringComparison.OrdinalIgnoreCase))
                {
                    throw new StateFileException(
                        "这份即时存档属于另一个 ROM（SHA-256 不一致）。\r\n" +
                        "存档记录的 ROM：" + RomName + "\r\n" +
                        "当前打开的 ROM：" + currentName);
                }
                return;
            }

            if (RomSize > 0 && romSize > 0 && RomSize != romSize)
            {
                throw new StateFileException(
                    "这份即时存档的 ROM 大小与当前 ROM 不一致（" + RomSize + " / " + romSize + " 字节）。");
            }

            if (!string.IsNullOrEmpty(RomName) &&
                !string.Equals(RomName, currentName, StringComparison.OrdinalIgnoreCase))
            {
                throw new StateFileException(
                    "这份即时存档的文件名与当前 ROM 不一致（" + RomName + " / " + currentName + "）。");
            }
        }

        public bool HasSlot(int slot)
        {
            return _slots.ContainsKey(slot);
        }

        public byte[] GetSlotData(int slot)
        {
            StateSlot s;
            if (!_slots.TryGetValue(slot, out s)) return null;
            return s.Data;
        }

        public DateTime GetSlotTime(int slot)
        {
            StateSlot s;
            if (!_slots.TryGetValue(slot, out s)) return DateTime.MinValue;
            return s.SavedAt;
        }

        public void SetSlot(int slot, byte[] data)
        {
            SetSlot(slot, data, null);
        }

        public void SetSlot(int slot, byte[] data, byte[] thumbnailPng)
        {
            SetSlot(slot, data, thumbnailPng, null);
        }

        public void SetSlot(int slot, byte[] data, byte[] thumbnailPng, string slot2)
        {
            if (slot < 1 || slot > Capacity)
            {
                throw new ArgumentOutOfRangeException("slot", "槽位超出范围：" + slot);
            }
            if (data == null || data.Length == 0)
            {
                throw new ArgumentException("存档数据为空。", "data");
            }

            StateSlot old;
            string note = _slots.TryGetValue(slot, out old) ? old.Note : "";

            StateSlot s = new StateSlot();
            s.Index = slot;
            s.SavedAt = DateTime.Now;
            s.Data = data;
            s.Thumbnail = thumbnailPng;
            s.Note = note;
            s.Slot2 = slot2 == null ? "" : slot2;
            _slots[slot] = s;
        }

        /// <summary>某个槽位保存时的 Slot-2 GBA 卡路径；空 = 当时没插卡，缺记录（旧格式）= null。</summary>
        public string GetSlot2(int slot)
        {
            StateSlot s;
            if (!_slots.TryGetValue(slot, out s)) return null;
            return s.Slot2;
        }

        public string GetNote(int slot)
        {
            StateSlot s;
            if (!_slots.TryGetValue(slot, out s)) return "";
            return s.Note == null ? "" : s.Note;
        }

        public bool SetNote(int slot, string note)
        {
            StateSlot s;
            if (!_slots.TryGetValue(slot, out s)) return false;

            if (note == null) note = "";
            note = note.Trim();
            if (note.Length > 300) note = note.Substring(0, 300);
            s.Note = note;
            return true;
        }

        public byte[] GetThumbnail(int slot)
        {
            StateSlot s;
            if (!_slots.TryGetValue(slot, out s)) return null;
            return s.Thumbnail;
        }

        public bool RemoveSlot(int slot)
        {
            if (!_slots.ContainsKey(slot)) return false;
            _slots.Remove(slot);
            return true;
        }

        /// <summary>隐藏槽位 31：保存上一次存/读档的撤销记录。</summary>
        public bool HasUndoState
        {
            get { return _slots.ContainsKey(HiddenSlot); }
        }

        public byte[] GetUndoState()
        {
            StateSlot s;
            if (!_slots.TryGetValue(HiddenSlot, out s)) return null;
            return s.Data;
        }

        public void SetUndoState(byte[] data)
        {
            if (data == null || data.Length == 0) return;

            StateSlot s = new StateSlot();
            s.Index = HiddenSlot;
            s.SavedAt = DateTime.Now;
            s.Data = data;
            _slots[HiddenSlot] = s;
        }

        public void ClearUndoState()
        {
            _slots.Remove(HiddenSlot);
        }

        public bool AddSlot()
        {
            if (Capacity >= MaxCapacity) return false;
            Capacity++;
            return true;
        }

        /// <summary>从旧版 saves\State 目录导入 slot_XX.rhs，导入后立即可用，下次保存时写入新文件。</summary>
        public int ImportLegacy(string legacyDir)
        {
            if (string.IsNullOrEmpty(legacyDir) || !Directory.Exists(legacyDir)) return 0;

            string[] files;
            try
            {
                files = Directory.GetFiles(legacyDir, "slot_*.rhs");
            }
            catch
            {
                return 0;
            }

            int imported = 0;
            for (int i = 0; i < files.Length; i++)
            {
                string name = Path.GetFileNameWithoutExtension(files[i]);
                if (name == null || name.Length <= 5) continue;

                int index;
                if (!int.TryParse(name.Substring(5), out index)) continue;
                if (index < 1 || index > MaxCapacity) continue;
                if (_slots.ContainsKey(index)) continue;

                try
                {
                    byte[] data = SaveManager.ReadState(files[i]);
                    if (data == null || data.Length == 0) continue;

                    StateSlot s = new StateSlot();
                    s.Index = index;
                    s.SavedAt = File.GetLastWriteTime(files[i]);
                    s.Data = data;
                    _slots[index] = s;
                    imported++;

                    if (index > Capacity) Capacity = Math.Min(MaxCapacity, index);
                }
                catch
                {
                    // 单个旧存档损坏不影响其它槽位
                }
            }

            if (Capacity < DefaultCapacity) Capacity = DefaultCapacity;
            return imported;
        }

        public void Save()
        {
            if (string.IsNullOrEmpty(FilePath))
            {
                throw new IOException("没有可写入的即时存档路径。");
            }

            byte[] bytes = SerializeContainer();
            string dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string temp = FilePath + ".tmp";
            try
            {
                File.WriteAllBytes(temp, bytes);

                if (File.Exists(FilePath))
                {
                    try
                    {
                        File.Replace(temp, FilePath, null);
                    }
                    catch
                    {
                        File.Copy(temp, FilePath, true);
                        TryDelete(temp);
                    }
                }
                else
                {
                    File.Move(temp, FilePath);
                }
            }
            catch (Exception ex)
            {
                TryDelete(temp);
                throw new IOException("无法写入即时存档文件：\r\n" + FilePath + "\r\n\r\n" + ex.Message, ex);
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
            }
        }

        private byte[] SerializeContainer()
        {
            using (MemoryStream ms = new MemoryStream())
            {
                using (BinaryWriter bw = new BinaryWriter(ms, Encoding.UTF8))
                {
                    bw.Write(new byte[] { (byte)'R', (byte)'H', (byte)'S', (byte)'2' });
                    bw.Write(FormatVersion);
                    bw.Write(Platform == null ? "" : Platform);
                    bw.Write(RomName == null ? "" : RomName);
                    bw.Write(RomSize);
                    bw.Write(HashAlg == null ? "sha256" : HashAlg);
                    bw.Write(RomHash == null ? "" : RomHash);
                    bw.Write(CoreName == null ? "" : CoreName);
                    bw.Write(Capacity);
                    bw.Write(_slots.Count);

                    foreach (KeyValuePair<int, StateSlot> kv in _slots)
                    {
                        StateSlot s = kv.Value;
                        bw.Write(s.Index);
                        bw.Write(s.SavedAt.ToBinary());
                        bw.Write(s.Note == null ? "" : s.Note);

                        if (s.Thumbnail == null)
                        {
                            bw.Write(0);
                        }
                        else
                        {
                            bw.Write(s.Thumbnail.Length);
                            bw.Write(s.Thumbnail);
                        }

                        bw.Write(s.Slot2 == null ? "" : s.Slot2);
                        bw.Write(s.Data.Length);
                        bw.Write(s.Data);
                    }
                }

                return ms.ToArray();
            }
        }

        private static string ReadStringSafe(BinaryReader br, int maxBytes)
        {
            int length = 0;
            int shift = 0;

            while (true)
            {
                if (shift > 28)
                {
                    throw new StateFileException("即时存档文件损坏（字符串长度无效）。");
                }

                byte b = br.ReadByte();
                length |= (b & 0x7F) << shift;
                if ((b & 0x80) == 0) break;
                shift += 7;
            }

            if (length < 0 || length > maxBytes)
            {
                throw new StateFileException("即时存档文件损坏（字符串过长）。");
            }

            byte[] buffer = br.ReadBytes(length);
            if (buffer.Length != length)
            {
                throw new StateFileException("即时存档文件不完整。");
            }

            return Encoding.UTF8.GetString(buffer);
        }
    }
}
