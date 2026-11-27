using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace RetroTool
{
    internal sealed class MemorySearchForm : Form
    {
        private const int MaxResults = 20000;
        private const int MaxDisplay = 1000;

        private readonly LibretroCore _core;
        private readonly Action<bool> _setPaused;
        private readonly MemoryRegion[] _regions;
        private readonly string _gameName;
        private readonly string _romPath;
        private readonly string _notesDir;

        private ComboBox _regionBox;
        private ComboBox _typeBox;
        private TextBox _valueBox;
        private ListView _list;
        private Label _status;
        private TextBox _editor;
        private int _editColumn = -1;
        private ListViewItem _editItem;
        private Timer _lockTimer;
        private ToolTip _tip;

        private readonly List<Candidate> _results = new List<Candidate>();
        private readonly List<LockEntry> _locks = new List<LockEntry>();
        private uint _lastInput;
        private bool _hasLastInput;
        private bool _newSearchPending;
        private string _lastConfigDir;
        private bool _suppressCheck;

        private sealed class Candidate
        {
            public MemoryRegion Region;
            public int Offset;
            public int Size;
            public uint Value;
            public uint Previous;
            public bool Locked;
            public uint LockValue;
            public string Note;
        }

        private sealed class LockEntry
        {
            public MemoryRegion Region;
            public int Offset;
            public int Size;
            public uint Value;
        }

        public MemorySearchForm(LibretroCore core, Action<bool> setPaused, string gameName, string romPath)
        {
            _core = core;
            _setPaused = setPaused;
            _gameName = gameName;
            _romPath = romPath;

            _notesDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
            try
            {
                Directory.CreateDirectory(_notesDir);
            }
            catch
            {
            }

            _regions = PickRegions(core.MemoryRegions);

            Text = "游侠修改";
            ClientSize = new Size(740, 550);
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            Font = new Font("Microsoft YaHei", 9f);

            Label lblRegion = new Label();
            lblRegion.Text = "区域";
            lblRegion.SetBounds(12, 14, 40, 22);
            Controls.Add(lblRegion);

            _regionBox = new ComboBox();
            _regionBox.DropDownStyle = ComboBoxStyle.DropDownList;
            for (int i = 0; i < _regions.Length; i++)
            {
                _regionBox.Items.Add(_regions[i].ToString());
            }
            if (_regionBox.Items.Count > 0) _regionBox.SelectedIndex = 0;
            _regionBox.SetBounds(56, 12, 220, 24);
            Controls.Add(_regionBox);

            Label lblType = new Label();
            lblType.Text = "类型";
            lblType.SetBounds(290, 14, 40, 22);
            Controls.Add(lblType);

            _typeBox = new ComboBox();
            _typeBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _typeBox.Items.Add("8 位");
            _typeBox.Items.Add("16 位");
            _typeBox.Items.Add("32 位");
            _typeBox.SelectedIndex = 1;
            _typeBox.SetBounds(334, 12, 90, 24);
            Controls.Add(_typeBox);

            Label lblValue = new Label();
            lblValue.Text = "数值";
            lblValue.SetBounds(438, 14, 40, 22);
            Controls.Add(lblValue);

            _valueBox = new TextBox();
            _valueBox.Text = "0";
            _valueBox.SetBounds(482, 12, 100, 24);
            Controls.Add(_valueBox);

            Button btnSearch = new Button();
            btnSearch.Text = "搜索";
            btnSearch.SetBounds(596, 11, 100, 26);
            btnSearch.Click += delegate { Search(); };
            Controls.Add(btnSearch);

            _status = new Label();
            _status.Text = "输入数值后点搜索";
            _status.SetBounds(12, 50, 290, 22);
            Controls.Add(_status);

            Button btnClear = new Button();
            btnClear.Text = "清空";
            btnClear.SetBounds(310, 48, 70, 26);
            btnClear.Click += delegate { ClearAll(); };
            Controls.Add(btnClear);

            Button btnSave = new Button();
            btnSave.Text = "保存备注";
            btnSave.SetBounds(390, 48, 90, 26);
            btnSave.Click += delegate { SaveConfig(); };
            Controls.Add(btnSave);

            Button btnSaveAs = new Button();
            btnSaveAs.Text = "另存为";
            btnSaveAs.SetBounds(490, 48, 80, 26);
            btnSaveAs.Click += delegate { SaveConfigAs(); };
            Controls.Add(btnSaveAs);

            Button btnLoad = new Button();
            btnLoad.Text = "载入备注";
            btnLoad.SetBounds(580, 48, 90, 26);
            btnLoad.Click += delegate { LoadConfig(); };
            Controls.Add(btnLoad);

            _list = new ListView();
            _list.View = View.Details;
            _list.CheckBoxes = true;
            _list.FullRowSelect = true;
            _list.MultiSelect = false;
            _list.GridLines = true;
            _list.HideSelection = false;
            _list.SetBounds(12, 84, 716, 390);
            _list.Columns.Add("锁定", 52);
            _list.Columns.Add("地址", 140);
            _list.Columns.Add("备注", 190);
            _list.Columns.Add("当前值", 120);
            _list.ItemChecked += OnItemChecked;
            _list.MouseClick += OnListClick;
            Controls.Add(_list);

            Label hint = new Label();
            hint.Text = "用法：输入数值 → 搜索 → 点回游戏让数值变化 → 点回本窗口 → 再搜索。\r\n点击“备注”/“当前值”可编辑；勾选前面的框锁定。搜新数值可直接搜，没结果时会问你。";
            hint.SetBounds(12, 482, 610, 56);
            Controls.Add(hint);

            Button btnClose = new Button();
            btnClose.Text = "关闭";
            btnClose.SetBounds(636, 482, 92, 30);
            btnClose.Click += delegate { Close(); };
            Controls.Add(btnClose);

            _tip = new ToolTip();
            _tip.IsBalloon = true;
            _tip.ToolTipIcon = ToolTipIcon.Info;
            _tip.SetToolTip(_regionBox, "内存区域：\r\nEWRAM 256KB —— 大多数游戏变量在这里，建议先用\r\nIWRAM 32KB —— 少量快速变量\r\nVRAM 96KB —— 显存，一般不用改");
            _tip.SetToolTip(_typeBox, "数值宽度：\r\n16 位最常用（金钱、血量一般不超过 65535）\r\n8 位用于小数值，32 位用于大数值\r\n拿不准就先用 16 位");
            _tip.SetToolTip(_valueBox, "输入游戏里看到的数值，支持十进制和 0x 开头的十六进制。");
            _tip.SetToolTip(btnSearch, "第一次按输入值搜索；之后再点，会自动筛选“和上次相比发生变化”的地址。\r\n如果改了输入值，则按新值搜索。\r\n搜第二个数值前，先点“清空”。");
            _tip.SetToolTip(_list, "点击“备注”或“当前值”可以直接编辑。\r\n勾选最前面的框可以锁定该地址。");
            _tip.SetToolTip(btnSave, "保存到程序目录下的 notes 文件夹，不弹对话框。");
            _tip.SetToolTip(btnSaveAs, "直接输入完整路径保存（绕过系统文件对话框），也可以点“浏览”。");
            _tip.SetToolTip(btnLoad, "载入之前保存的备注文件。");
            _tip.SetToolTip(btnClose, "关闭本窗口，游戏恢复运行。");

            _lockTimer = new Timer();
            _lockTimer.Interval = 100;
            _lockTimer.Tick += delegate { ApplyLocks(); };
            _lockTimer.Start();

            Dpi.ScaleForm(this);
            for (int i = 0; i < _list.Columns.Count; i++)
            {
                _list.Columns[i].Width = Dpi.S(_list.Columns[i].Width);
            }
        }

        private static MemoryRegion[] PickRegions(MemoryRegion[] all)
        {
            List<MemoryRegion> list = new List<MemoryRegion>();
            uint[] order = new uint[] { 0x02000000, 0x03000000, 0x06000000 };

            for (int k = 0; k < order.Length; k++)
            {
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i].Address == order[k])
                    {
                        list.Add(all[i]);
                        break;
                    }
                }
            }

            if (list.Count == 0)
            {
                for (int i = 0; i < all.Length; i++)
                {
                    list.Add(all[i]);
                }
            }

            return list.ToArray();
        }

        private MemoryRegion SelectedRegion
        {
            get
            {
                int i = _regionBox.SelectedIndex;
                if (i < 0 || i >= _regions.Length) return null;
                return _regions[i];
            }
        }

        private int SelectedSize
        {
            get
            {
                switch (_typeBox.SelectedIndex)
                {
                    case 0: return 1;
                    case 2: return 4;
                    default: return 2;
                }
            }
        }

        private void Search()
        {
            if (_newSearchPending || _results.Count == 0)
            {
                AppendSearch();
                return;
            }

            uint input;
            bool hasInput = TryParse(_valueBox.Text, out input);

            if (hasInput && (!_hasLastInput || input != _lastInput))
            {
                int exact;
                List<Match> matches = BuildEqualsMatches(input, out exact);

                if (exact == 0)
                {
                    using (NewSearchPromptForm dlg = new NewSearchPromptForm(
                        "用这个数值没有筛出任何地址。\r\n\r\n" +
                        "作为新搜索：保留当前列表，把这次输入当成一次全新的搜索。\r\n" +
                        "返回上一步：不改动当前列表，回去检查数值。"))
                    {
                        if (dlg.ShowDialog(this) == DialogResult.OK && dlg.AsNewSearch)
                        {
                            AppendSearch();
                        }
                    }
                    return;
                }

                ApplyMatches(matches);
                _lastInput = input;
                _hasLastInput = true;
                return;
            }

            FilterChanged();
            _lastInput = input;
            _hasLastInput = hasInput;
        }

        private void AppendSearch()
        {
            MemoryRegion region = SelectedRegion;
            if (region == null) return;

            uint value;
            if (!TryParse(_valueBox.Text, out value))
            {
                _status.Text = "数值无效";
                return;
            }

            int size = SelectedSize;

            HashSet<ulong> keys = new HashSet<ulong>();
            for (int i = 0; i < _results.Count; i++)
            {
                keys.Add(KeyOf(_results[i]));
            }

            byte[] buffer = new byte[region.Length];
            Marshal.Copy(region.Pointer, buffer, 0, region.Length);

            int added = 0;
            for (int off = 0; off + size <= region.Length; off++)
            {
                uint v = Read(buffer, off, size);
                if (v != value) continue;

                ulong key = ((ulong)(region.Address + (uint)off) << 8) | (uint)size;
                if (keys.Contains(key)) continue;
                keys.Add(key);

                Candidate c = new Candidate();
                c.Region = region;
                c.Offset = off;
                c.Size = size;
                c.Value = v;
                c.Previous = v;
                _results.Add(c);
                added++;

                if (_results.Count >= MaxResults) break;
            }

            _lastInput = value;
            _hasLastInput = true;
            _newSearchPending = false;
            _regionBox.Enabled = false;
            _typeBox.Enabled = false;
            RefreshList();

            if (added == 0 && _results.Count > 0)
            {
                _status.Text = "没有新的匹配地址";
            }
        }

        private static ulong KeyOf(Candidate c)
        {
            return ((ulong)(c.Region.Address + (uint)c.Offset) << 8) | (uint)c.Size;
        }

        private struct Match
        {
            public Candidate C;
            public uint V;
        }

        private List<Match> BuildEqualsMatches(uint input, out int exact)
        {
            List<Match> matches = new List<Match>();
            exact = 0;

            for (int i = 0; i < _results.Count; i++)
            {
                Candidate c = _results[i];
                uint v = ReadMemory(c.Region, c.Offset, c.Size);

                if (v == input)
                {
                    Match m = new Match();
                    m.C = c;
                    m.V = v;
                    matches.Add(m);
                    exact++;
                }
                else if (c.Locked)
                {
                    Match m = new Match();
                    m.C = c;
                    m.V = c.Value;
                    matches.Add(m);
                }
            }

            return matches;
        }

        private void ApplyMatches(List<Match> matches)
        {
            List<Candidate> keep = new List<Candidate>();
            for (int i = 0; i < matches.Count; i++)
            {
                Candidate c = matches[i].C;
                c.Previous = c.Value;
                c.Value = matches[i].V;
                keep.Add(c);
            }

            _results.Clear();
            _results.AddRange(keep);
            RefreshList();
        }

        private void FilterChanged()
        {
            List<Candidate> keep = new List<Candidate>();
            for (int i = 0; i < _results.Count; i++)
            {
                Candidate c = _results[i];
                uint v = ReadMemory(c.Region, c.Offset, c.Size);
                if (v != c.Previous || c.Locked)
                {
                    c.Previous = c.Value;
                    c.Value = v;
                    keep.Add(c);
                }
            }

            _results.Clear();
            _results.AddRange(keep);
            RefreshList();
        }

        private void ClearAll()
        {
            List<Candidate> keep = new List<Candidate>();
            for (int i = 0; i < _results.Count; i++)
            {
                Candidate c = _results[i];
                if (c.Locked || !string.IsNullOrEmpty(c.Note))
                {
                    keep.Add(c);
                }
                else
                {
                    RemoveLock(c);
                }
            }

            _results.Clear();
            _results.AddRange(keep);
            _regionBox.Enabled = true;
            _typeBox.Enabled = true;
            _hasLastInput = false;
            _lastInput = 0;
            _newSearchPending = true;
            RefreshList();

            if (keep.Count > 0)
            {
                _status.Text = string.Format("保留 {0} 条，可搜索新的数值", keep.Count);
            }
            else
            {
                _status.Text = "已清空";
            }
        }

        private void RefreshList()
        {
            _suppressCheck = true;
            _list.BeginUpdate();
            _list.Items.Clear();

            int n = Math.Min(_results.Count, MaxDisplay);
            for (int i = 0; i < n; i++)
            {
                Candidate c = _results[i];
                ListViewItem item = new ListViewItem("");
                item.SubItems.Add(string.Format("0x{0:X8}", c.Region.Address + c.Offset));
                item.SubItems.Add(c.Note == null ? "" : c.Note);
                item.SubItems.Add((c.Locked ? c.LockValue : c.Value).ToString());
                item.Tag = c;
                item.Checked = c.Locked;
                _list.Items.Add(item);
            }

            _list.EndUpdate();
            _suppressCheck = false;
            _status.Text = string.Format("候选 {0} 个（显示 {1}）", _results.Count, n);
        }

        private void OnItemChecked(object sender, ItemCheckedEventArgs e)
        {
            if (_suppressCheck) return;

            Candidate c = (Candidate)e.Item.Tag;
            if (c == null) return;

            c.Locked = e.Item.Checked;
            if (c.Locked)
            {
                c.LockValue = c.Value;

                LockEntry entry = FindLock(c);
                if (entry == null)
                {
                    entry = new LockEntry();
                    entry.Region = c.Region;
                    entry.Offset = c.Offset;
                    entry.Size = c.Size;
                    _locks.Add(entry);
                }
                entry.Value = c.LockValue;
                e.Item.SubItems[3].Text = c.LockValue.ToString();
                _status.Text = "已锁定 0x" + (c.Region.Address + c.Offset).ToString("X8");
            }
            else
            {
                RemoveLock(c);
                e.Item.SubItems[3].Text = c.Value.ToString();
                _status.Text = "已解锁 0x" + (c.Region.Address + c.Offset).ToString("X8");
            }
        }

        private void OnListClick(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;

            ListViewHitTestInfo hit = _list.HitTest(e.Location);
            if (hit.Item == null || hit.SubItem == null) return;

            int col = hit.Item.SubItems.IndexOf(hit.SubItem);
            if (col == 2 || col == 3)
            {
                BeginEdit(hit.Item, col);
            }
        }

        private void BeginEdit(ListViewItem item, int column)
        {
            EndEdit(true);

            _editItem = item;
            _editColumn = column;

            Candidate c = (Candidate)item.Tag;
            Rectangle bounds = item.SubItems[column].Bounds;

            _editor = new TextBox();
            _editor.Bounds = new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height);
            _editor.Font = _list.Font;
            _editor.Text = (column == 2)
                ? (c.Note == null ? "" : c.Note)
                : c.Value.ToString();
            _editor.KeyDown += EditorKeyDown;
            _editor.Leave += delegate { EndEdit(true); };
            _list.Controls.Add(_editor);
            _editor.Focus();
            _editor.SelectAll();
        }

        private void EndEdit(bool commit)
        {
            if (_editor == null) return;

            TextBox editor = _editor;
            ListViewItem item = _editItem;
            int column = _editColumn;

            _editor = null;
            _editItem = null;
            _editColumn = -1;

            string text = editor.Text;
            _list.Controls.Remove(editor);
            editor.Dispose();

            if (!commit || item == null) return;

            Candidate c = (Candidate)item.Tag;
            if (column == 2)
            {
                c.Note = text;
                item.SubItems[2].Text = text;
            }
            else if (column == 3)
            {
                uint value;
                if (!TryParse(text, out value))
                {
                    _status.Text = "数值无效";
                    return;
                }

                Write(c.Region, c.Offset, c.Size, value);
                c.Value = value;
                if (c.Locked)
                {
                    c.LockValue = value;
                    LockEntry entry = FindLock(c);
                    if (entry != null) entry.Value = value;
                }
                item.SubItems[3].Text = value.ToString();
            }
        }

        private void EditorKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                EndEdit(true);
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                EndEdit(false);
            }
        }

        private LockEntry FindLock(Candidate c)
        {
            for (int i = 0; i < _locks.Count; i++)
            {
                LockEntry e = _locks[i];
                if (e.Region == c.Region && e.Offset == c.Offset && e.Size == c.Size)
                {
                    return e;
                }
            }
            return null;
        }

        private void RemoveLock(Candidate c)
        {
            for (int i = _locks.Count - 1; i >= 0; i--)
            {
                LockEntry e = _locks[i];
                if (e.Region == c.Region && e.Offset == c.Offset && e.Size == c.Size)
                {
                    _locks.RemoveAt(i);
                }
            }
        }

        private void ApplyLocks()
        {
            for (int i = 0; i < _locks.Count; i++)
            {
                LockEntry e = _locks[i];
                Write(e.Region, e.Offset, e.Size, e.Value);
            }
        }

        private void SaveConfig()
        {
            string fileName = SaveManager.Sanitize(_gameName) + ".yxmod";
            string path = Path.Combine(_notesDir, fileName);
            WriteNotes(path);
        }

        private void SaveConfigAs()
        {
            string fileName = SaveManager.Sanitize(_gameName) + ".yxmod";

            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "另存为";
                dlg.Filter = "游侠修改备注|*.yxmod|所有文件|*.*";
                dlg.FileName = fileName;
                dlg.RestoreDirectory = true;

                if (!string.IsNullOrEmpty(_lastConfigDir) && Directory.Exists(_lastConfigDir))
                {
                    dlg.InitialDirectory = _lastConfigDir;
                }
                else if (!string.IsNullOrEmpty(_notesDir) && Directory.Exists(_notesDir))
                {
                    dlg.InitialDirectory = _notesDir;
                }

                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    WriteNotes(dlg.FileName);
                }
            }
        }

        private void WriteNotes(string path)
        {
            List<Candidate> entries = new List<Candidate>();
            for (int i = 0; i < _results.Count; i++)
            {
                Candidate c = _results[i];
                if (!string.IsNullOrEmpty(c.Note))
                {
                    entries.Add(c);
                }
            }

            if (entries.Count == 0)
            {
                _status.Text = "没有可保存的备注";
                return;
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# 游侠修改备注");
            sb.AppendLine("# game=" + _gameName);
            sb.AppendLine();

            for (int i = 0; i < entries.Count; i++)
            {
                Candidate c = entries[i];
                sb.AppendLine(string.Format("[0x{0:X8}]", c.Region.Address + c.Offset));
                sb.AppendLine("size=" + c.Size);
                sb.AppendLine("note=" + c.Note);
                sb.AppendLine();
            }

            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            }
            catch (Exception ex)
            {
                try
                {
                    File.AppendAllText(
                        Path.Combine(_notesDir, "write-error.log"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n" +
                        "path=" + path + "\r\n" +
                        ex.ToString() + "\r\n\r\n",
                        Encoding.UTF8);
                }
                catch
                {
                }

                if (ex is UnauthorizedAccessException)
                {
                    MessageBox.Show(
                        "这个位置没有写入权限：\r\n" + path +
                        "\r\n\r\n详细信息已写入 notes\\write-error.log。\r\n\r\n“保存备注”默认写到：\r\n" + _notesDir,
                        "保存失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else
                {
                    MessageBox.Show(
                        "保存失败：" + ex.Message +
                        "\r\n\r\n详细信息已写入 notes\\write-error.log。",
                        "保存失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                return;
            }

            _lastConfigDir = Path.GetDirectoryName(path);
            _status.Text = string.Format("已保存 {0} 条备注到 {1}", entries.Count, path);
        }

        private void LoadConfig()
        {
            OpenFileDialog dlg = new OpenFileDialog();
            dlg.Filter = "游侠修改备注|*.yxmod|所有文件|*.*";
            dlg.FileName = SaveManager.Sanitize(_gameName) + ".yxmod";
            if (!string.IsNullOrEmpty(_lastConfigDir) && Directory.Exists(_lastConfigDir))
            {
                dlg.InitialDirectory = _lastConfigDir;
            }
            else if (!string.IsNullOrEmpty(_notesDir) && Directory.Exists(_notesDir))
            {
                dlg.InitialDirectory = _notesDir;
            }
            else if (!string.IsNullOrEmpty(_romPath))
            {
                dlg.InitialDirectory = Path.GetDirectoryName(_romPath);
            }

            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            string[] lines;
            try
            {
                lines = File.ReadAllLines(dlg.FileName, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                MessageBox.Show("读取失败：" + ex.Message, "载入备注", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            List<Candidate> loaded = new List<Candidate>();
            _locks.Clear();

            uint address = 0;
            int size = 2;
            string note = "";
            bool hasEntry = false;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;

                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    if (hasEntry)
                    {
                        AddLoaded(loaded, address, size, note);
                    }

                    string inner = line.Substring(1, line.Length - 2).Trim();
                    address = ParseAddress(inner);
                    size = 2;
                    note = "";
                    hasEntry = true;
                }
                else
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;

                    string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                    string val = line.Substring(eq + 1).Trim();

                    if (key == "size")
                    {
                        int.TryParse(val, out size);
                    }
                    else if (key == "note")
                    {
                        note = val;
                    }
                }
            }

            if (hasEntry)
            {
                AddLoaded(loaded, address, size, note);
            }

            _results.Clear();
            _results.AddRange(loaded);
            _regionBox.Enabled = true;
            _typeBox.Enabled = true;
            _newSearchPending = true;
            _hasLastInput = false;
            _lastInput = 0;
            _lastConfigDir = Path.GetDirectoryName(dlg.FileName);
            RefreshList();
            _status.Text = string.Format("已载入 {0} 条备注", loaded.Count);
        }

        private void AddLoaded(List<Candidate> list, uint address, int size, string note)
        {
            if (size != 1 && size != 2 && size != 4) size = 2;

            MemoryRegion region = FindRegion(address);
            if (region == null) return;

            int offset = (int)(address - region.Address);
            if (offset < 0 || offset + size > region.Length) return;

            uint current = ReadMemory(region, offset, size);

            Candidate c = new Candidate();
            c.Region = region;
            c.Offset = offset;
            c.Size = size;
            c.Note = note;
            c.Value = current;
            c.Previous = current;
            c.Locked = false;

            list.Add(c);
        }

        private MemoryRegion FindRegion(uint address)
        {
            for (int i = 0; i < _regions.Length; i++)
            {
                MemoryRegion r = _regions[i];
                if (address >= r.Address && address < r.Address + (uint)r.Length)
                {
                    return r;
                }
            }
            return null;
        }

        private static uint ParseAddress(string text)
        {
            text = text.Trim();
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                text = text.Substring(2);
            }

            uint value;
            uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
            return value;
        }

        private static uint Read(byte[] buffer, int offset, int size)
        {
            uint v = 0;
            for (int i = 0; i < size; i++)
            {
                v |= (uint)buffer[offset + i] << (8 * i);
            }
            return v;
        }

        private static uint ReadMemory(MemoryRegion region, int offset, int size)
        {
            IntPtr p = new IntPtr((long)region.Pointer + offset);
            uint v = 0;
            for (int i = 0; i < size; i++)
            {
                v |= (uint)Marshal.ReadByte(p, i) << (8 * i);
            }
            return v;
        }

        private static void Write(MemoryRegion region, int offset, int size, uint value)
        {
            IntPtr p = new IntPtr((long)region.Pointer + offset);
            for (int i = 0; i < size; i++)
            {
                Marshal.WriteByte(p, i, (byte)((value >> (8 * i)) & 0xFF));
            }
        }

        private static bool TryParse(string text, out uint value)
        {
            text = (text == null) ? "" : text.Trim();
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                return uint.TryParse(text.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
            }
            return uint.TryParse(text, out value);
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            _setPaused(true);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _lockTimer.Stop();
            _setPaused(false);
            base.OnFormClosed(e);
        }
    }

    internal sealed class NewSearchPromptForm : Form
    {
        public bool AsNewSearch;

        public NewSearchPromptForm(string message)
        {
            Text = "未找到结果";
            ClientSize = new Size(480, 200);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            Font = new Font("Microsoft YaHei", 9f);

            Label lbl = new Label();
            lbl.Text = message;
            lbl.SetBounds(16, 16, 448, 110);
            Controls.Add(lbl);

            Button btnNew = new Button();
            btnNew.Text = "作为新搜索";
            btnNew.SetBounds(260, 146, 120, 32);
            btnNew.Click += delegate
            {
                AsNewSearch = true;
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(btnNew);

            Button btnBack = new Button();
            btnBack.Text = "返回上一步";
            btnBack.SetBounds(120, 146, 120, 32);
            btnBack.Click += delegate
            {
                AsNewSearch = false;
                DialogResult = DialogResult.Cancel;
                Close();
            };
            Controls.Add(btnBack);

            AcceptButton = btnNew;
            CancelButton = btnBack;
            Dpi.ScaleForm(this);
        }
    }

    internal sealed class SavePathForm : Form
    {
        public string PathValue;

        private readonly TextBox _path;
        private readonly string _fileName;

        public SavePathForm(string initialPath, string fileName)
        {
            _fileName = fileName;

            Text = "另存为";
            ClientSize = new Size(560, 170);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            Font = new Font("Microsoft YaHei", 9f);

            Label lbl = new Label();
            lbl.Text = "保存到（完整路径）：";
            lbl.SetBounds(16, 16, 200, 22);
            Controls.Add(lbl);

            _path = new TextBox();
            _path.Text = initialPath;
            _path.SetBounds(16, 42, 528, 24);
            Controls.Add(_path);

            Button btnBrowse = new Button();
            btnBrowse.Text = "浏览…";
            btnBrowse.SetBounds(16, 84, 90, 30);
            btnBrowse.Click += delegate
            {
                using (FolderBrowserDialog fb = new FolderBrowserDialog())
                {
                    fb.Description = "选择保存文件夹";
                    try
                    {
                        if (!string.IsNullOrEmpty(_path.Text))
                        {
                            fb.SelectedPath = Path.GetDirectoryName(_path.Text);
                        }
                    }
                    catch
                    {
                    }

                    if (fb.ShowDialog(this) == DialogResult.OK)
                    {
                        _path.Text = Path.Combine(fb.SelectedPath, _fileName);
                    }
                }
            };
            Controls.Add(btnBrowse);

            Button btnOk = new Button();
            btnOk.Text = "保存";
            btnOk.SetBounds(344, 126, 90, 30);
            btnOk.Click += delegate
            {
                string p = _path.Text.Trim();
                if (p.Length == 0)
                {
                    MessageBox.Show("请输入完整路径。", "另存为", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                PathValue = p;
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(btnOk);

            Button btnCancel = new Button();
            btnCancel.Text = "取消";
            btnCancel.SetBounds(444, 126, 90, 30);
            btnCancel.DialogResult = DialogResult.Cancel;
            Controls.Add(btnCancel);

            AcceptButton = btnOk;
            CancelButton = btnCancel;
            Dpi.ScaleForm(this);
        }
    }
}
