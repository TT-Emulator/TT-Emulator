using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 记忆卡管理器（独立工具，工具菜单打开）：
    ///   - 打开任意记忆卡文件，自动识别 PS1 / Saturn / Dreamcast VMU / PCE / PS2；
    ///   - 列出卡里的存档、块数/大小/时间、缩略图（PS1 图标、DC VMU 图标）；
    ///   - 导出、导入、复制到另一张卡、删除；整卡备份/恢复/新建空卡；
    ///   - 卡正在被某个核心占用（或文件只读）时自动进入只读模式。
    /// 布局按 96 DPI 设计，最后 Dpi.ScaleForm(this) 统一放大（支持 300%）。
    /// </summary>
    internal sealed class MemoryCardManagerForm : Form
    {
        private enum CardKind { Unknown, Ps1, Saturn, DcVmu, Ps2, PceCd }

        private sealed class CardSave
        {
            public string Name;
            public string Detail;
            public int Blocks;
            public long Bytes;
            public string TimeText;
            public object Handle;       // Ps1Save / SaturnSave / DcVmuTool.DcSave
            public Bitmap Icon;
        }



        private readonly ComboBox _cards = new ComboBox();
        private readonly Label _typeInfo = new Label();
        private readonly Label _stateInfo = new Label();
        private readonly ListView _list = new ListView();
        private readonly PictureBox _preview = new PictureBox();
        private readonly Label _saveInfo = new Label();
        private readonly Label _status = new Label();
        private readonly ImageList _thumbs = new ImageList();
        private readonly Button _open = new Button();
        private readonly Button _refresh = new Button();
        private readonly Button _export = new Button();
        private readonly Button _import = new Button();
        private readonly Button _copy = new Button();
        private readonly Button _delete = new Button();
        private readonly Button _backup = new Button();
        private readonly Button _restore = new Button();
        private readonly Button _newCard = new Button();
        private readonly Dictionary<string, Bitmap> _iconCache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

        private string _path;
        private byte[] _data;
        private CardKind _kind;
        private Ps2Card.Card _ps2;
        private readonly List<CardSave> _saves = new List<CardSave>();
        private bool _readOnly;
        private string _readOnlyWhy;

        public MemoryCardManagerForm(string initialCard)
        {
            Text = "记忆卡管理器";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(1000, 690);
            MinimumSize = new Size(860, 620);
            Font = new Font("Microsoft YaHei UI", 9f);

            /* 第一行：卡文件 + 打开/刷新 */
            Label l1 = new Label();
            l1.Text = "记忆卡：";
            l1.SetBounds(14, 17, 70, 22);
            Controls.Add(l1);

            _cards.SetBounds(84, 14, 690, 26);
            _cards.DropDownStyle = ComboBoxStyle.DropDown;
            _cards.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _cards.SelectedIndexChanged += delegate
            {
                if (_cards.SelectedIndex >= 0 && !_loadingKnown) LoadCard(_cards.SelectedItem as string);
            };
            Controls.Add(_cards);

            _open.Text = "打开记忆卡…";
            _open.SetBounds(782, 13, 120, 28);
            _open.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _open.Click += delegate { BrowseCard(); };
            Controls.Add(_open);

            _refresh.Text = "刷新";
            _refresh.SetBounds(910, 13, 80, 28);
            _refresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _refresh.Click += delegate { LoadCard(_cards.Text); };
            Controls.Add(_refresh);



            _typeInfo.SetBounds(14, 48, 972, 24);
            _typeInfo.Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold);
            _typeInfo.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _typeInfo.AutoEllipsis = true;
            Controls.Add(_typeInfo);

            _stateInfo.SetBounds(14, 74, 972, 22);
            _stateInfo.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(_stateInfo);

            /* 存档列表 */
            _list.SetBounds(14, 104, 656, 540);
            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.MultiSelect = false;
            _list.HideSelection = false;
            _list.SmallImageList = _thumbs;
            _thumbs.ImageSize = new Size(32, 32);
            _thumbs.ColorDepth = ColorDepth.Depth32Bit;
            _list.Columns.Add("存档名", 0);
            _list.Columns.Add("类型 / 说明", 0);
            _list.Columns.Add("块数", 0);
            _list.Columns.Add("大小", 0);
            _list.Columns.Add("时间", 0);
            _list.SizeChanged += delegate { LayoutColumns(); };
            _list.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            _list.SelectedIndexChanged += delegate { UpdateSelection(); };
            Controls.Add(_list);

            /* 右侧：缩略图 + 详情 + 操作 */
            _preview.SetBounds(684, 104, 300, 170);
            _preview.BorderStyle = BorderStyle.FixedSingle;
            _preview.SizeMode = PictureBoxSizeMode.Zoom;
            _preview.BackColor = Color.FromArgb(246, 247, 249);
            _preview.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Controls.Add(_preview);

            _saveInfo.SetBounds(684, 276, 300, 58);
            _saveInfo.ForeColor = Color.FromArgb(70, 76, 86);
            _saveInfo.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Controls.Add(_saveInfo);

            _export.Text = "导出存档…";
            _export.SetBounds(684, 340, 300, 34);
            _export.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _export.Click += delegate { ExportSave(); };
            Controls.Add(_export);

            _import.Text = "导入存档到卡…";
            _import.SetBounds(684, 380, 300, 34);
            _import.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _import.Click += delegate { ImportSave(); };
            Controls.Add(_import);

            _copy.Text = "复制到另一张卡…";
            _copy.SetBounds(684, 420, 300, 34);
            _copy.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _copy.Click += delegate { CopySave(); };
            Controls.Add(_copy);

            _delete.Text = "删除存档";
            _delete.SetBounds(684, 460, 300, 34);
            _delete.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _delete.Click += delegate { DeleteSave(); };
            Controls.Add(_delete);

            Label sep = new Label();
            sep.BorderStyle = BorderStyle.Fixed3D;
            sep.SetBounds(684, 498, 300, 2);
            sep.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Controls.Add(sep);

            _backup.Text = "整卡备份…";
            _backup.SetBounds(684, 506, 300, 34);
            _backup.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _backup.Click += delegate { BackupCard(); };
            Controls.Add(_backup);

            _restore.Text = "整卡恢复…";
            _restore.SetBounds(684, 546, 300, 34);
            _restore.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _restore.Click += delegate { RestoreCard(); };
            Controls.Add(_restore);

            _newCard.Text = "新建空卡…";
            _newCard.SetBounds(684, 586, 300, 34);
            _newCard.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _newCard.Click += delegate { NewCard(); };
            Controls.Add(_newCard);

            _status.SetBounds(14, 652, 660, 24);
            _status.ForeColor = Color.FromArgb(70, 76, 86);
            _status.AutoEllipsis = true;
            _status.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(_status);

            Button close = new Button();
            close.Text = "关闭";
            close.SetBounds(890, 648, 96, 32);
            close.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            close.DialogResult = DialogResult.OK;
            Controls.Add(close);
            AcceptButton = close;
            CancelButton = close;

            Dpi.ScaleForm(this);
            LayoutColumns();

            LoadKnownCards();
            if (!string.IsNullOrEmpty(initialCard))
            {
                SelectKnownOrLoad(initialCard);
            }
            else if (_cards.Items.Count > 0)
            {
                _cards.SelectedIndex = 0;
            }
            UpdateButtons();
        }

        /// <summary>列表列宽按当前客户区宽度按比例分配（DPI 缩放/拉窗口都不会挤压或出横向滚动条）。</summary>
        private void LayoutColumns()
        {
            if (_list.Columns.Count != 5) return;
            int w = _list.ClientSize.Width;
            if (w <= 0) return;
            int[] pct = new int[] { 33, 18, 9, 11, 27 };
            for (int i = 0; i < 5; i++)
            {
                _list.Columns[i].Width = Math.Max(Dpi.S(30), w * pct[i] / 100);
            }
        }

        /* ------------------------------------------------------------------ 载入 */

        private static string PsDir { get { return StorageLayout.PlatformSaveRoot(RetroPlatform.PS); } }
        private static string SsDir { get { return StorageLayout.PlatformSaveRoot(RetroPlatform.SS); } }
        private static string DcDir { get { return StorageLayout.PlatformSaveRoot(RetroPlatform.Dreamcast); } }
        private static string PceDir { get { return StorageLayout.PlatformSaveRoot(RetroPlatform.PceCd); } }
        private static string Ps2Dir { get { return Path.Combine(StorageLayout.SavesRoot, "SONY_PLAYSTATION_2"); } }

        private bool _loadingKnown;

        private void LoadKnownCards()
        {
            _loadingKnown = true;
            string selected = _cards.Text;
            _cards.Items.Clear();
            AddCards(PsDir, "*.mcd", "*.mcr");
            AddCards(SsDir, "*.sav", "*.bcr");
            AddCards(DcDir, "*.vmu");
            AddCards(PceDir, "memorycard*.sav");
            AddCards(Ps2Dir, "memorycard*.mcd");
            _loadingKnown = false;
            if (!string.IsNullOrEmpty(selected)) _cards.Text = selected;
        }

        private void AddCards(string dir, params string[] patterns)
        {
            try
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
            catch { }
        }

        private void SelectKnownOrLoad(string path)
        {
            for (int i = 0; i < _cards.Items.Count; i++)
            {
                if (string.Equals(_cards.Items[i] as string, path, StringComparison.OrdinalIgnoreCase))
                {
                    _cards.SelectedIndex = i;
                    return;
                }
            }
            _cards.Text = path;
            LoadCard(path);
        }

        private void BrowseCard()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "打开记忆卡文件";
                dlg.Filter = "记忆卡文件|*.mcd;*.mcr;*.sav;*.bcr;*.vmu;*.bin;*.dcm|所有文件|*.*";
                if (!string.IsNullOrEmpty(_path)) dlg.InitialDirectory = Path.GetDirectoryName(_path);
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                _cards.Text = dlg.FileName;
                LoadCard(dlg.FileName);
            }
        }

        private void LoadCard(string path)
        {
            _path = path == null ? "" : path.Trim();
            _data = null;
            _kind = CardKind.Unknown;
            _ps2 = null;
            _saves.Clear();
            _list.Items.Clear();
            _thumbs.Images.Clear();
            _preview.Image = null;
            _saveInfo.Text = "";
            _readOnly = false;
            _readOnlyWhy = null;

            if (string.IsNullOrEmpty(_path) || !File.Exists(_path))
            {
                _typeInfo.Text = "没有打开记忆卡";
                _stateInfo.Text = "点“打开记忆卡…”选择一个文件（PS1 .mcd/.mcr、Saturn .sav/.bcr、DC .vmu…）";
                _stateInfo.ForeColor = Color.FromArgb(90, 96, 106);
                UpdateButtons();
                return;
            }

            try
            {
                _data = File.ReadAllBytes(_path);
            }
            catch (Exception ex)
            {
                _typeInfo.Text = "读取失败";
                _stateInfo.Text = ex.Message;
                _stateInfo.ForeColor = Color.Firebrick;
                UpdateButtons();
                return;
            }

            _kind = DetectKind(_data);
            string owner;
            _readOnly = CardUsage.IsInUse(_path, out owner);
            _readOnlyWhy = _readOnly ? "正在被 " + owner + " 使用" : null;
            try
            {
                if ((File.GetAttributes(_path) & FileAttributes.ReadOnly) != 0)
                {
                    _readOnly = true;
                    _readOnlyWhy = _readOnlyWhy == null ? "文件属性为只读" : _readOnlyWhy + "、文件属性为只读";
                }
            }
            catch { }
            /* 外部程序占用检测：拿不到独占写句柄就按只读处理（另一个模拟器/工具正开着这张卡）。 */
            if (!_readOnly)
            {
                try
                {
                    using (FileStream fs = new FileStream(_path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                    }
                }
                catch (IOException)
                {
                    _readOnly = true;
                    _readOnlyWhy = "文件正被其他程序占用";
                }
                catch (UnauthorizedAccessException)
                {
                    _readOnly = true;
                    _readOnlyWhy = "没有写权限";
                }
            }

            switch (_kind)
            {
                case CardKind.Ps1: LoadPs1(); break;
                case CardKind.Saturn: LoadSaturn(); break;
                case CardKind.DcVmu: LoadDc(); break;
                case CardKind.PceCd: LoadPce(); break;
                case CardKind.Ps2: LoadPs2(); break;
                default: LoadInfoOnly("未知记忆卡", "无法识别的记忆卡格式（" + _data.Length + " B）。可以整卡备份，或检查文件是否选错。"); break;
            }
            _stateInfo.Text = _readOnly
                ? "只读模式：" + _readOnlyWhy + "（可导出/整卡备份，不能修改）"
                : "可读写";
            _stateInfo.ForeColor = _readOnly ? Color.Firebrick : Color.FromArgb(36, 110, 66);
            _status.Text = "已载入：" + _path;
            UpdateButtons();
        }

        private static CardKind DetectKind(byte[] data)
        {
            if (data == null) return CardKind.Unknown;
            if (SaturnCard.IsSaturn(data)) return CardKind.Saturn;
            /* PS2 卡：8MB 纯数据(8388608) 或带 ECC 的 8650752；16/32/64MB 同理。 */
            if (Ps2Card.LooksLikePs2(data)) return CardKind.Ps2;
            if (data.Length == Ps1Card.CardSize)
            {
                if (data.Length >= 2 && data[0] == (byte)'M' && data[1] == (byte)'C') return CardKind.Ps1;
                if (data[0x1FE00] == 0x55) return CardKind.DcVmu;
            }
            if (PceCard.IsPce(data)) return CardKind.PceCd;
            return CardKind.Unknown;
        }

        private void LoadPs1()
        {
            List<Ps1Save> ps = Ps1Card.ListSaves(_data);
            int i = 0;
            foreach (Ps1Save s in ps)
            {
                var cs = new CardSave
                {
                    Name = s.Name,
                    Detail = "PS1 存档",
                    Blocks = s.Blocks,
                    Bytes = s.Size,
                    TimeText = "",
                    Handle = s,
                    Icon = Ps1Card.IconBitmap(_data, s, 4),
                };
                _saves.Add(cs);
                AddRow(cs, i++);
            }
            _typeInfo.Text = string.Format("PS1 记忆卡（128 KB） · 15 块，已用 {0} 块，空闲 {1} 块",
                15 - Ps1Card.FreeBlocks(_data), Ps1Card.FreeBlocks(_data));
        }

        private void LoadSaturn()
        {
            SaturnCard.Geo g = SaturnCard.Geometry(_data);
            List<SaturnSave> list = SaturnCard.ListSaves(_data);
            int i = 0;
            foreach (SaturnSave s in list)
            {
                var cs = new CardSave
                {
                    Name = s.Name,
                    Detail = string.IsNullOrEmpty(s.Comment) ? "Saturn 存档" : s.Comment,
                    Blocks = s.Blocks,
                    Bytes = s.Size,
                    TimeText = "",
                    Handle = s,
                };
                _saves.Add(cs);
                AddRow(cs, i++);
            }
            _typeInfo.Text = string.Format("Saturn 后备内存（{0} KB，{1} B/块） · {2} 块，空闲 {3} 块",
                _data.Length / 1024, g.Block, g.Blocks, g.Free(_data, list));
        }

        private void LoadDc()
        {
            var list = DcVmuTool.ListSaves(_path);
            int i = 0;
            foreach (DcVmuTool.DcSave s in list)
            {
                var cs = new CardSave
                {
                    Name = s.Name,
                    Detail = s.Description.Length > 0 ? s.Type + " · " + s.Description : s.Type,
                    Blocks = s.Blocks,
                    Bytes = s.Blocks * 512L,
                    TimeText = s.DateText,
                    Handle = s,
                };
                _saves.Add(cs);
                AddRow(cs, i++);
            }
            string free = "";
            foreach (string line in DcVmuTool.Info(_path).Replace("\r", "").Split('\n'))
            {
                if (line.Contains("Blocks")) free = line.Trim();
            }
            _typeInfo.Text = "Dreamcast VMU（128 KB）" + (free.Length > 0 ? " · " + free : "");
        }

        private void LoadPs2()
        {
            Ps2Card.Card card;
            string error;
            if (!Ps2Card.Parse(_data, out card, out error))
            {
                _typeInfo.Text = "PS2 记忆卡（" + _data.Length + " B，未格式化） · " + error;
                return;
            }
            _ps2 = card;
            int files = 0;
            long used = 0;
            int i = 0;
            foreach (Ps2Save s in card.Saves)
            {
                files += s.Files.Count;
                used += s.Bytes;
                var cs = new CardSave
                {
                    Name = s.Name,
                    Detail = "PS2 存档 · " + s.Files.Count + " 个文件",
                    Blocks = 0,
                    Bytes = s.Bytes,
                    TimeText = "",
                    Handle = s,
                    Icon = Ps2Icon.FromSave(s),
                };
                _saves.Add(cs);
                AddRow(cs, i++);
            }
            _typeInfo.Text = string.Format("PS2 记忆卡（{0} MB{1}） · {2} 个存档 / {3} 个文件，占用 {4} KB",
                card.CapacityBytes / (1024 * 1024), card.HadSpare ? "，含 ECC" : "",
                card.Saves.Count, files, used / 1024);
        }

        private void LoadPce()
        {
            if (!PceCard.IsFormatted(_data))
            {
                _typeInfo.Text = "PC Engine CD 备份内存（" + _data.Length + " B，未格式化） · 点“新建空卡”格式化";
                return;
            }
            List<PceSave> list = PceCard.ListSaves(_data);
            int i = 0;
            foreach (PceSave s in list)
            {
                var cs = new CardSave
                {
                    Name = s.Name.Length > 0 ? s.Name : "0x" + s.Id.ToString("X4"),
                    Detail = "PCE CD 存档 · ID 0x" + s.Id.ToString("X4") + (s.ChecksumOk ? "" : "（校验失败）"),
                    Blocks = 0,
                    Bytes = Math.Max(0, s.Size - 18),
                    TimeText = "",
                    Handle = s,
                };
                _saves.Add(cs);
                AddRow(cs, i++);
            }
            int end = _data.Length;
            int next = _data[6] | (_data[7] << 8);
            if (next < 16 || next > end) next = 16;
            _typeInfo.Text = "PC Engine CD 备份内存（" + _data.Length + " B） · " + list.Count +
                " 个存档，已用 " + (next - 16) + " B，空闲 " + Math.Max(0, end - next) + " B";
        }

        private void LoadInfoOnly(string title, string note)
        {
            _typeInfo.Text = title + "（" + _data.Length + " B） · " + note;
        }

        private void AddRow(CardSave cs, int index)
        {
            ListViewItem item = new ListViewItem(cs.Name);
            item.SubItems.Add(cs.Detail);
            item.SubItems.Add(cs.Blocks > 0 ? cs.Blocks.ToString() : "-");
            item.SubItems.Add(cs.Bytes > 0 ? ((cs.Bytes + 1023) / 1024) + " KB" : "-");
            item.SubItems.Add(string.IsNullOrEmpty(cs.TimeText) ? "-" : cs.TimeText);
            item.Tag = cs;
            if (cs.Icon != null)
            {
                _thumbs.Images.Add(cs.Icon);
                item.ImageIndex = _thumbs.Images.Count - 1;
            }
            _list.Items.Add(item);
        }

        private CardSave SelectedSave()
        {
            if (_list.SelectedItems.Count == 0) return null;
            return _list.SelectedItems[0].Tag as CardSave;
        }

        private void UpdateSelection()
        {
            CardSave cs = SelectedSave();
            if (cs == null)
            {
                _preview.Image = null;
                _saveInfo.Text = "";
                UpdateButtons();
                return;
            }
            Bitmap icon = cs.Icon;
            if (icon == null && _kind == CardKind.DcVmu)
            {
                string key = cs.Name;
                if (!_iconCache.TryGetValue(key, out icon))
                {
                    icon = DcVmuTool.Icon(_path, cs.Name);
                    _iconCache[key] = icon;
                }
                cs.Icon = icon;
                if (icon != null)
                {
                    _thumbs.Images.Add(icon);
                    if (_list.SelectedItems.Count > 0)
                        _list.SelectedItems[0].ImageIndex = _thumbs.Images.Count - 1;
                }
            }
            _preview.Image = icon;
            _saveInfo.Text = string.Format("{0}\r\n{1} · {2}{3} KB · {4}",
                cs.Name, cs.Detail, cs.Blocks > 0 ? cs.Blocks + " 块 · " : "", (cs.Bytes + 1023) / 1024,
                string.IsNullOrEmpty(cs.TimeText) ? "-" : cs.TimeText);
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            bool loaded = _data != null;
            bool canWrite = loaded && !_readOnly;
            bool hasSel = SelectedSave() != null;
            _export.Enabled = hasSel;
            _import.Enabled = canWrite && (_kind == CardKind.Ps1 || _kind == CardKind.Saturn ||
                _kind == CardKind.DcVmu || _kind == CardKind.PceCd || (_kind == CardKind.Ps2 && _ps2 != null));
            _copy.Enabled = hasSel && canWrite && _kind != CardKind.Unknown;
            _delete.Enabled = hasSel && canWrite;
            _backup.Enabled = loaded;
            _restore.Enabled = canWrite;
            _newCard.Enabled = canWrite;
            _open.Enabled = true;
            _refresh.Enabled = loaded;
        }

        /* ------------------------------------------------------------------ 导出 / 导入 / 复制 / 删除 */

        private void ExportSave()
        {
            CardSave cs = SelectedSave();
            if (cs == null) return;
            string nativeFilter;
            switch (_kind)
            {
                case CardKind.Ps1: nativeFilter = "PS1 单存档 (*.mcs)|*.mcs"; break;
                case CardKind.Saturn: nativeFilter = "Saturn 单存档 (*.BUP)|*.BUP"; break;
                case CardKind.DcVmu: nativeFilter = "DCI 单文件 (*.dci)|*.dci|VMI+VMS (*.vmi)|*.vmi"; break;
                case CardKind.Ps2: nativeFilter = "PS2 存档目录 ZIP (*.zip)|*.zip"; break;
                case CardKind.PceCd: nativeFilter = null; break;
                default: nativeFilter = "所有文件|*.*"; break;
            }
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "导出单存档（默认 .rtsave 统一格式）";
                dlg.Filter = nativeFilter == null
                    ? "RetroTool 统一存档 (*.rtsave)|*.rtsave"
                    : "RetroTool 统一存档 (*.rtsave)|*.rtsave|" + nativeFilter;
                dlg.FileName = SafeName(cs.Name) + SaveContainer.Extension;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                bool unified = dlg.FilterIndex == 1 ||
                    dlg.FileName.EndsWith(SaveContainer.Extension, StringComparison.OrdinalIgnoreCase);
                try
                {
                    if (unified)
                    {
                        SaveBlob blob = BuildBlob(cs);
                        if (blob == null)
                        {
                            MessageBox.Show(this, "这个存档类型还不能打包成 .rtsave。", "导出存档",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        blob.SourceCard = Path.GetFileName(_path);
                        SaveContainer.Write(dlg.FileName, blob);
                        _status.Text = "已导出统一存档：" + dlg.FileName;
                        return;
                    }
                    ExportNative(cs, dlg.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "导出失败：" + ex.Message, "导出存档", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private SaveBlob BuildBlob(CardSave cs)
        {
            var b = new SaveBlob { Kind = (int)_kind, Name = cs.Name, RawId = cs.Name, Time = DateTime.Now };
            switch (_kind)
            {
                case CardKind.Ps1:
                    b.Payload = Ps1Card.ExportMcs(_data, (Ps1Save)cs.Handle);
                    break;
                case CardKind.Saturn:
                    b.Payload = SaturnCard.ExportBup(_data, (SaturnSave)cs.Handle);
                    break;
                case CardKind.DcVmu:
                    string tmp = Path.Combine(Path.GetTempPath(), "retrotool-vmu-" + Guid.NewGuid().ToString("N") + ".dci");
                    if (!DcVmuTool.ExportDci(_path, cs.Name, tmp))
                    {
                        throw new InvalidOperationException("从 VMU 导出失败（FAT 链可能损坏）。");
                    }
                    b.Payload = File.ReadAllBytes(tmp);
                    try { File.Delete(tmp); } catch { }
                    break;
                case CardKind.Ps2:
                    b.Payload = SaveContainer.PackFileSet(((Ps2Save)cs.Handle).Files);
                    b.PayloadIsFileSet = true;
                    break;
                case CardKind.PceCd:
                    b.Payload = ((PceSave)cs.Handle).Entry;
                    break;
                default:
                    return null;
            }
            return b;
        }

        private void ExportNative(CardSave cs, string path)
        {
            switch (_kind)
            {
                case CardKind.Ps1:
                    File.WriteAllBytes(path, Ps1Card.ExportMcs(_data, (Ps1Save)cs.Handle));
                    break;
                case CardKind.Saturn:
                    File.WriteAllBytes(path, SaturnCard.ExportBup(_data, (SaturnSave)cs.Handle));
                    break;
                case CardKind.DcVmu:
                    bool ok;
                    if (path.EndsWith(".vmi", StringComparison.OrdinalIgnoreCase))
                    {
                        string basename = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path));
                        ok = DcVmuTool.ExportVmi(_path, cs.Name, basename);
                    }
                    else
                    {
                        ok = DcVmuTool.ExportDci(_path, cs.Name, path);
                    }
                    if (!ok) throw new InvalidOperationException("dcvmu-tool 没有写出文件。");
                    break;
                case CardKind.Ps2:
                    ExportPs2Zip((Ps2Save)cs.Handle, path);
                    break;
                case CardKind.PceCd:
                    throw new InvalidOperationException("PCE 没有原生单存档格式，请用 .rtsave。");
            }
            _status.Text = "已导出：" + path;
        }

        private void ImportSave()
        {
            if (_data == null) return;
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "导入单存档（.rtsave 会自动识别主机）";
                dlg.Filter = "RetroTool 统一存档 (*.rtsave)|*.rtsave|原生存档 (*.mcs;*.BUP;*.dci;*.vmi;*.vms;*.zip)|*.mcs;*.BUP;*.dci;*.vmi;*.vms;*.zip|所有文件|*.*";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    byte[] raw = File.ReadAllBytes(dlg.FileName);
                    if (SaveContainer.IsContainer(raw))
                    {
                        SaveBlob blob;
                        string err;
                        if (!SaveContainer.TryParse(raw, out blob, out err))
                        {
                            MessageBox.Show(this, err, "导入失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        if (blob.Kind != (int)_kind)
                        {
                            MessageBox.Show(this, "这个文件是 " + SaveContainer.KindName(blob.Kind) +
                                " 存档，当前打开的是 " + SaveContainer.KindName((int)_kind) + " 卡，不能导入。",
                                "导入失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        ImportBlob(blob);
                        return;
                    }
                    ImportNative(dlg.FileName, raw);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "导入失败：" + ex.Message, "记忆卡", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void ImportBlob(SaveBlob blob)
        {
            if (blob == null || blob.Payload == null) return;
            switch (_kind)
            {
                case CardKind.Ps1:
                {
                    byte[] result;
                    string msg;
                    if (!Ps1Card.ImportMcs(_data, blob.Payload, out result, out msg))
                    {
                        MessageBox.Show(this, msg, "导入失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    WriteCard(result);
                    _status.Text = msg;
                    LoadCard(_path);
                    break;
                }
                case CardKind.Saturn:
                {
                    byte[] result;
                    string msg;
                    if (!SaturnCard.ImportBup(_data, blob.Payload, out result, out msg))
                    {
                        MessageBox.Show(this, msg, "导入失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    WriteCard(result);
                    _status.Text = msg;
                    LoadCard(_path);
                    break;
                }
                case CardKind.DcVmu:
                {
                    string tmp = Path.Combine(Path.GetTempPath(), "retrotool-vmu-" + Guid.NewGuid().ToString("N") + ".dci");
                    File.WriteAllBytes(tmp, blob.Payload);
                    BackupBeforeWrite();
                    bool ok = DcVmuTool.ImportFile(_path, tmp);
                    try { File.Delete(tmp); } catch { }
                    _status.Text = ok ? "已导入：" + blob.Name : "导入失败（工具返回错误）";
                    if (!ok)
                    {
                        MessageBox.Show(this, "导入失败：dcvmu-tool 返回错误（同名或空间不足）。", "导入失败",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    LoadCard(_path);
                    break;
                }
                case CardKind.Ps2:
                {
                    if (_ps2 == null) return;
                    string name = SafeName(blob.Name);
                    if (string.IsNullOrEmpty(name)) name = "PS2SAVE";
                    if (name.Length > 32) name = name.Substring(0, 32);
                    foreach (Ps2Save s in _ps2.Saves)
                    {
                        if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))
                        {
                            MessageBox.Show(this, "卡里已有同名存档“" + name + "”。", "导入失败",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                    }
                    var save = new Ps2Save { Name = name, Files = SaveContainer.UnpackFileSet(blob.Payload) };
                    var list = new List<Ps2Save>(_ps2.Saves);
                    list.Add(save);
                    byte[] built;
                    try { built = Ps2Card.Build(list, _ps2.CapacityBytes, _ps2.HadSpare); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "空间不足", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                    WriteCard(built);
                    _status.Text = "已导入 PS2 存档：" + name;
                    LoadCard(_path);
                    break;
                }
                case CardKind.PceCd:
                {
                    byte[] copy = (byte[])_data.Clone();
                    string msg;
                    if (!PceCard.AddEntry(copy, blob.Payload, out msg))
                    {
                        MessageBox.Show(this, msg, "导入失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    WriteCard(copy);
                    _status.Text = "已导入 PCE 存档：" + blob.Name;
                    LoadCard(_path);
                    break;
                }
            }
        }

        private void ImportNative(string path, byte[] raw)
        {
            switch (_kind)
            {
                case CardKind.PceCd:
                    MessageBox.Show(this, "PCE 单存档请用 .rtsave 导入（原生 BRAM 没有单存档标准）。", "导入失败",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    break;
                case CardKind.Ps1:
                {
                    byte[] result;
                    string msg;
                    if (!Ps1Card.ImportMcs(_data, raw, out result, out msg))
                    {
                        MessageBox.Show(this, msg, "导入失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    WriteCard(result);
                    _status.Text = msg;
                    LoadCard(_path);
                    break;
                }
                case CardKind.Saturn:
                {
                    byte[] result;
                    string msg;
                    if (!SaturnCard.ImportBup(_data, raw, out result, out msg))
                    {
                        MessageBox.Show(this, msg, "导入失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    WriteCard(result);
                    _status.Text = msg;
                    LoadCard(_path);
                    break;
                }
                case CardKind.DcVmu:
                {
                    BackupBeforeWrite();
                    bool ok = DcVmuTool.ImportFile(_path, path);
                    _status.Text = ok ? "已导入：" + Path.GetFileName(path) : "导入失败（工具返回错误）";
                    if (!ok)
                    {
                        MessageBox.Show(this, "导入失败：dcvmu-tool 返回错误（同名或空间不足）。", "导入失败",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    LoadCard(_path);
                    break;
                }
                case CardKind.Ps2:
                {
                    Ps2Save save = ReadPs2Zip(path);
                    if (save == null) return;
                    if (_ps2 == null) return;
                    foreach (Ps2Save s in _ps2.Saves)
                    {
                        if (string.Equals(s.Name, save.Name, StringComparison.OrdinalIgnoreCase))
                        {
                            MessageBox.Show(this, "卡里已有同名存档“" + save.Name + "”。", "导入失败",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                    }
                    var list = new List<Ps2Save>(_ps2.Saves);
                    list.Add(save);
                    byte[] built;
                    try { built = Ps2Card.Build(list, _ps2.CapacityBytes, _ps2.HadSpare); }
                    catch (Exception ex) { MessageBox.Show(this, ex.Message, "空间不足", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                    WriteCard(built);
                    _status.Text = "已导入 PS2 存档：" + save.Name;
                    LoadCard(_path);
                    break;
                }
            }
        }

        private void CopySave()
        {
            CardSave cs = SelectedSave();
            if (cs == null || _data == null) return;
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择目标记忆卡（同类型）";
                dlg.Filter = _kind == CardKind.Ps1 ? "PS1 记忆卡 (*.mcd;*.mcr)|*.mcd;*.mcr"
                    : _kind == CardKind.Saturn ? "Saturn 后备内存 (*.sav;*.bcr)|*.sav;*.bcr"
                    : _kind == CardKind.Ps2 ? "PS2 记忆卡 (*.ps2)|*.ps2"
                    : _kind == CardKind.PceCd ? "PCE BRAM (*.sav)|*.sav"
                    : "Dreamcast VMU (*.vmu)|*.vmu";
                dlg.InitialDirectory = Path.GetDirectoryName(_path);
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string target = dlg.FileName;
                if (string.Equals(Path.GetFullPath(target), Path.GetFullPath(_path), StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show(this, "目标卡就是当前卡。复制请选另一张卡。", "复制存档", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                string owner;
                if (CardUsage.IsInUse(target, out owner))
                {
                    MessageBox.Show(this, "目标卡正在被 " + owner + " 使用，不能写入。", "复制存档", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                try
                {
                    if (_kind == CardKind.Ps1)
                    {
                        byte[] targetData = File.ReadAllBytes(target);
                        if (!Ps1Card.IsPs1Card(targetData))
                        {
                            MessageBox.Show(this, "目标不是 128 KB PS1 记忆卡。", "复制存档", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        byte[] result;
                        string msg;
                        if (!Ps1Card.ImportMcs(targetData, Ps1Card.ExportMcs(_data, (Ps1Save)cs.Handle), out result, out msg))
                        {
                            MessageBox.Show(this, msg, "复制失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        File.Copy(target, target + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), true);
                        File.WriteAllBytes(target, result);
                        _status.Text = "已复制到 " + target;
                    }
                    else if (_kind == CardKind.Saturn)
                    {
                        byte[] targetData = File.ReadAllBytes(target);
                        if (!SaturnCard.IsSaturn(targetData))
                        {
                            MessageBox.Show(this, "目标不是 Saturn 后备内存卷。", "复制存档", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        byte[] result;
                        string msg;
                        if (!SaturnCard.ImportBup(targetData, SaturnCard.ExportBup(_data, (SaturnSave)cs.Handle), out result, out msg))
                        {
                            MessageBox.Show(this, msg, "复制失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        File.Copy(target, target + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), true);
                        File.WriteAllBytes(target, result);
                        _status.Text = "已复制到 " + target;
                    }
                    else if (_kind == CardKind.DcVmu)
                    {
                        string tmp = Path.Combine(Path.GetTempPath(), "retrotool-vmu-" + Guid.NewGuid().ToString("N") + ".dci");
                        if (!DcVmuTool.ExportDci(_path, cs.Name, tmp))
                        {
                            MessageBox.Show(this, "从源卡导出失败（FAT 链可能损坏）。", "复制失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        File.Copy(target, target + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), true);
                        bool ok = DcVmuTool.ImportFile(target, tmp);
                        try { File.Delete(tmp); } catch { }
                        _status.Text = ok ? "已复制到 " + target : "复制失败（目标卡同名/空间不足）";
                        if (!ok) MessageBox.Show(this, "复制失败：目标卡可能已有同名文件或空间不足。", "复制失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    else if (_kind == CardKind.Ps2)
                    {
                        Ps2Card.Card tc;
                        string terr;
                        byte[] targetData = File.ReadAllBytes(target);
                        if (!Ps2Card.Parse(targetData, out tc, out terr))
                        {
                            MessageBox.Show(this, "目标 PS2 卡不可用：" + terr, "复制存档", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        var list = new List<Ps2Save>(tc.Saves);
                        foreach (Ps2Save s in list)
                        {
                            if (string.Equals(s.Name, cs.Name, StringComparison.OrdinalIgnoreCase))
                            {
                                MessageBox.Show(this, "目标卡已有同名存档“" + cs.Name + "”。", "复制失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                return;
                            }
                        }
                        list.Add(((Ps2Save)cs.Handle).Clone());
                        File.Copy(target, target + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), true);
                        File.WriteAllBytes(target, Ps2Card.Build(list, tc.CapacityBytes, tc.HadSpare));
                        _status.Text = "已复制到 " + target;
                    }
                    else if (_kind == CardKind.PceCd)
                    {
                        byte[] targetData = File.ReadAllBytes(target);
                        if (!PceCard.IsFormatted(targetData))
                        {
                            MessageBox.Show(this, "目标不是已格式化的 PCE BRAM（缺少 HUBM 头）。", "复制存档",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        string msg;
                        if (!PceCard.AddEntry(targetData, ((PceSave)cs.Handle).Entry, out msg))
                        {
                            MessageBox.Show(this, msg, "复制失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        File.Copy(target, target + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), true);
                        File.WriteAllBytes(target, targetData);
                        _status.Text = "已复制到 " + target;
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "复制失败：" + ex.Message, "复制存档", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void DeleteSave()
        {
            CardSave cs = SelectedSave();
            if (cs == null || _data == null) return;
            if (MessageBox.Show(this, "删除存档“" + cs.Name + "”？\r\n（会先自动备份整张卡）", "删除存档",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            try
            {
                if (_kind == CardKind.Ps1)
                {
                    WriteCard(Ps1Card.DeleteSave(_data, (Ps1Save)cs.Handle));
                }
                else if (_kind == CardKind.Saturn)
                {
                    WriteCard(SaturnCard.DeleteSave(_data, (SaturnSave)cs.Handle));
                }
                else if (_kind == CardKind.DcVmu)
                {
                    BackupBeforeWrite();
                    bool ok = DcVmuTool.Remove(_path, cs.Name);
                    if (!ok)
                    {
                        MessageBox.Show(this, "删除失败：dcvmu-tool 返回错误。", "删除存档", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                }
                else if (_kind == CardKind.Ps2)
                {
                    if (_ps2 == null) return;
                    var list = new List<Ps2Save>();
                    foreach (Ps2Save s in _ps2.Saves) if (!ReferenceEquals(s, cs.Handle)) list.Add(s);
                    WriteCard(Ps2Card.Build(list, _ps2.CapacityBytes, _ps2.HadSpare));
                }
                else if (_kind == CardKind.PceCd)
                {
                    WriteCard(PceCard.Delete(_data, (PceSave)cs.Handle));
                }
                _status.Text = "已删除：" + cs.Name;
                LoadCard(_path);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "删除失败：" + ex.Message, "删除存档", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /* ------------------------------------------------------------------ 整卡操作 */

        private void BackupCard()
        {
            if (_data == null) return;
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "整卡备份";
                dlg.Filter = "记忆卡镜像|*.mcd;*.bin;*.sav;*.vmu|所有文件|*.*";
                dlg.FileName = Path.GetFileNameWithoutExtension(_path) + "-backup" + Path.GetExtension(_path);
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                File.WriteAllBytes(dlg.FileName, _data);
                _status.Text = "已备份：" + dlg.FileName;
            }
        }

        private void RestoreCard()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "整卡恢复（覆盖当前卡，先自动备份）";
                dlg.Filter = "记忆卡镜像|*.mcd;*.mcr;*.sav;*.bcr;*.vmu;*.bin|所有文件|*.*";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                byte[] src = File.ReadAllBytes(dlg.FileName);
                if (_data != null && src.Length != _data.Length)
                {
                    MessageBox.Show(this, "大小不一致：当前卡 " + _data.Length + " B，文件 " + src.Length + " B。",
                        "整卡恢复", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (DetectKind(src) != _kind)
                {
                    MessageBox.Show(this, "格式与当前卡不一致，已拒绝。", "整卡恢复", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                WriteCard(src);
                LoadCard(_path);
            }
        }

        private void NewCard()
        {
            if (_data == null) return;
            if (MessageBox.Show(this, "新建空卡会清空当前卡（先自动备份），继续？", "新建空卡",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            BackupBeforeWrite();
            try
            {
                if (_kind == CardKind.DcVmu)
                {
                    if (!DcVmuTool.CreateBlank(_path)) File.WriteAllBytes(_path, EmbeddedBlankOrZeros());
                }
                else if (_kind == CardKind.Ps2)
                {
                    int cap = _ps2 != null ? _ps2.CapacityBytes : Ps2Card.Data8Mb;
                    bool spare = _data.Length == Ps2Card.Raw8Mb || (_ps2 != null && _ps2.HadSpare);
                    File.WriteAllBytes(_path, Ps2Card.BuildBlank(cap, spare));
                }
                else if (_kind == CardKind.PceCd)
                {
                    File.WriteAllBytes(_path, PceCard.BuildBlank(_data.Length));
                }
                else
                {
                    File.WriteAllBytes(_path, new byte[_data.Length]);
                }
                LoadCard(_path);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "新建失败：" + ex.Message, "新建空卡", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static byte[] EmbeddedBlankOrZeros()
        {
            /* DC 空白卡由 DcVmuTool.CreateBlank 负责；这里只兜底成零卡，调用方会提示不可用。 */
            return new byte[DcVmuTool.CardSize];
        }

        private void WriteCard(byte[] data)
        {
            if (string.IsNullOrEmpty(_path) || data == null) return;
            try
            {
                BackupBeforeWrite();
                File.WriteAllBytes(_path, data);
                _data = data;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "写卡失败：" + ex.Message, "记忆卡", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>把一张 PS2 存档目录导出成 ZIP（解压后就是该目录：icon.sys + 图标 + 游戏数据）。</summary>
        private static void ExportPs2Zip(Ps2Save save, string zipPath)
        {
            if (File.Exists(zipPath)) File.Delete(zipPath);
            using (FileStream fs = new FileStream(zipPath, FileMode.CreateNew))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                foreach (Ps2SaveFile f in save.Files)
                {
                    ZipArchiveEntry e = zip.CreateEntry(SafeName(f.Name), CompressionLevel.Optimal);
                    using (Stream s = e.Open())
                    {
                        s.Write(f.Data, 0, f.Data.Length);
                    }
                }
            }
        }

        private Ps2Save ReadPs2Zip(string zipPath)
        {
            try
            {
                string name = Path.GetFileNameWithoutExtension(zipPath).Trim();
                if (name.Length == 0) name = "PS2SAVE";
                if (name.Length > 32) name = name.Substring(0, 32);
                var save = new Ps2Save { Name = name };
                using (FileStream fs = new FileStream(zipPath, FileMode.Open, FileAccess.Read))
                using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read))
                {
                    foreach (ZipArchiveEntry e in zip.Entries)
                    {
                        if (string.IsNullOrEmpty(e.Name)) continue;   // 目录项
                        using (Stream s = e.Open())
                        using (MemoryStream ms = new MemoryStream())
                        {
                            s.CopyTo(ms);
                            save.Files.Add(new Ps2SaveFile { Name = e.Name, Data = ms.ToArray() });
                        }
                    }
                }
                if (save.Files.Count == 0)
                {
                    MessageBox.Show(this, "ZIP 里没有文件。", "导入存档", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return null;
                }
                return save;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "读取 ZIP 失败：" + ex.Message, "导入存档", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return null;
            }
        }

        private void BackupBeforeWrite()
        {            try
            {
                if (File.Exists(_path))
                {
                    File.Copy(_path, _path + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), true);
                }
            }
            catch { }
        }

        private static string SafeName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "save";
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Trim();
        }
    }
}
