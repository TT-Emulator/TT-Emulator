using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 记忆卡管理器：识别卡类型、查看 PS1 存档、导出/导入单个 .mcs、整卡备份/恢复。
    /// 容量按 PS1 的 15 个 8 KB 块计算；同名存档拒绝覆盖。
    /// </summary>
    internal sealed class MemoryCardManagerForm : Form
    {
        private readonly ComboBox _cards = new ComboBox();
        private readonly Label _info = new Label();
        private readonly ListBox _saves = new ListBox();
        private readonly Button _exportSave = new Button();
        private readonly Button _importSave = new Button();
        private string _path;
        private byte[] _data;
        private List<Ps1Save> _list = new List<Ps1Save>();
        private List<SaturnSave> _satList = new List<SaturnSave>();

        public MemoryCardManagerForm(string initialCard)
        {
            Text = "记忆卡管理器";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(720, 480);
            Font = new Font("Microsoft YaHei UI", 9f);

            Label l1 = new Label { Text = "记忆卡：", Bounds = new Rectangle(14, 16, 60, 22) };
            Controls.Add(l1);
            _cards.SetBounds(76, 14, 480, 24);
            _cards.DropDownStyle = ComboBoxStyle.DropDown;
            Controls.Add(_cards);
            Button browse = new Button { Text = "浏览…", Bounds = new Rectangle(562, 13, 70, 26) };
            browse.Click += delegate { Browse(); };
            Controls.Add(browse);
            Button refresh = new Button { Text = "刷新", Bounds = new Rectangle(638, 13, 68, 26) };
            refresh.Click += delegate { LoadCard(_cards.Text); };
            Controls.Add(refresh);

            _info.SetBounds(14, 46, 692, 40);
            _info.ForeColor = Color.FromArgb(60, 66, 76);
            Controls.Add(_info);

            _saves.SetBounds(14, 92, 520, 300);
            _saves.Font = new Font("Consolas", 9f);
            Controls.Add(_saves);

            _exportSave.Text = "导出所选存档…";
            _exportSave.SetBounds(548, 92, 160, 28);
            _exportSave.Click += delegate { ExportSave(); };
            Controls.Add(_exportSave);

            _importSave.Text = "导入存档到卡…";
            _importSave.SetBounds(548, 126, 160, 28);
            _importSave.Click += delegate { ImportSave(); };
            Controls.Add(_importSave);

            Button backup = new Button { Text = "整卡备份…", Bounds = new Rectangle(548, 176, 160, 28) };
            backup.Click += delegate { BackupCard(); };
            Controls.Add(backup);
            Button restore = new Button { Text = "整卡恢复…", Bounds = new Rectangle(548, 210, 160, 28) };
            restore.Click += delegate { RestoreCard(); };
            Controls.Add(restore);
            Button newCard = new Button { Text = "新建空卡", Bounds = new Rectangle(548, 244, 160, 28) };
            newCard.Click += delegate { NewCard(); };
            Controls.Add(newCard);

            Button close = new Button { Text = "关闭", Bounds = new Rectangle(620, 436, 80, 28), DialogResult = DialogResult.OK };
            Controls.Add(close);
            AcceptButton = close;

            LoadCards();
            if (!string.IsNullOrEmpty(initialCard))
            {
                _cards.Text = initialCard;
            }
            else if (_cards.Items.Count > 0)
            {
                _cards.SelectedIndex = 0;
            }
            LoadCard(_cards.Text);
        }

        private static string PsDir { get { return StorageLayout.PlatformSaveRoot(RetroPlatform.PS); } }

        private void LoadCards()
        {
            _cards.Items.Clear();
            try
            {
                AddCards(PsDir, "*.mcd", "*.mcr");
                AddCards(StorageLayout.PlatformSaveRoot(RetroPlatform.SS), "memorycard*.sav", "*.bcr");
                AddCards(StorageLayout.PlatformSaveRoot(RetroPlatform.PceCd), "memorycard*.sav");
                AddCards(Path.Combine(StorageLayout.SavesRoot, "SONY_PLAYSTATION_2"), "memorycard*.mcd");
                AddCards(StorageLayout.PlatformSaveRoot(RetroPlatform.Dreamcast), "*.vmu");
            }
            catch { }
        }

        private void AddCards(string dir, params string[] patterns)
        {
            if (!Directory.Exists(dir)) return;
            foreach (string pat in patterns)
            {
                foreach (string f in Directory.GetFiles(dir, pat))
                {
                    if (!_cards.Items.Contains(f)) _cards.Items.Add(f);
                }
            }
        }
        private void Browse()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择记忆卡";
                dlg.Filter = "记忆卡|*.mcd;*.mcr;*.sav;*.vmu|所有文件|*.*";
                if (dlg.ShowDialog(this) == DialogResult.OK) LoadCard(dlg.FileName);
            }
        }

        private void LoadCard(string path)
        {
            _path = path == null ? "" : path.Trim();
            _data = null;
            _list = new List<Ps1Save>();
            _satList = new List<SaturnSave>();
            _saves.Items.Clear();
            _exportSave.Enabled = false;
            _importSave.Enabled = false;
            if (!File.Exists(_path))
            {
                _info.Text = "文件不存在。";
                return;
            }
            try
            {
                _data = File.ReadAllBytes(_path);
            }
            catch (Exception ex)
            {
                _info.Text = "读取失败：" + ex.Message;
                return;
            }
            if (SaturnCard.IsSaturn(_data))
            {
                _satList = SaturnCard.ListSaves(_data);
                foreach (SaturnSave s in _satList) _saves.Items.Add(s);
                var geo = SaturnCard.Geometry(_data);
                _info.Text = string.Format("Saturn 后备内存（{0} B，{1} B/块）：{2} 个存档，空闲 {3} 块。",
                    _data.Length, geo.Block, _satList.Count, geo.Free(_data, _satList));
                _exportSave.Enabled = _satList.Count > 0;
                _importSave.Enabled = true;
                _cards.Text = _path;
                return;
            }
            string type = DetectType(_data);
            if (type == "DC VMU")
            {
                /* Dreamcast VMU：根块 0x1FE00 以 0x55 开头；文件/块信息交给随附的 dcvmu-tool。 */
                string info = DcVmuTool.Info(_path);
                foreach (string line in info.Replace("\r", "").Split('\n'))
                {
                    string s = line.Trim();
                    if (s.Length > 0 && !s.StartsWith("DCVMU-TOOL") && !s.StartsWith("Dreamcast VMU Information"))
                    {
                        _saves.Items.Add(s);
                    }
                }
                string free = "?";
                foreach (string line in info.Replace("\r", "").Split('\n'))
                {
                    if (line.Contains("Blocks")) free = line.Trim();
                }
                _info.Text = "Dreamcast VMU（128 KB）—— " + free + "\r\n整卡备份/恢复可用；游戏内存档后点“刷新”查看文件列表。";
                _exportSave.Enabled = false;
                _importSave.Enabled = false;
                _cards.Text = _path;
                return;
            }
            if (type == "PS1")
            {
                _list = Ps1Card.ListSaves(_data);
                foreach (Ps1Save s in _list) _saves.Items.Add(s);
                _info.Text = string.Format("PS1 记忆卡（128 KB）：{0} 个存档，空闲 {1}/15 块。",
                    _list.Count, Ps1Card.FreeBlocks(_data));
                _exportSave.Enabled = _list.Count > 0;
                _importSave.Enabled = true;
            }
            else
            {
                _info.Text = type + "（" + _data.Length + " B）：按游戏导出/导入暂不支持，只能整卡备份/恢复。";
            }
            _cards.Text = _path;
        }

        private static string DetectType(byte[] data)
        {
            int size = data.Length;
            if (size == DcVmuTool.CardSize)
            {
                /* PS1 卡头是 "MC"；VMU 的根块（0x1FE00）以 0x55 开头。 */
                bool ps1 = data.Length >= 2 && data[0] == (byte)'M' && data[1] == (byte)'C';
                if (!ps1 && data[0x1FE00] == 0x55) return "DC VMU";
                if (ps1) return "PS1";
            }
            if (size == 32 * 1024) return "SEGA SATURN（后备内存）";
            if (size == 2 * 1024) return "NEC PC ENGINE CD（备份内存）";
            if (size == 8 * 1024 * 1024) return "PS2（8 MB）";
            return "未知记忆卡";
        }

        private Ps1Save SelectedSave()
        {
            int i = _saves.SelectedIndex;
            return (i >= 0 && i < _list.Count) ? _list[i] : null;
        }

        private SaturnSave SelectedSaturn()
        {
            int i = _saves.SelectedIndex;
            return (i >= 0 && i < _satList.Count) ? _satList[i] : null;
        }
        private void ExportSave()
        {
            SaturnSave sat = SelectedSaturn();
            if (sat != null)
            {
                using (SaveFileDialog dlg = new SaveFileDialog())
                {
                    dlg.Title = "导出 Saturn 存档";
                    dlg.Filter = "Saturn 单存档 (*.BUP)|*.BUP";
                    dlg.FileName = SafeName(sat.Name) + ".BUP";
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    File.WriteAllBytes(dlg.FileName, SaturnCard.ExportBup(_data, sat));
                    MessageBox.Show(this, "已导出：" + dlg.FileName, "记忆卡");
                }
                return;
            }
            Ps1Save s = SelectedSave();
            if (s == null) { MessageBox.Show(this, "先在列表里选一个存档。", "记忆卡"); return; }
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "导出 PS1 存档";
                dlg.Filter = "PS1 单存档 (*.mcs)|*.mcs";
                dlg.FileName = SafeName(s.Name) + ".mcs";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                File.WriteAllBytes(dlg.FileName, Ps1Card.ExportMcs(_data, s));
                MessageBox.Show(this, "已导出：" + dlg.FileName, "记忆卡");
            }
        }

        private void ImportSave()
        {
            if (_data != null && SaturnCard.IsSaturn(_data))
            {
                using (OpenFileDialog dlg = new OpenFileDialog())
                {
                    dlg.Title = "导入 Saturn 存档到卡";
                    dlg.Filter = "Saturn 单存档 (*.BUP)|*.BUP|所有文件|*.*";
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    byte[] result; string msg;
                    if (!SaturnCard.ImportBup(_data, File.ReadAllBytes(dlg.FileName), out result, out msg))
                    {
                        MessageBox.Show(this, msg, "导入失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    WriteCard(result);
                    MessageBox.Show(this, msg, "记忆卡");
                    LoadCard(_path);
                }
                return;
            }
            if (_data == null || !Ps1Card.IsPs1Card(_data)) return;
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "导入 PS1 存档到卡";
                dlg.Filter = "PS1 单存档 (*.mcs)|*.mcs|所有文件|*.*";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                byte[] mcs = File.ReadAllBytes(dlg.FileName);
                byte[] result;
                string msg;
                if (!Ps1Card.ImportMcs(_data, mcs, out result, out msg))
                {
                    MessageBox.Show(this, msg, "导入失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                WriteCard(result);
                MessageBox.Show(this, msg, "记忆卡");
                LoadCard(_path);
            }
        }

        private void BackupCard()
        {
            if (_data == null) return;
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "整卡备份";
                dlg.Filter = "记忆卡镜像|*.mcd;*.bin|所有文件|*.*";
                dlg.FileName = Path.GetFileNameWithoutExtension(_path) + "-backup" + Path.GetExtension(_path);
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                File.WriteAllBytes(dlg.FileName, _data);
            }
        }

        private void RestoreCard()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "整卡恢复（覆盖当前卡，先自动备份）";
                dlg.Filter = "记忆卡镜像|*.mcd;*.mcr;*.sav;*.bin|所有文件|*.*";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                byte[] src = File.ReadAllBytes(dlg.FileName);
                if (_data != null && src.Length != _data.Length)
                {
                    MessageBox.Show(this, "大小不一致：当前卡 " + _data.Length + " B，文件 " + src.Length + " B。",
                        "整卡恢复", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                WriteCard(src);
                LoadCard(_path);
            }
        }

        private void NewCard()
        {
            if (_data == null) return;
            if (MessageBox.Show(this, "新建空卡会清空当前卡内容（先自动备份），继续？", "新建空卡",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            if (_data.Length == DcVmuTool.CardSize)
            {
                try
                {
                    if (File.Exists(_path)) File.Copy(_path, _path + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), true);
                }
                catch { }
                if (!DcVmuTool.CreateBlank(_path)) WriteCard(new byte[_data.Length]);
            }
            else
            {
                WriteCard(new byte[_data.Length]);
            }
            LoadCard(_path);
        }

        private void WriteCard(byte[] data)
        {
            if (string.IsNullOrEmpty(_path)) return;
            try
            {
                if (File.Exists(_path))
                {
                    File.Copy(_path, _path + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), true);
                }
                File.WriteAllBytes(_path, data);
                _data = data;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "写卡失败：" + ex.Message, "记忆卡", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static string SafeName(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Trim();
        }
    }
}
