using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 即时存档管理器：只列出已经有存档的槽位，显示快照、保存时间和备注。
    /// 支持读取、复制到指定槽位、删除、编辑备注，以及点击表头排序。
    /// </summary>
    internal sealed class StateManagerForm : Form
    {
        private enum SortField
        {
            Slot,
            Time,
            Note
        }

        private const int ThumbWidth = 120;
        private const int ThumbHeight = 80;
        private const int RowHeight = 86;
        private const int MaxNoteLength = 300;

        private readonly StateSlotFile _store;
        private readonly Action<int> _loadSlot;
        private readonly Action<int> _saveSlot;
        private readonly Func<bool> _undo;
        private readonly List<Image> _rowImages = new List<Image>();

        private DataGridView _grid;
        private PictureBox _preview;
        private Label _info;
        private Label _status;
        private TextBox _note;
        private Button _btnLoad;
        private Button _btnCopy;
        private Button _btnDelete;
        private Button _btnSaveNote;
        private Button _btnUndo;
        private Button _btnClose;

        private bool _refreshing;
        private bool _suppressNoteEvent;
        private bool _noteDirty;
        private int _current;
        private int _noteSlot;

        private SortField _sortField = SortField.Slot;
        private bool _sortAscending = true;

        public StateManagerForm(StateSlotFile store, string gameName,
                                Action<int> loadSlot, Action<int> saveSlot, Func<bool> undo)
        {
            _store = store;
            _loadSlot = loadSlot;
            _saveSlot = saveSlot;
            _undo = undo;

            Text = "即时存档管理器";
            ClientSize = new Size(1000, 704);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = Color.FromArgb(246, 247, 249);

            Label title = new Label();
            title.Text = "即时存档管理器";
            title.Font = new Font("Microsoft YaHei", 13f, FontStyle.Bold);
            title.SetBounds(16, 10, 320, 28);
            Controls.Add(title);

            Label sub = new Label();
            sub.Text = (gameName == null ? "" : gameName) + "    文件：" + (store.FilePath == null ? "" : store.FilePath);
            sub.ForeColor = Color.FromArgb(110, 110, 110);
            sub.AutoEllipsis = true;
            sub.SetBounds(16, 40, 960, 20);
            Controls.Add(sub);

            _grid = new DataGridView();
            _grid.SetBounds(16, 66, 636, 620);
            _grid.BackgroundColor = Color.White;
            _grid.BorderStyle = BorderStyle.FixedSingle;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.AllowUserToResizeRows = false;
            _grid.AllowUserToOrderColumns = false;
            _grid.ReadOnly = true;
            _grid.RowHeadersVisible = false;
            _grid.MultiSelect = false;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            _grid.ColumnHeadersHeight = 30;
            _grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            _grid.RowTemplate.Height = RowHeight;
            _grid.DefaultCellStyle.Font = new Font("Microsoft YaHei", 9f);
            _grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(204, 228, 247);
            _grid.DefaultCellStyle.SelectionForeColor = Color.Black;
            _grid.GridColor = Color.FromArgb(230, 232, 235);
            _grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            _grid.ColumnHeadersDefaultCellStyle.Font = new Font("Microsoft YaHei", 9f, FontStyle.Bold);

            DataGridViewImageColumn colImage = new DataGridViewImageColumn();
            colImage.HeaderText = "快照";
            colImage.Width = ThumbWidth + 8;
            colImage.ImageLayout = DataGridViewImageCellLayout.Zoom;
            colImage.Resizable = DataGridViewTriState.False;
            colImage.SortMode = DataGridViewColumnSortMode.NotSortable;
            _grid.Columns.Add(colImage);

            DataGridViewTextBoxColumn colSlot = new DataGridViewTextBoxColumn();
            colSlot.HeaderText = "槽位";
            colSlot.Width = 80;
            colSlot.SortMode = DataGridViewColumnSortMode.Programmatic;
            _grid.Columns.Add(colSlot);

            DataGridViewTextBoxColumn colTime = new DataGridViewTextBoxColumn();
            colTime.HeaderText = "保存时间";
            colTime.Width = 150;
            colTime.SortMode = DataGridViewColumnSortMode.Programmatic;
            _grid.Columns.Add(colTime);

            DataGridViewTextBoxColumn colNote = new DataGridViewTextBoxColumn();
            colNote.HeaderText = "备注";
            colNote.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            colNote.SortMode = DataGridViewColumnSortMode.Programmatic;
            _grid.Columns.Add(colNote);

            _grid.SelectionChanged += delegate
            {
                if (!_refreshing) CommitNote();
            };
            _grid.RowEnter += delegate(object sender, DataGridViewCellEventArgs e)
            {
                OnRowEntered(e.RowIndex);
            };
            _grid.ColumnHeaderMouseClick += OnColumnHeaderClick;
            _grid.CellDoubleClick += delegate(object sender, DataGridViewCellEventArgs e)
            {
                if (e.RowIndex >= 0) LoadSelected();
            };
            Controls.Add(_grid);

            _preview = new PictureBox();
            _preview.BackColor = Color.Black;
            _preview.BorderStyle = BorderStyle.FixedSingle;
            _preview.SizeMode = PictureBoxSizeMode.Zoom;
            _preview.SetBounds(668, 66, 316, 211);
            Controls.Add(_preview);

            _info = new Label();
            _info.SetBounds(668, 286, 316, 40);
            _info.Text = "";
            Controls.Add(_info);

            Label lblNote = new Label();
            lblNote.Text = "备注（会写进存档文件，最多 300 字）";
            lblNote.ForeColor = Color.FromArgb(90, 90, 90);
            lblNote.SetBounds(668, 330, 316, 20);
            Controls.Add(lblNote);

            _note = new TextBox();
            _note.Multiline = true;
            _note.MaxLength = MaxNoteLength;
            _note.ScrollBars = ScrollBars.Vertical;
            _note.SetBounds(668, 352, 316, 96);
            _note.Enabled = false;
            _note.TextChanged += delegate
            {
                if (!_suppressNoteEvent) _noteDirty = true;
            };
            Controls.Add(_note);

            _btnLoad = MakeButton("读取", 668, 462, 100, 32);
            _btnLoad.Click += delegate { LoadSelected(); };
            _btnCopy = MakeButton("复制存档", 776, 462, 100, 32);
            _btnCopy.Click += delegate { CopySelected(); };
            _btnDelete = MakeButton("删除", 884, 462, 100, 32);
            _btnDelete.Click += delegate { DeleteSelected(); };
            _btnSaveNote = MakeButton("保存备注", 668, 502, 100, 32);
            _btnSaveNote.Click += delegate { CommitNote(); _status.Text = "备注已保存。"; };
            _btnUndo = MakeButton("撤销存读", 776, 502, 100, 32);
            _btnUndo.Click += delegate { UndoLastOperation(); };
            _btnClose = MakeButton("关闭", 884, 502, 100, 32);
            _btnClose.Click += delegate { Close(); };

            _status = new Label();
            _status.ForeColor = Color.FromArgb(110, 110, 110);
            _status.SetBounds(668, 546, 316, 48);
            _status.Text = "点击“槽位 / 保存时间 / 备注”表头可以排序；备注会自动保存。";
            Controls.Add(_status);

            CancelButton = _btnClose;

            UpdateHeaderArrows();
            RebuildList();

            Dpi.ScaleForm(this);
            _grid.ColumnHeadersHeight = Dpi.S(30);
            _grid.RowTemplate.Height = Dpi.S(86);
            for (int i = 0; i < _grid.Columns.Count; i++)
            {
                if (_grid.Columns[i].AutoSizeMode != DataGridViewAutoSizeColumnMode.Fill)
                {
                    _grid.Columns[i].Width = Dpi.S(_grid.Columns[i].Width);
                }
            }
        }

        private Button MakeButton(string text, int x, int y, int w, int h)
        {
            Button b = new Button();
            b.Text = text;
            b.SetBounds(x, y, w, h);
            b.UseVisualStyleBackColor = true;
            Controls.Add(b);
            return b;
        }

        private void OnColumnHeaderClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.ColumnIndex == 1) SetSort(SortField.Slot);
            else if (e.ColumnIndex == 2) SetSort(SortField.Time);
            else if (e.ColumnIndex == 3) SetSort(SortField.Note);
        }

        private void SetSort(SortField field)
        {
            CommitNote();

            if (_sortField == field)
            {
                _sortAscending = !_sortAscending;
            }
            else
            {
                _sortField = field;
                _sortAscending = true;
            }

            RebuildList();
        }

        private void UpdateHeaderArrows()
        {
            _grid.Columns[1].HeaderText = "槽位" + (_sortField == SortField.Slot ? (_sortAscending ? " ▲" : " ▼") : "");
            _grid.Columns[2].HeaderText = "保存时间" + (_sortField == SortField.Time ? (_sortAscending ? " ▲" : " ▼") : "");
            _grid.Columns[3].HeaderText = "备注" + (_sortField == SortField.Note ? (_sortAscending ? " ▲" : " ▼") : "");
        }

        private int CompareSlots(int a, int b)
        {
            switch (_sortField)
            {
                case SortField.Time:
                    int t = _store.GetSlotTime(a).CompareTo(_store.GetSlotTime(b));
                    if (t == 0) return a.CompareTo(b);
                    return _sortAscending ? t : -t;

                case SortField.Note:
                    bool hasA = _store.GetNote(a).Length > 0;
                    bool hasB = _store.GetNote(b).Length > 0;
                    if (hasA != hasB)
                    {
                        bool notedFirst = _sortAscending;
                        return (hasA == notedFirst) ? -1 : 1;
                    }
                    return a.CompareTo(b);

                default:
                    return _sortAscending ? a.CompareTo(b) : b.CompareTo(a);
            }
        }

        private void OnRowEntered(int rowIndex)
        {
            if (_refreshing || rowIndex < 0 || rowIndex >= _grid.Rows.Count) return;

            object tag = _grid.Rows[rowIndex].Tag;
            if (tag is int) UpdateDetail((int)tag);
        }

        private void RebuildList()
        {
            int selected = _current;

            _refreshing = true;
            _grid.Rows.Clear();
            DisposeRowImages();

            List<int> slots = new List<int>();
            for (int slot = 1; slot <= _store.Capacity; slot++)
            {
                if (_store.HasSlot(slot)) slots.Add(slot);
            }
            slots.Sort(CompareSlots);

            for (int i = 0; i < slots.Count; i++)
            {
                int slot = slots[i];
                Image image = null;
                byte[] thumb = _store.GetThumbnail(slot);
                if (thumb != null && thumb.Length > 0) image = LoadImage(thumb);
                if (image == null) image = MakePlaceholder();

                _rowImages.Add(image);

                string note = _store.GetNote(slot);
                string time = _store.GetSlotTime(slot).ToString("yyyy-MM-dd HH:mm:ss");

                int index = _grid.Rows.Add(image, "槽位 " + slot, time, note);
                _grid.Rows[index].Tag = slot;
            }

            _grid.ClearSelection();
            _refreshing = false;

            UpdateHeaderArrows();

            if (slots.Count == 0)
            {
                ShowEmpty();
            }
            else
            {
                SelectSlot(selected);
            }

            UpdateUndoButton();
        }

        private void UpdateUndoButton()
        {
            _btnUndo.Enabled = _undo != null && _store.HasUndoState;
        }

        private void UndoLastOperation()
        {
            if (_undo == null) return;

            CommitNote();
            bool ok = _undo();

            RebuildList();
            SelectSlot(_current);
            UpdateUndoButton();

            _status.Text = ok
                ? "已撤销上一次存/读档。"
                : "没有可撤销的存/读档，或撤销失败。";
        }

        private void ShowEmpty()
        {
            _current = 0;
            _noteSlot = 0;

            _info.Text = "还没有即时存档";
            SetPreview(null);

            _suppressNoteEvent = true;
            _note.Text = "";
            _suppressNoteEvent = false;
            _noteDirty = false;
            _note.Enabled = false;

            _btnLoad.Enabled = false;
            _btnCopy.Enabled = false;
            _btnDelete.Enabled = false;
            _btnSaveNote.Enabled = false;

            _status.Text = "先用 Ctrl+F1~F12 存一档，这里就会显示快照。";
        }

        private void UpdateItemText(int slot)
        {
            for (int i = 0; i < _grid.Rows.Count; i++)
            {
                if (_grid.Rows[i].Tag is int && (int)_grid.Rows[i].Tag == slot)
                {
                    _grid.Rows[i].Cells[3].Value = _store.GetNote(slot);
                    return;
                }
            }
        }

        private void SelectSlot(int slot)
        {
            if (_grid.Rows.Count == 0)
            {
                ShowEmpty();
                return;
            }

            DataGridViewRow target = null;
            for (int i = 0; i < _grid.Rows.Count; i++)
            {
                if (_grid.Rows[i].Tag is int && (int)_grid.Rows[i].Tag == slot)
                {
                    target = _grid.Rows[i];
                    break;
                }
            }

            if (target == null) target = _grid.Rows[0];

            _grid.CurrentCell = target.Cells[1];
            target.Selected = true;
            UpdateDetail((int)target.Tag);
        }

        private void UpdateDetail(int slot)
        {
            _current = slot;
            _noteSlot = slot;
            bool has = _store.HasSlot(slot);

            if (has)
            {
                _info.Text = "槽位 " + slot + " / " + _store.Capacity +
                             "\n保存时间：" + _store.GetSlotTime(slot).ToString("yyyy-MM-dd HH:mm:ss");
            }
            else
            {
                _info.Text = "槽位 " + slot + " / " + _store.Capacity + "\n（空槽位）";
            }

            SetPreview(has ? _store.GetThumbnail(slot) : null);

            _suppressNoteEvent = true;
            _note.Text = has ? _store.GetNote(slot) : "";
            _suppressNoteEvent = false;
            _noteDirty = false;
            _note.Enabled = has;

            _btnLoad.Enabled = has;
            _btnCopy.Enabled = has;
            _btnDelete.Enabled = has;
            _btnSaveNote.Enabled = has;
        }

        private void SetPreview(byte[] thumbnail)
        {
            if (_preview.Image != null)
            {
                Image old = _preview.Image;
                _preview.Image = null;
                old.Dispose();
            }

            if (thumbnail != null && thumbnail.Length > 0)
            {
                Image image = LoadImage(thumbnail);
                if (image != null) _preview.Image = image;
            }
        }

        private void CommitNote()
        {
            if (!_noteDirty) return;
            _noteDirty = false;

            int slot = _noteSlot;
            if (slot < 1 || !_store.HasSlot(slot)) return;

            string text = _note.Text.Trim();
            if (text == _store.GetNote(slot)) return;

            _store.SetNote(slot, text);
            try
            {
                _store.Save();
                UpdateItemText(slot);
            }
            catch (Exception ex)
            {
                MessageBox.Show("备注写入存档文件失败：\r\n\r\n" + ex.Message,
                    "即时存档管理器", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void LoadSelected()
        {
            if (_current < 1 || !_store.HasSlot(_current)) return;
            CommitNote();
            if (_loadSlot != null) _loadSlot(_current);
            _status.Text = "已读取槽位 " + _current + "。";
        }

        private void CopySelected()
        {
            int src = _current;
            if (src < 1 || !_store.HasSlot(src)) return;

            CommitNote();

            using (SlotNumberForm dlg = new SlotNumberForm(src, StateSlotFile.MaxCapacity))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;

                int dst = dlg.SlotNumber;
                if (dst == src)
                {
                    _status.Text = "不能复制到同一个槽位。";
                    return;
                }

                if (_store.HasSlot(dst))
                {
                    DialogResult r = MessageBox.Show(
                        "槽位 " + dst + " 已经有存档，要覆盖它吗？",
                        "复制存档", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (r != DialogResult.Yes) return;
                }

                CopySlot(src, dst);
            }
        }

        internal void CopySlot(int src, int dst)
        {
            if (src < 1 || src > _store.Capacity || !_store.HasSlot(src)) return;
            if (dst < 1 || dst > StateSlotFile.MaxCapacity) return;
            if (dst == src) return;

            byte[] data = _store.GetSlotData(src);
            if (data == null) return;
            data = (byte[])data.Clone();

            byte[] thumb = _store.GetThumbnail(src);
            string note = BuildCopyNote(src);

            while (dst > _store.Capacity) _store.AddSlot();

            _store.SetSlot(dst, data, thumb);
            _store.SetNote(dst, note);

            try
            {
                _store.Save();
            }
            catch (Exception ex)
            {
                MessageBox.Show("复制后写入存档文件失败：\r\n\r\n" + ex.Message,
                    "即时存档管理器", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            RebuildList();
            SelectSlot(dst);
            _status.Text = "已把槽位 " + src + " 复制到槽位 " + dst + "。";
        }

        private string BuildCopyNote(int src)
        {
            string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            string original = _store.GetNote(src);
            string suffix = "（" + timestamp + " 复制于槽位 " + src + "）";

            if (original.Length == 0)
            {
                return timestamp + " 复制于槽位 " + src;
            }

            int room = MaxNoteLength - suffix.Length;
            if (room < 1) room = 1;
            if (original.Length > room)
            {
                original = original.Substring(0, room - 1) + "…";
            }

            return original + suffix;
        }

        private void DeleteSelected()
        {
            int slot = _current;
            if (slot < 1 || !_store.HasSlot(slot)) return;

            DialogResult r = MessageBox.Show(
                "确定要删除槽位 " + slot + " 的即时存档吗？",
                "删除存档", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (r != DialogResult.Yes) return;

            _noteDirty = false;
            _store.RemoveSlot(slot);

            try
            {
                _store.Save();
            }
            catch (Exception ex)
            {
                MessageBox.Show("删除后写入存档文件失败：\r\n\r\n" + ex.Message,
                    "即时存档管理器", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            RebuildList();
            SelectSlot(_current);
            _status.Text = "已删除槽位 " + slot + "。";
        }

        private Image MakePlaceholder()
        {
            int w = Dpi.S(ThumbWidth);
            int h = Dpi.S(ThumbHeight);
            Bitmap bmp = new Bitmap(w, h);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.FromArgb(236, 238, 241));
                using (Pen p = new Pen(Color.FromArgb(210, 214, 220)))
                {
                    g.DrawRectangle(p, 0, 0, w - 1, h - 1);
                }
                using (Font f = new Font("Microsoft YaHei", 8f))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString("无快照", f, Brushes.Gray,
                        new RectangleF(0, 0, w, h), sf);
                }
            }
            return bmp;
        }

        private static Image LoadImage(byte[] bytes)
        {
            try
            {
                using (MemoryStream ms = new MemoryStream(bytes))
                using (Image img = Image.FromStream(ms))
                {
                    return new Bitmap(img);
                }
            }
            catch
            {
                return null;
            }
        }

        private void DisposeRowImages()
        {
            for (int i = 0; i < _rowImages.Count; i++)
            {
                if (_rowImages[i] != null) _rowImages[i].Dispose();
            }
            _rowImages.Clear();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            CommitNote();
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_preview != null && _preview.Image != null)
                {
                    Image old = _preview.Image;
                    _preview.Image = null;
                    old.Dispose();
                }
                DisposeRowImages();
            }
            base.Dispose(disposing);
        }
    }
}
