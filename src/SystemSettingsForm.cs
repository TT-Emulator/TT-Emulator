using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

namespace RetroTool
{
    /// <summary>
    /// 设置窗口：第一个选项卡是“总设置”（所有机种通用），后面按机种表一项一个选项卡。
    /// 载入 ROM 时只有当前机种的选项卡可选，其它机种页灰掉（防止改错核心/存档）。
    /// 没载入 ROM 时所有选项卡都能调（提前配置）。
    /// 机种清单在 PlatformRegistry；加机种只改那张表 + 这里对应的内容。
    /// </summary>
    internal sealed class SystemSettingsForm : Form
    {
        private ScaleMode _scaleMode;
        private InactiveMode _inactiveMode;
        private int _volume;
        private string _audioDevice;
        private bool _speedMuteAudio;
        private string _gbModel;
        private string _gbPalette;
        private bool _sgbBorders;
        private bool _bootAnimation;

        private string _ndsLayout;
        private string _ndsPortrait;
        private int _ndsScreenGap;
        private string _ndsTouchMode;
        private string _ndsConsoleMode;
        private bool _ndsBootDirectly;

        private bool _windowFree;
        private CheckBox _windowFreeBox;
        private ComboBox _ndsViewBox;
        private bool _ndsSplitView;
        private bool _ndsViewFree;
        private bool _ndsViewDirty;
        private string _ndsGbaPath;
        private TextBox _ndsGbaBox;
        private bool _ndsGbaAsk;
        private CheckBox _ndsGbaAskBox;
        private string _ndsAudioInterp;
        private ComboBox _ndsInterpBox;

        private bool _ndsBottomTopmost;
        private bool _ndsBottomChromeless;
        private bool _ndsBottomFullscreen;
        private bool _threeDsDual;
        private bool _threeDsDualDirty;
        private string _threeDsPortrait;
        private ComboBox _tdsPortraitBox;
        private string _threedMode = "off";
        private int _threedFactor = 100;
        private bool _motion3d;
        private float _motionSpeed = 2.8f;
        private float _motionReturn = 6.0f;
        private TrackBar _motionSpeedBar;
        private TrackBar _motionReturnBar;
        private string _micSource = "none";
        private string _camImage = "";
        private string _backgroundImage = "";
        private TextBox _backgroundBox;
        private bool _fullscreenWanted;
        private CheckBox _fullscreenBox;
        private CheckBox _simpleBox;
        private ComboBox _scanCombo;
        private ToolTip _placeholderTip;
        private string _theme = "light";
        private string _language = "zh-CN";
        private ComboBox _languageBox;
        private ComboBox _themeBox;
        private CheckBox _ndsChromelessBox;
        private CheckBox _ndsFullscreenBox;
        private CheckBox _tdsDualBox;
        private CheckBox _tdsChromelessBox;
        private CheckBox _tdsFullscreenBox;
        private CheckBox _tdsTopmostBox;
        private CheckBox _tdsMotionBox;
        private ComboBox _tds3dMode;
        private ComboBox _tds3dFactor;
        private ComboBox _tdsMicBox;
        private TextBox _tdsCamBox;

        /* ---- PSP ---- */
        private string _pspResolution = "480x272";
        private string _pspCpuCore = "JIT";
        private bool _pspAutoFrameSkip;
        private bool _pspFastMemory = true;
        private bool _pspFrameDup = true;
        private ComboBox _pspResBox;
        private ComboBox _pspCpuBox;
        private CheckBox _pspAutoSkipBox;
        private CheckBox _pspFastMemBox;
        private CheckBox _pspFrameDupBox;

        private CheckBox _ndsBottomTopBox;
        private ComboBox _ndsLayoutBox;
        private ComboBox _ndsPortraitBox;
        private NumericUpDown _ndsGapBox;
        private ComboBox _ndsTouchBox;
        private ComboBox _ndsConsoleBox;
        private CheckBox _ndsBootBox;

        /* ---- 核心选择 / PS 记忆卡 ---- */
        private readonly Dictionary<string, string> _coreSelections;
        private readonly Dictionary<string, ComboBox> _coreBoxes = new Dictionary<string, ComboBox>(StringComparer.Ordinal);
        private readonly Dictionary<string, Label> _coreStatus = new Dictionary<string, Label>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _coreLastGood = new Dictionary<string, int>(StringComparer.Ordinal);
        private string _psMemoryCard;
        private string _psCard2;
        private bool _simpleSettings;
        private int _scanlines;
        private readonly Dictionary<string, bool> _rewindOn = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _rewindSec = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private TextBox _psCardBox;
        private TextBox _psCard2Box;
        private Label _psCardStatus;
        private string _ssRegion = "auto";
        private string _ssCart = "auto";
        private ComboBox _ssRegionBox;
        private ComboBox _ssCartBox;
        private static readonly string[] SsRegionValues = { "auto", "jp", "na", "eu" };
        private static readonly string[] SsRegionLabels = { "自动（按盘）", "日本", "北美", "欧洲" };
        private static readonly string[] SsCartValues = { "auto", "none", "backup", "extram1", "extram4" };
        private static readonly string[] SsCartLabels =
        {
            "自动（按游戏）", "不插卡", "后备内存卡（Backup RAM）", "1MB 扩展内存卡", "4MB 扩展内存卡"
        };
        public string ResultSsRegion
        {
            get
            {
                int i = _ssRegionBox == null ? Array.IndexOf(SsRegionValues, _ssRegion) : _ssRegionBox.SelectedIndex;
                return (i >= 0 && i < SsRegionValues.Length) ? SsRegionValues[i] : "auto";
            }
        }
        public string ResultSsCart
        {
            get
            {
                int i = _ssCartBox == null ? Array.IndexOf(SsCartValues, _ssCart) : _ssCartBox.SelectedIndex;
                return (i >= 0 && i < SsCartValues.Length) ? SsCartValues[i] : "auto";
            }
        }
        private int _pad1Index;
        private int _pad2Index;
        private bool _rumbleEnabled;
        private ComboBox _pad1Box;
        private ComboBox _pad2Box;
        private CheckBox _rumbleBox;
        public int ResultPad1Index { get { return _pad1Box == null ? _pad1Index : _pad1Box.SelectedIndex; } }
        public int ResultPad2Index { get { return _pad2Box == null ? _pad2Index : _pad2Box.SelectedIndex; } }
        public bool ResultRumbleEnabled { get { return _rumbleBox == null ? _rumbleEnabled : _rumbleBox.Checked; } }
        public Dictionary<string, string> ResultCoreSelections { get; private set; }
        public string ResultPsMemoryCard { get { return _psMemoryCard; } }
        public string ResultPsCard2 { get { return _psCard2; } }
        public Dictionary<string, bool> ResultRewindOn { get { return _rewindOn; } }
        public Dictionary<string, int> ResultRewindSec { get { return _rewindSec; } }
        public bool ResultSimpleSettings { get { return _simpleSettings; } }
        public int ResultScanlines { get { return _scanlines; } }
        public string ResultTheme { get { return _theme; } }
        public string ResultLanguage { get { return _language; } }

        private ComboBox _scale;
        private ComboBox _inactive;
        private ComboBox _device;
        private ComboBox _speedAudio;
        private ComboBox _gbModelBox;
        private ComboBox _gbPaletteBox;
        private CheckBox _sgbBordersBox;
        private CheckBox _bootAnimBox;
        private Button _btnTest;
        private Button _btnOk;
        private Button _btnCancel;
        private Button _refreshButton;
        private Label _refreshStatus;
        private TabControl _tabs;
        private Panel _nav;
        private readonly List<Button> _navButtons = new List<Button>();
        private Label _lblLock;
        private AudioDeviceInfo[] _deviceList;

        /// <summary>正在运行机种的选项卡 id；空 = 未载入 ROM，全部可调。</summary>
        private readonly string _lockedTabId;
        private int _lockedTabIndex = -1;

        public ScaleMode ResultScaleMode
        {
            get { return _scaleMode; }
        }

        public InactiveMode ResultInactiveMode
        {
            get { return _inactiveMode; }
        }

        /// <summary>0~100 的主音量。</summary>
        public int ResultVolume
        {
            get { return _volume; }
        }

        /// <summary>选择的输出设备名；空字符串表示系统默认设备。</summary>
        public string ResultAudioDevice
        {
            get { return _audioDevice; }
        }

        /// <summary>变速时是否静音（false = 变调跟随速度）。</summary>
        public bool ResultSpeedMuteAudio
        {
            get { return _speedMuteAudio; }
        }

        /// <summary>GB 机型：Auto 或核心的 mgba_gb_model 取值。</summary>
        public string ResultGbModel
        {
            get { return _gbModel; }
        }

        /// <summary>默认调色板名（与核心 mgba_gb_colors 的预设名一致）。</summary>
        public string ResultGbPalette
        {
            get { return _gbPalette; }
        }

        /// <summary>SGB 机型是否显示边框。</summary>
        public bool ResultSgbBorders
        {
            get { return _sgbBorders; }
        }

        /// <summary>是否播放开机画面（GBA BIOS / GB BIOS）。</summary>
        public bool ResultBootAnimation
        {
            get { return _bootAnimation; }
        }

        /// <summary>NDS 屏幕布局（Top/Bottom / Left/Right / Top Only / …）。</summary>
        public string ResultNdsLayout
        {
            get { return _ndsLayout; }
        }

        /// <summary>NDS 竖屏：Off / CW / CCW。</summary>
        public string ResultNdsPortrait
        {
            get
            {
                if (_ndsPortraitBox == null) return _ndsPortrait;
                return _ndsPortraitBox.SelectedIndex == 0 ? "Off" :
                    (_ndsPortraitBox.SelectedIndex == 1 ? "CW" : "CCW");
            }
        }

        /// <summary>NDS 双屏之间的像素间距。</summary>
        public int ResultNdsScreenGap
        {
            get { return _ndsScreenGap; }
        }

        /// <summary>NDS 触摸方式（Mouse / Touch / Joystick）。</summary>
        public string ResultNdsTouchMode
        {
            get { return _ndsTouchMode; }
        }

        /// <summary>NDS 控制台模式（DS / DSi）。</summary>
        public string ResultNdsConsoleMode
        {
            get { return _ndsConsoleMode; }
        }

        /// <summary>NDS 是否跳过 BIOS 开机画面直接启动。</summary>
        public bool ResultNdsBootDirectly
        {
            get { return _ndsBootDirectly; }
        }

        /// <summary>NDS 屏幕呈现："Split"（分离式 + 转轴）或 "Combined"（上下贴合）。</summary>
        public string ResultNdsView
        {
            get
            {
                if (_ndsViewBox == null) return "Split";
                if (_ndsViewBox.SelectedIndex == 2) return "Free";
                return _ndsViewBox.SelectedIndex == 0 ? "Split" : "Combined";
            }
        }

        /// <summary>用户是否在设置里手动改过“屏幕呈现”。</summary>
        public bool ResultNdsViewDirty
        {
            get { return _ndsViewDirty; }
        }

        /// <summary>载入 NDS 时是否弹窗询问 Slot-2（settings.ndsgbaask）。</summary>
        public bool ResultNdsGbaAsk
        {
            get { return _ndsGbaAskBox != null && _ndsGbaAskBox.Checked; }
        }

        /// <summary>NDS 双窗口：主窗口只显示上屏，下屏放独立窗口（可拖到触摸显示器）。</summary>
        /// <summary>兼容旧调用：Free 布局现在就是双窗口。</summary>
        public bool ResultNdsDualScreen
        {
            get { return ResultNdsView == "Free"; }
        }

        /// <summary>下屏独立窗口是否置顶。</summary>
        public bool ResultNdsBottomTopmost
        {
            get { return _ndsBottomTopBox != null && _ndsBottomTopBox.Checked; }
        }

        /// <summary>用户在 NDS 页点了“重置画面布局”。</summary>
        public bool ResultNdsLayoutReset
        {
            get { return _resetNdsLayout; }
        }

        private bool _resetNdsLayout;

        /// <summary>NDS 音频插值：None / Cosine / Cubic（发毛就换）。</summary>
        public string ResultNdsAudioInterp
        {
            get { return _ndsInterpBox == null ? _ndsAudioInterp : (string)_ndsInterpBox.SelectedItem; }
        }

        /// <summary>Slot-2 GBA 卡路径；空 = 不插卡。</summary>
        public string ResultNdsGbaPath
        {
            get { return _ndsGbaPath == null ? "" : _ndsGbaPath.Trim(); }
        }

        /// <summary>窗口解锁：自由拖动/缩放，不再自动调整。</summary>
        public bool ResultNdsBottomChromeless { get { return _ndsBottomChromeless; } }
        public bool ResultNdsBottomFullscreen { get { return _ndsBottomFullscreen; } }
        public bool ResultThreeDsDual { get { return _tdsDualBox == null ? _threeDsDual : _tdsDualBox.Checked; } }
        public bool ResultThreeDsDualDirty { get { return _threeDsDualDirty; } }
        public string ResultThreeDsPortrait
        {
            get
            {
                if (_tdsPortraitBox == null) return _threeDsPortrait;
                return _tdsPortraitBox.SelectedIndex == 0 ? "Off" :
                    (_tdsPortraitBox.SelectedIndex == 1 ? "CW" : "CCW");
            }
        }
        public bool ResultThreeDsChromeless { get { return _ndsBottomChromeless; } }
        public bool ResultThreeDsFullscreen { get { return _ndsBottomFullscreen; } }
        public bool ResultThreeDsTopmost { get { return _ndsBottomTopmost; } }
        public bool ResultMotion3d { get { return _motion3d; } }
        public float ResultMotionSpeed { get { return _motionSpeed; } }
        public float ResultMotionReturn { get { return _motionReturn; } }
        public string ResultMicSource { get { return _micSource; } }
        public string ResultCamImage { get { return _camImage; } }
        public string ResultThreedMode { get { return _threedMode; } }
        public int ResultThreedFactor { get { return _threedFactor; } }
        public bool ResultFullscreen { get { return _fullscreenWanted; } }
        public string ResultBackgroundImage { get { return _backgroundImage; } }

        public string ResultPspResolution
        {
            get
            {
                int i = _pspResBox == null ? -1 : _pspResBox.SelectedIndex;
                return (i >= 0 && i < PspResolutionValues.Length) ? PspResolutionValues[i] : _pspResolution;
            }
        }

        public string ResultPspCpuCore
        {
            get
            {
                int i = _pspCpuBox == null ? -1 : _pspCpuBox.SelectedIndex;
                return (i >= 0 && i < PspCpuValues.Length) ? PspCpuValues[i] : _pspCpuCore;
            }
        }

        public bool ResultPspAutoFrameSkip
        {
            get { return _pspAutoSkipBox != null ? _pspAutoSkipBox.Checked : _pspAutoFrameSkip; }
        }

        public bool ResultPspFastMemory
        {
            get { return _pspFastMemBox != null ? _pspFastMemBox.Checked : _pspFastMemory; }
        }

        public bool ResultPspFrameDup
        {
            get { return _pspFrameDupBox != null ? _pspFrameDupBox.Checked : _pspFrameDup; }
        }

        /// <summary>选/清除背景图时立即触发（不用等“确定”）。</summary>
        public event EventHandler BackgroundChanged;

        public bool ResultWindowFree
        {
            get { return _windowFreeBox != null && _windowFreeBox.Checked; }
        }

        /// <summary>选项卡数量（含总设置），给测试用。</summary>
        internal int TabCount
        {
            get { return _tabs == null ? 0 : _tabs.TabPages.Count; }
        }

        /// <summary>该选项卡在当前状态能否被选中：总设置永远可，锁定时只有当前机种可。</summary>
        internal bool IsTabAllowed(int index)
        {
            if (index < 0) return false;
            if (_lockedTabIndex < 0) return true;
            return index == 0 || index == _lockedTabIndex;
        }

        internal TabControl Tabs
        {
            get { return _tabs; }
        }

        private static readonly string[] NdsLayoutValues =
        {
            "Top/Bottom", "Bottom/Top", "Left/Right", "Right/Left", "Top Only", "Bottom Only"
        };
        private static readonly string[] NdsLayoutLabels =
        {
            "上下（上屏在上）", "上下（下屏在上）", "左右（上屏在左）", "左右（下屏在左）",
            "只显示上屏", "只显示下屏"
        };
        private static readonly string[] NdsTouchValues = { "Mouse", "Touch", "Joystick" };
        private static readonly string[] NdsTouchLabels =
        {
            "鼠标（点画面就是触摸屏）", "触摸（真实触摸屏设备）", "摇杆（模拟触摸）"
        };
        private static readonly string[] NdsConsoleValues = { "DS", "DSi" };
        private static readonly string[] NdsConsoleLabels = { "DS（兼容性最好）", "DSi（部分 DSi 专用游戏）" };

        /* ---- PSP 选项（核心键值 / 界面文字） ---- */
        private static readonly string[] PspResolutionValues = { "480x272", "960x544", "1440x816" };
        private static readonly string[] PspResolutionLabels =
        {
            "1x（480×272，真机）", "2x（960×544，更清晰）", "3x（1440×816，很吃显卡）"
        };
        private static readonly string[] PspCpuValues = { "JIT", "IR JIT", "Interpreter" };
        private static readonly string[] PspCpuLabels =
        {
            "Dynarec（JIT，最快，推荐）", "IR 解释器（较慢，兼容性备选）", "解释器（最慢，排查用）"
        };

        public SystemSettingsForm(ScaleMode mode, InactiveMode inactive, int volume, string audioDevice,
            bool speedMuteAudio, string gbModel, string gbPalette, bool sgbBorders, bool bootAnimation,
            string lockedTabId, string ndsLayout, int ndsScreenGap, string ndsTouchMode,
            string ndsConsoleMode, bool ndsBootDirectly, string ndsView, string ndsGbaPath,
            bool ndsGbaAsk, string ndsAudioInterp, bool ndsDualScreen, bool ndsBottomTopmost, bool windowFree,
            bool ndsBottomChromeless, bool ndsBottomFullscreen, bool threeDsDual,
            string threed, int threedFactor, bool motion3d, string micSource, string camImage, bool fullscreen, string backgroundImage,
            float motionSpeed, float motionReturn,
            string pspResolution = "480x272", string pspCpuCore = "JIT", bool pspAutoFrameSkip = false,
            bool pspFastMemory = true, bool pspFrameDup = true,
            Dictionary<string, string> coreSelections = null, string psMemoryCard = null, string psCard2 = null,
            int pad1Index = 0, int pad2Index = 1, bool rumbleEnabled = true, string ndsPortrait = "Off",
            string threeDsPortrait = "Off", string ssRegion = "auto", string ssCart = "auto",
            Dictionary<string, bool> rewindOn = null, Dictionary<string, int> rewindSec = null,
            bool simpleSettings = false, int scanlines = 0, string theme = "light", string language = "zh-CN")
        {
            _traceWatch.Restart();
            _scaleMode = mode;
            _inactiveMode = inactive;
            _volume = volume;
            _audioDevice = audioDevice == null ? "" : audioDevice;
            _speedMuteAudio = speedMuteAudio;
            _gbModel = GbDisplay.IsKnownModel(gbModel) ? gbModel : GbDisplay.AutoModel;
            _gbPalette = GbDisplay.IsKnownPalette(gbPalette) ? gbPalette : GbDisplay.DefaultPalette;
            _sgbBorders = sgbBorders;
            _bootAnimation = bootAnimation;
            _lockedTabId = lockedTabId;
            _ndsLayout = IsOneOf(ndsLayout, NdsLayoutValues) ? ndsLayout : "Top/Bottom";
            _ndsPortrait = string.Equals(ndsPortrait, "CW", StringComparison.OrdinalIgnoreCase) ? "CW" :
                (string.Equals(ndsPortrait, "CCW", StringComparison.OrdinalIgnoreCase) ? "CCW" : "Off");
            _threeDsPortrait = string.Equals(threeDsPortrait, "CW", StringComparison.OrdinalIgnoreCase) ? "CW" :
                (string.Equals(threeDsPortrait, "CCW", StringComparison.OrdinalIgnoreCase) ? "CCW" : "Off");
            _ndsScreenGap = Math.Max(0, Math.Min(200, ndsScreenGap));
            _ndsTouchMode = IsOneOf(ndsTouchMode, NdsTouchValues) ? ndsTouchMode : "Touch";
            _ndsConsoleMode = IsOneOf(ndsConsoleMode, NdsConsoleValues) ? ndsConsoleMode : "DS";
            _ndsBootDirectly = ndsBootDirectly;
            _ndsGbaPath = ndsGbaPath == null ? "" : ndsGbaPath;
            _ndsGbaAsk = ndsGbaAsk;
            _ndsAudioInterp = string.IsNullOrEmpty(ndsAudioInterp) ? "Cubic" : ndsAudioInterp;
            _ndsBottomTopmost = ndsBottomTopmost;
            _ndsViewFree = string.Equals(ndsView, "Free", StringComparison.OrdinalIgnoreCase);
            _ndsSplitView = !_ndsViewFree && !string.Equals(ndsView, "Combined", StringComparison.OrdinalIgnoreCase);
            _windowFree = windowFree;
            _ndsBottomChromeless = ndsBottomChromeless;
            _ndsBottomFullscreen = ndsBottomFullscreen;
            _threeDsDual = threeDsDual;
            _threedMode = string.IsNullOrEmpty(threed) ? "off" : threed;
            _threedFactor = threedFactor < 60 ? 60 : (threedFactor > 100 ? 100 : threedFactor);
            _motion3d = motion3d;
            _micSource = string.IsNullOrEmpty(micSource) ? "none" : micSource;
            _camImage = camImage == null ? "" : camImage;
            _backgroundImage = backgroundImage == null ? "" : backgroundImage;
            _fullscreenWanted = fullscreen;
            _pspResolution = IsOneOf(pspResolution, PspResolutionValues) ? pspResolution : "480x272";
            _pspCpuCore = IsOneOf(pspCpuCore, PspCpuValues) ? pspCpuCore : "JIT";
            _pspAutoFrameSkip = pspAutoFrameSkip;
            _pspFastMemory = pspFastMemory;
            _pspFrameDup = pspFrameDup;
            _coreSelections = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (coreSelections != null)
            {
                foreach (KeyValuePair<string, string> kv in coreSelections)
                {
                    if (!string.IsNullOrEmpty(kv.Value)) _coreSelections[kv.Key] = kv.Value;
                }
            }
            _psMemoryCard = string.IsNullOrEmpty(psMemoryCard) ? MemoryCardManager.DefaultCardPath : psMemoryCard;
            _psCard2 = string.IsNullOrEmpty(psCard2) ? Path.Combine(StorageLayout.PlatformSaveRoot(RetroPlatform.PS), "memorycard2.mcd") : psCard2;
            _ssRegion = IsOneOf(ssRegion, SsRegionValues) ? ssRegion : "auto";
            _ssCart = IsOneOf(ssCart, SsCartValues) ? ssCart : "auto";
            _theme = string.IsNullOrEmpty(theme) ? "light" : theme;
            _language = string.IsNullOrEmpty(language) ? "zh-CN" : language;
            _simpleSettings = simpleSettings;
            _scanlines = Math.Max(0, Math.Min(100, scanlines));
            if (rewindOn != null) foreach (var kv in rewindOn) _rewindOn[kv.Key] = kv.Value;
            if (rewindSec != null) foreach (var kv in rewindSec) _rewindSec[kv.Key] = kv.Value;
            _pad1Index = Math.Max(0, Math.Min(3, pad1Index));
            _pad2Index = Math.Max(0, Math.Min(3, pad2Index));
            _rumbleEnabled = rumbleEnabled;

            Text = "系统设置";
            ClientSize = new Size(1160, 760);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = SystemColors.Control;
            Font = new Font("Microsoft YaHei", 9f);

            _tabs = new TabControl();
            _tabs.SetBounds(420, 8, 720, 596);
            _tabs.Selecting += TabsSelecting;
            /* 程序改 SelectedIndex 不触发 Selecting（WinForms 只在用户切换时给 TCN_SELCHANGING），
               所以再兜一层：一旦落到被锁的页，立刻弹回当前机种页。 */
            _tabs.SelectedIndexChanged += delegate
            {
                if (_lockedTabIndex > 0 && !IsTabAllowed(_tabs.SelectedIndex))
                {
                    _tabs.SelectedIndex = _lockedTabIndex;
                }
                UpdateNavSelection();
            };
            Controls.Add(_tabs);

            BuildGeneralTab();
            STrace("general");
            BuildPlatformTabs();
            STrace("platform_tabs");
            AddRewindSections();
            STrace("rewind_sections");
            ApplyThemeToForm();
            STrace("theme");

            // 锁定：运行 ROM 时只放开当前机种（总设置永远可用）
            if (!string.IsNullOrEmpty(_lockedTabId))
            {
                for (int i = 1; i < _tabs.TabPages.Count; i++)
                {
                    if (string.Equals((string)_tabs.TabPages[i].Tag, _lockedTabId, StringComparison.Ordinal))
                    {
                        _lockedTabIndex = i;
                        break;
                    }
                }
                if (_lockedTabIndex > 0)
                {
                    DisableContents(_tabs.TabPages[_lockedTabIndex], false);
                }
            }

            for (int i = 1; i < _tabs.TabPages.Count; i++)
            {
                if (_lockedTabIndex >= 0 && i != _lockedTabIndex)
                {
                    DisableContents(_tabs.TabPages[i], true);
                }
            }

            _tabs.SelectedIndex = _lockedTabIndex > 0 ? _lockedTabIndex : 0;

            _btnOk = new Button();
            _btnOk.Text = "确定";
            _btnOk.SetBounds(796, 612, 84, 32);
            _btnOk.Click += BtnOkClick;
            Controls.Add(_btnOk);

            _btnCancel = new Button();
            _btnCancel.Text = "取消";
            _btnCancel.SetBounds(890, 612, 84, 32);
            _btnCancel.DialogResult = DialogResult.Cancel;
            Controls.Add(_btnCancel);

            /* 设置页平时只读核心缓存、不扫描核心；用户加了新核心/BIOS 时点这个按钮强制重扫。 */
            _refreshButton = new Button();
            _refreshButton.Text = "刷新核心/BIOS";
            _refreshButton.SetBounds(596, 612, 150, 32);
            _refreshButton.Click += delegate { RefreshCoresAndBios(); };
            Controls.Add(_refreshButton);

            _refreshStatus = new Label();
            _refreshStatus.SetBounds(420, 616, 168, 22);
            _refreshStatus.ForeColor = Color.FromArgb(70, 76, 86);
            _refreshStatus.AutoEllipsis = true;
            Controls.Add(_refreshStatus);

            AcceptButton = _btnOk;
            CancelButton = _btnCancel;

            /* 锁定状态提示条（放在 Dpi.ScaleForm 之前，才会跟着缩放）。 */
            _lblLock = new Label();
            _lblLock.SetBounds(420, 660, 700, 28);
            _lblLock.Text = _lockedTabId == null
                ? ""
                : "正在运行 " + LockedPlatformName() + "：只能修改本机种的选项卡（其它机种已锁定）。";
            Controls.Add(_lblLock);

            BuildNav();
            STrace("nav");
            RefreshDevices();
            LogDpi("before ScaleForm");
            Dpi.ScaleForm(this);
            LogDpi("after ScaleForm");
            STrace("scale_form");
            Shown += delegate { LogDpi("shown"); };
            _device.DropDownWidth = Dpi.S(460);

            /* 页签头隐藏，改用左侧图标按钮导航（滚轮可滚动）。 */
            _tabs.Appearance = TabAppearance.FlatButtons;
            _tabs.ItemSize = new Size(0, 1);
            _tabs.SizeMode = TabSizeMode.Fixed;
            _tabs.Multiline = false;
            Localization.Apply(this);
        }

        // ---------------------------------------------------------------- 左侧导航

        /// <summary>设置页构造分阶段耗时（RETROTOOL_SETTINGS_TRACE=1 → notes\settings-trace.log）。</summary>
        private static readonly System.Diagnostics.Stopwatch _traceWatch = new System.Diagnostics.Stopwatch();

        private static void STrace(string step)
        {
            if (Environment.GetEnvironmentVariable("RETROTOOL_SETTINGS_TRACE") != "1") return;
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "settings-trace.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " +" + _traceWatch.ElapsedMilliseconds + "ms " + step + "\r\n",
                    System.Text.Encoding.UTF8);
            }
            catch { }
        }

        private bool _responsiveBusy;

        /// <summary>
        /// 按当前窗口/标签页实际宽度收口：标签页可滚动，宽控件收窄，同级控件重叠时下移。
        /// 不假设 DPI 一定是 100% 或 300%，缩放后的真实像素由 Dpi.ScaleForm 决定。
        /// </summary>
        private void ApplyResponsiveLayout()
        {
            if (_responsiveBusy || _tabs == null || _tabs.TabPages.Count == 0) return;
            _responsiveBusy = true;
            try
            {
                if (_nav != null)
                {
                    int navW = Math.Min(Dpi.S(400), Math.Max(Dpi.S(140), ClientSize.Width / 3));
                    _nav.Width = navW;
                    _nav.Height = Math.Max(Dpi.S(300), ClientSize.Height - _nav.Top - Dpi.S(16));
                    _tabs.Left = _nav.Right + Dpi.S(8);
                }
                _tabs.Width = Math.Max(Dpi.S(300), ClientSize.Width - _tabs.Left - Dpi.S(12));
                /* 底部要给“确定/取消”留一条按钮栏：tabs 不能再铺到窗口底，
                   否则 300% DPI 下 TabControl 会压住按钮（SettingsTabsTest 会红）。 */
                int tabsAvail = ClientSize.Height - _tabs.Top - Dpi.S(64);
                _tabs.Height = Math.Max(Dpi.S(300), Math.Min(tabsAvail, Dpi.S(596)));
                if (_btnOk != null)
                {
                    _btnOk.Left = Math.Max(Dpi.S(8), ClientSize.Width - Dpi.S(180));
                    _btnOk.Top = Math.Max(Dpi.S(8), ClientSize.Height - Dpi.S(48));
                    _btnCancel.Left = Math.Max(Dpi.S(8), ClientSize.Width - Dpi.S(90));
                    _btnCancel.Top = _btnOk.Top;
                }
                foreach (TabPage page in _tabs.TabPages)
                {
                    page.AutoScroll = true;
                    int avail = Math.Max(Dpi.S(360), page.ClientSize.Width - Dpi.S(8));
                    bool narrow = page.ClientSize.Width < Dpi.S(560);
                    int maxBottom = 0;
                    int maxRight = 0;
                    foreach (Control c in page.Controls)
                    {
                        if (!c.Visible) continue;
                        if (c.Left < Dpi.S(4)) c.Left = Dpi.S(4);
                        if (!narrow)
                        {
                            if (c.Width > avail) c.Width = avail;
                            if (c.Right > avail) c.Left = Math.Max(Dpi.S(4), avail - c.Width);
                            GroupBox gb = c as GroupBox;
                            if (gb != null) AdjustGroup(gb);
                        }
                        if (c.Bottom > maxBottom) maxBottom = c.Bottom;
                        if (c.Right > maxRight) maxRight = c.Right;
                    }
                    if (!narrow) ResolvePageOverlaps(page, avail);
                    page.AutoScrollMinSize = new Size(narrow ? maxRight + Dpi.S(8) : 0,
                        Math.Max(maxBottom + Dpi.S(8), page.ClientSize.Height));
                }
            }
            finally { _responsiveBusy = false; }
        }

        private void AdjustGroup(GroupBox gb)
        {
            int avail = Math.Max(Dpi.S(300), gb.ClientSize.Width - Dpi.S(8));
            foreach (Control c in gb.Controls)
            {
                if (!c.Visible) continue;
                if (c.Right > avail)
                {
                    if (c is ComboBox || c is TextBox || c is Button)
                    {
                        c.Width = Math.Max(Dpi.S(40), avail - c.Left);
                    }
                    else
                    {
                        c.Left = Math.Max(0, avail - c.Width);
                    }
                }
                if (c.Bottom > gb.ClientSize.Height) gb.Height = c.Bottom + Dpi.S(6);
            }
        }

        private void ResolvePageOverlaps(TabPage page, int avail)
        {
            var list = new List<Control>();
            foreach (Control c in page.Controls) if (c.Visible) list.Add(c);
            list.Sort(delegate (Control a, Control b) { return a.Top.CompareTo(b.Top); });
            for (int i = 0; i < list.Count; i++)
            {
                Control a = list[i];
                if (a is GroupBox || a is Panel) continue;
                for (int j = i + 1; j < list.Count; j++)
                {
                    Control b = list[j];
                    if (b is GroupBox || b is Panel) continue;
                    Rectangle r = Rectangle.Intersect(a.Bounds, b.Bounds);
                    if (r.IsEmpty) continue;
                    long inter = (long)r.Width * r.Height;
                    long min = Math.Min((long)a.Width * a.Height, (long)b.Width * b.Height);
                    if (min > 0 && inter * 100 / min < 10) continue;
                    b.Top = a.Bottom + Dpi.S(4);
                }
            }
        }
        private void LogDpi(string tag)
        {
            if (Environment.GetEnvironmentVariable("RETROTOOL_DPI_LOG") != "1") return;
            try
            {
                string p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "dpi.log");
                Directory.CreateDirectory(Path.GetDirectoryName(p));
                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                File.AppendAllText(p, DateTime.Now.ToString("HH:mm:ss.fff") + " " + tag +
                    " factor=" + Dpi.Factor.ToString("0.###") +
                    " client=" + ClientSize.Width + "x" + ClientSize.Height +
                    " bounds=" + Bounds +
                    " nav=" + (_nav == null ? "null" : _nav.Bounds.ToString()) +
                    " tabs=" + (_tabs == null ? "null" : _tabs.Bounds.ToString()) +
                    " wa=" + wa + "\r\n", Encoding.UTF8);
            }
            catch { }
        }

        private void BuildNav()
        {
            _nav = new Panel();
            _nav.SetBounds(12, 8, 400, 632);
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
                b.Line1 = id == PlatformRegistry.GeneralId ? Localization.T("系统设置") : Localization.T(CoreRegistry.FullName(id));
                b.Line2 = id == PlatformRegistry.GeneralId ? Localization.T("所有机种通用") : Localization.T(CoreRegistry.CoreSummaryCached(id));
                b.Font = new Font("Microsoft YaHei", 9.5f);
                b.Size = new Size(368, 100);
                b.Location = new Point(8, y);
                b.Tag = index;
                b.Cursor = Cursors.Hand;
                b.Click += delegate
                {
                    if (!IsTabAllowed(index))
                    {
                        ShowLockHint(index);
                        return;
                    }
                    _tabs.SelectedIndex = index;
                    UpdateNavSelection();
                };
                _nav.Controls.Add(b);
                _navButtons.Add(b);
                y += 106;
            }

            _nav.AutoScrollMinSize = new Size(0, y + 8);
            UpdateNavSelection();
        }

        private void UpdateNavSelection()
        {
            for (int i = 0; i < _navButtons.Count; i++)
            {
                SettingsNavButton nb = _navButtons[i] as SettingsNavButton;
                if (nb != null && nb.IsAction) continue;
                bool selected = _tabs != null && i == _tabs.SelectedIndex;
                bool allowed = IsTabAllowed(i);
                if (nb != null)
                {
                    nb.Selected = selected;
                    nb.Allowed = allowed;
                    nb.Font = new Font("Microsoft YaHei", 12.5f, selected ? FontStyle.Bold : FontStyle.Regular);
                    nb.Invalidate();
                    if (selected && _nav != null) _nav.ScrollControlIntoView(nb);
                }
            }
        }

        // ---------------------------------------------------------------- BIOS / 提示

        private Button AddHelp(Control parent, int x, int y, string text)
        {
            Button b = new Button();
            b.Text = "?";
            b.Font = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Color.FromArgb(150, 158, 170);
            b.BackColor = Color.FromArgb(244, 246, 249);
            b.Size = new Size(22, 22);
            b.Location = new Point(x, y);
            b.TabStop = false;
            b.Cursor = Cursors.Help;
            b.Click += delegate
            {
                MessageBox.Show(this, text, "说明", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            parent.Controls.Add(b);
            return b;
        }

        private string BiosStatusText(string platformId)
        {
            if (platformId == "gbc")
            {
                return "BIOS 状态（cores\\<机种>\\bios 目录）：gb_bios.bin " + BiosStatus(platformId, "gb_bios.bin") +
                    " · gbc_bios.bin " + BiosStatus(platformId, "gbc_bios.bin") +
                    " · sgb_bios.bin " + BiosStatus(platformId, "sgb_bios.bin");
            }
            if (platformId == "nds")
            {
                return "BIOS（cores\\<机种>\\bios）：bios7 " + BiosStatus(platformId, "bios7.bin") +
                    " · bios9 " + BiosStatus(platformId, "bios9.bin") +
                    " · firmware " + BiosStatus(platformId, "firmware.bin");
            }
            if (platformId == "nes")
            {
                return "FDS BIOS（cores\\NINTENDO_ENTERTAINMENT_SYSTEM\\bios\\disksys.rom）：" + BiosStatus(platformId, "disksys.rom") +
                    "\r\n普通 .nes 不需要；磁碟机 .fds 才需要。";
            }
            if (platformId == "pce")
            {
                return "PCE CD BIOS（cores\\NEC_PC_ENGINE\\bios\\syscard3.pce）：" + BiosStatus(platformId, "syscard3.pce") +
                    "\r\nHuCard（.pce）不需要；CD-ROM²/Super CD-ROM² 需要。";
            }
            if (platformId == "ps")
            {
                return "PS1 BIOS（cores\\<机种>\\bios）：scph5500 " + BiosStatus(platformId, "scph5500.bin") +
                    " · scph5501 " + BiosStatus(platformId, "scph5501.bin") +
                    " · scph5502 " + BiosStatus(platformId, "scph5502.bin");
            }
            if (platformId == "ss")
            {
                return "Saturn BIOS（cores\\<机种>\\bios）：sega_101.bin " + BiosStatus(platformId, "sega_101.bin") +
                    " · mpr-17933.bin " + BiosStatus(platformId, "mpr-17933.bin") +
                    "\r\n日版游戏用 sega_101，美/欧版用 mpr-17933；两个都放也可以。";
            }
            if (platformId == "ps2")
            {
                return "PS2 BIOS（cores\\SONY_PLAYSTATION_2\\bios）：scph39001.bin " + BiosStatus(platformId, "scph39001.bin") +
                    " · scph50003.bin " + BiosStatus(platformId, "scph50003.bin") +
                    " · scph10000.bin " + BiosStatus(platformId, "scph10000.bin");
            }
            if (platformId == "msx")
            {
                return "MSX BIOS（cores\\MSX\\bios）：MSX.ROM " + BiosStatus(platformId, "MSX.ROM") +
                    " · MSX2.ROM " + BiosStatus(platformId, "MSX2.ROM") +
                    " · MSX2P.ROM " + BiosStatus(platformId, "MSX2P.ROM") +
                    " · DISK.ROM " + BiosStatus(platformId, "DISK.ROM");
            }
            if (platformId == "x68000")
            {
                return "X68000 BIOS（cores\\SHARP_X68000\\bios，镜像到 keropi\\ 子目录；子目录临时）：iplrom.dat " + BiosStatus(platformId, "iplrom.dat") +
                    " · cgrom.dat " + BiosStatus(platformId, "cgrom.dat") +
                    "\r\nPX68K 只认 keropi\\ 子目录；iplrom30.dat 等可选 BIOS 也可用，但 cgrom.dat 必需。";
            }
            if (platformId == "dc")
            {
                return "Dreamcast BIOS（cores\\SEGA_DREAMCAST\\bios，可选；镜像到 bios\\dc\\ 子目录，子目录临时）：dc_boot.bin " + BiosStatus(platformId, "dc_boot.bin") +
                    " · dc_flash.bin " + BiosStatus(platformId, "dc_flash.bin") +
                    "\r\n没有 BIOS 时自动用 Flycast 的 HLE BIOS。";
            }
            return "";
        }
        private static string DcCardSlotStatus(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return "A1 槽：未插卡（" + path + "）——点“新建空卡”生成 128 KB VMU。";
                }
                long size = new FileInfo(path).Length;
                if (size != DcVmuTool.CardSize)
                {
                    return "A1 槽：" + Path.GetFileName(path) + "（" + size + " B）大小不对，应为 128 KB（131072 B）。";
                }
                if (!DcVmuTool.IsFormatted(path))
                {
                    return "A1 槽：" + Path.GetFileName(path) + " 未格式化。点“新建空卡”，或打开记忆卡管理器修复。";
                }
                string blocks = "";
                foreach (string line in DcVmuTool.Info(path).Replace("\r", "").Split('\n'))
                {
                    if (line.Contains("Blocks")) blocks = line.Trim();
                }
                return "A1 槽：" + Path.GetFileName(path) + "（128 KB，已格式化） " + blocks;
            }
            catch (Exception ex)
            {
                return "A1 槽状态读取失败：" + ex.Message;
            }
        }

        private static string XboxFilesStatusText()
        {
            string root = StorageLayout.BiosDir("xbox");
            string dir = Path.Combine(root, "xemu");
            string mcpx = Path.Combine(dir, "mcpx_1.0.bin");
            string flash = Path.Combine(dir, "Complex_4627v1.03.bin");
            string mcpxRoot = Path.Combine(root, "mcpx_1.0.bin");
            string flashRoot = Path.Combine(root, "Complex_4627v1.03.bin");
            /* 装到根目录也算（载入时镜像到 xemu\；xemu\ 里的文件也算）。 */
            bool hasMcpx = File.Exists(mcpx) || File.Exists(mcpxRoot);
            bool hasFlash = File.Exists(flash) || File.Exists(flashRoot);
            string mcpxPath = File.Exists(mcpx) ? mcpx : mcpxRoot;
            string flashPath = File.Exists(flash) ? flash : flashRoot;
            return "xemu 引导文件（cores\\MICROSOFT_XBOX\\bios，载入时镜像到 xemu\\，子目录临时）：\r\n" +
                "mcpx_1.0.bin " + (hasMcpx ? "✔ " + new FileInfo(mcpxPath).Length + " B" : "✘ 缺（自备）") +
                " · Complex_4627v1.03.bin " + (hasFlash ? "✔ " + new FileInfo(flashPath).Length + " B" : "✘ 缺（自备）");
        }

        /// <summary>Xbox 页的硬盘镜像三个按钮（新建 / 压缩 / 打开文件夹）。</summary>
        private void AddXboxHddButtons(TabPage page)
        {
            Button newHdd = new Button();
            newHdd.Text = "新建硬盘镜像…";
            newHdd.SetBounds(132, 360, 132, 26);
            newHdd.Click += delegate { XboxNewHdd(page); };
            page.Controls.Add(newHdd);

            Button trim = new Button();
            trim.Text = "清理缓存并压缩";
            trim.SetBounds(272, 360, 132, 26);
            trim.Click += delegate { XboxTrimHdd(page); };
            page.Controls.Add(trim);

            Button open = new Button();
            open.Text = "打开硬盘文件夹";
            open.SetBounds(412, 360, 122, 26);
            open.Click += delegate
            {
                try
                {
                    Directory.CreateDirectory(XboxHdd.Dir);
                    Process.Start("explorer.exe", "\"" + XboxHdd.Dir + "\"");
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "打开硬盘文件夹", MessageBoxButtons.OK, MessageBoxIcon.Hand);
                }
            };
            page.Controls.Add(open);
        }

        /// <summary>打开某个机种的“系统文件夹”（核心自己建的数据目录）。</summary>
        private void OpenFirmwareFolder(string platformId)
        {
            string root = FirmwareCheck.Root(platformId);
            try
            {
                Directory.CreateDirectory(root);
                Process.Start("explorer.exe", "\"" + root + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "打开系统文件夹", MessageBoxButtons.OK, MessageBoxIcon.Hand);
            }
        }

        private void RefreshXboxStatus(TabPage page)
        {
            if (page == null) return;
            Control hdd = page.Controls["hddStatus"];
            if (hdd != null) hdd.Text = XboxHdd.StatusText();
            Control sys = page.Controls["sysStatus"];
            if (sys != null) sys.Text = XboxFilesStatusText();
        }

        private void XboxNewHdd(TabPage page)
        {
            string target = XboxHdd.DefaultPath;
            if (XboxHdd.InUse(target) || XboxHdd.InUse(XboxHdd.LegacyPath))
            {
                MessageBox.Show(this, "Xbox 正在运行，硬盘镜像被 xemu 占用。\r\n先关掉 Xbox 游戏窗口再新建。",
                    "新建硬盘镜像", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string mode;
            long size;
            using (XboxHddForm dlg = new XboxHddForm())
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                mode = dlg.Mode;
                size = dlg.Size;
            }
            if (mode != "blank")
            {
                string why;
                if (!XboxHdd.CheckBiosReady(out why))
                {
                    MessageBox.Show(this, why, "缺少 Xbox 引导文件", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                    return;
                }
            }

            string backup = null;
            bool ok = false;
            string log = "";
            long before = -1;
            try
            {
                Directory.CreateDirectory(XboxHdd.Dir);
                if (File.Exists(target))
                {
                    before = new FileInfo(target).Length;
                    backup = XboxHdd.Backup(target);
                }
                using (XboxHddProgressForm prog = new XboxHddProgressForm("新建 Xbox 硬盘镜像",
                    mode == "blank"
                        ? "正在写入空白 qcow2…"
                        : "正在让 xemu 写出官方 Dashboard 镜像（约 2 秒）…"))
                {
                    ok = prog.RunWork(delegate
                    {
                        if (mode == "blank") return XboxHdd.CreateBlank(target, size, out log);
                        return XboxHdd.GenerateDashboard(target, out log);
                    });
                }
                if (!ok) XboxHdd.RestoreBackup(backup, target);
            }
            catch (Exception ex)
            {
                ok = false;
                log = ex.Message;
                XboxHdd.RestoreBackup(backup, target);
            }
            finally
            {
                try { BiosMirror.CleanAll(); } catch { }
            }

            if (!ok)
            {
                MessageBox.Show(this,
                    "生成失败：\r\n" + TailLog(log) +
                    (backup != null ? "\r\n\r\n已尝试回滚到原镜像。" : ""),
                    "新建硬盘镜像", MessageBoxButtons.OK, MessageBoxIcon.Error);
                RefreshXboxStatus(page);
                return;
            }

            Qcow2Info info = Qcow2Image.Inspect(target);
            StringBuilder msg = new StringBuilder();
            msg.AppendLine("硬盘镜像已生成：");
            msg.AppendLine(target);
            if (info.Valid)
            {
                msg.AppendLine("虚拟容量 " + Qcow2Image.FormatSize(info.VirtualSize) +
                    " · 实际占用 " + Qcow2Image.FormatSize(info.FileSize) +
                    (before > 0 ? "（原文件 " + Qcow2Image.FormatSize(before) + "）" : ""));
            }
            if (mode == "blank")
            {
                msg.AppendLine();
                msg.AppendLine("这是空白盘：xemu 会停在深蓝/报错，要自备 Dashboard 才能启动。");
            }
            if (backup != null)
            {
                msg.AppendLine();
                msg.AppendLine("旧镜像已改名备份：");
                msg.AppendLine(backup);
                msg.AppendLine("确认新镜像没问题后可手动删除这个备份。");
            }
            MessageBox.Show(this, msg.ToString(), "新建硬盘镜像", MessageBoxButtons.OK, MessageBoxIcon.Information);
            RefreshXboxStatus(page);
        }

        private void XboxTrimHdd(TabPage page)
        {
            string path = XboxHdd.Resolve();
            if (!File.Exists(path))
            {
                MessageBox.Show(this, "还没有硬盘镜像：先点“新建硬盘镜像…”生成一个。",
                    "清理缓存并压缩", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (XboxHdd.InUse(path))
            {
                MessageBox.Show(this, "硬盘镜像正被 xemu 使用：先关掉 Xbox 游戏窗口再压缩。",
                    "清理缓存并压缩", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            long before = new FileInfo(path).Length;
            bool compact = before < 32L * 1024 * 1024;
            string ask = compact
                ? "当前镜像只有 " + Qcow2Image.FormatSize(before) + "，已经是紧凑镜像。\r\n" +
                  "xemu 的 trim 会把镜像重写成非压缩布局，压完一般是 6 MB 左右（反而变大）。\r\n" +
                  "只有缓存分区 X/Y/Z 占了很多空间的镜像才值得压。仍然继续？"
                : "会清空硬盘镜像里的 X/Y/Z 缓存分区并重写镜像（实测 985 MB → 5.4 MB）。\r\n" +
                  "Dashboard 和 C/E 里的存档保留；缓存由游戏自己重建。\r\n" +
                  "压缩过程中需要相当于镜像数据量的临时空间。继续？";
            if (MessageBox.Show(this, ask, "清理缓存并压缩", MessageBoxButtons.YesNo,
                compact ? MessageBoxIcon.Warning : MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            bool ok = false;
            string log = "";
            using (XboxHddProgressForm prog = new XboxHddProgressForm("清理缓存并压缩",
                "正在清空 X/Y/Z 并重写硬盘镜像（约 5 秒）…"))
            {
                ok = prog.RunWork(delegate { return XboxHdd.Trim(path, out log); });
            }
            long after = File.Exists(path) ? new FileInfo(path).Length : -1;
            if (ok)
            {
                MessageBox.Show(this,
                    "压缩完成：" + Qcow2Image.FormatSize(before) + " → " + Qcow2Image.FormatSize(after) +
                    "\r\n" + path,
                    "清理缓存并压缩", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                MessageBox.Show(this,
                    "压缩失败：\r\n" + TailLog(log) + "\r\n\r\n镜像仍在：" + path,
                    "清理缓存并压缩", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            RefreshXboxStatus(page);
        }

        private static string TailLog(string log)
        {
            if (string.IsNullOrEmpty(log)) return "(生成器没有输出)";
            string[] lines = log.Replace("\r", "").Split('\n');
            StringBuilder sb = new StringBuilder();
            int start = Math.Max(0, lines.Length - 12);
            for (int i = start; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                sb.AppendLine(line);
            }
            string text = sb.ToString().Trim();
            return text.Length == 0 ? "(生成器没有输出)" : text;
        }

        private static string DolphinSysStatusText()
        {
            string dir = Path.Combine(StorageLayout.BiosDir("gc"), "dolphin-emu", "Sys");
            string code = Path.Combine(dir, "codehandler.bin");
            if (!Directory.Exists(dir))
            {
                return "Sys 目录：未安装（" + dir + "）";
            }
            int files = 0;
            try { files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Length; } catch { }
            bool ok = File.Exists(code);
            return "Sys 目录：" + (ok ? "已安装" : "不完整") + "（" + files + " 个文件）\r\n" + dir;
        }

        private void AddBiosButton(TabPage page, string platformId, int x, int y)
        {
            Button b = new Button();
            b.Text = "添加 BIOS…";
            b.Size = new Size(116, 26);
            b.Location = new Point(x, y);
            b.Click += delegate
            {
                using (OpenFileDialog dlg = new OpenFileDialog())
                {
                    dlg.Title = "选择 " + CoreRegistry.FullName(platformId) + " 的 BIOS 文件";
                    dlg.Filter = "BIOS / 固件 (*.bin;*.rom;*.pce;*.dat;*.fw)|*.bin;*.rom;*.pce;*.dat;*.fw|所有文件 (*.*)|*.*";
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;

                    try
                    {
                        FileInfo fi = new FileInfo(dlg.FileName);
                        List<CoreRegistry.BiosSlot> candidates =
                            CoreRegistry.SlotsForFile(platformId, fi.Length, fi.Name);
                        if (candidates.Count == 0)
                        {
                            CoreRegistry.BiosSlot ignored;
                            string why;
                            CoreRegistry.InstallBios(platformId, dlg.FileName, out ignored, out why);
                            MessageBox.Show(this, "审核未通过：\r\n" + why, "添加 BIOS",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        CoreRegistry.BiosSlot slot = candidates[0];
                        if (candidates.Count > 1)
                        {
                            slot = ChooseBiosSlot(platformId, dlg.FileName, candidates);
                            if (slot == null) return;
                        }
                        CoreRegistry.BiosSlot installed;
                        string msg;
                        if (!CoreRegistry.InstallBios(platformId, dlg.FileName, slot, out installed, out msg))
                        {
                            MessageBox.Show(this, "审核未通过：\r\n" + msg, "添加 BIOS",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        Control status = page.Controls["biosStatus"];
                        if (status != null) status.Text = BiosStatusText(platformId);
                        MessageBox.Show(this, msg + "\r\n\r\n重新打开 ROM 后生效。", "添加 BIOS",
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, ex.Message, "添加 BIOS", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            };
            page.Controls.Add(b);
        }

        /// <summary>同尺寸/同关键字有多个槽位时，让用户明确选一个（不再静默落到第一个）。</summary>
        private CoreRegistry.BiosSlot ChooseBiosSlot(string platformId, string path,
            List<CoreRegistry.BiosSlot> candidates)
        {
            using (Form dlg = new Form())
            {
                dlg.Text = "选择 BIOS 槽位";
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.ShowInTaskbar = false;
                dlg.ClientSize = new Size(520, 300);
                dlg.Font = new Font("Microsoft YaHei UI", 9f);

                Label tip = new Label();
                tip.Text = "文件：" + Path.GetFileName(path) + "（" + new FileInfo(path).Length + " B）\r\n" +
                    "这个大小/名字对应多个槽位，请选择要安装到哪一个：";
                tip.SetBounds(12, 10, 496, 44);
                dlg.Controls.Add(tip);

                ListBox list = new ListBox();
                list.SetBounds(12, 58, 496, 180);
                foreach (CoreRegistry.BiosSlot s in candidates)
                {
                    list.Items.Add(s.Label + "  →  " + s.FileName + "（" + s.Size + " B）");
                }
                list.SelectedIndex = 0;
                dlg.Controls.Add(list);

                Button ok = new Button();
                ok.Text = "安装";
                ok.SetBounds(316, 250, 90, 30);
                ok.DialogResult = DialogResult.OK;
                dlg.Controls.Add(ok);
                Button cancel = new Button();
                cancel.Text = "取消";
                cancel.SetBounds(416, 250, 90, 30);
                cancel.DialogResult = DialogResult.Cancel;
                dlg.Controls.Add(cancel);
                dlg.AcceptButton = ok;
                dlg.CancelButton = cancel;
                Dpi.ScaleForm(dlg);
                if (dlg.ShowDialog(this) != DialogResult.OK) return null;
                int i = list.SelectedIndex;
                return i >= 0 && i < candidates.Count ? candidates[i] : null;
            }
        }

        /// <summary>打开资源管理器到指定目录（不存在先创建）。</summary>
        private void OpenFolder(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "打开文件夹失败：" + ex.Message, "打开文件夹",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        /// <summary>PS2 记忆卡槽：显示固定路径、插入现成卡、新建格式化空卡。</summary>
        private void AddPs2CardSlot(TabPage page, int slot, int y)
        {
            string path = Path.Combine(StorageLayout.PlatformSaveRoot(RetroPlatform.PS2), "memorycard" + slot + ".ps2");
            Label title = new Label();
            title.Text = "记忆卡 " + slot + "（PCSX2 槽 " + slot + " / Mcd00" + slot + ".ps2）";
            title.SetBounds(12, y, 660, 18);
            page.Controls.Add(title);

            TextBox box = new TextBox();
            box.Text = path;
            box.ReadOnly = true;
            box.SetBounds(12, y + 20, 420, 24);
            page.Controls.Add(box);

            Button insert = new Button();
            insert.Text = "插入卡…";
            insert.SetBounds(440, y + 18, 84, 26);
            page.Controls.Add(insert);

            Button create = new Button();
            create.Text = "新建空卡";
            create.SetBounds(530, y + 18, 90, 26);
            page.Controls.Add(create);

            Action refresh = delegate
            {
                string head = "记忆卡 " + slot + "（槽 " + slot + " / Mcd00" + slot + ".ps2）";
                try
                {
                    if (!File.Exists(path))
                    {
                        title.Text = head + " · 还没有卡（载入 PS2 游戏时自动建空白卡）";
                        return;
                    }
                    Ps2Card.Card card;
                    string err;
                    if (!Ps2Card.Parse(File.ReadAllBytes(path), out card, out err))
                    {
                        title.Text = head + " · " + err;
                        return;
                    }
                    int files = 0;
                    foreach (Ps2Save s in card.Saves) files += s.Files.Count;
                    title.Text = head + " · 已格式化：" + card.Saves.Count + " 个存档 / " + files +
                        " 个文件" + (card.HadSpare ? "（含 ECC）" : "");
                }
                catch (Exception ex)
                {
                    title.Text = head + " · 读取失败：" + ex.Message;
                }
            };

            insert.Click += delegate
            {
                using (OpenFileDialog dlg = new OpenFileDialog())
                {
                    dlg.Title = "选择要插入 PS2 槽 " + slot + " 的记忆卡";
                    dlg.Filter = "PS2 记忆卡 (*.ps2)|*.ps2|所有文件|*.*";
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    try
                    {
                        byte[] data = File.ReadAllBytes(dlg.FileName);
                        if (!Ps2Card.LooksLikePs2(data))
                        {
                            MessageBox.Show(this, "这个文件不是 PS2 记忆卡镜像。", "插入卡",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        if (File.Exists(path)) File.Copy(path, path + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), true);
                        File.Copy(dlg.FileName, path, true);
                        refresh();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, ex.Message, "插入卡失败", MessageBoxButtons.OK, MessageBoxIcon.Hand);
                    }
                }
            };

            create.Click += delegate
            {
                if (MessageBox.Show(this, "会清空槽 " + slot + " 当前卡（先自动备份），继续？", "新建空卡",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    if (File.Exists(path)) File.Copy(path, path + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), true);
                    File.WriteAllBytes(path, Ps2Card.BuildBlank(Ps2Card.Data8Mb, true));
                    refresh();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "新建空卡失败", MessageBoxButtons.OK, MessageBoxIcon.Hand);
                }
            };

            refresh();
        }
        // ---------------------------------------------------------------- 总设置

        private void BuildGeneralTab()
        {
            TabPage page = new TabPage("总设置");
            page.Tag = PlatformRegistry.GeneralId;
            page.Padding = new Padding(10, 8, 10, 8);
            _tabs.TabPages.Add(page);

            Label lblScale = new Label();
            lblScale.Text = "缩放模式";
            lblScale.SetBounds(12, 18, 70, 22);
            page.Controls.Add(lblScale);

            _scale = new ComboBox();
            _scale.DropDownStyle = ComboBoxStyle.DropDownList;
            _scale.Items.Add("整数倍（像素最清晰）");
            _scale.Items.Add("等比缩放（保持比例填满窗口）");
            _scale.Items.Add("拉伸（填满窗口，忽略比例）");
            _scale.SelectedIndex = (int)_scaleMode;
            _scale.SetBounds(96, 16, 380, 24);
            page.Controls.Add(_scale);

            Label lblInactive = new Label();
            lblInactive.Text = "窗口失焦时";
            lblInactive.SetBounds(12, 54, 104, 22);
            page.Controls.Add(lblInactive);

            _inactive = new ComboBox();
            _inactive.DropDownStyle = ComboBoxStyle.DropDownList;
            _inactive.Items.Add("无改变");
            _inactive.Items.Add("暂停游戏");
            _inactive.Items.Add("音量降到 20%");
            _inactive.SelectedIndex = (int)_inactiveMode;
            _inactive.SetBounds(120, 52, 356, 24);
            page.Controls.Add(_inactive);

            Label lblDevice = new Label();
            lblDevice.Text = "输出设备";
            lblDevice.SetBounds(12, 90, 70, 22);
            page.Controls.Add(lblDevice);

            _device = new ComboBox();
            _device.DropDownStyle = ComboBoxStyle.DropDownList;
            _device.DropDownWidth = 460;
            _device.SetBounds(96, 88, 320, 24);
            page.Controls.Add(_device);

            Button btnRefresh = new Button();
            btnRefresh.Text = "刷新";
            btnRefresh.SetBounds(426, 87, 64, 26);
            btnRefresh.Click += delegate { RefreshDevices(); };
            page.Controls.Add(btnRefresh);

            _btnTest = new Button();
            _btnTest.Text = "试听";
            _btnTest.SetBounds(498, 87, 64, 26);
            _btnTest.Click += BtnTestClick;
            page.Controls.Add(_btnTest);

            Label lblVolume = new Label();
            lblVolume.Text = "音量";
            lblVolume.SetBounds(12, 126, 70, 22);
            page.Controls.Add(lblVolume);

            TrackBar volumeBar = new TrackBar();
            volumeBar.Minimum = 0;
            volumeBar.Maximum = 100;
            volumeBar.TickFrequency = 10;
            volumeBar.SmallChange = 5;
            volumeBar.LargeChange = 10;
            volumeBar.SetBounds(96, 118, 260, 36);
            volumeBar.Value = Math.Max(0, Math.Min(100, _volume));
            Label volumeValue = new Label();
            volumeValue.Text = volumeBar.Value + "%";
            volumeValue.SetBounds(364, 126, 60, 22);
            volumeBar.ValueChanged += delegate { volumeValue.Text = volumeBar.Value + "%"; };
            volumeBar.MouseUp += delegate { PreviewVolume(volumeBar); };
            page.Controls.Add(volumeBar);
            page.Controls.Add(volumeValue);

            Label lblSpeedAudio = new Label();
            lblSpeedAudio.Text = "变速时声音";
            lblSpeedAudio.SetBounds(12, 186, 90, 22);
            page.Controls.Add(lblSpeedAudio);

            _speedAudio = new ComboBox();
            _speedAudio.DropDownStyle = ComboBoxStyle.DropDownList;
            _speedAudio.Items.Add("静音（推荐）");
            _speedAudio.Items.Add("变调跟随速度");
            _speedAudio.SelectedIndex = _speedMuteAudio ? 0 : 1;
            _speedAudio.SetBounds(120, 184, 356, 24);
            page.Controls.Add(_speedAudio);

            AddHelp(page, 690, 52, "缩放模式：\r\n整数倍 = 像素最清晰，窗口会有黑边；\r\n等比缩放 = 保持比例填满窗口（默认）；\r\n拉伸 = 填满窗口，忽略比例。");
            AddHelp(page, 432, 122, "音量：\r\n拖动音量条、松开鼠标后会按当前音量试听一声；\r\n游戏内 Ctrl+↑ / Ctrl+↓ 调整音量不会试听。\r\n设备打不开时会自动回退到系统默认设备。");
            AddHelp(page, 486, 184, "变速时声音：\r\n“静音”= 逐帧/慢放/快放时不放声音；\r\n“变调跟随速度”= 声音随速度一起变调。");

            Label lblBackdrop = new Label();
            lblBackdrop.Text = "背景图片";
            lblBackdrop.SetBounds(12, 230, 84, 22);
            page.Controls.Add(lblBackdrop);

            _backgroundBox = new TextBox();
            _backgroundBox.ReadOnly = true;
            _backgroundBox.Text = _backgroundImage;
            _backgroundBox.SetBounds(96, 228, 380, 24);
            page.Controls.Add(_backgroundBox);

            Button btnBackdrop = new Button();
            btnBackdrop.Text = "浏览…";
            btnBackdrop.SetBounds(484, 227, 70, 26);
            btnBackdrop.Click += delegate
            {
                using (OpenFileDialog d = new OpenFileDialog())
                {
                    d.Title = "选择背景图片（没载入游戏时显示）";
                    d.Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp|所有文件 (*.*)|*.*";
                    d.FilterIndex = 2;   // 默认“所有文件”，方便选无扩展名的图
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    try
                    {
                        using (FileStream fs = File.OpenRead(d.FileName))
                        using (Bitmap probe = new Bitmap(fs)) { }
                    }
                    catch
                    {
                        MessageBox.Show(this, "这个文件不是可用的图片。", "背景图片",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    _backgroundBox.Text = d.FileName;
                    _backgroundImage = _backgroundBox.Text.Trim();
                    if (BackgroundChanged != null) BackgroundChanged(this, EventArgs.Empty);
                }
            };
            page.Controls.Add(btnBackdrop);

            Button btnBackdropClear = new Button();
            btnBackdropClear.Text = "清除";
            btnBackdropClear.SetBounds(560, 227, 70, 26);
            btnBackdropClear.Click += delegate
            {
                _backgroundBox.Text = "";
                _backgroundImage = "";
                if (BackgroundChanged != null) BackgroundChanged(this, EventArgs.Empty);
            };
            page.Controls.Add(btnBackdropClear);
            AddHelp(page, 638, 227, "背景图片：\r\n没载入游戏时，显示区不再纯黑，改为铺这张图（等比填满、居中裁边）。\r\n点“清除”恢复黑底。");

            Label lblScan = new Label();
            lblScan.Text = "扫描线";
            lblScan.SetBounds(12, 286, 68, 22);
            page.Controls.Add(lblScan);
            _scanCombo = new ComboBox();
            _scanCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _scanCombo.Items.Add("关闭");
            _scanCombo.Items.Add("轻（25%）");
            _scanCombo.Items.Add("中（50%）");
            _scanCombo.Items.Add("强（75%）");
            _scanCombo.SelectedIndex = _scanlines >= 70 ? 3 : _scanlines >= 40 ? 2 : _scanlines >= 15 ? 1 : 0;
            _scanCombo.SetBounds(96, 284, 200, 24);
            _scanCombo.SelectedIndexChanged += delegate
            {
                _scanlines = _scanCombo.SelectedIndex == 3 ? 75 : _scanCombo.SelectedIndex == 2 ? 50 : _scanCombo.SelectedIndex == 1 ? 25 : 0;
            };
            page.Controls.Add(_scanCombo);
            AddHelp(page, 306, 284, "扫描线：\r\n只在游戏画面上叠加水平暗线，模拟 CRT；不改变核心渲染和存档。\r\n“关闭”= 完全原画。");

            Label lblTheme = new Label();
            lblTheme.Text = "界面主题";
            lblTheme.SetBounds(480, 18, 90, 22);
            page.Controls.Add(lblTheme);
            _themeBox = new ComboBox();
            _themeBox.DropDownStyle = ComboBoxStyle.DropDownList;
            for (int i = 0; i < ThemeManager.Values.Length; i++)
            {
                _themeBox.Items.Add(ThemeManager.Labels[i]);
                if (string.Equals(ThemeManager.Values[i], _theme, StringComparison.OrdinalIgnoreCase)) _themeBox.SelectedIndex = i;
            }
            if (_themeBox.SelectedIndex < 0) _themeBox.SelectedIndex = 0;
            _themeBox.SetBounds(574, 16, 126, 24);
            _themeBox.SelectedIndexChanged += delegate
            {
                int i = _themeBox.SelectedIndex;
                _theme = (i >= 0 && i < ThemeManager.Values.Length) ? ThemeManager.Values[i] : "light";
                ApplyThemeToForm();
            };
            page.Controls.Add(_themeBox);

            Label lblLanguage = new Label();
            lblLanguage.Text = "语言";
            lblLanguage.SetBounds(480, 54, 72, 22);
            page.Controls.Add(lblLanguage);
            _languageBox = new ComboBox();
            _languageBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _languageBox.Items.Add("简体中文");
            _languageBox.Items.Add("繁体中文");
            _languageBox.Items.Add("English");
            _languageBox.SelectedIndex = string.Equals(_language, "en", StringComparison.OrdinalIgnoreCase) ? 2 :
                (string.Equals(_language, "zh-TW", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
            _languageBox.SetBounds(570, 52, 140, 24);
            _languageBox.SelectedIndexChanged += delegate
            {
                _language = _languageBox.SelectedIndex == 2 ? "en" : (_languageBox.SelectedIndex == 1 ? "zh-TW" : "zh-CN");
                Localization.SetFromCode(_language);
                Localization.Apply(this);
            };
            page.Controls.Add(_languageBox);
            _simpleBox = new CheckBox();
            _simpleBox.Text = "简易设置（隐藏专业核心选项入口）";
            _simpleBox.Checked = _simpleSettings;
            _simpleBox.SetBounds(12, 318, 520, 24);
            _simpleBox.CheckedChanged += delegate { _simpleSettings = _simpleBox.Checked; };
            page.Controls.Add(_simpleBox);
            _fullscreenBox = new CheckBox();
            _fullscreenBox.Text = "全屏显示（与快捷键 F11 等效）";
            _fullscreenBox.Checked = _fullscreenWanted;
            _fullscreenBox.SetBounds(12, 350, 660, 24);
            page.Controls.Add(_fullscreenBox);

            _windowFreeBox = new CheckBox();
            _windowFreeBox.Text = "窗口解锁：允许自由拖动/缩放窗口（载入 ROM 不再自动调尺寸、多开不再自动分屏）";
            _windowFreeBox.Checked = _windowFree;
            _windowFreeBox.SetBounds(12, 384, 660, 24);
            page.Controls.Add(_windowFreeBox);

            TrackBar volumeBarRef = volumeBar;
            _volumeBar = volumeBarRef;
            BuildControllerSection(page);
        }

        private static long RewindSnapshotBytes(string id)
        {
            switch ((id ?? "").ToLowerInvariant())
            {
                case "gbc": return 5600;
                case "gba": return 3700;
                case "nes": return 1440;
                case "snes": return 28000;
                case "md": return 1600;
                case "pce": return 8400;
                case "ps": return 270714;
                case "ss": return 156436;
                case "dc": return 1200000;   // Flycast 状态 36 MB，Deflate 后约 1.17 MB
                case "nds": return 10457;
                case "3ds": return 8225976;
                case "psp": return 130478;
                default: return 0;
            }
        }

        private static int RewindRateForId(string id)
        {
            switch ((id ?? "").ToLowerInvariant())
            {
                case "ps":
                case "ss":
                case "3ds":
                case "psp":
                case "dc":
                case "n64":
                case "gc":
                case "ps2":
                case "xbox":
                case "wiiu":
                case "ps3":
                case "x360":
                case "psv":
                    return 1;
                case "nds":
                    return 2;
                default:
                    return 5;
            }
        }
        private static string PlaceholderFeatureText(string id)
        {
            switch ((id ?? "").ToLowerInvariant())
            {
                case "gbc": return "预留：内部分辨率/高清纹理（mGBA 不支持，灰置）";
                case "gba": return "预留：内部分辨率/高清纹理（mGBA 不支持，灰置）";
                case "ss": return "预留：宽屏/高分辨率/纹理替换（Beetle Saturn 不支持，灰置）";
                case "ps": return "预留：纹理替换/通用 shader（当前核心未暴露）";
                case "nes": return "预留：内部分辨率（Mesen 不支持）";
                case "snes": return "预留：宽屏/纹理替换（Snes9x 不支持）";
                case "md": return "预留：高清纹理包（GPGX 不支持）";
                case "pce": return "预留：内部分辨率倍率（Beetle PCE 不支持）";
                case "nds": return "预留：宽屏/高清纹理包（melonDS 不支持）";
                case "3ds": return "预留：宽屏/通用 shader（核心未暴露）";
                case "psp": return "预留：通用 shader 链（核心只给纹理 shader）";
                default: return "";
            }
        }

        private static string[] PresetManagedKeys(string id)
        {
            switch ((id ?? "").ToLowerInvariant())
            {
                case "ps":
                    return new[] { "beetle_psx_internal_resolution", "beetle_psx_widescreen_hack",
                        "beetle_psx_frame_duping", "pcsx_rearmed_neon_enhancement_enable",
                        "pcsx_rearmed_frameskip_type" };
                case "nes": return new[] { "mesen_ntsc_filter" };
                case "snes": return new[] { "snes9x_blargg" };
                case "md": return new[] { "genesis_plus_gx_blargg_ntsc_filter", "genesis_plus_gx_frameskip" };
                case "pce": return new[] { "pce_hires_blend" };
                case "nds": return new[] { "melonds_opengl_resolution", "melonds_opengl_filtering" };
                case "3ds": return new[] { "citra_resolution_factor", "citra_texture_filter" };
                case "psp": return new[] { "ppsspp_internal_resolution", "ppsspp_texture_filtering",
                    "ppsspp_frameskip", "ppsspp_auto_frameskip" };
                default: return new string[0];
            }
        }

        private void _tipForPreset(Control c)
        {
            if (_placeholderTip == null) _placeholderTip = new ToolTip();
            _placeholderTip.SetToolTip(c, PlaceholderFeatureText(c.Parent is TabPage ? ((TabPage)c.Parent).Tag as string : ""));
        }
        private void ApplyPreset(string id, int preset)
        {
            var store = CoreOptionStore.Load(id);
            foreach (string key in PresetManagedKeys(id)) store.Remove(key);
            if (preset == 3 || preset == 4)
            {
                if (id == PlatformRegistry.PspId)
                {
                    store["ppsspp_frameskip"] = preset == 4 ? "1" : "0";
                    store["ppsspp_auto_frameskip"] = preset == 4 ? "enabled" : "disabled";
                }
                else if (id == PlatformRegistry.MdId)
                {
                    store["genesis_plus_gx_frameskip"] = preset == 4 ? "auto" : "disabled";
                }
            }
            CoreOptionStore.Save(id, store);
            _scanlines = preset == 2 ? 50 : 0;
            if (_scanCombo != null)
                _scanCombo.SelectedIndex = preset == 2 ? 2 : 0;
            MessageBox.Show(this, "预设已应用：扫描线立即生效；核心选项在下次载入 ROM 时生效。", "画面预设",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        private void ApplyThemeToForm()
        {
            string id = _tabs != null && _tabs.SelectedTab != null ? (_tabs.SelectedTab.Tag as string) : null;
            ThemeManager.Apply(this, _theme, ThemeManager.AccentFor(id));
        }
        private void AddRewindSections()
        {
            if (_tabs == null) return;
            foreach (TabPage page in _tabs.TabPages)
            {
                string id = page.Tag as string;
                if (string.IsNullOrEmpty(id) || id == PlatformRegistry.GeneralId) continue;
                AddRewindSection(page, id);
            }
        }

        private void AddRewindSection(TabPage page, string id)
        {
            bool supported = true;
            GroupBox box = new GroupBox();
            box.Text = "倒带（仅运行游戏时占用内存，关闭游戏/程序自动释放）";
            box.SetBounds(12, 496, 680, 86);
            page.Controls.Add(box);

            CheckBox on = new CheckBox();
            on.Text = "启用倒带";
            on.SetBounds(14, 24, 90, 24);
            bool enabled = true;
            bool savedOn;
            if (_rewindOn.TryGetValue(id, out savedOn)) enabled = savedOn;
            on.Checked = enabled && supported;
            on.Enabled = supported;
            box.Controls.Add(on);

            ComboBox sec = new ComboBox();
            sec.DropDownStyle = ComboBoxStyle.DropDownList;
            sec.SetBounds(112, 22, 150, 24);
            long snapBytes = RewindSnapshotBytes(id);
            int rate = RewindRateForId(id);
            foreach (int s in new int[] { 5, 10, 30, 60 })
            {
                sec.Items.Add(string.Format("{0} 秒（约 {1:0.0} MB）", s, snapBytes * rate * (long)s / 1048576.0));
            }
            int chosen = 10;
            int savedSec;
            if (_rewindSec.TryGetValue(id, out savedSec)) chosen = savedSec;
            sec.SelectedIndex = chosen == 5 ? 0 : chosen == 30 ? 2 : chosen == 60 ? 3 : 1;
            sec.Enabled = supported && on.Checked;
            box.Controls.Add(sec);

            Label est = new Label();
            est.SetBounds(446, 24, 220, 24);
            est.ForeColor = Color.FromArgb(70, 76, 86);
            box.Controls.Add(est);

            Button coreBtn = new Button();
            coreBtn.Text = "专业核心选项…";
            coreBtn.SetBounds(870, 20, 200, 28);
            coreBtn.Click += delegate
            {
                string core = CorePathForTab(id);
                if (string.IsNullOrEmpty(core))
                {
                    MessageBox.Show(this, "这个机种还没有可用的核心。", "专业核心选项",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                using (CoreOptionsForm form = new CoreOptionsForm(id, core, page.Text))
                {
                    form.ShowDialog(this);
                }
            };
            // 专业核心选项按钮放到核心选择行，避免底部组被页面宽度裁掉
            Action update = delegate
            {
                if (!supported)
                {
                    est.Text = "该机种暂不支持倒带。";
                    return;
                }
                int seconds = sec.SelectedIndex == 0 ? 5 : sec.SelectedIndex == 2 ? 30 : sec.SelectedIndex == 3 ? 60 : 10;
                int rate = RewindRateForId(id);
                long bytes = RewindSnapshotBytes(id) * rate * (long)seconds;
                est.Text = string.Format("{0} 秒 ≈ {1:0.0} MB（{2} 张）", seconds, bytes / 1048576.0, seconds * rate);


                _rewindOn[id] = on.Checked;
                _rewindSec[id] = seconds;
            };
            on.CheckedChanged += delegate { sec.Enabled = supported && on.Checked; update(); };
            sec.SelectedIndexChanged += delegate { update(); };
            update();
        }
        private string CorePathForTab(string tabId)
        {
            string file;
            if (_coreSelections != null && _coreSelections.TryGetValue(tabId, out file) && !string.IsNullOrEmpty(file))
            {
                string p = Path.Combine(StorageLayout.CoreDir(tabId), file);
                if (File.Exists(p)) return p;
            }
            return CoreRegistry.CorePath(tabId);
        }

        private void AddCoreOptionsButton(TabPage page, string tabId)
        {
            Button b = new Button();
            b.Text = "专业核心选项…";
            b.SetBounds(900, 516, 190, 28);
            b.Click += delegate
            {
                string core = CorePathForTab(tabId);
                if (string.IsNullOrEmpty(core))
                {
                    MessageBox.Show(this, "这个机种还没有可用的核心。", "专业核心选项",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                using (CoreOptionsForm form = new CoreOptionsForm(tabId, core, page.Text))
                {
                    form.ShowDialog(this);
                }
            };
            page.Controls.Add(b);
        }
        private void BuildControllerSection(TabPage page)
        {
            Label lbl1 = new Label();
            lbl1.Text = "1P 手柄";
            lbl1.SetBounds(12, 424, 70, 22);
            page.Controls.Add(lbl1);

            _pad1Box = new ComboBox();
            _pad1Box.DropDownStyle = ComboBoxStyle.DropDownList;
            _pad1Box.SetBounds(96, 422, 190, 24);
            page.Controls.Add(_pad1Box);

            Label lbl2 = new Label();
            lbl2.Text = "2P 手柄";
            lbl2.SetBounds(300, 424, 70, 22);
            page.Controls.Add(lbl2);

            _pad2Box = new ComboBox();
            _pad2Box.DropDownStyle = ComboBoxStyle.DropDownList;
            _pad2Box.SetBounds(374, 422, 190, 24);
            page.Controls.Add(_pad2Box);

            Button refresh = new Button();
            refresh.Text = "刷新";
            refresh.SetBounds(574, 421, 70, 26);
            refresh.Click += delegate { FillPadBoxes(); };
            page.Controls.Add(refresh);

            _rumbleBox = new CheckBox();
            _rumbleBox.Text = "手柄震动（支持的核心）";
            _rumbleBox.Checked = _rumbleEnabled;
            _rumbleBox.SetBounds(96, 456, 360, 24);
            page.Controls.Add(_rumbleBox);
            AddHelp(page, 470, 456, "1P/2P 选择当前接入的手柄编号（XInput 0~3）。\r\n只影响本次运行，适合临时分配；同一只手柄不能同时给 1P/2P。\r\n震动需要手柄支持，且核心已启用。");

            FillPadBoxes();
        }

        private void FillPadBoxes()
        {
            if (_pad1Box == null || _pad2Box == null) return;
            _pad1Box.Items.Clear();
            _pad2Box.Items.Clear();
            for (int i = 0; i < 4; i++)
            {
                Gamepad.State st = Gamepad.Poll(i);
                string label = Localization.T("手柄") + (i + 1) + Localization.T(st.Connected ? "（已连接）" : "（未连接）");
                _pad1Box.Items.Add(label);
                _pad2Box.Items.Add(label);
            }
            _pad1Box.SelectedIndex = _pad1Index;
            _pad2Box.SelectedIndex = _pad2Index;
        }

        /// <summary>音量条要给“确定”读值，单独留一个引用。</summary>
        private TrackBar _volumeBar;

        // ---------------------------------------------------------------- 机种选项卡

        private void BuildPlatformTabs()
        {
            for (int i = 0; i < PlatformRegistry.Platforms.Length; i++)
            {
                PlatformDef def = PlatformRegistry.Platforms[i];
                if (!def.Supported || !CoreRegistry.HasCore(def.Id)) continue;   // 没有核心的机种先在左侧栏隐藏
                TabPage page = new TabPage(def.Label);
                page.Tag = def.Id;
                page.Padding = new Padding(10, 8, 10, 8);

                if (def.Id == PlatformRegistry.GbcId)
                {
                    BuildGbcTab(page, def);
                }
                else if (def.Id == PlatformRegistry.GbaId)
                {
                    BuildGbaTab(page, def);
                }
                else if (def.Id == PlatformRegistry.NdsId)
                {
                    BuildNdsTab(page, def);
                }
                else if (def.Id == PlatformRegistry.ThreeDsId)
                {
                    BuildThreeDsTab(page, def);
                }
                else if (def.Id == PlatformRegistry.PspId)
                {
                    BuildPspTab(page, def);
                }
                else if (def.Id == PlatformRegistry.SsId)
                {
                    BuildSsTab(page, def);
                }
                else if (def.Id == PlatformRegistry.N64Id ||
                         def.Id == PlatformRegistry.GcId ||
                         def.Id == PlatformRegistry.Ps2Id ||
                         def.Id == PlatformRegistry.XboxId ||
                         def.Id == PlatformRegistry.MsxId ||
                         def.Id == PlatformRegistry.X68000Id ||
                         def.Id == PlatformRegistry.NeoGeoId ||
                         def.Id == PlatformRegistry.GgId ||
                         def.Id == PlatformRegistry.SmsId ||
                         def.Id == PlatformRegistry.DcId ||
                         def.Id == PlatformRegistry.NgpId ||
                         def.Id == PlatformRegistry.WiiuId ||
                         def.Id == PlatformRegistry.Ps3Id ||
                         def.Id == PlatformRegistry.X360Id ||
                         def.Id == PlatformRegistry.PsvId)
                {
                    BuildClassicTab(page, def);
                }
                else if (def.Id == PlatformRegistry.FcId ||
                         def.Id == PlatformRegistry.SfcId ||
                         def.Id == PlatformRegistry.MdId ||
                         def.Id == PlatformRegistry.PceId ||
                         def.Id == "ps")
                {
                    BuildClassicTab(page, def);
                }
                else
                {
                    BuildPlannedTab(page, def);
                }
                STrace("tab " + def.Id + " built");

                AddCoreSelector(page, def);
                STrace("tab " + def.Id + " core-sel");
                _tabs.TabPages.Add(page);
            }
        }

        private void BuildGbcTab(TabPage page, PlatformDef def)
        {
            Label lblModel = new Label();
            lblModel.Text = "机型";
            lblModel.SetBounds(12, 20, 60, 22);
            page.Controls.Add(lblModel);

            _gbModelBox = new ComboBox();
            _gbModelBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _gbModelBox.DropDownWidth = Dpi.S(430);
            for (int i = 0; i < GbDisplay.ModelLabels.Length; i++)
            {
                _gbModelBox.Items.Add(GbDisplay.ModelLabels[i]);
            }
            _gbModelBox.SelectedIndex = GbDisplay.ModelIndex(_gbModel);
            _gbModelBox.SetBounds(96, 18, 440, 24);
            _gbModelBox.SelectedIndexChanged += delegate { UpdateSgbBordersEnabled(); };
            page.Controls.Add(_gbModelBox);

            Label lblPal = new Label();
            lblPal.Text = "默认调色板";
            lblPal.SetBounds(12, 56, 84, 22);
            page.Controls.Add(lblPal);

            _gbPaletteBox = new ComboBox();
            _gbPaletteBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _gbPaletteBox.DropDownWidth = Dpi.S(240);
            _gbPaletteBox.DropDownHeight = Dpi.S(260);
            for (int i = 0; i < GbDisplay.Palettes.Length; i++)
            {
                _gbPaletteBox.Items.Add(GbDisplay.Palettes[i]);
            }
            _gbPaletteBox.SelectedIndex = GbDisplay.PaletteIndex(_gbPalette);
            _gbPaletteBox.SetBounds(96, 54, 280, 24);
            page.Controls.Add(_gbPaletteBox);

            _sgbBordersBox = new CheckBox();
            _sgbBordersBox.Text = "SGB 机型显示边框（256×224）";
            _sgbBordersBox.Checked = _sgbBorders;
            _sgbBordersBox.SetBounds(96, 88, 400, 22);
            page.Controls.Add(_sgbBordersBox);
            UpdateSgbBordersEnabled();

            Label lblBios = new Label();
            lblBios.Name = "biosStatus";
            lblBios.Text = BiosStatusText("gbc");
            lblBios.SetBounds(12, 124, 640, 22);
            page.Controls.Add(lblBios);

            AddHelp(page, 544, 17, "机型：\r\n按卡带自动 = GB 卡用 DMG、GBC 卡用 CGB（默认）；\r\n强制 Super Game Boy 会输出 256×224（带边框），需要 cores\\NINTENDO_GAME_BOY\\bios\\sgb_bios.bin 才有 SGB 增强。\r\n这些选项在载入 ROM 时读取，改完需要重新打开 ROM 生效。");
            AddHelp(page, 382, 53, "调色板只影响“非彩色”的 GB 卡；GBC 卡用游戏自带的彩色调色板。");
            AddBiosButton(page, "gbc", 12, 152);
        }

        private void BuildGbaTab(TabPage page, PlatformDef def)
        {
            _bootAnimBox = new CheckBox();
            _bootAnimBox.Text = "播放开机画面（GBA BIOS 动画；需要 cores\\NINTENDO_GAME_BOY_ADVANCE\\bios\\gba_bios.bin）";
            _bootAnimBox.Checked = _bootAnimation;
            _bootAnimBox.SetBounds(12, 20, 620, 24);
            page.Controls.Add(_bootAnimBox);

            AddBiosButton(page, "gba", 12, 56);
            AddHelp(page, 640, 20, "开机画面：需要 cores\\NINTENDO_GAME_BOY_ADVANCE\\bios\\gba_bios.bin（版权 BIOS 自备）。没有它也能玩，只是没有开机动画。\r\nGBA 专属能力（联机线、单卡下载）在“工具”菜单。");
        }

        private void BuildNdsTab(TabPage page, PlatformDef def)
        {
            Label lblLayout = new Label();
            lblLayout.Text = "屏幕布局";
            lblLayout.SetBounds(12, 20, 84, 22);
            page.Controls.Add(lblLayout);

            _ndsLayoutBox = new ComboBox();
            _ndsLayoutBox.DropDownStyle = ComboBoxStyle.DropDownList;
            for (int i = 0; i < NdsLayoutLabels.Length; i++) _ndsLayoutBox.Items.Add(NdsLayoutLabels[i]);
            for (int i = 0; i < NdsLayoutValues.Length; i++)
            {
                if (NdsLayoutValues[i] == _ndsLayout) _ndsLayoutBox.SelectedIndex = i;
            }
            if (_ndsLayoutBox.SelectedIndex < 0) _ndsLayoutBox.SelectedIndex = 0;
            _ndsLayoutBox.SetBounds(108, 18, 300, 24);
            page.Controls.Add(_ndsLayoutBox);

            Label lblGap = new Label();
            lblGap.Text = "屏幕间距";
            lblGap.SetBounds(430, 20, 70, 22);
            page.Controls.Add(lblGap);

            _ndsGapBox = new NumericUpDown();
            _ndsGapBox.Minimum = 0;
            _ndsGapBox.Maximum = 200;
            _ndsGapBox.Value = Math.Max(0, Math.Min(200, _ndsScreenGap));
            _ndsGapBox.SetBounds(500, 18, 70, 24);
            page.Controls.Add(_ndsGapBox);

            Label lblTouch = new Label();
            lblTouch.Text = "触摸方式";
            lblTouch.SetBounds(12, 56, 84, 22);
            page.Controls.Add(lblTouch);

            _ndsTouchBox = new ComboBox();
            _ndsTouchBox.DropDownStyle = ComboBoxStyle.DropDownList;
            for (int i = 0; i < NdsTouchLabels.Length; i++) _ndsTouchBox.Items.Add(NdsTouchLabels[i]);
            for (int i = 0; i < NdsTouchValues.Length; i++)
            {
                if (NdsTouchValues[i] == _ndsTouchMode) _ndsTouchBox.SelectedIndex = i;
            }
            if (_ndsTouchBox.SelectedIndex < 0) _ndsTouchBox.SelectedIndex = 0;
            _ndsTouchBox.SetBounds(108, 54, 300, 24);
            page.Controls.Add(_ndsTouchBox);

            Label lblConsole = new Label();
            lblConsole.Text = "控制台模式";
            lblConsole.SetBounds(442, 56, 84, 22);
            page.Controls.Add(lblConsole);

            _ndsConsoleBox = new ComboBox();
            _ndsConsoleBox.DropDownStyle = ComboBoxStyle.DropDownList;
            for (int i = 0; i < NdsConsoleLabels.Length; i++) _ndsConsoleBox.Items.Add(NdsConsoleLabels[i]);
            for (int i = 0; i < NdsConsoleValues.Length; i++)
            {
                if (NdsConsoleValues[i] == _ndsConsoleMode) _ndsConsoleBox.SelectedIndex = i;
            }
            if (_ndsConsoleBox.SelectedIndex < 0) _ndsConsoleBox.SelectedIndex = 0;
            _ndsConsoleBox.SetBounds(530, 54, 150, 24);
            page.Controls.Add(_ndsConsoleBox);

            Label lblView = new Label();
            lblView.Text = "屏幕呈现";
            lblView.SetBounds(12, 92, 84, 22);
            page.Controls.Add(lblView);

            _ndsViewBox = new ComboBox();
            _ndsViewBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _ndsViewBox.Items.Add("分离式（真机间距 + 转轴）");
            _ndsViewBox.Items.Add("贴合（上下两屏连在一起）");
            _ndsViewBox.Items.Add("自由布局（双窗口：上屏 + 下屏独立窗口）");
            _ndsViewBox.SelectedIndex = _ndsViewFree ? 2 : (_ndsSplitView ? 0 : 1);
            _ndsViewBox.SelectedIndexChanged += delegate { _ndsViewDirty = true; };
            _ndsViewBox.SetBounds(108, 90, 240, 24);
            page.Controls.Add(_ndsViewBox);

            Label lblInterp = new Label();
            lblInterp.Text = "音频插值";
            lblInterp.SetBounds(486, 92, 64, 22);
            page.Controls.Add(lblInterp);

            _ndsInterpBox = new ComboBox();
            _ndsInterpBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _ndsInterpBox.Items.Add("None");
            _ndsInterpBox.Items.Add("Cosine");
            _ndsInterpBox.Items.Add("Cubic");
            int interpIndex = _ndsInterpBox.Items.IndexOf(_ndsAudioInterp);
            _ndsInterpBox.SelectedIndex = interpIndex < 0 ? 2 : interpIndex;
            _ndsInterpBox.SetBounds(552, 90, 96, 24);
            page.Controls.Add(_ndsInterpBox);

            Button btnResetLayout = new Button();
            btnResetLayout.Text = "重置画面布局";
            btnResetLayout.SetBounds(356, 89, 120, 26);
            btnResetLayout.Click += delegate
            {
                _resetNdsLayout = true;
                _ndsViewBox.SelectedIndex = 2;
            };
            page.Controls.Add(btnResetLayout);

            _ndsBootBox = new CheckBox();
            _ndsBootBox.Text = "跳过开机动画直接启动（BIOS 还是会使用）";
            _ndsBootBox.Checked = _ndsBootDirectly;
            _ndsBootBox.SetBounds(12, 126, 560, 24);
            page.Controls.Add(_ndsBootBox);

            Label lblBios = new Label();
            lblBios.Name = "biosStatus";
            lblBios.Text = BiosStatusText("nds");
            lblBios.SetBounds(12, 156, 300, 22);
            lblBios.AutoEllipsis = true;
            page.Controls.Add(lblBios);

            /* Slot-2 GBA 卡：NDS 卡带插槽里再插一张 GBA 卡（苍月 + 晓月这类联动）。 */
            Label lblSlot2 = new Label();
            lblSlot2.Text = "GBA 卡槽（Slot-2）";
            lblSlot2.SetBounds(12, 190, 140, 22);
            page.Controls.Add(lblSlot2);

            _ndsGbaBox = new TextBox();
            _ndsGbaBox.ReadOnly = true;
            _ndsGbaBox.Text = string.IsNullOrEmpty(_ndsGbaPath)
                ? "（未插卡）"
                : Path.GetFileName(_ndsGbaPath);
            _ndsGbaBox.SetBounds(156, 188, 314, 24);
            page.Controls.Add(_ndsGbaBox);

            Button btnPick = new Button();
            btnPick.Text = "选择…";
            btnPick.SetBounds(478, 187, 70, 26);
            btnPick.Click += delegate { PickNdsGba(); };
            page.Controls.Add(btnPick);

            Button btnClear = new Button();
            btnClear.Text = "清除";
            btnClear.SetBounds(558, 187, 70, 26);
            btnClear.Click += delegate
            {
                _ndsGbaPath = "";
                _ndsGbaBox.Text = "（未插卡）";
            };
            page.Controls.Add(btnClear);

            _ndsBottomTopBox = new CheckBox();
            _ndsBottomTopBox.Text = "下屏窗口置顶（双窗口/自由布局时）";
            _ndsBottomTopBox.Checked = _ndsBottomTopmost;
            _ndsBottomTopBox.SetBounds(12, 222, 360, 24);
            page.Controls.Add(_ndsBottomTopBox);

            _ndsChromelessBox = new CheckBox();
            _ndsChromelessBox.Text = "下屏窗口无边框（整窗触摸区；Ctrl+拖动移动）";
            _ndsChromelessBox.Checked = _ndsBottomChromeless;
            _ndsChromelessBox.SetBounds(12, 252, 460, 24);
            page.Controls.Add(_ndsChromelessBox);

            _ndsFullscreenBox = new CheckBox();
            _ndsFullscreenBox.Text = "下屏窗口全屏（仅当它在另一块屏幕）";
            _ndsFullscreenBox.Checked = _ndsBottomFullscreen;
            _ndsFullscreenBox.SetBounds(12, 282, 460, 24);
            page.Controls.Add(_ndsFullscreenBox);

            _ndsGbaAskBox = new CheckBox();
            _ndsGbaAskBox.Text = "载入 NDS 游戏时询问要不要插 GBA 卡（Slot-2）";
            _ndsGbaAskBox.Checked = _ndsGbaAsk;
            _ndsGbaAskBox.SetBounds(12, 312, 560, 24);
            page.Controls.Add(_ndsGbaAskBox);

            Label lblPortrait = new Label();
            lblPortrait.Text = "竖屏方向";
            lblPortrait.SetBounds(12, 344, 84, 22);
            page.Controls.Add(lblPortrait);

            _ndsPortraitBox = new ComboBox();
            _ndsPortraitBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _ndsPortraitBox.Items.Add("关闭（默认横屏）");
            _ndsPortraitBox.Items.Add("竖屏（顺时针 90°）");
            _ndsPortraitBox.Items.Add("竖屏（逆时针 90°）");
            _ndsPortraitBox.SelectedIndex = _ndsPortrait == "CW" ? 1 : (_ndsPortrait == "CCW" ? 2 : 0);
            _ndsPortraitBox.SetBounds(108, 342, 240, 24);
            page.Controls.Add(_ndsPortraitBox);
            AddHelp(page, 470, 342, "竖屏：两块 NDS 屏幕各旋转 90° 后左右排列，上屏在左、下屏在右。\r\n分离式保留竖向转轴，贴合式紧贴；自由布局时两个独立窗口也按竖屏比例。\r\n设置会立即应用，不需要重载 ROM。");

            AddHelp(page, 580, 17, "屏幕布局：\r\n分离式 = 按真机留出转轴区（NDS 真机点距 0.24mm，屏幕间隙约 21mm ≈ 88 像素，下面“屏幕间距”可改）；\r\n贴合 = 核心原始 256×384，两屏之间不画东西。");
            AddHelp(page, 414, 55, "触摸方式：鼠标 / 真实触摸屏 / 关闭。\r\n选“触摸（真实触摸屏）”时可把下屏窗口拖到触摸显示器上用。");
            AddHelp(page, 686, 53, "控制台模式：DS 兼容性最好；DSi 需要对应 BIOS/固件。");
            AddHelp(page, 656, 91, "屏幕呈现：\r\n自由布局 = 双窗口：主窗口只显示上屏，下屏是独立窗口（可拖到第二台/触摸显示器），\r\n两屏初始按真机上下对齐；鼠标点下屏窗口就是触摸。");
            AddBiosButton(page, "nds", 380, 152);
            AddHelp(page, 504, 152, "BIOS：bios7.bin（16 KB）、bios9.bin（4 KB）、firmware.bin（256 KB），可选，缺了用 FreeBIOS。\r\n点“添加 BIOS”选择文件，程序会按大小/内容审核后再复制到 cores\\NINTENDO_DS\\bios\\。");
            AddHelp(page, 680, 188, "Slot-2：选一张 GBA ROM 后重新打开 NDS 游戏，核心会按“双卡”启动\r\n（苍月的十字架识别到晓月圆舞曲会给游戏内奖励）；GBA 卡的存档在 NDS 游戏目录下。\r\n倒带：NDS 状态约 6.5 MB/次，暂时禁用；即时存档/读档不受影响。");
        }

        private void PickNdsGba()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择 Slot-2 的 GBA ROM";
                dlg.Filter = "GBA ROM|*.gba;*.agb|所有文件|*.*";
                if (File.Exists(_ndsGbaPath))
                {
                    dlg.InitialDirectory = Path.GetDirectoryName(_ndsGbaPath);
                }
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _ndsGbaPath = dlg.FileName;
                    _ndsGbaBox.Text = Path.GetFileName(_ndsGbaPath);
                }
            }
        }
        private void BuildThreeDsTab(TabPage page, PlatformDef def)
        {
            Label lblView = new Label();
            lblView.Text = "屏幕呈现";
            lblView.SetBounds(12, 18, 80, 22);
            page.Controls.Add(lblView);

            _tdsDualBox = new CheckBox();
            _tdsDualBox.Text = "自由布局（双窗口：上屏在主窗口，下屏是独立窗口，可拖到触摸显示器）";
            _tdsDualBox.Checked = _threeDsDual;
            _tdsDualBox.CheckedChanged += delegate { _threeDsDualDirty = true; };
            _tdsDualBox.SetBounds(104, 16, 540, 24);
            page.Controls.Add(_tdsDualBox);

            Label lblBottom = new Label();
            lblBottom.Text = "下屏窗口";
            lblBottom.SetBounds(12, 54, 80, 22);
            page.Controls.Add(lblBottom);

            _tdsChromelessBox = new CheckBox();
            _tdsChromelessBox.Text = "无边框（防误触，Ctrl+拖动移动）";
            _tdsChromelessBox.Checked = _ndsBottomChromeless;
            _tdsChromelessBox.SetBounds(104, 52, 250, 24);
            page.Controls.Add(_tdsChromelessBox);

            _tdsFullscreenBox = new CheckBox();
            _tdsFullscreenBox.Text = "全屏（仅副屏）";
            _tdsFullscreenBox.Checked = _ndsBottomFullscreen;
            _tdsFullscreenBox.SetBounds(360, 52, 130, 24);
            page.Controls.Add(_tdsFullscreenBox);

            _tdsTopmostBox = new CheckBox();
            _tdsTopmostBox.Text = "置顶";
            _tdsTopmostBox.Checked = _ndsBottomTopmost;
            _tdsTopmostBox.SetBounds(500, 52, 90, 24);
            page.Controls.Add(_tdsTopmostBox);

            Label lbl3d = new Label();
            lbl3d.Text = "3D 显示";
            lbl3d.SetBounds(12, 92, 80, 22);
            page.Controls.Add(lbl3d);

            _tds3dMode = new ComboBox();
            _tds3dMode.DropDownStyle = ComboBoxStyle.DropDownList;
            _tds3dMode.Items.Add("关（普通 2D）");
            _tds3dMode.Items.Add("红蓝眼镜（anaglyph）");
            _tds3dMode.Items.Add("左右并排（side by side）");
            _tds3dMode.Items.Add("交错（interlaced）");
            _tds3dMode.Items.Add("反向交错（reverse interlaced）");
            _tds3dMode.SelectedIndex = 0;
            if (_threedMode == "anaglyph") _tds3dMode.SelectedIndex = 1;
            else if (_threedMode == "side_by_side") _tds3dMode.SelectedIndex = 2;
            else if (_threedMode == "interlaced") _tds3dMode.SelectedIndex = 3;
            else if (_threedMode == "reverse-interlaced") _tds3dMode.SelectedIndex = 4;
            _tds3dMode.SetBounds(104, 90, 360, 24);
            page.Controls.Add(_tds3dMode);

            _tds3dFactor = new ComboBox();
            _tds3dFactor.DropDownStyle = ComboBoxStyle.DropDownList;
            _tds3dFactor.Items.Add("强度 100%");
            _tds3dFactor.Items.Add("强度 60%");
            _tds3dFactor.SelectedIndex = _threedFactor < 80 ? 1 : 0;
            _tds3dFactor.SetBounds(478, 90, 140, 24);
            page.Controls.Add(_tds3dFactor);

            _tdsMotionBox = new CheckBox();
            _tdsMotionBox.Text = "动作感应（6 轴；用按键模拟俯仰/转动/滚动，按键设置里可改）";
            _tdsMotionBox.Checked = _motion3d;
            _tdsMotionBox.SetBounds(12, 128, 620, 24);
            page.Controls.Add(_tdsMotionBox);

            Label lblMic = new Label();
            lblMic.Text = "麦克风";
            lblMic.SetBounds(12, 166, 80, 22);
            page.Controls.Add(lblMic);

            _tdsMicBox = new ComboBox();
            _tdsMicBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _tdsMicBox.Items.Add("关");
            _tdsMicBox.Items.Add("底噪（Static）");
            _tdsMicBox.Items.Add("噪声 / 吹气（Noise）");
            _tdsMicBox.Items.Add("手柄麦克风（DualSense 蓝牙）");
            _tdsMicBox.SelectedIndex = 0;
            if (_micSource == "static") _tdsMicBox.SelectedIndex = 1;
            else if (_micSource == "noise") _tdsMicBox.SelectedIndex = 2;
            else if (_micSource == "dualsense") _tdsMicBox.SelectedIndex = 3;
            _tdsMicBox.SetBounds(104, 164, 300, 24);
            page.Controls.Add(_tdsMicBox);

            Label lblCam = new Label();
            lblCam.Text = "摄像头";
            lblCam.SetBounds(12, 202, 80, 22);
            page.Controls.Add(lblCam);

            _tdsCamBox = new TextBox();
            _tdsCamBox.Text = _camImage;
            _tdsCamBox.SetBounds(104, 200, 430, 24);
            page.Controls.Add(_tdsCamBox);

            Button btnCam = new Button();
            btnCam.Text = "浏览…";
            btnCam.SetBounds(546, 199, 84, 26);
            btnCam.Click += delegate
            {
                using (OpenFileDialog d = new OpenFileDialog())
                {
                    d.Filter = "图片 / 3DS 3D 照片|*.png;*.jpg;*.jpeg;*.bmp;*.mpo|所有文件 (*.*)|*.*";
                    if (d.ShowDialog(this) == DialogResult.OK) _tdsCamBox.Text = d.FileName;
                }
            };
            page.Controls.Add(btnCam);

            AddHelp(page, 660, 17, "屏幕呈现：\r\n单窗口 = 上下双屏在一张画面里（上屏占满宽度，下屏 4:3 居中留黑边）；\r\n自由布局 = 双窗口：上屏在主窗口，下屏是独立窗口，可拖到第二台/触摸显示器。");
            AddHelp(page, 590, 53, "下屏窗口：无边框（防误触，Ctrl+拖动移动）、全屏（仅副屏）、置顶。\r\n双窗口时下屏窗口按真机比例比上屏窄。");
            AddHelp(page, 636, 91, "3D 显示：\r\n红蓝眼镜 = 给红/青眼镜用；频闪（快门）眼镜不支持（核心没有帧序列输出）。\r\n改完请重载 ROM（文件 → 重载 ROM）。");
            AddHelp(page, 636, 127, "动作感应：6 轴模拟；在“按键设置 → 3DS”里给俯仰/左右转动/左右滚动设键。\r\n加载 ROM 时生效，改完请重载 ROM。");
            AddHelp(page, 420, 165, "麦克风：关 / 底噪（Static）/ 噪声（Noise，吹气）/ 手柄麦克风（DualSense，蓝牙下走 HID 音频）。\r\n加载 ROM 时生效。");
            AddHelp(page, 636, 201, "摄像头：支持普通图片，也支持 3DS 真机导出的 3D 照片（.mpo，会自动取左图）。\r\n加载 ROM 时生效。");

            Label lblMs = new Label();
            lblMs.Text = "动作感应：按下速度";
            lblMs.SetBounds(12, 240, 150, 22);
            page.Controls.Add(lblMs);

            _motionSpeedBar = new TrackBar();
            _motionSpeedBar.Minimum = 5;
            _motionSpeedBar.Maximum = 80;
            _motionSpeedBar.TickFrequency = 5;
            _motionSpeedBar.SmallChange = 1;
            _motionSpeedBar.LargeChange = 5;
            _motionSpeedBar.Value = (int)Math.Round(Math.Max(0.5f, Math.Min(8.0f, _motionSpeed)) * 10f);
            _motionSpeedBar.SetBounds(180, 232, 300, 36);
            page.Controls.Add(_motionSpeedBar);

            Label lblMsVal = new Label();
            lblMsVal.SetBounds(490, 240, 160, 22);
            lblMsVal.Text = (_motionSpeedBar.Value / 10f).ToString("0.0") + " /秒";
            _motionSpeedBar.ValueChanged += delegate
            {
                lblMsVal.Text = (_motionSpeedBar.Value / 10f).ToString("0.0") + " /秒";
            };
            page.Controls.Add(lblMsVal);

            Label lblMr = new Label();
            lblMr.Text = "动作感应：回正速度";
            lblMr.SetBounds(12, 308, 150, 22);
            page.Controls.Add(lblMr);

            _motionReturnBar = new TrackBar();
            _motionReturnBar.Minimum = 5;
            _motionReturnBar.Maximum = 120;
            _motionReturnBar.TickFrequency = 10;
            _motionReturnBar.SmallChange = 1;
            _motionReturnBar.LargeChange = 10;
            _motionReturnBar.Value = (int)Math.Round(Math.Max(0.5f, Math.Min(12.0f, _motionReturn)) * 10f);
            _motionReturnBar.SetBounds(180, 300, 300, 36);
            page.Controls.Add(_motionReturnBar);

            Label lblMrVal = new Label();
            lblMrVal.SetBounds(490, 308, 160, 22);
            lblMrVal.Text = (_motionReturnBar.Value / 10f).ToString("0.0") + " /秒";
            _motionReturnBar.ValueChanged += delegate
            {
                lblMrVal.Text = (_motionReturnBar.Value / 10f).ToString("0.0") + " /秒";
            };
            page.Controls.Add(lblMrVal);
            AddHelp(page, 680, 240, "按下速度：越大越快到达目标姿态（默认 2.8/秒）。\r\n回正速度：松开后回到中性的速度（默认 6.0/秒，通常比按下快）。");
            Label lblPortrait = new Label();
            lblPortrait.Text = "竖屏方向";
            lblPortrait.SetBounds(12, 360, 80, 22);
            page.Controls.Add(lblPortrait);

            _tdsPortraitBox = new ComboBox();
            _tdsPortraitBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _tdsPortraitBox.Items.Add("关闭（默认横屏）");
            _tdsPortraitBox.Items.Add("竖屏（顺时针 90°）");
            _tdsPortraitBox.Items.Add("竖屏（逆时针 90°）");
            _tdsPortraitBox.SelectedIndex = _threeDsPortrait == "CW" ? 1 : (_threeDsPortrait == "CCW" ? 2 : 0);
            _tdsPortraitBox.SetBounds(104, 358, 260, 24);
            page.Controls.Add(_tdsPortraitBox);
            AddHelp(page, 500, 358, "3DS 竖屏：上屏 400×240、下屏 320×240 真机尺寸不同；\r\n旋转后按真机比例左右排列，并按横中线对齐（不强行等高）。\r\n横竖屏不记忆，重启默认横屏。");
        }

        private void BuildPspTab(TabPage page, PlatformDef def)
        {
            Label lblRes = new Label();
            lblRes.Text = "渲染分辨率";
            lblRes.SetBounds(12, 18, 90, 22);
            page.Controls.Add(lblRes);

            _pspResBox = new ComboBox();
            _pspResBox.DropDownStyle = ComboBoxStyle.DropDownList;
            foreach (string s in PspResolutionLabels) _pspResBox.Items.Add(s);
            _pspResBox.SelectedIndex = Math.Max(0, Array.IndexOf(PspResolutionValues, _pspResolution));
            _pspResBox.SetBounds(110, 16, 300, 24);
            page.Controls.Add(_pspResBox);

            Label lblCpu = new Label();
            lblCpu.Text = "CPU 核心";
            lblCpu.SetBounds(12, 58, 90, 22);
            page.Controls.Add(lblCpu);

            _pspCpuBox = new ComboBox();
            _pspCpuBox.DropDownStyle = ComboBoxStyle.DropDownList;
            foreach (string s in PspCpuLabels) _pspCpuBox.Items.Add(s);
            _pspCpuBox.SelectedIndex = Math.Max(0, Array.IndexOf(PspCpuValues, _pspCpuCore));
            _pspCpuBox.SetBounds(110, 56, 300, 24);
            page.Controls.Add(_pspCpuBox);

            _pspAutoSkipBox = new CheckBox();
            _pspAutoSkipBox.Text = "允许自动跳帧（默认关；关了更接近真机节奏，卡的话再开）";
            _pspAutoSkipBox.Checked = _pspAutoFrameSkip;
            _pspAutoSkipBox.SetBounds(12, 96, 650, 24);
            page.Controls.Add(_pspAutoSkipBox);

            _pspFastMemBox = new CheckBox();
            _pspFastMemBox.Text = "Fast Memory（默认开；战神/斯巴达之魂等游戏崩溃时关掉——已知兼容性问题）";
            _pspFastMemBox.Checked = _pspFastMemory;
            _pspFastMemBox.SetBounds(12, 126, 650, 24);
            page.Controls.Add(_pspFastMemBox);

            _pspFrameDupBox = new CheckBox();
            _pspFrameDupBox.Text = "30fps 游戏补帧到 60（更平滑；战神这类 30fps 游戏建议开）";
            _pspFrameDupBox.Checked = _pspFrameDup;
            _pspFrameDupBox.SetBounds(12, 156, 650, 24);
            page.Controls.Add(_pspFrameDupBox);

            AddHelp(page, 676, 200,
                "PSP 用 PPSSPP 核心（cores\\ppsspp_libretro.dll，需要显卡 OpenGL）。\r\n" +
                "画面：真机 480×272；2x/3x 只提高内部渲染分辨率（窗口会跟着变大）。\r\n" +
                "改完请重载 ROM（文件 → 重载 ROM）生效。\r\n" +
                "存档由核心写进 saves\\Native\\PSP\\<游戏>\\（memstick 结构），不是前端 .sav；\r\n" +
                "即时存档每次约 40~80 MB，倒带已按机种能力禁用。");

            AddHelp(page, 420, 17,
                "渲染分辨率：1x = 真机 480×272；2x/3x 是 PPSSPP 的超采样，画质更细但更吃显卡，\r\n" +
                "窗口按核心上报的尺寸放大。改完重载 ROM 生效。");
            AddHelp(page, 420, 57,
                "CPU 核心：Dynarec（JIT）最快，默认；IR 解释器 / 解释器用于 JIT 出问题时排查，会明显变慢。\r\n" +
                "改完重载 ROM 生效。");
            AddHelp(page, 680, 127,
                "Fast Memory：PPSSPP 的快速内存访问优化，默认开。\r\n" +
                "已知《战神：斯巴达之魂》等游戏在开启时会崩溃/卡死，遇到就把这里关掉，再重载 ROM。\r\n" +
                "关掉后模拟会略慢，但兼容性更好。");
            AddHelp(page, 680, 157,
                "30fps 游戏补帧到 60：PPSSPP 把 30fps 的游戏画面每帧重复一次，输出 60Hz。\r\n" +
                "《战神：斯巴达之魂》是 30fps 游戏，开启后在 60Hz 显示器上更平滑（实测 30fps 的 60ms 帧间隔变成 17ms）。\r\n" +
                "改完重载 ROM 生效。");
        }

        /// <summary>FC/SFC/MD：核心信息 + 2P 说明；FC 额外给 FDS BIOS 安装入口。</summary>
        private void BuildClassicTab(TabPage page, PlatformDef def)
        {
            Label title = new Label();
            title.Text = "【" + def.Label + "】";
            title.Font = new Font("Microsoft YaHei", 11f, FontStyle.Bold);
            title.SetBounds(12, 16, 650, 26);
            page.Controls.Add(title);

            Label info = new Label();
            info.Text = "核心：" + CoreRegistry.CoreSummaryCached(def.Id);
            info.SetBounds(12, 50, 640, 26);
            info.AutoEllipsis = true;
            page.Controls.Add(info);
            string helpText = def.Note;
            if (def.Id == PlatformRegistry.WiiuId || def.Id == PlatformRegistry.Ps3Id ||
                def.Id == PlatformRegistry.X360Id || def.Id == PlatformRegistry.PsvId)
            {
                helpText += "\r\n\r\n" + FirmwareCheck.Guideline(def.Id);
            }
            AddHelp(page, 676, 14, helpText);

            if (def.Id == PlatformRegistry.FcId)
            {
                Label bios = new Label();
                bios.Name = "biosStatus";
                bios.Text = BiosStatusText("nes");
                bios.SetBounds(12, 210, 650, 44);
                page.Controls.Add(bios);
                AddBiosButton(page, "nes", 12, 262);
            }
            else if (def.Id == PlatformRegistry.PceId)
            {
                Label bios = new Label();
                bios.Name = "biosStatus";
                bios.Text = BiosStatusText("pce");
                bios.SetBounds(12, 210, 650, 44);
                page.Controls.Add(bios);
                AddBiosButton(page, "pce", 12, 262);
            }
            else if (def.Id == "ps")
            {
                Label bios = new Label();
                bios.Name = "biosStatus";
                bios.Text = BiosStatusText("ps");
                bios.SetBounds(12, 210, 650, 44);
                page.Controls.Add(bios);
                AddBiosButton(page, "ps", 12, 262);
                AddPsMemoryCard(page);
            }
            else if (def.Id == PlatformRegistry.GcId)
            {
                Label sys = new Label();
                sys.Name = "sysStatus";
                sys.Text = DolphinSysStatusText();
                sys.SetBounds(12, 84, 660, 60);
                page.Controls.Add(sys);
            }
            else if (def.Id == PlatformRegistry.WiiuId || def.Id == PlatformRegistry.Ps3Id ||
                     def.Id == PlatformRegistry.X360Id || def.Id == PlatformRegistry.PsvId)
            {
                /* 四个高级机种：核心数据目录 + 固件/keys 状态（版权文件只提示路径，不下载）。 */
                FirmwareCheck.EnsureFolders(def.Id);
                Label fw = new Label();
                fw.Name = "fwStatus";
                fw.Text = FirmwareCheck.StatusText(def.Id);
                fw.SetBounds(12, 84, 660, 76);
                page.Controls.Add(fw);

                Button openFw = new Button();
                openFw.Text = "打开系统文件夹…";
                openFw.SetBounds(12, 168, 140, 26);
                openFw.Click += delegate { OpenFirmwareFolder(def.Id); };
                page.Controls.Add(openFw);

                Button recheck = new Button();
                recheck.Text = "重新检查";
                recheck.SetBounds(160, 168, 100, 26);
                recheck.Click += delegate
                {
                    Control status = page.Controls["fwStatus"];
                    if (status != null) status.Text = FirmwareCheck.StatusText(def.Id);
                };
                page.Controls.Add(recheck);

                if (def.Id == PlatformRegistry.WiiuId)
                {
                    Button importKeys = new Button();
                    importKeys.Text = "导入密钥…";
                    importKeys.SetBounds(268, 168, 120, 26);
                    importKeys.Click += delegate
                    {
                        using (WiiUKeyImportForm form = new WiiUKeyImportForm())
                        {
                            form.ShowDialog(this);
                        }
                        Control status = page.Controls["fwStatus"];
                        if (status != null) status.Text = FirmwareCheck.StatusText(def.Id);
                    };
                    page.Controls.Add(importKeys);
                }
            }
            else if (def.Id == PlatformRegistry.GgId || def.Id == PlatformRegistry.SmsId ||
                     def.Id == PlatformRegistry.NgpId)
            {
                /* GG/SMS/NGPC 都不需要 BIOS；这里只写清楚能力边界，避免用户去装 BIOS。 */
                Label note = new Label();
                note.Text = def.Id == PlatformRegistry.NgpId
                    ? "不需要 BIOS：Beetle NeoPop 走内置 HLE（实测 SODChess / Puzzle Gems / Gears of Fate 直接启动）。\r\n" +
                      "核心数据在 cores\\SNK_NEO_GEO_POCKET_COLOR\\bios\\；画面 160×152，帧率 60.25，1P。"
                    : "不需要 BIOS；SMS/GG 与 MD 共用 Genesis Plus GX（PAL 游戏会按 49.7fps 自动排帧）。\r\n" +
                      "SMS 支持 2P（第二个手柄），GG 真机只有 1P；画面 SMS 256×192、GG 160×144。";
                note.SetBounds(12, 206, 660, 58);
                note.ForeColor = Color.FromArgb(70, 76, 86);
                page.Controls.Add(note);
            }
            else if (def.Id == PlatformRegistry.MsxId)
            {
                Label bios = new Label();
                bios.Name = "biosStatus";
                bios.Text = BiosStatusText("msx");
                bios.SetBounds(12, 206, 660, 44);
                page.Controls.Add(bios);
                AddBiosButton(page, "msx", 12, 256);
            }
            else if (def.Id == PlatformRegistry.X68000Id)
            {
                Label bios = new Label();
                bios.Name = "biosStatus";
                bios.Text = BiosStatusText("x68000");
                bios.SetBounds(12, 206, 660, 44);
                page.Controls.Add(bios);
                AddBiosButton(page, "x68000", 12, 256);
            }
            else if (def.Id == PlatformRegistry.DcId)
            {
                Label bios = new Label();
                bios.Name = "biosStatus";
                bios.Text = BiosStatusText("dc");
                bios.SetBounds(12, 206, 660, 60);
                page.Controls.Add(bios);
                AddBiosButton(page, "dc", 12, 272);
                Label note = new Label();
                note.Text = "没有 BIOS 也能玩：前端会自动启用核心的 HLE BIOS（兼容性略差）。";
                note.SetBounds(12, 310, 660, 26);
                note.ForeColor = Color.FromArgb(70, 76, 86);
                page.Controls.Add(note);

                /* ---- 记忆卡槽（A1 扩展槽）：选卡 = 把选中的 .vmu 放进 memorycard1.vmu ---- */
                string slotCard = StorageLayout.CardPath(RetroPlatform.Dreamcast);
                Label cardLabel = new Label();
                cardLabel.Text = "记忆卡（A1 扩展槽）";
                cardLabel.SetBounds(12, 338, 140, 22);
                page.Controls.Add(cardLabel);

                ComboBox cards = new ComboBox();
                cards.SetBounds(152, 336, 258, 24);
                cards.DropDownStyle = ComboBoxStyle.DropDownList;
                page.Controls.Add(cards);

                Button browse = new Button();
                browse.Text = "浏览…";
                browse.SetBounds(412, 335, 70, 26);
                page.Controls.Add(browse);

                Button insert = new Button();
                insert.Text = "插入所选卡";
                insert.SetBounds(486, 335, 100, 26);
                page.Controls.Add(insert);

                Label cardStatus = new Label();
                cardStatus.SetBounds(12, 364, 660, 20);
                cardStatus.ForeColor = Color.FromArgb(60, 66, 76);
                page.Controls.Add(cardStatus);

                Button newCard = new Button();
                newCard.Text = "新建空卡";
                newCard.SetBounds(12, 388, 100, 26);
                page.Controls.Add(newCard);

                Label cardNote = new Label();
                cardNote.Text = "A1 = 1P 扩展槽（VMU）；改卡后重开游戏生效。插卡/导出/删除存档请用 工具 → 记忆卡管理器…";
                cardNote.SetBounds(118, 392, 578, 22);
                cardNote.ForeColor = Color.FromArgb(90, 96, 106);
                page.Controls.Add(cardNote);

                Action refresh = delegate
                {
                    cards.Items.Clear();
                    try
                    {
                        string dir = Path.GetDirectoryName(slotCard);
                        Directory.CreateDirectory(dir);
                        foreach (string f in Directory.GetFiles(dir, "*.vmu"))
                        {
                            cards.Items.Add(f);
                        }
                    }
                    catch
                    {
                    }
                    if (!cards.Items.Contains(slotCard)) cards.Items.Add(slotCard);
                    cards.SelectedItem = slotCard;
                    cardStatus.Text = DcCardSlotStatus(slotCard);
                };

                insert.Click += delegate
                {
                    try
                    {
                        string pick = cards.SelectedItem as string;
                        if (pick == null || !File.Exists(pick)) return;
                        if (!string.Equals(pick, slotCard, StringComparison.OrdinalIgnoreCase))
                        {
                            if (File.Exists(slotCard))
                            {
                                File.Copy(slotCard, slotCard + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), true);
                            }
                            File.Copy(pick, slotCard, true);
                        }
                        refresh();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, ex.Message, "插入记忆卡失败", MessageBoxButtons.OK, MessageBoxIcon.Hand);
                    }
                };

                browse.Click += delegate
                {
                    using (OpenFileDialog dlg = new OpenFileDialog())
                    {
                        dlg.Title = "选择要插入 A1 槽的 VMU 记忆卡";
                        dlg.Filter = "Dreamcast VMU|*.vmu|所有文件|*.*";
                        if (dlg.ShowDialog(this) != DialogResult.OK) return;
                        try
                        {
                            if (File.Exists(slotCard))
                            {
                                File.Copy(slotCard, slotCard + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), true);
                            }
                            File.Copy(dlg.FileName, slotCard, true);
                            refresh();
                        }
                        catch (Exception ex)
                        {
                            MessageBox.Show(this, ex.Message, "插入记忆卡失败", MessageBoxButtons.OK, MessageBoxIcon.Hand);
                        }
                    }
                };

                newCard.Click += delegate
                {
                    if (MessageBox.Show(this, "会清空 A1 槽当前卡（先自动备份），继续？", "新建空卡",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                    try
                    {
                        if (File.Exists(slotCard))
                        {
                            File.Copy(slotCard, slotCard + ".bak_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"), true);
                        }
                        DcVmuTool.CreateBlank(slotCard);
                        refresh();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, ex.Message, "新建空卡失败", MessageBoxButtons.OK, MessageBoxIcon.Hand);
                    }
                };

                refresh();
            }
            else if (def.Id == PlatformRegistry.Ps2Id)
            {
                Label bios = new Label();
                bios.Name = "biosStatus";
                bios.Text = BiosStatusText("ps2");
                bios.SetBounds(12, 206, 660, 44);
                page.Controls.Add(bios);
                AddBiosButton(page, "ps2", 12, 256);
                Label note = new Label();
                note.Text = "PS2 BIOS 会临时镜像到 cores\\SONY_PLAYSTATION_2\\bios\\pcsx2\\bios\\（PCSX2 只在这个子目录里找 BIOS；\r\n" +
                    "退出/换游戏时清理，memcards 和 .nvm/.mec 不受影响）。\r\n" +
                    "推荐用 scph39001.bin（美版 1.60）；日版游戏可放 scph10000.bin。";
                note.SetBounds(12, 292, 660, 60);
                note.ForeColor = Color.FromArgb(70, 76, 86);
                page.Controls.Add(note);

                /* PS2 两个记忆卡槽（PCSX2 只认 cores\...\bios\pcsx2\memcards\Mcd001/002.ps2） */
                AddPs2CardSlot(page, 1, 356);
                AddPs2CardSlot(page, 2, 402);
            }
            else if (def.Id == PlatformRegistry.XboxId)
            {
                /* 旧位置的 HDD（cores\...\bios\xemu\）第一次打开设置页就搬到 saves\（改名，不复制）。 */
                string hddMigrated;
                XboxHdd.MigrateLegacy(out hddMigrated);
                Label sys = new Label();
                sys.Name = "sysStatus";
                sys.Text = XboxFilesStatusText();
                sys.SetBounds(12, 198, 660, 42);
                page.Controls.Add(sys);

                Label hdd = new Label();
                hdd.Name = "hddStatus";
                hdd.Text = XboxHdd.StatusText();
                hdd.SetBounds(12, 242, 660, 52);
                page.Controls.Add(hdd);

                Label note = new Label();
                note.Text = "硬盘镜像放在 saves\\MICROSOFT_XBOX\\hdd\\，载入时用核心选项 xemu_hdd_path 直接指向它，\r\n" +
                    "不再复制进 cores\\。xemu 自带的官方 Dashboard 镜像实测 8 GB 虚拟容量、实际约 1.6 MB，\r\n" +
                    "DoA3 可正常启动；“清理缓存并压缩”会清空 X/Y/Z 缓存分区并重写镜像（985 MB → 约 5.4 MB）。";
                note.SetBounds(12, 296, 660, 58);
                note.ForeColor = Color.FromArgb(70, 76, 86);
                page.Controls.Add(note);

                AddBiosButton(page, "xbox", 12, 360);
                AddXboxHddButtons(page);
            }
        }

        /// <summary>SS（世嘉土星）：核心说明 + BIOS 安装 + 区域/卡带。</summary>
        private void BuildSsTab(TabPage page, PlatformDef def)
        {
            Label title = new Label();
            title.Text = "【SS】Sega Saturn";
            title.Font = new Font("Microsoft YaHei", 11f, FontStyle.Bold);
            title.SetBounds(12, 16, 650, 26);
            page.Controls.Add(title);

            Label info = new Label();
            info.Text = "核心：" + CoreRegistry.CoreSummaryCached(def.Id);
            info.SetBounds(12, 50, 640, 26);
            info.AutoEllipsis = true;
            page.Controls.Add(info);
            AddHelp(page, 676, 14, def.Note);

            Label bios = new Label();
            bios.Name = "biosStatus";
            bios.Text = BiosStatusText("ss");
            bios.SetBounds(12, 210, 650, 44);
            page.Controls.Add(bios);
            AddBiosButton(page, "ss", 12, 262);

            Label lblRegion = new Label();
            lblRegion.Text = "区域";
            lblRegion.SetBounds(12, 304, 60, 22);
            page.Controls.Add(lblRegion);

            _ssRegionBox = new ComboBox();
            _ssRegionBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _ssRegionBox.SetBounds(96, 302, 280, 24);
            for (int i = 0; i < SsRegionLabels.Length; i++) _ssRegionBox.Items.Add(SsRegionLabels[i]);
            _ssRegionBox.SelectedIndex = Math.Max(0, Array.IndexOf(SsRegionValues, _ssRegion));
            page.Controls.Add(_ssRegionBox);

            Label lblCart = new Label();
            lblCart.Text = "卡带";
            lblCart.SetBounds(12, 340, 60, 22);
            page.Controls.Add(lblCart);

            _ssCartBox = new ComboBox();
            _ssCartBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _ssCartBox.SetBounds(96, 338, 280, 24);
            for (int i = 0; i < SsCartLabels.Length; i++) _ssCartBox.Items.Add(SsCartLabels[i]);
            _ssCartBox.SelectedIndex = Math.Max(0, Array.IndexOf(SsCartValues, _ssCart));
            page.Controls.Add(_ssCartBox);

            Label note = new Label();
            note.Text = "区域/卡带在载入 ROM 时读取，改完需要重新打开 ROM 生效。\r\n" +
                "需要扩展内存卡的游戏（如《拳皇 95》《奥特曼》）按游戏说明选 1MB/4MB；普通游戏选“自动”即可。\r\n" +
                "MDX 会在打开时提示转换；只有数据轨的镜像没有 BGM。";
            note.SetBounds(12, 378, 650, 66);
            note.ForeColor = Color.FromArgb(70, 76, 86);
            page.Controls.Add(note);
        }

        /// <summary>每个机种页底部：扫描 cores\\ 后选择本机种核心；未调试核心标“暂不支持”。</summary>
        private void AddCoreSelector(TabPage page, PlatformDef def)
        {
            Label lbl = new Label();
            lbl.Text = "核心";
            lbl.SetBounds(12, 460, 60, 22);
            page.Controls.Add(lbl);

            ComboBox box = new ComboBox();
            box.DropDownStyle = ComboBoxStyle.DropDownList;
            box.DropDownWidth = Dpi.S(460);
            box.SetBounds(96, 460, 420, 24);
            page.Controls.Add(box);
            Button coreOpt = new Button();
            coreOpt.Text = "专业核心选项…";
            coreOpt.SetBounds(530, 458, 180, 28);
            coreOpt.Click += delegate
            {
                string core = CorePathForTab(def.Id);
                if (string.IsNullOrEmpty(core))
                {
                    MessageBox.Show(this, "这个机种还没有可用的核心。", "专业核心选项",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                using (CoreOptionsForm form = new CoreOptionsForm(def.Id, core, page.Text))
                {
                    form.ShowDialog(this);
                }
            };
            if (_placeholderTip == null) _placeholderTip = new ToolTip();
            _placeholderTip.SetToolTip(coreOpt, PlaceholderFeatureText(def.Id));
            page.Controls.Add(coreOpt);

            Label presetLabel = new Label();
            presetLabel.Text = "简易预设";
            presetLabel.SetBounds(530, 488, 72, 22);
            _tipForPreset(presetLabel);
            page.Controls.Add(presetLabel);

            ComboBox preset = new ComboBox();
            preset.DropDownStyle = ComboBoxStyle.DropDownList;
            preset.Items.AddRange(new object[] { "原汁原味", "清晰", "CRT", "低延迟", "低配" });
            preset.SelectedIndex = 0;
            preset.SetBounds(530, 512, 110, 24);
            page.Controls.Add(preset);

            Button applyPreset = new Button();
            applyPreset.Text = "应用";
            applyPreset.SetBounds(646, 510, 60, 26);
            applyPreset.Click += delegate { ApplyPreset(def.Id, preset.SelectedIndex); };
            page.Controls.Add(applyPreset);

            Label status = new Label();
            status.SetBounds(12, 484, 480, 30);
            status.AutoEllipsis = true;
            status.ForeColor = Color.FromArgb(70, 76, 86);
            page.Controls.Add(status);

            Button addCore = new Button();
            addCore.Text = "添加核心…";
            addCore.SetBounds(12, 518, 110, 26);
            addCore.Click += delegate { AddCoreFromFile(def.Id, box, status); };
            page.Controls.Add(addCore);

            Button openCore = new Button();
            openCore.Text = "打开核心文件夹";
            openCore.SetBounds(128, 518, 130, 26);
            openCore.Click += delegate { OpenFolder(StorageLayout.CoreDir(def.Id)); };
            page.Controls.Add(openCore);

            Button openBios = new Button();
            openBios.Text = "打开 BIOS 文件夹";
            openBios.SetBounds(264, 518, 130, 26);
            openBios.Click += delegate { OpenFolder(StorageLayout.BiosDir(def.Id)); };
            page.Controls.Add(openBios);

            _coreBoxes[def.Id] = box;
            _coreStatus[def.Id] = status;
            FillCoreBox(def.Id, box, status, false);
            box.SelectedIndexChanged += delegate
            {
                if (box.SelectedIndex < 0) return;
                CoreRegistry.CoreChoice c = box.SelectedItem as CoreRegistry.CoreChoice;
                if (c == null) return;
                if (!c.Supported)
                {
                    status.Text = "该核心暂不支持（我们还没有调试过）。";
                    int good;
                    if (_coreLastGood.TryGetValue(def.Id, out good) && good >= 0)
                    {
                        box.SelectedIndex = good;
                    }
                    MessageBox.Show(this,
                        "暂不支持该核心：\r\n" + c.FileName + "\r\n\r\n" +
                        "它虽然被识别为 " + def.Label + " 核心，但本程序还没有调试/登记；\r\n" +
                        "请选择列表里没有“暂不支持”的核心。",
                        "核心选择", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                _coreSelections[def.Id] = c.FileName;
                _coreLastGood[def.Id] = box.SelectedIndex;
                status.Text = "当前：" + c.FileName;
            };
        }

        /// <summary>“添加核心…”：按内容识别用户选的 DLL，复制成规范文件名并刷新下拉。</summary>
        private void AddCoreFromFile(string platformId, ComboBox box, Label status)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择要添加的核心 DLL（文件名不限，按内容识别）";
                dlg.Filter = "核心 DLL (*.dll)|*.dll|所有文件 (*.*)|*.*";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string msg;
                Cursor previous = Cursor;
                Cursor = Cursors.WaitCursor;
                UseWaitCursor = true;
                try
                {
                    if (!CoreRegistry.ImportCore(dlg.FileName, platformId, out msg))
                    {
                        MessageBox.Show(this, msg, "添加核心", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    CoreRegistry.RescanAll();
                    string canonical = CoreRegistry.CanonicalCoreFile(platformId);
                    if (!string.IsNullOrEmpty(canonical)) _coreSelections[platformId] = canonical;
                    FillCoreBox(platformId, box, status, false);
                    MessageBox.Show(this, msg + "\r\n\r\n重新打开 ROM 后生效。", "添加核心",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                finally
                {
                    UseWaitCursor = false;
                    Cursor = previous;
                }
            }
        }

        /// <summary>
        /// 填核心下拉。allowLoad=false（普通打开设置）只用缓存，不会 LoadLibrary 新核心；
        /// allowLoad=true 只由“刷新核心/BIOS”按钮使用。
        /// </summary>
        private void FillCoreBox(string id, ComboBox box, Label status, bool allowLoad)
        {
            if (box == null) return;
            box.Items.Clear();
            List<CoreRegistry.CoreChoice> choices = CoreRegistry.ScanCores(id, allowLoad);
            string current;
            _coreSelections.TryGetValue(id, out current);
            int selected = -1;
            int lastGood = -1;
            for (int i = 0; i < choices.Count; i++)
            {
                box.Items.Add(choices[i]);
                if (choices[i].Supported && lastGood < 0) lastGood = i;
                if (choices[i].Supported && !string.IsNullOrEmpty(current) &&
                    string.Equals(choices[i].FileName, current, StringComparison.OrdinalIgnoreCase))
                {
                    selected = i;
                }
            }
            if (box.Items.Count == 0)
            {
                box.Items.Add(allowLoad
                    ? "（cores 文件夹里没有找到该机种核心）"
                    : "（核心列表未读取：点“刷新核心/BIOS”）");
                if (status != null)
                {
                    status.Text = allowLoad
                        ? "把对应核心 DLL 放到 cores\\ 后重新打开设置。"
                        : "设置页平时不扫描核心；新加的核心/BIOS 点“刷新核心/BIOS”。";
                }
                return;
            }
            if (selected < 0) selected = lastGood >= 0 ? lastGood : 0;
            _coreLastGood[id] = lastGood;
            box.SelectedIndex = selected;
            CoreRegistry.CoreChoice c = choices[selected];
            /* 注意：这里不要写 _coreSelections[id]。初始填充只负责显示，写进去会让
               MainForm 误判“核心变了”并在点确定后要求重载 ROM（PS3 重载会失败）。 */
            if (status != null)
            {
                status.Text = c.Supported ? "当前：" + c.FileName : "该核心暂不支持（未调试），请选择其它核心。";
            }
        }

        /// <summary>“刷新核心/BIOS”按钮：强制重扫核心 + 重新检查 BIOS 文件，并就地刷新界面。</summary>
        private void RefreshCoresAndBios()
        {
            if (_refreshButton != null) _refreshButton.Enabled = false;
            Cursor = Cursors.WaitCursor;
            UseWaitCursor = true;
            try
            {
                int cores = CoreRegistry.RescanAll();
                for (int i = 0; i < _tabs.TabPages.Count && i < _navButtons.Count; i++)
                {
                    string id = _tabs.TabPages[i].Tag as string;
                    if (string.IsNullOrEmpty(id) || id == PlatformRegistry.GeneralId) continue;
                    SettingsNavButton nb = _navButtons[i] as SettingsNavButton;
                    if (nb != null) nb.Line2 = CoreRegistry.CoreSummaryCached(id);
                }
                foreach (KeyValuePair<string, ComboBox> kv in _coreBoxes)
                {
                    Label status;
                    _coreStatus.TryGetValue(kv.Key, out status);
                    FillCoreBox(kv.Key, kv.Value, status, true);
                }
                foreach (TabPage page in _tabs.TabPages)
                {
                    string id = page.Tag as string;
                    string text = BiosStatusText(id);
                    if (string.IsNullOrEmpty(text)) continue;
                    foreach (Control c in page.Controls)
                    {
                        if (c.Name == "biosStatus") c.Text = text;
                    }
                }
                if (_refreshStatus != null)
                {
                    _refreshStatus.Text = "已刷新 " + DateTime.Now.ToString("HH:mm:ss") + "（核心 " + cores + " 个）";
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "刷新失败：\r\n\r\n" + ex.Message, "刷新核心/BIOS",
                    MessageBoxButtons.OK, MessageBoxIcon.Hand);
            }
            finally
            {
                UseWaitCursor = false;
                Cursor = Cursors.Default;
                if (_refreshButton != null) _refreshButton.Enabled = true;
            }
        }

        private void AddPsMemoryCard(TabPage page)
        {
            Label lbl = new Label();
            lbl.Text = "记忆卡文件";
            lbl.SetBounds(12, 330, 84, 22);
            page.Controls.Add(lbl);

            _psCardBox = new TextBox();
            _psCardBox.SetBounds(96, 328, 420, 24);
            _psCardBox.Text = _psMemoryCard;
            page.Controls.Add(_psCardBox);

            Button browse = new Button();
            browse.Text = "选择…";
            browse.SetBounds(524, 327, 70, 26);
            browse.Click += delegate { BrowsePsCard(); };
            page.Controls.Add(browse);
            Label lbl2 = new Label();
            lbl2.Text = "2 号口记忆卡";
            lbl2.SetBounds(12, 364, 96, 22);
            page.Controls.Add(lbl2);
            _psCard2Box = new TextBox();
            _psCard2Box.SetBounds(112, 362, 404, 24);
            if (string.IsNullOrEmpty(_psCard2))
                _psCard2 = Path.Combine(StorageLayout.PlatformSaveRoot(RetroPlatform.PS), "memorycard2.mcd");
            _psCard2Box.Text = _psCard2;
            page.Controls.Add(_psCard2Box);
            Button browse2 = new Button();
            browse2.Text = "选择…";
            browse2.SetBounds(524, 361, 70, 26);
            browse2.Click += delegate { BrowsePsCard2(); };
            page.Controls.Add(browse2);
            Button create = new Button();
            create.Text = "新建 128KB";
            create.SetBounds(12, 398, 110, 26);
            create.Click += delegate { NewPsCard(); };
            page.Controls.Add(create);

            Label psManagerHint = new Label();
            psManagerHint.Text = "插拔/导出/删除存档请用 工具 → 记忆卡管理器…";
            psManagerHint.SetBounds(214, 402, 400, 22);
            psManagerHint.ForeColor = Color.FromArgb(90, 96, 106);
            page.Controls.Add(psManagerHint);

            Button clear = new Button();
            clear.Text = "清空";
            clear.SetBounds(130, 398, 70, 26);
            clear.Click += delegate
            {
                if (MessageBox.Show(this, "清空记忆卡会删除里面的所有 PS 存档，继续？", "记忆卡",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                try
                {
                    MemoryCardManager.Clear(_psCardBox.Text.Trim());
                    UpdatePsCardStatus();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "记忆卡", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };
            page.Controls.Add(clear);

            _psCardStatus = new Label();
            _psCardStatus.SetBounds(12, 430, 650, 26);
            _psCardStatus.AutoEllipsis = true;
            _psCardStatus.ForeColor = Color.FromArgb(70, 76, 86);
            page.Controls.Add(_psCardStatus);

            if (string.IsNullOrEmpty(_psCardBox.Text))
            {
                _psCardBox.Text = MemoryCardManager.DefaultCardPath;
            }
            try { MemoryCardManager.Ensure(_psCardBox.Text.Trim()); } catch { }
            UpdatePsCardStatus();
            _psCardBox.TextChanged += delegate { UpdatePsCardStatus(); };
            _psCard2Box.TextChanged += delegate { UpdatePsCardStatus(); };
        }

        private void BrowsePsCard2()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择 2 号口 PS1 记忆卡";
                dlg.Filter = "PS1 记忆卡|*.mcd;*.mcr;*.sav|所有文件|*.*";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                long size;
                if (!MemoryCardManager.IsValidSize(dlg.FileName, out size))
                {
                    MessageBox.Show(this, "这个文件不是 128 KB 的 PS1 记忆卡。", "记忆卡",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                _psCard2Box.Text = dlg.FileName;
            }
        }
        private void UpdatePsCardStatus()
        {
            if (_psCardStatus == null) return;
            string path = _psCardBox == null ? "" : _psCardBox.Text.Trim();
            _psMemoryCard = path;
            long size;
            bool ok = MemoryCardManager.IsValidSize(path, out size);
            if (!File.Exists(path))
                _psCardStatus.Text = "文件不存在；点“新建 128KB”创建。";
            else if (!ok)
                _psCardStatus.Text = "大小 " + size + " B，不是 128KB PS1 记忆卡。";
            else
                _psCardStatus.Text = "128 KB 记忆卡：" + path;
        }

        private void BrowsePsCard()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "选择 PS1 记忆卡";
                dlg.Filter = "PS1 记忆卡|*.mcd;*.mcr;*.sav|所有文件|*.*";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                long size;
                if (!MemoryCardManager.IsValidSize(dlg.FileName, out size))
                {
                    MessageBox.Show(this, "这个文件不是 128 KB 的 PS1 记忆卡。", "记忆卡",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                _psCardBox.Text = dlg.FileName;
                UpdatePsCardStatus();
            }
        }

        private void NewPsCard()
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "新建 PS1 记忆卡";
                dlg.Filter = "PS1 记忆卡|*.mcd|所有文件|*.*";
                dlg.FileName = Path.GetFileName(_psCardBox.Text.Trim());
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    MemoryCardManager.Create(dlg.FileName, true);
                    _psCardBox.Text = dlg.FileName;
                    UpdatePsCardStatus();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "记忆卡", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void BuildPlannedTab(TabPage page, PlatformDef def)
        {
            Label lbl = new Label();
            lbl.Text = "【" + def.Label + "】\r\n\r\n" + def.Note;
            lbl.SetBounds(12, 20, 650, 240);
            page.Controls.Add(lbl);
        }

        /// <summary>锁定/解锁一页里的所有控件（TabPage 本身没有 Enabled）。</summary>
        private static void DisableContents(TabPage page, bool disabled)
        {
            for (int i = 0; i < page.Controls.Count; i++)
            {
                page.Controls[i].Enabled = !disabled;
            }
        }

        // ---------------------------------------------------------------- 选项卡事件

        private void TabsSelecting(object sender, TabControlCancelEventArgs e)
        {
            if (IsTabAllowed(e.TabPageIndex))
            {
                RestoreLockHint();
                return;
            }
            e.Cancel = true;
            ShowLockHint(e.TabPageIndex);
        }

        private void ShowLockHint(int index)
        {
            if (_lblLock == null || index < 0 || index >= _tabs.TabPages.Count) return;
            _lblLock.Text = "“" + _tabs.TabPages[index].Text + "”在运行 " +
                LockedPlatformName() + " 时不可修改；要改请先关闭当前 ROM。";
        }

        private void RestoreLockHint()
        {
            if (_lblLock == null) return;
            _lblLock.Text = _lockedTabId == null
                ? ""
                : "正在运行 " + LockedPlatformName() + "：只能修改本机种的选项卡（其它机种已锁定）。";
        }

        private string LockedPlatformName()
        {
            if (string.IsNullOrEmpty(_lockedTabId)) return "";
            PlatformDef def = PlatformRegistry.Find(_lockedTabId);
            return def == null ? _lockedTabId : def.Label;
        }

        /// <summary>system\ 下某个 BIOS 文件在不在（只用于界面上给个状态，不读内容）。</summary>
        private static string BiosStatus(string platformId, string fileName)
        {
            return File.Exists(CoreRegistry.BiosPath(platformId, fileName)) ? "有" : "无";
        }

        private static bool IsOneOf(string value, string[] list)
        {
            if (string.IsNullOrEmpty(value)) return false;
            for (int i = 0; i < list.Length; i++)
            {
                if (string.Equals(list[i], value, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        private void UpdateSgbBordersEnabled()
        {
            if (_sgbBordersBox == null || _gbModelBox == null) return;
            int i = _gbModelBox.SelectedIndex;
            _sgbBordersBox.Enabled = i >= 0 && GbDisplay.ModelValues[i] == "Super Game Boy";
        }

        private void BtnOkClick(object sender, EventArgs e)
        {
            if (_pad1Box != null && _pad2Box != null && _pad1Box.SelectedIndex == _pad2Box.SelectedIndex)
            {
                MessageBox.Show(this, "1P 和 2P 不能选择同一只手柄。", "手柄分配",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            ResultCoreSelections = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> kv in _coreSelections)
            {
                if (!string.IsNullOrEmpty(kv.Value)) ResultCoreSelections[kv.Key] = kv.Value;
            }
            foreach (KeyValuePair<string, ComboBox> kv in _coreBoxes)
            {
                CoreRegistry.CoreChoice c = kv.Value.SelectedItem as CoreRegistry.CoreChoice;
                if (c != null && c.Supported) ResultCoreSelections[kv.Key] = c.FileName;
            }
            if (_psCardBox != null) _psMemoryCard = _psCardBox.Text.Trim();
            _scaleMode = (ScaleMode)_scale.SelectedIndex;
            _inactiveMode = (InactiveMode)_inactive.SelectedIndex;
            _volume = _volumeBar.Value;
            _audioDevice = SelectedDeviceName();
            _speedMuteAudio = _speedAudio.SelectedIndex == 0;
            if (_gbModelBox != null && _gbModelBox.SelectedIndex >= 0)
            {
                _gbModel = GbDisplay.ModelValues[_gbModelBox.SelectedIndex];
            }
            if (_gbPaletteBox != null && _gbPaletteBox.SelectedIndex >= 0)
            {
                _gbPalette = GbDisplay.Palettes[_gbPaletteBox.SelectedIndex];
            }
            if (_sgbBordersBox != null)
            {
                _sgbBorders = _sgbBordersBox.Checked;
            }
            if (_bootAnimBox != null)
            {
                _bootAnimation = _bootAnimBox.Checked;
            }
            if (_ndsLayoutBox != null && _ndsLayoutBox.SelectedIndex >= 0)
            {
                _ndsLayout = NdsLayoutValues[_ndsLayoutBox.SelectedIndex];
            }
            if (_ndsGapBox != null)
            {
                _ndsScreenGap = (int)_ndsGapBox.Value;
            }
            if (_ndsTouchBox != null && _ndsTouchBox.SelectedIndex >= 0)
            {
                _ndsTouchMode = NdsTouchValues[_ndsTouchBox.SelectedIndex];
            }
            if (_ndsConsoleBox != null && _ndsConsoleBox.SelectedIndex >= 0)
            {
                _ndsConsoleMode = NdsConsoleValues[_ndsConsoleBox.SelectedIndex];
            }
            if (_ndsBootBox != null)
            {
                _ndsBootDirectly = _ndsBootBox.Checked;
            }
            if (_windowFreeBox != null)
            {
                _windowFree = _windowFreeBox.Checked;
            }
            if (_fullscreenBox != null) _fullscreenWanted = _fullscreenBox.Checked;
            if (_ndsChromelessBox != null) _ndsBottomChromeless = _ndsChromelessBox.Checked;
            if (_ndsFullscreenBox != null) _ndsBottomFullscreen = _ndsFullscreenBox.Checked;
            if (_tdsDualBox != null) _threeDsDual = _tdsDualBox.Checked;
            if (_tdsChromelessBox != null) _ndsBottomChromeless = _tdsChromelessBox.Checked;
            if (_tdsFullscreenBox != null) _ndsBottomFullscreen = _tdsFullscreenBox.Checked;
            if (_tdsTopmostBox != null) _ndsBottomTopmost = _tdsTopmostBox.Checked;
            if (_tdsMotionBox != null) _motion3d = _tdsMotionBox.Checked;
            if (_motionSpeedBar != null) _motionSpeed = _motionSpeedBar.Value / 10f;
            if (_motionReturnBar != null) _motionReturn = _motionReturnBar.Value / 10f;
            if (_tdsMicBox != null)
            {
                _micSource = _tdsMicBox.SelectedIndex == 1 ? "static"
                    : (_tdsMicBox.SelectedIndex == 2 ? "noise"
                    : (_tdsMicBox.SelectedIndex == 3 ? "dualsense" : "none"));
            }
            if (_tdsCamBox != null) _camImage = _tdsCamBox.Text;
            if (_tds3dMode != null)
            {
                switch (_tds3dMode.SelectedIndex)
                {
                    case 1: _threedMode = "anaglyph"; break;
                    case 2: _threedMode = "side_by_side"; break;
                    case 3: _threedMode = "interlaced"; break;
                    case 4: _threedMode = "reverse-interlaced"; break;
                    default: _threedMode = "off"; break;
                }
            }
            if (_tds3dFactor != null) _threedFactor = _tds3dFactor.SelectedIndex == 1 ? 60 : 100;
            if (_backgroundBox != null) _backgroundImage = _backgroundBox.Text.Trim();
            DialogResult = DialogResult.OK;
            Close();
        }

        // ---------------------------------------------------------------- 音频

        private void RefreshDevices()
        {
            string keep = SelectedDeviceName();
            if (string.IsNullOrEmpty(keep)) keep = _audioDevice;

            _deviceList = AudioPlayer.GetDevices();

            _device.BeginUpdate();
            _device.Items.Clear();
            _device.Items.Add(Localization.T("系统默认设备"));
            for (int i = 0; i < _deviceList.Length; i++)
            {
                _device.Items.Add(_deviceList[i].Name);
            }
            _device.EndUpdate();

            int index = 0;
            for (int i = 0; i < _deviceList.Length; i++)
            {
                if (string.Equals(_deviceList[i].Name, keep, StringComparison.OrdinalIgnoreCase))
                {
                    index = i + 1;
                    break;
                }
            }
            _device.SelectedIndex = index;
        }

        private string SelectedDeviceName()
        {
            int i = _device.SelectedIndex;
            if (i <= 0 || _deviceList == null || i - 1 >= _deviceList.Length) return "";
            return _deviceList[i - 1].Name;
        }

        private void PreviewVolume(TrackBar bar)
        {
            int percent = bar.Value;
            if (percent <= 0) return;

            int deviceId = AudioPlayer.FindDeviceId(SelectedDeviceName());
            float volume = percent / 100f;

            Thread t = new Thread(delegate()
            {
                AudioPlayer.PlayChime(deviceId, volume);
            });
            t.IsBackground = true;
            t.Start();
        }

        private void BtnTestClick(object sender, EventArgs e)
        {
            int deviceId = AudioPlayer.FindDeviceId(SelectedDeviceName());
            float volume = _volumeBar.Value / 100f;

            _btnTest.Enabled = false;
            Thread t = new Thread(delegate()
            {
                bool ok = AudioPlayer.PlayChime(deviceId, volume);
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _btnTest.Enabled = true;
                        if (!ok)
                        {
                            MessageBox.Show(this, "这个音频设备打不开，请换一个再试。", "试听",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    });
                }
                catch
                {
                }
            });
            t.IsBackground = true;
            t.Start();
        }
    }
}
