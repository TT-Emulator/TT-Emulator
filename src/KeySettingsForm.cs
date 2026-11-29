using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 按键设置：系统键位 + 每个有核心的机种一页。
    /// 机种页里同时有“键盘按键”和“手柄映射”两块，各机种互不影响。
    /// </summary>
    internal sealed class KeySettingsForm : Form
    {
        private readonly KeyBindingConfig _system;
        private readonly List<string> _platformIds = new List<string>();
        private readonly Dictionary<string, KeyBindingConfig> _platformKeys =
            new Dictionary<string, KeyBindingConfig>(StringComparer.Ordinal);
        private readonly Dictionary<string, KeyBindingConfig> _platformKeys2 =
            new Dictionary<string, KeyBindingConfig>(StringComparer.Ordinal);
        private readonly Dictionary<string, GamepadMapping> _platformPads =
            new Dictionary<string, GamepadMapping>(StringComparer.Ordinal);
        private readonly Dictionary<string, GamepadMapping> _platformPads2 =
            new Dictionary<string, GamepadMapping>(StringComparer.Ordinal);
        private readonly Dictionary<TabPage, int> _pagePlayer = new Dictionary<TabPage, int>();

        private Panel _nav;
        private TabControl _tabs;
        private readonly List<SettingsNavButton> _navButtons = new List<SettingsNavButton>();

        private string _capturing;
        private KeyBindingConfig _captureConfig;

        private string _capturingPad;
        private GamepadMapping _capturePadMap;
        private TabPage _capturePadPage;
        private int _capturePadIndex;
        private Timer _padTimer;
        private Timer _stickTimer;
        private int _pad1Index;
        private int _pad2Index;
        private readonly HashSet<GamepadInput> _padStartDown = new HashSet<GamepadInput>();

        public KeyBindingConfig ResultSystem { get { return _system; } }
        public Dictionary<string, KeyBindingConfig> ResultPlatformKeys { get { return _platformKeys; } }
        public Dictionary<string, KeyBindingConfig> ResultPlatformKeys2 { get { return _platformKeys2; } }
        public Dictionary<string, GamepadMapping> ResultPlatformPads { get { return _platformPads; } }
        public Dictionary<string, GamepadMapping> ResultPlatformPads2 { get { return _platformPads2; } }

        internal TabControl Tabs { get { return _tabs; } }
        internal int TabCount { get { return _tabs == null ? 0 : _tabs.TabPages.Count; } }

        public KeySettingsForm(KeyBindingConfig system,
            Dictionary<string, KeyBindingConfig> platformKeys,
            Dictionary<string, GamepadMapping> platformGamepads,
            Dictionary<string, KeyBindingConfig> platformKeys2 = null,
            Dictionary<string, GamepadMapping> platformGamepads2 = null,
            int pad1Index = 0, int pad2Index = 1)
        {
            _system = system == null ? KeyBindingConfig.CreateDefault() : system.Clone();
            _pad1Index = Math.Max(0, Math.Min(3, pad1Index));
            _pad2Index = Math.Max(0, Math.Min(3, pad2Index));

            foreach (PlatformDef def in PlatformRegistry.Platforms)
            {
                if (!def.Supported || !CoreRegistry.HasCore(def.Id)) continue;
                KeyBindingConfig kc;
                if (platformKeys == null || !platformKeys.TryGetValue(def.Id, out kc) || kc == null)
                {
                    kc = KeyBindingConfig.CreateDefaultFor(def.Id);
                }
                GamepadMapping gm;
                if (platformGamepads == null || !platformGamepads.TryGetValue(def.Id, out gm) || gm == null)
                {
                    gm = GamepadMapping.CreateDefaultFor(def.Id);
                }
                _platformIds.Add(def.Id);
                _platformKeys[def.Id] = kc.Clone();
                _platformPads[def.Id] = gm.Clone();

                if (Actions.SupportsTwoPlayers(def.Id))
                {
                    KeyBindingConfig kc2;
                    if (platformKeys2 == null || !platformKeys2.TryGetValue(def.Id, out kc2) || kc2 == null)
                    {
                        kc2 = KeyBindingConfig.CreateDefaultFor(def.Id, 2);
                    }
                    GamepadMapping gm2;
                    if (platformGamepads2 == null || !platformGamepads2.TryGetValue(def.Id, out gm2) || gm2 == null)
                    {
                        gm2 = GamepadMapping.CreateDefaultFor(def.Id);
                    }
                    _platformKeys2[def.Id] = kc2.Clone();
                    _platformPads2[def.Id] = gm2.Clone();
                }
            }

            Text = "按键设置";
            ClientSize = new Size(1100, 680);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            BackColor = SystemColors.Control;
            Font = new Font("Microsoft YaHei", 9f);

            _tabs = new TabControl();
            _tabs.SetBounds(372, 8, 700, 600);
            _tabs.Appearance = TabAppearance.FlatButtons;
            _tabs.ItemSize = new Size(0, 1);
            _tabs.SizeMode = TabSizeMode.Fixed;
            _tabs.Multiline = false;
            _tabs.SelectedIndexChanged += delegate { UpdateNavSelection(); RefreshPage(CurrentPage); };
            Controls.Add(_tabs);

            BuildPages();
            if (_tabs.TabCount > 0) _tabs.SelectedIndex = 0;
            BuildNav();

            _padTimer = new Timer();
            _padTimer.Interval = 50;
            _padTimer.Tick += PadTimerTick;

            /* 摇杆检测：只要窗口开着就轮询，不要求 RetroTool 主窗口有焦点。 */
            _stickTimer = new Timer();
            _stickTimer.Interval = 50;
            _stickTimer.Tick += StickTimerTick;
            _stickTimer.Start();

            Button btnOk = new Button();
            btnOk.Text = "确定";
            btnOk.SetBounds(892, 620, 84, 32);
            btnOk.Click += delegate
            {
                CommitCaptures();
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(btnOk);

            Button btnCancel = new Button();
            btnCancel.Text = "取消";
            btnCancel.SetBounds(986, 620, 84, 32);
            btnCancel.DialogResult = DialogResult.Cancel;
            Controls.Add(btnCancel);
            AcceptButton = btnOk;
            CancelButton = btnCancel;

            Dpi.ScaleForm(this);
            if (_tabs.TabCount > 0) _tabs.SelectedIndex = 0;
            RefreshPage(CurrentPage);
            UpdateNavSelection();
        }

        // ---------------------------------------------------------------- 页面

        private void BuildPages()
        {
            TabPage sys = new TabPage("系统键位");
            sys.Tag = PlatformRegistry.GeneralId;
            BuildPage(sys, withPad: false);
            _tabs.TabPages.Add(sys);

            foreach (string id in _platformIds)
            {
                PlatformDef def = PlatformRegistry.Find(id);
                TabPage page = new TabPage(def == null ? id : def.Label);
                page.Tag = id;
                BuildPage(page, withPad: true);
                _tabs.TabPages.Add(page);
            }
        }

        private void BuildPage(TabPage page, bool withPad)
        {
            int keyListHeight = withPad ? 280 : 430;
            bool analog = withPad && IsAnalogPage((string)page.Tag);

            ListBox keys = new ListBox();
            keys.Name = "keyList";
            keys.SetBounds(16, 16, 420, keyListHeight);
            keys.IntegralHeight = false;
            keys.Font = new Font("Microsoft YaHei", 10.5f);
            keys.SelectedIndexChanged += delegate { UpdateCurrent(); };
            page.Controls.Add(keys);

            Label current = new Label();
            current.Name = "keyCurrent";
            current.SetBounds(16, 16 + keyListHeight + 6, 420, 24);
            page.Controls.Add(current);

            Label hint = new Label();
            hint.Name = "keyHint";
            hint.SetBounds(16, 16 + keyListHeight + 32, 630, 28);
            hint.Text = "选中一项 → 点“按下新键” → 按下你要的键。Esc 取消。";
            page.Controls.Add(hint);

            Button capture = new Button();
            capture.Text = "按下键盘键";
            capture.SetBounds(456, 16, 214, 34);
            capture.Click += delegate { BeginKeyCapture(page); };
            page.Controls.Add(capture);

            if (withPad)
            {
                Label padTitle = new Label();
                padTitle.Text = "手柄映射（本机种）";
                padTitle.SetBounds(16, 16 + keyListHeight + 62, 200, 22);
                page.Controls.Add(padTitle);

                if (Actions.SupportsTwoPlayers((string)page.Tag))
                {
                    Label playerLabel = new Label();
                    playerLabel.Text = "玩家";
                    playerLabel.SetBounds(238, 16 + keyListHeight + 62, 44, 22);
                    page.Controls.Add(playerLabel);

                    ComboBox playerBox = new ComboBox();
                    playerBox.Name = "playerBox";
                    playerBox.DropDownStyle = ComboBoxStyle.DropDownList;
                    playerBox.Items.Add("1P");
                    playerBox.Items.Add("2P");
                    playerBox.SelectedIndex = 0;
                    playerBox.SetBounds(282, 16 + keyListHeight + 60, 90, 24);
                    playerBox.SelectedIndexChanged += delegate
                    {
                        _pagePlayer[page] = playerBox.SelectedIndex == 1 ? 2 : 1;
                        _capturing = null;
                        _capturingPad = null;
                        if (_padTimer != null) _padTimer.Stop();
                        RefreshPage(page);
                        UpdatePadCurrent(page);
                    };
                    page.Controls.Add(playerBox);
                    _pagePlayer[page] = 1;
                }
                else
                {
                    _pagePlayer[page] = 1;
                }

                ListBox pads = new ListBox();
                pads.Name = "padList";
                pads.SetBounds(16, 16 + keyListHeight + 88, 420, 150);
                pads.IntegralHeight = false;
                pads.Font = new Font("Microsoft YaHei", 10f);
                pads.SelectedIndexChanged += delegate { UpdatePadCurrent(page); };
                page.Controls.Add(pads);

                Label padHint = new Label();
                padHint.Name = "padHint";
                padHint.SetBounds(16, 16 + keyListHeight + 240, 650, 44);
                padHint.Text = "选中一行 → 点“按手柄键” → 按下手柄按键。";
                page.Controls.Add(padHint);

                Button padCapture = new Button();
                padCapture.Text = "按手柄键";
                padCapture.SetBounds(456, 104, 214, 34);
                padCapture.Click += delegate { BeginPadCapture(page); };
                page.Controls.Add(padCapture);

                if (analog)
                {
                    GamepadMapping map = PadMapFor(page);

                    Label sensLeftLabel = new Label();
                    sensLeftLabel.Name = "sensLeftLabel";
                    sensLeftLabel.SetBounds(456, 258, 236, 20);
                    sensLeftLabel.Text = "左摇杆灵敏度 " + Math.Round(map.SensitivityLeft * 100) + "%";
                    page.Controls.Add(sensLeftLabel);

                    TrackBar sensLeft = new TrackBar();
                    sensLeft.Name = "sensLeft";
                    sensLeft.Minimum = 50;
                    sensLeft.Maximum = 200;
                    sensLeft.TickFrequency = 25;
                    sensLeft.SmallChange = 5;
                    sensLeft.LargeChange = 10;
                    sensLeft.Value = (int)Math.Round(map.SensitivityLeft * 100);
                    sensLeft.SetBounds(456, 278, 220, 32);
                    sensLeft.ValueChanged += delegate
                    {
                        sensLeftLabel.Text = "左摇杆灵敏度 " + sensLeft.Value + "%";
                        PadMapFor(page).SensitivityLeft = GamepadMapping.ClampSensitivity(sensLeft.Value / 100f);
                    };
                    page.Controls.Add(sensLeft);

                    Label sensRightLabel = new Label();
                    sensRightLabel.Name = "sensRightLabel";
                    sensRightLabel.SetBounds(456, 316, 236, 20);
                    sensRightLabel.Text = "右摇杆灵敏度 " + Math.Round(map.SensitivityRight * 100) + "%";
                    page.Controls.Add(sensRightLabel);

                    TrackBar sensRight = new TrackBar();
                    sensRight.Name = "sensRight";
                    sensRight.Minimum = 50;
                    sensRight.Maximum = 200;
                    sensRight.TickFrequency = 25;
                    sensRight.SmallChange = 5;
                    sensRight.LargeChange = 10;
                    sensRight.Value = (int)Math.Round(map.SensitivityRight * 100);
                    sensRight.SetBounds(456, 336, 220, 32);
                    sensRight.ValueChanged += delegate
                    {
                        sensRightLabel.Text = "右摇杆灵敏度 " + sensRight.Value + "%";
                        PadMapFor(page).SensitivityRight = GamepadMapping.ClampSensitivity(sensRight.Value / 100f);
                    };
                    page.Controls.Add(sensRight);

                    Label stickTitle = new Label();
                    stickTitle.Text = "摇杆检测（L3/R3 = 左右摇杆按下）";
                    stickTitle.SetBounds(456, 376, 236, 22);
                    page.Controls.Add(stickTitle);

                    Label detect = new Label();
                    detect.Name = "padDetect";
                    detect.SetBounds(456, 400, 236, 150);
                    detect.Font = new Font("Consolas", 9.5f);
                    detect.Text = "手柄：检测中…";
                    page.Controls.Add(detect);
                }
            }

            Button reset = new Button();
            reset.Text = "本页恢复默认";
            reset.SetBounds(456, 60, 214, 34);
            reset.Click += delegate
            {
                if ((string)page.Tag == PlatformRegistry.GeneralId)
                {
                    _system.ResetSystem();
                }
                else
                {
                    string tag = (string)page.Tag;
                    if (PlayerFor(page) == 2 && _platformKeys2.ContainsKey(tag))
                    {
                        _platformKeys2[tag].ResetGameFor(tag, 2);
                        _platformPads2[tag].ResetFor(tag);
                    }
                    else
                    {
                        _platformKeys[tag].ResetGameFor(tag);
                        _platformPads[tag].ResetFor(tag);
                    }
                }
                RefreshPage(page);
                hint.Text = "本页已恢复默认。";
            };
            page.Controls.Add(reset);

            Label tip = new Label();
            tip.Text = analog
                ? "说明：\r\n· 键盘键/手柄映射只影响本机种；\r\n· 游戏键不能带 Ctrl/Shift；\r\n· 摇杆灵敏度只缩放模拟量（50%~200%）。"
                : "说明：\r\n· 系统键位各机种共用；\r\n· 机种页的键盘键、手柄映射只影响本机种；\r\n· 游戏键不能带 Ctrl/Shift；\r\n· 同一页里后设置的生效；\r\n· Ctrl+F1~F12 / Shift+F1~F12\r\n  是固定存档组合，不在这里。";
            tip.SetBounds(440, 150, 250, analog ? 96 : 300);
            page.Controls.Add(tip);

            RefreshPage(page);
        }

        private void BuildNav()
        {
            _nav = new Panel();
            _nav.SetBounds(12, 8, 344, 600);
            _nav.AutoScroll = true;
            _nav.BackColor = Color.FromArgb(246, 247, 249);
            _nav.BorderStyle = BorderStyle.FixedSingle;
            _nav.MouseWheel += delegate(object s, MouseEventArgs e)
            {
                int v = _nav.VerticalScroll.Value - e.Delta / 2;
                if (v < 0) v = 0;
                int max = Math.Max(0, _nav.VerticalScroll.Maximum - _nav.VerticalScroll.LargeChange + 1);
                if (v > max) v = max;
                _nav.VerticalScroll.Value = v;
            };
            Controls.Add(_nav);

            int y = 8;
            for (int i = 0; i < _tabs.TabPages.Count; i++)
            {
                TabPage page = _tabs.TabPages[i];
                int index = i;
                SettingsNavButton b = new SettingsNavButton();
                string id = (string)page.Tag;
                b.Icon = PlatformIcons.Create(id, Dpi.S(52));
                b.Line1 = id == PlatformRegistry.GeneralId ? "系统键位" : CoreRegistry.FullName(id);
                b.Line2 = id == PlatformRegistry.GeneralId
                    ? "快进 / 暂停 / 全屏 / 单帧步进…"
                    : "键盘 + 手柄";
                b.Font = new Font("Microsoft YaHei", 9.5f);
                b.Size = new Size(316, 92);
                b.Location = new Point(8, y);
                b.Tag = index;
                b.Click += delegate
                {
                    _tabs.SelectedIndex = index;
                    UpdateNavSelection();
                    RefreshPage(CurrentPage);
                };
                _nav.Controls.Add(b);
                _navButtons.Add(b);
                y += 100;
            }
            _nav.AutoScrollMinSize = new Size(0, y + 8);
            UpdateNavSelection();
        }

        private void UpdateNavSelection()
        {
            for (int i = 0; i < _navButtons.Count; i++)
            {
                SettingsNavButton nb = _navButtons[i];
                bool selected = i == _tabs.SelectedIndex;
                nb.Selected = selected;
                nb.Font = new Font("Microsoft YaHei", 9.5f, selected ? FontStyle.Bold : FontStyle.Regular);
                nb.Invalidate();
                if (selected && _nav != null) _nav.ScrollControlIntoView(nb);
            }
        }

        // ---------------------------------------------------------------- 数据

        private TabPage CurrentPage
        {
            get
            {
                int i = _tabs.SelectedIndex;
                return (i >= 0 && i < _tabs.TabPages.Count) ? _tabs.TabPages[i] : null;
            }
        }

        private KeyBindingConfig KeyConfigFor(TabPage page)
        {
            if (page == null || (string)page.Tag == PlatformRegistry.GeneralId) return _system;
            int player = PlayerFor(page);
            Dictionary<string, KeyBindingConfig> dict = player == 2 ? _platformKeys2 : _platformKeys;
            KeyBindingConfig c;
            if (!dict.TryGetValue((string)page.Tag, out c))
            {
                c = KeyBindingConfig.CreateDefaultFor((string)page.Tag, player);
                dict[(string)page.Tag] = c;
            }
            return c;
        }

        private KeyBindingConfig OtherPlayerKeys(TabPage page)
        {
            if (page == null || (string)page.Tag == PlatformRegistry.GeneralId) return null;
            string id = (string)page.Tag;
            int player = PlayerFor(page);
            Dictionary<string, KeyBindingConfig> dict = player == 1 ? _platformKeys2 : _platformKeys;
            KeyBindingConfig c;
            return dict.TryGetValue(id, out c) ? c : null;
        }

        private GamepadMapping PadMapFor(TabPage page)
        {
            if (page == null || (string)page.Tag == PlatformRegistry.GeneralId) return null;
            int player = PlayerFor(page);
            Dictionary<string, GamepadMapping> dict = player == 2 ? _platformPads2 : _platformPads;
            GamepadMapping m;
            if (!dict.TryGetValue((string)page.Tag, out m))
            {
                m = GamepadMapping.CreateDefaultFor((string)page.Tag);
                dict[(string)page.Tag] = m;
            }
            return m;
        }

        private int PlayerFor(TabPage page)
        {
            int p;
            return page != null && _pagePlayer.TryGetValue(page, out p) ? p : 1;
        }

        private string[] KeyActionsFor(TabPage page)
        {
            if (page == null) return Actions.SystemActions;
            string id = (string)page.Tag;
            if (id == PlatformRegistry.GeneralId) return Actions.SystemActions;
            return Actions.GameActionsFor(id, PlayerFor(page));
        }

        /// <summary>手柄映射列表只列真有 libretro 按钮位的动作（排除摇杆/6 轴这类键盘专用项）。</summary>
        private string[] PadActionsFor(TabPage page)
        {
            if (page == null || (string)page.Tag == PlatformRegistry.GeneralId) return new string[0];
            string id = (string)page.Tag;
            string[] all = KeyActionsFor(page);
            List<string> list = new List<string>();
            for (int i = 0; i < all.Length; i++)
            {
                if (Actions.LibretroIdFor(id, all[i]) >= 0) list.Add(all[i]);
            }
            return list.ToArray();
        }

        private ListBox KeyListOf(TabPage page)
        {
            foreach (Control c in page.Controls) if (c.Name == "keyList") return c as ListBox;
            return null;
        }

        private ListBox PadListOf(TabPage page)
        {
            foreach (Control c in page.Controls) if (c.Name == "padList") return c as ListBox;
            return null;
        }

        private Label LabelOf(TabPage page, string name)
        {
            foreach (Control c in page.Controls) if (c.Name == name) return c as Label;
            return null;
        }

        // ---------------------------------------------------------------- 刷新

        private void RefreshPage(TabPage page)
        {
            if (page == null) return;
            ListBox keys = KeyListOf(page);
            if (keys != null)
            {
                KeyBindingConfig cfg = KeyConfigFor(page);
                string[] actions = KeyActionsFor(page);
                int sel = keys.SelectedIndex;
                keys.BeginUpdate();
                keys.Items.Clear();
                for (int i = 0; i < actions.Length; i++)
                {
                    keys.Items.Add(string.Format("{0}    ——    {1}", Actions.LabelFor((string)page.Tag, actions[i]),
                        KeyBindingConfig.KeyName(cfg.Get(actions[i]))));
                }
                keys.EndUpdate();
                if (sel >= 0 && sel < keys.Items.Count) keys.SelectedIndex = sel;
                else if (keys.Items.Count > 0) keys.SelectedIndex = 0;
            }

            ListBox pads = PadListOf(page);
            if (pads != null)
            {
                GamepadMapping map = PadMapFor(page);
                int sel = pads.SelectedIndex;
                pads.BeginUpdate();
                pads.Items.Clear();
                string[] padActions = PadActionsFor(page);
                for (int i = 0; i < padActions.Length; i++)
                {
                    string id = padActions[i];
                    pads.Items.Add(string.Format("{0}    ——    {1}", Actions.LabelFor((string)page.Tag, id),
                        GamepadMapping.Label(map.Get(id))));
                }
                pads.EndUpdate();
                if (sel >= 0 && sel < pads.Items.Count) pads.SelectedIndex = sel;
                else if (pads.Items.Count > 0) pads.SelectedIndex = 0;
            }
            UpdateCurrent();
            UpdatePadCurrent(page);
            UpdateSensitivityControls(page);
        }

        private void UpdateCurrent()
        {
            TabPage page = CurrentPage;
            if (page == null) return;
            ListBox keys = KeyListOf(page);
            Label cur = LabelOf(page, "keyCurrent");
            if (cur == null) return;
            if (keys == null || keys.SelectedIndex < 0) { cur.Text = ""; return; }
            string[] actions = KeyActionsFor(page);
            int i = keys.SelectedIndex;
            if (i >= actions.Length) return;
            cur.Text = "当前键盘键：" + KeyBindingConfig.KeyName(KeyConfigFor(page).Get(actions[i]));
        }

        private static Control FindControl(Control parent, string name)
        {
            foreach (Control c in parent.Controls)
            {
                if (c.Name == name) return c;
                Control r = FindControl(c, name);
                if (r != null) return r;
            }
            return null;
        }

        /// <summary>把灵敏度滑动条同步到当前机种的手柄映射（切页/恢复默认后调用）。</summary>
        private void UpdateSensitivityControls(TabPage page)
        {
            if (page == null || !IsAnalogPage((string)page.Tag)) return;
            GamepadMapping map = PadMapFor(page);
            TrackBar left = FindControl(page, "sensLeft") as TrackBar;
            TrackBar right = FindControl(page, "sensRight") as TrackBar;
            Label leftLabel = FindControl(page, "sensLeftLabel") as Label;
            Label rightLabel = FindControl(page, "sensRightLabel") as Label;
            if (left != null)
            {
                int v = (int)Math.Round(map.SensitivityLeft * 100);
                if (left.Value != v) left.Value = v;
                if (leftLabel != null) leftLabel.Text = "左摇杆灵敏度 " + left.Value + "%";
            }
            if (right != null)
            {
                int v = (int)Math.Round(map.SensitivityRight * 100);
                if (right.Value != v) right.Value = v;
                if (rightLabel != null) rightLabel.Text = "右摇杆灵敏度 " + right.Value + "%";
            }
        }

        private void UpdatePadCurrent(TabPage page)
        {
            if (page == null) return;
            ListBox pads = PadListOf(page);
            Label hint = LabelOf(page, "padHint");
            if (pads == null || hint == null) return;
            string[] actions = PadActionsFor(page);
            if (pads.SelectedIndex < 0 || pads.SelectedIndex >= actions.Length)
            {
                hint.Text = "选中一行 → 点“按手柄键” → 按下手柄按键。";
                return;
            }
            string action = actions[pads.SelectedIndex];
            hint.Text = "当前手柄键：" + GamepadMapping.Label(PadMapFor(page).Get(action)) +
                "\r\n选中一行 → 点“按手柄键” → 按下手柄按键。";
        }

        private static bool IsAnalogPage(string id)
        {
            return string.Equals(id, PlatformRegistry.ThreeDsId, StringComparison.Ordinal) ||
                   string.Equals(id, PlatformRegistry.PspId, StringComparison.Ordinal);
        }

        private static string StickValue(float v)
        {
            return v.ToString("+0.00;-0.00;0.00");
        }

        /// <summary>摇杆检测：显示左右摇杆推动数值和 L3/R3（摇杆按下）状态。</summary>
        private void StickTimerTick(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            TabPage page = CurrentPage;
            if (page == null) return;
            Label detect = LabelOf(page, "padDetect");
            if (detect == null) return;
            Gamepad.State st = Gamepad.Poll(PlayerFor(page) == 2 ? _pad2Index : _pad1Index);
            if (!st.Connected)
            {
                detect.Text = "手柄" + PlayerFor(page) + "：未连接\r\n\r\n插上 Xbox 兼容手柄后\r\n这里会显示摇杆数值。";
                return;
            }
            bool l3 = (st.Buttons & Gamepad.LeftThumb) != 0;
            bool r3 = (st.Buttons & Gamepad.RightThumb) != 0;
            string pressed = "";
            for (int g = 1; g <= (int)GamepadInput.RightStick; g++)
            {
                GamepadInput gi = (GamepadInput)g;
                if (GamepadMapping.IsDown(gi, st)) pressed += gi + " ";
            }
            detect.Text =
                "手柄" + PlayerFor(page) + "：已连接\r\n" +
                "左 LS  X " + StickValue(st.LX) + "  Y " + StickValue(st.LY) + "\r\n" +
                "        L3 " + (l3 ? "按下" : "—") + "\r\n" +
                "右 RS  X " + StickValue(st.RX) + "  Y " + StickValue(st.RY) + "\r\n" +
                "        R3 " + (r3 ? "按下" : "—") + "\r\n" +
                "按键：" + (pressed.Length > 0 ? pressed.Trim() : "—") + "\r\n" +
                "推 / 按 摇杆/按键看变化";
        }

        // ---------------------------------------------------------------- 捕获

        private void BeginKeyCapture(TabPage page)
        {
            if (page == null) return;
            ListBox keys = KeyListOf(page);
            if (keys == null || keys.SelectedIndex < 0) return;
            string[] actions = KeyActionsFor(page);
            int i = keys.SelectedIndex;
            if (i >= actions.Length) return;
            _capturing = actions[i];
            _captureConfig = KeyConfigFor(page);
            Label hint = LabelOf(page, "keyHint");
            if (hint != null) hint.Text = "请按下新按键…（Esc 取消）";
        }

        private void BeginPadCapture(TabPage page)
        {
            if (page == null) return;
            ListBox pads = PadListOf(page);
            if (pads == null || pads.SelectedIndex < 0) return;
            string[] actions = PadActionsFor(page);
            if (pads.SelectedIndex >= actions.Length) return;
            _capturePadIndex = PlayerFor(page) == 2 ? _pad2Index : _pad1Index;
            Gamepad.State st = Gamepad.Poll(_capturePadIndex);
            Label hint = LabelOf(page, "padHint");
            if (!st.Connected)
            {
                if (hint != null) hint.Text = "没有检测到手柄" + PlayerFor(page) + "。请插上 Xbox 兼容手柄后再试。";
                return;
            }
            _capturingPad = actions[pads.SelectedIndex];
            _capturePadMap = PadMapFor(page);
            _capturePadPage = page;
            _padStartDown.Clear();
            for (int g = 1; g <= (int)GamepadInput.RightStick; g++)
            {
                GamepadInput gi = (GamepadInput)g;
                if (GamepadMapping.IsDown(gi, st)) _padStartDown.Add(gi);
            }
            if (hint != null) hint.Text = "请按下手柄" + (_capturePadIndex + 1) + "上的按键…（Esc 取消）";
            _padTimer.Start();
        }

        private void PadTimerTick(object sender, EventArgs e)
        {
            if (_capturingPad == null || _padTimer == null) { _padTimer.Stop(); return; }
            Gamepad.State st = Gamepad.Poll(_capturePadIndex);
            if (!st.Connected) return;
            for (int g = 1; g <= (int)GamepadInput.RightStick; g++)
            {
                GamepadInput gi = (GamepadInput)g;
                if (!GamepadMapping.IsDown(gi, st) || _padStartDown.Contains(gi)) continue;
                _capturePadMap.Set(_capturingPad, gi);
                string[] samePad = PadActionsFor(_capturePadPage);
                foreach (string action in samePad)
                {
                    if (action == _capturingPad) continue;
                    if (_capturePadMap.Get(action) == gi) _capturePadMap.Set(action, GamepadInput.None);
                }
                _capturingPad = null;
                _padTimer.Stop();
                RefreshPage(_capturePadPage);
                return;
            }
        }

        private void CommitCaptures()
        {
            _capturing = null;
            _captureConfig = null;
            _capturingPad = null;
            _capturePadMap = null;
            if (_padTimer != null) _padTimer.Stop();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_stickTimer != null) _stickTimer.Stop();
            if (_padTimer != null) _padTimer.Stop();
            base.OnFormClosed(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_capturingPad != null)
            {
                if ((keyData & Keys.KeyCode) == Keys.Escape)
                {
                    _capturingPad = null;
                    if (_padTimer != null) _padTimer.Stop();
                    Label h = LabelOf(CurrentPage, "padHint");
                    if (h != null) h.Text = "已取消。";
                    return true;
                }
                return true;
            }
            if (_capturing != null && _captureConfig != null)
            {
                if ((keyData & Keys.Alt) != 0) return true;
                Keys k = keyData & Keys.KeyCode;
                if (k == Keys.Escape)
                {
                    _capturing = null;
                    Label hint = LabelOf(CurrentPage, "keyHint");
                    if (hint != null) hint.Text = "已取消。";
                    return true;
                }
                if (k == Keys.ShiftKey || k == Keys.ControlKey || k == Keys.Menu ||
                    k == Keys.LWin || k == Keys.RWin)
                {
                    return true;
                }

                Keys value = keyData & (Keys.Control | Keys.Shift | Keys.KeyCode);
                string action = _capturing;
                if (Actions.IsGameActionFor((string)CurrentPage.Tag, action, PlayerFor(CurrentPage)) &&
                    (value & (Keys.Control | Keys.Shift)) != Keys.None)
                {
                    Label hint0 = LabelOf(CurrentPage, "keyHint");
                    if (hint0 != null) hint0.Text = "游戏按键不能带 Ctrl/Shift，请只按一个键。";
                    return true;
                }

                KeyBindingConfig otherPlayer = OtherPlayerKeys(CurrentPage);
                if (otherPlayer != null)
                {
                    int otherPlayerNo = PlayerFor(CurrentPage) == 1 ? 2 : 1;
                    string[] otherActions = Actions.GameActionsFor((string)CurrentPage.Tag, otherPlayerNo);
                    foreach (string oa in otherActions)
                    {
                        if (otherPlayer.Get(oa) != value) continue;
                        if (MessageBox.Show(this,
                            "这个键已经被 " + otherPlayerNo + "P 的「" +
                            Actions.LabelFor((string)CurrentPage.Tag, oa) + "」使用。\r\n\r\n仍要设置吗？",
                            "1P/2P 键位冲突", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                        {
                            _capturing = null;
                            Label hintConflict = LabelOf(CurrentPage, "keyHint");
                            if (hintConflict != null) hintConflict.Text = "已取消：与 " + otherPlayerNo + "P 键位冲突。";
                            return true;
                        }
                        break;
                    }
                }
                string[] actions = KeyActionsFor(CurrentPage);
                foreach (string other in actions)
                {
                    if (other == action) continue;
                    if (_captureConfig.Get(other) == value) _captureConfig.Set(other, Keys.None);
                }
                _captureConfig.Set(action, value);
                _capturing = null;
                Label hint2 = LabelOf(CurrentPage, "keyHint");
                if (hint2 != null) hint2.Text = "已设置：" + KeyBindingConfig.KeyName(value);
                RefreshPage(CurrentPage);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
