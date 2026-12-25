using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 按键设置（2026-12-06 重做）：
    /// 每个机种一页，页内按玩家分选项卡；中间是该机种真机手柄线稿，
    /// 四周的按钮用引线指向手柄上的按键。点按钮后按键盘 = 存键盘键，
    /// 按键手柄 = 存手柄映射，两套同时生效。
    /// 下方两个大框是左右摇杆：键盘方向键、左右摇杆对调、L3/R3。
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
        private readonly Dictionary<string, GamepadMapping> _extraPads =
            new Dictionary<string, GamepadMapping>(StringComparer.Ordinal);
        private readonly Dictionary<TabPage, int> _pagePlayer = new Dictionary<TabPage, int>();
        private readonly Dictionary<TabPage, TabControl> _playerTabs = new Dictionary<TabPage, TabControl>();
        private readonly Dictionary<TabPage, ControllerDiagram> _diagrams = new Dictionary<TabPage, ControllerDiagram>();
        private readonly Dictionary<TabPage, List<Button>> _buttons = new Dictionary<TabPage, List<Button>>();
        private readonly Dictionary<TabPage, Label> _hints = new Dictionary<TabPage, Label>();
        private readonly Dictionary<TabPage, CheckBox> _swapBoxes = new Dictionary<TabPage, CheckBox>();
        private readonly Dictionary<TabPage, ListBox> _hiddenKeys = new Dictionary<TabPage, ListBox>();
        private readonly Dictionary<TabPage, ListBox> _hiddenPads = new Dictionary<TabPage, ListBox>();

        private Panel _nav;
        private TabControl _tabs;
        private readonly List<SettingsNavButton> _navButtons = new List<SettingsNavButton>();

        private string _captureAction;
        private TabPage _capturePage;
        private int _capturePlayer;
        private KeyBindingConfig _captureKeys;
        private GamepadMapping _capturePads;
        private bool _captureAllowPad;
        private readonly HashSet<GamepadInput> _captureStartDown = new HashSet<GamepadInput>();
        private Timer _padTimer;
        private Timer _stickTimer;
        private int _pad1Index;
        private int _pad2Index;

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
            int pad1Index = 0, int pad2Index = 1, string initialTabId = null)
        {
            _system = system == null ? KeyBindingConfig.CreateDefault() : system.Clone();
            _pad1Index = Math.Max(0, Math.Min(3, pad1Index));
            _pad2Index = Math.Max(0, Math.Min(3, pad2Index));

            foreach (PlatformDef def in PlatformRegistry.Platforms)
            {
                if (!def.Supported || !CoreRegistry.HasCore(def.Id)) continue;
                KeyBindingConfig kc;
                if (platformKeys == null || !platformKeys.TryGetValue(def.Id, out kc) || kc == null)
                    kc = KeyBindingConfig.CreateDefaultFor(def.Id);
                GamepadMapping gm;
                if (platformGamepads == null || !platformGamepads.TryGetValue(def.Id, out gm) || gm == null)
                    gm = GamepadMapping.CreateDefaultFor(def.Id);
                _platformIds.Add(def.Id);
                _platformKeys[def.Id] = kc.Clone();
                _platformPads[def.Id] = gm.Clone();

                if (Actions.SupportsTwoPlayers(def.Id))
                {
                    KeyBindingConfig kc2;
                    if (platformKeys2 == null || !platformKeys2.TryGetValue(def.Id, out kc2) || kc2 == null)
                        kc2 = KeyBindingConfig.CreateDefaultFor(def.Id, 2);
                    GamepadMapping gm2;
                    if (platformGamepads2 == null || !platformGamepads2.TryGetValue(def.Id, out gm2) || gm2 == null)
                        gm2 = GamepadMapping.CreateDefaultFor(def.Id);
                    _platformKeys2[def.Id] = kc2.Clone();
                    _platformPads2[def.Id] = gm2.Clone();
                }
                for (int p = 3; p <= Actions.MaxPlayers(def.Id); p++)
                {
                    string key = ExtraKey(def.Id, p);
                    GamepadMapping em = LoadExtraPad(def.Id, p);
                    _extraPads[key] = em;
                }
            }

            Text = Localization.T("按键设置");
            ClientSize = new Size(1160, 720);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            BackColor = SystemColors.Control;
            Font = new Font("Microsoft YaHei", 9f);

            _tabs = new TabControl();
            _tabs.SetBounds(372, 8, 760, 640);
            _tabs.Appearance = TabAppearance.FlatButtons;
            _tabs.ItemSize = new Size(0, 1);
            _tabs.SizeMode = TabSizeMode.Fixed;
            _tabs.Multiline = false;
            _tabs.SelectedIndexChanged += delegate { UpdateNavSelection(); };
            Controls.Add(_tabs);

            BuildPages();
            if (_tabs.TabCount > 0) _tabs.SelectedIndex = 0;
            BuildNav();

            Button btnOk = new Button();
            btnOk.Text = Localization.T("确定");
            btnOk.SetBounds(952, 660, 84, 32);
            btnOk.Click += delegate
            {
                Commit();
                SaveExtraPads();
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(btnOk);

            Button btnCancel = new Button();
            btnCancel.Text = Localization.T("取消");
            btnCancel.SetBounds(1044, 660, 84, 32);
            btnCancel.DialogResult = DialogResult.Cancel;
            Controls.Add(btnCancel);
            AcceptButton = btnOk;
            CancelButton = btnCancel;

            _padTimer = new Timer();
            _padTimer.Interval = 50;
            _padTimer.Tick += PadTimerTick;

            _stickTimer = new Timer();
            _stickTimer.Interval = 80;
            _stickTimer.Tick += StickTimerTick;
            _stickTimer.Start();

            Dpi.ScaleForm(this);
            if (_tabs.TabCount > 0) _tabs.SelectedIndex = InitialTabIndex(initialTabId);
            UpdateNavSelection();
            Localization.Apply(this);
        }

        /// <summary>
        /// 打开按键设置时默认选中当前运行 ROM 的机种页；没有运行 ROM（initialTabId 为空或找不到）
        /// 时回到第一页“系统键位”。与系统设置“无 ROM 默认总设置”的规则一致。
        /// </summary>
        private int InitialTabIndex(string initialTabId)
        {
            if (!string.IsNullOrEmpty(initialTabId))
            {
                for (int i = 0; i < _tabs.TabCount; i++)
                {
                    if (string.Equals((string)_tabs.TabPages[i].Tag, initialTabId, StringComparison.Ordinal))
                        return i;
                }
            }
            return 0;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            /* 同系统设置：显示后再滚一次，左侧导航高亮项可见。 */
            UpdateNavSelection();
        }

        private static string ExtraKey(string tab, int player)
        {
            return tab + "#" + player;
        }

        private GamepadMapping LoadExtraPad(string tab, int player)
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config",
                "gamepad-" + tab + "-" + player + "p.txt");
            if (File.Exists(path)) return GamepadMapping.Load(path);
            GamepadMapping m = GamepadMapping.CreateDefaultFor(tab);
            try { m.Save(path); } catch { }
            return m;
        }

        private void SaveExtraPads()
        {
            foreach (KeyValuePair<string, GamepadMapping> kv in _extraPads)
            {
                int hash = kv.Key.IndexOf('#');
                if (hash <= 0) continue;
                string tab = kv.Key.Substring(0, hash);
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config",
                    "gamepad-" + tab + "-" + kv.Key.Substring(hash + 1) + "p.txt");
                try { kv.Value.Save(path); } catch { }
            }
        }

        // ---------------------------------------------------------------- 页面

        private void BuildPages()
        {
            TabPage sys = new TabPage(Localization.T("系统键位"));
            sys.Tag = PlatformRegistry.GeneralId;
            BuildSystemPage(sys);
            _tabs.TabPages.Add(sys);

            foreach (string id in _platformIds)
            {
                PlatformDef def = PlatformRegistry.Find(id);
                TabPage page = new TabPage(def == null ? id : def.Label);
                page.Tag = id;
                BuildPlatformPage(page);
                _tabs.TabPages.Add(page);
            }
        }

        private void BuildSystemPage(TabPage page)
        {
            page.BackColor = SystemColors.Control;
            BuildListPage(page, false);
            RefreshPage(page);
        }

        /// <summary>
        /// 原来的按键设置布局：左边键盘键列表，下边手柄映射列表；
        /// 上方只保留 1P/2P（NGC 再加 3P/4P）玩家选项卡。
        /// </summary>
        private void BuildListPage(TabPage page, bool withPad)
        {
            /* 有玩家选项卡的机种页：键列表从 y=56 开始（玩家选项卡下沿在 56），
               列表高度相应从 280 收到 262，下面的手柄映射/提示仍在原位置（底部不溢出）。 */
            int listTop = withPad ? 56 : 42;
            int keyListHeight = withPad ? 262 : 430;

            ListBox keys = new ListBox();
            keys.Name = "keyList";
            keys.SetBounds(16, listTop, 420, keyListHeight);
            keys.IntegralHeight = false;
            keys.Font = new Font("Microsoft YaHei", 10.5f);
            keys.SelectedIndexChanged += delegate { UpdateCurrent(page); };
            page.Controls.Add(keys);

            Label current = new Label();
            current.Name = "keyCurrent";
            current.SetBounds(16, listTop + keyListHeight + 6, 420, 24);
            page.Controls.Add(current);

            Label hint = new Label();
            hint.Name = "keyHint";
            hint.SetBounds(16, listTop + keyListHeight + 32, 630, 28);
            hint.Text = Localization.T("选中一项 → 点“按下键盘键” → 按下你要的键。Esc 取消。");
            page.Controls.Add(hint);

            Button capture = new Button();
            capture.Text = Localization.T("按下键盘键");
            capture.SetBounds(456, 42, 214, 34);
            capture.Click += delegate { BeginKeyCapture(page); };
            page.Controls.Add(capture);

            if (withPad)
            {
                Label padTitle = new Label();
                padTitle.Text = Localization.T("手柄映射（本机种）");
                padTitle.SetBounds(16, listTop + keyListHeight + 62, 200, 22);
                page.Controls.Add(padTitle);

                ListBox pads = new ListBox();
                pads.Name = "padList";
                pads.SetBounds(16, listTop + keyListHeight + 88, 420, 150);
                pads.IntegralHeight = false;
                pads.Font = new Font("Microsoft YaHei", 10f);
                pads.SelectedIndexChanged += delegate { UpdatePadCurrent(page); };
                page.Controls.Add(pads);

                Label padHint = new Label();
                padHint.Name = "padHint";
                padHint.SetBounds(16, listTop + keyListHeight + 240, 650, 44);
                padHint.Text = Localization.T("选中一行 → 点“按手柄键” → 按下手柄按键。");
                page.Controls.Add(padHint);

                Button padCapture = new Button();
                padCapture.Text = Localization.T("按手柄键");
                padCapture.SetBounds(456, 146, 214, 34);
                padCapture.Click += delegate { BeginPadCapture(page); };
                page.Controls.Add(padCapture);
            }

            Button reset = new Button();
            reset.Text = Localization.T("本页恢复默认");
            reset.SetBounds(456, 92, 214, 34);
            reset.Click += delegate
            {
                if ((string)page.Tag == PlatformRegistry.GeneralId)
                {
                    _system.ResetSystem();
                }
                else
                {
                    string tag = (string)page.Tag;
                    int player = PlayerFor(page);
                    if (player >= 3)
                    {
                        PadForPlayer(tag, player).ResetFor(tag);
                    }
                    else
                    {
                        KeyForPlayer(tag, player).ResetGameFor(tag);
                        PadForPlayer(tag, player).ResetFor(tag);
                    }
                }
                RefreshPage(page);
                Label h = FindControl(page, "keyHint") as Label;
                if (h != null) h.Text = Localization.T("本页已恢复默认。");
            };
            page.Controls.Add(reset);

            Label tip = new Label();
            tip.Text = withPad
                ? Localization.T("说明：\r\n· 系统键位各机种共用；\r\n· 机种页的键盘键、手柄映射只影响本机种；\r\n· 游戏键不能带 Ctrl/Shift；\r\n· 同一页里后设置的生效；\r\n· Ctrl+F1~F12 / Shift+F1~F12\r\n  是固定存档组合，不在这里。")
                : Localization.T("说明：\r\n· 系统键位各机种共用；\r\n· 游戏键不能带 Ctrl/Shift。");
            tip.SetBounds(440, 190, 260, withPad ? 300 : 120);
            page.Controls.Add(tip);
        }

        private void BuildPlatformPage(TabPage page)
        {
            string id = (string)page.Tag;
            _pagePlayer[page] = 1;

            TabControl players = new TabControl();
            /* 2026-12-15：1P/2P 选项卡原来 52×28、9pt，太小难点；
               加大到 96×40 + 10.5pt 粗体，TabControl 也加高。
               左侧键列表的起点由 42 下移到 56（见 BuildListPage 的 listTop）。 */
            players.SetBounds(8, 2, 420, 54);
            players.Appearance = TabAppearance.Normal;
            players.ItemSize = new Size(96, 40);
            players.SizeMode = TabSizeMode.Fixed;
            players.Font = new Font("Microsoft YaHei", 10.5f, FontStyle.Bold);
            int max = Math.Max(1, Actions.MaxPlayers(id));
            for (int p = 1; p <= max; p++)
            {
                TabPage tp = new TabPage(p + "P");
                tp.Tag = p;
                players.TabPages.Add(tp);
            }
            players.SelectedIndexChanged += delegate
            {
                _pagePlayer[page] = players.SelectedIndex + 1;
                EndCapture(false);
                RefreshPage(page);
            };
            page.Controls.Add(players);
            _playerTabs[page] = players;

            BuildListPage(page, true);
            RefreshPage(page);
        }

        private string[] ActionsForPage(TabPage page)
        {
            if (page == null) return new string[0];
            string id = (string)page.Tag;
            if (id == PlatformRegistry.GeneralId) return Actions.SystemActions;
            return Actions.GameActionsFor(id, PlayerFor(page));
        }

        private KeyBindingConfig ConfigForPage(TabPage page)
        {
            if (page == null) return _system;
            if ((string)page.Tag == PlatformRegistry.GeneralId) return _system;
            return KeyForPlayer((string)page.Tag, PlayerFor(page));
        }

        private string[] PadActionsForPage(TabPage page)
        {
            if (page == null || (string)page.Tag == PlatformRegistry.GeneralId) return new string[0];
            string id = (string)page.Tag;
            string[] all = ActionsForPage(page);
            List<string> list = new List<string>();
            for (int i = 0; i < all.Length; i++)
                if (Actions.LibretroIdFor(id, all[i]) >= 0 || Actions.CoreKeyFor(id, all[i]) >= 0)
                    list.Add(all[i]);
            return list.ToArray();
        }

        private string LabelOfPage(TabPage page, string action)
        {
            string id = page == null ? PlatformRegistry.GeneralId : (string)page.Tag;
            return Localization.T(id == PlatformRegistry.GeneralId
                ? Actions.Label(action)
                : Actions.LabelFor(id, action));
        }

        private void RefreshPage(TabPage page)
        {
            if (page == null) return;
            int player = PlayerFor(page);
            KeyBindingConfig cfg = ConfigForPage(page);
            string[] actions = ActionsForPage(page);
            ListBox keys = KeyListOf(page);
            if (keys != null)
            {
                int sel = keys.SelectedIndex;
                keys.BeginUpdate();
                keys.Items.Clear();
                for (int i = 0; i < actions.Length; i++)
                {
                    string suffix = player >= 3 ? "（仅手柄）" : "";
                    keys.Items.Add(string.Format("{0}    ——    {1}{2}",
                        LabelOfPage(page, actions[i]),
                        KeyBindingConfig.KeyName(cfg.Get(actions[i])), suffix));
                }
                keys.EndUpdate();
                if (sel >= 0 && sel < keys.Items.Count) keys.SelectedIndex = sel;
                else if (keys.Items.Count > 0) keys.SelectedIndex = 0;
            }

            ListBox pads = PadListOf(page);
            if (pads != null)
            {
                int sel = pads.SelectedIndex;
                string[] padActions = PadActionsForPage(page);
                GamepadMapping map = PadForPlayer((string)page.Tag, player);
                pads.BeginUpdate();
                pads.Items.Clear();
                for (int i = 0; i < padActions.Length; i++)
                    pads.Items.Add(string.Format("{0}    ——    {1}",
                        LabelOfPage(page, padActions[i]), Localization.T(GamepadMapping.Label(map.Get(padActions[i])))));
                pads.EndUpdate();
                if (sel >= 0 && sel < pads.Items.Count) pads.SelectedIndex = sel;
                else if (pads.Items.Count > 0) pads.SelectedIndex = 0;
            }

            Label hint = FindControl(page, "keyHint") as Label;
            if (hint != null)
            {
                hint.Text = player >= 3
                    ? Localization.T("3P/4P 只接外接手柄（键盘不参与）；选中一行后按手柄键保存。")
                    : Localization.T("选中一项 → 点“按下键盘键” → 按下你要的键。Esc 取消。");
            }
            UpdateCurrent(page);
            UpdatePadCurrent(page);
        }

        private void UpdateCurrent(TabPage page)
        {
            ListBox keys = KeyListOf(page);
            Label current = FindControl(page, "keyCurrent") as Label;
            if (keys == null || current == null) { if (current != null) current.Text = ""; return; }
            string[] actions = ActionsForPage(page);
            int i = keys.SelectedIndex;
            current.Text = i >= 0 && i < actions.Length
                ? Localization.T("当前键盘键：") + KeyBindingConfig.KeyName(ConfigForPage(page).Get(actions[i]))
                : "";
        }

        private void UpdatePadCurrent(TabPage page)
        {
            ListBox pads = PadListOf(page);
            Label hint = FindControl(page, "padHint") as Label;
            if (pads == null || hint == null) return;
            string[] actions = PadActionsForPage(page);
            int i = pads.SelectedIndex;
            if (i < 0 || i >= actions.Length)
            {
                hint.Text = Localization.T("选中一行 → 点“按手柄键” → 按下手柄按键。");
                return;
            }
            hint.Text = Localization.T("当前手柄键：") +
                Localization.T(GamepadMapping.Label(PadForPlayer((string)page.Tag, PlayerFor(page)).Get(actions[i]))) +
                "\r\n" + Localization.T("选中一行 → 点“按手柄键” → 按下手柄按键。");
        }

        private void BeginKeyCapture(TabPage page)
        {
            ListBox keys = KeyListOf(page);
            if (keys == null || keys.SelectedIndex < 0) return;
            if (PlayerFor(page) >= 3)
            {
                Label h = FindControl(page, "keyHint") as Label;
                if (h != null) h.Text = Localization.T("3P/4P 只接外接手柄（键盘不参与）。");
                return;
            }
            string[] actions = ActionsForPage(page);
            int i = keys.SelectedIndex;
            if (i < actions.Length) BeginCapture(page, actions[i], PlayerFor(page), false);
        }

        private void BeginPadCapture(TabPage page)
        {
            ListBox pads = PadListOf(page);
            if (pads == null || pads.SelectedIndex < 0) return;
            string[] actions = PadActionsForPage(page);
            int i = pads.SelectedIndex;
            if (i < actions.Length) BeginCapture(page, actions[i], PlayerFor(page), true);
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

        private void BuildStickPanel(TabPage page, string id)
        {
            bool analog = IsAnalog(id);
            bool right = HasRightStick(id);
            if (!analog && !HasStickKeys(id)) return;

            Panel left = new Panel();
            left.SetBounds(8, 444, 360, 150);
            left.BorderStyle = BorderStyle.FixedSingle;
            page.Controls.Add(left);

            Label l = new Label();
            l.Text = Localization.T("左摇杆");
            l.Font = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
            l.SetBounds(10, 6, 120, 20);
            left.Controls.Add(l);

            AddStickButtons(left, page, false);

            CheckBox swap = new CheckBox();
            swap.Text = Localization.T("交换左右摇杆");
            swap.SetBounds(10, 116, 200, 24);
            swap.Checked = PadForPlayer(id, PlayerFor(page)).SwapSticks;
            swap.CheckedChanged += delegate
            {
                PadForPlayer(id, PlayerFor(page)).SwapSticks = swap.Checked;
            };
            left.Controls.Add(swap);
            _swapBoxes[page] = swap;

            if (right)
            {
                Panel rp = new Panel();
                rp.SetBounds(376, 444, 372, 150);
                rp.BorderStyle = BorderStyle.FixedSingle;
                page.Controls.Add(rp);

                Label rl = new Label();
                rl.Text = id == "n64" || id == "gc" ? Localization.T("右摇杆") : Localization.T("右摇杆");
                rl.Font = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
                rl.SetBounds(10, 6, 120, 20);
                rp.Controls.Add(rl);

                AddStickButtons(rp, page, true);
            }
        }

        private void AddStickButtons(Panel parent, TabPage page, bool right)
        {
            string[] actions = right
                ? new[] { Actions.Stick2Up, Actions.Stick2Down, Actions.Stick2Left, Actions.Stick2Right }
                : new[] { Actions.StickUp, Actions.StickDown, Actions.StickLeft, Actions.StickRight };
            string[] names = right
                ? new[] { "右上", "右下", "右左", "右右" }
                : new[] { "上", "下", "左", "右" };
            int[] xs = { 10, 10, 138, 138 };
            int[] ys = { 30, 66, 30, 66 };
            for (int i = 0; i < 4; i++)
            {
                KeyCapButton b = new KeyCapButton();
                b.Tag = actions[i];
                b.Line1 = names[i];
                b.SetBounds(xs[i], ys[i], 118, 32);
                b.Click += delegate { BeginCapture(page, actions[i], PlayerFor(page), false); };
                parent.Controls.Add(b);
            }
            if (!right)
            {
                AddStickActionButton(parent, page, Actions.L3, 266, 30);
                AddStickActionButton(parent, page, Actions.R3, 266, 66);
            }
        }

        private void AddStickActionButton(Control parent, TabPage page, string action, int x, int y)
        {
            if (Array.IndexOf(Actions.GameActionsFor((string)page.Tag), action) < 0) return;
            KeyCapButton b = new KeyCapButton();
            b.Tag = action;
            b.SetBounds(x, y, 112, 32);
            b.Click += delegate { BeginCapture(page, action, PlayerFor(page), true); };
            parent.Controls.Add(b);
            List<Button> list;
            if (!_buttons.TryGetValue(page, out list)) { list = new List<Button>(); _buttons[page] = list; }
            list.Add(b);
        }

        private void RebuildPage(TabPage page)
        {
            if (page == null) return;
            int player = PlayerFor(page);
            ControllerDiagram diagram;
            if (!_diagrams.TryGetValue(page, out diagram)) return;
            foreach (Control c in diagram.Controls)
            {
                c.Tag = null;   // 不参与引线
            }
            diagram.Controls.Clear();
            diagram.SetPlatform((string)page.Tag);

            List<Button> list = new List<Button>();
            List<string> actions = new List<string>();
            string[] allowed = Actions.GameActionsFor((string)page.Tag, player);
            int leftCount = 0, rightCount = 0;
            List<Button> left = new List<Button>(), right = new List<Button>();
            List<string> leftActions = new List<string>(), rightActions = new List<string>();
            foreach (string action in allowed)
            {
                if (action == Actions.StickUp || action == Actions.StickDown ||
                    action == Actions.StickLeft || action == Actions.StickRight ||
                    action == Actions.Stick2Up || action == Actions.Stick2Down ||
                    action == Actions.Stick2Left || action == Actions.Stick2Right) continue;
                if (action == Actions.L3 || action == Actions.R3) continue; // 摇杆框里设置
                if (action.StartsWith("m", StringComparison.Ordinal) &&
                    action != Actions.MdX && action != Actions.MdY && action != Actions.MdZ && action != Actions.MdMode)
                    continue;
                if (action == Actions.MotionPitchUp || action == Actions.MotionPitchDown ||
                    action == Actions.MotionYawLeft || action == Actions.MotionYawRight ||
                    action == Actions.MotionRollLeft || action == Actions.MotionRollRight ||
                    action == Actions.MotionLock) continue;
                actions.Add(action);
                PointF a = diagram.Anchor(action);
                if (a.X < 0.5f) { leftActions.Add(action); leftCount++; }
                else { rightActions.Add(action); rightCount++; }
            }

            int spacing = Math.Min(44, Math.Max(30, 340 / Math.Max(1, Math.Max(leftCount, rightCount))));
            for (int i = 0; i < leftActions.Count; i++)
            {
                Button b = MakeActionButton(page, leftActions[i], player);
                b.SetBounds(4, 22 + i * spacing, 166, 38);
                diagram.Controls.Add(b);
                left.Add(b);
                list.Add(b);
            }
            for (int i = 0; i < rightActions.Count; i++)
            {
                Button b = MakeActionButton(page, rightActions[i], player);
                b.SetBounds(diagram.Width - 170, 22 + i * spacing, 166, 38);
                diagram.Controls.Add(b);
                right.Add(b);
                list.Add(b);
            }
            _buttons[page] = list;
            page.Tag = page.Tag; // no-op

            /* 兼容旧探针：隐藏列表里放“动作 = 键位”，内容保持完整。 */
            ListBox hk;
            if (_hiddenKeys.TryGetValue(page, out hk))
            {
                hk.BeginUpdate();
                hk.Items.Clear();
                foreach (string a in allowed) hk.Items.Add(LabelOf(a) + " = " + KeyBindingConfig.KeyName(KeyForPlayer((string)page.Tag, player).Get(a)));
                hk.EndUpdate();
            }
            ListBox hp;
            if (_hiddenPads.TryGetValue(page, out hp))
            {
                hp.BeginUpdate();
                hp.Items.Clear();
                foreach (string a in allowed)
                {
                    if (Actions.LibretroIdFor((string)page.Tag, a) < 0) continue;
                    hp.Items.Add(LabelOf(a) + " = " + GamepadMapping.Label(PadForPlayer((string)page.Tag, player).Get(a)));
                }
                hp.EndUpdate();
            }

            Label hint;
            if (_hints.TryGetValue(page, out hint))
            {
                hint.Text = Localization.T(player >= 3
                    ? "3P/4P 只接外接手柄（键盘不参与）；点按键后按手柄键保存。"
                    : "点按钮后按键盘或手柄键：两套同时保存。Esc 取消。");
            }
            CheckBox swap;
            if (_swapBoxes.TryGetValue(page, out swap)) swap.Checked = PadForPlayer((string)page.Tag, player).SwapSticks;
            RefreshButtons(page);
        }

        private Button MakeActionButton(TabPage page, string action, int player)
        {
            KeyCapButton b = new KeyCapButton();
            b.Tag = action;
            b.Font = new Font("Microsoft YaHei", 8.5f);
            b.Click += delegate { BeginCapture(page, action, player, true); };
            return b;
        }

        private static bool IsAnalog(string id)
        {
            string p = (id ?? "").ToLowerInvariant();
            return p == "ps" || p == "ps2" || p == "ps3" || p == "psv" || p == "psp" ||
                p == "xbox" || p == "x360" || p == "n64" || p == "gc" || p == "dc" ||
                p == "wiiu" || p == "3ds";
        }

        private static bool HasStickKeys(string id)
        {
            return IsAnalog(id);
        }

        private static bool HasRightStick(string id)
        {
            string p = (id ?? "").ToLowerInvariant();
            return p == "ps" || p == "ps2" || p == "ps3" || p == "psv" ||
                p == "xbox" || p == "x360" || p == "n64" || p == "gc" || p == "wiiu" || p == "3ds";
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

        private int PlayerFor(TabPage page)
        {
            int p;
            return page != null && _pagePlayer.TryGetValue(page, out p) ? p : 1;
        }

        private KeyBindingConfig KeyForPlayer(string tab, int player)
        {
            if (player <= 1)
            {
                KeyBindingConfig c;
                if (!_platformKeys.TryGetValue(tab, out c)) { c = KeyBindingConfig.CreateDefaultFor(tab); _platformKeys[tab] = c; }
                return c;
            }
            if (player == 2)
            {
                KeyBindingConfig c;
                if (!_platformKeys2.TryGetValue(tab, out c)) { c = KeyBindingConfig.CreateDefaultFor(tab, 2); _platformKeys2[tab] = c; }
                return c;
            }
            /* 3P/4P 无独立键盘；返回 2P 配置只用于显示。 */
            KeyBindingConfig k;
            if (!_platformKeys2.TryGetValue(tab, out k)) { k = KeyBindingConfig.CreateDefaultFor(tab, 2); _platformKeys2[tab] = k; }
            return k;
        }

        private GamepadMapping PadForPlayer(string tab, int player)
        {
            if (player <= 1)
            {
                GamepadMapping m;
                if (!_platformPads.TryGetValue(tab, out m)) { m = GamepadMapping.CreateDefaultFor(tab); _platformPads[tab] = m; }
                return m;
            }
            if (player == 2)
            {
                GamepadMapping m;
                if (!_platformPads2.TryGetValue(tab, out m)) { m = GamepadMapping.CreateDefaultFor(tab); _platformPads2[tab] = m; }
                return m;
            }
            string key = ExtraKey(tab, player);
            GamepadMapping e;
            if (!_extraPads.TryGetValue(key, out e)) { e = GamepadMapping.CreateDefaultFor(tab); _extraPads[key] = e; }
            return e;
        }

        private ListBox HiddenList(TabPage page, string name)
        {
            ListBox lb = new ListBox();
            lb.Name = name;
            lb.Visible = false;
            lb.SetBounds(0, 0, 1, 1);
            page.Controls.Add(lb);
            lb.SendToBack();
            if (name == "keyList") _hiddenKeys[page] = lb;
            else _hiddenPads[page] = lb;
            return lb;
        }

        private static string LabelOf(string action)
        {
            return Localization.T(Actions.Label(action));
        }

        // ---------------------------------------------------------------- 导航

        private void BuildNav()
        {
            _nav = new Panel();
            _nav.SetBounds(12, 8, 344, 660);
            _nav.AutoScroll = true;
            _nav.BackColor = Color.FromArgb(246, 247, 249);
            _nav.BorderStyle = BorderStyle.FixedSingle;
            Controls.Add(_nav);

            int y = 8;
            for (int i = 0; i < _tabs.TabPages.Count; i++)
            {
                TabPage page = _tabs.TabPages[i];
                int index = i;
                SettingsNavButton b = new SettingsNavButton();
                string id = (string)page.Tag;
                b.Icon = PlatformIcons.Create(id, Dpi.S(52));
                b.Line1 = id == PlatformRegistry.GeneralId ? Localization.T("系统键位") : Localization.T(CoreRegistry.FullName(id));
                b.Line2 = id == PlatformRegistry.GeneralId
                    ? Localization.T("快进 / 暂停 / 全屏 / 单帧步进…")
                    : Localization.T("键盘 + 手柄");
                b.Font = new Font("Microsoft YaHei", 9.5f);
                b.Size = new Size(316, 92);
                b.Location = new Point(8, y);
                b.Tag = index;
                b.Click += delegate
                {
                    _tabs.SelectedIndex = index;
                    UpdateNavSelection();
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

        // ---------------------------------------------------------------- 捕获

        private void BeginCapture(TabPage page, string action, int player, bool allowPad)
        {
            _captureAction = action;
            _capturePage = page;
            _capturePlayer = player;
            _captureKeys = ConfigForPage(page);
            _capturePads = allowPad ? PadForPlayer((string)page.Tag, player) : null;
            _captureAllowPad = allowPad;
            _captureStartDown.Clear();
            Label hint = FindControl(page, "keyHint") as Label;
            if (hint != null)
            {
                hint.Text = Localization.T(allowPad
                    ? "请按键盘键或手柄按键…（Esc 取消）"
                    : "请按键盘键…（Esc 取消）");
            }
            if (allowPad)
            {
                Gamepad.State st = Gamepad.Poll(CapturePadIndex());
                for (int g = 1; g <= (int)GamepadInput.RightStick; g++)
                {
                    if (GamepadMapping.IsDown((GamepadInput)g, st)) _captureStartDown.Add((GamepadInput)g);
                }
                _padTimer.Start();
            }
        }

        private int CapturePadIndex()
        {
            return _capturePlayer == 2 ? _pad2Index : (_capturePlayer >= 3 ? Math.Min(3, _capturePlayer - 1) : _pad1Index);
        }

        private void PadTimerTick(object sender, EventArgs e)
        {
            if (_captureAction == null || !_captureAllowPad)
            {
                _padTimer.Stop();
                return;
            }
            Gamepad.State st = Gamepad.Poll(CapturePadIndex());
            if (!st.Connected) return;
            for (int g = 1; g <= (int)GamepadInput.RightStick; g++)
            {
                GamepadInput gi = (GamepadInput)g;
                if (!GamepadMapping.IsDown(gi, st) || _captureStartDown.Contains(gi)) continue;
                _capturePads.Set(_captureAction, gi);
                foreach (string a in Actions.GameActionsFor((string)_capturePage.Tag, _capturePlayer))
                {
                    if (a != _captureAction && _capturePads.Get(a) == gi) _capturePads.Set(a, GamepadInput.None);
                }
                EndCapture(true);
                return;
            }
        }

        private void EndCapture(bool refresh)
        {
            _captureAction = null;
            _capturePage = null;
            _captureKeys = null;
            _capturePads = null;
            _captureStartDown.Clear();
            if (_padTimer != null) _padTimer.Stop();
            TabPage page = CurrentPage;
            if (refresh && page != null)
            {
                RefreshPage(page);
                Label hint = FindControl(page, "keyHint") as Label;
                if (hint != null) hint.Text = Localization.T("已保存。");
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_captureAction == null) return base.ProcessCmdKey(ref msg, keyData);
            Keys k = keyData & Keys.KeyCode;
            if (k == Keys.Escape)
            {
                EndCapture(false);
                TabPage page = CurrentPage;
                Label hint = page == null ? null : FindControl(page, "keyHint") as Label;
                if (hint != null) hint.Text = Localization.T("已取消。");
                return true;
            }
            if (_capturePlayer >= 3)
            {
                /* 3P/4P 只接手柄 */
                return true;
            }
            if (k == Keys.ShiftKey || k == Keys.ControlKey || k == Keys.Menu ||
                k == Keys.LWin || k == Keys.RWin) return true;
            Keys value = keyData & (Keys.Control | Keys.Shift | Keys.KeyCode);
            if ((value & (Keys.Control | Keys.Shift)) != Keys.None)
            {
                TabPage page = CurrentPage;
                Label hint = page == null ? null : FindControl(page, "keyHint") as Label;
                if (hint != null)
                    hint.Text = Localization.T("游戏按键不能带 Ctrl/Shift，请只按一个键。");
                return true;
            }
            _captureKeys.Set(_captureAction, value);
            EndCapture(true);
            return true;
        }

        private void RefreshButtons(TabPage page)
        {
            List<Button> list;
            if (!_buttons.TryGetValue(page, out list)) return;
            int player = PlayerFor(page);
            KeyBindingConfig keys = KeyForPlayer((string)page.Tag, player);
            GamepadMapping pads = PadForPlayer((string)page.Tag, player);
            foreach (Button b in list) SetButtonText(b, keys, pads, (string)page.Tag);
            foreach (Control c in page.Controls)
            {
                Panel p = c as Panel;
                if (p == null) continue;
                foreach (Control b in p.Controls)
                {
                    Button btn = b as Button;
                    if (btn == null || btn.Tag as string == null) continue;
                    SetButtonText(btn, keys, pads, (string)page.Tag);
                }
            }
        }

        private static string StickLabel(string action)
        {
            switch (action)
            {
                case Actions.StickUp: return "上";
                case Actions.StickDown: return "下";
                case Actions.StickLeft: return "左";
                case Actions.StickRight: return "右";
                case Actions.Stick2Up: return "右上";
                case Actions.Stick2Down: return "右下";
                case Actions.Stick2Left: return "右左";
                case Actions.Stick2Right: return "右右";
                case Actions.L3: return "L3";
                case Actions.R3: return "R3";
                default: return action;
            }
        }

        private static void SetButtonText(Button b, KeyBindingConfig keys, GamepadMapping pads, string tab)
        {
            string action = b.Tag as string;
            if (action == null) return;
            string label = action.StartsWith("stick", StringComparison.Ordinal) || action == Actions.L3 || action == Actions.R3
                ? Localization.T(StickLabel(action))
                : Localization.T(Actions.LabelFor(tab, action));
            string key = KeyBindingConfig.KeyName(keys.Get(action));
            string pad = GamepadMapping.LabelShort(pads.Get(action));
            KeyCapButton cap = b as KeyCapButton;
            if (cap != null)
            {
                cap.Line1 = label;
                if (action.StartsWith("stick", StringComparison.Ordinal))
                    cap.Line2 = "K: " + key;
                else if (action == Actions.L3 || action == Actions.R3)
                    cap.Line2 = "K: " + key + "    P: " + (action == Actions.L3 ? "L3" : "R3");
                else
                    cap.Line2 = "K: " + key + "    P: " + pad;
            }
            else
            {
                b.Text = label;
            }
        }

        private void RefreshSystemButtons(TabPage page)
        {
            foreach (Control c in page.Controls)
            {
                KeyCapButton b = c as KeyCapButton;
                if (b == null) continue;
                string action = b.Tag as string;
                if (action == null) continue;
                b.Line1 = Localization.T(Actions.LabelFor(PlatformRegistry.GeneralId, action));
                b.Line2 = "K: " + KeyBindingConfig.KeyName(_system.Get(action));
            }
        }

        // ---------------------------------------------------------------- 摇杆检测/提示

        private void StickTimerTick(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            TabPage page = CurrentPage;
            if (page == null) return;
            ControllerDiagram d;
            if (!_diagrams.TryGetValue(page, out d)) return;
            /* 摇杆数值画在提示行，不额外占控件。 */
            Label hint;
            if (!_hints.TryGetValue(page, out hint)) return;
            if (_captureAction != null) return;
            int idx = PlayerFor(page) == 2 ? _pad2Index : _pad1Index;
            Gamepad.State st = Gamepad.Poll(idx);
            if (!st.Connected)
            {
                hint.Text = Localization.T("手柄未连接：插上 Xbox 兼容手柄后可在这里测试摇杆。");
                return;
            }
            hint.Text = string.Format("LS {0:+0.00;-0.00;0.00} / {1:+0.00;-0.00;0.00}   RS {2:+0.00;-0.00;0.00} / {3:+0.00;-0.00;0.00}   L3 {4}  R3 {5}",
                st.LX, st.LY, st.RX, st.RY,
                (st.Buttons & Gamepad.LeftThumb) != 0 ? "●" : "—",
                (st.Buttons & Gamepad.RightThumb) != 0 ? "●" : "—");
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_stickTimer != null) _stickTimer.Stop();
            if (_padTimer != null) _padTimer.Stop();
            base.OnFormClosed(e);
        }

        private void Commit()
        {
            _captureAction = null;
            if (_padTimer != null) _padTimer.Stop();
            if (_stickTimer != null) _stickTimer.Stop();
        }

        // 兼容旧探针/测试：返回隐藏列表
        private ListBox KeyListOf(TabPage page)
        {
            return page == null ? null : FindControl(page, "keyList") as ListBox;
        }

        private ListBox PadListOf(TabPage page)
        {
            return page == null ? null : FindControl(page, "padList") as ListBox;
        }
    }
}
