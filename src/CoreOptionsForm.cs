using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 专业核心选项：按“核心上报的选项 + 推断分组”排成可滚动表格，顶部可搜索。
    /// 所有尺寸按 Dpi.Factor 显式缩放；不依赖 WinForms 自动缩放，避免 300% DPI 下文字把控件撑破。
    /// </summary>
    internal sealed class CoreOptionsForm : Form
    {
        private readonly string _tabId;
        private readonly string _corePath;
        private readonly List<CoreOptionDef> _defs;
        private readonly Dictionary<string, Control> _editors = new Dictionary<string, Control>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Panel _panel = new Panel();
        private readonly TextBox _search = new TextBox();
        private readonly Label _count = new Label();
        private readonly ToolTip _tip = new ToolTip();
        private readonly float _scale;

        private int S(int v) { return (int)Math.Round(v * _scale); }

        public CoreOptionsForm(string tabId, string corePath, string title)
        {
            _tabId = tabId ?? "";
            _corePath = corePath ?? "";

            float f = Dpi.Factor;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            f = Math.Min(f, (float)(wa.Width - 40) / 1080f);
            f = Math.Min(f, (float)(wa.Height - 80) / 720f);
            _scale = Math.Max(1f, f);

            AutoScaleMode = AutoScaleMode.None;
            Text = "专业核心选项 - " + (title ?? _tabId);
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(S(1080), S(720));
            MinimumSize = new Size(S(900), S(600));
            MinimizeBox = false;
            ShowInTaskbar = false;
            Font = new Font("Microsoft YaHei UI", 9f);

            Label tip = new Label();
            tip.SetBounds(S(12), S(10), S(1050), S(34));
            tip.ForeColor = Color.FromArgb(70, 76, 86);
            tip.Text = "核心自己暴露的完整选项；只保存与默认不同的覆盖值，点“保存”后下次载入 ROM 生效。";
            Controls.Add(tip);

            Label lblSearch = new Label();
            lblSearch.Text = "搜索";
            lblSearch.SetBounds(S(12), S(52), S(40), S(22));
            Controls.Add(lblSearch);
            _search.SetBounds(S(56), S(50), S(320), S(24));
            _search.TextChanged += delegate { Rebuild(); };
            Controls.Add(_search);
            _count.SetBounds(S(390), S(52), S(320), S(22));
            _count.ForeColor = Color.FromArgb(90, 94, 102);
            Controls.Add(_count);

            _panel.SetBounds(S(12), S(84), S(1056), S(570));
            _panel.AutoScroll = true;
            _panel.BorderStyle = BorderStyle.FixedSingle;
            Controls.Add(_panel);

            Button reset = new Button { Text = "恢复核心默认", Bounds = new Rectangle(S(660), S(670), S(140), S(30)) };
            reset.Click += delegate
            {
                if (MessageBox.Show(this, "清空本机种的全部专业覆盖，恢复核心默认？", "专业核心选项",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                CoreOptionStore.Save(_tabId, new Dictionary<string, string>());
                _values.Clear();
                Rebuild();
            };
            Controls.Add(reset);
            Button save = new Button { Text = "保存", Bounds = new Rectangle(S(810), S(670), S(90), S(30)) };
            save.Click += delegate { SaveAndClose(); };
            Controls.Add(save);
            Button cancel = new Button { Text = "取消", Bounds = new Rectangle(S(910), S(670), S(90), S(30)), DialogResult = DialogResult.Cancel };
            Controls.Add(cancel);
            AcceptButton = save;
            CancelButton = cancel;

            _defs = LibretroCore.ProbeCoreOptions(_corePath);
            foreach (var kv in CoreOptionStore.Load(_tabId)) _values[kv.Key] = kv.Value;
            Rebuild();
            if (_defs.Count == 0)
            {
                /* 游戏运行中不再同进程加载同一个核心（会把正在跑的游戏弄崩），
                   所以这时可能读不到选项——给用户一个明确解释，而不是一片空白。 */
                Label hint = new Label();
                hint.SetBounds(S(12), S(88), S(1040), S(44));
                hint.ForeColor = Color.FromArgb(150, 60, 60);
                hint.Text = "没有读到这个核心的选项。游戏运行中不会另加载一份同名核心（会破坏正在运行的游戏）；"
                    + "多数核心退出游戏后可读，但 melonDS DS 等核心只在载入游戏后才上报选项——"
                    + "请载入该机种游戏并保持运行，再打开这个窗口。";
                Controls.Add(hint);
                hint.BringToFront();
            }
        }

        private static string CategoryOf(CoreOptionDef d)
        {
            if (!string.IsNullOrEmpty(d.Category)) return d.Category;
            string k = (d.Key + " " + d.Desc).ToLowerInvariant();
            if (Has(k, "save", "memory", "card", "sram", "battery", "rtc", "memstick", "cache", "iso", "disk"))
                return "存储";
            if (Has(k, "cpu", "clock", "jit", "recompiler", "timing", "speed", "thread", "processor"))
                return "CPU / 性能";
            if (Has(k, "audio", "sound", "volume", "reverb", "music", "latency", "buffer"))
                return "声音";
            if (Has(k, "input", "controller", "button", "analog", "joy", "rumble", "turbo", "pad"))
                return "输入";
            if (Has(k, "resolution", "render", "video", "texture", "filter", "shader", "frame",
                "palette", "overscan", "crop", "aspect", "scale", "dither", "vsync", "fps", "backend"))
                return "画面";
            return "其他";
        }

        private static bool Has(string text, params string[] words)
        {
            foreach (string w in words) if (text.Contains(w)) return true;
            return false;
        }

        private void Rebuild()
        {
            CollectVisible();
            _panel.SuspendLayout();
            _panel.Controls.Clear();
            _editors.Clear();
            string filter = (_search.Text ?? "").Trim();
            string filterLower = filter.ToLowerInvariant();

            var groups = new Dictionary<string, List<CoreOptionDef>>(StringComparer.Ordinal);
            var order = new List<string>();
            foreach (CoreOptionDef d in _defs)
            {
                string hay = (d.Desc + " " + d.Key + " " + CategoryOf(d) + " " + CoreOptionText.OptionZh(d) + " " + CoreOptionText.OptionNote(d)).ToLowerInvariant();
                if (filterLower.Length > 0 && !hay.Contains(filterLower)) continue;
                string cat = CategoryOf(d);
                List<CoreOptionDef> list;
                if (!groups.TryGetValue(cat, out list))
                {
                    list = new List<CoreOptionDef>();
                    groups[cat] = list;
                    order.Add(cat);
                }
                list.Add(d);
            }

            string[] preferred = { "CPU / 性能", "画面", "声音", "输入", "存储", "其他" };
            var ordered = new List<string>();
            foreach (string cat in preferred) if (groups.ContainsKey(cat)) ordered.Add(cat);
            foreach (string cat in order) if (!ordered.Contains(cat)) ordered.Add(cat);

            int y = S(8);
            int shown = 0;
            foreach (string cat in ordered)
            {
                Label h = new Label();
                h.Text = cat;
                h.Font = new Font(Font, FontStyle.Bold);
                h.ForeColor = Color.FromArgb(40, 74, 120);
                h.SetBounds(S(10), y, S(1000), S(24));
                _panel.Controls.Add(h);
                y += S(29);
                foreach (CoreOptionDef d in groups[cat])
                {
                    AddRow(d, ref y);
                    shown++;
                }
            }
            _panel.AutoScrollMinSize = new Size(0, y + S(10));
            _count.Text = "显示 " + shown + " / 共 " + _defs.Count + " 项";
            _panel.ResumeLayout();
        }

        private void AddRow(CoreOptionDef d, ref int y)
        {
            Label l = new Label();
            l.Text = d.Desc;
            l.AutoEllipsis = true;
            l.SetBounds(S(20), y, S(560), S(22));
            if (!string.IsNullOrEmpty(d.Info)) _tip.SetToolTip(l, d.Info);
            _panel.Controls.Add(l);

            Label zh = new Label();
            zh.Text = "（中文：" + CoreOptionText.OptionZh(d) + "；说明：" + CoreOptionText.OptionNote(d) + "）";
            zh.AutoEllipsis = true;
            zh.Font = new Font(Font.FontFamily, Math.Max(7f, Font.Size - 1f), FontStyle.Regular);
            zh.ForeColor = Color.FromArgb(90, 94, 102);
            zh.SetBounds(S(30), y + S(22), S(550), S(20));
            _tip.SetToolTip(zh, zh.Text);
            _panel.Controls.Add(zh);

            string value;
            if (!_values.TryGetValue(d.Key, out value)) value = d.DefaultValue;
            Control editor;
            if (d.Values.Count > 0)
            {
                ComboBox cb = new ComboBox();
                cb.DropDownStyle = ComboBoxStyle.DropDownList;
                cb.SetBounds(S(580), y + S(6), S(430), S(28));
                int sel = 0;
                for (int i = 0; i < d.Values.Count; i++)
                {
                    string key = d.Values[i].Key;
                    string label = d.Values[i].Value;
                    if (string.IsNullOrEmpty(label)) label = key;
                    cb.Items.Add((string.Equals(label, key, StringComparison.Ordinal) ? key : label + "  —  " + key) + "（" + CoreOptionText.ValueZh(d, key, label) + "）");
                    if (string.Equals(key, value, StringComparison.Ordinal)) sel = i;
                }
                cb.SelectedIndex = Math.Max(0, Math.Min(sel, cb.Items.Count - 1));
                int need = cb.Width;
                foreach (object it in cb.Items)
                {
                    int w = TextRenderer.MeasureText(it.ToString(), cb.Font).Width + S(30);
                    if (w > need) need = w;
                }
                cb.DropDownWidth = Math.Max(cb.Width, Math.Min(S(820), need));
                editor = cb;
            }
            else
            {
                TextBox tb = new TextBox();
                tb.SetBounds(S(580), y + S(6), S(430), S(28));
                tb.Text = value ?? "";
                editor = tb;
            }
            if (!string.IsNullOrEmpty(d.Info)) _tip.SetToolTip(editor, d.Info);
            _panel.Controls.Add(editor);
            _editors[d.Key] = editor;
            y += S(56);
        }

        private void CollectVisible()
        {
            foreach (CoreOptionDef d in _defs)
            {
                Control c;
                if (!_editors.TryGetValue(d.Key, out c)) continue;
                ComboBox cb = c as ComboBox;
                if (cb != null)
                {
                    if (cb.SelectedIndex >= 0 && cb.SelectedIndex < d.Values.Count)
                        _values[d.Key] = d.Values[cb.SelectedIndex].Key;
                }
                else
                {
                    TextBox tb = c as TextBox;
                    if (tb != null) _values[d.Key] = tb.Text;
                }
            }
        }

        private void SaveAndClose()
        {
            CollectVisible();
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (CoreOptionDef d in _defs)
            {
                string value;
                if (!_values.TryGetValue(d.Key, out value)) continue;
                /* PCE 手柄类型例外：核心默认是 2 Buttons，前端默认会下发 6 Buttons；
                   用户若在这里明确选回 2 Buttons（等于核心默认值），也要存下来，
                   否则 ApplyPlatformOptions 会再次改成 6 Buttons，用户的选择被吞掉。 */
                bool alwaysPersist = d.Key.StartsWith("pce_default_joypad_type_", StringComparison.Ordinal);
                if (alwaysPersist || !string.Equals(value, d.DefaultValue, StringComparison.Ordinal))
                    map[d.Key] = value;
            }
            CoreOptionStore.Save(_tabId, map);
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
