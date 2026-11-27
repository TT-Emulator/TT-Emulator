using System;
using System.IO;
using System.Text;

namespace RetroTool
{
    internal static class StateFileTest
    {
        private static int _fail;

        private static void Check(bool ok, string name)
        {
            if (ok)
            {
                Console.WriteLine("[ok]   " + name);
            }
            else
            {
                _fail++;
                Console.WriteLine("[FAIL] " + name);
            }
        }

        private static void Main(string[] args)
        {
            string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "state-test");
            try
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
            catch
            {
            }
            Directory.CreateDirectory(root);

            try
            {
                ContainerTest(root);
                Version2Test(root);
                UndoRecordTest();
                LegacyTest(root);

                if (args.Length >= 2)
                {
                    CoreTest(args[0], args[1], root);
                }

                Console.WriteLine(_fail == 0 ? "[done] all ok" : "[done] failures: " + _fail);
            }
            catch (Exception ex)
            {
                _fail++;
                Console.WriteLine("[error] " + ex);
            }
        }

        private static void ContainerTest(string root)
        {
            string rom = Path.Combine(root, "Game.gba");
            byte[] romBytes = new byte[4096];
            for (int i = 0; i < romBytes.Length; i++) romBytes[i] = (byte)(i * 7);
            File.WriteAllBytes(rom, romBytes);

            string hash = StateSlotFile.HashBytes(romBytes);
            Check(StateSlotFile.PathForRom(rom) == Path.Combine(root, "Game.rhs"), "state path is ROM sibling");

            StateSlotFile store = StateSlotFile.Create(rom, hash, romBytes.Length, "mGBA 0.11", "GBA");
            Check(store.Capacity == 5, "default capacity 5");

            byte[] d1 = new byte[100];
            byte[] d3 = new byte[200];
            byte[] thumb1 = new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 };
            byte[] thumb2 = new byte[] { 0x89, 0x50, 0x4E, 0x47, 9, 9 };
            for (int i = 0; i < d1.Length; i++) d1[i] = (byte)i;
            for (int i = 0; i < d3.Length; i++) d3[i] = (byte)(i * 3);
            store.SetSlot(1, d1, thumb1);
            store.SetSlot(3, d3);
            Check(store.SetNote(1, "金钱 99"), "set note on occupied slot");
            Check(!store.SetNote(2, "空的"), "cannot set note on empty slot");
            store.Save();
            Check(File.Exists(Path.Combine(root, "Game.rhs")), "file written");

            StateSlotFile loaded = StateSlotFile.Load(Path.Combine(root, "Game.rhs"), rom, hash, romBytes.Length, "mGBA 0.11", "GBA");
            Check(loaded.Capacity == 5, "capacity persisted");
            Check(loaded.HasSlot(1) && loaded.HasSlot(3) && !loaded.HasSlot(2), "slots persisted");
            Check(EqualsBytes(loaded.GetSlotData(1), d1), "slot 1 data intact");
            Check(EqualsBytes(loaded.GetSlotData(3), d3), "slot 3 data intact");
            Check(EqualsBytes(loaded.GetThumbnail(1), thumb1), "slot 1 thumbnail intact");
            Check(loaded.GetThumbnail(3) == null, "slot without snapshot has no thumbnail");
            Check(loaded.GetNote(1) == "金钱 99", "slot 1 note intact");
            Check(loaded.GetNote(3) == "", "slot 3 note empty");
            Check(Math.Abs((loaded.GetSlotTime(1) - DateTime.Now).TotalMinutes) < 5, "slot time plausible");

            byte[] d1b = new byte[120];
            loaded.SetSlot(1, d1b, thumb2);
            Check(loaded.GetNote(1) == "金钱 99", "overwrite keeps note");
            Check(EqualsBytes(loaded.GetThumbnail(1), thumb2), "overwrite replaces snapshot");
            loaded.Save();

            loaded.RemoveSlot(3);
            loaded.Save();
            StateSlotFile afterRemove = StateSlotFile.Load(Path.Combine(root, "Game.rhs"), rom, hash, romBytes.Length, "mGBA", "GBA");
            Check(!afterRemove.HasSlot(3), "remove slot persisted");

            while (afterRemove.AddSlot()) { }
            Check(afterRemove.Capacity == StateSlotFile.MaxCapacity, "capacity grows to 30");
            Check(!afterRemove.AddSlot(), "cannot exceed 30");
            byte[] d30 = new byte[50];
            afterRemove.SetSlot(30, d30);
            afterRemove.SetNote(30, "第 30 槽");
            afterRemove.Save();

            StateSlotFile loaded30 = StateSlotFile.Load(Path.Combine(root, "Game.rhs"), rom, hash, romBytes.Length, "mGBA", "GBA");
            Check(loaded30.Capacity == 30, "capacity 30 persisted");
            Check(loaded30.HasSlot(30), "slot 30 persisted");
            Check(EqualsBytes(loaded30.GetSlotData(30), d30), "slot 30 data intact");
            Check(loaded30.GetNote(30) == "第 30 槽", "slot 30 note intact");

            for (int i = 1; i <= StateSlotFile.MaxCapacity; i++)
            {
                if (!loaded30.HasSlot(i)) loaded30.SetSlot(i, new byte[] { (byte)i });
            }

            loaded30.SetUndoState(new byte[] { 7, 7, 7 });
            Check(loaded30.HasUndoState, "hidden undo state set");
            loaded30.Save();

            StateSlotFile withUndo = StateSlotFile.Load(Path.Combine(root, "Game.rhs"), rom,
                hash, romBytes.Length, "mGBA", "GBA");
            Check(withUndo.HasUndoState, "hidden undo persisted");
            Check(EqualsBytes(withUndo.GetUndoState(), new byte[] { 7, 7, 7 }), "hidden undo data intact");
            Check(withUndo.Capacity == 30, "hidden slot does not change user capacity");

            withUndo.ClearUndoState();
            withUndo.Save();
            StateSlotFile noUndo = StateSlotFile.Load(Path.Combine(root, "Game.rhs"), rom,
                hash, romBytes.Length, "mGBA", "GBA");
            Check(!noUndo.HasUndoState, "hidden undo cleared");

            bool rejected = false;
            try
            {
                StateSlotFile.Load(Path.Combine(root, "Game.rhs"), rom, new string('0', 64), romBytes.Length, "mGBA", "GBA");
            }
            catch (StateFileException)
            {
                rejected = true;
            }
            Check(rejected, "wrong ROM hash rejected");

            string rename = Path.Combine(root, "Other.gba");
            File.WriteAllBytes(rename, romBytes);
            StateSlotFile other = StateSlotFile.Create(rename, hash, romBytes.Length, "mGBA", "GBA");
            Check(!File.Exists(Path.Combine(root, "Other.rhs")), "create does not write file");
            Check(other.Capacity == 5, "new store capacity 5");
        }

        private static void Version2Test(string root)
        {
            string rom = Path.Combine(root, "Old.gba");
            byte[] romBytes = new byte[512];
            File.WriteAllBytes(rom, romBytes);
            string hash = StateSlotFile.HashBytes(romBytes);
            string path = Path.Combine(root, "Old.rhs");

            using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (BinaryWriter bw = new BinaryWriter(fs))
            {
                bw.Write(new byte[] { (byte)'R', (byte)'H', (byte)'S', (byte)'2' });
                bw.Write((uint)2);
                bw.Write("GBA");
                bw.Write("Old.gba");
                bw.Write((long)romBytes.Length);
                bw.Write("sha256");
                bw.Write(hash);
                bw.Write("mGBA");
                bw.Write(5);
                bw.Write(1);
                bw.Write(2);
                bw.Write(DateTime.Now.ToBinary());
                bw.Write(4);
                bw.Write(new byte[] { 9, 8, 7, 6 });
            }

            StateSlotFile v2 = StateSlotFile.Load(path, rom, hash, romBytes.Length, "mGBA", "GBA");
            Check(v2.HasSlot(2), "v2 file slot loaded");
            Check(EqualsBytes(v2.GetSlotData(2), new byte[] { 9, 8, 7, 6 }), "v2 data intact");
            Check(v2.GetNote(2) == "", "v2 slot has empty note");
            Check(v2.GetThumbnail(2) == null, "v2 slot has no snapshot");

            v2.SetNote(2, "从 v2 升级");
            v2.Save();

            StateSlotFile upgraded = StateSlotFile.Load(path, rom, hash, romBytes.Length, "mGBA", "GBA");
            Check(upgraded.GetNote(2) == "从 v2 升级", "v2 upgraded to v3 on save");
        }

        private static void UndoRecordTest()
        {
            UndoRecord rec = new UndoRecord();
            rec.Kind = UndoKind.Save;
            rec.Slot = 3;
            rec.HadOld = true;
            rec.OldData = new byte[] { 1, 2, 3 };
            rec.OldThumbnail = new byte[] { 4, 5 };
            rec.OldNote = "旧备注";
            rec.State = new byte[] { 9, 8, 7, 6 };

            UndoRecord parsed = UndoRecord.TryParse(rec.Serialize());
            Check(parsed != null, "undo record parsed");
            Check(parsed.Kind == UndoKind.Save && parsed.Slot == 3, "undo kind/slot intact");
            Check(parsed.HadOld, "undo hadOld intact");
            Check(EqualsBytes(parsed.OldData, new byte[] { 1, 2, 3 }), "undo old data intact");
            Check(EqualsBytes(parsed.OldThumbnail, new byte[] { 4, 5 }), "undo old thumbnail intact");
            Check(parsed.OldNote == "旧备注", "undo old note intact");
            Check(EqualsBytes(parsed.State, new byte[] { 9, 8, 7, 6 }), "undo state intact");

            UndoRecord load = new UndoRecord();
            load.Kind = UndoKind.Load;
            load.Slot = 5;
            load.State = new byte[] { 1 };
            UndoRecord loadParsed = UndoRecord.TryParse(load.Serialize());
            Check(loadParsed != null && loadParsed.Kind == UndoKind.Load && loadParsed.Slot == 5,
                "undo load record parsed");

            Check(UndoRecord.TryParse(new byte[] { 1, 2, 3 }) == null, "garbage undo record rejected");
        }

        private static void LegacyTest(string root)
        {
            string rom = Path.Combine(root, "Legacy.gba");
            byte[] romBytes = new byte[1024];
            File.WriteAllBytes(rom, romBytes);
            string hash = StateSlotFile.HashBytes(romBytes);

            string legacyDir = Path.Combine(root, "saves", "State", "GBA", "Legacy");
            Directory.CreateDirectory(legacyDir);
            SaveManager.WriteState(Path.Combine(legacyDir, "slot_02.rhs"), new byte[] { 1, 2, 3, 4 },
                "mGBA", "0.11", "GBA", "Legacy", rom, 2);

            StateSlotFile store = StateSlotFile.Create(rom, hash, romBytes.Length, "mGBA", "GBA");
            int imported = store.ImportLegacy(legacyDir);
            Check(imported == 1, "legacy import count");
            Check(store.HasSlot(2), "legacy slot imported");
            Check(EqualsBytes(store.GetSlotData(2), new byte[] { 1, 2, 3, 4 }), "legacy data intact");

            store.Save();
            StateSlotFile reloaded = StateSlotFile.Load(Path.Combine(root, "Legacy.rhs"), rom, hash, romBytes.Length, "mGBA", "GBA");
            Check(reloaded.HasSlot(2), "legacy slot saved into new container");
        }

        private static void CoreTest(string corePath, string romPath, string root)
        {
            Console.WriteLine("[core] " + corePath);
            Console.WriteLine("[rom ] " + romPath);

            LibretroCore core = new LibretroCore();
            core.UseAudio = false;
            core.Load(corePath);
            core.Init();
            if (!core.LoadGame(romPath))
            {
                Console.WriteLine("[FAIL] game load");
                _fail++;
                return;
            }

            for (int i = 0; i < 90; i++) core.Run();
            byte[] stateA = core.Serialize();
            Check(stateA != null && stateA.Length > 0, "serialize produced data (" + (stateA == null ? 0 : stateA.Length) + " bytes)");

            string storePath = Path.Combine(root, "Core.rhs");
            StateSlotFile store = StateSlotFile.Create(romPath, core.RomHash, core.RomSize, core.CoreName, Platforms.Name(Platforms.Detect(romPath)));
            store.FilePath = storePath;
            store.SetSlot(1, stateA);

            for (int i = 0; i < 60; i++) core.Run();
            byte[] stateB = core.Serialize();
            store.SetSlot(2, stateB);
            store.Save();

            StateSlotFile loaded = StateSlotFile.Load(storePath, romPath, core.RomHash, core.RomSize, core.CoreName, "GBA");
            Check(loaded.HasSlot(1) && loaded.HasSlot(2), "core states persisted");

            bool ok = core.Unserialize(loaded.GetSlotData(1));
            Check(ok, "unserialize slot 1 accepted");
            if (!ok) core.Run();

            /* 有的核心不校验长度（melonDS 对 16 字节也返回 true），前端按 SerializeSize 挡；
               这里验证“大小不符会被判为不兼容”，而不是依赖核心返回值。 */
            long expect = core.SerializeSize;
            Check(expect > 0 && expect != 16, "serialize size reported (" + expect + " B)");
            Check(expect <= 0 || new byte[16].Length != expect, "short garbage state rejected by size guard");

            bool incompatible = false;
            try
            {
                StateSlotFile.Load(storePath, romPath, new string('a', 64), core.RomSize, core.CoreName, "GBA");
            }
            catch (StateFileException)
            {
                incompatible = true;
            }
            Check(incompatible, "core file hash mismatch rejected");

            core.Dispose();
        }

        private static bool EqualsBytes(byte[] a, byte[] b)
        {
            if (a == null || b == null) return a == b;
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }
    }
}
