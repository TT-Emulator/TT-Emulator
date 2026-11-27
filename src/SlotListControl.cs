using System;
using System.Drawing;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 即时存档 / 读档的下拉面板：每页最多 10 个槽位，超过后出现竖向滚动条，
    /// 底部固定一行“新增栏位”（最多 30 个）。
    /// </summary>
    internal sealed class SlotListControl : Control
    {
        private const int MaxRows = StateSlotFile.MaxSlotsPerPage;

        private static int RowHeight { get { return Dpi.S(30); } }
        private static int AddHeight { get { return Dpi.S(36); } }
        private static int Pad { get { return Dpi.S(4); } }
        private static int ListWidth { get { return Dpi.S(292); } }

        private static readonly Color TextColor = Color.FromArgb(32, 32, 32);
        private static readonly Color DisabledColor = Color.FromArgb(160, 160, 160);
        private static readonly Color AccentColor = Color.FromArgb(0, 120, 215);
        private static readonly Color AddColor = Color.FromArgb(0, 102, 204);
        private static readonly Color SeparatorColor = Color.FromArgb(225, 225, 225);
        private static readonly Color AddHoverColor = Color.FromArgb(232, 242, 252);

        private StateSlotFile _store;
        private bool _loadMode;
        private int _currentSlot;
        private int _hover; // 0 = 无，1..Capacity = 槽位，-1 = 新增栏位
        private VScrollBar _scroll;
        private bool _needScroll;
        private Font _font;
        private Font _addFont;

        public event Action<int> SlotChosen;
        public event Action AddChosen;

        public SlotListControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.White;
            _font = new Font("Microsoft YaHei", 9f);
            _addFont = new Font("Microsoft YaHei", 9f, FontStyle.Bold);

            _scroll = new VScrollBar();
            _scroll.Visible = false;
            _scroll.TabStop = false;
            _scroll.Width = Dpi.S(17);
            _scroll.SmallChange = 1;
            _scroll.ValueChanged += delegate { Invalidate(); };
            Controls.Add(_scroll);
        }

        public void Configure(StateSlotFile store, bool loadMode, int currentSlot)
        {
            _store = store;
            _loadMode = loadMode;
            _currentSlot = currentSlot;
            _hover = 0;
            LayoutRows();
            EnsureCurrentVisible();
            Invalidate();
        }

        private void EnsureCurrentVisible()
        {
            if (!_needScroll || _store == null) return;

            int rows = RowCount;
            int first = _scroll.Value;
            int maxTop = Math.Max(0, _store.Capacity - MaxRows);

            int target = first;
            if (_currentSlot > first + rows) target = _currentSlot - rows;
            else if (_currentSlot <= first) target = _currentSlot - 1;

            if (target < 0) target = 0;
            if (target > maxTop) target = maxTop;
            if (target != _scroll.Value) _scroll.Value = target;
        }

        public void ScrollToBottom()
        {
            if (_needScroll && _store != null)
            {
                int max = Math.Max(0, _store.Capacity - MaxRows);
                _scroll.Value = max;
            }
        }

        private int RowCount
        {
            get
            {
                int cap = _store == null ? 0 : _store.Capacity;
                return Math.Min(MaxRows, Math.Max(1, cap));
            }
        }

        private void LayoutRows()
        {
            int cap = _store == null ? 0 : _store.Capacity;
            int rows = RowCount;
            bool needScroll = cap > MaxRows;

            int width = ListWidth + (needScroll ? _scroll.Width : 0);
            int listHeight = rows * RowHeight;
            int height = Pad * 2 + listHeight + AddHeight;

            _needScroll = needScroll;
            _scroll.Visible = needScroll;

            Size newSize = new Size(width, height);
            if (Size != newSize)
            {
                Size = newSize;
            }

            if (needScroll)
            {
                _scroll.Bounds = new Rectangle(width - _scroll.Width, Pad, _scroll.Width, listHeight);
                _scroll.Minimum = 0;
                _scroll.Maximum = Math.Max(0, cap - 1);
                _scroll.LargeChange = MaxRows;
                _scroll.SmallChange = 1;
                int maxTop = Math.Max(0, cap - MaxRows);
                if (_scroll.Value > maxTop) _scroll.Value = maxTop;
            }

            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);

            int cap = _store == null ? 0 : _store.Capacity;
            int rows = RowCount;
            int first = _needScroll ? _scroll.Value : 0;
            int listWidth = ClientSize.Width - (_needScroll ? _scroll.Width : 0) - Pad * 2;

            for (int i = 0; i < rows; i++)
            {
                int slot = first + i + 1;
                if (slot > cap) break;

                Rectangle row = new Rectangle(Pad, Pad + i * RowHeight, listWidth, RowHeight);
                bool has = _store != null && _store.HasSlot(slot);
                bool enabled = !_loadMode || has;
                DrawSlotRow(e.Graphics, row, slot, has, enabled, _hover == slot && enabled);
            }

            int addTop = Pad + rows * RowHeight;
            using (Pen p = new Pen(SeparatorColor))
            {
                e.Graphics.DrawLine(p, Pad, addTop, ClientSize.Width - Pad, addTop);
            }

            bool canAdd = CanAdd;
            Rectangle addRect = new Rectangle(Pad, addTop + 1, ClientSize.Width - Pad * 2, AddHeight - 2);

            if (_hover == -1 && canAdd)
            {
                using (SolidBrush b = new SolidBrush(AddHoverColor))
                {
                    e.Graphics.FillRectangle(b, addRect);
                }
            }

            string text = canAdd
                ? "+  新增栏位（最多 " + StateSlotFile.MaxCapacity + " 个）"
                : "已达到上限（" + StateSlotFile.MaxCapacity + " 个栏位）";
            Color color = canAdd ? AddColor : DisabledColor;
            Rectangle textRect = new Rectangle(addRect.X + Dpi.S(10), addRect.Y, addRect.Width - Dpi.S(14), addRect.Height);
            TextRenderer.DrawText(e.Graphics, text, _addFont, textRect, color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis);
        }

        private void DrawSlotRow(Graphics g, Rectangle row, int slot, bool has, bool enabled, bool hot)
        {
            Color textColor = enabled ? TextColor : DisabledColor;
            Color markerColor = enabled ? AccentColor : DisabledColor;

            if (hot)
            {
                using (SolidBrush b = new SolidBrush(SystemColors.MenuHighlight))
                {
                    g.FillRectangle(b, row);
                }
                textColor = Color.White;
                markerColor = Color.White;
            }

            bool current = (slot == _currentSlot);
            if (current)
            {
                Rectangle marker = new Rectangle(row.X + Dpi.S(8), row.Y, Dpi.S(16), row.Height);
                TextRenderer.DrawText(g, "●", _font, marker, markerColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }

            Rectangle nameRect = new Rectangle(row.X + Dpi.S(26), row.Y, row.Width - Dpi.S(110), row.Height);
            TextRenderer.DrawText(g, "槽位 " + slot, _font, nameRect, textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

            string status = has ? _store.GetSlotTime(slot).ToString("MM-dd HH:mm") : "空";
            Rectangle statusRect = new Rectangle(row.Right - Dpi.S(96), row.Y, Dpi.S(88), row.Height);
            TextRenderer.DrawText(g, status, _font, statusRect,
                hot ? Color.White : (has ? Color.FromArgb(110, 110, 110) : DisabledColor),
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }

        private int HitTest(Point pt)
        {
            int cap = _store == null ? 0 : _store.Capacity;
            int rows = RowCount;
            int first = _needScroll ? _scroll.Value : 0;
            int listWidth = ClientSize.Width - (_needScroll ? _scroll.Width : 0) - Pad * 2;

            int listTop = Pad;
            int listBottom = Pad + rows * RowHeight;
            if (pt.Y >= listTop && pt.Y < listBottom)
            {
                if (pt.X < Pad || pt.X >= Pad + listWidth) return 0; // 滚动条区域不选槽位
                int index = (pt.Y - listTop) / RowHeight;
                int slot = first + index + 1;
                if (slot <= cap) return slot;
                return 0;
            }

            int addTop = listBottom + 1;
            if (pt.Y >= addTop && pt.Y < addTop + AddHeight) return -1;
            return 0;
        }

        private bool CanAdd
        {
            get { return _store != null && _store.Capacity < StateSlotFile.MaxCapacity; }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            int hit = HitTest(e.Location);
            bool clickable = (hit == -1 && CanAdd) ||
                             (hit > 0 && (!_loadMode || (_store != null && _store.HasSlot(hit))));

            Cursor = clickable ? Cursors.Hand : Cursors.Default;

            if (hit != _hover)
            {
                _hover = hit;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != 0)
            {
                _hover = 0;
                Invalidate();
            }
            Cursor = Cursors.Default;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;

            int hit = HitTest(e.Location);
            if (hit == -1)
            {
                if (CanAdd && AddChosen != null) AddChosen();
                return;
            }

            if (hit > 0 && (!_loadMode || (_store != null && _store.HasSlot(hit))))
            {
                if (SlotChosen != null) SlotChosen(hit);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (_needScroll)
            {
                int maxTop = Math.Max(0, _scroll.Maximum - _scroll.LargeChange + 1);
                int value = _scroll.Value - Math.Sign(e.Delta);
                if (value < 0) value = 0;
                if (value > maxTop) value = maxTop;
                _scroll.Value = value;
                return;
            }

            base.OnMouseWheel(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_font != null) _font.Dispose();
                if (_addFont != null) _addFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal static class SlotMenu
    {
        public static ToolStripDropDown Create(SlotListControl list, bool loadMode,
                                               Action<int> picked, Action addRequested)
        {
            ToolStripControlHost host = new ToolStripControlHost(list);
            host.AutoSize = false;
            host.Margin = Padding.Empty;
            host.Padding = Padding.Empty;
            host.Size = list.Size;

            ToolStripDropDown drop = new ToolStripDropDown();
            drop.Padding = Padding.Empty;
            drop.AutoSize = true;
            drop.Items.Add(host);

            list.SlotChosen += delegate(int slot)
            {
                drop.Close();
                if (picked != null) picked(slot);
            };

            list.AddChosen += delegate
            {
                if (addRequested != null) addRequested();
            };

            list.SizeChanged += delegate
            {
                host.Size = list.Size;
                drop.PerformLayout();
            };

            drop.Opening += delegate
            {
                host.Size = list.Size;
                drop.PerformLayout();
            };

            return drop;
        }
    }
}
