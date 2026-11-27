using System;
using System.Collections;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    internal static class MainFormStateTest
    {
        private static string _report;
        private static int _fail;

        private static void Check(bool ok, string name)
        {
            _report += (ok ? "[ok]   " : "[FAIL] ") + name + "\r\n";
            if (!ok) _fail++;
        }

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args.Length < 1)
            {
                Console.WriteLine("usage: MainFormStateTest <rom> [core]");
                return;
            }

            string srcRom = args[0];
            string corePath = args.Length > 1 ? args[1] : null;

            string work = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch", "rom-test");
            Directory.CreateDirectory(work);
            string rom = Path.Combine(work, "State Test" + Path.GetExtension(srcRom));
            File.Copy(srcRom, rom, true);
            string sidecar = StateSlotFile.PathForRom(rom);
            if (File.Exists(sidecar)) File.Delete(sidecar);

            try
            {
                MainForm form = new MainForm(rom, corePath, false, null, null, 0, true);
                form.Shown += delegate
                {
                    System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                    t.Interval = 1200;
                    t.Tick += delegate
                    {
                        t.Stop();
                        try
                        {
                            RunChecks(form, rom, sidecar);
                        }
                        catch (Exception ex)
                        {
                            _report += "[error] " + ex + "\r\n";
                            _fail++;
                        }
                        finally
                        {
                            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "mainform-state-report.txt"), _report);
                            Console.Write(_report);
                            Console.WriteLine(_fail == 0 ? "[done] all ok" : "[done] failures: " + _fail);
                            form.Close();
                        }
                    };
                    t.Start();
                };

                Application.Run(form);
            }
            catch (Exception ex)
            {
                Console.WriteLine("[error] " + ex);
            }
        }

        private static void RunChecks(MainForm form, string rom, string sidecar)
        {
            Type t = typeof(MainForm);
            BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;

            // 平台名按实际 ROM 取（GB/GBC/GBA），存档文件里记的就是它
            string platformName = Platforms.Name((RetroPlatform)t.GetField("_platform", flags).GetValue(form));
            _report += "[info] platform=" + platformName + " rom=" + Path.GetFileName(rom) + "\r\n";

            object store = t.GetField("_stateFile", flags).GetValue(form);
            Check(store != null, "state store created on ROM load");
            Check(!File.Exists(sidecar), "no state file written before first save");

            StateSlotFile s = (StateSlotFile)store;
            Check(s.Capacity == 5, "initial capacity 5 (file default)");
            Check(s.FilePath == sidecar, "sidecar path = ROM folder + ROM name");

            MethodInfo save = t.GetMethod("SaveState", flags, null, new Type[] { typeof(int) }, null);
            MethodInfo load = t.GetMethod("LoadState", flags, null, new Type[] { typeof(int) }, null);
            MethodInfo add = t.GetMethod("AddStateSlot", flags, null, Type.EmptyTypes, null);

            MethodInfo cmdKey = t.GetMethod("ProcessCmdKey", flags);
            Message msg = new Message();

            bool handled = (bool)cmdKey.Invoke(form, new object[] { msg, Keys.Control | Keys.F5 });
            Check(handled, "Ctrl+F5 handled");
            Check(s.HasSlot(5), "Ctrl+F5 saved slot 5");
            Check(s.GetThumbnail(5) != null && s.GetThumbnail(5).Length > 0, "slot 5 has snapshot");
            Check(s.GetSlot2(5) != null, "slot 5 records Slot-2 metadata (format v4)");

            handled = (bool)cmdKey.Invoke(form, new object[] { msg, Keys.Shift | Keys.F5 });
            Check(handled, "Shift+F5 handled");
            Check((int)t.GetField("_slot", flags).GetValue(form) == 5, "Shift+F5 loaded slot 5");

            save.Invoke(form, new object[] { 4 });
            handled = (bool)cmdKey.Invoke(form, new object[] { msg, Keys.Shift | Keys.F4 });
            Check(handled, "Shift+F4 handled");
            Check((int)t.GetField("_slot", flags).GetValue(form) == 4, "Shift+F4 loaded slot 4");

            save.Invoke(form, new object[] { 2 });
            Check(File.Exists(sidecar), "state file created by save");

            for (int i = 0; i < 6; i++) add.Invoke(form, null);
            Check(s.Capacity == 11, "capacity grew 5 -> 11 via 新增栏位");
            Check(s.HasSlot(2), "slot 2 remembered after add");

            save.Invoke(form, new object[] { 11 });
            Check(s.HasSlot(11), "slot 11 saved");

            load.Invoke(form, new object[] { 2 });
            int slot = (int)t.GetField("_slot", flags).GetValue(form);
            Check(slot == 2, "load sets current slot to 2");
            Check(form.Text.Contains("槽位 2/11"), "title shows 2/11: " + form.Text);

            StateSlotFile reread = StateSlotFile.Load(sidecar, rom,
                StateSlotFile.HashFile(rom), new FileInfo(rom).Length, "mGBA", platformName);
            Check(reread.Capacity == 11, "capacity 11 persisted to disk");
            Check(reread.HasSlot(2) && reread.HasSlot(11), "slots 2 and 11 persisted to disk");

            Check(reread.GetSlotData(2).Length > 1000, "slot 2 data looks like a savestate");
            Check(reread.GetSlotTime(2) != DateTime.MinValue, "slot 2 has timestamp");

            ToolStripMenuItem miSave = (ToolStripMenuItem)t.GetField("_miSave", flags).GetValue(form);
            ToolStripMenuItem miLoad = (ToolStripMenuItem)t.GetField("_miLoad", flags).GetValue(form);
            ToolStripDropDown saveDrop = (ToolStripDropDown)t.GetField("_saveDrop", flags).GetValue(form);
            ToolStripDropDown loadDrop = (ToolStripDropDown)t.GetField("_loadDrop", flags).GetValue(form);

            miSave.ShowDropDown();
            Application.DoEvents();
            Check(saveDrop.Visible, "save slot dropdown opens");
            Check(saveDrop.Width >= 290 && saveDrop.Height >= 190, "save dropdown laid out: " + saveDrop.Size);
            SaveDropShot(saveDrop, "mainform-save-menu.png");
            saveDrop.Close();
            Application.DoEvents();

            miLoad.ShowDropDown();
            Application.DoEvents();
            Check(loadDrop.Visible, "load slot dropdown opens");
            Check(loadDrop.Width >= 290 && loadDrop.Height >= 190, "load dropdown laid out: " + loadDrop.Size);
            SaveDropShot(loadDrop, "mainform-load-menu.png");
            loadDrop.Close();
            Application.DoEvents();

            ToolStripMenuItem gameMenu = miSave.OwnerItem as ToolStripMenuItem;
            if (gameMenu != null)
            {
                gameMenu.ShowDropDown();
                Application.DoEvents();
                SaveDropShot(gameMenu.DropDown, "mainform-game-menu.png");
                gameMenu.DropDown.Close();
                Application.DoEvents();
            }

            s.SetNote(2, "第一个 Boss 前");
            s.SetNote(11, "通关前");
            s.Save();

            using (StateManagerForm mgr = new StateManagerForm(s, "Castle Test",
                delegate(int sl) { load.Invoke(form, new object[] { sl }); },
                delegate(int sl) { save.Invoke(form, new object[] { sl }); },
                delegate { return (bool)typeof(MainForm).GetMethod("UndoLastState", flags).Invoke(form, null); }))
            {
                mgr.Show();
                Application.DoEvents();

                DataGridView grid = (DataGridView)typeof(StateManagerForm).GetField("_grid", flags).GetValue(mgr);
                Check(grid.Rows.Count == 4, "manager hides empty slots (4 saved)");

                DataGridViewRow row2 = null;
                for (int i = 0; i < grid.Rows.Count; i++)
                {
                    if ((int)grid.Rows[i].Tag == 2) row2 = grid.Rows[i];
                }
                Check(row2 != null, "manager lists slot 2");
                grid.Focus();
                grid.CurrentCell = row2.Cells[1];
                Application.DoEvents();
                Check((int)typeof(StateManagerForm).GetField("_current", flags).GetValue(mgr) == 2,
                    "manager selection follows grid row");

                TextBox note = (TextBox)typeof(StateManagerForm).GetField("_note", flags).GetValue(mgr);
                Check(note.Text == "第一个 Boss 前", "manager shows stored note");

                note.Text = "第一个 Boss 前（改）";
                MethodInfo commit = typeof(StateManagerForm).GetMethod("CommitNote", flags);
                commit.Invoke(mgr, null);

                Check(s.GetNote(2) == "第一个 Boss 前（改）", "manager note updated in memory");
                StateSlotFile afterNote = StateSlotFile.Load(sidecar, rom,
                    StateSlotFile.HashFile(rom), new FileInfo(rom).Length, "mGBA", platformName);
                Check(afterNote.GetNote(2) == "第一个 Boss 前（改）", "manager note persisted to disk");

                MethodInfo copySlot = typeof(StateManagerForm).GetMethod("CopySlot", flags);
                copySlot.Invoke(mgr, new object[] { 2, 7 });

                Check(s.HasSlot(7), "copy created slot 7");
                Check(s.GetSlotData(7).Length == s.GetSlotData(2).Length, "copy state data size matches");
                Check(s.GetThumbnail(7) != null, "copy carries snapshot");
                string copiedNote = s.GetNote(7);
                Check(copiedNote.StartsWith("第一个 Boss 前（改）"), "copy keeps source note: " + copiedNote);
                Check(copiedNote.Contains("复制于槽位 2"), "copy note records source slot");
                Check(copiedNote.Length <= 300, "copy note within limit");

                Check(grid.Rows.Count == 5, "manager lists copied slot too");

                MethodInfo headerClick = typeof(StateManagerForm).GetMethod("OnColumnHeaderClick", flags);
                DataGridViewCellMouseEventArgs headerArgs = new DataGridViewCellMouseEventArgs(
                    1, -1, 0, 0, new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0));
                headerClick.Invoke(mgr, new object[] { grid, headerArgs });
                Check((int)grid.Rows[0].Tag == 11, "slot header sorts descending");
                headerClick.Invoke(mgr, new object[] { grid, headerArgs });
                Check((int)grid.Rows[0].Tag == 2, "slot header sorts ascending");

                SaveFormShot(mgr, "mainform-state-manager.png");
                _report += "[info] dpi=" + Dpi.Factor + " mgr_client=" + mgr.ClientSize +
                    " grid=" + grid.Size + " col0=" + grid.Columns[0].Width +
                    " rowh=" + grid.RowTemplate.Height + "\r\n";

                DataGridViewCellMouseEventArgs noteHeader = new DataGridViewCellMouseEventArgs(
                    3, -1, 0, 0, new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0));
                headerClick.Invoke(mgr, new object[] { grid, noteHeader });
                Check((int)grid.Rows[0].Tag == 2, "note header puts noted slots first");
                headerClick.Invoke(mgr, new object[] { grid, noteHeader });
                Check((int)grid.Rows[0].Tag == 4, "note header puts un-noted slots first");

                mgr.Close();
            }

            byte[] oldSlot5 = s.GetSlotData(5);
            save.Invoke(form, new object[] { 5 });
            Check(form.Text.Contains("已存入 5 号槽位"), "save title shows slot info");
            Check(s.HasUndoState, "save captured hidden undo state");

            MethodInfo undo = t.GetMethod("UndoLastState", flags);
            bool undone = (bool)undo.Invoke(form, null);
            Check(undone, "undo save returned true");
            Check(SameBytes(s.GetSlotData(5), oldSlot5), "undo save restored old slot content");
            Check(!s.HasUndoState, "undo record consumed after save undo");
            Check(form.Text.Contains("已撤销上一次存档"), "undo save title info");

            save.Invoke(form, new object[] { 6 });
            load.Invoke(form, new object[] { 5 });
            Check(form.Text.Contains("已读取 5 号槽位"), "load title shows slot info");
            Check(s.HasUndoState, "load captured hidden undo state");

            undone = (bool)undo.Invoke(form, null);
            Check(undone, "undo load returned true");
            Check(!s.HasUndoState, "undo record consumed after load undo");
            Check(form.Text.Contains("已撤销上一次读档"), "undo load title info");

            handled = (bool)cmdKey.Invoke(form, new object[] { msg, Keys.Control | Keys.F12 });
            Check(handled && s.Capacity == 12 && s.HasSlot(12), "Ctrl+F12 auto-grows to slot 12");

            // 音量：菜单/快捷键、核心音量、窗口失焦 20%、设置文件读写。
            // 先把失焦模式设成“无改变”，避免测试期间菜单/对话框抢焦点把音量乘 0.2。
            t.GetField("_inactiveMode", flags).SetValue(form, InactiveMode.None);
            t.GetField("_inactiveVolumeDropped", flags).SetValue(form, false);

            MethodInfo adjust = t.GetMethod("AdjustVolume", flags);
            object core = t.GetField("_core", flags).GetValue(form);
            PropertyInfo coreVolume = core.GetType().GetProperty("AudioVolume");

            adjust.Invoke(form, new object[] { -1000 });
            Check((int)t.GetField("_volume", flags).GetValue(form) == 0, "volume clamps at 0");
            Check(form.Text.Contains("音量 0%"), "volume title info shows 0%: " + form.Text);

            adjust.Invoke(form, new object[] { 30 });
            Check((int)t.GetField("_volume", flags).GetValue(form) == 30, "volume set to 30");
            Check(Math.Abs((float)coreVolume.GetValue(core, null) - 0.3f) < 0.001f,
                "volume applied to core");

            handled = (bool)cmdKey.Invoke(form, new object[] { msg, Keys.Control | Keys.Up });
            Check(handled, "Ctrl+Up handled");
            Check((int)t.GetField("_volume", flags).GetValue(form) == 40, "Ctrl+Up adds 10%");

            handled = (bool)cmdKey.Invoke(form, new object[] { msg, Keys.Control | Keys.Down });
            Check(handled, "Ctrl+Down handled");
            Check((int)t.GetField("_volume", flags).GetValue(form) == 30, "Ctrl+Down subtracts 10%");

            t.GetField("_inactiveMode", flags).SetValue(form, InactiveMode.Volume20);
            t.GetMethod("OnDeactivate", flags).Invoke(form, new object[] { EventArgs.Empty });
            float dropped = (float)coreVolume.GetValue(core, null);
            Check(Math.Abs(dropped - 0.06f) < 0.001f, "inactive drops to 20% of master: " + dropped);

            t.GetMethod("OnActivated", flags).Invoke(form, new object[] { EventArgs.Empty });
            float restored = (float)coreVolume.GetValue(core, null);
            Check(Math.Abs(restored - 0.3f) < 0.001f, "activate restores master volume: " + restored);

            // 输出设备：ROM 载入时应已打开；切设备/设备不存在时应能重开或回退。
            Check((bool)core.GetType().GetProperty("AudioOpen").GetValue(core, null),
                "audio opened after ROM load");

            AudioDeviceInfo[] devices = AudioPlayer.GetDevices();
            string picked = devices.Length > 0 ? devices[devices.Length - 1].Name : "";
            t.GetField("_audioDevice", flags).SetValue(form, picked);
            t.GetMethod("ApplyAudioSettings", flags).Invoke(form, new object[] { true });
            Check((bool)core.GetType().GetProperty("AudioOpen").GetValue(core, null),
                "audio still open after switching to: " + picked);
            string outputName = (string)core.GetType().GetProperty("AudioOutputName").GetValue(core, null);
            Check(!string.IsNullOrEmpty(outputName), "audio output name reported: " + outputName);
            Check(Math.Abs((float)coreVolume.GetValue(core, null) - 0.3f) < 0.001f,
                "volume survives audio reopen");

            t.GetField("_audioDevice", flags).SetValue(form, "No Such Device 123");
            t.GetMethod("ApplyAudioSettings", flags).Invoke(form, new object[] { true });
            Check((bool)core.GetType().GetProperty("AudioOpen").GetValue(core, null),
                "audio falls back to default for missing device");

            // 变速 / 逐帧 / 倒带。
            MethodInfo setSpeed = t.GetMethod("SetSpeed", flags);
            KeyBindingConfig keys = (KeyBindingConfig)t.GetField("_keys", flags).GetValue(form);
            Check(keys.Get(Actions.FrameStep) == Keys.F4, "default frame step key");
            Check(keys.Get(Actions.Rewind) == Keys.Back, "default rewind key");
            Check(keys.Get(Actions.RewindStep) == (Keys.Shift | Keys.Back), "default step back key");

            setSpeed.Invoke(form, new object[] { 0.5f });
            Check(Math.Abs((float)t.GetField("_speed", flags).GetValue(form) - 0.5f) < 0.001f,
                "speed set to 50%");
            Check(form.Text.Contains("[50%]"), "title shows 50%: " + form.Text);

            setSpeed.Invoke(form, new object[] { 0f });
            Check((bool)t.GetField("_frameMode", flags).GetValue(form), "frame mode enabled");
            Check((bool)t.GetField("_paused", flags).GetValue(form), "frame mode pauses");
            Check(form.Text.Contains("[逐帧]"), "title shows frame mode: " + form.Text);
            SaveFormShot(form, "mainform-frame-mode.png");

            long frameStart = (long)t.GetField("_frameIndex", flags).GetValue(form);
            KeyBindingConfig dbgKeys = (KeyBindingConfig)t.GetField("_keys", flags).GetValue(form);
            _report += "[info] startkey=" + dbgKeys.Get(Actions.Start) +
                " enter_id=" + dbgKeys.LibretroIdFor(Keys.Enter) +
                " hasgame=" + t.GetProperty("HasGame", flags).GetValue(form, null) + "\r\n";
            MethodInfo onKeyDown = t.GetMethod("OnKeyDown", flags);
            _report += "[info] onkeydown_decl=" + onKeyDown.DeclaringType.Name + "\r\n";
            Keys startKey = dbgKeys.Get(Actions.Start);
            onKeyDown.Invoke(form, new object[] { new KeyEventArgs(startKey) });
            bool[] liveButtons = (bool[])t.GetField("_liveButtons", flags).GetValue(form);
            Check(liveButtons[3], "frame mode accepts game input (Start down)");
            SaveFormShot(form, "mainform-frame-input.png");

            handled = (bool)cmdKey.Invoke(form, new object[] { msg, Keys.F4 });
            Check(handled, "F4 frame step handled");
            Check((long)t.GetField("_frameIndex", flags).GetValue(form) == frameStart + 1,
                "frame step advances exactly one frame");
            MethodInfo getButton = core.GetType().GetMethod("GetButton");
            Check((bool)getButton.Invoke(core, new object[] { 3 }), "Start reaches the core");
            t.GetMethod("OnKeyUp", flags).Invoke(form, new object[] { new KeyEventArgs(startKey) });

            // 逐帧模式下“点一下再松开”也要作用于下一帧。
            onKeyDown.Invoke(form, new object[] { new KeyEventArgs(startKey) });
            t.GetMethod("OnKeyUp", flags).Invoke(form, new object[] { new KeyEventArgs(startKey) });
            cmdKey.Invoke(form, new object[] { msg, Keys.F4 });
            Check((bool)getButton.Invoke(core, new object[] { 3 }), "tapped input applies to next frame");
            cmdKey.Invoke(form, new object[] { msg, Keys.F4 });
            Check(!(bool)getButton.Invoke(core, new object[] { 3 }), "tapped input is only one frame");

            // 组合键顺序 + 重复键截断：→ A B，再按 A → A B；再按 B → B。
            Keys rightKey = dbgKeys.Get(Actions.Right);
            Keys aKey = dbgKeys.Get(Actions.A);
            Keys bKey = dbgKeys.Get(Actions.B);
            onKeyDown.Invoke(form, new object[] { new KeyEventArgs(rightKey) });
            onKeyDown.Invoke(form, new object[] { new KeyEventArgs(aKey) });
            onKeyDown.Invoke(form, new object[] { new KeyEventArgs(bKey) });
            IList combo = (IList)t.GetField("_frameCombo", flags).GetValue(form);
            string comboText = "";
            for (int i = 0; i < combo.Count; i++) comboText += ((int)combo[i]).ToString() + " ";
            Check(combo.Count == 3 && (int)combo[0] == 7 && (int)combo[1] == 8 && (int)combo[2] == 0,
                "combo keeps press order: " + comboText);

            t.GetMethod("OnKeyUp", flags).Invoke(form, new object[] { new KeyEventArgs(aKey) });
            onKeyDown.Invoke(form, new object[] { new KeyEventArgs(aKey) });
            comboText = "";
            for (int i = 0; i < combo.Count; i++) comboText += ((int)combo[i]).ToString() + " ";
            Check(combo.Count == 1 && (int)combo[0] == 8,
                "duplicate key replaces combo with new key: " + comboText);
            SaveFormShot(form, "mainform-frame-combo.png");

            t.GetMethod("OnKeyUp", flags).Invoke(form, new object[] { new KeyEventArgs(bKey) });
            onKeyDown.Invoke(form, new object[] { new KeyEventArgs(bKey) });
            Check(combo.Count == 2 && (int)combo[0] == 8 && (int)combo[1] == 0,
                "keys after duplicate append again");

            t.GetMethod("OnKeyUp", flags).Invoke(form, new object[] { new KeyEventArgs(aKey) });
            onKeyDown.Invoke(form, new object[] { new KeyEventArgs(aKey) });
            Check(combo.Count == 1 && (int)combo[0] == 8, "duplicate A leaves only A");

            t.GetMethod("OnKeyUp", flags).Invoke(form, new object[] { new KeyEventArgs(rightKey) });
            t.GetMethod("OnKeyUp", flags).Invoke(form, new object[] { new KeyEventArgs(aKey) });
            t.GetMethod("OnKeyUp", flags).Invoke(form, new object[] { new KeyEventArgs(bKey) });
            setSpeed.Invoke(form, new object[] { 0f });

            Bitmap firstFrame = CloneFrame(core);
            long firstHash = HashBitmap(firstFrame);
            long afterTap = (long)t.GetField("_frameIndex", flags).GetValue(form);

            for (int i = 0; i < 20; i++)
            {
                cmdKey.Invoke(form, new object[] { msg, Keys.F4 });
            }
            Check((long)t.GetField("_frameIndex", flags).GetValue(form) == afterTap + 20,
                "20 more frame steps");

            for (int i = 0; i < 20; i++)
            {
                cmdKey.Invoke(form, new object[] { msg, Keys.Shift | Keys.Back });
            }
            Check((long)t.GetField("_frameIndex", flags).GetValue(form) == afterTap,
                "20 frame rewinds return to the same frame");

            Bitmap rewoundFrame = CloneFrame(core);
            Check(HashBitmap(rewoundFrame) == firstHash, "rewound frame matches original pixels");
            if (firstFrame != null) firstFrame.Dispose();
            if (rewoundFrame != null) rewoundFrame.Dispose();

            long holdStart = (long)t.GetField("_frameIndex", flags).GetValue(form);
            t.GetMethod("StartRewind", flags).Invoke(form, null);
            for (int i = 0; i < 5; i++)
            {
                System.Threading.Thread.Sleep(25);
                t.GetMethod("RewindTick", flags).Invoke(form, null);
            }
            t.GetMethod("StopRewind", flags).Invoke(form, null);
            Check((long)t.GetField("_frameIndex", flags).GetValue(form) < holdStart,
                "holding rewind moves backwards");

            IList snapshots = (IList)t.GetField("_snapshots", flags).GetValue(form);
            int snapshotBytes = 0;
            for (int i = 0; i < snapshots.Count; i++)
            {
                object snapshot = snapshots[i];
                byte[] packed = (byte[])snapshot.GetType().GetField("Data").GetValue(snapshot);
                snapshotBytes += packed.Length;
            }
            _report += "[info] snapshots=" + snapshots.Count + " packed_bytes=" + snapshotBytes + "\r\n";
            Check(snapshots.Count > 0 && snapshotBytes > 0, "rewind checkpoints stored");

            t.GetField("_speedMuteAudio", flags).SetValue(form, false);
            setSpeed.Invoke(form, new object[] { 0.5f });
            Check(Math.Abs((float)core.GetType().GetProperty("AudioSpeed").GetValue(core, null) - 0.5f) < 0.001f,
                "speed can follow audio pitch");
            t.GetField("_speedMuteAudio", flags).SetValue(form, true);
            setSpeed.Invoke(form, new object[] { 1f });
            Check(Math.Abs((float)core.GetType().GetProperty("AudioSpeed").GetValue(core, null) - 1.0f) < 0.001f,
                "mute mode keeps audio at normal speed");

            long slowStart = (long)t.GetField("_frameIndex", flags).GetValue(form);
            setSpeed.Invoke(form, new object[] { 0.1f });
            System.Threading.Thread.Sleep(700);
            long slowEnd = (long)t.GetField("_frameIndex", flags).GetValue(form);
            Check(slowEnd - slowStart >= 2 && slowEnd - slowStart <= 10,
                "10% speed paces frames: " + (slowEnd - slowStart));
            setSpeed.Invoke(form, new object[] { 1f });

            // 检查点压缩率 / 容量抽样（600 帧 = 50 个检查点）。
            setSpeed.Invoke(form, new object[] { 0f });
            MethodInfo runOne = t.GetMethod("RunOneFrame", flags);
            for (int i = 0; i < 600; i++)
            {
                runOne.Invoke(form, null);
            }
            IList stressSnaps = (IList)t.GetField("_snapshots", flags).GetValue(form);
            int stressBytes = 0;
            for (int i = 0; i < stressSnaps.Count; i++)
            {
                object snapshot = stressSnaps[i];
                byte[] packed = (byte[])snapshot.GetType().GetField("Data").GetValue(snapshot);
                stressBytes += packed.Length;
            }
            _report += "[info] stress_snapshots=" + stressSnaps.Count +
                " stress_bytes=" + stressBytes + "\r\n";
            Check(stressSnaps.Count >= 40, "600 frames produce checkpoints");

            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "_scratch");
            Directory.CreateDirectory(dir);
            string alt = Path.Combine(dir, "settings-alt.txt");
            File.WriteAllText(alt,
                "scale=Stretch\ninactive=None\nvolume=42\naudiodevice=虚拟声卡 1\nspeedaudio=pitch\nlastRomDir=D:\\roms\n",
                Encoding.UTF8);

            t.GetMethod("LoadSettings", flags).Invoke(form, new object[] { alt });
            Check((int)t.GetField("_volume", flags).GetValue(form) == 42, "settings volume load");
            Check((string)t.GetField("_audioDevice", flags).GetValue(form) == "虚拟声卡 1",
                "settings audio device load");
            Check((ScaleMode)t.GetField("_scaleMode", flags).GetValue(form) == ScaleMode.Stretch,
                "settings scale load still works");
            Check(!(bool)t.GetField("_speedMuteAudio", flags).GetValue(form),
                "settings speed audio load");

            string saved = Path.Combine(dir, "settings-saved.txt");
            t.GetMethod("SaveSettings", flags).Invoke(form, new object[] { saved });
            string settingsText = File.ReadAllText(saved, Encoding.UTF8);
            Check(settingsText.Contains("volume=42"), "settings save writes volume");
            Check(settingsText.Contains("audiodevice=虚拟声卡 1"), "settings save writes audio device");
            Check(settingsText.Contains("speedaudio=pitch"), "settings save writes speed audio");

            ToolStripMenuItem volUp = (ToolStripMenuItem)t.GetField("_miVolumeUp", flags).GetValue(form);
            ToolStripMenuItem volDown = (ToolStripMenuItem)t.GetField("_miVolumeDown", flags).GetValue(form);
            Check(volUp != null && volUp.ShortcutKeyDisplayString == "Ctrl+↑",
                "volume up menu item");
            Check(volDown != null && volDown.ShortcutKeyDisplayString == "Ctrl+↓",
                "volume down menu item");

            ToolStripMenuItem sysItem = (ToolStripMenuItem)t.GetField("_miSystemSettings", flags).GetValue(form);
            ToolStripMenuItem keyItem = (ToolStripMenuItem)t.GetField("_miKeySettings", flags).GetValue(form);
            Check(sysItem != null && sysItem.ShortcutKeyDisplayString == "F1",
                "system settings menu item (F1)");
            Check(keyItem != null && keyItem.Text.IndexOf("按键设置") >= 0,
                "key settings menu item");

            ToolStripMenuItem settingsMenu = volUp == null ? null : volUp.OwnerItem as ToolStripMenuItem;
            if (settingsMenu != null)
            {
                settingsMenu.ShowDropDown();
                Application.DoEvents();
                SaveDropShot(settingsMenu.DropDown, "mainform-settings-menu.png");
                settingsMenu.DropDown.Close();
                Application.DoEvents();
            }
        }

        private static Bitmap CloneFrame(object core)
        {
            PropertyInfo p = core.GetType().GetProperty("FrameBitmap");
            Bitmap bmp = p == null ? null : (Bitmap)p.GetValue(core, null);
            if (bmp == null) return null;

            Bitmap copy = new Bitmap(bmp.Width, bmp.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(copy))
            {
                g.DrawImage(bmp, 0, 0, bmp.Width, bmp.Height);
            }
            return copy;
        }

        private static long HashBitmap(Bitmap bmp)
        {
            if (bmp == null) return 0;

            long hash = 1469598103934665603L;
            Rectangle rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
            BitmapData data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < bmp.Height; y++)
                {
                    int row = data.Stride * y;
                    for (int x = 0; x < bmp.Width * 4; x++)
                    {
                        hash ^= System.Runtime.InteropServices.Marshal.ReadByte(data.Scan0, row + x);
                        hash *= 1099511628211L;
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }
            return hash;
        }

        private static bool SameBytes(byte[] a, byte[] b)
        {
            if (a == null || b == null) return a == b;
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        private static void SaveFormShot(Form form, string file)
        {
            try
            {
                using (Bitmap bmp = new Bitmap(form.ClientSize.Width, form.ClientSize.Height))
                {
                    form.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                    bmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, file),
                        System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            catch (Exception ex)
            {
                _report += "[warn] manager screenshot failed: " + ex.Message + "\r\n";
            }
        }

        private static void SaveDropShot(ToolStripDropDown drop, string file)
        {
            try
            {
                using (Bitmap bmp = new Bitmap(drop.Width, drop.Height))
                {
                    drop.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                    bmp.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, file),
                        System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            catch (Exception ex)
            {
                _report += "[warn] screenshot failed: " + ex.Message + "\r\n";
            }
        }
    }
}
