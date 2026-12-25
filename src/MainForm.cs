using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace RetroTool
{
internal sealed class MainForm : Form
{
	private sealed class RewindSnapshot
	{
		public long Frame;

		public byte[] Data;

		public bool Fast;

		public int Length;

		public bool FastDelta;
	}

	private sealed class RawRewindSnapshot
	{
		public long Frame;
		public byte[] Data;
		public bool Fast;
		public int Length;
	}

	private sealed class PeerWindow
	{
		public IntPtr Handle;

		public DateTime Started;

		public int Pid;
	}

	private const int NdsSplitGap = 24;

	private const int NdsDragScreenNone = 0;

	private const int NdsDragScreenTop = 1;

	private const int NdsDragScreenBottom = 2;

	private const string SAVE_EXT = ".sav";

	private const int SnapshotInterval = 12;

	private const int SnapshotWindow = 300;

	private const int InputHistorySize = 7800;

	private const int WM_NCHITTEST = 132;

	private const int HTCLIENT = 1;

	private const int HTCAPTION = 2;

	private const int HTLEFT = 10;

	private const int HTRIGHT = 11;

	private const int HTTOP = 12;

	private const int HTTOPLEFT = 13;

	private const int HTTOPRIGHT = 14;

	private const int HTBOTTOM = 15;

	private const int HTBOTTOMLEFT = 16;

	private const int HTBOTTOMRIGHT = 17;

	private const int WM_APP_REPAINT = 32769;

	private RetroPlatform _platform = RetroPlatform.None;

	private bool _bootAnimation = true;

	private string _gbModelChoice = "Auto";

	private string _gbPalette = "Grayscale";

	private bool _sgbBorders = true;

	private string _ndsLayout = "Top/Bottom";

	private int _ndsScreenGap;

	private string _ndsTouchMode = "Touch";

	private string _ndsConsoleMode = "DS";

	private bool _ndsBootDirectly = true;

	private bool _ndsSplitView = true;
	private string _ndsViewPreference = "Split";
	private bool _ndsPortrait;
	private bool _ndsPortraitCw = true;
	private bool _threeDsPortrait;
	private bool _threeDsPortraitCw = true;
	private bool _threeDsDualPreference;

	private string _ndsGbaPath = "";

	private bool _ndsGbaAsk = true;

	private string _ndsAudioInterp = "Cubic";

	private bool _windowFree;

	private string _backgroundImage = "";

	private Bitmap _backgroundBitmap;

	private string _backgroundLoadedFrom;

	private bool _ndsDualScreen;

	/* WiiU 屏幕呈现：Tv / Pad / Both（单窗口电视+PAD）/ Dual（双窗口）。
	   Both 与 Dual 都让核心输出 “Both (Full)” 合帧，前端再决定怎么摆。 */
	private string _wiiuView = "Both";
	private Rectangle _wiiuBottomBounds = Rectangle.Empty;

	private NdsBottomForm _bottomForm;

	private Rectangle _ndsBottomBounds = Rectangle.Empty;

	private bool _bottomTopmost;

	private bool _ndsBottomChromeless;

	private bool _ndsBottomFullscreen;

	private string _3dMode = "off";

	private int _3dFactor = 100;

	private bool _motion3d = true;
	private float _motionSpeed = 2.8f;
	private float _motionReturn = 6.0f;

	private string _micSource = "none";

	private string _camImage = "";

	// PSP（PPSSPP）：渲染分辨率 / CPU 核心 / 自动跳帧；载入 ROM 时下发
	private string _pspResolution = "480x272";
	private string _pspCpuCore = "JIT";
	private bool _pspAutoFrameSkip;
	private bool _pspFastMemory = true;
	private bool _pspFrameDup = true;

	// SS（世嘉土星 / Beetle Saturn）：区域与卡带；载入 ROM 时下发核心选项
	private string _ssRegion = "auto";
	private string _ssCart = "auto";

	/// <summary>PS1 光盘区域（ntsc-j/ntsc-u/pal）：Beetle PSX 按它选 BIOS，不然日版盘配美版 BIOS 会进 CD PLAYER。</summary>
	private string _psRegionHint = "";

	/// <summary>本次载入用了 PS1 2048→2352 适配缓存（决定是否强制用 PCSX：Beetle PSX 不认合成 2352）。</summary>
	private bool _psAdapterUsed;

	private ToolStripMenuItem _mi3dOff;

	private ToolStripMenuItem _mi3dAnaglyph;

	private ToolStripMenuItem _mi3dSbs;

	private ToolStripMenuItem _mi3dInterlaced;

	private ToolStripMenuItem _mi3dReverse;

	private ToolStripMenuItem _mi3dStrong;

	private ToolStripMenuItem _mi3dWeak;

	private ToolStripMenuItem _mi3dMenu;

	private bool _bottomAutoAligned = true;

	private bool _bottomMovingProgrammatic;
	private System.Windows.Forms.Timer _bottomAutoMoveTimer;

	private ToolStripMenuItem _miBottomChromeless;

	private ToolStripMenuItem _miBottomFullscreen;

	private bool _ndsFreeLayout;

	private RectangleF _ndsTopNorm = RectangleF.Empty;

	private RectangleF _ndsBottomNorm = RectangleF.Empty;

	private int _ndsDragScreen = 0;

	private bool _ndsDragResize;

	private bool _ndsDragMoved;

	private Point _ndsDragStartPixel;

	private RectangleF _ndsDragStartRect;

	private bool _touchPending;

	private Rectangle _ndsDragArea;

	private int _ndsDragTop;

	private string _coresDir;

	private string _cliCorePath;

	private string _activeCorePath;

	private string _psMemoryCardPath = MemoryCardManager.DefaultCardPath;
	private string _psCard2Path;
	private string _ps2Card1;
	private string _ps2Card2;
	private bool _rewindEnabled = true;
	private int _scanlines;
	private bool _simpleSettings;
	private string _theme = "light";
	private string _language = "zh-CN";
	private int _rewindSeconds = 10;
	private readonly Dictionary<string, bool> _rewindOn = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
	private readonly Dictionary<string, int> _rewindSec = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
	private string _psPcsxSavePath;

	private string _activeSaveDir;

	private bool _touchDown;
	private bool _psvRearTouch;
	private int _fpsCap;
	private bool _forceNative = Environment.GetEnvironmentVariable("RETROTOOL_FORCE_NATIVE") == "1";
	private bool _forceNativeDone;
	/* Wii 红外指针按下状态（鼠标左键）。 */
	private bool _wiiPointerDown;

	private LibretroCore _core;
	/* N64/GC/Wii：核心在渲染线程 Dispose 过，关窗时不要在同线程再 Dispose。 */
	private volatile bool _coreDisposedOnEmuThread;
	/* 换游戏时让渲染线程在退出前自己 SaveSram + UnloadGame：
	   3DS/PSP 等硬件渲染核心的 GL 上下文建在渲染线程上，retro_unload_game 里会调 GL；
	   在 UI 线程（没有 current 上下文）调用会在 nvoglv64.dll 里 0xC0000005（实测 3DS/PSP→任意机种必崩）。 */
	private volatile bool _unloadCoreOnThreadExit;

	private readonly object _emuLock = new object();

	/* 硬件渲染核心（3DS/PSP）的 serialize 会碰 GL；GL 上下文只在渲染线程 current，
	   在 UI 线程直接 serialize 会 0xC0000005（实测 PPSSPP）。所以状态操作必须投递到
	   渲染线程，在 _emuLock 内、retro_run 的间隙执行。 */
	private readonly object _emuReqLock = new object();
	private Action _emuReq;
	private Exception _emuReqError;
	private readonly ManualResetEventSlim _emuReqDone = new ManualResetEventSlim(false);

	private Thread _thread;
	/* 渲染线程优先执行的“建核心 + 载 ROM”（N64/GC/Wii 要求 init/run 同线程）。 */
	private Func<bool> _bootAction;
	private ManualResetEvent _bootDone;
	private ManualResetEvent _bootGo;
	private volatile bool _bootOk;

	private volatile bool _running;

	private volatile bool _paused;

	private volatile bool _fastForward;

	private volatile float _speed = 1f;

	private volatile bool _frameMode;

	private volatile bool _speedMuteAudio = true;

	private long _frameIndex;

	private readonly bool[] _liveButtons = new bool[16];
	private readonly bool[] _liveButtons2 = new bool[16];
	/* NGC 的 3P/4P（XInput 2/3 号手柄）：只做手柄直连，键盘不参与。 */
	private readonly bool[] _liveButtons3 = new bool[16];
	private readonly bool[] _liveButtons4 = new bool[16];
	private readonly bool[] _padButtons = new bool[16];
	private readonly bool[] _padButtons2 = new bool[16]; 
	private readonly bool[] _padButtons3 = new bool[16]; 
	private readonly bool[] _padButtons4 = new bool[16]; 
	/* 2026-12-15：核心 RETRO_DEVICE_KEYBOARD 的按键层（N-Gage 数字键 1/2/3/4/6/8/9）。
	   live = 物理键盘，pad = 手柄映射；合起来再喂给核心。 */
	private readonly bool[] _liveCoreKeys = new bool[512];
	private readonly bool[] _padCoreKeys = new bool[512];
	/* 街机：1~8 号面板键在“这个游戏”里对应的 RetroPad 按钮位（-1 = 本游戏不用这个槽位）。
	   载入成功后由 BuildArcadePanelMap() 按核心报告的 SET_INPUT_DESCRIPTORS 填。 */
	private readonly int[][] _arcadePanelIds = new int[4][];
	private GamepadMapping _padMap;
	private GamepadMapping _padMap2;
	private readonly Dictionary<string, GamepadMapping> _padMaps = new Dictionary<string, GamepadMapping>(StringComparer.Ordinal);
	private readonly Dictionary<string, GamepadMapping> _padMaps2 = new Dictionary<string, GamepadMapping>(StringComparer.Ordinal);
	private bool _kbStickUp, _kbStickDown, _kbStickLeft, _kbStickRight;
	private bool _kbStick2Up, _kbStick2Down, _kbStick2Left, _kbStick2Right;
	private bool _kbP2StickUp, _kbP2StickDown, _kbP2StickLeft, _kbP2StickRight;
	private bool _kbP2Stick2Up, _kbP2Stick2Down, _kbP2Stick2Left, _kbP2Stick2Right;
	private bool _motPitchUp, _motPitchDown, _motYawLeft, _motYawRight, _motRollLeft, _motRollRight;
	private bool _motionLocked;
	private bool _motLockHeld;
	private float _motPitchCur, _motYawCur, _motRollCur;
	private int _kbAnalogX, _kbAnalogY;
	private int _kbAnalogRX, _kbAnalogRY;
	private int _kbP2AnalogX, _kbP2AnalogY;
	private int _kbP2AnalogRX, _kbP2AnalogRY;

	private readonly List<int> _frameCombo = new List<int>();

	private ushort _lastFrameInput;

	private bool _pacingReset;

	private readonly List<RewindSnapshot> _snapshots = new List<RewindSnapshot>();
	private readonly ConcurrentQueue<RawRewindSnapshot> _rawRewind = new ConcurrentQueue<RawRewindSnapshot>();
	private Thread _rewindWorker;
	/* DC（Flycast）状态 36 MB：固定两块缓冲区给“序列化 → 后台压缩”轮换，
	   避免每秒 new 36 MB 触发 LOH GC（实测每几秒一次 100~150 ms 全线程停顿）。 */
	private readonly byte[][] _dcRewindBuffers = new byte[2][];
	/* 3DS 快速倒带快照缓冲区池：原生函数直接写入托管缓冲（约 23 MB/张），
	   后台压缩完归还复用，避免每秒 new 23 MB 造成 LOH GC 停顿。 */
	private readonly object _fastRewindPoolLock = new object();
	private readonly List<byte[]> _fastRewindFree = new List<byte[]>();
	private const int FastRewindBufferBytes = 28 * 1024 * 1024;
	private int _fastRewindMinBytes = FastRewindBufferBytes;

	private readonly object _rewindLock = new object();

	private ushort[] _inputHistory = new ushort[7800];

	private bool _rewindHeld;

	private bool _rewinding;

	private bool _pausedBeforeRewind;
	private bool _windowActive;
	private long _lastPadPoll;
	private int _pad1Index;
	private int _pad2Index = 1;
	private bool _rumbleEnabled = true;
	/* 蓝牙 DualSense：把游戏音频塞进 HID 0x36 报告送到手柄扬声器（有线走系统声卡，不启用） */
	private bool _padSpeakerEnabled = Environment.GetEnvironmentVariable("RETROTOOL_PAD_SPEAKER") == "1";
	private ToolStripMenuItem _miPadSpeaker;
	/* 手柄电量：HID 只读线程 + 角标显示 + 低电量提醒（DualSense；其他手柄读不到就自动不显示） */
	private bool _showPadBattery = true;
	private ToolStripMenuItem _miPadBattery;
	private System.Windows.Forms.Timer _padBatteryTimer;
	private bool _padBatteryWarned;
	/* PSV 倒带可行性标定：核心分帧扫描内存，产出 notes\rewind-calib\<游戏>.txt；
	   这里负责按游戏落盘路径、读取判定、告知用户。 */
	/* PSV 倒带标定：2026-12-04 起随即时存档一起暂停；默认关闭，入口不再显示。 */
	private bool _rewindCalibEnabled = false;
	/* PSV 即时存档：2026-12-04 起暂停开发，入口已关闭（不再暴露实验开关）。
	   字段保留只为读旧 settings.txt 时忽略旧值；永远为 false。 */
	private bool _psvStateExperiment;
	/* 解包/安装数据目录统一由 PlatformData 管（settings.txt 的 psvdata/ps3data/3dsdata/wiiudata/ps1data）。 */
	private string _rewindCalibFile;
	private string _rewindCalibLast;
	private DateTime _rewindCalibLoadAt = DateTime.MinValue;
	private bool _rewindCalibNotified;
	/* PSV 即时存档手动验收：存/读那一刻的画面留底，用于客观判断"画面是否回到存档点" */
	private string _stateTestSaveImage;


	private void ChoosePsvDataDir()
	{
		if (HasGame && _platform == RetroPlatform.PSV)
		{
			MessageBox.Show(this, "PSV 游戏正在运行，先关闭游戏再改数据目录。", "PSV 游戏数据目录",
				MessageBoxButtons.OK, MessageBoxIcon.Information);
			return;
		}
		using (FolderBrowserDialog dlg = new FolderBrowserDialog())
		{
			dlg.Description = "选择 PSV 游戏数据目录：解包的 VPK、安装数据和存档会放这里；建议选大容量磁盘。";
			dlg.SelectedPath = PlatformData.Root(PlatformData.PsvId);
			dlg.ShowNewFolderButton = true;
			if (dlg.ShowDialog(this) != DialogResult.OK) return;
			string old = PlatformData.Configured(PlatformData.PsvId);
			PlatformData.Set(PlatformData.PsvId, dlg.SelectedPath);
			string msg;
			Cursor previous = Cursor;
			Cursor = Cursors.WaitCursor;
			bool ok;
			try
			{
				ok = PlatformData.Apply(PlatformData.PsvId, out msg);
			}
			finally
			{
				Cursor = previous;
			}
			if (!ok)
			{
				PlatformData.Set(PlatformData.PsvId, old);
				MessageBox.Show(this, msg, "PSV 游戏数据目录", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				return;
			}
			SaveSettings(SettingsPath);
			MessageBox.Show(this, msg + "\r\n\r\n下次载入 PSV 生效。", "PSV 游戏数据目录",
				MessageBoxButtons.OK, MessageBoxIcon.Information);
		}
	}

	private void SetShowPadBattery(bool on)
	{
		_showPadBattery = on;
		if (_miPadBattery != null) _miPadBattery.Checked = on;
		if (on) DualSenseBattery.Instance.Start(); else DualSenseBattery.Instance.Stop();
		_padBatteryWarned = false;
		SaveSettings(SettingsPath);
		Invalidate();
		ShowTitleInfo(on ? "手柄电量显示：开" : "手柄电量显示：关");
	}

	/* 读取核心写的倒带标定结果：rewind=enable/disable、est10s_mb=… */
	private void CheckRewindCalib()
	{
		/* 用"真正在跑的核心实例"下发选项——载入钩子里的局部变量不一定就是 _core */
		if (_rewindCalibEnabled && _core != null && _core.HasGame && !string.IsNullOrEmpty(_rewindCalibFile))
		{
			try
			{
				_core.SetCoreOption("retrotoollive_rewind_calib", "1");
				_core.SetCoreOption("retrotoollive_calib_out", _rewindCalibFile);
				/* 暂停期间这两个选项一律不打开，核心的序列化/标定路径不参与运行。 */
				_core.SetCoreOption("retrotoollive_state_experiment", null);
				_core.SetCoreOption("retrotoollive_kstate", null);
			}
			catch { }
		}
		if (!_rewindCalibEnabled || string.IsNullOrEmpty(_rewindCalibFile)) return;
		try
		{
			if (!File.Exists(_rewindCalibFile)) return;
			/* 只认本次载入之后写入的文件，避免读到上一次运行留下的旧结果 */
			if (_rewindCalibLoadAt != DateTime.MinValue && File.GetLastWriteTimeUtc(_rewindCalibFile) < _rewindCalibLoadAt.AddSeconds(-2)) return;
			string text = File.ReadAllText(_rewindCalibFile);
			if (text == _rewindCalibLast) return;
			_rewindCalibLast = text;
			string verdict = "?";
			double est = -1;
			int samples = 0;
			foreach (string line in text.Split('\n'))
			{
				string s = line.Trim();
				if (s.StartsWith("rewind=", StringComparison.Ordinal)) verdict = s.Substring(7).Trim();
				else if (s.StartsWith("samples=", StringComparison.Ordinal))
				{
					int sv;
					if (int.TryParse(s.Substring(8), out sv)) samples = sv;
				}
				else if (s.StartsWith("est10s_mb=", StringComparison.Ordinal))
				{
					double v;
					if (double.TryParse(s.Substring(10), System.Globalization.NumberStyles.Float,
						System.Globalization.CultureInfo.InvariantCulture, out v)) est = v;
				}
			}
			string msg = string.Equals(verdict, "enable", StringComparison.OrdinalIgnoreCase)
				? "倒带标定：可用（10 秒窗口约 " + Math.Round(est) + " MB）"
				: "倒带标定：已禁用（预估 " + Math.Round(est) + " MB，超过上限）";
			/* 每个游戏只弹一次提示，后续样本只记日志（否则会反复打扰） */
			if (!_rewindCalibNotified && samples >= 2) { _rewindCalibNotified = true; ShowTitleInfo(msg); }
			try
			{
				File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "rewind-calib.log"),
					DateTime.Now.ToString("HH:mm:ss.fff") + " " + msg + " 文件=" + _rewindCalibFile + Environment.NewLine);
			}
			catch { }
		}
		catch { }
	}
	/* 低电量提醒：放电且 ≤20% 时提示一次，充电或回到 25% 以上后重新武装 */
	private void CheckPadBatteryLow()
	{
		if (!_showPadBattery) return;
		DualSenseBattery bat = DualSenseBattery.Instance;
		if (!bat.HasValue) return;
		int threshold = 20;
		string env = Environment.GetEnvironmentVariable("RETROTOOL_PAD_BATTERY_LOW");
		int parsedThreshold;
		if (!string.IsNullOrEmpty(env) && int.TryParse(env, out parsedThreshold))
			threshold = Math.Max(1, Math.Min(100, parsedThreshold));
		/* 重新武装条件跟着阈值走（充电中，或电量已明显高于阈值） */
		if (bat.ChargeState == 1 || bat.ChargeState == 2 || bat.Percent > threshold + 5) { _padBatteryWarned = false; return; }
		if (bat.IsLowBattery(threshold) && !_padBatteryWarned)
		{
			_padBatteryWarned = true;
			ShowTitleInfo("手柄电量低：" + bat.Percent + "%，请充电");
			try
			{
				/* 留痕，便于验证/排查（每个放电周期只提醒一次） */
				File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "pad-battery.log"),
					DateTime.Now.ToString("HH:mm:ss.fff") + " LOW 电量=" + bat.Percent + " 阈值=" + threshold + Environment.NewLine);
			}
			catch { }
		}
	}

	/* 画面右上角的电量角标（走 PaintBuffer 同一个绘制路径，避免闪烁/抢图层） */
	private void DrawPadBatteryBadge(Graphics g, Rectangle area, int top)
	{
		DualSenseBattery bat = DualSenseBattery.Instance;
		if (!bat.HasValue) return;
		if (_overlayFont == null) _overlayFont = new Font("Microsoft YaHei", 12f);
		string text = "手柄 " + bat.Percent + "%"
			+ (bat.ChargeState == 1 ? " 充电中" : bat.ChargeState == 2 ? " 已充满" : "");
		Size size = TextRenderer.MeasureText(g, text, _overlayFont);
		int w = size.Width + 16, h = size.Height + 8;
		Rectangle box = new Rectangle(area.Right - w - 12, area.Y + top + 10, w, h);
		if (box.Y < area.Y + 2) box.Y = area.Y + 2;
		Color back = (bat.ChargeState == 1 || bat.ChargeState == 2) ? Color.FromArgb(165, 20, 70, 130)
			: bat.Percent <= 20 ? Color.FromArgb(175, 150, 25, 25)
			: bat.Percent <= 50 ? Color.FromArgb(160, 120, 90, 10)
			: Color.FromArgb(150, 0, 0, 0);
		using (SolidBrush b = new SolidBrush(back)) g.FillRectangle(b, box);
		TextRenderer.DrawText(g, text, _overlayFont,
			new Rectangle(box.X + 8, box.Y + 4, size.Width, size.Height),
			Color.FromArgb(240, 240, 250, 255));
	}

	private void SetPadSpeaker(bool on)
	{
		_padSpeakerEnabled = on;
		if (_miPadSpeaker != null) _miPadSpeaker.Checked = on;
		if (on)
		{
			bool ok = DualSenseAudio.Instance.Enable();
			double rate = _core != null ? _core.AvInfo.timing.sample_rate : 0;
			try
			{
				string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
				Directory.CreateDirectory(dir);
				File.AppendAllText(Path.Combine(dir, "pad-speaker.log"),
					DateTime.Now.ToString("HH:mm:ss.fff") + " enable ok=" + ok + " rate=" + rate.ToString("0")
					+ (Math.Abs(rate - 48000) > 1.0 && rate > 0 ? " ⚠ 非48kHz，音调/速度会不对" : "")
					+ " " + DualSenseAudio.Instance.Status + Environment.NewLine);
			}
			catch { }
			ShowTitleInfo(ok ? "音频已输出到手柄扬声器" : "手柄扬声器不可用：" + DualSenseAudio.Instance.Status);
		}
		else DualSenseAudio.Instance.Disable();
		SaveSettings(SettingsPath);
	}
	private readonly ushort[] _rumbleStrong = new ushort[2];
	private readonly ushort[] _rumbleWeak = new ushort[2];

	private uint _linkFrame;

	private long _lastRewindTick;
	private long _rewindPressAt;
	private long _rewindStartFrame;
	private double _rewindAccum;
	private byte[] _rewindOriginalState;
	private bool _rewindOriginalFast;
	private bool _rewindPause;
	private float _rewindSpeedBefore;
	private bool _rewindFastForwardBefore;

	private long _perfAt;

	private int _perfFrames;

	private long _perfSyncMs;

	private long _perfSyncMax;

	private int _slot;

	private System.Windows.Forms.Timer _timer;

	private System.Windows.Forms.Timer _playerWatch;

	private volatile bool _waitingForLink;

	private Thread _linkWaitThread;

	private string _romPath;
	/// <summary>Vulkan 设备丢失的自动恢复只做一次，避免反复重开。</summary>
	private bool _videoLostHandled;

	private string _gameName;

	private string _saveRoot;

	private string _sramPath;

	private string _rtcPath;

	private string _configDir;

	private string _lastRomDir;

	private KeyBindingConfig _keys;              // 当前机种的游戏键
	private KeyBindingConfig _keys2;             // 当前机种的 2P 键盘
	private KeyBindingConfig _systemKeys;        // 系统功能快捷键（各机种共用）
	private readonly Dictionary<string, KeyBindingConfig> _platformKeys = new Dictionary<string, KeyBindingConfig>(StringComparer.Ordinal);
	private readonly Dictionary<string, KeyBindingConfig> _platformKeys2 = new Dictionary<string, KeyBindingConfig>(StringComparer.Ordinal);

	private ScaleMode _scaleMode;

	private InactiveMode _inactiveMode;

	private int _volume = 100;

	private string _audioDevice = "";

	private bool _inactiveVolumeDropped;

	private bool _autoPaused;

	private MemorySearchForm _memoryForm;

	private StateSlotFile _stateFile;

	private MenuStrip _menu;

	private ToolStripMenuItem _miPause;
	private ToolStripMenuItem _miFdsDisk;

	private ToolStripMenuItem _miSpeedMenu;

	private ToolStripMenuItem _miSave;

	private ToolStripMenuItem _miLoad;

	private ToolStripMenuItem _miStateManager;

	private ToolStripMenuItem _miFullscreen;

	private ToolStripMenuItem _miInteger;

	private ToolStripMenuItem _miFit;

	private ToolStripMenuItem _miStretch;

	private ToolStripMenuItem _miMemory;
	private ToolStripMenuItem _miDebugMode;
	private ToolStripMenuItem _miFpsOsd;

	private ToolStripMenuItem _miRecent;

	private ToolStripMenuItem _miReload;

	private ToolStripMenuItem _miFrameStep;

	private readonly List<string> _recent = new List<string>();

	private ToolStripMenuItem _miSystemSettings;

	private ToolStripMenuItem _miKeySettings;

	private ToolStripMenuItem _miBoot;

	private ToolStripMenuItem _miVolumeUp;

	private ToolStripMenuItem _miVolumeDown;

	private List<ToolStripMenuItem> _miSpeedItems;

	private SlotListControl _saveList;

	private SlotListControl _loadList;

	private ToolStripDropDown _saveDrop;

	private ToolStripDropDown _loadDrop;

	private bool _fullscreen;

	private bool _failed;

	private bool _smoke;

	private bool _skipSlot2Prompt;

	private Font _overlayFont;

	private Font _osdFont;

	private Font _noRomFont;

	private string _titleInfo = "";
	/* Wii U/PS3/PSV 缺固件时标题栏常驻的小标记（核心自己的消息会把 _titleInfo 顶掉）。 */
	private string _firmwareWarnSuffix = "";
	private string _wiiuKeyEntered;

	private System.Windows.Forms.Timer _titleTimer;

	private double _qMin = double.MaxValue;

	private double _qMax;

	private int _audioRecoverTicks;

	private LinkMode _linkMode = LinkMode.Off;

	private string _linkAddress = "127.0.0.1";

	private int _linkPort = 12345;

	// NDS 本机双实例联机（melonDS DS 的 netpacket 走 UDP 回环）
	private int _ndsLinkRole;
	/* NDS 真 WFC/互联网模式：只走普通独立启动的 Wi-Fi AP→libslirp 路径；
	   每 profile 独立用户名/MAC、系统目录(WFC ID)与卡带存档，绝不与 netpacket 本地联机混用。 */
	private string _wfcProfile;
	private string _wfcDns;
	private System.Windows.Forms.Timer _wfcAutoTimer;
	private System.Diagnostics.Stopwatch _wfcAutoClock;
	private bool _wfcAutoDown;
	private bool _wfcAutoA;
	private bool _wfcAutoLeft;
	private bool _wfcAutoStart;
	private string _ndsLinkPeer;
	internal static bool NdsLinkLogEnabled;
	private int _ndsLinkPort = 47600;
	private uint _ndsLinkToken;
	private NdsLinkTransport _ndsLinkTransport;
	private NdsFrameSync _ndsFrameSync;
	private int _ndsSyncMisses;
	private long _ndsLinkLastAutoSave;
	/* 2026-12-20 晚：2P 关窗后 1P 会一直停在核心的 MP 等包循环里（每帧几十次 12ms 超时 → 看起来“非常卡”）。
	 * 记下联机期间见过对端主窗口；窗口消失后由 _playerWatch 调用 StopNdsLink + ReloadRom 回单机。 */
	private bool _ndsLinkPeerWindowSeen;
	private bool _ndsLinkPeerWindowHandled;
	private DateTime _ndsPerfAt = DateTime.MinValue;
	private long _ndsPerfFrames;
	private long _ndsPerfPaints;
	private long _ndsPerfSlow;
	private long _ndsPerfLongPaints;
	private long _ndsPerfUnderrun;
	private long _ndsPerfClicks;
	private long _ndsPerfDropped;
	/* 3DS 本地双开联机：走自编译 Azahar 核心内的本地 Room/RoomMember（UDS 无线）。 */
	private int _threeDsLinkRole;
	private int _threeDsLinkPort = 48700;
	private uint _threeDsLinkToken;
	private bool _threeDsLinkPeerWindowSeen;
	private bool _threeDsLinkPeerWindowHandled;
	private EventWaitHandle _localLinkStopEvent;
	private DateTime _threeDsPerfAt = DateTime.MinValue;
	private long _threeDsPerfFrames;
	private long _threeDsPerfSlow;
	private ulong _threeDsPerfTx;
	private ulong _threeDsPerfRx;

	/* 通用逐秒性能日志（RETROTOOL_PERF_LOG=1）：不依赖联机，用来定位“手动玩卡顿”。
	   写 notes\perf.log：fps/paint/maxFrame/longPaints/音频欠载/倒带快照数/窗口尺寸。 */
	private readonly bool _plogOn = Environment.GetEnvironmentVariable("RETROTOOL_PERF_LOG") == "1";
	private DateTime _plogAt = DateTime.MinValue;
	private long _plogFrames;
	private long _plogPaints;
	private long _plogSlow;
	private long _plogLongPaints;
	private long _plogUnderrun;
	private long _plogClicks;
	private long _plogDropped;
	private ToolStripMenuItem _miNdsLink;
	private ToolStripMenuItem _miThreeDsLink;
	private ToolStripMenuItem _miNdsPortrait;
	private ToolStripMenuItem[] _miNdsPortraitItems;

	private ToolStripMenuItem _miLink;

	private string _linkMessage = "";

	private DateTime _linkMessageUntil = DateTime.MinValue;

	private static readonly int WM_RETROTOOL_TILE = RegisterWindowMessage("RetroTool.TileScreen.v2");

	private readonly int _frameBorder = Dpi.S(4);
	private Size? _contentSizeOverride;

	private int _playerSlot;
	private bool _tiledByPeer;

	private string _playerCustomName = "";

	private ToolStripButton _miPlayerInfo;

	private readonly bool _legacyPacing = string.Equals(Environment.GetEnvironmentVariable("RETROTOOL_PACING"), "audio", StringComparison.OrdinalIgnoreCase);

	private readonly bool _legacyRepaint = string.Equals(Environment.GetEnvironmentVariable("RETROTOOL_REPAINT"), "timer", StringComparison.OrdinalIgnoreCase);

	private int _repaintPending;

	internal long PaintCount;

	/* 绘制用的帧拷贝：每帧只在核心锁内 memcpy 一次（330×240×4 ≈ 0.3ms），
	   缩放/StretchDIBits 在锁外做；否则大窗口 GDI+ 双线性 100ms/帧会把核心一起堵死。 */
	private byte[] _framePixels;
	private Bitmap _frameSnap;
	private int _frameSnapW;
	private int _frameSnapH;

	internal long PaintTicks;

	internal double MaxLockWaitMs;

	internal double MaxPaceMs;

	internal long GuardHits;

	internal double MaxPaintGapMs;

	internal long LongPaintGaps;

	private long _lastPaintAt;

	private string SettingsPath => Path.Combine(_configDir, "settings.txt");

	private bool HasGame => _core != null && _core.HasGame && _romPath != null;

	private int SlotCapacity => (_stateFile == null) ? 5 : _stateFile.Capacity;

	private string PlayerDisplayName
	{
		get
		{
			if (_playerSlot < 1)
			{
				return "";
			}
			if (!string.IsNullOrEmpty(_playerCustomName))
			{
				return _playerCustomName;
			}
			return "玩家" + _playerSlot;
		}
	}

	private bool PortraitActive => (_platform == RetroPlatform.NDS && _ndsPortrait) ||
		(_platform == RetroPlatform.ThreeDS && _threeDsPortrait);

	private bool PortraitClockwise => _platform == RetroPlatform.ThreeDS ? _threeDsPortraitCw : _ndsPortraitCw;
	private bool BottomPortrait => _platform == RetroPlatform.ThreeDS ? _threeDsPortrait : _ndsPortrait;
	private bool BottomPortraitClockwise => _platform == RetroPlatform.ThreeDS ? _threeDsPortraitCw : _ndsPortraitCw;

	private double TopAspect => (_platform == RetroPlatform.NDS && _ndsPortrait)
		? 0.75 : ((_platform == RetroPlatform.ThreeDS && _threeDsPortrait) ? 0.6 :
		((_platform == RetroPlatform.ThreeDS) ? 1.6666666666666667 :
		((_platform == RetroPlatform.WiiU) ? WiiUAspect() : 1.3333333333333333)));

	/// <summary>WiiU：双窗口/仅电视是电视的 16:9；单窗口电视+PAD 是上下叠放（无间距）。</summary>
	private double WiiUAspect()
	{
		if (_wiiuView == "Both") return 16.0 / 18.0; // 每屏 16:9 上下叠放（无间距）
		return 16.0 / 9.0;
	}

	/// <summary>WiiU 呈现方式 → 核心的 Screen 布局名（Cemu 2.6 的取值）。</summary>
	private static string WiiUCoreLayoutName(string view)
	{
		switch ((view ?? "").ToLowerInvariant())
		{
			case "tv": return "Default Screen";
			case "pad": return "GamePad Screen";
			default: return "Both (Full)";
		}
	}

	/// <summary>WiiU 呈现方式 → retro_set_screen_layout 的编号。</summary>
	private static int WiiULayoutCode(string view)
	{
		switch ((view ?? "").ToLowerInvariant())
		{
			case "tv": return 0;
			case "pad": return 1;
			default: return 5;
		}
	}

	private bool IsTwoScreenPlatform => _platform == RetroPlatform.NDS || _platform == RetroPlatform.ThreeDS ||
		(_platform == RetroPlatform.WiiU && _wiiuView != "Tv" && _wiiuView != "Pad");

	private Rectangle ContentArea
	{
		get
		{
			if (_fullscreen)
			{
				return base.ClientRectangle;
			}
			int frameBorder = _frameBorder;
			return new Rectangle(frameBorder, 0, base.ClientSize.Width - 2 * frameBorder, base.ClientSize.Height - frameBorder);
		}
	}

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int RegisterWindowMessage(string lpString);

	[DllImport("user32.dll")]
	private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

	[DllImport("user32.dll")]
	private static extern IntPtr GetForegroundWindow();
	[DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
	[DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder sb, int max);
	[DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder sb, int max);
	[DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
	[DllImport("user32.dll")] private static extern bool AdjustWindowRectEx(ref RECT rect, uint style, bool menu, uint exStyle);
	[StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
	private const uint SWP_NOMOVE = 0x0002;
	private const uint SWP_NOZORDER = 0x0004;
	private const uint SWP_NOACTIVATE = 0x0010;
	[DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
	[DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr hWnd);


	public MainForm(string romPath, string corePath, bool smoke, string linkMode = null, string linkAddress = null, int linkPort = 0, bool skipSlot2Prompt = false, int ndsLinkRole = 0, int ndsLinkPort = 0, uint ndsLinkToken = 0, string ndsLinkPeer = null, int threeDsLinkRole = 0, int threeDsLinkPort = 0, uint threeDsLinkToken = 0, string wfcProfile = null, string wfcDns = null)
	{
		_slot = 1;
		/* PSV 倒带标定：必须在核心 DLL 被加载前设好环境变量——
		   MSVC 运行时首次 getenv 后会缓存环境，核心载入后再设就看不到了。 */
		try
		{
			if (_rewindCalibEnabled && Platforms.Detect(romPath) == RetroPlatform.PSV)
			{
				string calibDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "rewind-calib");
				Directory.CreateDirectory(calibDir);
				string baseName = Path.GetFileNameWithoutExtension(romPath ?? "game");
				foreach (char c in Path.GetInvalidFileNameChars()) baseName = baseName.Replace(c, '_');
				if (baseName.Length > 60) baseName = baseName.Substring(0, 60);
				_rewindCalibFile = Path.Combine(calibDir, baseName + ".txt");
				_rewindCalibLoadAt = DateTime.UtcNow;
				_rewindCalibNotified = false;
				_rewindCalibLast = null;
				/* 核心选项在载入钩子里设置（此时 libretroCore 还没创建） */

			}
		}
		catch { }
		_paused = false;
		_fastForward = false;
		_smoke = smoke;
		_skipSlot2Prompt = skipSlot2Prompt;
		if (ndsLinkRole == 1 || ndsLinkRole == 2)
		{
			_ndsLinkRole = ndsLinkRole;
		}
		if (!string.IsNullOrWhiteSpace(wfcProfile) && _ndsLinkRole == 0 && threeDsLinkRole == 0)
		{
			_wfcProfile = wfcProfile.Trim();
			_wfcDns = wfcDns;
		}
		if (ndsLinkPort > 0 && ndsLinkPort <= 65535)
		{
			_ndsLinkPort = ndsLinkPort;
		}
		_ndsLinkToken = ndsLinkToken;
		_ndsLinkPeer = ndsLinkPeer;
		if ((ndsLinkRole == 1 || ndsLinkRole == 2) && _ndsLinkToken == 0)
		{
			_ndsLinkToken = 0x52544E44u ^ (uint)(_ndsLinkPort * 2654435761u);
			if (_ndsLinkToken == 0) _ndsLinkToken = 0x52544E44;
		}
		if (threeDsLinkRole == 1 || threeDsLinkRole == 2)
		{
			_threeDsLinkRole = threeDsLinkRole;
		}
		if (threeDsLinkPort > 0 && threeDsLinkPort <= 65535)
		{
			_threeDsLinkPort = threeDsLinkPort;
		}
		_threeDsLinkToken = threeDsLinkToken;
		if ((threeDsLinkRole == 1 || threeDsLinkRole == 2) && _threeDsLinkToken == 0)
		{
			_threeDsLinkToken = 0x33445352u ^ (uint)(_threeDsLinkPort * 2654435761u);
			if (_threeDsLinkToken == 0) _threeDsLinkToken = 0x33445352;
		}
		Text = "RetroTool";
		MinimumSize = new Size(Dpi.S(320), Dpi.S(240));
		LoadAppIcon();
		base.StartPosition = FormStartPosition.CenterScreen;
		BackColor = Color.Black;
		base.KeyPreview = true;
		AllowDrop = true;
		base.DragEnter += OnDragEnterFile;
		base.DragDrop += OnDragDropFile;
		DoubleBuffered = true;
		SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, value: true);
		/* 双缓冲策略（2026-12-01 22:0x 定量结论见 handover/3.22）：
		   WinForms 的 OptimizedDoubleBuffer 每帧要把整窗后备位图 BitBlt 到窗口，
		   4K 最大化（3840×1949 = 7.5Mpx）时这一项就要 ~12–13ms/帧 —— 正是以前在
		   核心/拷贝/位块/绘制四块之外"找不到"的那 11ms（4K 下 paints 只有 50/s）。
		   实测关掉它：4K 最大化 paints_delta 50.1 → 60.6，画面正常。
		   规则：客户区像素数 ≤ DoubleBufferMaxPixels 才开双缓冲（小窗口留着防闪烁），
		   超过就直画窗口 DC。RETROTOOL_DBUF=on|off 可强制（验收/回退用）。
		   RETROTOOL_NO_BGPAINT=1 另可跳过每帧整窗背景擦除（实测与双缓冲相比影响很小）。 */
		_dbufEnv = (Environment.GetEnvironmentVariable("RETROTOOL_DBUF") ?? "").Trim().ToLowerInvariant();
		_noBgPaint = Environment.GetEnvironmentVariable("RETROTOOL_NO_BGPAINT") == "1";
		_psvTouchInset = ParseTouchInset();
		if (Environment.GetEnvironmentVariable("RETROTOOL_NO_DBUF") == "1") _dbufEnv = "off";
		if (_noBgPaint)
		{
			SetStyle(ControlStyles.Opaque, true);
		}
		UpdateDoubleBufferingPolicy();
		string baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
		_saveRoot = Path.Combine(baseDirectory, "saves");
		_configDir = Path.Combine(baseDirectory, "config");
		Directory.CreateDirectory(_configDir);
		_systemKeys = LoadSystemKeys();
		_padMap = GetPadMap(PlatformRegistry.GbaId);
		_keys = GetGameKeys(PlatformRegistry.GbaId);
		_padMap2 = null;
		_keys2 = null;
		LoadSettings(SettingsPath);
		// WFC 是持续在线的模拟无线会话，失焦不能自动暂停；否则切出去看消息就会断线。
		if (!string.IsNullOrEmpty(_wfcProfile)) _inactiveMode = InactiveMode.None;
		try
		{
			if (romPath != null && (PsvArchive.IsArchive(romPath) || Platforms.Detect(romPath) == RetroPlatform.PSV))
			{
				string psvMsg;
				PlatformData.Apply(PlatformData.PsvId, out psvMsg);
			}
		}
		catch
		{
		}
		{
			string envAudio = Environment.GetEnvironmentVariable("RETROTOOL_AUDIO_DEVICE");
			if (!string.IsNullOrEmpty(envAudio)) _audioDevice = envAudio;
		}
		ApplyTheme();
		if (string.Equals(linkMode, "host", StringComparison.OrdinalIgnoreCase))
		{
			_linkMode = LinkMode.Host;
			if (linkPort > 0 && linkPort <= 65535)
			{
				_linkPort = linkPort;
			}
		}
		else if (string.Equals(linkMode, "join", StringComparison.OrdinalIgnoreCase))
		{
			_linkMode = LinkMode.Join;
			if (linkPort > 0 && linkPort <= 65535)
			{
				_linkPort = linkPort;
			}
			if (!string.IsNullOrEmpty(linkAddress))
			{
				_linkAddress = linkAddress;
			}
		}
		BuildMenu();
		ApplyTheme();
		ApplyDefaultWindowSize();
		Shown += delegate
		{			StartWindowDiag();
			if (!HasGame) ApplyBackgroundWindowSize();
		};
		base.Move += delegate
		{
			AutoFollowBottom();
		};
		base.ResizeEnd += delegate
		{
			AutoFollowBottom();
		};
		UpdateBottomMenuState();
		Update3dMenuState();
		_coresDir = Path.Combine(baseDirectory, "cores");
		_cliCorePath = corePath;
		if (romPath != null && PsvArchive.IsArchive(romPath))
		{
			string psvDir, psvError;
			if (PsvArchive.TryPrepare(romPath, out psvDir, out psvError))
			{
				romPath = psvDir;
			}
			else if (!string.IsNullOrEmpty(psvError))
			{
				MessageBox.Show("PSV 压缩包解压失败：\r\n" + psvError, "打开 PSV 压缩包",
					MessageBoxButtons.OK, MessageBoxIcon.Hand);
				_failed = true;
			}
		}
		RetroPlatform platform = ((romPath != null) ? Platforms.Detect(romPath) : RetroPlatform.None);
		if (romPath != null && platform == RetroPlatform.None &&
			DiscImage.IsDiscExtension(Platforms.Extension(romPath)))
		{
			/* 光盘镜像认不出机种时不要再“兜底成 PSP”：直接说清楚读到什么、让用户换核心/转格式。 */
			DiscEvidence evidence;
			DiscIdentifier.Identify(romPath, out evidence);
			MessageBox.Show(this,
				"无法从盘面识别这个光盘镜像属于哪个机种。\r\n\r\n" +
				"镜像：" + Path.GetFileName(romPath) + "\r\n" +
				"容器：" + evidence.Container + "\r\n" +
				"卷标：" + (evidence.VolumeId.Length == 0 ? "(空)" : evidence.VolumeId) + "\r\n" +
				"系统标识：" + (evidence.SystemId.Length == 0 ? "(空)" : evidence.SystemId) + "\r\n" +
				"根目录：" + (evidence.RootEntries.Length == 0 ? "(读不到)" : evidence.RootEntries) + "\r\n" +
				"判定依据：" + evidence.Match + "\r\n\r\n" +
				"可尝试：① 用 CUE/BIN 或 ISO 代替 CHD/CSO；② 确认镜像没有加密/不是数据轨在后面的 GD-ROM；" +
				"③ 先用“工具 → 光盘镜像转换…”转成 CUE/BIN 再打开。",
				"无法识别光盘镜像", MessageBoxButtons.OK, MessageBoxIcon.Warning);
			_failed = true;
			return;
		}
		/* N64/GC/Wii：核心必须在渲染线程 init；这里不要在 UI 线程先建核心，
		   直接交给 LoadInitialGame 的 BootCoreForGame（它在渲染线程上建）。 */
		bool bootOnEmuThread = romPath != null && LoadsCoreOnEmuThread(platform);
		if (!bootOnEmuThread &&
			!EnsureCore(platform, SaveDirFor(platform, (romPath == null) ? null : Path.GetFileNameWithoutExtension(romPath))))
		{
			_failed = true;
		}
		else
		{
			if (romPath != null && !LoadInitialGame(romPath))
			{
				return;
			}
			UpdateTitle();
			UpdateMenuState();
			if (_core != null && _core.HasGame)
			{
				if (_linkMode != LinkMode.Off && _core.CanServiceLink)
				{
					StartLinkReadyWait();
				}
				else
				{
					StartThread();
				}
			}
			if (_core != null)
			{
				_core.FrameDone = OnCoreFrameDone;
			}
			RaiseTimerResolution();
			_timer = new System.Windows.Forms.Timer();
			/* 手柄轮询频率：原来 15ms（实测只有 50–63 次/秒），渲染线程开始跑帧时手柄快照已经
			   旧了 avg 8–12ms、max 20–36ms（rate.log 的 padAge）——这就是用户体感的输入延迟主因之一。
			   改成 4ms（配合启动时的 timeBeginPeriod(1)），目标 200+ 次/秒，滞回降到 2–4ms。
			   同一个定时器还负责音频示波器/调试日志，多出来的几次 tick 很便宜。 */
			_timer.Interval = _legacyPoll ? 15 : 4;
			if (!_legacyPoll) StartPadPoller();
		if (_showPadBattery) DualSenseBattery.Instance.Start();
		/* 麦克风自检（RETROTOOL_MIC_SELFTEST=1）：每秒从核心麦克风路径取 480 帧并记峰值，
		   验证 "手柄 Opus 解码 → 前端 PullDualSenseMic" 这条链路（不需要游戏自己开麦）。 */
		if (Environment.GetEnvironmentVariable("RETROTOOL_MIC_SELFTEST") == "1")
		{
			System.Windows.Forms.Timer micTest = new System.Windows.Forms.Timer();
			micTest.Interval = 1000;
			micTest.Tick += delegate
			{
				try
				{
					if (_core == null || !_core.HasGame) return;
					_core.MicrophoneSource = LibretroCore.MicSource.DualSense;
					/* 自检要自己开麦：正常流程是核心 SceAudioIn 打开端口时才 Enable()，
					   而这个游戏不用麦，所以这里显式启用 */
					if (!DualSenseMic.Instance.Opened)
					{
						DualSenseMic.Instance.Enable();
					}
					short[] smp = _core.ReadMicSamplesForTest(480);
					int peak = 0;
					for (int i = 0; i < smp.Length; i++) { int a = Math.Abs((int)smp[i]); if (a > peak) peak = a; }
					string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
					Directory.CreateDirectory(dir);
					File.AppendAllText(Path.Combine(dir, "pad-mic.log"),
						DateTime.Now.ToString("HH:mm:ss.fff") + " selftest peak=" + peak
						+ " micOpened=" + DualSenseMic.Instance.Opened
						+ " 收包[普通=" + DualSenseMic.Instance.ReportsNormal + " 麦克风=" + DualSenseMic.Instance.ReportsMic + " 其它=" + DualSenseMic.Instance.ReportsOther + " 读=" + DualSenseMic.Instance.ReadCalls + "]"
						+ " packets=" + DualSenseMic.Instance.AudioPackets + Environment.NewLine);
				}
				catch (Exception ex)
				{
					try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "pad-mic.log"),
						DateTime.Now.ToString("HH:mm:ss.fff") + " selftest error: " + ex.Message + Environment.NewLine); } catch { }
				}
			};
			micTest.Start();
		}
		_padBatteryTimer = new System.Windows.Forms.Timer();
		_padBatteryTimer.Interval = 10000;
		_padBatteryTimer.Tick += delegate { CheckPadBatteryLow(); };
		/* 倒带标定结果轮询：核心写完文件后读一次，把判定告诉用户（每个游戏只提示一次） */
		System.Windows.Forms.Timer calibTimer = new System.Windows.Forms.Timer();
		calibTimer.Interval = 3000;
		calibTimer.Tick += delegate { CheckRewindCalib(); };
		calibTimer.Start();
		_padBatteryTimer.Start();
			_timer.Tick += delegate
			{
				if (_probeTicks == 0) ProbeTrace("timer first tick probeAfter=" + _probeAfterSec);
				/* 手柄轮询放在 UI 线程（见 _pollOnEmuThread 的注释：渲染线程调 SDL 会漏 USER 句柄） */
				if (!_pollOnEmuThread) PollGamepad();
				/* 调试模式：音频示波器取样 + 每 2 秒把状态写一行日志（不截图也能读数据）
				   RETROTOOL_FPS_LOG=1 时只写日志、不画叠加，用来量"无叠加时到底卡不卡" */
				if (_debugMode || _fpsLogOn)
				{
					if (_debugMode && _audioScope != null) _audioScope.Pump();
					if (Stopwatch.GetTimestamp() - _debugLogAt > Stopwatch.Frequency * 2)
					{
						_debugLogAt = Stopwatch.GetTimestamp();
						WriteDebugState("画面=" + _debugFrameRect.X + "," + _debugFrameRect.Y + "," + _debugFrameRect.Width + "x" + _debugFrameRect.Height);
					if (_debugMode && Stopwatch.GetTimestamp() - _selfShotAt > Stopwatch.Frequency * 10)
					{
						_selfShotAt = Stopwatch.GetTimestamp();
						CaptureSelfShot();
					}
					}
				}
				/* 验收钩子：运行中探测"专业核心选项"（RETROTOOL_PROBE_AFTER=秒），复现崩溃用 */
				if (_probeAfterSec > 0 && !_probeDone)
				{
					_probeTicks++;
					if (_probeTicks * 15 >= _probeAfterSec * 1000)
					{
						_probeDone = true;
						string probeCore = ResolveCorePath(_platform);
						ProbeTrace("probe start " + probeCore);
						System.Threading.ThreadPool.QueueUserWorkItem(delegate
						{
							List<CoreOptionDef> defs = LibretroCore.ProbeCoreOptions(probeCore);
							ProbeTrace("probe done options=" + (defs == null ? -1 : defs.Count));
						});
						if (Environment.GetEnvironmentVariable("RETROTOOL_PROBE_FORM") == "1")
						{
							/* 走真实路径：构造并显示"专业核心选项"对话框 4 秒（复现/验证用） */
							BeginInvoke((MethodInvoker)delegate
							{
								try
								{
									CoreOptionsForm form = new CoreOptionsForm(PlatformRegistry.TabIdFor(_platform), probeCore, "验收");
									ProbeTrace("form built");
									System.Windows.Forms.Timer closer = new System.Windows.Forms.Timer { Interval = 4000 };
									closer.Tick += delegate { closer.Stop(); closer.Dispose(); try { form.Close(); } catch { } };
									closer.Start();
									form.Show();
									ProbeTrace("form shown");
								}
								catch (Exception ex)
								{
									ProbeTrace("form failed: " + ex.GetType().Name + " " + ex.Message);
								}
							});
						}
					}
				}
				/* USER 句柄接近每进程上限（10000）时留一条记录：真到 10000 之后
				   任何窗口创建都会失败（历史上表现为"打开设置就崩"）。每 ~2 秒查一次。 */
				if (++_userHandleCheckTick >= 120)
				{
					_userHandleCheckTick = 0;
					uint userObjects = SdlInput.UserObjectCount();
					if (!_userHandleWarned && userObjects > 8000)
					{
						_userHandleWarned = true;
						try
						{
							File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "error.log"),
								DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\nUSER 句柄接近上限：" + userObjects
								+ "（上限 10000，继续增长会崩溃；检查是否又在非 UI 线程调 SDL 轮询）\r\n\r\n");
						}
						catch { }
					}
				}
				MotionTick(0.015f);
				if (_rewindHeld)
				{
					RewindTick();
				}
				if (_core != null && _core.FrameReady)
				{
					_core.FrameReady = false;
					Invalidate();
				}
				/* 核心请求收尾：Vulkan 设备丢失后每帧失败，画面会冻住。
				   带存档退出，并用 OpenGL 重开本作（见 HandleVideoDeviceLost）。 */
				if (_core != null && _core.ShutdownRequested && !_videoLostHandled)
				{
					_videoLostHandled = true;
					HandleVideoDeviceLost();
				}
				if (_core != null && _core.AudioOpen)
				{
					double audioQueuedMs = _core.AudioQueuedMs;
					if (audioQueuedMs < _qMin)
					{
						_qMin = audioQueuedMs;
					}
					if (audioQueuedMs > _qMax)
					{
						_qMax = audioQueuedMs;
					}
				}
				if (_core != null && _core.AudioDeviceLost)
				{
					_audioRecoverTicks++;
					if (_audioRecoverTicks >= 120)
					{
						_audioRecoverTicks = 0;
						bool flag;
						lock (_emuLock)
						{
							flag = _core.ReopenAudio();
						}
						if (flag)
						{
							ShowTitleInfo("声音已切换到可用的输出设备");
						}
					}
				}
			};
			_timer.Start();
			_titleTimer = new System.Windows.Forms.Timer();
			_titleTimer.Interval = 5000;
			_titleTimer.Tick += delegate
			{
				_titleTimer.Stop();
				_titleInfo = "";
				UpdateTitle();
			};
			_playerWatch = new System.Windows.Forms.Timer();
			_playerWatch.Interval = 2000;
			_playerWatch.Tick += delegate
			{
				if (base.IsDisposed) return;
				if ((_ndsLinkRole > 0 || _threeDsLinkRole > 0) && ConsumeLocalLinkStopSignal())
				{
					if (_ndsLinkRole > 0)
					{
						_ndsLinkPeerWindowHandled = true;
						NdsLinkLog("peer requested link stop -> StopNdsLink + ReloadRom");
						StopNdsLink();
						_ndsLinkRole = 0;
					}
					if (_threeDsLinkRole > 0)
					{
						_threeDsLinkPeerWindowHandled = true;
						ThreeDsLinkLog("peer requested link stop -> StopThreeDsLink + ReloadRom");
						StopThreeDsLink();
						_threeDsLinkRole = 0;
					}
					_titleInfo = "";
					if (_romPath != null && (_platform == RetroPlatform.NDS || _platform == RetroPlatform.ThreeDS))
					{
						ReloadRom();
					}
					return;
				}
				List<PeerWindow> others = (_ndsLinkRole > 0 || _threeDsLinkRole > 0 || _playerSlot >= 1) ? FindOtherMainWindows() : null;
				if ((_ndsLinkRole > 0 || _threeDsLinkRole > 0) && others != null)
				{
					if (others.Count > 0)
					{
						if (_ndsLinkRole > 0) _ndsLinkPeerWindowSeen = true;
						if (_threeDsLinkRole > 0) _threeDsLinkPeerWindowSeen = true;
					}
					else if ((_ndsLinkRole > 0 && _ndsLinkPeerWindowSeen && !_ndsLinkPeerWindowHandled) ||
						(_threeDsLinkRole > 0 && _threeDsLinkPeerWindowSeen && !_threeDsLinkPeerWindowHandled))
					{
						/* 2P 已关窗（或崩溃）：先停联机（NDS 否则 MP 等包循环卡死 1P），再按单机重载当前 ROM。 */
						if (_ndsLinkRole > 0)
						{
							_ndsLinkPeerWindowHandled = true;
							NdsLinkLog("peer window gone -> StopNdsLink + ReloadRom");
							StopNdsLink();
							_ndsLinkRole = 0;
						}
						if (_threeDsLinkRole > 0)
						{
							_threeDsLinkPeerWindowHandled = true;
							ThreeDsLinkLog("peer window gone -> StopThreeDsLink + ReloadRom");
							StopThreeDsLink();
							_threeDsLinkRole = 0;
						}
						_titleInfo = "";
						if (_romPath != null && (_platform == RetroPlatform.NDS || _platform == RetroPlatform.ThreeDS))
						{
							ReloadRom();
						}
						return;
					}
				}
				if (_playerSlot >= 1 && (others != null ? others.Count : FindOtherMainWindows().Count) <= 0)
				{
					SetPlayerSlot(0);
					RestoreAfterPeersGone();
				}
			};
			_playerWatch.Start();
			base.FormClosed += delegate
			{
				if (_playerWatch != null)
				{
					_playerWatch.Stop();
					_playerWatch.Dispose();
					_playerWatch = null;
				}
				_waitingForLink = false;
			};
		}
	}

	private void LoadAppIcon()
	{
		try
		{
			using Stream stream = typeof(MainForm).Assembly.GetManifestResourceStream("RetroTool.app.ico");
			if (stream != null)
			{
				base.Icon = new Icon(stream, 64, 64);
			}
		}
		catch
		{
		}
		if (base.Icon == null)
		{
			try
			{
				base.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
			}
			catch
			{
			}
		}
	}

	private double CurrentAspect()
	{
		if (_platform == RetroPlatform.ThreeDS && _threeDsPortrait)
		{
			if (_ndsDualScreen) return 0.6;
			return (480.0 + ScreenGeometry.ThreeDsRealGapPx) / 400.0;
		}
		if (_platform == RetroPlatform.NDS && _ndsPortrait)
		{
			if (_ndsDualScreen) return 0.75;
			if (_ndsSplitView)
			{
				int pgap = _ndsScreenGap > 0 ? _ndsScreenGap : ScreenGeometry.NdsRealGapPx;
				return (384.0 + pgap) / 256.0;
			}
			return 1.5;
		}
		if (_platform == RetroPlatform.NDS && _ndsSplitView)
		{
			/* 单窗口上下双屏：画面 = 256×(384 + 转轴间隙)。以前这里写死 32/51（=间隙 24 时代），
			   间隙改 88 后窗口比画面宽，左右就出现黑边。 */
			int gap = _ndsScreenGap > 0 ? _ndsScreenGap : ScreenGeometry.NdsRealGapPx;
			return 256.0 / (384.0 + gap);
		}
		if (_platform == RetroPlatform.ThreeDS && !_ndsDualScreen && !_ndsFreeLayout &&
			_core != null && _core.HasGame &&
			_core.AvInfo.geometry.base_height >= _core.AvInfo.geometry.base_width)
		{
			/* 3DS 单窗口也是上下双屏 + 56 转轴；用真实画面高，避免左右黑边。 */
			return 400.0 / (480.0 + ScreenGeometry.ThreeDsRealGapPx);
		}
		if (_platform == RetroPlatform.WiiU)
		{
			/* 单窗口电视+PAD（上下叠放、无固定间距）/ 双窗口或仅单屏（16:9）。
			   核心的 Both (Full) 合帧是左右 2134×720，那个比例只用于取图，不用于窗口。 */
			return WiiUAspect();
		}
		if (_platform == RetroPlatform.SS)
		{
			/* Saturn 真机是 4:3（320×224 / 352×240 都按 4:3 显示），核心 av 的 352×240 不能直接当宽高比。 */
			return 4.0 / 3.0;
		}
		if (_platform == RetroPlatform.Atari2600 || _platform == RetroPlatform.ThreeDo)
		{
			/* Atari 2600（TIA）与 3DO 都以 4:3 显示；核心 av 的宽高比不一定等于 4:3。 */
			return 4.0 / 3.0;
		}
		if (_platform == RetroPlatform.N64 || _platform == RetroPlatform.GameCube ||
			_platform == RetroPlatform.Wii || _platform == RetroPlatform.PS2 ||
			_platform == RetroPlatform.Xbox)
		{
			/* N64 是 4:3；Dolphin 的 av 是 640×528（含上下黑边）、PCSX2 是 640×448、
			   xemu 是 640×480，统一按 4:3 显示。 */
			return 4.0 / 3.0;
		}
		if (_core != null && _core.HasGame && _core.AvInfo.geometry.base_height != 0)
		{
			double num = (double)_core.AvInfo.geometry.base_width / (double)_core.AvInfo.geometry.base_height;
			if (num > 0.2 && num < 5.0)
			{
				return num;
			}
		}
		return Platforms.IsGbFamily(_platform) ? 1.1111111111111112 : 1.5;
	}

	private static void NdsBaseSize(bool portrait, bool split, int gapPx, out int w, out int h)
	{
		int gap = gapPx > 0 ? gapPx : ScreenGeometry.NdsRealGapPx;
		if (portrait)
		{
			w = split ? 384 + gap : 384;
			h = 256;
		}
		else
		{
			w = 256;
			h = split ? 384 + gap : 384;
		}
	}

	/// <summary>
	/// 切换 NDS 呈现方式（尤其横竖屏）时，按“每块屏幕的像素缩放保持一致”重排窗口：
	/// 不跳到默认大窗口，保持旧窗口中心尽量不变，并把外框夹进当前显示器工作区。
	/// </summary>
	private void ReflowNdsWindowAfterLayout(bool oldDual, bool oldSplit, bool oldPortrait, int oldGap)
	{
		if (_platform != RetroPlatform.NDS || !HasGame || _fullscreen ||
			base.WindowState == FormWindowState.Maximized || _windowFree)
		{
			return;
		}
		Rectangle oldBounds = Bounds;
		int frame = Math.Max(0, _frameBorder);
		int menuH = (_menu != null && _menu.Visible) ? _menu.Height : 0;
		int oldContentW = Math.Max(1, ClientSize.Width - frame * 2);
		int oldContentH = Math.Max(1, ClientSize.Height - menuH - frame);
		int oldBaseW, oldBaseH, newBaseW, newBaseH;
		if (oldDual)
		{
			oldBaseW = oldPortrait ? 192 : 256;
			oldBaseH = oldPortrait ? 256 : 192;
		}
		else
		{
			NdsBaseSize(oldPortrait, oldSplit, oldGap, out oldBaseW, out oldBaseH);
		}
		if (_ndsDualScreen)
		{
			newBaseW = _ndsPortrait ? 192 : 256;
			newBaseH = _ndsPortrait ? 256 : 192;
		}
		else
		{
			NdsBaseSize(_ndsPortrait, _ndsSplitView, _ndsScreenGap, out newBaseW, out newBaseH);
		}
		double scale = Math.Min((double)oldContentW / Math.Max(1, oldBaseW),
			(double)oldContentH / Math.Max(1, oldBaseH));
		if (scale <= 0.01 || double.IsNaN(scale) || double.IsInfinity(scale)) return;
		int targetW = Math.Max(Dpi.S(160), (int)Math.Round(newBaseW * scale)) + frame * 2;
		int targetH = Math.Max(Dpi.S(120), (int)Math.Round(newBaseH * scale)) + menuH + frame;
		SetClientSizeKeepingOnScreen(targetW, targetH, oldBounds);
	}

	/// <summary>设置客户区，保持旧窗口中心，缩放/移动后都不超出所在显示器工作区。</summary>
	private void ReflowThreeDsWindowAfterLayout(bool oldDual, bool oldPortrait)
	{
		if (_platform != RetroPlatform.ThreeDS || !HasGame || _fullscreen ||
			base.WindowState == FormWindowState.Maximized || _windowFree)
		{
			return;
		}
		Rectangle oldBounds = Bounds;
		int frame = Math.Max(0, _frameBorder);
		int menuH = (_menu != null && _menu.Visible) ? _menu.Height : 0;
		int oldContentW = Math.Max(1, ClientSize.Width - frame * 2);
		int oldContentH = Math.Max(1, ClientSize.Height - menuH - frame);
		int oldW, oldH, newW, newH;
		if (oldDual)
		{
			oldW = oldPortrait ? 240 : 400;
			oldH = oldPortrait ? 400 : 240;
		}
		else
		{
			oldW = oldPortrait ? 480 + ScreenGeometry.ThreeDsRealGapPx : 400;
			oldH = oldPortrait ? 400 : 480 + ScreenGeometry.ThreeDsRealGapPx;
		}
		if (_ndsDualScreen)
		{
			newW = _threeDsPortrait ? 240 : 400;
			newH = _threeDsPortrait ? 400 : 240;
		}
		else
		{
			newW = _threeDsPortrait ? 480 + ScreenGeometry.ThreeDsRealGapPx : 400;
			newH = _threeDsPortrait ? 400 : 480 + ScreenGeometry.ThreeDsRealGapPx;
		}
		double scale = Math.Min((double)oldContentW / Math.Max(1, oldW),
			(double)oldContentH / Math.Max(1, oldH));
		if (scale <= 0.01 || double.IsNaN(scale) || double.IsInfinity(scale)) return;
		int targetW = Math.Max(Dpi.S(160), (int)Math.Round(newW * scale)) + frame * 2;
		int targetH = Math.Max(Dpi.S(120), (int)Math.Round(newH * scale)) + menuH + frame;
		SetClientSizeKeepingOnScreen(targetW, targetH, oldBounds);
	}

	private void SetClientSizeKeepingOnScreen(int clientW, int clientH, Rectangle anchor)
	{
		Screen screen = Screen.FromRectangle(anchor);
		if (screen == null) screen = Screen.PrimaryScreen;
		Rectangle wa = screen.WorkingArea;
		int chromeW = Math.Max(0, Width - ClientSize.Width);
		int chromeH = Math.Max(0, Height - ClientSize.Height);
		int maxW = Math.Max(Dpi.S(200), wa.Width - chromeW);
		int maxH = Math.Max(Dpi.S(150), wa.Height - chromeH);
		int menuH = (_menu != null && _menu.Visible) ? _menu.Height : 0;
		int frame = Math.Max(0, _frameBorder);
		int contentW = Math.Max(1, clientW - frame * 2);
		int contentH = Math.Max(1, clientH - menuH - frame);
		int maxContentW = Math.Max(1, maxW - frame * 2);
		int maxContentH = Math.Max(1, maxH - menuH - frame);
		double factor = Math.Min(1.0, Math.Min((double)maxContentW / contentW,
			(double)maxContentH / contentH));
		clientW = Math.Max(1, (int)Math.Round(contentW * factor)) + frame * 2;
		clientH = Math.Max(1, (int)Math.Round(contentH * factor)) + menuH + frame;
		ClientSize = new Size(clientW, clientH);

		int outerW = Width;
		int outerH = Height;
		int x = anchor.Left + (anchor.Width - outerW) / 2;
		int y = anchor.Top + (anchor.Height - outerH) / 2;
		x = Math.Max(wa.Left, Math.Min(x, wa.Right - outerW));
		y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - outerH));
		Location = new Point(x, y);
	}

	private void ApplyDefaultWindowSize()
	{
		if (_contentSizeOverride.HasValue)
		{
			/* 验收模式：窗口内容区固定成原生帧尺寸，不让默认缩放改掉。 */
			ApplyContentSizeOverride();
			return;
		}
		if (!_ndsFreeLayout)
		{
			double num = CurrentAspect();
			Rectangle workingArea = Screen.PrimaryScreen.WorkingArea;
			int num2 = ((_menu != null) ? _menu.Height : 24);
			int num3 = SystemInformation.CaptionHeight + SystemInformation.FrameBorderSize.Height * 2;
			int num4 = workingArea.Height - num3 - Dpi.S(48);
			if (num4 < Dpi.S(240))
			{
				num4 = Dpi.S(240);
			}
			int num5 = num4 - num2;
			if (num5 < Dpi.S(160))
			{
				num5 = Dpi.S(160);
			}
			int num6 = (int)Math.Round((double)num5 * num);
			int num7 = workingArea.Width - Dpi.S(64);
			if (num6 > num7)
			{
				num6 = num7;
				num5 = (int)Math.Round((double)num6 / num);
				num4 = num5 + num2;
			}
			base.ClientSize = new Size(num6, num4);
			WindowSizeLog("default-after client=" + ClientSize + " want=" + num6 + "x" + num4 +
				" working=" + workingArea + " dpi=" + Dpi.Factor + " menuH=" + num2);
		}
	}

	private void AdjustWindowAspect()
	{
		if (_windowFree || _ndsFreeLayout || _fullscreen || base.WindowState == FormWindowState.Maximized)
		{
			return;
		}
		double num = CurrentAspect();
		int num2 = ((_menu != null && _menu.Visible) ? _menu.Height : 0);
		int num3 = base.ClientSize.Height - num2;
		if (num3 > 0)
		{
			double num4 = (double)base.ClientSize.Width / (double)num3;
			if (Math.Abs(num4 - num) / num > 0.02)
			{
				ApplyDefaultWindowSize();
			}
		}
	}

	private void OnDragEnterFile(object sender, DragEventArgs e)
	{
		if (e.Data.GetDataPresent(DataFormats.FileDrop))
		{
			e.Effect = DragDropEffects.Copy;
		}
	}

	private void OnDragDropFile(object sender, DragEventArgs e)
	{
		if (_core != null)
		{
			string[] array = (string[])e.Data.GetData(DataFormats.FileDrop);
			if (array != null && array.Length != 0)
			{
				LoadRom(array[0]);
			}
		}
	}

	private static void LoadTrace(string step)
	{
		if (!LoadTraceOn) return;
		try
		{
			string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
			Directory.CreateDirectory(dir);
			File.AppendAllText(Path.Combine(dir, "load-trace.log"),
				DateTime.Now.ToString("HH:mm:ss.fff") + " " + step + "\r\n", System.Text.Encoding.UTF8);
		}
		catch
		{
		}
	}

	private static readonly bool LoadTraceOn =
		Environment.GetEnvironmentVariable("RETROTOOL_LOAD_TRACE") == "1";

	[DllImport("kernel32.dll")]
	private static extern IntPtr GetCurrentProcess();

	[DllImport("kernel32.dll")]
	private static extern bool TerminateProcess(IntPtr process, uint exitCode);

	/// <summary>载入失败时把“缺什么系统文件”一起写进对话框（PS3/PSV/WiiU/360）。</summary>
	private static string LoadFailureText(RetroPlatform platform)
	{
		string text = "核心无法加载这个 ROM。";
		string id = PlatformRegistry.TabIdFor(platform);
		if (!FirmwareCheck.AppliesTo(id) || FirmwareCheck.Ready(id)) return text;
		string hint = FirmwareCheck.Hint(id);
		if (string.IsNullOrEmpty(hint)) return text;
		return text + "\r\n\r\n" + hint + "\r\n\r\n（设置 → " + CoreRegistry.FullName(id) + " 页可看系统文件状态）";
	}

	/// <summary>Wii U/PS3/PSV 缺固件时：标题栏常驻一个小标记 + 先弹 5 秒完整提示（不拦截加载）。</summary>
	private void WarnFirmwareIfMissing(RetroPlatform platform)
	{
		string id = PlatformRegistry.TabIdFor(platform);
		_firmwareWarnSuffix = "";
		if (!FirmwareCheck.AppliesTo(id) || FirmwareCheck.Ready(id))
		{
			UpdateTitle();
			return;
		}
		/* WiiU 的 keys 只对加密盘（.wud/.wua/.wux）必需；解密 Loadiine 内容（.rpx/.elf/.wuhb）
		   不需要 keys，别再挂“缺 keys”提示吓人。 */
		if (id == "wiiu")
		{
			string ext = Path.GetExtension(_romPath ?? "").ToLowerInvariant();
			if (ext == ".rpx" || ext == ".elf" || ext == ".wuhb" || ext == ".rpl")
			{
				UpdateTitle();
				return;
			}
		}
		switch (id)
		{
			case "ps3": _firmwareWarnSuffix = "  · 缺PS3固件"; break;
			case "psv": _firmwareWarnSuffix = "  · 缺PSV固件"; break;
			case "wiiu": _firmwareWarnSuffix = "  · 缺WiiU keys"; break;
		}
		string hint = FirmwareCheck.Hint(id);
		if (!string.IsNullOrEmpty(hint)) ShowTitleInfo(hint);
		else UpdateTitle();
	}

	private bool LoadInitialGame(string path)
	{
		try
		{
			LoadTrace("begin " + path);
			_psAdapterUsed = false;
			string prepared = PrepareDiscImageForLoad(Path.GetFullPath(path));
			LoadTrace("prepared=" + (prepared ?? "(null)"));
			if (prepared == null)
			{
				_failed = true;
				return false;
			}
			_romPath = Path.GetFullPath(prepared);
			_gameName = Path.GetFileNameWithoutExtension(_romPath);
			_titleInfo = "";
			_platform = Platforms.Detect(_romPath);
			WarnFirmwareIfMissing(_platform);
			ApplyRewindFor(_platform);
			/* 启动参数直接带 ROM 时也要先把数据目录 junction 准备好（PS1 2352 缓存在展开前）。 */
			string initialDataMsg;
			if (!PlatformData.ApplyFor(_platform, out initialDataMsg) && !string.IsNullOrEmpty(initialDataMsg))
			{
				ShowTitleInfo("数据目录切换失败，详见 系统设置 → 该机种 → 数据目录");
			}
			if (_platform == RetroPlatform.PS)
			{
				/* PS1：2048 数据镜像会被核心的防拷校验拒绝（BIOS 进 CD PLAYER），
				   首次载入时展开成 2352 Mode2 缓存；同时记下区域供 Beetle PSX 选 BIOS。 */
				_psRegionHint = Platforms.Ps1Region(_romPath);
				string adapted = Ps1IsoAdapter.Prepare(_romPath, _saveRoot, delegate(string m) { ShowTitleInfo(m); });
				if (adapted != null && !string.Equals(adapted, _romPath, StringComparison.OrdinalIgnoreCase))
				{
					_romPath = adapted;
					_psAdapterUsed = true;
				}
			}
			if (_platform == RetroPlatform.ThreeDS)
			{
				_ndsDualScreen = _threeDsDualPreference;
			}
			else if (_platform == RetroPlatform.NDS)
			{
				_ndsDualScreen = _ndsViewPreference == "Free";
				_ndsSplitView = _ndsViewPreference == "Split";
			}
			else if (_platform == RetroPlatform.WiiU)
			{
				_ndsDualScreen = _wiiuView == "Dual";
			}
		RefreshGameKeys();
			PreparePsMemoryCard(_platform, _gameName);
			if (!Platforms.SupportsLink(_platform) && _linkMode != LinkMode.Off)
			{
				_linkMode = LinkMode.Off;
				_titleInfo = "GB/GBC 不支持 GBA 联机线，已关闭联机";
			}
			if (!MaybeAskSlot2(_gameName))
			{
				_failed = true;
				return false;
			}
			PrepareSaveSelection();
			LoadTrace("before LoadGame");
			if (!BootCoreForGame(_platform, SaveDirFor(_platform, _gameName), _romPath))
			{
				/* WiiU 加密盘缺 disc key：让用户补一个再试一次（与 LoadRom 的路径一致）。 */
				if (_platform == RetroPlatform.WiiU && TryPromptWiiUDiscKey(_romPath) &&
					BootCoreForGame(_platform, SaveDirFor(_platform, _gameName), _romPath))
				{
					// 补 key 成功，继续
				}
				else
				{
					MessageBox.Show(LoadFailureText(_platform), "加载失败", MessageBoxButtons.OK, MessageBoxIcon.Hand);
					_failed = true;
					return false;
				}
			}
			LoadTrace("after LoadGame");
			if (_platform == RetroPlatform.WiiU) BackfillWiiUKeyFromLog();
			SetupSram();
			LoadTrace("after SetupSram");
			SetupStateFile();
			LoadTrace("after SetupStateFile");
			_lastRomDir = Path.GetDirectoryName(_romPath);
			ResetPlaybackState();
			ApplyDefaultWindowSize();
			LoadTrace("after window size");
			SaveSettings(SettingsPath);
			UpdateBottomWindow();
			/* 核心已在渲染线程上初始化（N64/GC/Wii）：放行 RunLoop。 */
			ReleaseEmuThread();
			return true;
		}
		catch (Exception ex)
		{
			MessageBox.Show(ex.Message, "初始化失败", MessageBoxButtons.OK, MessageBoxIcon.Hand);
			_failed = true;
			return false;
		}
	}

	private void BuildMenu()
	{
		_menu = new MenuStrip();
		_menu.Font = new Font("Microsoft YaHei", 9f);
		ToolStripMenuItem toolStripMenuItem = new ToolStripMenuItem("文件(&F)");
		ToolStripMenuItem toolStripMenuItem2 = new ToolStripMenuItem("打开 ROM…");
		toolStripMenuItem2.ShortcutKeys = Keys.O | Keys.Control;
		toolStripMenuItem2.Click += delegate
		{
			OpenRomDialog();
		};
		toolStripMenuItem.DropDownItems.Add(toolStripMenuItem2);
		ToolStripMenuItem toolStripMenuItem3 = new ToolStripMenuItem("ROM 操作");
		ToolStripMenuItem toolStripMenuItem4 = new ToolStripMenuItem("CIA 转 CCI…");
		toolStripMenuItem4.Click += delegate
		{
			ConvertCiaToCci();
		};
		toolStripMenuItem3.DropDownItems.Add(toolStripMenuItem4);
		ToolStripMenuItem toolStripMenuItem5 = new ToolStripMenuItem("3DS ROM 解密…");
		toolStripMenuItem5.Click += delegate
		{
			Decrypt3dsRom();
		};
		toolStripMenuItem3.DropDownItems.Add(toolStripMenuItem5);
		ToolStripMenuItem discConvert = new ToolStripMenuItem("光盘镜像转换…");
		discConvert.Click += delegate { OpenDiscImageConvert(); };
		toolStripMenuItem3.DropDownItems.Add(discConvert);
		toolStripMenuItem.DropDownItems.Add(toolStripMenuItem3);
		_miRecent = new ToolStripMenuItem("打开历史");
		_miRecent.DropDownOpening += delegate
		{
			BuildRecentMenu();
		};
		toolStripMenuItem.DropDownItems.Add(_miRecent);
		_miReload = new ToolStripMenuItem("重载 ROM");
		_miReload.ShortcutKeys = Keys.R | Keys.Control;
		_miReload.Click += delegate
		{
			ReloadRom();
		};
		toolStripMenuItem.DropDownItems.Add(_miReload);
		toolStripMenuItem.DropDownItems.Add(new ToolStripSeparator());
		ToolStripMenuItem toolStripMenuItem6 = new ToolStripMenuItem("退出");
		toolStripMenuItem6.Click += delegate
		{
			Close();
		};
		toolStripMenuItem.DropDownItems.Add(toolStripMenuItem6);
		ToolStripMenuItem toolStripMenuItem7 = new ToolStripMenuItem("游戏(&G)");
		ToolStripMenuItem toolStripMenuItem8 = (_miSpeedMenu = new ToolStripMenuItem("速度"));
		_miSpeedItems = new List<ToolStripMenuItem>();
		float[] array = new float[7] { 0.1f, 0.25f, 0.5f, 0.75f, 1f, 1.5f, 2f };
		string[] array2 = new string[7] { "10%", "25%", "50%", "75%", "100%", "150%", "200%" };
		for (int num = 0; num < array.Length; num++)
		{
			float num2 = array[num];
			ToolStripMenuItem item = new ToolStripMenuItem(array2[num]);
			item.Tag = num2;
			item.Click += delegate
			{
				SetSpeed((float)item.Tag);
			};
			toolStripMenuItem8.DropDownItems.Add(item);
			_miSpeedItems.Add(item);
		}
		toolStripMenuItem7.DropDownItems.Add(toolStripMenuItem8);
		_miFrameStep = new ToolStripMenuItem("单帧步进");
		_miFrameStep.Click += delegate
		{
			StepFrame();
		};
		toolStripMenuItem7.DropDownItems.Add(_miFrameStep);
		toolStripMenuItem7.DropDownItems.Add(new ToolStripSeparator());
		_miPause = new ToolStripMenuItem("暂停 / 继续");
		_miPause.Click += delegate
		{
			TogglePause();
		};
		toolStripMenuItem7.DropDownItems.Add(_miPause);
		_miFdsDisk = new ToolStripMenuItem("FDS 换面（下一面）");
		_miFdsDisk.ShortcutKeys = Keys.F9;
		_miFdsDisk.Click += delegate { NextFdsDisk(); };
		toolStripMenuItem7.DropDownItems.Add(_miFdsDisk);
		toolStripMenuItem7.DropDownItems.Add(new ToolStripSeparator());
		_miSave = new ToolStripMenuItem("即时存档（Ctrl+F1~F12）");
		_saveList = new SlotListControl();
		_saveDrop = SlotMenu.Create(_saveList, loadMode: false, delegate(int slot)
		{
			SaveState(slot);
		}, delegate
		{
			AddStateSlot();
		});
		_saveDrop.Opening += delegate
		{
			_saveList.Configure(_stateFile, loadMode: false, _slot);
		};
		_miSave.DropDown = _saveDrop;
		toolStripMenuItem7.DropDownItems.Add(_miSave);
		_miLoad = new ToolStripMenuItem("即时读档（Shift+F1~F12）");
		_loadList = new SlotListControl();
		_loadDrop = SlotMenu.Create(_loadList, loadMode: true, delegate(int slot)
		{
			LoadState(slot);
		}, delegate
		{
			AddStateSlot();
		});
		_loadDrop.Opening += delegate
		{
			_loadList.Configure(_stateFile, loadMode: true, _slot);
		};
		_miLoad.DropDown = _loadDrop;
		toolStripMenuItem7.DropDownItems.Add(_miLoad);
		toolStripMenuItem7.DropDownItems.Add(new ToolStripSeparator());
		_miStateManager = new ToolStripMenuItem("即时存档管理器…");
		_miStateManager.Click += delegate
		{
			OpenStateManager();
		};
		toolStripMenuItem7.DropDownItems.Add(_miStateManager);
		ToolStripMenuItem toolStripMenuItem9 = new ToolStripMenuItem("设置(&S)");
		_miSystemSettings = new ToolStripMenuItem("系统设置…");
		_miSystemSettings.ShortcutKeyDisplayString = "F1";
		_miSystemSettings.Click += delegate
		{
			OpenSystemSettings();
		};
		toolStripMenuItem9.DropDownItems.Add(_miSystemSettings);
		_miKeySettings = new ToolStripMenuItem("按键设置…");
		_miKeySettings.Click += delegate
		{
			OpenKeySettings();
		};
		toolStripMenuItem9.DropDownItems.Add(_miKeySettings);
		_miBoot = new ToolStripMenuItem("开机画面（启动动画）");
		_miBoot.CheckOnClick = true;
		_miBoot.Checked = _bootAnimation;
		_miBoot.CheckedChanged += delegate
		{
			if (_miBoot.Checked != _bootAnimation)
			{
				_bootAnimation = _miBoot.Checked;
				SaveSettings(SettingsPath);
				ShowTitleInfo(_bootAnimation ? "开机画面：播放（下次打开 ROM 生效）" : "开机画面：跳过（下次打开 ROM 生效）");
			}
		};
		toolStripMenuItem9.DropDownItems.Add(_miBoot);
		toolStripMenuItem9.DropDownItems.Add(new ToolStripSeparator());
		ToolStripMenuItem miNative = new ToolStripMenuItem("原生 1× 窗口（点对点）");
		miNative.Click += delegate { SetNativeOneToOne(); };
		ToolStripMenuItem miFpsCap = new ToolStripMenuItem("帧数上限");
		foreach (int cap in new int[] { 0, 30, 60, 120, 144, 240 })
		{
			int v = cap;
			ToolStripMenuItem it = new ToolStripMenuItem(v == 0 ? "原生（核心帧率）" : v + " fps");
			it.Checked = (_fpsCap == v);
			it.Click += delegate
			{
				_fpsCap = v;
				foreach (ToolStripItem x in miFpsCap.DropDownItems) { ToolStripMenuItem mi = x as ToolStripMenuItem; if (mi != null) mi.Checked = (mi.Text == (v == 0 ? "原生（核心帧率）" : v + " fps")); }
				SaveSettings(SettingsPath);
				ShowTitleInfo(v == 0 ? "帧数上限：原生" : "帧数上限：" + v);
			};
			miFpsCap.DropDownItems.Add(it);
		}
		toolStripMenuItem9.DropDownItems.Add(miFpsCap);
		toolStripMenuItem9.DropDownItems.Add(miNative);
		_miVolumeUp = new ToolStripMenuItem("音量增大");
		_miVolumeUp.ShortcutKeyDisplayString = "Ctrl+↑";
		_miVolumeUp.Click += delegate
		{
			AdjustVolume(10);
		};
		toolStripMenuItem9.DropDownItems.Add(_miVolumeUp);
		_miVolumeDown = new ToolStripMenuItem("音量减小");
		_miVolumeDown.ShortcutKeyDisplayString = "Ctrl+↓";
		_miVolumeDown.Click += delegate
		{
			AdjustVolume(-10);
		};
		_miPadSpeaker = new ToolStripMenuItem("输出到手柄扬声器（DualSense 蓝牙）");
		_miPadSpeaker.Checked = _padSpeakerEnabled;
		_miPadSpeaker.Click += delegate { SetPadSpeaker(!_padSpeakerEnabled); };
		toolStripMenuItem9.DropDownItems.Add(_miPadSpeaker);
		_miPadBattery = new ToolStripMenuItem("显示手柄电量");
		_miPadBattery.Checked = _showPadBattery;
		_miPadBattery.Click += delegate { SetShowPadBattery(!_showPadBattery); };
		toolStripMenuItem9.DropDownItems.Add(_miPadBattery);
		/* PSV 即时存档/倒带标定：2026-12-04 起暂停开发，工具菜单不再提供入口。
		   保留字段与核心选项名，便于以后恢复时按交接档 3.26/3.27 接着做。 */
		toolStripMenuItem9.DropDownItems.Add(_miVolumeDown);
		ToolStripMenuItem toolStripMenuItem10 = new ToolStripMenuItem("工具(&T)");
		/* 调试/帧率开关放在菜单里：F3/F4 在默认键位里已经被内存搜索/逐帧占用，
		   不能再抢（2026-12-01 实测按 F4 打不开调试模式，还顺手把内存搜索挤掉了）。 */
		_miDebugMode = new ToolStripMenuItem("调试模式（绿框/秒表/色卡/音频）");
		_miDebugMode.ShortcutKeyDisplayString = "Ctrl+Shift+D";
		_miDebugMode.Click += delegate { SetDebugMode(!_debugMode); UpdateDebugMenu(); };
		toolStripMenuItem10.DropDownItems.Add(_miDebugMode);
		_miFpsOsd = new ToolStripMenuItem("显示帧率与卡顿");
		/* 快捷键从 Ctrl+Shift+F 改成 Ctrl+Shift+O：F 那个组合是微软拼音的简繁切换，
		   按下去会顺手把用户的输入法切成繁体（2026-12-01 用户实测踩到）。 */
		_miFpsOsd.ShortcutKeyDisplayString = "Ctrl+Shift+O";
		_miFpsOsd.Click += delegate { _showFps = !_showFps; UpdateDebugMenu(); Invalidate(); };
		toolStripMenuItem10.DropDownItems.Add(_miFpsOsd);
		ToolStripMenuItem miWiiUKeyboard = new ToolStripMenuItem("WiiU 软键盘…");
		miWiiUKeyboard.Click += delegate
		{
			if (_platform != RetroPlatform.WiiU || _core == null || !_core.HasGame)
			{
				ShowTitleInfo("WiiU 软键盘只在 WiiU 游戏运行时可用");
				return;
			}
			_wiiuKeyboardDismissed = false;
			CheckWiiUSoftwareKeyboard();
			if (!_core.SoftwareKeyboardActive) ShowTitleInfo("当前游戏没有等待软键盘输入");
		};
		toolStripMenuItem10.DropDownItems.Add(miWiiUKeyboard);
		toolStripMenuItem10.DropDownItems.Add(new ToolStripSeparator());
		_miMemory = new ToolStripMenuItem("游侠修改…");
		_miMemory.Click += delegate
		{
			OpenMemorySearch();
		};
		toolStripMenuItem10.DropDownItems.Add(_miMemory);
		ToolStripMenuItem miMemCard = new ToolStripMenuItem("记忆卡管理器…");
		miMemCard.Click += delegate { OpenMemoryCardManager(); };
		toolStripMenuItem10.DropDownItems.Add(miMemCard);
		ToolStripMenuItem miWiiUDecrypt = new ToolStripMenuItem("WiiU光盘解密…");
		miWiiUDecrypt.Click += delegate
		{
			using (WiiUDecryptForm form = new WiiUDecryptForm())
			{
				form.ShowDialog(this);
			}
		};
		toolStripMenuItem10.DropDownItems.Add(miWiiUDecrypt);
		ToolStripMenuItem miPsvData = new ToolStripMenuItem("PSV 游戏数据目录…");
		miPsvData.Click += delegate { ChoosePsvDataDir(); };
		toolStripMenuItem10.DropDownItems.Add(miPsvData);
		toolStripMenuItem10.DropDownItems.Add(new ToolStripSeparator());
		_miLink = new ToolStripMenuItem("联机（GBA 联机线）…");
		_miLink.Click += delegate
		{
			OpenLinkSettings();
		};
		toolStripMenuItem10.DropDownItems.Add(_miLink);
		_miNdsLink = new ToolStripMenuItem("NDS 联机（本机双开：1P + 2P）");
		_miNdsLink.Click += delegate
		{
			ToggleNdsDualLink();
		};
		toolStripMenuItem10.DropDownItems.Add(_miNdsLink);
		ToolStripMenuItem miNdsWifiExp = new ToolStripMenuItem("NDS 模拟延迟联机（临时实验）");
		for (int wi = 0; wi < NdsWifiExperimentLauncher.DelaysMs.Length; wi++)
		{
			int wifiDelay = NdsWifiExperimentLauncher.DelaysMs[wi];
			int wifiLoss = NdsWifiExperimentLauncher.LossPct[wi];
			string wifiLabel = "模拟 " + wifiDelay + "ms 延迟 / 模拟丢包 " + wifiLoss + "%（双开）";
			if (wifiDelay == 6) wifiLabel += " [已验证]";
			ToolStripMenuItem wifiItem = new ToolStripMenuItem(wifiLabel);
			wifiItem.Click += delegate { LaunchNdsWifiExperiment(wifiDelay, wifiLoss); };
			miNdsWifiExp.DropDownItems.Add(wifiItem);
		}
		toolStripMenuItem10.DropDownItems.Add(miNdsWifiExp);
		_miThreeDsLink = new ToolStripMenuItem("3DS 联机（本机双开：1P + 2P）");
		_miThreeDsLink.Click += delegate
		{
			ToggleThreeDsDualLink();
		};
		toolStripMenuItem10.DropDownItems.Add(_miThreeDsLink);
		_miNdsPortrait = new ToolStripMenuItem("NDS 竖屏方向");
		_miNdsPortraitItems = new ToolStripMenuItem[3];
		string[] portraitModes = new string[] { "Off", "CW", "CCW" };
		string[] portraitLabels = new string[] { "关闭（横屏）", "竖屏 90° 顺时针", "竖屏 90° 逆时针" };
		for (int pi = 0; pi < portraitModes.Length; pi++)
		{
			string mode = portraitModes[pi];
			ToolStripMenuItem pItem = new ToolStripMenuItem(portraitLabels[pi]);
			pItem.Tag = mode;
			pItem.Click += delegate { SetNdsPortrait((string)pItem.Tag); };
			_miNdsPortrait.DropDownItems.Add(pItem);
			_miNdsPortraitItems[pi] = pItem;
		}
		toolStripMenuItem10.DropDownItems.Add(_miNdsPortrait);
		UpdateNdsPortraitMenu();
		toolStripMenuItem10.DropDownItems.Add(new ToolStripSeparator());
		ToolStripMenuItem toolStripMenuItem11 = new ToolStripMenuItem("3DS：CIA 转 CCI…");
		toolStripMenuItem11.Click += delegate
		{
			ConvertCiaToCci();
		};
		toolStripMenuItem10.DropDownItems.Add(toolStripMenuItem11);
		ToolStripMenuItem toolStripMenuItem12 = new ToolStripMenuItem("帮助(&H)");
		ToolStripMenuItem toolStripMenuItem13 = new ToolStripMenuItem("关于");
		toolStripMenuItem13.Click += delegate
		{
			ShowAbout();
		};
		toolStripMenuItem12.DropDownItems.Add(toolStripMenuItem13);
		_menu.Items.Add(toolStripMenuItem);
		_menu.Items.Add(toolStripMenuItem7);
		_menu.Items.Add(toolStripMenuItem9);
		_menu.Items.Add(toolStripMenuItem10);
		_menu.Items.Add(toolStripMenuItem12);
		_miPlayerInfo = new ToolStripButton();
		_miPlayerInfo.Alignment = ToolStripItemAlignment.Right;
		_miPlayerInfo.DisplayStyle = ToolStripItemDisplayStyle.Text;
		_miPlayerInfo.AutoSize = true;
		_miPlayerInfo.Visible = false;
		_miPlayerInfo.Font = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
		_miPlayerInfo.Padding = new Padding(Dpi.S(10), 0, Dpi.S(10), 0);
		_miPlayerInfo.Click += delegate
		{
			EditPlayerName();
		};
		_menu.Items.Add(_miPlayerInfo);
		base.MainMenuStrip = _menu;
		base.Controls.Add(_menu);
		UpdateMenuText();
		UpdateScaleMenu();
		Localization.Apply(_menu);
		ApplyWindowSizeOverride();
	}

	/// <summary>
	/// 验收/诊断：RETROTOOL_WIN=1280x720 时把“内容区”（菜单下方、边框内）强制成该尺寸，
	/// 配合 Integer 缩放就是 1:1 显示原生帧。窗口客户区要额外加上菜单高度和边框。
	/// 注意：ApplyDefaultWindowSize() 会在载入后再次改窗口，所以这里记下目标尺寸，
	/// 由 ApplyContentSizeOverride() 在 OnShown/每次默认计算前重新套用。
	/// </summary>
	private void ApplyWindowSizeOverride()
	{
		string winSpec = Environment.GetEnvironmentVariable("RETROTOOL_WIN");
		if (string.IsNullOrEmpty(winSpec)) return;
		string[] parts = winSpec.Split('x', 'X');
		int w, h;
		if (parts.Length != 2 || !int.TryParse(parts[0], out w) || !int.TryParse(parts[1], out h)
			|| w < 320 || h < 240) return;
		_contentSizeOverride = new Size(w, h);
		ApplyContentSizeOverride();
		/* 记下用户原来的缩放模式：这个钩子只是验收用，退出时 SaveSettings 必须写回原值
		   （否则一次 RETROTOOL_WIN 跑完就把用户设置改成 Integer，实测踩过）。 */
		if (!_scaleModeEnvApplied)
		{
			_scaleModeBeforeEnv = _scaleMode;
			_scaleModeEnvApplied = true;
		}
		_scaleMode = ScaleMode.Integer;
	}

	private void ApplyContentSizeOverride()
	{
		if (!_contentSizeOverride.HasValue) return;
		if (IsHandleCreated)
		{
			SetClientContentDevice(_contentSizeOverride.Value.Width, _contentSizeOverride.Value.Height);
		}
		else
		{
			int menuH = (_menu != null && _menu.Visible) ? _menu.Height : 0;
			int border = Math.Max(0, _frameBorder);
			ClientSize = new Size(_contentSizeOverride.Value.Width + 2 * border,
				_contentSizeOverride.Value.Height + menuH + border);
		}
		WindowSizeLog("apply-override content=" + _contentSizeOverride.Value + " client=" + ClientSize);
	}

	private static void WindowSizeLog(string line)
	{
		if (Environment.GetEnvironmentVariable("RETROTOOL_DIAG") != "1") return;
		try
		{
			string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
			Directory.CreateDirectory(dir);
			File.AppendAllText(Path.Combine(dir, "window-size.log"),
				DateTime.Now.ToString("HH:mm:ss.fff ") + line + "\r\n", Encoding.UTF8);
		}
		catch
		{
		}
	}

	private void UpdateMenuText()
	{
		_miPause.ShortcutKeyDisplayString = KeyBindingConfig.KeyName(_systemKeys.Get("pause"));
		if (_miFullscreen != null)
		{
			_miFullscreen.ShortcutKeyDisplayString = KeyBindingConfig.KeyName(_systemKeys.Get("fullscreen"));
		}
		if (_miMemory != null)
		{
			_miMemory.ShortcutKeyDisplayString = KeyBindingConfig.KeyName(_systemKeys.Get("memorysearch"));
		}
	}

	private void UpdateScaleMenu()
	{
		if (_miInteger != null)
		{
			_miInteger.Checked = _scaleMode == ScaleMode.Integer;
			_miFit.Checked = _scaleMode == ScaleMode.Fit;
			_miStretch.Checked = _scaleMode == ScaleMode.Stretch;
		}
	}

	private void UpdateMenuState()
	{
		bool hasGame = HasGame;
		if (_miPause != null)
		{
			_miPause.Enabled = hasGame;
		}
		if (_miSpeedMenu != null)
		{
			_miSpeedMenu.Enabled = hasGame;
		}
		if (_miSave != null)
		{
			_miSave.Enabled = hasGame;
		}
		if (_miLoad != null)
		{
			_miLoad.Enabled = hasGame;
		}
		if (_miStateManager != null)
		{
			_miStateManager.Enabled = hasGame;
		}
		bool enabled = hasGame && _core != null && _core.MemoryRegions != null && _core.MemoryRegions.Length > 0;
		if (_miMemory != null)
		{
			_miMemory.Enabled = enabled;
		}
		if (_miLink != null)
		{
			_miLink.Enabled = hasGame && Platforms.SupportsLink(_platform);
		}
	}

	private void AddStateSlot()
	{
		if (_stateFile == null)
		{
			return;
		}
		if (!_stateFile.AddSlot())
		{
			MessageBox.Show("最多只能有 " + 30 + " 个存档位。", "即时存档", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
			return;
		}
		_slot = _stateFile.Capacity;
		try
		{
			_stateFile.Save();
		}
		catch (Exception ex)
		{
			MessageBox.Show("新增栏位后写入即时存档文件失败：\r\n\r\n" + ex.Message, "即时存档", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
		}
		RefreshSlotLists();
		_saveList.ScrollToBottom();
		UpdateTitle();
	}

	private void RefreshSlotLists()
	{
		if (_saveList != null)
		{
			_saveList.Configure(_stateFile, loadMode: false, _slot);
		}
		if (_loadList != null)
		{
			_loadList.Configure(_stateFile, loadMode: true, _slot);
		}
	}

	private void SetupStateFile()
	{
		_stateFile = null;
		if (_romPath == null)
		{
			return;
		}
		string platform = Platforms.Name(_platform);
		string text = StateSlotFile.PathForRom(_romPath, LinkConfig.SaveSuffix(_linkMode));
		StateSlotFile stateSlotFile = null;
		string text2 = null;
		try
		{
			if (File.Exists(text))
			{
				stateSlotFile = StateSlotFile.Load(text, _romPath, _core.RomHash, _core.RomSize, _core.CoreName, platform);
			}
			else
			{
				stateSlotFile = StateSlotFile.Create(_romPath, _core.RomHash, _core.RomSize, _core.CoreName, platform, LinkConfig.SaveSuffix(_linkMode));
				stateSlotFile.ImportLegacy(SaveManager.StateDirectory(_saveRoot, platform, _gameName));
			}
		}
		catch (StateFileException ex)
		{
			text2 = ex.Message;
		}
		catch (Exception ex2)
		{
			text2 = ex2.Message;
		}
		if (text2 != null)
		{
			if (Environment.GetEnvironmentVariable("RETROTOOL_SUPPRESS_DIALOGS") == "1")
			{
				try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "state.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " 忽略不兼容存档: " + text + " (" + text2 + ")" + Environment.NewLine); } catch { }
			}
			else
			{
				MessageBox.Show("ROM 同目录下的即时存档文件无法使用，本次已忽略。\r\n\r\n" + text2 + "\r\n\r\n文件：" + text, "即时存档不兼容", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
			}
			stateSlotFile = StateSlotFile.Create(_romPath, _core.RomHash, _core.RomSize, _core.CoreName, platform, LinkConfig.SaveSuffix(_linkMode));
		}
		_stateFile = stateSlotFile;
		if (_slot > _stateFile.Capacity)
		{
			_slot = 1;
		}
		RefreshSlotLists();
	}

	private void SetScaleMode(ScaleMode mode)
	{
		_scaleMode = mode;
		SaveSettings(SettingsPath);
		UpdateScaleMenu();
		UpdateTitle();
		if (mode == ScaleMode.Integer)
		{
			/* 整数倍 = “点对点”优先：把内容区吸附到帧尺寸的整数倍（1× 就是 1280×720）。
			   等比/拉伸保持用户自由拖拽的窗口。 */
			SnapWindowToInteger();
		}
		Invalidate();
	}

	/// <summary>菜单“原生 1× 窗口”：内容区 = 当前帧尺寸，配合 Integer 就是 1:1 像素。</summary>
	private void SetNativeOneToOne()
	{
		if (!HasGame || _core == null)
		{
			ShowTitleInfo("先打开游戏，再用“原生 1× 窗口”");
			return;
		}
		Size fs = _core.FrameSize;
		if (fs.Width < 2 || fs.Height < 2)
		{
			ShowTitleInfo("核心还没交出画面，稍后再试");
			return;
		}
		_scaleMode = ScaleMode.Integer;
		SaveSettings(SettingsPath);
		UpdateScaleMenu();
		UpdateTitle();
		SetClientContentDevice(fs.Width, fs.Height);
		ShowTitleInfo("原生 1×：" + fs.Width + "×" + fs.Height);
	}

	/// <summary>把内容区吸附到当前帧尺寸的整数倍（设备像素）。1× 即原生分辨率窗口。</summary>
	private bool _snappingToInteger;
	private void SnapWindowToInteger()
	{
		if (_snappingToInteger) return;
		_snappingToInteger = true;
		try
		{
		if (!HasGame || _core == null || !IsHandleCreated) return;
		Size fs = _core.FrameSize;
		if (fs.Width < 2 || fs.Height < 2) return;
		Screen screen = Screen.FromControl(this);
		if (screen == null) screen = Screen.PrimaryScreen;
		Rectangle wa = screen.WorkingArea;
		int border = Math.Max(0, _frameBorder);
		int menuH = (_menu != null && _menu.Visible) ? _menu.Height : 0;
		int maxContentW = Math.Max(1, wa.Width - 2 * border);
		int maxContentH = Math.Max(1, wa.Height - menuH - border);
		int n = Math.Max(1, Math.Min(maxContentW / fs.Width, maxContentH / fs.Height));
		if (fs.Width > maxContentW || fs.Height > maxContentH)
		{
			/* 整数倍但一帧比桌面还大（例如 PSV 4× = 2880×1632 在 1284 宽的桌面上）：
			   以前会照样把窗口撑到 3026×1769（比屏幕大，画面只能看到一角，而且整帧位块
			   缩放极慢）。这种情况不吸附，直接退回等比缩放。 */
			_scaleMode = ScaleMode.Fit;
			WindowSizeLog("snap-integer skipped (frame " + fs + " > work " + maxContentW + "x" + maxContentH + ") -> Fit");
			return;
		}
			SetClientContentDevice(fs.Width * n, fs.Height * n);
			WindowSizeLog("snap-integer n=" + n + " frame=" + fs + " client=" + ClientSize);
		}
		finally
		{
			_snappingToInteger = false;
		}
	}

	/// <summary>
	/// 按“内容区”设备像素设置窗口：PerMonitorV2 下 ClientSize 受 WinForms 自动缩放影响，
	/// 这里用 AdjustWindowRectEx 算外框 + SetWindowPos 直接落到物理像素。
	/// </summary>
	private void SetClientContentDevice(int contentW, int contentH)
	{
		if (contentW < 16 || contentH < 16) return;
		int border = Math.Max(0, _frameBorder);
		int menuH = (_menu != null && _menu.Visible) ? _menu.Height : 0;
		int clientW = contentW + 2 * border;
		int clientH = contentH + menuH + border;
		if (!IsHandleCreated)
		{
			ClientSize = new Size(clientW, clientH);
			return;
		}
		RECT rc = new RECT();
		rc.Right = clientW;
		rc.Bottom = clientH;
		AdjustWindowRectEx(ref rc, (uint)CreateParams.Style, false, (uint)CreateParams.ExStyle);
		int outerW = rc.Right - rc.Left;
		int outerH = rc.Bottom - rc.Top;
		SetWindowPos(Handle, IntPtr.Zero, 0, 0, outerW, outerH,
			SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);
		WindowSizeLog("device-set content=" + contentW + "x" + contentH +
			" outer=" + outerW + "x" + outerH + " client=" + ClientSize);
	}

	private void PushRecent(string path)
	{
		if (!string.IsNullOrEmpty(path))
		{
			_recent.RemoveAll((string s) => string.Equals(s, path, StringComparison.OrdinalIgnoreCase));
			_recent.Insert(0, path);
			while (_recent.Count > 10)
			{
				_recent.RemoveAt(_recent.Count - 1);
			}
			SaveSettings(SettingsPath);
		}
	}

	private void BuildRecentMenu()
	{
		if (_miRecent == null)
		{
			return;
		}
		_miRecent.DropDownItems.Clear();
		if (_recent.Count == 0)
		{
			ToolStripMenuItem toolStripMenuItem = new ToolStripMenuItem("（还没有打开过 ROM）");
			toolStripMenuItem.Enabled = false;
			_miRecent.DropDownItems.Add(toolStripMenuItem);
			return;
		}
		foreach (string item in _recent)
		{
			string p = item;
			ToolStripMenuItem toolStripMenuItem2 = new ToolStripMenuItem(Path.GetFileName(p));
			toolStripMenuItem2.ToolTipText = p;
			toolStripMenuItem2.Click += delegate
			{
				if (!File.Exists(p))
				{
					MessageBox.Show(this, "未找到文件：\r\n" + p, "打开历史", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				}
				else
				{
					LoadRom(p);
				}
			};
			_miRecent.DropDownItems.Add(toolStripMenuItem2);
		}
	}

	private void ReloadRom()
	{
		if (string.IsNullOrEmpty(_romPath))
		{
			MessageBox.Show(this, "当前没有加载 ROM。", "重载 ROM", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
		}
		else if (!File.Exists(_romPath))
		{
			MessageBox.Show(this, "未找到文件：\r\n" + _romPath, "重载 ROM", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
		}
		else
		{
			if (_ndsLinkRole > 0)
			{
				StopNdsLink();
			}
			if (_threeDsLinkRole > 0)
			{
				StopThreeDsLink();
			}
			LoadRom(_romPath);
		}
	}

	/// <summary>
	/// Vulkan 设备丢失（驱动报错 / GPU 故障）后核心请求收尾：画面已冻结，继续跑没有意义。
	/// PSV 在原进程里卸载 Vita3K 核心有已知的退出崩溃，所以带存档退出、再用 OpenGL 重开本作
	/// （OpenGL 路径实测稳定，不会连续丢设备）。
	/// </summary>
	private void HandleVideoDeviceLost()
	{
		bool vulkan = _core != null && _core.VulkanActive;
		try
		{
			string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
			Directory.CreateDirectory(dir);
			File.AppendAllText(Path.Combine(dir, "device-lost.log"),
				DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " platform=" + _platform +
				" vulkan=" + vulkan + " rom=" + (_romPath ?? "") + "\r\n", Encoding.UTF8);
		}
		catch
		{
		}
		if (!vulkan)
		{
			/* 其它机种没有可回退的后端：只提示，不擅自丢进度。 */
			ShowTitleInfo("渲染设备丢失，画面已停止；请重开本作");
			return;
		}
		try { SaveSram(); } catch { }
		ShowTitleInfo("Vulkan 设备丢失，已保存存档，正在用 OpenGL 重开本作…");
		try
		{
			/* 用 ShellExecute 方式重开：Process.Start 默认（UseShellExecute=false）会让子进程
			   继承本进程的句柄，而 Vita3K 正开着 ux0\app\... 里的文件，子进程拿到继承句柄后
			   自己就会卡在 `remove_all: 文件正被另一个进程使用`，重装失败。
			   环境变量改成写进本进程环境再启动，子进程照常继承。 */
			Environment.SetEnvironmentVariable("RETROTOOL_VULKAN", "0", EnvironmentVariableTarget.Process);
			Environment.SetEnvironmentVariable("RETROTOOL_START_DELAY_MS", "3000", EnvironmentVariableTarget.Process);
			System.Diagnostics.ProcessStartInfo psi =
				new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath);
			string args = string.IsNullOrEmpty(_romPath) ? "" : "\"" + _romPath + "\"";
			if (!string.IsNullOrEmpty(_activeCorePath)) args += " --core \"" + _activeCorePath + "\"";
			psi.Arguments = args;
			psi.UseShellExecute = true;
			psi.WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory;
			System.Diagnostics.Process.Start(psi);
		}
		catch (Exception ex)
		{
			MessageBox.Show(this, "用 OpenGL 重开失败：" + ex.Message +
				"\r\n\r\n请手动重开本作（可先设环境变量 RETROTOOL_VULKAN=0）。",
				"渲染设备丢失", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
			return;
		}
		try { TerminateProcess(GetCurrentProcess(), 0); } catch { }
		Environment.Exit(0);
	}

	/// <summary>WiiU .wud/.wux 缺 disc key 时让用户补一个，追加进 Cemu 密钥库。</summary>
	private bool TryPromptWiiUDiscKey(string romPath)
	{
		string ext = Path.GetExtension(romPath ?? "").ToLowerInvariant();
		if (ext != ".wud" && ext != ".wux") return false;
		string key = TextPromptForm.Ask(this, "缺少 WiiU 光盘密钥",
			"Cemu 没有在密钥库里找到这张盘的 disc key。\r\n" +
			"请填写 32 位十六进制密钥（会保存到本机密钥库，仅用于你自己的测试盘）：",
			"", delegate(string s)
			{
				if (string.IsNullOrEmpty(s)) return "密钥不能为空";
				if (s.Length != 32) return "长度必须是 32 个十六进制字符";
				for (int i = 0; i < s.Length; i++)
				{
					char c = s[i];
					bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
					if (!hex) return "只能包含 0-9 / a-f";
				}
				return null;
			});
		if (key == null) return false;
		try
		{
			/* 唯一真源：cores\<WIIU>\bios\key\keys.txt；Append 内部会同步到 Cemu 的 keys.txt。
			   命名和原有条目保持一致：用游戏名（这里取 ROM 文件名，不含扩展名）。 */
			WiiUKeyLibrary.Append(key, Path.GetFileNameWithoutExtension(romPath));
			_wiiuKeyEntered = key;
			ShowTitleInfo("已加入密钥库：" + WiiUKeyLibrary.Path);
			return true;
		}
		catch (Exception ex)
		{
			MessageBox.Show(this, "写入密钥库失败：\r\n" + ex.Message, "WiiU 密钥",
				MessageBoxButtons.OK, MessageBoxIcon.Warning);
			return false;
		}
	}

	/// <summary>刚补过 key 的 WiiU 盘：从 Cemu log 回填真实标题/TitleId/区域/版本到密钥库注释。</summary>
	private void BackfillWiiUKeyFromLog()
	{
		if (string.IsNullOrEmpty(_wiiuKeyEntered)) return;
		string key = _wiiuKeyEntered;
		_wiiuKeyEntered = null;
		try
		{
			string log = Path.Combine(FirmwareCheck.Root("wiiu"), "log.txt");
			WiiULogInfo info = WiiULogInfo.Parse(log);
			if (info == null) return;
			string comment = info.Name + " [" + info.TitleId + " " + info.Region + " v" + info.Version + "]";
			if (WiiUKeyLibrary.UpdateComment(key, comment))
			{
				ShowTitleInfo("密钥已登记：" + comment);
			}
		}
		catch
		{
		}
	}

	private void OpenRomDialog()
	{
		string text = AskForRom();
		if (text != null)
		{
			LoadRom(text);
		}
	}

	/// <summary>
	/// 3DS 的 .cia 不能直接被 Azahar/Citra 的 libretro 核心 boot；加密 .3ds 也需要先解密。
	/// 载入时弹窗询问并转到“CIA 转 CCI / ROM 解密”对话框，默认输出到 设置 → 3DS 的数据目录。
	/// 返回 false = 用户取消（不再尝试载入原文件）。
	/// </summary>
	private bool TryPrepareThreeDsRom(string fullPath, out string prepared)
	{
		prepared = fullPath;
		string ext = Path.GetExtension(fullPath).ToLowerInvariant();
		bool needsConvert = false;
		bool decryptMode = false;
		if (ext == ".cia")
		{
			needsConvert = true;
		}
		else if (ext == ".3ds" && CiaConverter.IsNcsd(fullPath) && !CiaConverter.IsDecryptedNcsd(fullPath))
		{
			needsConvert = true;
			decryptMode = true;
		}
		if (!needsConvert) return true;

		DialogResult ask = MessageBox.Show(this,
			(decryptMode
				? "这个 .3ds 还是加密的，Azahar/Citra 核心不能直接启动。\r\n\r\n"
				: "CIA 是安装包，Azahar/Citra 的 libretro 核心不能直接启动。\r\n\r\n") +
			"是否现在转换成解密后的 CCI？\r\n" +
			"转换后的文件默认放在：\r\n" + PlatformData.OutputDir(PlatformData.ThreeDsId) +
			"\r\n（可在 系统设置 → 3DS → 数据目录 修改）",
			"3DS ROM 需要先转换", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
		if (ask != DialogResult.Yes)
		{
			return false;
		}

		using (CiaConvertForm form = new CiaConvertForm(decryptMode, fullPath))
		{
			if (form.ShowDialog(this) != DialogResult.OK) return false;
			if (string.IsNullOrEmpty(form.OutputPath) || !File.Exists(form.OutputPath)) return false;
			prepared = form.OutputPath;
			return true;
		}
	}

	private void ConvertCiaToCci()
	{
		using CiaConvertForm ciaConvertForm = new CiaConvertForm();
		DialogResult dialogResult = ciaConvertForm.ShowDialog(this);
		if (dialogResult == DialogResult.OK && !string.IsNullOrEmpty(ciaConvertForm.OutputPath) && File.Exists(ciaConvertForm.OutputPath))
		{
			LoadRom(ciaConvertForm.OutputPath);
		}
	}

	private void OpenDiscImageConvert()
	{
		string initial = null;
		if (!string.IsNullOrEmpty(_romPath) &&
			(Path.GetExtension(_romPath).Equals(".mdx", StringComparison.OrdinalIgnoreCase) ||
			 Path.GetExtension(_romPath).Equals(".cue", StringComparison.OrdinalIgnoreCase) ||
			 Path.GetExtension(_romPath).Equals(".iso", StringComparison.OrdinalIgnoreCase) ||
			 Path.GetExtension(_romPath).Equals(".chd", StringComparison.OrdinalIgnoreCase)))
		{
			initial = _romPath;
		}
		using (DiscImageConvertForm form = new DiscImageConvertForm(initial))
		{
			form.ShowDialog(this);
		}
	}

	private void Decrypt3dsRom()
	{
		using CiaConvertForm ciaConvertForm = new CiaConvertForm(decryptMode: true);
		DialogResult dialogResult = ciaConvertForm.ShowDialog(this);
		if (dialogResult == DialogResult.OK && !string.IsNullOrEmpty(ciaConvertForm.OutputPath) && File.Exists(ciaConvertForm.OutputPath))
		{
			LoadRom(ciaConvertForm.OutputPath);
		}
	}

	/// <summary>
	/// MDX（Daemon Tools 容器）核心读不了：先问用户，再走现有的“光盘镜像转换”对话框选目标格式/输出位置。
	/// 返回 null = 用户取消；否则返回要载入的文件（原文件或转换结果）。
	/// </summary>
	private string PrepareDiscImageForLoad(string fullPath)
	{
		if (!File.Exists(fullPath) ||
			!string.Equals(Path.GetExtension(fullPath), ".mdx", StringComparison.OrdinalIgnoreCase))
		{
			return fullPath;
		}
		DialogResult ask = MessageBox.Show(this,
			"这个 .mdx 是 Daemon Tools 镜像容器，模拟器核心不能直接读。\r\n\r\n" +
			"是否现在转换成核心支持的格式？\r\n" +
			"· CUE/BIN：保留 CD 音轨（PS1/SS 有 BGM 的游戏请选这个）\r\n" +
			"· ISO：只保留数据轨，文件更小\r\n\r\n" +
			"下一步可以选择转换后的保存位置。",
			"需要转换镜像", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
		if (ask != DialogResult.Yes)
		{
			return null;
		}
		using (DiscImageConvertForm form = new DiscImageConvertForm(fullPath))
		{
			if (form.ShowDialog(this) != DialogResult.OK)
			{
				return null;
			}
			if (string.IsNullOrEmpty(form.OutputPath) || !File.Exists(form.OutputPath))
			{
				return null;
			}
			return form.OutputPath;
		}
	}

	private void LoadRom(string path)
	{
		if (_memoryForm != null && !_memoryForm.IsDisposed)
		{
			_memoryForm.Close();
		}
		string romPath = _romPath;
		if (_core != null && _core.HwRenderRequested && !LoadsCoreOnEmuThread(_platform) &&
			_thread != null && _thread.IsAlive)
		{
			_unloadCoreOnThreadExit = true;
		}
		_running = false;
		if (_thread != null && _thread.IsAlive)
		{
			_thread.Join(2000);
		}
		try
		{
			SaveSram();
		}
		catch
		{
		}
		try
		{
			_psAdapterUsed = false;
			string fullPath = Path.GetFullPath(path);
			if (PsvArchive.IsArchive(fullPath))
			{
				string psvDataMsg;
				PlatformData.Apply(PlatformData.PsvId, out psvDataMsg);
				string psvDir, psvError;
				if (PsvArchive.TryPrepare(fullPath, out psvDir, out psvError))
				{
					fullPath = psvDir;
				}
				else if (!string.IsNullOrEmpty(psvError))
				{
					MessageBox.Show("PSV 压缩包解压失败：\r\n" + psvError, "打开 PSV 压缩包",
						MessageBoxButtons.OK, MessageBoxIcon.Hand);
					return;
				}
			}
			string prepared = PrepareDiscImageForLoad(fullPath);
			if (prepared == null)
			{
				TryRestore(romPath);
				return;
			}
			if (!string.Equals(prepared, fullPath, StringComparison.OrdinalIgnoreCase))
			{
				fullPath = Path.GetFullPath(prepared);
				path = fullPath;
			}
			string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(fullPath);
			RetroPlatform platform = Platforms.Detect(fullPath);
			/* 需要解包/安装的机种：先把数据目录联接准备好（PS1 的 2352 缓存要在展开前就位）。
			   失败不在这里中断：Apply 会尽量把数据回滚到原位置，核心仍按原路径工作；
			   真正的错误留给核心载入失败对话框，避免一个警告框挡住用户。 */
			string dataDirMsg;
			if (!PlatformData.ApplyFor(platform, out dataDirMsg) && !string.IsNullOrEmpty(dataDirMsg))
			{
				ShowTitleInfo("数据目录切换失败，详见 系统设置 → 该机种 → 数据目录");
			}
			if (platform == RetroPlatform.ThreeDS)
			{
				string prepared3ds;
				if (!TryPrepareThreeDsRom(fullPath, out prepared3ds))
				{
					TryRestore(romPath);
					return;
				}
				if (!string.Equals(prepared3ds, fullPath, StringComparison.OrdinalIgnoreCase))
				{
					fullPath = prepared3ds;
					path = fullPath;
					fileNameWithoutExtension = Path.GetFileNameWithoutExtension(fullPath);
				}
			}
			if (platform == RetroPlatform.PS)
			{
				/* 同上：2048 数据镜像先展开到 saves\Cache\PS1\…，区域记下来给 Beetle PSX 选 BIOS。 */
				_psRegionHint = Platforms.Ps1Region(fullPath);
				string adapted = Ps1IsoAdapter.Prepare(fullPath, _saveRoot, delegate(string m) { ShowTitleInfo(m); });
				if (adapted != null && !string.Equals(adapted, fullPath, StringComparison.OrdinalIgnoreCase))
				{
					fullPath = adapted;
					path = fullPath;
					_psAdapterUsed = true;
				}
			}
			/* 重机种（N64/GC/Wii）的核心在旧渲染线程上 init 过：不能在新线程上跑，
			   也不该在 UI 线程 unload；留给新线程 Dispose + 重建。 */
			bool heavyCore = LoadsCoreOnEmuThread(_platform) || LoadsCoreOnEmuThread(platform);
			if (_core != null && !heavyCore)
			{
				_core.UnloadGame();
				_core.FrameReady = false;
				for (int i = 0; i < 16; i++)
				{
					_core.SetButton(0, i, down: false);
					_core.SetButton(1, i, down: false);
				}
			}
			_platform = platform;
			WarnFirmwareIfMissing(_platform);
			ApplyRewindFor(_platform);
		RefreshGameKeys();
			bool flag = _linkMode != LinkMode.Off;
			if (!Platforms.SupportsLink(_platform) && flag)
			{
				_linkMode = LinkMode.Off;
			}
			if (!MaybeAskSlot2(fileNameWithoutExtension))
			{
				TryRestore(romPath);
				return;
			}
			PrepareSaveSelection();
			if (!BootCoreForGame(platform, SaveDirFor(platform, fileNameWithoutExtension), fullPath))
			{
				/* WiiU 的 .wud/.wux 是加密盘：Cemu 找不到 disc key 时会 loaded=False。
				   这里让用户补一个 32 位密钥，追加进密钥库后重试一次；.wua 不需要。 */
				if (platform == RetroPlatform.WiiU && TryPromptWiiUDiscKey(fullPath) &&
					BootCoreForGame(platform, SaveDirFor(platform, fileNameWithoutExtension), fullPath))
				{
					// 补 key 后加载成功，继续后续流程
				}
				else
				{
					MessageBox.Show(LoadFailureText(_platform), "加载失败", MessageBoxButtons.OK, MessageBoxIcon.Hand);
					TryRestore(romPath);
					return;
				}
			}
			_romPath = fullPath;
			_gameName = fileNameWithoutExtension;
			if (_platform == RetroPlatform.WiiU) BackfillWiiUKeyFromLog();
			_titleInfo = "";
			if (!Platforms.SupportsLink(_platform) && flag)
			{
				_titleInfo = "GB/GBC 不支持 GBA 联机线，已关闭联机";
			}
			SetupSram();
			_slot = 1;
			_paused = false;
			_fastForward = false;
			_lastRomDir = Path.GetDirectoryName(_romPath);
			PushRecent(_romPath);
			SetupStateFile();
			ResetPlaybackState();
			AdjustWindowAspect();
			SaveSettings(SettingsPath);
			UpdateBottomWindow();
			UpdateTitle();
			UpdateMenuState();
			Invalidate();
			ReleaseEmuThread();
			StartThread();
		}
		catch (Exception ex)
		{
			MessageBox.Show("打开 ROM 失败：" + ex.Message, "打开 ROM", MessageBoxButtons.OK, MessageBoxIcon.Hand);
			TryRestore(romPath);
		}
	}

	private void TryRestore(string rom)
	{
		if (rom == null)
		{
			return;
		}
		try
		{
			_romPath = rom;
			_gameName = Path.GetFileNameWithoutExtension(rom);
			_titleInfo = "";
			_platform = Platforms.Detect(rom);
			ApplyRewindFor(_platform);
			if (_platform == RetroPlatform.ThreeDS)
			{
				_ndsDualScreen = _threeDsDualPreference;
			}
			else if (_platform == RetroPlatform.NDS)
			{
				_ndsDualScreen = _ndsViewPreference == "Free";
				_ndsSplitView = _ndsViewPreference == "Split";
			}
			else if (_platform == RetroPlatform.WiiU)
			{
				_ndsDualScreen = _wiiuView == "Dual";
			}
		RefreshGameKeys();
			PreparePsMemoryCard(_platform, _gameName);
			if (!Platforms.SupportsLink(_platform))
			{
				_linkMode = LinkMode.Off;
			}
			if (BootCoreForGame(_platform, SaveDirFor(_platform, Path.GetFileNameWithoutExtension(rom)), rom))
			{
				PrepareSaveSelection();
				{
					SetupSram();
					SetupStateFile();
					ResetPlaybackState();
					UpdateBottomWindow();
					ReleaseEmuThread();
					StartThread();
					UpdateTitle();
					UpdateMenuState();
					Invalidate();
				}
			}
		}
		catch
		{
		}
	}

	private void ApplyLinkOptions()
	{
		if (_core == null)
		{
			return;
		}
		_core.ClearCoreOptions();
		if (Platforms.SupportsLink(_platform) && _linkMode != LinkMode.Off)
		{
			_core.SetCoreOption("retrotool_link_mode", (_linkMode == LinkMode.Host) ? "host" : "join");
			_core.SetCoreOption("retrotool_link_port", _linkPort.ToString());
			if (_linkMode == LinkMode.Join)
			{
				_core.SetCoreOption("retrotool_link_address", _linkAddress);
			}
		}
	}

	private void ApplyEnvCoreOption(string env, string key, string on, string off)
	{
		string v = Environment.GetEnvironmentVariable(env);
		if (string.IsNullOrEmpty(v)) return;
		_core.SetCoreOption(key, v == "0" ? off : on);
	}

	/// <summary>
	/// RPCS3 的 vfs.yml 里 $(EmulatorDir) 如果是相对路径，会随进程工作目录解析；
	/// 双击/快捷方式启动时工作目录不一定是程序目录，导致“Firmware not installed”
	/// 和“核心无法载入这个 ROM”。载入 PS3 前强制写成当前程序目录的绝对路径。
	/// </summary>
	private static void EnsurePs3Vfs(string biosDir)
	{
		try
		{
			string rpcs3 = Path.Combine(biosDir, "rpcs3");
			string config = Path.Combine(rpcs3, "config");
			Directory.CreateDirectory(config);
			string vfs = Path.Combine(config, "vfs.yml");
			string emu = Path.GetFullPath(rpcs3).Replace('\\', '/').TrimEnd('/') + "/";
			if (File.Exists(vfs))
			{
				string[] lines = File.ReadAllLines(vfs);
				bool replaced = false;
				for (int i = 0; i < lines.Length; i++)
				{
					if (lines[i].StartsWith("$(EmulatorDir):", StringComparison.Ordinal))
					{
						lines[i] = "$(EmulatorDir): " + emu;
						replaced = true;
						break;
					}
				}
				if (replaced)
				{
					File.WriteAllLines(vfs, lines, new UTF8Encoding(false));
					return;
				}
				string[] withHeader = new string[lines.Length + 1];
				withHeader[0] = "$(EmulatorDir): " + emu;
				Array.Copy(lines, 0, withHeader, 1, lines.Length);
				File.WriteAllLines(vfs, withHeader, new UTF8Encoding(false));
				return;
			}
			string[] template =
			{
				"$(EmulatorDir): " + emu,
				"/dev_hdd0/: $(EmulatorDir)dev_hdd0/",
				"/dev_hdd1/: $(EmulatorDir)dev_hdd1/",
				"/dev_flash/: $(EmulatorDir)dev_flash/",
				"/dev_flash2/: $(EmulatorDir)dev_flash2/",
				"/dev_flash3/: $(EmulatorDir)dev_flash3/",
				"/dev_bdvd/: $(EmulatorDir)dev_bdvd/",
				"/games/: $(EmulatorDir)games/",
				"/app_home/: \"\"",
				"/dev_usb***/:",
				"  /dev_usb000:",
				"    Path: $(EmulatorDir)dev_usb000/",
				"    Serial: \"\"",
				"    VID: \"\"",
				"    PID: \"\""
			};
			File.WriteAllLines(vfs, template, new UTF8Encoding(false));
		}
		catch
		{
		}
	}

	/* ---- NDS：固定核心 melonDS DS（1.4.0-ttver1）的选项映射 ----
	   旧 melonDS 的键 melonds_screen_layout/melonds_boot_directly 等在新核心里不存在；
	   新核心用 screen_layout1..8 + boot_mode + console_mode(ds/dsi) + touch_mode(touch/joystick/auto) 等。
	   前端的设置项含义不变，在这里翻译成新键；用户在“专业核心选项”保存的新键最后下发（见 EnsureCore）。 */
	private static string NdsCoreLayout(string layout)
	{
		string v = (layout ?? "").Trim().ToLowerInvariant().Replace(" ", "");
		switch (v)
		{
			case "bottom/top":
			case "bottom-top": return "bottom-top";
			case "left/right":
			case "left-right": return "left-right";
			case "right/left":
			case "right-left": return "right-left";
			case "toponly":
			case "top": return "top";
			case "bottomonly":
			case "bottom": return "bottom";
			default: return "top-bottom";
		}
	}

	private static string NdsCoreTouch(string touch)
	{
		string v = (touch ?? "").Trim().ToLowerInvariant();
		if (v == "joystick") return "joystick";
		if (v == "auto") return "auto";
		/* 旧核心的 Mouse / Touch 都是 libretro 指针；新核心统一叫 Pointer(touch)。 */
		return "touch";
	}

	private static string NdsCoreConsole(string console)
	{
		string v = (console ?? "").Trim().ToLowerInvariant();
		if (v == "dsi") return "dsi";
		if (v == "auto") return "auto";
		return "ds";
	}

	private static string NdsCoreInterpolation(string interp)
	{
		string v = (interp ?? "").Trim().ToLowerInvariant();
		switch (v)
		{
			case "none":
			case "disabled": return "disabled";
			case "linear": return "linear";
			case "cosine": return "cosine";
			case "gaussian": return "gaussian";
			default: return "cubic";
		}
	}

	private static string NdsCoreBitDepth(string bits)
	{
		string v = (bits ?? "").Trim().ToLowerInvariant().Replace("-", "");
		if (v == "auto") return "auto";
		if (v == "10bit") return "10bit";
		return "16bit";
	}

	/// <summary>
	/// NDS WFC 模式（--wfc-profile）只走普通独立启动的 emulated AP → libslirp 路径。
	/// 它不与本地 netpacket 双开混用；真正启用条件是 NDS 且 _ndsLinkRole==0。
	/// </summary>
	private bool IsNdsWfcProfileActive
	{
		get { return _platform == RetroPlatform.NDS && _ndsLinkRole == 0 && !string.IsNullOrEmpty(_wfcProfile); }
	}

	private static void WfcLog(string message)
	{
		try
		{
			string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
			Directory.CreateDirectory(dir);
			File.AppendAllText(Path.Combine(dir, "nds-wfc.log"),
				DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + message + "\r\n", Encoding.UTF8);
		}
		catch { }
	}

	/// <summary>
	/// 仅用于前端回归的 opt-in 自测：用与真实按键相同的 PressButton 路径，
	/// 在普通独立窗口内按固定时间发菜单键（避免依赖窗口前台/模拟系统键盘）。
	/// 正常用户启动无此环境变量时不创建 Timer，也不发任何输入。
	/// </summary>
	private void StartWfcAutoDrive()
	{
		if (Environment.GetEnvironmentVariable("RETROTOOL_WFC_AUTODRIVE") != "1" ||
			!IsNdsWfcProfileActive || _smoke) return;
		WfcLog("autodrive started profile=" + _wfcProfile);
		_wfcAutoClock = System.Diagnostics.Stopwatch.StartNew();
		_wfcAutoTimer = new System.Windows.Forms.Timer { Interval = 30 };
		_wfcAutoTimer.Tick += delegate
		{
			if (_core == null || !HasGame) return;
			double sec = _wfcAutoClock.Elapsed.TotalSeconds;
			bool down = (sec >= 10.0 && sec < 10.11) || (sec >= 10.45 && sec < 10.56) ||
				(sec >= 18.4 && sec < 18.51) ||
				(sec >= 21.0 && sec < 21.11) || (sec >= 21.45 && sec < 21.56);
			// Fresh WFC profile onboarding: nickname YES (~13s), on-screen name YES (~14s),
			// custom emblem YES (default is NO, so LEFT at ~14.8s then A at ~15.1s).
			bool left = sec >= 14.75 && sec < 14.86;
			bool start = sec >= 18.0 && sec < 18.11;
			bool a = (sec >= 10.9 && sec < 11.01) || (sec >= 13.0 && sec < 13.11) ||
				(sec >= 14.0 && sec < 14.11) || (sec >= 15.12 && sec < 15.23) ||
				(sec >= 18.8 && sec < 18.91) ||
				(sec >= 21.9 && sec < 22.01) ||
				(sec >= 23.2 && sec < 148.0 && ((sec - 23.2) % 1.0) < 0.11);
			if (down != _wfcAutoDown)
			{
				_wfcAutoDown = down;
				WfcLog("autodrive DOWN=" + down + " sec=" + sec.ToString("0.00"));
				PressButton(0, 5, down); // libretro DOWN
			}
			if (a != _wfcAutoA)
			{
				_wfcAutoA = a;
				WfcLog("autodrive A=" + a + " sec=" + sec.ToString("0.00"));
				PressButton(0, 8, a); // libretro A
			}
			if (left != _wfcAutoLeft)
			{
				_wfcAutoLeft = left;
				WfcLog("autodrive LEFT=" + left + " sec=" + sec.ToString("0.00"));
				PressButton(0, 6, left); // libretro LEFT
			}
			if (start != _wfcAutoStart)
			{
				_wfcAutoStart = start;
				WfcLog("autodrive START=" + start + " sec=" + sec.ToString("0.00"));
				PressButton(0, 3, start); // libretro START (exit emblem editor)
			}
			if (sec >= 150.0 && _wfcAutoTimer != null)
			{
				_wfcAutoTimer.Stop();
				_wfcAutoTimer.Dispose();
				_wfcAutoTimer = null;
			}
		};
		_wfcAutoTimer.Start();
	}

	/// <summary>稳定、路径安全的 profile 键；颜色名/大小写不会改变同一身份。</summary>
	private static string WfcProfileKey(string profile)
	{
		string p = (profile ?? "").Trim().ToLowerInvariant();
		if (p.Length == 0) p = "default";
		StringBuilder sb = new StringBuilder();
		foreach (char c in p)
		{
			sb.Append(((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '_') ? c : '_');
		}
		string safe = sb.ToString();
		if (safe.Length > 28) safe = safe.Substring(0, 28);
		using (SHA256 sha = SHA256.Create())
		{
			byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(p));
			string suffix = BitConverter.ToString(h, 0, 4).Replace("-", "").ToLowerInvariant();
			return safe + "-" + suffix;
		}
	}

	private static string WfcDnsAddress(string requested)
	{
		string v = (requested ?? "").Trim();
		if (v.Length == 0) return "178.62.43.212"; // 默认 Kaeru WFC
		switch (v.ToLowerInvariant())
		{
			case "kaeru": return "178.62.43.212";
			case "wiimmfi": return "95.217.77.181";
			case "altwfc": return "172.104.88.237";
		}
		System.Net.IPAddress parsed;
		if (System.Net.IPAddress.TryParse(v, out parsed)) return parsed.ToString();
		WfcLog("invalid dns '" + v + "', falling back to Kaeru");
		return "178.62.43.212";
	}

	private string WfcProfileRoot()
	{
		return Path.Combine(StorageLayout.BaseDir, "wfc-profiles", WfcProfileKey(_wfcProfile));
	}

	/// <summary>
	/// 把公共 NDS BIOS 作为模板复制到 profile，但不复制 wfcsettings.bin：
	/// 后者含有 WFC ID/配置，复制会让两个实例共用一台“DS”。让核心按独立 MAC 生成自己的。
	/// </summary>
	private string PrepareWfcSystemDirectory(string baseBiosDir)
	{
		string root = WfcProfileRoot();
		string bios = Path.Combine(root, "bios");
		string marker = Path.Combine(root, "profile.ready");
		try
		{
			if (!File.Exists(marker))
			{
				Directory.CreateDirectory(bios);
				if (!string.IsNullOrEmpty(baseBiosDir) && Directory.Exists(baseBiosDir))
				{
					foreach (string d in Directory.GetDirectories(baseBiosDir, "*", SearchOption.AllDirectories))
					{
						Directory.CreateDirectory(Path.Combine(bios, d.Substring(baseBiosDir.Length).TrimStart('\\')));
					}
					foreach (string f in Directory.GetFiles(baseBiosDir, "*", SearchOption.AllDirectories))
					{
						if (string.Equals(Path.GetFileName(f), "wfcsettings.bin", StringComparison.OrdinalIgnoreCase))
							continue;
						string to = Path.Combine(bios, f.Substring(baseBiosDir.Length).TrimStart('\\'));
						Directory.CreateDirectory(Path.GetDirectoryName(to));
						File.Copy(f, to, true);
					}
				}
				File.WriteAllText(marker, "RetroTool NDS WFC profile v1\r\n", Encoding.UTF8);
			}
		}
		catch (Exception ex)
		{
			WfcLog("profile system dir setup failed: " + ex.Message);
		}
		return bios;
	}

	/// <summary>WFC 选项必须在核心 Init 前下发，且优先于用户保存的专业选项。</summary>
	private void ApplyWfcCoreOptions(LibretroCore core)
	{
		if (core == null || _ndsLinkRole != 0 || string.IsNullOrEmpty(_wfcProfile)) return;
		string dns = WfcDnsAddress(_wfcDns);
		core.SetCoreOption("melonds_network_mode", "indirect");
		core.SetCoreOption("melonds_firmware_wfc_dns", dns);
		core.SetCoreOption("melonds_mac_address_mode", "from-username");
		core.SetCoreOption("melonds_firmware_username", "guess_username");
		WfcLog("options key=" + WfcProfileKey(_wfcProfile) + " network=indirect dns=" + dns +
			" mac=from-username username=WFC-" + WfcProfileKey(_wfcProfile));
	}

	/// <summary>把前端 NDS 单机/联机设置翻成 melonDS DS 的实际选项键。linkMode 只额外加联机必需项。</summary>
	private void ApplyNdsCoreOptions(bool linkMode)
	{
		if (_core == null) return;
		if (!linkMode) ApplyWfcCoreOptions(_core);
		if (linkMode)
		{
			/* 2026-12-20 晚（恢复 11-28 稳定组合）：联机只下发当时那组“联机必需项”，其余用核心默认值。
			   当日上午“取消核心选择”把单机选项映射（触摸/主机模式/音频位深…）也套到了联机；
			   而 11-28 用户确认稳定的 ttver1 前端（exe 01CE4965，源码在 C:\dev\_backup-good-4kfix-20261128_1215）
			   link 分支就只有下面这几项。保持这一组不变，不把单机侧的新映射变量带进联机路径。 */
			_core.SetCoreOption("melonds_number_of_screen_layouts", "2");
			_core.SetCoreOption("melonds_screen_layout1", "top-bottom");
			_core.SetCoreOption("melonds_screen_layout2", "top-bottom");
			_core.SetCoreOption("melonds_screen_gap", Math.Max(0, _ndsScreenGap).ToString());
			// 两台模拟 DS 必须是不同的 MAC（否则无线握手会把对方当成自己）
			_core.SetCoreOption("melonds_mac_address_mode", "from-username");
			_core.SetCoreOption("melonds_firmware_username", "guess_username");
			_core.SetCoreOption("melonds_boot_mode", _ndsBootDirectly ? "direct" : "native");
			_core.SetCoreOption("melonds_audio_interpolation", "cubic");
			// DS 真机没有光标：新核心默认 "Until Timeout" 会在下屏留一个白点，关掉（触摸本身不受影响）。
			_core.SetCoreOption("melonds_show_cursor", "disabled");
			return;
		}
		string layout = NdsCoreLayout(_ndsLayout);
		_core.SetCoreOption("melonds_number_of_screen_layouts", "2");
		_core.SetCoreOption("melonds_screen_layout1", layout);
		_core.SetCoreOption("melonds_screen_layout2", layout);
		/* 屏幕间距/转轴由前端绘制（NdsSplitRects）；核心层间距必须 0，否则帧高会含间隙再被对半切。 */
		_core.SetCoreOption("melonds_screen_gap", "0");
		_core.SetCoreOption("melonds_touch_mode", NdsCoreTouch(_ndsTouchMode));
		_core.SetCoreOption("melonds_console_mode", NdsCoreConsole(_ndsConsoleMode));
		_core.SetCoreOption("melonds_boot_mode", _ndsBootDirectly ? "direct" : "native");
		_core.SetCoreOption("melonds_show_cursor", "disabled");
		string interp = Environment.GetEnvironmentVariable("RETROTOOL_NDS_AUDIO_INTERP");
		if (string.IsNullOrEmpty(interp)) interp = _ndsAudioInterp;
		_core.SetCoreOption("melonds_audio_interpolation", NdsCoreInterpolation(interp));
		_core.SetCoreOption("melonds_audio_bitdepth",
			NdsCoreBitDepth(Environment.GetEnvironmentVariable("RETROTOOL_NDS_AUDIO_BITS")));
	}

	private void ApplyPlatformOptions()
	{
		PrepareControllerAudio();
		if (_core == null)
		{
			return;
		}
		_core.SetCoreOption("mgba_use_bios", "ON");
		_core.SetCoreOption("mgba_skip_bios", _bootAnimation ? "OFF" : "ON");
		if (_platform == RetroPlatform.Xbox)
		{
			/* HDD 在 saves\MICROSOFT_XBOX\hdd\：用核心选项下发绝对路径，不复制进 cores\。
			   必须在这里设——ApplyLinkOptions() 刚 ClearCoreOptions() 过，EnsureCore 里设的已被清掉。 */
			string xboxHdd = XboxHdd.Resolve();
			if (!string.IsNullOrEmpty(xboxHdd))
			{
				_core.SetCoreOption("xemu_hdd_path", xboxHdd);
			}
		}
		if (_platform == RetroPlatform.PS3)
		{
			/* 同 EnsureCore：每次载入前都确保拒绝 Vulkan（走软件呈现）。 */
			_core.RejectVulkan = true;
		}
		if (_platform == RetroPlatform.Pce || _platform == RetroPlatform.PceCd)
		{
			/* PCE 的 6 键手柄（Avenue Pad 6）：核心默认是 2 Buttons，III~VI 只在这时
			   才进游戏。用户若在“专业核心选项”里改过，尊重用户设置。 */
			Dictionary<string, string> savedPce =
				CoreOptionStore.Load(PlatformRegistry.TabIdFor(_platform));
			if (!savedPce.ContainsKey("pce_default_joypad_type_p1"))
			{
				_core.SetCoreOption("pce_default_joypad_type_p1", "6 Buttons");
			}
			if (!savedPce.ContainsKey("pce_default_joypad_type_p2"))
			{
				_core.SetCoreOption("pce_default_joypad_type_p2", "6 Buttons");
			}
		}
		if (_platform == RetroPlatform.ThreeDo)
		{
			/* 3DO 原生 2P：Opera 默认 Active Devices=1（只认一个手柄），前端默认开到 2；
			   用户在“专业核心选项”改过就尊重用户。文档提醒部分游戏在 >1 设备时不响应输入，
			   遇到时把该项改回 1。 */
			Dictionary<string, string> saved3do =
				CoreOptionStore.Load(PlatformRegistry.TabIdFor(_platform));
			/* 新版 Opera 的 BIOS 是核心选项 opera_bios，默认值是内置 Opera Boot；
			   装了原版 BIOS 后必须显式选文件名，否则核心一直用内置 Boot（2026-12-15 实测）。 */
			if (!saved3do.ContainsKey("opera_bios"))
			{
				string bioDir = StorageLayout.BiosDir("3do");
				string[] bioNames = { "panafz10.bin", "panafz1.bin", "panafz10e-anvil.bin",
					"goldstar.bin", "sanyotry.bin", "3do_arcade_saot.bin" };
				foreach (string bioName in bioNames)
				{
					if (File.Exists(Path.Combine(bioDir, bioName)))
					{
						_core.SetCoreOption("opera_bios", bioName);
						break;
					}
				}
			}
			if (!saved3do.ContainsKey("opera_font"))
			{
				string fontDir = StorageLayout.BiosDir("3do");
				if (File.Exists(Path.Combine(fontDir, "panafz1-kanji.bin")))
					_core.SetCoreOption("opera_font", "panafz1-kanji.bin");
				else if (File.Exists(Path.Combine(fontDir, "panafz10ja-anvil-kanji.bin")))
					_core.SetCoreOption("opera_font", "panafz10ja-anvil-kanji.bin");
			}
			if (!saved3do.ContainsKey("opera_active_devices"))
			{
				_core.SetCoreOption("opera_active_devices", "2");
			}
		}
		if (_platform == RetroPlatform.PSV)
		{
			string pkgMode = Environment.GetEnvironmentVariable("RETROTOOL_VITA_PKG_MODE");
			if (!string.IsNullOrEmpty(pkgMode)) _core.SetCoreOption("vita3k_pkg_mode", pkgMode);
			string vitaRenderer = Environment.GetEnvironmentVariable("RETROTOOL_VITA_RENDERER");
			if (!string.IsNullOrEmpty(vitaRenderer)) _core.SetCoreOption("vita3k_backend_renderer", vitaRenderer);
			else if (!CoreOptionStore.Load(PlatformRegistry.TabIdFor(_platform)).ContainsKey("vita3k_backend_renderer"))
			{
				/* 2026-12-01 起默认 Vulkan：颜色与丢设备两个问题都已修好，
				   2×（1440×816）~59fps、4×（2880×1632）~59.6fps；
				   OpenGL 2× 复杂场景只有 ~50fps。RETROTOOL_VULKAN=0 强制回 OpenGL。 */
				_core.SetCoreOption("vita3k_backend_renderer",
					Environment.GetEnvironmentVariable("RETROTOOL_VULKAN") == "0" ? "OpenGL" : "Vulkan");
			}
			string vitaRes = Environment.GetEnvironmentVariable("RETROTOOL_VITA_RES");
			if (!string.IsNullOrEmpty(vitaRes))
			{
				_core.SetCoreOption("vita3k_resolution_multiplier", vitaRes);
			}
			if (Environment.GetEnvironmentVariable("RETROTOOL_VITA_REJECT_VK") == "1") _core.RejectVulkan = true;
			string vitaMem = Environment.GetEnvironmentVariable("RETROTOOL_VITA_MEMMAP");
			if (!string.IsNullOrEmpty(vitaMem)) _core.SetCoreOption("vita3k_memory_mapping", vitaMem);
			if (Environment.GetEnvironmentVariable("RETROTOOL_VITA_DISABLE_SYNC") == "1")
			{
				_core.SetCoreOption("vita3k_disable_surface_sync", "enabled");
			}

			if (!CoreOptionStore.Load(PlatformRegistry.TabIdFor(_platform)).ContainsKey("vita3k_compile_overlay"))
			{
				/* 关掉左下角的 “N shaders” 编译提示（不影响编译，只是不显示浮层） */
				_core.SetCoreOption("vita3k_compile_overlay", "disabled");
			}
			if (!CoreOptionStore.Load(PlatformRegistry.TabIdFor(_platform)).ContainsKey("vita3k_resolution_multiplier")
				&& string.IsNullOrEmpty(vitaRes))
			{
				/* 2x + external-host + 关 surface sync：60s 实测 59.8fps / 17.2ms / 0 click */
				_core.SetCoreOption("vita3k_resolution_multiplier", "2");
			}
			if (!CoreOptionStore.Load(PlatformRegistry.TabIdFor(_platform)).ContainsKey("vita3k_memory_mapping")
				&& string.IsNullOrEmpty(vitaMem))
			{
				_core.SetCoreOption("vita3k_memory_mapping", "external-host");
			}
			string vitaHigh = Environment.GetEnvironmentVariable("RETROTOOL_VITA_HIGHACC");
			if (!string.IsNullOrEmpty(vitaHigh)) _core.SetCoreOption("vita3k_high_accuracy", vitaHigh == "1" ? "enabled" : "disabled");
			string vitaSync = Environment.GetEnvironmentVariable("RETROTOOL_VITA_SYNC");
			if (vitaSync == "1") _core.SetCoreOption("vita3k_disable_surface_sync", "enabled");
			else if (vitaSync == "0") _core.SetCoreOption("vita3k_disable_surface_sync", "disabled");
		}
		if (_platform == RetroPlatform.WiiU)
		{
			/* 密钥库 bios\key\keys.txt → Cemu 的 bios\Cemu\keys.txt（每次载入前同步）。 */
			WiiUKeyLibrary.SyncToCemu();
			/* 屏幕布局：只留一个槽，由前端决定电视/PAD 怎么出。
			   Both 与 Dual 都让核心输出 “Both (Full)” 合帧（电视 1:1 在左、PAD 854×480 在右），
			   前端单窗口时再上下重新合成，双窗口时直接裁成两块。 */
			_core.SetCoreOption("cemu_number_of_screen_layouts", "1");
			_core.SetCoreOption("cemu_screen_layout1", WiiUCoreLayoutName(_wiiuView));
			/* 组合键（默认 L+R+L2+R2+L3+R3）在游戏里会顺手触发换布局，前端有菜单，关掉。 */
			_core.SetCoreOption("cemu_next_screen_layout_button", "Disabled");
			/* 6 轴：核心只有这个选项打开时才会来要 sensor 接口。
			   手柄可能晚连，所以不再用“载入时能不能读到”来决定。 */
			_core.SetCoreOption("cemu_gamepad_motion", "enabled");
			/* GamePad 麦克风：核心只在游戏 MICOpen 后才来取数，这里先告诉它前端用哪个源。 */
			_core.MicrophoneSource = ParseMicSource(_micSource);
			/* 调试开关：RETROTOOL_WIIU_xxx 环境变量，方便逐项量性能（正式默认值不变）。 */
			ApplyEnvCoreOption("RETROTOOL_WIIU_AUDIO_THREAD", "cemu_audio_thread", "enabled", "disabled");
			ApplyEnvCoreOption("RETROTOOL_WIIU_DRAWDONE", "cemu_gx2drawdone_sync", "enabled", "disabled");
			ApplyEnvCoreOption("RETROTOOL_WIIU_LOG_AUDIO", "cemu_log_audio", "enabled", "disabled");
			string env = Environment.GetEnvironmentVariable("RETROTOOL_WIIU_QUANTUM");
			if (!string.IsNullOrEmpty(env)) _core.SetCoreOption("cemu_thread_quantum", env);
			env = Environment.GetEnvironmentVariable("RETROTOOL_WIIU_AUDIO_CHANNELS");
			if (!string.IsNullOrEmpty(env)) _core.SetCoreOption("cemu_audio_channels", env);
			env = Environment.GetEnvironmentVariable("RETROTOOL_WIIU_LAYOUT");
			if (!string.IsNullOrEmpty(env))
			{
				/* 诊断/测试：只留一个布局，直接看 GamePad / Side by Side 等画面。 */
				_core.SetCoreOption("cemu_number_of_screen_layouts", "1");
				_core.SetCoreOption("cemu_screen_layout1", env);
			}
			env = Environment.GetEnvironmentVariable("RETROTOOL_WIIU_GAMEPAD_MOTION");
			if (!string.IsNullOrEmpty(env))
			{
				_core.SetCoreOption("cemu_gamepad_motion", env == "0" ? "disabled" : "enabled");
			}
		}
		if (_platform == RetroPlatform.NDS)
		{
			/* 固定核心就是 melonDS DS：单机与联机都下发新核心的实际选项键。 */
			ApplyNdsCoreOptions(_core.NetpacketSupported && _ndsLinkRole > 0);
			return;
		}
		if (_platform == RetroPlatform.ThreeDS)
		{
			_core.SetCoreOption("citra_render_3d", string.IsNullOrEmpty(_3dMode) ? "off" : _3dMode);
			_core.SetCoreOption("citra_factor_3d", _3dFactor.ToString());
			_core.SetCoreOption("citra_layout_option", "default");
			_core.SetCoreOption("citra_resolution_factor", "1");
			_core.SetCoreOption("citra_enable_motion", _motion3d ? "enabled" : "disabled");
			_core.SetCoreOption("citra_motion_sensitivity", "100");
			_core.SetMotion(0f, -1f, 0f, 0f, 0f, 0f);
			_core.MicrophoneSource = ParseMicSource(_micSource);
			_core.CameraImagePath = _camImage;
			_core.SetCoreOption("citra_swap_screen", "false");
		}
		if (_platform == RetroPlatform.SS)
		{
			/* Beetle Saturn：区域/卡带按 SS 页设置；自动设 RTC；整盘缓存能减少读盘停顿。
			   值取自核心的选项表（auto/jp/na/eu/kr/tw/as/br/la；none/backup/extram1/extram4…）。 */
			_core.SetCoreOption("beetle_saturn_region", string.IsNullOrEmpty(_ssRegion) ? "auto" : _ssRegion);
			_core.SetCoreOption("beetle_saturn_cart", string.IsNullOrEmpty(_ssCart) ? "auto" : _ssCart);
			_core.SetCoreOption("beetle_saturn_autortc", "enabled");
			_core.SetCoreOption("beetle_saturn_cdimagecache", "enabled");
			_core.SetCoreOption("beetle_saturn_midsync", "disabled");
			_core.SetCoreOption("beetle_saturn_horizontal_overscan", "0");
			_core.SetCoreOption("beetle_saturn_save_method", "Libretro");
			return;
		}
		if (_platform == RetroPlatform.PS)
		{
			/* Beetle PSX 按区域选 BIOS（scph5500/5501/5502）；区域错了日版盘会进 CD PLAYER。
			   PCSX/SwanStation 不需要（PCSX 自带区域处理，SwanStation 已关区域检查）。 */
			if (!string.IsNullOrEmpty(_psRegionHint) && _activeCorePath != null &&
				Path.GetFileName(_activeCorePath).IndexOf("mednafen_psx", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				_core.SetCoreOption("beetle_psx_region", _psRegionHint);
			}
			/* PCSX-ReARMed 用核心默认；强行开 frameskip/线程渲染反而会掉到 40fps。 */
			if (_activeCorePath != null &&
				Path.GetFileName(_activeCorePath).IndexOf("swanstation", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				/* SwanStation 的 BIOS 选项是文件名；GPU 必须软件渲染，否则 D3D11 黑屏。 */
				_core.SetCoreOption("swanstation_BIOS_PathNTSCJ", "scph5500.bin");
				_core.SetCoreOption("swanstation_BIOS_PathNTSCU", "scph5501.bin");
				_core.SetCoreOption("swanstation_BIOS_PathPAL", "scph5502.bin");
				_core.SetCoreOption("swanstation_GPU_Renderer", "Software");
				_core.SetCoreOption("swanstation_GPU_UseThread", "Disabled");
				_core.SetCoreOption("swanstation_GPU_PGXPEnable", "Disabled");
				_core.SetCoreOption("swanstation_GPU_WidescreenHack", "Disabled");
				_core.SetCoreOption("swanstation_BIOS_PatchFastBoot", "Enabled");
				_core.SetCoreOption("swanstation_Console_Region", "NTSC-J");
				_core.SetCoreOption("swanstation_CDROM_RegionCheck", "Disabled");
			}
			/* Silent Hill 在 Beetle PSX 上开 PGXP/widescreen 会卡教堂/西比尔过场；
			   PS1 默认关掉这两个增强，优先兼容性。 */
			if (_activeCorePath != null &&
				Path.GetFileName(_activeCorePath).IndexOf("mednafen_psx", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				_core.SetCoreOption("beetle_psx_pgxp_mode", "disabled");
				_core.SetCoreOption("beetle_psx_widescreen_hack", "disabled");
			}
			if (_activeCorePath != null &&
				Path.GetFileName(_activeCorePath).IndexOf("pcsx_rearmed", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				/* PCSX 的记忆卡走核心自己的共享卡；前端负责把文件放到 SaveDirectory。 */
				_core.SetCoreOption("pcsx_rearmed_memcard1", "libretro");
				_core.SetCoreOption("pcsx_rearmed_vibration", _rumbleEnabled ? "enabled" : "disabled");
			}
			return;
		}
		if (_platform == RetroPlatform.FC)
		{
			/* Mesen 的 FDS 默认不自动插盘：打开自动插 Disk 1 Side A，省得用户先按菜单；
			   多面/换盘游戏仍需要磁盘控制（当前前端未接）。 */
			_core.SetCoreOption("mesen_fdsautoinsertdisk", "On");
			_core.SetCoreOption("mesen_fdsfastforwardload", "On");
		}
		if (_platform == RetroPlatform.PSP)
		{
			/* PPSSPP 的选项不能省：核心拿不到 ppsspp_internal_resolution 时内部值是 0，
			   AV 变成 0x0，GPU 按 0 尺寸建，启动直接卡在 Booting。
			   其余几项把核心默认的“为兼容性牺牲手感/画面”关掉，保持真机 480×272。 */
			_core.SetCoreOption("ppsspp_cpu_core", string.IsNullOrEmpty(_pspCpuCore) ? "JIT" : _pspCpuCore);
			_core.SetCoreOption("ppsspp_internal_resolution", string.IsNullOrEmpty(_pspResolution) ? "480x272" : _pspResolution);
			_core.SetCoreOption("ppsspp_backend", "opengl");
			_core.SetCoreOption("ppsspp_cropto16x9", "disabled");
			_core.SetCoreOption("ppsspp_frameskip", "disabled");
			_core.SetCoreOption("ppsspp_auto_frameskip", _pspAutoFrameSkip ? "enabled" : "disabled");
			/* 战神：斯巴达之魂等游戏在 Fast Memory 开启时会崩溃；给 PSP 页一个开关。 */
			_core.SetCoreOption("ppsspp_fast_memory", _pspFastMemory ? "enabled" : "disabled");
			/* 战神这类 30fps 游戏：补帧到 60Hz，否则前端按 60 排帧会出现 60ms 级长帧。 */
			_core.SetCoreOption("ppsspp_frame_duplication", _pspFrameDup ? "enabled" : "disabled");
			_core.SetCoreOption("ppsspp_software_rendering", "disabled");
			return;
		}
		if (_platform == RetroPlatform.N64)
		{
			/* N64：软件渲染（Angrylion）——精确、无 GL 依赖。
			   GLideN64/ParaLLEl-RDP 需要 retro_load_game 阶段就有 GL/Vulkan 上下文，
			   本版前端做不到（上下文在第一次 Run 才建），先固定软件渲染。
			   两个核心的选项键不同，按实际 dll 判断。 */
			if (_activeCorePath != null &&
				Path.GetFileName(_activeCorePath).IndexOf("parallel_n64", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				_core.SetCoreOption("parallel-n64-gfxplugin", "angrylion");
				_core.SetCoreOption("parallel-n64-rspplugin", "auto");
			}
			else
			{
				_core.SetCoreOption("mupen64plus-rdp-plugin", "angrylion");
			}
		}
		if (_platform == RetroPlatform.GameCube || _platform == RetroPlatform.Wii)
		{
			/* Dolphin：硬件渲染 + 1x 内部分辨率 + 强制 4:3（Wii 的宽屏由核心选项控制）。
			   需要 cores\NINTENDO_GAMECUBE\bios\dolphin-emu\Sys\（Dolphin 的 Data/Sys）。 */
			_core.SetCoreOption("dolphin_renderer", "Hardware");
			_core.SetCoreOption("dolphin_efb_scale", "1");
			_core.SetCoreOption("dolphin_aspect_ratio", "2");
			if (_platform == RetroPlatform.Wii)
			{
				/* 红外指针用鼠标（0=右摇杆相对、1=右摇杆绝对、2=鼠标）；
				   前端把鼠标位置当 RETRO_DEVICE_POINTER 喂给 Dolphin。 */
				_core.SetCoreOption("dolphin_ir_mode", "2");
			}
		}
		if (_platform == RetroPlatform.PS2)
		{
			/* PCSX2：默认 OpenGL（GlHost 提供 3.3+ 上下文）；BIOS 用 pcsx2_bios 显式指定，
			   否则核心在某些情况下会报“找不到有效 BIOS”。 */
			_core.SetCoreOption("pcsx2_renderer", "OpenGL");
			string biosDir = StorageLayout.BiosDir("ps2");
			string[] names = { "scph39001.bin", "scph50003.bin", "scph10000.bin" };
			foreach (string name in names)
			{
				if (File.Exists(Path.Combine(biosDir, name)))
				{
					_core.SetCoreOption("pcsx2_bios", name);
					break;
				}
			}
			_core.SetCoreOption("pcsx2_fastboot", "enabled");
			_core.SetCoreOption("pcsx2_fastcdvd", "disabled");
			_core.SetCoreOption("pcsx2_shared_memory_cards", "enabled");
			_core.SetCoreOption("pcsx2_mtvu", "enabled");
		}
		if (_platform == RetroPlatform.Xbox)
		{
			/* xemu：Vulkan 是默认，但本前端只提供 OpenGL 上下文；4:3 + 1x 内部分辨率。 */
			_core.SetCoreOption("xemu_renderer", "opengl");
			_core.SetCoreOption("xemu_video_aspect", "4:3");
			_core.SetCoreOption("xemu_surface_scale", "1");
			_core.SetCoreOption("xemu_memory", "64");
		}
		if (_platform == RetroPlatform.Dreamcast)
		{
			/* Flycast：有 BIOS 用真 BIOS，没有就用 HLE（能跑 homebrew/部分游戏）。 */
			bool hasBios = File.Exists(CoreRegistry.BiosPath("dc", "dc_boot.bin")) &&
				File.Exists(CoreRegistry.BiosPath("dc", "dc_flash.bin"));
			_core.SetCoreOption("reicast_hle_bios", hasBios ? "disabled" : "enabled");
			_core.SetCoreOption("reicast_device_port1_slot1", "VMU");
			if (Environment.GetEnvironmentVariable("RETROTOOL_DC_MINOPT") != "1")
			{
			_core.SetCoreOption("reicast_region", "USA");
			_core.SetCoreOption("reicast_cable_type", "TV (Composite)");
			_core.SetCoreOption("reicast_broadcast", "NTSC");
			_core.SetCoreOption("reicast_internal_resolution", "640x480");
			/* Flycast 的 30fps 游戏（RE:CV 过 BIOS 后）一次 retro_run 推进 2 个 vblank。
			   打开“检测帧率变化”，核心会用 SET_SYSTEM_AV_INFO 把 fps 报成 29.97，
			   RunLoop 据此重新排帧；否则前端按 60Hz 调用会让游戏/音频 2 倍速。 */
			_core.SetCoreOption("reicast_detect_vsync_swap_interval", "enabled");
			}
			string dcOpts = Environment.GetEnvironmentVariable("RETROTOOL_DC_OPT");
			if (!string.IsNullOrEmpty(dcOpts))
			{
				foreach (string kv in dcOpts.Split(';'))
				{
					int eq = kv.IndexOf('=');
					if (eq > 0) _core.SetCoreOption(kv.Substring(0, eq).Trim(), kv.Substring(eq + 1).Trim());
				}
			}
		}
		if (Platforms.IsGbFamily(_platform))
		{
			_core.SetCoreOption("mgba_gb_model", GbDisplay.ResolveModel(_gbModelChoice, _platform));
			_core.SetCoreOption("mgba_sgb_borders", _sgbBorders ? "ON" : "OFF");
			string text = (string.IsNullOrEmpty(_gbPalette) ? "Grayscale" : _gbPalette);
			if (GbDisplay.IsKnownPalette(text))
			{
				_core.SetCoreOption("mgba_gb_colors", text);
			}
		}
	}

	/// <summary>PS1 两个手柄口各选一张卡：PCSX/Swan 用 shared 文件，Beetle 用 SaveRAM（只口1）。</summary>
	private void PreparePsCardFiles()
	{
		string root = StorageLayout.PlatformSaveRoot(RetroPlatform.PS);
		MemoryCardManager.Ensure(_psMemoryCardPath);
		if (string.IsNullOrEmpty(_psCard2Path)) _psCard2Path = Path.Combine(root, "memorycard2.mcd");
		MemoryCardManager.Ensure(_psCard2Path);
		string core = _activeCorePath == null ? "" : Path.GetFileName(_activeCorePath).ToLowerInvariant();
		if (core.Contains("pcsx"))
		{
			File.Copy(_psMemoryCardPath, Path.Combine(root, "pcsx-card1.mcd"), true);
			File.Copy(_psCard2Path, Path.Combine(root, "pcsx-card2.mcd"), true);
			_sramPath = null;
		}
		else if (core.Contains("swanstation"))
		{
			File.Copy(_psMemoryCardPath, Path.Combine(root, "duckstation_shared_card_1.mcd"), true);
			File.Copy(_psCard2Path, Path.Combine(root, "duckstation_shared_card_2.mcd"), true);
			_sramPath = null;
		}
		else
		{
			/* Beetle PSX：libretro 模式只有口1 的 SaveRAM；口2 暂不支持。 */
			_sramPath = _psMemoryCardPath;
		}
	}

	private void CopyBackPsCards()
	{
		string root = StorageLayout.PlatformSaveRoot(RetroPlatform.PS);
		string core = _activeCorePath == null ? "" : Path.GetFileName(_activeCorePath).ToLowerInvariant();
		try
		{
			if (core.Contains("pcsx"))
			{
				string a = Path.Combine(root, "pcsx-card1.mcd");
				string b = Path.Combine(root, "pcsx-card2.mcd");
				if (File.Exists(a)) File.Copy(a, _psMemoryCardPath, true);
				if (File.Exists(b)) File.Copy(b, _psCard2Path, true);
			}
			else if (core.Contains("swanstation"))
			{
				string a = Path.Combine(root, "duckstation_shared_card_1.mcd");
				string b = Path.Combine(root, "duckstation_shared_card_2.mcd");
				if (File.Exists(a)) File.Copy(a, _psMemoryCardPath, true);
				if (File.Exists(b)) File.Copy(b, _psCard2Path, true);
			}
		}
		catch { }
	}

	/// <summary>PCSX2 只认 cores\SONY_PLAYSTATION_2\bios\pcsx2\memcards\Mcd00x.ps2；
	/// 前端把全局卡（saves\SONY_PLAYSTATION_2\memorycard1/2.ps2）在载入前复制过去，退出时复制回来。</summary>
	private static string Ps2MemcardDir()
	{
		return Path.Combine(StorageLayout.BiosDir("ps2"), "pcsx2", "memcards");
	}

	private void PreparePs2CardFiles()
	{
		string dir = StorageLayout.PlatformSaveRoot(RetroPlatform.PS2);
		Directory.CreateDirectory(dir);
		if (string.IsNullOrEmpty(_ps2Card1)) _ps2Card1 = Path.Combine(dir, "memorycard1.ps2");
		if (string.IsNullOrEmpty(_ps2Card2)) _ps2Card2 = Path.Combine(dir, "memorycard2.ps2");
		EnsurePs2Card(_ps2Card1, Path.Combine(Ps2MemcardDir(), "Mcd001.ps2"));
		EnsurePs2Card(_ps2Card2, Path.Combine(Ps2MemcardDir(), "Mcd002.ps2"));
		CardUsage.Mark(_ps2Card1, "PCSX2 核心");
		CardUsage.Mark(_ps2Card2, "PCSX2 核心");
		try
		{
			Directory.CreateDirectory(Ps2MemcardDir());
			File.Copy(_ps2Card1, Path.Combine(Ps2MemcardDir(), "Mcd001.ps2"), true);
			File.Copy(_ps2Card2, Path.Combine(Ps2MemcardDir(), "Mcd002.ps2"), true);
		}
		catch { }
	}

	private static void EnsurePs2Card(string global, string core)
	{
		try
		{
			if (File.Exists(global) && new FileInfo(global).Length >= Ps2Card.Data8Mb && Ps2CardFormatted(global)) return;
			Directory.CreateDirectory(Path.GetDirectoryName(global));
			if (File.Exists(core) && new FileInfo(core).Length >= Ps2Card.Data8Mb && Ps2CardFormatted(core))
			{
				/* 第一次接管：把 PCSX2 原来写在 core 目录里的卡迁到 saves\ 下。 */
				File.Copy(core, global, true);
				return;
			}
			File.WriteAllBytes(global, Ps2Card.BuildBlank(Ps2Card.Data8Mb, true));
		}
		catch { }
	}

	private static bool Ps2CardFormatted(string path)
	{
		try
		{
			using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
			{
				byte[] head = new byte[Ps2Card.Magic.Length];
				if (fs.Read(head, 0, head.Length) < head.Length) return false;
				for (int i = 0; i < head.Length; i++) if (head[i] != Ps2Card.Magic[i]) return false;
				return true;
			}
		}
		catch
		{
			return false;
		}
	}

	private void CopyBackPs2Cards()
	{
		try
		{
			string a = Path.Combine(Ps2MemcardDir(), "Mcd001.ps2");
			string b = Path.Combine(Ps2MemcardDir(), "Mcd002.ps2");
			if (File.Exists(a) && !string.IsNullOrEmpty(_ps2Card1)) File.Copy(a, _ps2Card1, true);
			if (File.Exists(b) && !string.IsNullOrEmpty(_ps2Card2)) File.Copy(b, _ps2Card2, true);
		}
		catch { }
	}
	private void PreparePsMemoryCard(RetroPlatform platform, string gameName)
	{
		/* 每次载入游戏先清空“卡占用”登记，再按本次机种登记。 */
		CardUsage.Clear();
		if (platform == RetroPlatform.PS)
		{
			_psMemoryCardPath = StorageLayout.EnsureCard(platform, out bool _);
			CardUsage.Mark(_psMemoryCardPath, "PS1 核心");
		}
		if (platform == RetroPlatform.PS2)
		{
			PreparePs2CardFiles();
		}
		if (platform == RetroPlatform.Dreamcast)
		{
			string card = StorageLayout.CardPath(platform);
			if (!DcVmuTool.IsFormatted(card))
			{
				DcVmuTool.CreateBlank(card);
			}
			_psMemoryCardPath = card;
			CardUsage.Mark(card, "Flycast 核心（DC）");
			SyncDcCardToCore();
		}
	}

	/// <summary>工具 → 记忆卡管理器…（独立窗口，游戏运行中会以只读模式打开正在用的卡）。</summary>
	private void OpenMemoryCardManager()
	{
		string initial = null;
		try
		{
			if (_platform == RetroPlatform.PS) initial = _psMemoryCardPath;
			else if (_platform == RetroPlatform.Dreamcast) initial = StorageLayout.CardPath(RetroPlatform.Dreamcast);
			else if (_platform == RetroPlatform.PS2)
			{
				initial = string.IsNullOrEmpty(_ps2Card1)
					? Path.Combine(StorageLayout.PlatformSaveRoot(RetroPlatform.PS2), "memorycard1.ps2")
					: _ps2Card1;
			}
			else if (_platform == RetroPlatform.SS || _platform == RetroPlatform.PceCd) initial = _sramPath;
		}
		catch { }
		using (MemoryCardManagerForm form = new MemoryCardManagerForm(initial))
		{
			form.ShowDialog(this);
		}
	}

	/// <summary>把全局 VMU 卡复制到 Flycast 认的 system/dc/vmu_save_A1.bin。</summary>
	private static void SyncDcCardToCore()
	{
		try
		{
			string card = StorageLayout.CardPath(RetroPlatform.Dreamcast);
			string sys = Path.Combine(StorageLayout.BiosDir("dc"), "dc", "vmu_save_A1.bin");
			if (!File.Exists(card)) return;
			Directory.CreateDirectory(Path.GetDirectoryName(sys));
			File.Copy(card, sys, true);
		}
		catch
		{
		}
	}

	/// <summary>退出/存档时把 Flycast 写过的 VMU 同步回全局卡。</summary>
	private static void SyncDcCardFromCore()
	{
		try
		{
			string card = StorageLayout.CardPath(RetroPlatform.Dreamcast);
			string sys = Path.Combine(StorageLayout.BiosDir("dc"), "dc", "vmu_save_A1.bin");
			if (!File.Exists(sys) || new FileInfo(sys).Length != DcVmuTool.CardSize) return;
			Directory.CreateDirectory(Path.GetDirectoryName(card));
			if (!File.Exists(card) || !SameBytes(sys, card))
			{
				File.Copy(sys, card, true);
			}
		}
		catch
		{
		}
	}

	private static bool SameBytes(string a, string b)
	{
		try
		{
			byte[] x = File.ReadAllBytes(a), y = File.ReadAllBytes(b);
			if (x.Length != y.Length) return false;
			for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false;
			return true;
		}
		catch
		{
			return false;
		}
	}

	/// <summary>
	/// 载入前确定本次的存档文件：
	/// - 记忆卡机种（PS/SS/PCE CD）：整机一个卡文件；
	/// - PSP/3DS/NDS：核心自己管理目录；
	/// - 其它（电池/芯片）：游戏文件夹下 scan，多份有效存档让用户选，选中哪份就写回哪份。
	/// </summary>
	private void PrepareSaveSelection()
	{
		_sramPath = null;
		_rtcPath = null;
		string dir = SaveDirFor(_platform, _gameName);
		if (string.IsNullOrEmpty(dir)) dir = StorageLayout.GameSaveDir(_platform, _gameName);
		Directory.CreateDirectory(dir);

		if (StorageLayout.IsCardPlatform(_platform))
		{
			if (_platform == RetroPlatform.PS)
			{
				PreparePsCardFiles();
				return;
			}
			bool created;
			_sramPath = StorageLayout.EnsureCard(_platform, out created);
			CardUsage.Mark(_sramPath, Platforms.Name(_platform) + " 核心");
			return;
		}
		if (_platform == RetroPlatform.PSP || _platform == RetroPlatform.ThreeDS)
		{
			return;   // 整张 Memory Stick / Azahar user 目录，核心自己维护
		}
		if (_platform == RetroPlatform.NDS)
		{
			return;   // melonDS 自己写 <ROM>.sav，暂不支持多份切换
		}

		List<SaveCandidate> all = SaveFiles.Scan(_platform, dir);
		List<SaveCandidate> valid = new List<SaveCandidate>();
		List<SaveCandidate> invalid = new List<SaveCandidate>();
		foreach (SaveCandidate c in all)
		{
			if (c.Valid) valid.Add(c); else invalid.Add(c);
		}
		if (invalid.Count > 0)
		{
			StringBuilder sb = new StringBuilder("以下存档无法识别，本次已跳过（不会覆盖）：\r\n\r\n");
			foreach (SaveCandidate c in invalid)
			{
				sb.Append("存档 ").Append(c.Index).Append("：").Append(c.Name)
				  .Append("（").Append(c.InvalidReason).Append("）\r\n");
			}
			MessageBox.Show(sb.ToString(), "存档无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
		}
		SaveCandidate chosen = null;
		List<SaveCandidate> data = new List<SaveCandidate>();
		foreach (SaveCandidate c in valid) if (!c.Blank) data.Add(c);
		if (data.Count == 1)
		{
			chosen = data[0];
		}
		else if (data.Count > 1)
		{
			using (SavePickerForm picker = new SavePickerForm(_gameName, data))
			{
				if (picker.ShowDialog(this) == DialogResult.OK) chosen = picker.Selected;
			}
			if (chosen == null) chosen = data[0];
		}
		else if (valid.Count > 0)
		{
			/* 只有空存档（全 0/FF）：直接用第一份，写回这里。 */
			chosen = valid[0];
		}
		if (chosen != null)
		{
			_sramPath = chosen.Path;
		}
		else
		{
			/* 空目录或只有无效存档：新开 saveN.sav（不覆盖无效文件）。 */
			_sramPath = SaveFiles.DefaultPath(dir);
			/* 旧布局回退：saves\Native\<机种>\<游戏>\<游戏>.sav */
			string legacy = Path.Combine(StorageLayout.LegacyNativeDir(_platform, _gameName),
				SaveManager.Sanitize(_gameName) + LinkConfig.SaveSuffix(_linkMode) + ".sav");
			try
			{
				if (File.Exists(legacy) && !File.Exists(_sramPath))
				{
					File.Copy(legacy, _sramPath, false);
				}
			}
			catch { }
		}
		_rtcPath = SaveFiles.RtcPath(_sramPath);
	}

	private void SetupSram()
	{
		/* 存档文件已在 PrepareSaveSelection（LoadGame 之前）选定；这里只把内容灌进核心。 */
		LoadSram();
		StartNdsLinkIfNeeded();
	}
	/// <summary>
	/// NDS 本机双实例联机：只对 melonDS DS（支持 netpacket）生效。
	/// 端口约定：1P 绑 base、2P 绑 base+1，互相发；token 用来区分不同会话。
	/// </summary>
	private void ApplyLanDefaults()
	{
		/* 11-28 最终用户确认的稳定组合（exe 01CE4965 + core A3F6490E）里没有这个函数：
		 * 前端不碰 RETROTOOL_MP_RECV_TIMEOUT*，完全用核心默认的 base6/max12 + 入会预算 24ms/3s。
		 * 12-20 上午重建 exe 时把 11-28 源码里残留的 base4 又编了进去（手动 2P 会 “An error has occurred”），
		 * 后来 ttver2 的 25ms 默认也被用户否决。2026-12-20 晚恢复稳定路线：这里保持 no-op。
		 * 用户若显式设置环境变量，核心仍会读取（核心在第一次 MP 调用时 getenv，不是进程启动时缓存）。 */
	}

	private void StartNdsLinkIfNeeded()
	{
		if (_ndsLinkRole == 0 || _platform != RetroPlatform.NDS || _core == null || !_core.HasGame)
		{
			return;
		}
		DisableRewindForLink();
		ApplyLanDefaults();
		if (!_core.NetpacketSupported)
		{
			_titleInfo = "NDS 联机需要 melondsds_libretro.dll（当前核心不支持）";
			return;
		}
		// NDS 联机只对“我们自编译的 TT 核心”开放：它含 MP 收包等待可调（本机 8ms）
		// 和 ttver 版本标记；用户自己导入的原版核心不开放联机（可用单机）。
		if (_core.CoreVersion.IndexOf("ttver", StringComparison.OrdinalIgnoreCase) < 0)
		{
			_titleInfo = "NDS 联机只支持 RetroTool 自带核心（ttver）";
			NdsLinkLog("refused: core=" + _core.CoreVersion);
			if (!_smoke)
			{
				MessageBox.Show("NDS 联机只支持 RetroTool 随附的核心（版本号里带 ttver）。\r\n\r\n当前核心：" +
					_core.CoreName + " " + _core.CoreVersion +
					"\r\n\r\n请使用软件目录 cores\\melondsds_libretro.dll（随软件提供）；" +
					"自己导入的原版核心仍可用于单机 NDS，但不开放联机。", "NDS 联机",
					MessageBoxButtons.OK, MessageBoxIcon.Information);
			}
			return;
		}
		if (_ndsLinkTransport == null)
		{
			_ndsLinkTransport = new NdsLinkTransport();
			string bindAddress = string.IsNullOrEmpty(_ndsLinkPeer) ? null : "0.0.0.0";
			if (!_ndsLinkTransport.Start(_ndsLinkRole - 1, _ndsLinkPort, _ndsLinkToken, bindAddress, _ndsLinkPeer))
			{
				string reason = _ndsLinkTransport.LastError;
				_ndsLinkTransport.Dispose();
				_ndsLinkTransport = null;
				_titleInfo = "NDS 联机端口绑定失败：" + reason;
				if (!_smoke)
				{
					MessageBox.Show("NDS 联机端口绑定失败：" + reason + "\r\n\r\n端口：" + (_ndsLinkPort + _ndsLinkRole - 1) +
						"\r\n可能是同一台机器上已有另一个联机会话在用这个端口。", "NDS 联机",
						MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				}
				return;
			}
		}
		_core.NdsLink = _ndsLinkTransport;
		if (_core.StartNetpacket(_ndsLinkRole - 1))
		{
			EnsureLocalLinkStopEvent("Nds", _ndsLinkToken);
			// 帧同步暂时关闭：单边启动/对端掉线时会黑屏等待（实测见 3.3 §2.15.6），弊大于利。
			// 卡顿改由“缩短核心 MP 等待（8ms）+ 音频缓冲 70ms”来缓解。
			_ndsFrameSync = null;
			_titleInfo = "NDS 联机：P" + _ndsLinkRole + " · 端口 " + _ndsLinkPort;
			NdsLinkLogEnabled = true;
			NdsLinkLog("start role=P" + _ndsLinkRole + " port=" + _ndsLinkPort + " token=" + _ndsLinkToken.ToString("X8") +
				" core=" + _core.CoreName + " " + _core.CoreVersion + " framesync=" + (_ndsFrameSync != null) +
				" async=" + _core.NetpacketAsyncSupported);
		}
		else
		{
			_titleInfo = "NDS 联机启动失败";
			NdsLinkLog("start failed (netpacket=" + _core.NetpacketSupported + ")");
		}
	}

	/// <summary>NDS 联机的诊断日志（RETROTOOL_NDSLINK_LOG=1 时写 notes\nds-link.log）。</summary>
	private static long ParseAudioStat(string stats, string key)
	{
		if (string.IsNullOrEmpty(stats)) return 0;
		int i = stats.IndexOf(key + "=", StringComparison.OrdinalIgnoreCase);
		if (i < 0) return 0;
		i += key.Length + 1;
		int j = i;
		while (j < stats.Length && char.IsDigit(stats[j])) j++;
		long v;
		return long.TryParse(stats.Substring(i, j - i), out v) ? v : 0;
	}
	private static void NdsLinkLog(string line)
	{
		if (!NdsLinkLogEnabled && Environment.GetEnvironmentVariable("RETROTOOL_NDSLINK_LOG") != "1")
		{
			return;
		}
		try
		{
			string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "nds-link.log");
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss.fff") + " " + line + "\r\n", Encoding.UTF8);
		}
		catch
		{
		}
	}

	private void EnsureLocalLinkStopEvent(string kind, uint token)
	{
		try
		{
			DisposeLocalLinkStopEvent();
			string name = "Local\\RetroTool" + kind + "LinkStop_" + token.ToString("X8");
			_localLinkStopEvent = new EventWaitHandle(false, EventResetMode.AutoReset, name);
		}
		catch
		{
			_localLinkStopEvent = null;
		}
	}
	private void SignalLocalLinkStop()
	{
		try
		{
			if (_localLinkStopEvent != null) _localLinkStopEvent.Set();
		}
		catch
		{
		}
	}
	private bool ConsumeLocalLinkStopSignal()
	{
		try
		{
			return _localLinkStopEvent != null && _localLinkStopEvent.WaitOne(0);
		}
		catch
		{
			return false;
		}
	}
	private void DisposeLocalLinkStopEvent()
	{
		try
		{
			if (_localLinkStopEvent != null) _localLinkStopEvent.Dispose();
		}
		catch
		{
		}
		_localLinkStopEvent = null;
	}

	private void StopNdsLink(bool signalPeer = false)
	{
		if (signalPeer) SignalLocalLinkStop();
		try
		{
			if (_ndsFrameSync != null)
			{
				_ndsFrameSync.Leave();
				_ndsFrameSync.Dispose();
				_ndsFrameSync = null;
			}
		}
		catch
		{
		}
		try
		{
			if (_core != null)
			{
				_core.StopNetpacket();
				_core.NdsLink = null;
			}
		}
		catch
		{
		}
		if (_ndsLinkTransport != null)
		{
			_ndsLinkTransport.Dispose();
			_ndsLinkTransport = null;
		}
		DisposeLocalLinkStopEvent();
	}

	/// <summary>
	/// 菜单入口：NDS 联机（本机双开）。第一次点 = 本窗口当 1P、另起一个 RetroTool 当 2P；
	/// 再点一次 = 关掉联机并重载 ROM。
	/// </summary>
	private void LaunchNdsWifiExperiment(int delayMs, int lossPct)
	{
		if (_romPath == null || _platform != RetroPlatform.NDS || _core == null || !_core.HasGame)
		{
			MessageBox.Show("请先打开一个 NDS ROM（.nds），再从工具菜单启动模拟延迟联机。", "NDS 模拟延迟联机",
				MessageBoxButtons.OK, MessageBoxIcon.Information);
			return;
		}
		string corePath = _activeCorePath;
		if (string.IsNullOrEmpty(corePath)) corePath = ResolveCorePath(_platform);
		try
		{
			string sessionDir = NdsWifiExperimentLauncher.Launch(_romPath, corePath, delayMs, lossPct);
			ShowTitleInfo("已启动 NDS 模拟联机：" + delayMs + "ms 延迟 / " + lossPct + "% 模拟丢包（新的 P1、P2 两个窗口）");
			NdsLinkLog("wifi experiment launch delay=" + delayMs + "ms loss=" + lossPct + "% dir=" + sessionDir);
		}
		catch (Exception ex)
		{
			MessageBox.Show("启动 NDS 模拟延迟联机失败：\r\n" + ex.Message, "NDS 模拟延迟联机",
				MessageBoxButtons.OK, MessageBoxIcon.Error);
		}
	}

	private void ToggleNdsDualLink()
	{
		if (_ndsLinkRole > 0)
		{
			StopNdsLink(true);
			_ndsLinkRole = 0;
			_ndsLinkPeerWindowSeen = false;
			_ndsLinkPeerWindowHandled = false;
			_titleInfo = "NDS 联机已关闭";
			if (_romPath != null && _platform == RetroPlatform.NDS)
			{
				ReloadRom();
			}
			return;
		}
		if (_romPath == null || _platform != RetroPlatform.NDS)
		{
			MessageBox.Show("先打开一个 NDS ROM（.nds），再用这个功能。", "NDS 联机",
				MessageBoxButtons.OK, MessageBoxIcon.Information);
			return;
		}
		if (!File.Exists(Path.Combine(StorageLayout.CoreDir("nds"), "melondsds_libretro.dll")) && !File.Exists(Path.Combine(_coresDir, "melondsds_libretro.dll")))
		{
			MessageBox.Show("NDS 联机需要新核心 cores\\melondsds_libretro.dll（旧 melonDS 核心不支持本地无线）。\r\n\r\n" +
				"把 melondsds_libretro.dll 放进 cores 文件夹后再试。", "NDS 联机",
				MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
			return;
		}

		int port = 47600 + new Random().Next(0, 300) * 2;
		uint token = (uint)(Environment.TickCount * 2654435761u) ^ (uint)port;
		if (token == 0) token = 0x52544E44;
		_ndsLinkPeerWindowSeen = false;
		_ndsLinkPeerWindowHandled = false;
		_ndsLinkRole = 1;
		_ndsLinkPort = port;
		_ndsLinkToken = token;
		_titleInfo = "NDS 联机：正在启动 2P…";
		try
		{
			string args = "\"" + _romPath + "\" --nds-link 2 --nds-link-port " + port +
				" --nds-link-token " + token.ToString("X8");
			Process.Start(new ProcessStartInfo
			{
				FileName = Application.ExecutablePath,
				Arguments = args,
				WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory,
				UseShellExecute = false
			});
		}
		catch (Exception ex)
		{
			_ndsLinkRole = 0;
			MessageBox.Show("启动 2P 实例失败：" + ex.Message, "NDS 联机", MessageBoxButtons.OK, MessageBoxIcon.Hand);
			return;
		}
		ReloadRom();
	}

	private static void ThreeDsLinkLog(string line)
	{
		if (Environment.GetEnvironmentVariable("RETROTOOL_3DSLINK_LOG") != "1") return;
		try
		{
			string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "three-ds-link.log");
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss.fff") + " " + line + "\r\n", Encoding.UTF8);
		}
		catch
		{
		}
	}

	private void StopThreeDsLink(bool signalPeer = false)
	{
		if (signalPeer) SignalLocalLinkStop();
		try
		{
			if (_core != null) _core.StopThreeDsLocalLink();
		}
		catch
		{
		}
		ThreeDsLinkLog("stop role=P" + _threeDsLinkRole);
		DisposeLocalLinkStopEvent();
	}

	/// <summary>
	/// 菜单入口：3DS 本地联机（本机双开）。第一次点 = 当前窗口 1P、另起 RetroTool 当 2P；
	/// 再点一次 = 关掉本地房间并重载回单机。传输在自编译 Azahar 核心内走 UDS 房间协议。
	/// </summary>
	private void ToggleThreeDsDualLink()
	{
		if (_threeDsLinkRole > 0)
		{
			StopThreeDsLink(true);
			_threeDsLinkRole = 0;
			_threeDsLinkPeerWindowSeen = false;
			_threeDsLinkPeerWindowHandled = false;
			_titleInfo = "3DS 联机已关闭";
			if (_romPath != null && _platform == RetroPlatform.ThreeDS)
			{
				ReloadRom();
			}
			return;
		}
		if (_romPath == null || _platform != RetroPlatform.ThreeDS)
		{
			MessageBox.Show("先打开一个 3DS 游戏（.3ds/.cci/.cxi/.cia），再用这个功能。", "3DS 联机",
				MessageBoxButtons.OK, MessageBoxIcon.Information);
			return;
		}
		if (_core == null || !_core.SupportsLocalLink)
		{
			MessageBox.Show("3DS 本地联机需要 RetroTool 自编译 Azahar 核心（含本地房间扩展）。\r\n\r\n" +
				"请恢复 cores\\NINTENDO_3DS\\core\\azahar_libretro.dll 后再试。", "3DS 联机",
				MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
			return;
		}

		int port = 48600 + new Random().Next(0, 300) * 2;
		uint token = (uint)(Environment.TickCount * 2654435761u) ^ (uint)port ^ 0x33445352u;
		if (token == 0) token = 0x33445352;
		_threeDsLinkPeerWindowSeen = false;
		_threeDsLinkPeerWindowHandled = false;
		_threeDsLinkRole = 1;
		_threeDsLinkPort = port;
		_threeDsLinkToken = token;
		_titleInfo = "3DS 联机：正在启动 2P…";
		try
		{
			string args = "\"" + _romPath + "\" --3ds-link 2 --3ds-link-port " + port +
				" --3ds-link-token " + token.ToString("X8");
			Process.Start(new ProcessStartInfo
			{
				FileName = Application.ExecutablePath,
				Arguments = args,
				WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory,
				UseShellExecute = false
			});
		}
		catch (Exception ex)
		{
			_threeDsLinkRole = 0;
			MessageBox.Show("启动 3DS 2P 实例失败：" + ex.Message, "3DS 联机", MessageBoxButtons.OK, MessageBoxIcon.Hand);
			return;
		}
		ReloadRom();
	}

	private void StartThread()
	{
		/* 已在跑（N64/GC/Wii 的启动流程会先起线程做核心初始化）就不再开第二条。 */
		if (_thread != null && _thread.IsAlive)
		{
			return;
		}
		_running = true;
		_thread = new Thread(delegate()
		{
			Func<bool> boot = _bootAction;
			if (boot != null)
			{
				_bootAction = null;
				try
				{
					_bootOk = boot();
				}
				catch
				{
					_bootOk = false;
				}
				ManualResetEvent done = _bootDone;
				if (done != null) done.Set();
				ManualResetEvent go = _bootGo;
				if (go != null) go.WaitOne();
				if (!_bootOk) return;
			}
			RunLoop();
		});
		_thread.IsBackground = true;
		_thread.Start();
	}

	/// <summary>
	/// N64/GC/Wii 的 libretro 核心（mupen 的 libco、Dolphin 的线程模型）要求
	/// retro_init / retro_load_game 与将来调用 retro_run 的是同一条线程；
	/// 前端其它机种是“UI 线程载入、渲染线程跑”，对这两类核心会 0xC0000005。
	/// 所以这几类核心在渲染线程上初始化，UI 线程等结果后再继续。
	/// </summary>
	private static bool LoadsCoreOnEmuThread(RetroPlatform platform)
	{
		return platform == RetroPlatform.N64 || platform == RetroPlatform.GameCube ||
			platform == RetroPlatform.Wii || platform == RetroPlatform.WiiU ||
			platform == RetroPlatform.PS3 || platform == RetroPlatform.Xbox360 ||
			platform == RetroPlatform.PSV || platform == RetroPlatform.Dreamcast;
	}

	private bool BootCoreForGame(RetroPlatform platform, string saveDir, string romPath)
	{
		Func<bool> boot = delegate
		{
			if (LoadsCoreOnEmuThread(platform) && _core != null)
			{
				/* 换游戏/换核心：旧核心是在上一条线程 init 的，必须在当前线程重建。
				   N64 可以正常 deinit；Dolphin 的 teardown 会卡死，只放引用。 */
				if (platform == RetroPlatform.N64)
				{
					try { _core.Dispose(); } catch { }
				}
				_core = null;
				_activeCorePath = null;
				_activeSaveDir = null;
			}
			if (!EnsureCore(platform, saveDir)) return false;
			ClearCoreKeys();
			if (Environment.GetEnvironmentVariable("RETROTOOL_NO_PLATFORM") != "1") _core.Platform = platform;
			/* PCE/PCE CD 彻底关麦：核心不支持，前端也不提供接口。 */
			if (!Platforms.SupportsMicrophone(platform)) _core.MicrophoneSource = LibretroCore.MicSource.None;
			_core.SkipHwReadback = Environment.GetEnvironmentVariable("RETROTOOL_SKIP_HW_READ") == "1";
			if (Environment.GetEnvironmentVariable("RETROTOOL_MUTE") == "1") _core.MuteAudio = true;
			if (Environment.GetEnvironmentVariable("RETROTOOL_SKIP_OPTIONS") != "1")
			{
				ApplyLinkOptions();
				ApplyPlatformOptions();
			}
			LoadTrace("boot: options applied");
			_core.AudioGapHeuristics = Platforms.IsGbFamily(platform);
			LibretroCore.ClearRecentLog();
			bool booted = LoadGameWithSlot2(romPath);
			if (booted)
			{
				/* 游戏已经跑起来（有些 homebrew 不需要固件）：去掉标题栏的“缺固件”，
				   免得边玩边显示“缺PSV固件”造成误解；状态仍在 设置→机种 页。 */
				if (!string.IsNullOrEmpty(_firmwareWarnSuffix))
				{
					_firmwareWarnSuffix = "";
					UpdateTitle();
				}
			}
			else
			{
				WarnFirmwareIfMissing(_platform);
				if (platform == RetroPlatform.Arcade) ShowArcadeBootFailure(romPath);
			}
			return booted;
		};
		if (!LoadsCoreOnEmuThread(platform))
		{
			return boot();
		}
		return RunBootOnEmuThread(boot);
	}

	private bool RunBootOnEmuThread(Func<bool> boot)
	{
		_bootOk = false;
		_bootDone = new ManualResetEvent(false);
		_bootGo = new ManualResetEvent(false);
		_bootAction = boot;
		StartThread();
		bool finished = _bootDone.WaitOne(120000);
		_bootDone = null;
		if (!finished)
		{
			_bootAction = null;
			ReleaseEmuThread();
			return false;
		}
		return _bootOk;
	}

	private void ReleaseEmuThread()
	{
		ManualResetEvent go = _bootGo;
		_bootGo = null;
		if (go != null)
		{
			go.Set();
		}
	}

	private void StartLinkReadyWait()
	{
		_waitingForLink = true;
		ShowTitleInfo("联机：等待对方连接…");
		_linkWaitThread = new Thread(LinkReadyLoop);
		_linkWaitThread.IsBackground = true;
		_linkWaitThread.Start();
	}

	private void LinkReadyLoop()
	{
		while (_waitingForLink && !base.IsDisposed)
		{
			if (_core == null)
			{
				return;
			}
			int num = _core.ServiceLink(10);
			if (num == 4)
			{
				break;
			}
		}
		if (!_waitingForLink || base.IsDisposed)
		{
			return;
		}
		DateTime dateTime = DateTime.UtcNow.AddMilliseconds(500.0);
		while (_waitingForLink && !base.IsDisposed && DateTime.UtcNow < dateTime)
		{
			Thread.Sleep(5);
		}
		if (!_waitingForLink || base.IsDisposed)
		{
			return;
		}
		try
		{
			BeginInvoke((MethodInvoker)delegate
			{
				if (_waitingForLink && !base.IsDisposed)
				{
					_waitingForLink = false;
					ShowTitleInfo("联机：已连接，开始");
					StartThread();
				}
			});
		}
		catch
		{
		}
	}

	private static string FindCore()
	{
		string text = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cores");
		if (!Directory.Exists(text))
		{
			return null;
		}
		string[] array = new string[3] { "mgba_libretro.dll", "vba_next_libretro.dll", "gambatte_libretro.dll" };
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = Path.Combine(text, array[i]);
			if (File.Exists(text2))
			{
				return text2;
			}
		}
		string[] files = Directory.GetFiles(text, "*_libretro.dll");
		if (files.Length > 0)
		{
			return files[0];
		}
		return null;
	}

	private bool LoadGameWithSlot2(string path)
	{
		if (_core == null)
		{
			return false;
		}
		if (_platform == RetroPlatform.NeoGeo)
		{
			path = PrepareNeoGeoContent(path);
		}
		if (_platform == RetroPlatform.Arcade)
		{
			path = PrepareArcadeRom(path);
		}
		if (_platform == RetroPlatform.NDS && !string.IsNullOrEmpty(_ndsGbaPath) && File.Exists(_ndsGbaPath))
		{
			int num = 1;
			if (num >= 0)
			{
				if (_core.LoadGameSpecial(num, new string[2] { path, _ndsGbaPath }))
				{
					_titleInfo = "Slot-2：" + Path.GetFileNameWithoutExtension(_ndsGbaPath);
					return true;
				}
				_titleInfo = "Slot-2 GBA 卡加载失败，已按单卡启动";
			}
		}
		bool ok = _core.LoadGame(path);
		if (ok) BuildArcadePanelMap();
		return ok;
	}

	/// <summary>
	/// FBNeo 用“文件名前缀”选子系统：NeoGeo CD 的 cue 必须以 `neocd_` 开头，
	/// 否则会当成街机 romset 报 “Romset is unknown”。这里在同目录生成一个 `neocd_*.cue` 轻量副本
	/// （只拷 cue 文本，bin 仍引用原文件），不改用户的原始镜像。
	/// </summary>
	private static string PrepareNeoGeoContent(string path)
	{
		if (string.IsNullOrEmpty(path)) return path;
		string ext = Path.GetExtension(path);
		if (!string.Equals(ext, ".cue", StringComparison.OrdinalIgnoreCase)) return path;
		string name = Path.GetFileName(path);
		if (name.StartsWith("neocd_", StringComparison.OrdinalIgnoreCase)) return path;
		try
		{
			string dir = Path.GetDirectoryName(Path.GetFullPath(path));
			string target = Path.Combine(dir, "neocd_" + name);
			string text = File.ReadAllText(path);
			if (!File.Exists(target) || File.ReadAllText(target) != text)
			{
				File.WriteAllText(target, text);
			}
			return target;
		}
		catch
		{
			return path;
		}
	}

	/// <summary>
	/// 街机：按 ROM 内容识别 romset（改名也能认）。
	/// 认出来且文件名不是 romset 名时，在 config\arcade-temp\ 建一个正确名字的硬链接交给 FBNeo。
	/// </summary>
	private string PrepareArcadeRom(string path)
	{
		try
		{
			if (string.IsNullOrEmpty(path)) return path;
			string name = Path.GetFileNameWithoutExtension(path);
			ArcadeRomEntry byName = ArcadeRomIndex.FindByName(name);
			ArcadeCrcSet crcSet = ArcadeRomIndex.FindCrcSet(name);

			/* 区域识别：按内容（ROM CRC 覆盖率）找真正的区域版本。
			   不同区域版本经常共享最大的图形 ROM，只有程序 ROM 不同，所以不能只看最大文件。 */
			ArcadeContentMatch match;
			if (ArcadeRomIndex.TryMatchZip(path, out match) && match != null && match.Set != null)
			{
				ArcadeRomEntry entry = ArcadeRomIndex.FindByName(match.Set.Romset);
				return FinishArcadeRom(path, name, entry, match.Set, "region");
			}

			if (byName != null)
			{
				/* 没有区域索引（老版本 assets）时，保持原来的按文件名行为。 */
				if (crcSet != null) return FinishArcadeRom(path, name, byName, crcSet, "by-name");
				_titleInfo = "街机 · " + byName.Board + " · " + byName.Description;
				ArcadeLog("by-name " + name + " -> " + byName.Board);
				WarnArcadeBiosIfNeeded(byName.Board, path);
				return path;
			}

			/* 慢路径：文件名不是 romset（用户改过名）→ 按 zip 内容的 (size,CRC32) 签名认。 */
			ArcadeRomEntry byContent = ArcadeRomIndex.IdentifyArchive(path);
			if (byContent == null)
			{
				_titleInfo = "街机 · 未识别的 romset（按文件名 " + name + " 交给核心）";
				ArcadeLog("unidentified " + name);
				return path;
			}
			_titleInfo = "街机 · " + byContent.Board + " · " + byContent.Description;
			WarnArcadeBiosIfNeeded(byContent.Board, path);
			string mapped = ArcadeRomIndex.MapToRomsetName(path, byContent);
			if (mapped != null)
			{
				ArcadeLog("renamed " + name + " -> " + byContent.Romset + " (" + byContent.Board + ") temp=" + mapped);
				return mapped;
			}
			return path;
		}
		catch
		{
			return path;
		}
	}

	/// <summary>
	/// 把识别结果交给核心：需要改区域名或补 key 时，在 config\arcade-temp 生成一份副本
	/// （原 zip 不动），否则直接用原路径。
	/// </summary>
	private string FinishArcadeRom(string path, string name, ArcadeRomEntry entry, ArcadeCrcSet crcSet, string reason)
	{
		string board = entry != null ? entry.Board : (crcSet != null ? crcSet.Board : "街机");
		string desc = entry != null ? entry.Description : (crcSet != null ? crcSet.Romset : name);
		_titleInfo = "街机 · " + board + " · " + desc;
		/* M1 兜底：缺目标 512KB M1、但有 Kawaks 的短 M1 时，生成 patched romset。 */
		if (crcSet != null && !string.IsNullOrEmpty(crcSet.M1Name))
		{
			string patched;
			if (ArcadeRomIndex.TryBuildPatchedM1(path, crcSet, out patched))
			{
				ArcadeLog("patched-m1 " + crcSet.Romset + " -> " + patched);
			}
		}
		bool rename = crcSet != null && !string.Equals(crcSet.Romset, name, StringComparison.OrdinalIgnoreCase);
		bool needKey = false;
		if (crcSet != null && !string.IsNullOrEmpty(crcSet.KeyName))
		{
			string keyFile = ArcadeRomIndex.FindKeyFile(crcSet.KeyName);
			needKey = keyFile != null && !ArcadeRomIndex.ZipHasEntry(path, crcSet.KeyName);
		}
		if ((rename || needKey) && crcSet != null)
		{
			string mapped = ArcadeRomIndex.MapWithKey(path, crcSet, crcSet.KeyName);
			if (mapped != null)
			{
				ArcadeLog((rename ? "region " : "key ") + name + " -> " + crcSet.Romset +
					(needKey ? " +" + crcSet.KeyName : "") + " temp=" + mapped);
				WarnArcadeBiosIfNeeded(board, path);
				return mapped;
			}
		}
		ArcadeLog((reason == "region" ? "region " : "by-name ") + name + " -> " + board);
		WarnArcadeBiosIfNeeded(board, path);
		return path;
	}

	/// <summary>IGS PGM（不是 PGM2）的 ROM 集带 romof="pgm"，缺 pgm.zip 会缺文件；提前提示。</summary>
	private void WarnArcadeBiosIfNeeded(string board, string romPath)
	{
		if (!string.Equals(board, "IGS PGM", StringComparison.OrdinalIgnoreCase)) return;
		if (ArcadeBiosExists("pgm.zip", romPath)) return;
		ShowTitleInfo("IGS PGM 需要 pgm.zip：放 cores\\ARCADE\\bios\\（三国战记/西游释厄传等）");
		ArcadeLog("warn missing pgm.zip");
	}

	private static void ArcadeLog(string s)
	{
		try
		{
			string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
			Directory.CreateDirectory(dir);
			File.AppendAllText(Path.Combine(dir, "arcade-input.log"),
				DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + s + "\r\n", Encoding.UTF8);
		}
		catch
		{
		}
	}

	/// <summary>街机 BIOS 目录：cores\ARCADE\bios\；把 NEOGEO 页已有的 neogeo.zip 同步过来。</summary>
	private static void EnsureArcadeBios()
	{
		try
		{
			string dir = StorageLayout.BiosDir("arcade");
			Directory.CreateDirectory(dir);
			string src = Path.Combine(StorageLayout.BiosDir("neogeo"), "neogeo.zip");
			string dst = Path.Combine(dir, "neogeo.zip");
			if (!File.Exists(src)) return;
			FileInfo a = new FileInfo(src);
			FileInfo b = new FileInfo(dst);
			if (!b.Exists || b.Length != a.Length || b.LastWriteTimeUtc < a.LastWriteTimeUtc)
			{
				File.Copy(src, dst, true);
			}
		}
		catch
		{
		}
	}

	private static bool ArcadeBiosExists(string name, string romPath)
	{
		if (File.Exists(Path.Combine(StorageLayout.BiosDir("arcade"), name))) return true;
		if (File.Exists(Path.Combine(StorageLayout.BiosDir("neogeo"), name))) return true;
		if (!string.IsNullOrEmpty(romPath))
		{
			try
			{
				string dir = Path.GetDirectoryName(Path.GetFullPath(romPath));
				if (!string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, name))) return true;
			}
			catch
			{
			}
		}
		return false;
	}

	/// <summary>
	/// 街机载入失败的诊断框：FBNeo 的报错原文（缺文件/romset 不认识）+ 两个最常见 BIOS 的检查结果。
	/// 用户拿 ROM 来验证时，这个框能直接告诉他是“名字改了”“缺 BIOS”还是“ROM 集版本不对”。
	/// </summary>
	private void ShowArcadeBootFailure(string romPath)
	{
		if (_smoke) return;
		try
		{
			string file = string.IsNullOrEmpty(romPath) ? "(未知)" : Path.GetFileName(romPath);
			string rom = string.IsNullOrEmpty(romPath) ? "" : Path.GetFileNameWithoutExtension(romPath);
			bool neo = ArcadeBiosExists("neogeo.zip", romPath);
			bool pgm = ArcadeBiosExists("pgm.zip", romPath);

			string[] log = LibretroCore.RecentLog;
			StringBuilder sb = new StringBuilder();
			int shown = 0;
			for (int i = log.Length - 1; i >= 0 && shown < 14; i--)
			{
				string t = log[i];
				if (t.IndexOf("FBNeo", StringComparison.OrdinalIgnoreCase) < 0 &&
					t.IndexOf("missing", StringComparison.OrdinalIgnoreCase) < 0 &&
					t.IndexOf("unknown", StringComparison.OrdinalIgnoreCase) < 0 &&
					t.IndexOf("not found", StringComparison.OrdinalIgnoreCase) < 0 &&
					t.IndexOf("error", StringComparison.OrdinalIgnoreCase) < 0)
				{
					continue;
				}
				sb.Insert(0, "  " + t + "\r\n");
				shown++;
			}
			if (shown == 0) sb.Append("  (核心没有输出可用的错误行)\r\n");

			MessageBox.Show(this,
				"街机 ROM 载入失败：\r\n" + file + "\r\n\r\n" +
				"romset 短名：" + (rom.Length == 0 ? "(未知)" : rom) + "\r\n\r\n" +
				"检查项：\r\n" +
				"· 压缩包文件名必须就是 romset 短名（sf2ce.zip / kov.zip / mslug.zip …），改名后 FBNeo 认不出；\r\n" +
				"· NeoGeo 游戏要 neogeo.zip：" + (neo ? "已找到" : "缺失") + "\r\n" +
				"· IGS PGM/PGM2 游戏要 pgm.zip：" + (pgm ? "已找到" : "缺失") + "\r\n" +
				"· BIOS 放 cores\\ARCADE\\bios\\（或和 ROM 同一个文件夹）；\r\n" +
				"· ROM 集版本要和 FBNeo 对得上（本项目随附的是 2026-12 版 romset）。\r\n\r\n" +
				"核心日志（最近 " + shown + " 行）：\r\n" + sb,
				"街机 ROM 载入失败", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
		}
		catch
		{
		}
	}

	private bool MaybeAskSlot2(string gameName)
	{
		if (_platform != RetroPlatform.NDS || !_ndsGbaAsk || _smoke || _skipSlot2Prompt)
		{
			return true;
		}
		using Slot2PromptForm slot2PromptForm = new Slot2PromptForm(gameName, _ndsGbaPath);
		if (slot2PromptForm.ShowDialog(this) != DialogResult.OK)
		{
			return false;
		}
		_ndsGbaPath = ((slot2PromptForm.ResultPath == null) ? "" : slot2PromptForm.ResultPath);
		if (slot2PromptForm.DontAskAgain)
		{
			_ndsGbaAsk = false;
		}
		try
		{
			SaveSettings(SettingsPath);
		}
		catch
		{
		}
		return true;
	}

	private static string Slot2Label(string path)
	{
		if (string.IsNullOrEmpty(path))
		{
			return "没有插 GBA 卡";
		}
		return "插了「" + Path.GetFileName(path) + "」";
	}

	private static string CoreFileNameFor(RetroPlatform platform)
	{
		string file = CoreRegistry.CanonicalCoreFile(PlatformRegistry.TabIdFor(platform));
		return file ?? "（未登记核心）";
	}

	/// <summary>
	/// 固定核心：每个机种只有一个规范路径（CoreRegistry.CorePath）。
	/// 用户不能再选核心；只有显式 --core 开发探针参数可以覆盖（不出现在 UI）。
	/// </summary>
	private string ResolveCorePath(RetroPlatform platform)
	{
		if (!string.IsNullOrEmpty(_cliCorePath))
		{
			return _cliCorePath;
		}
		return CoreRegistry.CorePath(PlatformRegistry.TabIdFor(platform));
	}
	private string SaveDirFor(RetroPlatform platform, string gameName)
	{
		if (string.IsNullOrEmpty(gameName))
		{
			return null;
		}
		/* 新布局：saves\<机种全称>\<ROM 名>\；记忆卡/整机存储类用平台根目录。 */
		string dir;
		if (StorageLayout.IsCardPlatform(platform))
		{
			dir = StorageLayout.PlatformSaveRoot(platform);
		}
		else if (platform == RetroPlatform.PSP)
		{
			dir = StorageLayout.PspMemoryStickDir;
		}
		else if (platform == RetroPlatform.ThreeDS)
		{
			dir = StorageLayout.ThreeDsUserDir;
		}
		else
		{
			dir = StorageLayout.GameSaveDir(platform, gameName);
		}
		// NDS 联机的 2P 用独立存档目录：两台“DS”各有一份卡带存档，共用一个目录会互相覆盖。
		if (dir != null && platform == RetroPlatform.NDS && _ndsLinkRole == 2)
		{
			dir = Path.Combine(dir, "P2");
		}
		// WFC profile 是独立的在线身份：不同 profile 必须有不同的卡带存档/WFC ID。
		if (dir != null && platform == RetroPlatform.NDS && _ndsLinkRole == 0 && !string.IsNullOrEmpty(_wfcProfile))
		{
			dir = Path.Combine(WfcProfileRoot(), "saves", StorageLayout.GameFolder(gameName));
		}
		// 3DS 本地联机的 2P 同样使用独立的整机用户目录（nand/sdmc/extdata），不能和 1P 共用。
		if (dir != null && platform == RetroPlatform.ThreeDS && _threeDsLinkRole == 2)
		{
			dir = Path.Combine(dir, "P2");
		}
		return dir;
	}
	private static void CopyDirectory(string src, string dst)
	{
		Directory.CreateDirectory(dst);
		foreach (string d in Directory.GetDirectories(src, "*", SearchOption.AllDirectories))
		{
			Directory.CreateDirectory(Path.Combine(dst, d.Substring(src.Length).TrimStart('\\')));
		}
		foreach (string f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
		{
			string to = Path.Combine(dst, f.Substring(src.Length).TrimStart('\\'));
			Directory.CreateDirectory(Path.GetDirectoryName(to));
			File.Copy(f, to, true);
		}
	}
	private bool EnsureCore(RetroPlatform platform)
	{
		return EnsureCore(platform, null);
	}

	private bool EnsureCore(RetroPlatform platform, string saveDir)
	{
		/* 换游戏先清掉上一次镜像到核心子目录的 BIOS（子目录是临时的）。 */
		BiosMirror.CleanAll();
		if (platform == RetroPlatform.PS)
		{
			bool hasBios = File.Exists(CoreRegistry.BiosPath("ps", "scph5500.bin")) ||
				File.Exists(CoreRegistry.BiosPath("ps", "scph5501.bin")) ||
				File.Exists(CoreRegistry.BiosPath("ps", "scph5502.bin"));
			if (!hasBios)
			{
				MessageBox.Show(
					"PS1 需要 BIOS：cores\\SONY_PLAYSTATION\\bios\\scph5501.bin（美版）、scph5500.bin（日版）或 scph5502.bin（欧版）。\r\n\r\n" +
					"请到 设置 → PS → 添加 BIOS… 安装后重试。",
					"缺少 PS1 BIOS", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				return false;
			}
		}
		if (platform == RetroPlatform.PceCd &&
			!File.Exists(CoreRegistry.BiosPath("pce", "syscard3.pce")))
		{
			MessageBox.Show(
				"PCE CD 需要 Super CD-ROM² BIOS：cores\\NEC_PC_ENGINE\\bios\\syscard3.pce（256 KB）。\r\n\r\n" +
				"请到 设置 → PCE/CD → 添加 BIOS… 安装后重试；\r\n" +
				"HuCard（.pce）不需要 BIOS。",
				"缺少 PCE CD BIOS", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
			return false;
		}
		if (platform == RetroPlatform.SS)
		{
			bool hasSsBios = File.Exists(CoreRegistry.BiosPath("ss", "sega_101.bin")) ||
				File.Exists(CoreRegistry.BiosPath("ss", "mpr-17933.bin"));
			if (!hasSsBios)
			{
				MessageBox.Show(
					"SS（世嘉土星）需要 BIOS：cores\\SEGA_SATURN\\bios\\sega_101.bin（日版）或 mpr-17933.bin（美/欧版），各 512 KB。\r\n\r\n" +
					"请到 设置 → SS → 添加 BIOS… 安装后重试。\r\n" +
					"（SSF 的 SEGA101[...].BIN 可以直接用，名字改成 sega_101.bin。）",
					"缺少 SS BIOS", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				return false;
			}
		}
		if (platform == RetroPlatform.PS2)
		{
			string biosDir = StorageLayout.BiosDir("ps2");
			string[] candidates = { "scph39001.bin", "scph50003.bin", "scph10000.bin" };
			bool hasPs2Bios = false;
			foreach (string name in candidates)
			{
				if (File.Exists(Path.Combine(biosDir, name))) { hasPs2Bios = true; break; }
			}
			if (!hasPs2Bios)
			{
				MessageBox.Show(
					"PS2 需要 BIOS（4 MB）：\r\n" + biosDir + "\\scph39001.bin（美版）/ scph50003.bin（欧版）/ scph10000.bin（日版）。\r\n\r\n" +
					"请到 设置 → PS2 → 添加 BIOS… 安装后重试。",
					"缺少 PS2 BIOS", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				return false;
			}
			/* PCSX2 只认 pcsx2\bios\；镜像过去（pcsx2\bios 里的 .nvm/.mec 不归镜像管，保留）。 */
			BiosMirror.Mirror("ps2");
		}
		if (platform == RetroPlatform.MSX)
		{
			string dir = StorageLayout.BiosDir("msx");
			bool hasBios = File.Exists(Path.Combine(dir, "MSX.ROM")) ||
				File.Exists(Path.Combine(dir, "MSX2.ROM")) ||
				File.Exists(Path.Combine(dir, "MSX2P.ROM"));
			if (!hasBios)
			{
				MessageBox.Show(
					"MSX 需要机器 BIOS：cores\\MSX\\bios\\MSX.ROM / MSX2.ROM / MSX2P.ROM（32 KB）。\r\n\r\n" +
					"fMSX 的 ROM 可以直接用；请到 设置 → MSX → 添加 BIOS… 安装后重试。",
					"缺少 MSX BIOS", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				return false;
			}
		}
		if (platform == RetroPlatform.X68000)
		{
			/* PX68K 只认 <system>\keropi\ 子目录；根目录的 BIOS 镜像过去（子目录临时，退出/换游戏清理）。 */
			string dir = StorageLayout.BiosDir("x68000");
			BiosMirror.Mirror("x68000");
			string keropi = Path.Combine(dir, "keropi");
			bool hasIpl = File.Exists(Path.Combine(keropi, "iplrom.dat")) ||
				File.Exists(Path.Combine(keropi, "iplrom30.dat"));
			bool hasCg = File.Exists(Path.Combine(keropi, "cgrom.dat"));
			if (!hasIpl || !hasCg)
			{
				MessageBox.Show(
					"X68000 需要 BIOS（cores\\SHARP_X68000\\bios，程序会自动镜像到 keropi\\，子目录是临时的）：\r\n" +
					"  iplrom.dat（128 KB，MD5 7fd4caabac1d9169e289f0f7bbf71d8e）\r\n" +
					"  cgrom.dat（768 KB，MD5 cb0a5cfcf7247a7eab74bb2716260269）\r\n" +
					"iplrom30.dat 等可选 BIOS 也能用，但 cgrom.dat 是必需的。\r\n\r\n" +
					"请到 设置 → X68000 → 添加 BIOS…，或把文件放到 cores\\SHARP_X68000\\bios\\。",
					"缺少 X68000 BIOS", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				return false;
			}
		}
		if (platform == RetroPlatform.Dreamcast)
		{
			/* Flycast 只在 <system>\dc\ 下找 BIOS；根目录的 BIOS 镜像过去（子目录临时）。 */
			BiosMirror.Mirror("dc");
		}
		if (platform == RetroPlatform.Xbox)
		{
			/* xemu 只认 <system>\xemu\；根目录的两个引导文件镜像过去（子目录临时）。
			   硬盘镜像不再放核心目录：搬到 saves\MICROSOFT_XBOX\hdd\，用核心选项 xemu_hdd_path 直接指过去，
			   **不复制**（旧位置只在第一次载入时改名搬走）。 */
			BiosMirror.Mirror("xbox");
			string hddMoved;
			if (XboxHdd.MigrateLegacy(out hddMoved) && !string.IsNullOrEmpty(hddMoved))
			{
				ShowTitleInfo(hddMoved);
			}
			string xemuDir = Path.Combine(StorageLayout.BiosDir("xbox"), "xemu");
			bool hasMcpx = File.Exists(Path.Combine(xemuDir, "mcpx_1.0.bin"));
			bool hasFlash = File.Exists(Path.Combine(xemuDir, "Complex_4627v1.03.bin"));
			if (!hasMcpx || !hasFlash)
			{
				MessageBox.Show(
					"初代 Xbox 需要自备两个版权文件（本程序不提供）：\r\n" + xemuDir + "\\mcpx_1.0.bin（512 B）\r\n" +
					xemuDir + "\\Complex_4627v1.03.bin（256 KB 或 1 MB）\r\n\r\n" +
					"硬盘镜像：" + (XboxHdd.Exists
						? XboxHdd.Resolve() + "（已就位）"
						: XboxHdd.DefaultPath + "（首次载入时由 xemu 自动生成，约 1.6 MB）"),
					"缺少 Xbox 引导文件", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				return false;
			}
			if (!XboxHdd.Exists)
			{
				ShowTitleInfo("首次载入 Xbox：xemu 会自动生成官方 Dashboard 硬盘镜像（8 GB 虚拟容量，实际约 1.6 MB）");
			}
		}
		if (platform == RetroPlatform.Arcade)
		{
			/* FBNeo 的 BIOS（neogeo.zip / pgm.zip / skns.zip）只在 system 目录找；
			   街机的 system 目录是 cores\ARCADE\bios\。把 NEOGEO 页已有的 neogeo.zip 同步过来，
			   避免同一个文件让用户放两份。pgm.zip 等需自备（版权 BIOS）。 */
			EnsureArcadeBios();
		}
		if (platform == RetroPlatform.ThreeDo)
		{
			/* Opera：任意一个 3DO BIOS 即可启动（名字由核心文档固定）。 */
			string dir = StorageLayout.BiosDir("3do");
			string[] names = { "panafz1.bin", "panafz10.bin", "panafz10-norsa.bin", "panafz1j.bin",
				"panafz10e-anvil.bin", "panafz10e-anvil-norsa.bin", "goldstar.bin", "sanyotry.bin" };
			bool has3do = false;
			foreach (string name in names)
			{
				if (File.Exists(Path.Combine(dir, name))) { has3do = true; break; }
			}
			if (!has3do)
			{
				/* Opera 核心自带 Opera Boot 兜底（RetroBat 文档：没有原版 BIOS 时核心用 Opera Boot 启动）。
				   不硬拦，提示兼容性可能较差；用户补 BIOS 后会自动优先用原版 BIOS。 */
				ShowTitleInfo("未安装 3DO BIOS：使用 Opera 内置 Opera Boot 启动（部分游戏可能需要原版 BIOS）");
			}
		}
		if (platform == RetroPlatform.NGage)
		{
			/* EKA2L1 libretro：固件只放根目录；核心强制在 <system>\eka2l1\firmware 里找，镜像过去（临时）。 */
			BiosMirror.Mirror("ngage");
			string rootBios = Path.Combine(StorageLayout.BiosDir("ngage"), "SYM.ROM");
			string mirrorBios = Path.Combine(StorageLayout.BiosDir("ngage"), "eka2l1", "firmware", "SYM.ROM");
			if (!File.Exists(rootBios) && !File.Exists(mirrorBios))
			{
				MessageBox.Show(
					"N-Gage 需要固件：cores\\NOKIA_NGAGE\\bios\\SYM.ROM（NEM-4 原版 N-Gage 的 ROM，约 17.8 MB，自备）。\r\n\r\n" +
					"请到 设置 → N-GAGE → 添加 BIOS… 安装后重试。",
					"缺少 N-Gage 固件", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				return false;
			}
		}
		string text = ResolveCorePath(platform);
		if (text == null)
		{
			string expected = CoreRegistry.ExpectedCorePath(PlatformRegistry.TabIdFor(platform));
			MessageBox.Show("内置核心缺失：\r\n" + (expected ?? CoreFileNameFor(platform)) +
				"\r\n\r\n请恢复随包 cores 文件夹中的这个固定核心文件（不要改名，也不要放到 备用核心\\）。\r\n恢复后重新打开 ROM 即可。",
				"缺少核心", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
			return false;
		}
		/* 硬件渲染核心（3DS/PSP/NDS 等）不跨“卸载→再载入”复用同一个核心实例：
		   换游戏时核心已在渲染线程上 retro_unload_game 过，Azahar 再 retro_load_game 会报
		   “Fatal Error encountered (1)”（实测 Ctrl+R 重载同款 3DS 游戏），PSP 同理；重建实例反而稳定。
		   2026-12-20 起 NDS 也强制新建实例：fixed melonDS DS 在软件渲染下 HwRenderRequested=false，
		   以前单机走旧 melonDS、联机切到 melonDS DS 是不同路径所以会新建；固定核心后 ToggleNdsDualLink
		   的 ReloadRom 复用同一实例，实测 melondsds_libretro.dll 在第二次 retro_load_game 时 0xC0000005
		   （事件日志 16:09:36，RetroTool.LibretroCore.LoadGame ← LoadGameWithSlot2 ← ReloadRom ← ToggleNdsDualLink）。
		   联机 P1 因此崩溃、只剩 P2 → 看起来“本地联机坏掉”。新建实例后 P1 正常起 netpacket。 */
		if (_core != null && !_core.HwRenderRequested && platform != RetroPlatform.NDS && string.Equals(_activeCorePath, text, StringComparison.OrdinalIgnoreCase) && string.Equals(_activeSaveDir, saveDir, StringComparison.OrdinalIgnoreCase))
		{
			_core.Platform = platform;
			_core.FrameDone = OnCoreFrameDone;
			_core.Rumble -= OnCoreRumble;
			_core.Rumble += OnCoreRumble;
			_core.RumbleEnabled = _rumbleEnabled;
			return true;
		}
		if (_core != null)
		{
			try
			{
				_core.Dispose();
			}
			catch
			{
			}
			_core = null;
			LibretroCore.ActiveCoreLoaded = false;
		}
		try
		{
			LibretroCore libretroCore = new LibretroCore();
			libretroCore.Load(text);
			if (platform == RetroPlatform.NDS && _ndsLinkRole > 0)
			{
				// netpacket 的 MAC 由前端用户名派生（mac_address_mode=from-username），
				// 两个实例必须不同，否则模拟出来的 DS 会是同一台机器。
				libretroCore.Username = "P" + _ndsLinkRole;
			}
			else if (platform == RetroPlatform.NDS && _ndsLinkRole == 0 && !string.IsNullOrEmpty(_wfcProfile))
			{
				// WFC 的 Wi-Fi ID 派生自 MAC，MAC 又由用户名派生；每 profile 必须固定且互异。
				libretroCore.Username = "WFC-" + WfcProfileKey(_wfcProfile);
			}
			if (!string.IsNullOrEmpty(saveDir))
			{
				libretroCore.SaveDirectory = saveDir;
			}
						/* 每个机种一个系统目录：cores\<机种全称>\bios\；旧 system\ 里的同名 BIOS 会先复制进来。 */
			string platformId = PlatformRegistry.TabIdFor(platform);
			string biosDir = CoreRegistry.EnsureBiosDir(platformId);
			if (platform == RetroPlatform.NDS && _ndsLinkRole == 0 && !string.IsNullOrEmpty(_wfcProfile))
			{
				biosDir = PrepareWfcSystemDirectory(biosDir);
				WfcLog("boot profile=" + _wfcProfile + " key=" + WfcProfileKey(_wfcProfile) +
					" username=" + libretroCore.Username + " save=" + (saveDir ?? "") + " system=" + biosDir);
			}
			if (platform == RetroPlatform.ThreeDS)
			{
				/* Citra/Azahar 需要 sysdata 子目录；把旧的 system\3ds\sysdata 复制到新 BIOS 目录。 */
				string legacy = Path.Combine(StorageLayout.LegacySystemRoot, "3ds", "sysdata");
				string dest = Path.Combine(biosDir, "sysdata");
				if (Directory.Exists(legacy) && !Directory.Exists(dest))
				{
					try { CopyDirectory(legacy, dest); } catch { }
				}
			}
			else if (platform == RetroPlatform.PSP)
			{
				/* PPSSPP 的 assets（compat.ini 等）在 system\PPSSPP\。 */
				string legacy = Path.Combine(StorageLayout.LegacySystemRoot, "PPSSPP");
				string dest = Path.Combine(biosDir, "PPSSPP");
				if (Directory.Exists(legacy) && !Directory.Exists(dest))
				{
					try { CopyDirectory(legacy, dest); } catch { }
				}
			}
			libretroCore.SystemDirectory = biosDir;
			{
				/* 诊断：RETROTOOL_DUMP_FRAME=<dir> 时把核心原始帧（不经窗口缩放）存 PNG。 */
				string dumpDir = Environment.GetEnvironmentVariable("RETROTOOL_DUMP_FRAME");
				if (!string.IsNullOrEmpty(dumpDir)) libretroCore.FrameDumpDir = dumpDir;
			}
			if (platform == RetroPlatform.PS3)
			{
				/* RPCS3 默认请求 Vulkan；拒绝它，核心会改走“每帧拷回内存 + video_cb 交像素”
				   的软件呈现路径（libretro_core.cpp 的 Vulkan without a hardware context 分支），
				   这样 PS3 才有画面。其它核心（Cemu 等）不受影响。 */
				libretroCore.RejectVulkan = true;
			}
			if (platform == RetroPlatform.WiiU)
			{
				/* 密钥库唯一真源在 bios\key\keys.txt；Cemu 只认 bios\Cemu\keys.txt，加载前同步过去。 */
				WiiUKeyLibrary.SyncToCemu();
			}
			if (Environment.GetEnvironmentVariable("RETROTOOL_SKIP_HW_READBACK") == "1")
			{
				libretroCore.SkipHwReadback = true; // 诊断：跳过每帧 glReadPixels，量回读代价
			}
			if (platform == RetroPlatform.Xbox)
			{
				/* 仅作 Init 阶段兜底；真正生效的是 ApplyPlatformOptions()——载入流程里
				   ApplyLinkOptions() 会先 ClearCoreOptions()，这里设的会被清掉。
				   目录要先建好：HDD 缺失时 xemu 会直接往这个路径写自带 Dashboard。 */
				try { Directory.CreateDirectory(XboxHdd.Dir); } catch { }
				string xboxHdd = XboxHdd.Resolve();
				if (!string.IsNullOrEmpty(xboxHdd))
				{
					libretroCore.SetCoreOption("xemu_hdd_path", xboxHdd);
				}
			}
			if (platform == RetroPlatform.SS || platform == RetroPlatform.PS)
			{
				libretroCore.AllowHwRender = false;
			}
			if (platform == RetroPlatform.N64)
			{
				/* N64 走软件渲染（Angrylion）：精确、不需要 GL；
				   GLideN64 要求 retro_load_game 阶段就有 GL 上下文，本版先不用（见交接档）。
				   注意：核心选项在 ApplyPlatformOptions 里下发（ApplyLinkOptions 会先清空选项表）。 */
				libretroCore.AllowHwRender = false;
			}
			if (platform == RetroPlatform.ThreeDS)
			{
				/* Azahar：存档/系统数据放到前端给的存档目录（saves\NINTENDO_3DS\user），
				   并启用虚拟 SD；这两个选项在 Init 前设置。 */
				libretroCore.SetCoreOption("citra_use_libretro_save_path", "LibRetro Default");
				libretroCore.SetCoreOption("citra_use_virtual_sd", "enabled");
			}
			if (platform == RetroPlatform.PS && text.IndexOf("swanstation", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				/* SwanStation 的 BIOS/GPU 选项在 Init 时读取；软件渲染避免 D3D11 黑屏。 */
				libretroCore.SetCoreOption("swanstation_BIOS_PathNTSCJ", "scph5500.bin");
				libretroCore.SetCoreOption("swanstation_BIOS_PathNTSCU", "scph5501.bin");
				libretroCore.SetCoreOption("swanstation_BIOS_PathPAL", "scph5502.bin");
				libretroCore.SetCoreOption("swanstation_GPU_Renderer", "Software");
				libretroCore.SetCoreOption("swanstation_GPU_UseThread", "Disabled");
				libretroCore.SetCoreOption("swanstation_GPU_PGXPEnable", "Disabled");
				libretroCore.SetCoreOption("swanstation_GPU_WidescreenHack", "Disabled");
				libretroCore.SetCoreOption("swanstation_BIOS_PatchFastBoot", "Enabled");
				libretroCore.SetCoreOption("swanstation_Console_Region", "NTSC-J");
				libretroCore.SetCoreOption("swanstation_CDROM_RegionCheck", "Disabled");
				libretroCore.SetCoreOption("swanstation_MemoryCards_Card1Type", "Shared");
				libretroCore.SetCoreOption("swanstation_MemoryCards_Card2Type", "Shared");
			}
			if (platform == RetroPlatform.PS && text.IndexOf("pcsx_rearmed", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				libretroCore.SetCoreOption("pcsx_rearmed_memcard1", "shared");
				libretroCore.SetCoreOption("pcsx_rearmed_memcard2", "shared");
				libretroCore.SetCoreOption("pcsx_rearmed_vibration", _rumbleEnabled ? "enabled" : "disabled");
			}
			if (platform == RetroPlatform.PS && text.IndexOf("mednafen_psx", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				/* Beetle PSX 的 BIOS 选择在 Init/载入前按区域定；日版盘配美版 BIOS 会直接进 CD PLAYER。 */
				if (!string.IsNullOrEmpty(_psRegionHint))
				{
					libretroCore.SetCoreOption("beetle_psx_region", _psRegionHint);
				}
				libretroCore.SetCoreOption("beetle_psx_pgxp_mode", "disabled");
				libretroCore.SetCoreOption("beetle_psx_widescreen_hack", "disabled");
			}
			/* 专业核心选项：用户保存的覆盖值最后下发，优先于机种手写选项。 */
			if (platform == RetroPlatform.Arcade)
			{
				try
				{
					string patchDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
						"cores", "ARCADE", "bios", "fbneo", "patched");
					if (System.IO.Directory.Exists(patchDir) &&
					    System.IO.Directory.GetFiles(patchDir, "*.zip").Length > 0)
					{
						libretroCore.SetCoreOption("fbneo-allow-patched-romsets", "enabled");
					}
				}
				catch
				{
				}
			}
			foreach (KeyValuePair<string, string> kv in CoreOptionStore.Load(PlatformRegistry.TabIdFor(platform)))
			{
				libretroCore.SetCoreOption(kv.Key, kv.Value);
			}
			// WFC 网络/身份选项最后强制下发，不能被专业核心选项里的本地网络模式/默认 DNS 覆盖。
			if (platform == RetroPlatform.NDS && _ndsLinkRole == 0 && !string.IsNullOrEmpty(_wfcProfile))
				ApplyWfcCoreOptions(libretroCore);
			if (platform == RetroPlatform.PSV)
			{
				string pkgMode = Environment.GetEnvironmentVariable("RETROTOOL_VITA_PKG_MODE");
				if (!string.IsNullOrEmpty(pkgMode)) libretroCore.SetCoreOption("vita3k_pkg_mode", pkgMode);
			}
			if (platform == RetroPlatform.WiiU)
			{
				/* 保存的专业选项在上面下发，屏幕布局必须最后写：否则上次存的
				   cemu_screen_layout1 会把前端选的呈现方式顶掉。 */
				libretroCore.SetCoreOption("cemu_number_of_screen_layouts", "1");
				libretroCore.SetCoreOption("cemu_screen_layout1", WiiUCoreLayoutName(_wiiuView));
				libretroCore.SetCoreOption("cemu_next_screen_layout_button", "Disabled");
				libretroCore.SetCoreOption("cemu_gamepad_motion", "enabled");
				libretroCore.MicrophoneSource = ParseMicSource(_micSource);
				string motionEnv = Environment.GetEnvironmentVariable("RETROTOOL_WIIU_GAMEPAD_MOTION");
				if (!string.IsNullOrEmpty(motionEnv))
				{
					libretroCore.SetCoreOption("cemu_gamepad_motion", motionEnv == "0" ? "disabled" : "enabled");
				}
			}
			/* 解包/安装数据目录：PSV/PS3/3DS/WiiU/PS1 在核心 Init 之前把 junction 准备好。 */
			string dataDirMsg;
			if (!PlatformData.ApplyFor(platform, out dataDirMsg) && !string.IsNullOrEmpty(dataDirMsg))
			{
				ShowTitleInfo("数据目录切换失败，详见 系统设置 → 该机种 → 数据目录");
			}
			if (platform == RetroPlatform.PS3)
			{
				EnsurePs3Vfs(biosDir);
			}
			libretroCore.Init();
			if (platform == RetroPlatform.ThreeDS && _threeDsLinkRole > 0)
			{
				DisableRewindForLink();
				bool localLinkOk = libretroCore.StartThreeDsLocalLink(_threeDsLinkRole, _threeDsLinkPort, _threeDsLinkToken);
				ThreeDsLinkLog("start role=P" + _threeDsLinkRole + " port=" + _threeDsLinkPort +
					" token=" + _threeDsLinkToken.ToString("X8") + " ok=" + localLinkOk +
					" core=" + libretroCore.CoreName + " " + libretroCore.CoreVersion);
				if (!localLinkOk)
				{
					_titleInfo = "3DS 本地联机启动失败（本地房间连接超时/核心不支持），当前仅单机";
				}
				else
				{
					_titleInfo = "3DS 联机：P" + _threeDsLinkRole + " · 端口 " + _threeDsLinkPort;
					EnsureLocalLinkStopEvent("3Ds", _threeDsLinkToken);
				}
			}
			libretroCore.AudioDeviceName = _audioDevice;
			/* PSV 倒带标定：结果按游戏名落盘，便于每个游戏各自判定 */
			/* 诊断：确认这段是否真的执行、平台判定是否正确 */
			try
			{
				File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "rewind-calib.log"),
					DateTime.Now.ToString("HH:mm:ss.fff") + " load-hook platform=" + platform + " field=" + _platform
					+ " enabled=" + _rewindCalibEnabled + Environment.NewLine);
			}
			catch { }
			try
			{
				File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "state.log"),
					DateTime.Now.ToString("HH:mm:ss.fff") + " hook: psvStateExperiment=" + _psvStateExperiment + " rewindCalib=" + _rewindCalibEnabled + Environment.NewLine);
			}
			catch { }
			if (platform == RetroPlatform.PSV && _rewindCalibEnabled)
			{
				try
				{
					string calibDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "rewind-calib");
					Directory.CreateDirectory(calibDir);
					string baseName = "game";
					try
					{
						baseName = Path.GetFileNameWithoutExtension(_romPath ?? "game");
						foreach (char c in Path.GetInvalidFileNameChars()) baseName = baseName.Replace(c, '_');
						if (baseName.Length > 60) baseName = baseName.Substring(0, 60);
					}
					catch { }
					_rewindCalibFile = Path.Combine(calibDir, baseName + ".txt");
					_rewindCalibLoadAt = DateTime.UtcNow;
					_rewindCalibNotified = false;
					_rewindCalibLast = null;
					libretroCore.SetCoreOption("retrotoollive_rewind_calib", "1");
					libretroCore.SetCoreOption("retrotoollive_calib_out", _rewindCalibFile);
					libretroCore.SetCoreOption("retrotoollive_state_experiment", null);
					libretroCore.SetCoreOption("retrotoollive_kstate", null);
				}
				catch { }
			}
			else
			{
				libretroCore.SetCoreOption("retrotoollive_rewind_calib", null);
				libretroCore.SetCoreOption("retrotoollive_state_experiment", null);
				libretroCore.SetCoreOption("retrotoollive_kstate", null);
				_rewindCalibFile = null;
			}
			if (_padSpeakerEnabled) SetPadSpeaker(true);
			libretroCore.AudioVolume = (float)_volume / 100f;
			libretroCore.CoreMessage += delegate(string text2)
			{
				try
				{
					BeginInvoke((MethodInvoker)delegate
					{
						_linkMessage = text2;
						_linkMessageUntil = DateTime.Now.AddSeconds(5.0);
						ShowTitleInfo(text2);
						Invalidate();
					});
				}
				catch
				{
				}
			};
			libretroCore.Platform = platform;
			libretroCore.FrameDone = OnCoreFrameDone;
			libretroCore.Rumble += OnCoreRumble;
			libretroCore.RumbleEnabled = _rumbleEnabled;
			_core = libretroCore;
			/* 提示 CoreRegistry：本进程已有活跃核心，别的“框架型”核心（RPCS3 等）
			   不能再在本进程 LoadLibrary，否则设置页扫描时直接 fatal error。 */
			LibretroCore.ActiveCoreLoaded = true;
			_activeCorePath = text;
			_activeSaveDir = saveDir;
			return true;
		}
		catch (Exception ex)
		{
			MessageBox.Show(ex.Message, "加载核心失败", MessageBoxButtons.OK, MessageBoxIcon.Hand);
			_core = null;
			LibretroCore.ActiveCoreLoaded = false;
			return false;
		}
	}

	private string AskForRom()
	{
		using (OpenFileDialog openFileDialog = new OpenFileDialog())
		{
			openFileDialog.Title = "打开 ROM（GBA / GB / GBC）";
			openFileDialog.Filter = Platforms.RomFilter;
			openFileDialog.RestoreDirectory = true;
			if (!string.IsNullOrEmpty(_lastRomDir) && Directory.Exists(_lastRomDir))
			{
				openFileDialog.InitialDirectory = _lastRomDir;
			}
			if (openFileDialog.ShowDialog(this) == DialogResult.OK)
			{
				return openFileDialog.FileName;
			}
		}
		return null;
	}

	private void RunLoop()
	{
		double num = 60.0;
		if (_core != null)
		{
			double fps = _core.AvInfo.timing.fps;
			if (fps > 1.0)
			{
				num = fps;
			}
		}
		double num2 = 1000.0 / num;
		if (_fpsCap > 0 && num > _fpsCap) { num = _fpsCap; num2 = 1000.0 / num; }
		/* NDS 联机（ttver2 核心）：在进入渲染循环前启动后台模拟 worker。
		 * worker 可领先呈现 tick 最多 NetpacketAsyncLead 帧；核心 MP 等包只阻塞 worker，
		 * 这里每 16.7ms 的 RunOneFrame 只做呈现 tick。必须在 BootCore 完成之后启动，
		 * 避免 worker 和载入/设置流程并发访问核心。 */
		/* 2026-12-20 晚：用户确认 11-28 的同步直跑（核心在渲染线程里跑 retro_run，6→12ms 等包 + 入会预算）
		 * 才是基本稳定、只有入会瞬间略卡的那版；ttver2/ttver3 的异步 worker 是今天的实验路线，
		 * 已被 ttver3 复测否决（大 lead 500ms 属故障、lead4 仍会掉线）。异步代码保留但默认关闭，
		 * 只有显式 RETROTOOL_MP_ASYNC=1 且核心导出 retro_tt_mp_cancel 才会尝试。已部署回 ttver1，
		 * 它没有该导出，因此永远走同步路径。 */
		bool asyncRequested = Environment.GetEnvironmentVariable("RETROTOOL_MP_ASYNC") == "1";
		if (asyncRequested && _ndsLinkRole > 0 && _core != null && _core.NetpacketActive &&
			_core.NetpacketAsyncSupported && !_core.NetpacketAsyncActive)
		{
			bool started = _core.StartNetpacketAsync();
			NdsLinkLog("async worker " + (started ? "started" : "start FAILED") +
				" lead=" + _core.NetpacketAsyncLead);
		}
		// NDS 联机时核心会偶发 50ms 级的等包停顿（melonDS DS 的 MP 等待，见 3.3 §2.15.6）。
		// 把音频目标队列垫高，停顿期间用缓冲顶上，音乐不会断；代价是约 70ms 的声音延迟。
		double audioBaseMs = (_ndsLinkRole > 0) ? 70.0 : 32.0;
		/* 临时 NDS Wi‑Fi 服务实验：6ms 阻塞路径约每秒有一次约78ms的Wi‑Fi重试长帧，
		   70ms 队列不够垫会每秒爆音。只给本实验子进程用 env 调高，不改普通联机。 */
		if (_ndsLinkRole > 0)
		{
			double ndsAudioMs;
			if (double.TryParse(Environment.GetEnvironmentVariable("RETROTOOL_NDS_AUDIO_MS") ?? "", out ndsAudioMs)
				&& ndsAudioMs >= 0.0 && ndsAudioMs <= 180.0)
			{
				audioBaseMs = ndsAudioMs;
			}
		}
		// 入会（2P join）头几秒是包突发；临时把音频缓冲垫高，减少音乐断点（只影响声音延迟）。
		double audioJoinMs = 0.0;
		int audioJoinSec = 0;
		if (_ndsLinkRole > 0)
		{
			int joinMs, joinSec;
			if (!int.TryParse(Environment.GetEnvironmentVariable("RETROTOOL_NDS_JOIN_AUDIO_MS") ?? "90", out joinMs)) joinMs = 90;
			if (!int.TryParse(Environment.GetEnvironmentVariable("RETROTOOL_NDS_JOIN_AUDIO_SEC") ?? "3", out joinSec)) joinSec = 3;
			if (joinMs > 0 && joinSec > 0) { audioJoinMs = joinMs; audioJoinSec = joinSec; }
		}
		bool joinBoostSeen = false;
		long joinBoostUntil = 0;
		double audioGuardMs = (_ndsLinkRole > 0) ? 180.0 : 60.0;
		/* Flycast 一次 audio_batch 就是 100 ms 级（不是每帧 735 样本），60 ms 的
		   “队列过高就停等”会每批都触发，把实机 60fps 拖到 20fps。DC 放宽到 300 ms，
		   超出环形缓冲的音频由 AudioPlayer 丢弃。 */
		if (_platform == RetroPlatform.Dreamcast) audioGuardMs = 300.0;
		/* Cemu 每帧提交的音频块较大，队列常年在 60–90 ms：60 ms 的守卫会每帧 Sleep ~50 ms，
		   把 WiiU 从 30fps 拖到 16fps（实测 16.3 → 29.5）。给 150 ms 余量，音频延迟仍可接受。 */
		if (_platform == RetroPlatform.WiiU) { audioGuardMs = 150.0; audioBaseMs = 64.0; }
		/* 2026-12-20：3DS ttrewind 进入赛道后每次快照约 20~30 ms（非零页从 ~19 MB 涨到 ~45 MB）。
		   默认 32 ms 环形目标扛不住：画面看着不卡，但 perf.log 每秒出现 underrun/click，用户听到
		   “音乐音效还有一点卡顿”。只在“3DS + 倒带开启 + 有快速快照导出”时把环形目标垫到 60 ms、
		   守卫放到 100 ms；实测 100 秒（含赛道）启动后 underrun 0 / clicks 0。代价是声音延迟约 +28 ms。
		   关闭 3DS 倒带时仍用默认 32 ms。试过只把 waveOut 块从 10 ms 调到 20 ms：无效，故不改。 */
		if (_platform == RetroPlatform.ThreeDS && _rewindEnabled && _core != null && _core.SupportsFastState)
		{
			audioBaseMs = 60.0;
			if (audioGuardMs < 100.0) audioGuardMs = 100.0;
		}
		if (Environment.GetEnvironmentVariable("RETROTOOL_AUDIO_GUARD") != null)
		{
			double g;
			if (double.TryParse(Environment.GetEnvironmentVariable("RETROTOOL_AUDIO_GUARD"), out g)) audioGuardMs = g;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		double num3 = 0.0;
		_perfAt = Environment.TickCount;
		bool loopDiag = Environment.GetEnvironmentVariable("RETROTOOL_LOOP_DIAG") == "1";
		Stopwatch diagRun = new Stopwatch();
		Stopwatch diagWait = new Stopwatch();
		double diagRunMs = 0.0, diagWaitMs = 0.0, diagGuardMs = 0.0;
		int diagFrames = 0;
		int diagAt = Environment.TickCount;
		long diagLastCoreFrames = 0;
		while (_running)
		{
			/* 核心可以用 SET_SYSTEM_AV_INFO 改报帧率：Flycast 的 30fps 游戏（RE:CV 过 BIOS 后
			   就是 30fps 渲染）会把 timing.fps 从 59.945 改成 29.973，此时一次 retro_run
			   推进 2 个 vblank（音频 1470 样本而不是 735）。前端若仍按 60Hz 排帧，
			   游戏和音频都会变 2 倍速、音频队列每 240ms 丢一批。这里每帧核对一次并重新排帧。 */
			if (_core != null)
			{
				double nowFps = _core.AvInfo.timing.fps;
				if (_fpsCap > 0 && nowFps > _fpsCap) nowFps = _fpsCap;
				if (nowFps > 1.0 && Math.Abs(nowFps - num) > 0.05)
				{
					num = nowFps;
					num2 = 1000.0 / num;
					num3 = stopwatch.Elapsed.TotalMilliseconds;
				}
			}
			/* 手柄在渲染线程轮询：和 _core.Run() 同线程写入按钮，避免 UI 线程轮询
			   与核心读按钮之间的时序/可见性问题（键盘事件仍走 UI 线程）。 */
			if (_pollOnEmuThread)
			{
				PollGamepad();
			}
			if (_paused)
			{
				/* 暂停时也要执行 UI 线程投递的核心操作：倒带/逐帧回退要 unserialize + 重跑，
				   Flycast 这类 GL 核心的状态操作只能在这条线程（GL 上下文 current）做。 */
				lock (_emuLock)
				{
					ProcessEmuRequest();
				}
				if (_ndsFrameSync != null && _ndsFrameSync.Active)
				{
					_ndsFrameSync.Publish(_frameIndex, 1);
				}
				Thread.Sleep(10);
				num3 = stopwatch.Elapsed.TotalMilliseconds;
				continue;
			}
			// 对端暂停时这里也停住（不推进帧），否则单边跑飞、恢复后时间戳对不上
			if (_ndsFrameSync != null && _ndsFrameSync.Active && _ndsFrameSync.PeerReady() && _ndsFrameSync.PeerFlags() == 1)
			{
				_ndsFrameSync.Publish(_frameIndex, 0);
				Thread.Sleep(10);
				num3 = stopwatch.Elapsed.TotalMilliseconds;
				continue;
			}
			long ticks = stopwatch.Elapsed.Ticks;
			lock (_emuLock)
			{
				ProcessEmuRequest();
				double num4 = (double)(stopwatch.Elapsed.Ticks - ticks) * 1000.0 / 10000.0;
				if (num4 > MaxLockWaitMs)
				{
					MaxLockWaitMs = num4;
				}
				if (!_paused)
				{
					diagRun.Restart();
					RunOneFrame();
					diagRun.Stop();
					if (loopDiag) { diagRunMs += diagRun.Elapsed.TotalMilliseconds; diagFrames++; }
					_linkFrame++;
					if (!_fastForward)
					{
						int num5 = _core.SyncFrame((int)_linkFrame, 25);
						_perfFrames++;
						_perfSyncMs += num5;
						if (num5 > _perfSyncMax)
						{
							_perfSyncMax = num5;
						}
					}
				}
			}
			if (_fastForward)
			{
				continue;
			}
			if (_pacingReset)
			{
				_pacingReset = false;
				num3 = stopwatch.Elapsed.TotalMilliseconds;
			}
			/* 异步 NDS 联机时音频/帧都由 worker 产出，呈现循环必须走固定时钟分支；
			   不能再按 AudioQueuedMs 憋帧（缓冲垫高是 worker lead 的结果，不是要等待的信号）。 */
			bool flag = Math.Abs(_speed - 1f) < 0.001f && _core.AudioOpen && !_core.MuteAudio && _linkMode == LinkMode.Off
				&& !_core.NetpacketAsyncActive;
			if (flag && _legacyPacing)
			{
				int num6 = 0;
				while (_running && !_paused && !_fastForward && _core.AudioQueuedMs > 30.0 && num6 < 80)
				{
					int num7 = _core.PumpLink(1);
					if (num7 < 1)
					{
						Thread.Sleep(1 - num7);
					}
					num6++;
					GuardHits++;
				}
				num3 = stopwatch.Elapsed.TotalMilliseconds;
			}
			else if (flag)
			{
				int num8 = 0;
				diagWait.Restart();
				while (_running && !_paused && !_fastForward && _core.AudioQueuedMs > audioGuardMs && num8 < 200)
				{
					int num7 = _core.PumpLink(1);
					if (num7 < 1)
					{
						Thread.Sleep(1 - num7);
					}
					num8++;
					GuardHits++;
				}
				diagWait.Stop();
				if (loopDiag) diagGuardMs += diagWait.Elapsed.TotalMilliseconds;
				double totalMilliseconds = stopwatch.Elapsed.TotalMilliseconds;
				double audioTargetMs = audioBaseMs;
				if (audioJoinMs > 0.0)
				{
					if (!joinBoostSeen && _core.NetpacketReceived > 0)
					{
						joinBoostSeen = true;
						joinBoostUntil = Stopwatch.GetTimestamp() + (long)(audioJoinSec * Stopwatch.Frequency);
					}
					if (joinBoostSeen && Stopwatch.GetTimestamp() < joinBoostUntil)
						audioTargetMs = Math.Max(audioBaseMs, audioJoinMs);
				}
				double num9 = (_core.AudioQueuedMs - audioTargetMs) * 0.02;
				if (num9 > 0.6)
				{
					num9 = 0.6;
				}
				if (num9 < -0.6)
				{
					num9 = -0.6;
				}
				num3 += num2 + num9;
				double totalMilliseconds2 = stopwatch.Elapsed.TotalMilliseconds;
				if (num3 < totalMilliseconds2 - num2 * 2.0)
				{
					num3 = totalMilliseconds2;
				}
				double totalMilliseconds3 = stopwatch.Elapsed.TotalMilliseconds;
				if (Environment.GetEnvironmentVariable("RETROTOOL_NO_PACE") == "1") num3 = totalMilliseconds3;
				diagWait.Restart();
				FrameClock.WaitUntil(stopwatch, num3);
				diagWait.Stop();
				if (loopDiag) diagWaitMs += diagWait.Elapsed.TotalMilliseconds;
				double num10 = stopwatch.Elapsed.TotalMilliseconds - totalMilliseconds3;
				double num11 = stopwatch.Elapsed.TotalMilliseconds - totalMilliseconds;
				if (num11 > MaxPaceMs)
				{
					MaxPaceMs = num11;
				}
			}
			else
			{
				double num12 = num2 / (double)Math.Max(0.05f, _speed);
				num3 += num12;
				double totalMilliseconds4 = stopwatch.Elapsed.TotalMilliseconds;
				if (num3 < totalMilliseconds4 - num12 * 2.0)
				{
					num3 = totalMilliseconds4;
				}
				int num13 = (int)(num3 - totalMilliseconds4);
				if (num13 > 0)
				{
					diagWait.Restart();
					Thread.Sleep(num13);
					diagWait.Stop();
					if (loopDiag) diagWaitMs += diagWait.Elapsed.TotalMilliseconds;
				}
			}
			if (loopDiag && Environment.TickCount - diagAt >= 1000)
			{
				double secs = (Environment.TickCount - diagAt) / 1000.0;
				diagAt = Environment.TickCount;
				try
				{
					long fc = _core == null ? 0 : _core.FrameCount;
					long cf = fc - diagLastCoreFrames;
					diagLastCoreFrames = fc;
					string log = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "loop.log");
					Directory.CreateDirectory(Path.GetDirectoryName(log));
					File.AppendAllText(log, string.Format(
						"{0:HH:mm:ss} frames={1:0.0}/s core={2:0.0}/s run={3:0.00}ms wait={4:0.00}ms guard={5:0.00}ms queue={6:0}ms fps={7:0.###} num2={8:0.00} speed={9:0.00} lead={10:0.00}\r\n",
						DateTime.Now, diagFrames / secs, cf / secs, diagRunMs / Math.Max(1, diagFrames),
						diagWaitMs / secs, diagGuardMs / secs,
						_core == null ? 0 : _core.AudioQueuedMs,
						_core == null ? 0 : _core.AvInfo.timing.fps, num2, _speed,
						num3 - stopwatch.Elapsed.TotalMilliseconds), Encoding.UTF8);
				}
				catch
				{
				}
				diagFrames = 0;
				diagRunMs = 0;
				diagWaitMs = 0;
				diagGuardMs = 0;
			}
			if (_linkMode != LinkMode.Off && _perfFrames > 0 && Environment.TickCount - _perfAt >= 1000)
			{
				try
				{
					long num14 = Environment.TickCount - _perfAt;
					string contents = $"t={DateTime.Now:HH:mm:ss} fps={(double)_perfFrames * 1000.0 / (double)num14:0.0} sync_frames={_perfFrames} sync_ms={_perfSyncMs} sync_max={_perfSyncMax} audio_q={_core.AudioQueuedMs:0.0} q_min={((_qMin == double.MaxValue) ? (-1.0) : _qMin):0.0} q_max={_qMax:0.0}\r\n";
					string text = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
					Directory.CreateDirectory(text);
					File.AppendAllText(Path.Combine(text, "perf-" + Process.GetCurrentProcess().Id + ".txt"), contents);
				}
				catch
				{
				}
				_perfAt = Environment.TickCount;
				_perfFrames = 0;
				_perfSyncMs = 0L;
				_perfSyncMax = 0L;
				_qMin = double.MaxValue;
				_qMax = 0.0;
			}
		}
		/* N64/GC/Wii 的核心必须在渲染线程上收尾。mupen 的 retro_deinit 很快；
		   Dolphin 的 teardown（关 CPU/GPU 线程）在本前端会卡住，所以只“放掉引用”，
		   进程退出时由系统回收（实测关窗能立即返回）。 */
		if (_unloadCoreOnThreadExit && _core != null)
		{
			/* 先把存档落盘（UI 线程之后那次 SaveSram 会因已卸载而跳过），再在带 GL 上下文的线程上卸载。 */
			_unloadCoreOnThreadExit = false;
			try { SaveSram(); } catch { }
			try { _core.UnloadGame(); } catch { }
		}
		if (LoadsCoreOnEmuThread(_platform) && _core != null)
		{
			if (_platform == RetroPlatform.N64)
			{
				try { _core.Dispose(); } catch { }
				_core = null;
			}
			else if (_platform == RetroPlatform.PS3)
			{
				/* 重载同一个 ISO 时旧核心还占着文件句柄，新核心再打开同一路径会失败
				   （实测 Ctrl+R 报“核心无法加载这个 ROM”）。在渲染线程上先 retro_unload_game，
				   让它关掉光盘句柄；仍不做 retro_deinit（RPCS3 的 teardown 会崩）。
				   其它重核心（Dolphin/Flycast 等）暂不调用，避免引入新的收尾问题。 */
				try { _core.UnloadGame(); } catch { }
			}
			_coreDisposedOnEmuThread = true;
		}
	}

	protected override void OnShown(EventArgs e)
	{
		base.OnShown(e);
		/* 调试模式：RETROTOOL_DEBUG=1 启动即开（音频示波器也一起起来），F4 可随时切 */
		if (_debugMode) SetDebugMode(true);
		if (_contentSizeOverride.HasValue)
		{
			/* 句柄已创建，按设备像素落一次（300% DPI 下也能拿到真正的 1280×720 内容区）。 */
			ApplyContentSizeOverride();
		}
		else if (_scaleMode == ScaleMode.Integer && HasGame)
		{
			/* 启动就是“整数倍”时也吸附到帧尺寸整数倍：1× 即原生 720p 窗口。 */
			SnapWindowToInteger();
		}
		if (_failed)
		{
			Close();
			return;
		}
		StartWfcAutoDrive();
		if (!_smoke)
		{
			TryArrangeWindows();
		}
		if (_ndsDualScreen && _bottomForm != null && !_bottomForm.IsDisposed && _bottomAutoAligned)
		{
			FitMainForDualStack();
			AlignAndFitBottom();
			UpdateBottomMenuState();
		}
		if (Environment.GetEnvironmentVariable("RETROTOOL_OPEN_MEMCARD") == "1")
		{
			BeginInvoke((MethodInvoker)delegate { OpenMemoryCardManager(); });
		}
		if (Environment.GetEnvironmentVariable("RETROTOOL_OPEN_SETTINGS") == "1")
		{
			/* 自动化验收：启动后自动打开系统设置（只用于测试脚本）。 */
			BeginInvoke((MethodInvoker)delegate { OpenSystemSettings(); });
		}
		if (!_smoke)
		{
			return;
		}
		System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
		t.Interval = 2500;
		t.Tick += delegate
		{
			t.Stop();
			try
			{
				using (Bitmap bitmap = new Bitmap(base.ClientSize.Width, base.ClientSize.Height))
				{
					DrawToBitmap(bitmap, new Rectangle(0, 0, base.ClientSize.Width, base.ClientSize.Height));
					bitmap.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "smoke-shot.png"), ImageFormat.Png);
				}
				StringBuilder stringBuilder = new StringBuilder();
				stringBuilder.Append("audio_open=").Append(_core.AudioOpen).Append('\n');
				stringBuilder.Append("audio_rate=").Append(_core.AudioRate).Append('\n');
				stringBuilder.Append("audio_input_rate=").Append(_core.AudioInputRate).Append('\n');
				stringBuilder.Append("audio_stats=").Append(_core.AudioStats()).Append('\n');
				stringBuilder.Append("audio_device=").Append(_core.AudioOutputName).Append('\n');
				stringBuilder.Append("audio_volume=").Append(_core.AudioVolume.ToString("0.00")).Append('\n');
				stringBuilder.Append("dpi=").Append(Dpi.Factor.ToString("0.00")).Append('\n');
				stringBuilder.Append("screen=").Append(Screen.PrimaryScreen.Bounds.Width).Append('x')
					.Append(Screen.PrimaryScreen.Bounds.Height)
					.Append('\n');
				stringBuilder.Append("audio_buffer_ms=").Append(_core.AudioBufferMs.ToString("0.0")).Append('\n');
				stringBuilder.Append("audio_queued_ms=").Append(_core.AudioQueuedMs.ToString("0.0")).Append('\n');
				stringBuilder.Append("audio_q_min=").Append((_qMin == double.MaxValue) ? (-1.0) : _qMin).Append('\n');
				stringBuilder.Append("audio_q_max=").Append(_qMax).Append('\n');
				stringBuilder.Append("scale=").Append(_scaleMode.ToString()).Append('\n');
				stringBuilder.Append("platform=").Append(Platforms.Name(_platform)).Append('\n');
				stringBuilder.Append("core_path=").Append(_activeCorePath ?? "").Append('\n');
				stringBuilder.Append("core_name=").Append(_core.CoreName ?? "").Append('\n');
				stringBuilder.Append("core_version=").Append(_core.CoreVersion ?? "").Append('\n');
				stringBuilder.Append("bootanim=").Append(_bootAnimation ? "On" : "Off").Append('\n');
				stringBuilder.Append("gbmodel=").Append(_gbModelChoice).Append('\n');
				stringBuilder.Append("gbpal=").Append(_gbPalette).Append('\n');
				stringBuilder.Append("pspres=").Append(_pspResolution).Append('\n');
				stringBuilder.Append("pspcpu=").Append(_pspCpuCore).Append('\n');
				stringBuilder.Append("pspfs=").Append(_pspAutoFrameSkip ? "On" : "Off").Append('\n');
				stringBuilder.Append("pspfastmem=").Append(_pspFastMemory ? "On" : "Off").Append('\n');
				stringBuilder.Append("pspdup=").Append(_pspFrameDup ? "On" : "Off").Append('\n');
		stringBuilder.Append("ssregion=").Append(string.IsNullOrEmpty(_ssRegion) ? "auto" : _ssRegion).Append('\n');
		stringBuilder.Append("sscart=").Append(string.IsNullOrEmpty(_ssCart) ? "auto" : _ssCart).Append('\n');
				stringBuilder.Append("sgbborders=").Append(_sgbBorders ? "On" : "Off").Append('\n');
				stringBuilder.Append("ndslayout=").Append(_ndsLayout).Append('\n');
				stringBuilder.Append("ndsconsole=").Append(_ndsConsoleMode).Append('\n');
				stringBuilder.Append("ndsview=").Append(string.IsNullOrEmpty(_ndsViewPreference) ? "Split" : _ndsViewPreference).Append('\n');
		stringBuilder.Append("ndsportrait=Off").Append('\n');
				stringBuilder.Append("ndsdual=").Append(_ndsViewPreference == "Free" ? "On" : "Off").Append('\n');
		stringBuilder.Append("threeddual=").Append(_threeDsDualPreference ? "On" : "Off").Append('\n');
		stringBuilder.Append("threedportrait=Off").Append('\n');
				stringBuilder.Append("ndsbottom=").Append(BoundsToString(_ndsBottomBounds)).Append('\n');
		stringBuilder.Append("wiiuview=").Append(string.IsNullOrEmpty(_wiiuView) ? "Both" : _wiiuView).Append('\n');
		stringBuilder.Append("wiiubottom=").Append(BoundsToString(_wiiuBottomBounds)).Append('\n');
		stringBuilder.Append("ndsbottomauto=").Append(_bottomAutoAligned ? "On" : "Off").Append('\n');
				stringBuilder.Append("ndsfreetop=").Append(NormRectToString(_ndsTopNorm)).Append('\n');
				stringBuilder.Append("ndsfreebottom=").Append(NormRectToString(_ndsBottomNorm)).Append('\n');
				stringBuilder.Append("ndsgba=").Append((_ndsGbaPath == null) ? "" : Path.GetFileName(_ndsGbaPath)).Append('\n');
				stringBuilder.Append("windowfree=").Append(_windowFree ? "On" : "Off").Append('\n');
				stringBuilder.Append("link_menu=").Append(_miLink != null && _miLink.Enabled).Append('\n');
				stringBuilder.Append("av=").Append(_core.AvInfo.geometry.base_width).Append('x')
					.Append(_core.AvInfo.geometry.base_height)
					.Append('\n');
				StringBuilder stringBuilder2 = new StringBuilder();
				MemoryRegion[] memoryRegions = _core.MemoryRegions;
				foreach (MemoryRegion memoryRegion in memoryRegions)
				{
					stringBuilder2.Append(memoryRegion.Name).Append(':').Append(memoryRegion.Length)
						.Append(' ');
				}
				stringBuilder.Append("regions=").Append(stringBuilder2.ToString()).Append('\n');
				File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "smoke-info.txt"), stringBuilder.ToString());
			}
			catch
			{
			}
			Close();
		};
		t.Start();
	}

	private int _resizeCount;
	private int _emuFrames;
	private long _rateAt;
	private int _ratePaints;
	protected override void OnResize(EventArgs e)
	{
		base.OnResize(e);
		if (Environment.GetEnvironmentVariable("RETROTOOL_RESIZE_LOG") == "1" && _resizeCount < 400)
		{
			_resizeCount++;
			try
			{
				File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "resize.log"),
					DateTime.Now.ToString("HH:mm:ss.fff") + " #" + _resizeCount + " client=" + ClientSize + " state=" + WindowState + Environment.NewLine);
			}
			catch { }
		}
		Invalidate();
		/* MenuStrip 是子窗口：父窗口 Invalidate 不会重画它，最大化/还原后右上角会缺一块，
		   鼠标划过（触发它自己的重画）才恢复。这里显式让它立即重画。 */
		if (_menu != null && !_menu.IsDisposed)
		{
			_menu.Invalidate();
		}
	}

	protected override void WndProc(ref Message m)
	{
		if (m.Msg == 32769)
		{
			Interlocked.Exchange(ref _repaintPending, 0);
			if (_core != null)
			{
				_core.FrameReady = false;
			}
			if (base.WindowState != FormWindowState.Minimized)
			{
				// 只异步失效；4K 最大化时每帧同步 Update 会把 UI 线程占满，导致点击/关闭无响应。
				Invalidate();
			}
			if (_bottomForm != null && !_bottomForm.IsDisposed)
			{
				_bottomForm.RenderNow();
			}
			m.Result = IntPtr.Zero;
			return;
		}
		if (m.Msg == WM_RETROTOOL_TILE)
		{
			int num = m.WParam.ToInt32();
			ApplyTileLayout(num & 0xFF, (num >> 8) & 0xFF, (num >> 16) & 0xFF);
			m.Result = IntPtr.Zero;
			return;
		}
		base.WndProc(ref m);
		if (m.Msg != 132 || m.Result.ToInt32() != 1)
		{
			return;
		}
		int num2 = HitTestResizeBorder(m.LParam);
		if (num2 != 1)
		{
			m.Result = new IntPtr(num2);
		}
		else if (_windowFree && !_fullscreen)
		{
			long num3 = m.LParam.ToInt64();
			int num4 = (short)(num3 & 0xFFFF);
			int num5 = (short)((num3 >> 16) & 0xFFFF);
			Point p = PointToClient(new Point(num4, num5));
			int num6 = ((_menu != null && _menu.Visible) ? _menu.Height : 0);
			if (p.Y >= num6 && !NdsFreePointOnScreen(p))
			{
				m.Result = new IntPtr(2);
			}
		}
	}

	private int HitTestResizeBorder(IntPtr lParam)
	{
		if (_fullscreen || base.WindowState != FormWindowState.Normal)
		{
			return 1;
		}
		long num = lParam.ToInt64();
		int num2 = (short)(num & 0xFFFF);
		int num3 = (short)((num >> 16) & 0xFFFF);
		Point point = PointToClient(new Point(num2, num3));
		int num4 = Dpi.S(10);
		int num5 = base.ClientSize.Width;
		int num6 = base.ClientSize.Height;
		int num7 = ((_menu != null && _menu.Visible) ? _menu.Height : 0);
		bool flag = point.Y >= 0 && point.Y < num7;
		bool flag2 = !flag && point.X >= 0 && point.X < num4;
		bool flag3 = !flag && point.X <= num5 && point.X >= num5 - num4;
		bool flag4 = false;
		bool flag5 = point.Y <= num6 && point.Y >= num6 - num4;
		if (flag2 && flag4)
		{
			return 13;
		}
		if (flag3 && flag4)
		{
			return 14;
		}
		if (flag2 && flag5)
		{
			return 16;
		}
		if (flag3 && flag5)
		{
			return 17;
		}
		if (flag2)
		{
			return 10;
		}
		if (flag3)
		{
			return 11;
		}
		if (flag4)
		{
			return 12;
		}
		if (flag5)
		{
			return 15;
		}
		return 1;
	}

	private void RestoreAfterPeersGone()
	{
		if (!_tiledByPeer || _windowFree || !HasGame || base.IsDisposed)
		{
			return;
		}
		_tiledByPeer = false;
		_bottomAutoAligned = true;
		if (_ndsDualScreen && _ndsPortrait)
		{
			ArrangeNdsPortraitDual();
		}
		else if (_ndsDualScreen)
		{
			FitMainForDualStack();
			AlignAndFitBottom();
		}
		else
		{
			ApplyDefaultWindowSize();
			Screen screen = Screen.FromRectangle(base.Bounds) ?? Screen.PrimaryScreen;
			Rectangle wa = screen.WorkingArea;
			base.Location = new Point(wa.Left + Math.Max(0, (wa.Width - base.Width) / 2),
				wa.Top + Math.Max(0, (wa.Height - base.Height) / 2));
		}
		Invalidate();
		try { SaveSettings(SettingsPath); } catch { }
	}

	private void TryArrangeWindows()
	{
		// 每个 WFC profile 是一个独立在线身份，不参与“同进程名窗口自动平铺”。
		// 旧逻辑会在第二实例启动时 Activate 两个模拟器并把第一实例从最小化还原，
		// 既抢焦点，也会被当成本地双开窗口组；WFC 必须保持各自独立、后台可运行。
		if (!string.IsNullOrEmpty(_wfcProfile) && _ndsLinkRole == 0) return;
		if (_windowFree)
		{
			return;
		}
		List<PeerWindow> list = FindOtherMainWindows();
		int num = list.Count + 1;
		if (num > 4)
		{
			SetPlayerSlot(0);
			return;
		}
		if (num == 1)
		{
			RestoreAfterPeersGone();
			SetPlayerSlot(0);
			return;
		}
		PeerWindow peerWindow = list[0];
		for (int i = 1; i < list.Count; i++)
		{
			if (list[i].Started < peerWindow.Started)
			{
				peerWindow = list[i];
			}
		}
		int num2 = ScreenIndexOf(Screen.FromHandle(peerWindow.Handle));
		List<PeerWindow> list2 = new List<PeerWindow>(list);
		Process currentProcess = Process.GetCurrentProcess();
		PeerWindow peerWindow2 = new PeerWindow();
		peerWindow2.Handle = base.Handle;
		peerWindow2.Pid = currentProcess.Id;
		try
		{
			peerWindow2.Started = currentProcess.StartTime;
		}
		catch
		{
			peerWindow2.Started = DateTime.MinValue;
		}
		list2.Add(peerWindow2);
		list2.Sort(delegate(PeerWindow a, PeerWindow b)
		{
			int num5 = a.Started.CompareTo(b.Started);
			return (num5 != 0) ? num5 : a.Pid.CompareTo(b.Pid);
		});
		int num3 = ((num != 2) ? 1 : 0);
		for (int i = 0; i < list2.Count; i++)
		{
			int num4 = i + 1;
			if (list2[i].Handle == base.Handle)
			{
				ApplyTileLayout(num4, num3, num2);
				continue;
			}
			int value = (num2 << 16) | (num3 << 8) | num4;
			PostMessage(list2[i].Handle, WM_RETROTOOL_TILE, new IntPtr(value), IntPtr.Zero);
		}
		Activate();
	}

	private static int ScreenIndexOf(Screen screen)
	{
		Screen[] allScreens = Screen.AllScreens;
		for (int i = 0; i < allScreens.Length; i++)
		{
			if (string.Equals(allScreens[i].DeviceName, screen.DeviceName, StringComparison.OrdinalIgnoreCase))
			{
				return i;
			}
		}
		return 0;
	}

	private static List<PeerWindow> FindOtherMainWindows()
	{
		List<PeerWindow> list = new List<PeerWindow>();
		Process currentProcess = Process.GetCurrentProcess();
		int id = currentProcess.Id;
		string processName = currentProcess.ProcessName;
		string executablePath = Application.ExecutablePath;
		Process[] processesByName = Process.GetProcessesByName(processName);
		foreach (Process process in processesByName)
		{
			if (process.Id == id)
			{
				process.Dispose();
				continue;
			}
			try
			{
				string text = null;
				try
				{
					text = process.MainModule.FileName;
				}
				catch
				{
				}
				if (text != null && !string.Equals(text, executablePath, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				process.Refresh();
				IntPtr mainWindowHandle = process.MainWindowHandle;
				if (!(mainWindowHandle == IntPtr.Zero))
				{
					PeerWindow peerWindow = new PeerWindow();
					peerWindow.Handle = mainWindowHandle;
					peerWindow.Pid = process.Id;
					try
					{
						peerWindow.Started = process.StartTime;
					}
					catch
					{
						peerWindow.Started = DateTime.MinValue;
					}
					list.Add(peerWindow);
				}
			}
			catch
			{
			}
			finally
			{
				process.Dispose();
			}
		}
		return list;
	}

	private void ApplyTileLayout(int slot, int mode, int screenIndex)
	{
		if (base.IsDisposed || !base.IsHandleCreated)
		{
			return;
		}
		_tiledByPeer = true;
		try
		{
			if (_fullscreen)
			{
				ToggleFullscreen();
			}
			if (base.WindowState != FormWindowState.Normal)
			{
				base.WindowState = FormWindowState.Normal;
			}
			SetPlayerSlot(slot);
			Screen[] allScreens = Screen.AllScreens;
			if (screenIndex < 0 || screenIndex >= allScreens.Length)
			{
				screenIndex = 0;
			}
			Rectangle workingArea = allScreens[screenIndex].WorkingArea;
			int num = workingArea.Width / 2;
			int num2 = workingArea.Height / 2;
			Rectangle bounds;
			if (mode == 0)
			{
				bounds = ((slot == 2) ? new Rectangle(workingArea.Left + num, workingArea.Top, workingArea.Width - num, workingArea.Height) : new Rectangle(workingArea.Left, workingArea.Top, num, workingArea.Height));
			}
			else
			{
				switch (slot)
				{
				default:
					return;
				case 1:
					bounds = new Rectangle(workingArea.Left, workingArea.Top, num, num2);
					break;
				case 2:
					bounds = new Rectangle(workingArea.Left + num, workingArea.Top, workingArea.Width - num, num2);
					break;
				case 3:
					bounds = new Rectangle(workingArea.Left, workingArea.Top + num2, num, workingArea.Height - num2);
					break;
				case 4:
					bounds = new Rectangle(workingArea.Left + num, workingArea.Top + num2, workingArea.Width - num, workingArea.Height - num2);
					break;
				}
			}
			base.Bounds = bounds;
		}
		catch
		{
		}
	}

	private void SetPlayerSlot(int slot)
	{
		if (slot < 0 || slot > 4)
		{
			slot = 0;
		}
		bool flag = _playerSlot != slot;
		_playerSlot = slot;
		UpdatePlayerButton();
		if (flag)
		{
			UpdateTitle();
			Invalidate();
		}
	}

	private void UpdatePlayerButton()
	{
		if (_miPlayerInfo == null)
		{
			return;
		}
		bool flag = _playerSlot >= 1;
		_miPlayerInfo.Visible = flag;
		if (flag)
		{
			_miPlayerInfo.Text = PlayerDisplayName;
			_miPlayerInfo.ToolTipText = "玩家" + _playerSlot + "，点击修改名称";
			if (_menu != null)
			{
				_menu.PerformLayout();
			}
		}
	}

	private void EditPlayerName()
	{
		if (_playerSlot < 1)
		{
			return;
		}
		using PlayerNameForm playerNameForm = new PlayerNameForm("玩家 " + _playerSlot + " 名称", PlayerDisplayName);
		if (playerNameForm.ShowDialog(this) == DialogResult.OK)
		{
			string text = playerNameForm.PlayerName;
			if (text == null)
			{
				text = "";
			}
			text = text.Trim();
			if (text.Length > 10)
			{
				text = text.Substring(0, 10);
			}
			if (string.Equals(text, "玩家" + _playerSlot, StringComparison.Ordinal))
			{
				text = "";
			}
			_playerCustomName = text;
			UpdatePlayerButton();
		}
	}

	protected override void OnDeactivate(EventArgs e)
	{
		base.OnDeactivate(e);
		_windowActive = false;
		if (_core == null)
		{
			return;
		}
		StopRewind();
		ReleaseAllButtons();
		_frameCombo.Clear();
		try
		{
			BeginInvoke(new Action(ApplyInactiveIfReallyInactive));
		}
		catch
		{
			ApplyInactiveIfReallyInactive();
		}
	}

	private bool IsOwnWindowForeground()
	{
		IntPtr foregroundWindow = GetForegroundWindow();
		if (foregroundWindow == IntPtr.Zero)
		{
			return false;
		}
		if (foregroundWindow == base.Handle)
		{
			return true;
		}
		if (_bottomForm != null && !_bottomForm.IsDisposed && foregroundWindow == _bottomForm.Handle)
		{
			return true;
		}
		return false;
	}

	private void ApplyInactiveIfReallyInactive()
	{
		if (_core == null || base.IsDisposed || IsOwnWindowForeground())
		{
			return;
		}
		if (_inactiveMode == InactiveMode.Pause)
		{
			if (!_paused)
			{
				_autoPaused = true;
				_paused = true;
				UpdateTitle();
				Invalidate();
			}
		}
		else if (_inactiveMode == InactiveMode.Volume20)
		{
			_inactiveVolumeDropped = true;
			ApplyVolume();
		}
	}

	private void RestoreInactiveEffects()
	{
		if (_core == null)
		{
			return;
		}
		if (_memoryForm != null && !_memoryForm.IsDisposed)
		{
			_paused = false;
			UpdateTitle();
			Invalidate();
		}
		if (_inactiveMode == InactiveMode.Pause)
		{
			if (_autoPaused)
			{
				_autoPaused = false;
				_paused = false;
				UpdateTitle();
				Invalidate();
			}
		}
		else if (_inactiveMode == InactiveMode.Volume20)
		{
			_inactiveVolumeDropped = false;
			ApplyVolume();
		}
	}

	protected override void OnActivated(EventArgs e)
	{
		base.OnActivated(e);
		_windowActive = true;
		RestoreInactiveEffects();
	}

	internal void NotifyAuxWindowActive()
	{
		RestoreInactiveEffects();
	}

	internal void NotifyAuxWindowInactive()
	{
		try
		{
			BeginInvoke(new Action(ApplyInactiveIfReallyInactive));
		}
		catch
		{
			ApplyInactiveIfReallyInactive();
		}
	}

	private void OnCoreFrameDone()
	{
		if (Environment.GetEnvironmentVariable("RETROTOOL_NO_PAINT") == "1") return;
		if (_legacyRepaint || Interlocked.Exchange(ref _repaintPending, 1) != 0)
		{
			return;
		}
		try
		{
			if (base.IsHandleCreated)
			{
				PostMessage(base.Handle, 32769, IntPtr.Zero, IntPtr.Zero);
			}
		}
		catch
		{
		}
	}

	/// <summary>
	/// WiiU 单窗口：电视在上、PAD 在下，两块都按 16:9 铺到同一宽度，中间不留固定间距。
	/// 核心给的是左右并排的 Both (Full) 合帧，这里重新合成成上下。
	/// </summary>
	private void DrawWiiUBoth(Graphics g, Bitmap frame, Rectangle area, int top)
	{
		if (!ScreenGeometry.IsWiiUTwoScreenFrame(frame))
		{
			// 旧核心/没认出 Both (Full)：按单屏画，避免把同一张图上下画两遍。
			Rectangle single = FrameDestRect(frame, area, top);
			g.InterpolationMode = InterpolationMode.NearestNeighbor;
			g.PixelOffsetMode = PixelOffsetMode.Half;
			g.DrawImage(frame, single);
			return;
		}
		Rectangle tv, pad;
		WiiUStackRects(area, top, out tv, out pad);
		if (tv.Width <= 0 || pad.Width <= 0) return;
		Rectangle tvSrc = ScreenGeometry.WiiUTvRect(frame);
		Rectangle padSrc = ScreenGeometry.WiiUPadRect(frame);
		if (tvSrc.Width < 2 || padSrc.Width < 2) return;
		g.InterpolationMode = InterpolationMode.NearestNeighbor;
		g.PixelOffsetMode = PixelOffsetMode.Half;
		g.DrawImage(frame, tv, tvSrc, GraphicsUnit.Pixel);
		g.DrawImage(frame, pad, padSrc, GraphicsUnit.Pixel);
	}

	/// <summary>单窗口 WiiU 的上下画面矩形（客户区坐标，已扣菜单和边框）。</summary>
	private void WiiUStackRects(Rectangle area, int top, out Rectangle tv, out Rectangle pad)
	{
		tv = Rectangle.Empty;
		pad = Rectangle.Empty;
		int availW = Math.Max(1, area.Width);
		int availH = Math.Max(1, area.Height - top);
		const double tvAspect = 16.0 / 9.0;
		const double padAspect = (double)ScreenGeometry.WiiUGamePadWidth / ScreenGeometry.WiiUGamePadHeight;
		// 同宽上下叠放：W/tvAspect + W/padAspect = availH
		double w = Math.Min(availW, availH / (1.0 / tvAspect + 1.0 / padAspect));
		int dw = Math.Max(1, (int)Math.Round(w));
		int tvH = Math.Max(1, (int)Math.Round(dw / tvAspect));
		int padH = Math.Max(1, (int)Math.Round(dw / padAspect));
		int totalH = tvH + padH;
		int x = area.X + (area.Width - dw) / 2;
		int y = area.Y + top + Math.Max(0, (availH - totalH) / 2);
		if (totalH > availH)
		{
			// 高度不够时按高度回缩，避免 PAD 被窗口底边裁掉。
			double s = (double)availH / totalH;
			dw = Math.Max(1, (int)Math.Round(dw * s));
			tvH = Math.Max(1, (int)Math.Round(tvH * s));
			padH = Math.Max(1, (int)Math.Round(padH * s));
			totalH = tvH + padH;
			x = area.X + (area.Width - dw) / 2;
			y = area.Y + top + Math.Max(0, (availH - totalH) / 2);
		}
		tv = new Rectangle(x, y, dw, tvH);
		pad = new Rectangle(x, y + tvH, dw, padH);
	}

	private void DrawThreeDsSplit(Graphics g, Bitmap frame, Rectangle area, int top)
	{
		Rectangle inner = new Rectangle(area.X, area.Y + top, area.Width, Math.Max(1, area.Height - top));
		Rectangle topRect, bottomRect;
		int gap;
		ScreenGeometry.ThreeDsSplitLayout(frame.Width, frame.Height, ScreenGeometry.ThreeDsRealGapPx, inner,
			out topRect, out bottomRect, out gap);
		if (topRect.Width <= 0 || bottomRect.Width <= 0) return;
		/* 3DS 下屏是 4:3、上屏 5:3：下屏两侧本来会露出黑色背景，和纯黑画面混在一起分不清边界。
		   先把整块内容区铺成转轴同色，再画两屏/转轴，并给下屏描一圈边。 */
		Color hinge = Color.FromArgb(22, 24, 28);
		using (SolidBrush fill = new SolidBrush(hinge)) g.FillRectangle(fill, inner);
		g.InterpolationMode = InterpolationMode.NearestNeighbor;
		g.PixelOffsetMode = PixelOffsetMode.Half;
		g.DrawImage(frame, topRect, new Rectangle(0, 0, 400, 240), GraphicsUnit.Pixel);
		/* 下屏按真机做成圆角：先按圆角裁剪画面，再画一圈略厚的边框。 */
		int radius = Math.Max(4, (int)Math.Round(bottomRect.Width * 0.022));
		using (GraphicsPath path = RoundedRect(bottomRect, radius))
		{
			GraphicsState state = g.Save();
			g.SetClip(path);
			g.DrawImage(frame, bottomRect, new Rectangle(40, 240, 320, 240), GraphicsUnit.Pixel);
			g.Restore(state);
			using (Pen edge = new Pen(Color.FromArgb(60, 64, 72), Math.Max(2f, bottomRect.Width / 150f)))
			{
				g.DrawPath(edge, path);
			}
		}
		Rectangle band = new Rectangle(topRect.X, topRect.Bottom, topRect.Width, gap);
		using (SolidBrush b = new SolidBrush(hinge)) g.FillRectangle(b, band);
		using (Pen edge = new Pen(Color.FromArgb(60, 64, 72)))
		{
			g.DrawLine(edge, band.Left, band.Top, band.Right - 1, band.Top);
			g.DrawLine(edge, band.Left, band.Bottom - 1, band.Right - 1, band.Bottom - 1);
		}
	}

	/// <summary>圆角矩形路径（给 3DS 下屏裁剪/描边用）。</summary>
	private void DrawThreeDsPortraitSplit(Graphics g, Bitmap frame, Rectangle area, int top)
	{
		Rectangle inner = new Rectangle(area.X, area.Y + top, area.Width, Math.Max(1, area.Height - top));
		ScreenGeometry.ThreeDsPortraitLayout(inner, out var topRect, out var bottomRect, out var gap);
		if (topRect.Width <= 0 || bottomRect.Width <= 0) return;
		using (SolidBrush fill = new SolidBrush(Color.FromArgb(22, 24, 28))) g.FillRectangle(fill, inner);
		g.InterpolationMode = InterpolationMode.NearestNeighbor;
		g.PixelOffsetMode = PixelOffsetMode.Half;
		ScreenGeometry.DrawRotatedScreen(g, frame, new Rectangle(0, 0, 400, 240), topRect, PortraitClockwise);
		ScreenGeometry.DrawRotatedScreen(g, frame, new Rectangle(40, 240, 320, 240), bottomRect, PortraitClockwise);
		Rectangle band = new Rectangle(topRect.Right, Math.Min(topRect.Top, bottomRect.Top),
			gap, Math.Max(topRect.Height, bottomRect.Height));
		DrawNdsHingeVertical(g, band);
	}

	private static GraphicsPath RoundedRect(Rectangle r, int radius)
	{
		GraphicsPath path = new GraphicsPath();
		int d = Math.Max(2, radius * 2);
		if (d > r.Width) d = r.Width;
		if (d > r.Height) d = r.Height;
		path.AddArc(r.X, r.Y, d, d, 180, 90);
		path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
		path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
		path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
		path.CloseFigure();
		return path;
	}

	/// <summary>窗口客户区尺寸：图片完整显示（不裁切、不变形），大图按屏幕等比缩小，小图保持原尺寸。</summary>
	internal static Size ClientSizeForBackground(int iw, int ih, int maxW, int maxH, int menuH)
	{
		if (iw <= 0 || ih <= 0) return Size.Empty;
		float scale = Math.Min(1f, Math.Min((float)maxW / iw, (float)maxH / ih));
		int w = Math.Max(1, (int)Math.Round(iw * scale));
		int h = Math.Max(1, (int)Math.Round(ih * scale));
		return new Size(w, h + menuH);
	}

	/// <summary>按背景图调整主窗口：客户区正好等于图片显示尺寸（含菜单高度），并在当前屏幕居中。</summary>
	private void ApplyBackgroundWindowSize()
	{
		if (_windowFree || _fullscreen || HasGame) return;
		Bitmap bitmap = EnsureBackground();
		if (bitmap == null) return;
		Rectangle working = Screen.FromControl(this).WorkingArea;
		int chromeW = Math.Max(0, Width - ClientSize.Width);
		int chromeH = Math.Max(0, Height - ClientSize.Height);
		int menuH = (_menu != null && _menu.Visible) ? _menu.Height : 0;
		Size want = ClientSizeForBackground(bitmap.Width, bitmap.Height,
			Math.Max(160, working.Width - chromeW), Math.Max(120, working.Height - chromeH - menuH), menuH);
		if (want.IsEmpty) return;
		ClientSize = want;
		Location = new Point(working.Left + (working.Width - Width) / 2,
			working.Top + (working.Height - Height) / 2);
		Invalidate();
	}

	private void DrawBackdrop(Graphics g)
	{
		Bitmap bitmap = EnsureBackground();
		if (bitmap != null)
		{
			Rectangle contentArea = ContentArea;
			if (contentArea.Width > 0 && contentArea.Height > 0)
			{
				float val = (float)contentArea.Width / (float)bitmap.Width;
				float val2 = (float)contentArea.Height / (float)bitmap.Height;
				float num = Math.Max(val, val2);
				int num2 = (int)Math.Ceiling((float)bitmap.Width * num);
				int num3 = (int)Math.Ceiling((float)bitmap.Height * num);
				Rectangle rect = new Rectangle(contentArea.X + (contentArea.Width - num2) / 2, contentArea.Y + (contentArea.Height - num3) / 2, num2, num3);
				InterpolationMode interpolationMode = g.InterpolationMode;
				g.InterpolationMode = InterpolationMode.HighQualityBicubic;
				g.PixelOffsetMode = PixelOffsetMode.HighQuality;
				g.DrawImage(bitmap, rect);
				g.InterpolationMode = interpolationMode;
			}
		}
	}

	private void LogBackground(string message)
	{
		try
		{
			string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
			Directory.CreateDirectory(dir);
			File.AppendAllText(Path.Combine(dir, "bg.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + "\r\n", Encoding.UTF8);
		}
		catch { }
	}

	private Bitmap EnsureBackground()
	{
		if (string.IsNullOrEmpty(_backgroundImage))
		{
			return null;
		}
		if (_backgroundBitmap != null && string.Equals(_backgroundLoadedFrom, _backgroundImage, StringComparison.OrdinalIgnoreCase))
		{
			return _backgroundBitmap;
		}
		ReleaseBackground();
		try
		{
			if (!File.Exists(_backgroundImage))
			{
				LogBackground("missing: " + _backgroundImage);
				return null;
			}
			using (FileStream stream = File.OpenRead(_backgroundImage))
			{
				_backgroundBitmap = new Bitmap(stream);
			}
			_backgroundLoadedFrom = _backgroundImage;
			LogBackground("loaded: " + _backgroundImage + " (" + _backgroundBitmap.Width + "x" + _backgroundBitmap.Height + ")");
			return _backgroundBitmap;
		}
		catch (Exception ex)
		{
			LogBackground("load failed: " + _backgroundImage + " : " + ex.Message);
			ReleaseBackground();
			return null;
		}
	}

	private void ReleaseBackground()
	{
		if (_backgroundBitmap != null)
		{
			_backgroundBitmap.Dispose();
			_backgroundBitmap = null;
		}
		_backgroundLoadedFrom = null;
	}

	/// <summary>
	/// WinForms 在 OnPaint 之前会先按 BackColor 填一遍整窗（GDI+）。4K 最大化是 830 万像素，
	/// 而我们的 OnPaint 每帧本来就会把整块画面/黑边画满，这遍填充是纯浪费；
	/// RETROTOOL_NO_BGPAINT=1 时跳过（Opaque 样式 + 本方法空实现）。
	/// 直画（没开双缓冲）时也必须跳过：主题浅色（240）那一刷会被合成器呈现出来，就是"闪白"
	/// ——22:2x 实测：dbuf off 有 6.7% 采样打到 240，跳过背景擦除后 0 个。
	/// </summary>
	protected override void OnPaintBackground(PaintEventArgs e)
	{
		if (_noBgPaint) return;
		/* 只要在跑游戏，OnPaint 就会把整块画面区自己填满（直画=补黑边，缓冲=整块刷黑），
		   所以不需要 WinForms 再擦一遍背景。而且 GDI+ 的背景填充是**延迟落地**的：
		   它会在 OnPaint 里的 BitBlt 之后才写进窗口 DC，把画面盖成主题浅色 240
		   ——22:3x 实测：不跳过背景时窗口大部分时间发白、画面一阵一阵才出来。 */
		if (_core != null && HasGame) return;
		base.OnPaintBackground(e);
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		/* 这一帧用"自己的一次性缓冲"（原子提交）还是直画窗口（最快）——见 UsePaintBackBuffer() */
		Graphics g = e.Graphics;
		PaintBuffer buffer = null;
		if (UsePaintBackBuffer())
		{
			if (_paintBuffer == null) _paintBuffer = new PaintBuffer();
			if (_paintBuffer.Ensure(ClientSize.Width, ClientSize.Height))
			{
				buffer = _paintBuffer;
				g = buffer.Graphics;
				_paintBufActive = true;
			}
			else
			{
				_paintBuffer.Dispose();
				_paintBuffer = null;
			}
		}
		/* 每帧对齐一次双缓冲策略：窗口尺寸（含最大化/全屏）随时在变，按当前客户区像素数决定 */
		UpdateDoubleBufferingPolicy();
		/* 验收用钩子：RETROTOOL_SCALE_MODE=integer|fit|stretch 强制缩放模式。
		   每帧对齐一次是故意的——RETROTOOL_WIN 会在启动时把模式改成 Integer，
		   这里要保证"最终生效的是环境变量指定的那个"。 */
		if (_scaleModeEnvValue == null)
			_scaleModeEnvValue = Environment.GetEnvironmentVariable("RETROTOOL_SCALE_MODE") ?? "";
		if (_scaleModeEnvValue.Length > 0)
		{
			if (!_scaleModeEnvApplied)
			{
				/* 记下本来该用的模式：SaveSettings 仍写原值，免得验收钩子把用户的设置改掉 */
				_scaleModeBeforeEnv = _scaleMode;
				_scaleModeEnvApplied = true;
			}
			ScaleMode want = _scaleMode;
			if (string.Equals(_scaleModeEnvValue, "fit", StringComparison.OrdinalIgnoreCase)) want = ScaleMode.Fit;
			else if (string.Equals(_scaleModeEnvValue, "stretch", StringComparison.OrdinalIgnoreCase)) want = ScaleMode.Stretch;
			else if (string.Equals(_scaleModeEnvValue, "integer", StringComparison.OrdinalIgnoreCase)) want = ScaleMode.Integer;
			if (want != _scaleMode) _scaleMode = want;
		}
		if (_forceNative && !_forceNativeDone && HasGame && _core != null && _core.FrameSize.Width > 16)
		{
			_forceNativeDone = true;
			_scaleMode = ScaleMode.Integer;
			SetClientContentDevice(_core.FrameSize.Width, _core.FrameSize.Height);
		}
		long timestamp = Stopwatch.GetTimestamp();
		/* 出帧到开始绘制：上屏延迟的前半段（后半段是 DWM 合成到屏幕） */
		if (_frameProducedAt != 0)
		{
			double f2pMs = (timestamp - _frameProducedAt) * 1000.0 / Stopwatch.Frequency;
			if (f2pMs >= 0 && f2pMs < 1000)
			{
				_f2pSum += f2pMs;
				_f2pCount++;
				if (f2pMs > _f2pMax) _f2pMax = f2pMs;
			}
		}
		double paintGapMs = 0.0;
		if (_lastPaintAt != 0)
		{
			paintGapMs = (double)(timestamp - _lastPaintAt) * 1000.0 / (double)Stopwatch.Frequency;
			if (paintGapMs > MaxPaintGapMs)
			{
				MaxPaintGapMs = paintGapMs;
			}
			if (paintGapMs > 40.0)
			{
				LongPaintGaps++;
			}
		}
		_lastPaintAt = timestamp;
		PaintCount++;
		/* 帧率 OSD：按 1 秒窗口统计平均 fps、当前帧耗时、窗口内最长帧、>20ms 的"卡一下"次数 */
		if (_showFps || _debugMode || _fpsLogOn)
		{
			if (_fpsWindowAt == 0)
			{
				_fpsWindowAt = timestamp;
				_fpsWindowFrames = 0;
			}
			else
			{
				_fpsWindowFrames++;
				if (paintGapMs > _frameMsMax) _frameMsMax = paintGapMs;
				if (paintGapMs > 20.0) _fpsLongWindow++;
			}
			long elapsed = timestamp - _fpsWindowAt;
			if (elapsed >= Stopwatch.Frequency)
			{
				_fpsShown = _fpsWindowFrames * (double)Stopwatch.Frequency / (double)elapsed;
				_frameMsShown = _fpsShown > 0.5 ? 1000.0 / _fpsShown : 0.0;
				_fpsLongTotal += _fpsLongWindow;
				_fpsLongWindow = 0;
				_fpsWindowFrames = 0;
				_fpsWindowAt = timestamp;
				_frameMsMaxShown = _frameMsMax;
				_frameMsMax = 0.0;
				if (_paintMsCount > 0) { _paintMsShown = _paintMsSum / _paintMsCount; }
				_paintMsSum = 0;
				_paintMsCount = 0;
			}
		}
		Rectangle contentArea = ContentArea;
		int num2 = ((_menu != null && _menu.Visible) ? _menu.Height : 0);
		Rectangle paintArea = new Rectangle(contentArea.X, contentArea.Y + num2, contentArea.Width,
			Math.Max(0, contentArea.Height - num2));
		/* 只在需要的地方清屏：画面铺满内容区时整窗 Clear 是白费的一次全屏填充（最大化时约 1-2ms/帧） */
		bool frameFillsArea = false;
		if (_core != null && HasGame)
		{
			Size preSize = _core.FrameSize;
			if (preSize.Width > 16 && preSize.Height > 16)
			{
				Rectangle pre = FrameDestRect(preSize.Width, preSize.Height, contentArea, num2);
				frameFillsArea = pre.Width >= contentArea.Width - 2 && pre.Height >= (contentArea.Height - num2) - 2;
			}
		}
		/* 直画路径（没开双缓冲）不能"整块刷黑再贴图"：整块黑也会在合成时被看到。
		   直画帧时改成"只补画面以外的黑边 + 画面本身一次贴上去"，见 FillLetterboxGdi。 */
		bool directSingle = !_dbufActive && CanPaintDirectToWindow();
		if (buffer == null) _paintBufActive = false;
		if (!frameFillsArea && !_d3dPresentEnabled && !directSingle)
			FillRectGdi(g, paintArea);
		if (!HasGame) DrawBackdrop(g);
		Rectangle psvFrameRect = Rectangle.Empty;
		if (_core != null)
		{
			int fw, fh, fstride;
			long copyStart = Stopwatch.GetTimestamp();
			byte[] pixels = _core.CopyFramePixels(ref _framePixels, out fw, out fh, out fstride);
			_copyMs = (Stopwatch.GetTimestamp() - copyStart) * 1000.0 / Stopwatch.Frequency;
			if (pixels != null && fw > 0 && fh > 0)
			{
				/* 缩放模式决定滤镜：整数倍用最近邻（像素锐利），等比/拉伸用平滑（避免点阵化）。 */
				bool smoothPs = _scaleMode != ScaleMode.Integer;
				g.InterpolationMode = InterpolationMode.NearestNeighbor;
				g.PixelOffsetMode = PixelOffsetMode.Half;
				g.SmoothingMode = SmoothingMode.None;
				if (IsTwoScreenPlatform && _ndsDualScreen && fh >= 2)
				{
					DrawNdsHalf(g, SnapshotFrame(pixels, fw, fh, fstride), contentArea, num2, 0);
				}
				else if (_platform == RetroPlatform.NDS && _ndsSplitView && fh >= 2)
				{
					DrawNdsSplit(g, SnapshotFrame(pixels, fw, fh, fstride), contentArea, num2);
				}
				else if (_platform == RetroPlatform.NDS && _ndsPortrait && fh >= 2)
				{
					DrawNdsPortraitCombined(g, SnapshotFrame(pixels, fw, fh, fstride), contentArea, num2);
				}
				else if (_platform == RetroPlatform.ThreeDS && _threeDsPortrait && fh >= 2)
				{
					DrawThreeDsPortraitSplit(g, SnapshotFrame(pixels, fw, fh, fstride), contentArea, num2);
				}
				else if (_platform == RetroPlatform.ThreeDS && fh >= 2)
				{
					DrawThreeDsSplit(g, SnapshotFrame(pixels, fw, fh, fstride), contentArea, num2);
				}
				else if (_platform == RetroPlatform.WiiU && _wiiuView == "Both" && fh >= 2)
				{
					DrawWiiUBoth(g, SnapshotFrame(pixels, fw, fh, fstride), contentArea, num2);
				}
				else
				{
					Rectangle rect = FrameDestRect(fw, fh, contentArea, num2);
					_d3dPresenting = false;
					if (!_presentFlagLogged)
					{
						_presentFlagLogged = true;
						try
						{
							File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "present.log"),
								DateTime.Now.ToString("HH:mm:ss.fff") + " flag enabled=" + _d3dPresentEnabled
								+ " env=" + (Environment.GetEnvironmentVariable("RETROTOOL_PRESENT") ?? "(null)") + Environment.NewLine);
						}
						catch { }
					}
					if (_d3dPresentEnabled)
					{
						if (_d3dPresent == null) _d3dPresent = new D3dPresent();
						bool ensured = _d3dPresent.Ensure(Handle, ClientSize.Width, ClientSize.Height, fw, fh);
						bool presented = ensured && _d3dPresent.Present(pixels, fw, fh, fstride);
						if (presented)
						{
							_blitMs = _d3dPresent.LastPresentMs;
							_d3dPresenting = true;
						}
						else if (!_presentFlagLogged)
						{
							_presentFlagLogged = true;
							try
							{
								File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "present.log"),
									DateTime.Now.ToString("HH:mm:ss.fff") + " d3d9 not used: ensured=" + ensured
									+ " error=" + (_d3dPresent.Error ?? "(null)") + Environment.NewLine);
							}
							catch { }
						}
					}
					if (!_d3dPresenting)
					{
						if (directSingle)
						{
							/* 直画：画面以外只补黑边，画面本身一次贴上去。
							   画面矩形变了（换分辨率/换缩放模式）就先整体补一次黑，避免旧画面残留。 */
							if (rect != _lastBlitRect) FillRectGdi(g, paintArea);
							else FillLetterboxGdi(g, paintArea, rect);
						}
						BlitFramePixels(g, pixels, fw, fh, rect, smoothPs);
						_lastBlitRect = rect;
					}
					else if (directSingle)
					{
						_lastBlitRect = Rectangle.Empty;
					}
					psvFrameRect = rect;
				}
			}
			else if (directSingle)
			{
				/* 这一帧没有可画的核心画面（还没出图/换游戏中）：整块补黑，别留旧内容 */
				FillRectGdi(g, paintArea);
				_lastBlitRect = Rectangle.Empty;
			}
		}
		if (HasGame && _scanlines > 0)
		{
			DrawScanlines(g, new Rectangle(contentArea.X, contentArea.Y + num2, contentArea.Width,
				Math.Max(0, contentArea.Height - num2)));
		}
		/* PS5 手柄触摸板的叠加显示：圆环 = 手指在触摸板上的位置；后触模式多一个半透明框。 */
		if (!_d3dPresenting && _platform == RetroPlatform.PSV && HasGame && psvFrameRect.Width > 8 && (_psvPadHover || _psvRearMode))
		{
			DrawPsvTouchOverlay(g, psvFrameRect);
		}
		/* WiiU：手柄触摸板悬停/按下时，在 PAD 画面上画同一个圆环。 */
		if (!_d3dPresenting && _platform == RetroPlatform.WiiU && HasGame && (_wiiuPadHover || _wiiuPadContact) && !_ndsDualScreen)
		{
			Size fs = _core != null ? _core.FrameSize : Size.Empty;
			if (_wiiuView == "Both" && fs.Width > 16)
			{
				Rectangle tv, pad;
				WiiUStackRects(contentArea, num2, out tv, out pad);
				if (pad.Width > 8) DrawWiiUPadTouchOverlay(g, pad);
			}
			else if (_wiiuView == "Pad" && fs.Width > 16)
			{
				Rectangle dest = FrameDestRect(fs.Width, fs.Height, contentArea, num2);
				if (dest.Width > 8) DrawWiiUPadTouchOverlay(g, dest);
			}
		}
		/* 手柄电量角标：独立于 FPS OSD，开关在「工具」菜单里 */
		if (!_d3dPresenting && _showPadBattery && HasGame && contentArea.Width > 16)
		{
			DrawPadBatteryBadge(g, contentArea, num2);
		}
		if (!_d3dPresenting && _showFps && HasGame)
		{
			DrawFpsOsd(g, contentArea, num2);
			if (!_fpsTraceDone)
			{
				_fpsTraceDone = true;
				try
				{
					File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "fps-osd.log"),
						DateTime.Now.ToString("HH:mm:ss.fff") + " osd drawn area=" + contentArea + "\r\n");
				}
				catch { }
			}
		}
		if (!_d3dPresenting && _debugMode && HasGame)
		{
			DrawDebugHud(g, contentArea, num2, psvFrameRect);
		}		if (_waitingForLink)
		{
			if (_noRomFont == null)
			{
				_noRomFont = new Font("Microsoft YaHei", 12f);
			}
			TextRenderer.DrawText(g, "联机：等待对方连接…", _noRomFont, new Rectangle(contentArea.X, contentArea.Y + num2, contentArea.Width, contentArea.Height - num2), Color.FromArgb(210, 210, 210), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
		}
		if (_rewindPause)
		{
			using (SolidBrush brush = new SolidBrush(Color.FromArgb(170, 0, 0, 0)))
			{
				g.FillRectangle(brush, new Rectangle(contentArea.X, contentArea.Y + num2, contentArea.Width, contentArea.Height - num2));
			}
			if (_overlayFont == null) _overlayFont = new Font("Microsoft YaHei", 12f);
			string rewindText = "倒带暂停\r\n\r\n" + KeyBindingConfig.KeyName(_systemKeys.Get("rewind")) + " / " + KeyBindingConfig.KeyName(_systemKeys.Get("rewindstep")) + "：后退 " + Platforms.RewindStepFrames(_platform) + " 帧\r\n" + KeyBindingConfig.KeyName(_systemKeys.Get("framestep")) + "：前进 " + Platforms.RewindStepFrames(_platform) + " 帧\r\n其它任意键：恢复游戏（按键直接送入游戏）\r\nESC：取消本次倒带，回到起点\r\n\r\n当前帧 " + _frameIndex + " / 起点 " + _rewindStartFrame;
			TextRenderer.DrawText(g, rewindText, _overlayFont,
				new Rectangle(contentArea.X, contentArea.Y + num2, contentArea.Width, contentArea.Height - num2),
				Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
		}
		else if (_paused && !_frameMode && !_rewinding)
		{
			using (SolidBrush brush = new SolidBrush(Color.FromArgb(170, 0, 0, 0)))
			{
				g.FillRectangle(brush, new Rectangle(contentArea.X, contentArea.Y + num2, contentArea.Width, contentArea.Height - num2));
			}
			if (_overlayFont == null)
			{
				_overlayFont = new Font("Microsoft YaHei", 12f);
			}
			string text = string.Format("暂停\r\n\r\nCtrl+F1~F12 存档 / Shift+F1~F12 读档（当前槽位 {0}/{1}）\r\n游戏 → 即时存档管理器 可看快照和备注\r\nF1 设置    F2 切换缩放\r\n逐帧 {2}    倒带 {3}\r\n{4} 继续", _slot, SlotCapacity, KeyBindingConfig.KeyName(_systemKeys.Get("framestep")), KeyBindingConfig.KeyName(_systemKeys.Get("rewind")), KeyBindingConfig.KeyName(_systemKeys.Get("pause")));
			TextRenderer.DrawText(g, text, _overlayFont, new Rectangle(contentArea.X, contentArea.Y + num2, contentArea.Width, contentArea.Height - num2), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
		}
		if (HasGame && (_paused || _frameMode || Math.Abs(_speed - 1f) > 0.001f))
		{
			DrawOsd(g, contentArea, num2);
		}
		DrawLinkBanner(g, contentArea, num2);
		DrawWindowFrame(g);
		/* 把整帧（含叠加）一次性提交到窗口：一次 BitBlt，原子且便宜 */
		if (buffer != null)
		{
			IntPtr dstDc = e.Graphics.GetHdc();
			try
			{
				buffer.Present(dstDc, 0, num2, ClientSize.Width, Math.Max(1, ClientSize.Height - num2));
			}
			finally
			{
				e.Graphics.ReleaseHdc(dstDc);
			}
		}
		/* 画完立刻再采一次手柄：渲染线程下一帧马上就要用这份快照，
		   这样"输入采样滞回"就只剩绘制结束 → 下一帧开始这零点几毫秒（rate.log 的 padAge）。 */
		if (!_pollOnEmuThread && !_legacyPoll && HasGame) PollGamepad();
		long paintEnd = Stopwatch.GetTimestamp();
		PaintTicks += paintEnd - timestamp;
		_paintMsSum += (paintEnd - timestamp) * 1000.0 / Stopwatch.Frequency;
		_paintMsCount++;
	}

	private void DrawNdsHalf(Graphics g, Bitmap frame, Rectangle area, int top, int halfIndex)
	{
		if (frame == null || frame.Height < 2)
		{
			return;
		}
		if (PortraitActive)
		{
			DrawNdsPortraitHalf(g, frame, area, top, halfIndex);
			return;
		}
		Rectangle srcRect = ((halfIndex == 0) ? ScreenGeometry.TopRect(frame, _platform) : ScreenGeometry.BottomRect(frame, _platform));
		if (srcRect.Width < 2 || srcRect.Height < 2)
		{
			return;
		}
		int num = area.Width;
		int num2 = area.Height - top;
		if (num > 0 && num2 > 0)
		{
			int num3;
			int num4;
			int num5;
			int num6;
			if (_scaleMode == ScaleMode.Stretch)
			{
				num3 = num;
				num4 = num2;
				num5 = 0;
				num6 = 0;
			}
			else if (_scaleMode == ScaleMode.Fit)
			{
				double num7 = Math.Min((double)num / (double)srcRect.Width, (double)num2 / (double)srcRect.Height);
				num3 = Math.Max(1, (int)Math.Round((double)srcRect.Width * num7));
				num4 = Math.Max(1, (int)Math.Round((double)srcRect.Height * num7));
				num5 = (num - num3) / 2;
				num6 = (num2 - num4) / 2;
			}
			else
			{
				int num8 = Math.Max(1, Math.Min(num / srcRect.Width, num2 / srcRect.Height));
				num3 = srcRect.Width * num8;
				num4 = srcRect.Height * num8;
				num5 = (num - num3) / 2;
				num6 = (num2 - num4) / 2;
			}
			Rectangle destRect = new Rectangle(area.X + num5, area.Y + top + num6, num3, num4);
			g.InterpolationMode = InterpolationMode.NearestNeighbor;
			g.PixelOffsetMode = PixelOffsetMode.Half;
			g.DrawImage(frame, destRect, srcRect, GraphicsUnit.Pixel);
		}
	}

	private void DrawNdsPortraitHalf(Graphics g, Bitmap frame, Rectangle area, int top, int halfIndex)
	{
		Rectangle src = halfIndex == 0 ? ScreenGeometry.TopRect(frame, _platform) : ScreenGeometry.BottomRect(frame, _platform);
		if (src.Width < 2 || src.Height < 2) return;
		int availW = area.Width;
		int availH = Math.Max(1, area.Height - top);
		int rotW = src.Height;
		int rotH = src.Width;
		int dw, dh, dx, dy;
		if (_scaleMode == ScaleMode.Stretch)
		{
			dw = availW;
			dh = availH;
			dx = 0;
			dy = 0;
		}
		else
		{
			double scale = Math.Min((double)availW / rotW, (double)availH / rotH);
			if (_scaleMode == ScaleMode.Integer) scale = Math.Max(1, (int)scale);
			dw = Math.Max(1, (int)Math.Round(rotW * scale));
			dh = Math.Max(1, (int)Math.Round(rotH * scale));
			dx = (availW - dw) / 2;
			dy = (availH - dh) / 2;
		}
		ScreenGeometry.DrawRotatedScreen(g, frame, src,
			new Rectangle(area.X + dx, area.Y + top + dy, dw, dh), PortraitClockwise);
	}

	private void NdsSplitRects(Bitmap frame, Rectangle area, int top, out Rectangle topRect, out Rectangle bottomRect, out int scale, out int gap)
	{
		topRect = Rectangle.Empty;
		bottomRect = Rectangle.Empty;
		scale = 0;
		gap = 0;
		if (frame == null || frame.Height < 2) return;
		if (_ndsPortrait)
		{
			Rectangle innerP = new Rectangle(area.X, area.Y + top, area.Width, Math.Max(1, area.Height - top));
			int gapP = (_ndsScreenGap > 0) ? _ndsScreenGap : ScreenGeometry.NdsRealGapPx;
			ScreenGeometry.NdsPortraitLayout(frame.Width, frame.Height, gapP, innerP,
				out topRect, out bottomRect, out gap);
			if (!topRect.IsEmpty) scale = topRect.Width;
			return;
		}
		int gapPx = (_ndsScreenGap > 0) ? _ndsScreenGap : ScreenGeometry.NdsRealGapPx;
		Rectangle inner = new Rectangle(area.X, area.Y + top, area.Width, Math.Max(1, area.Height - top));
		ScreenGeometry.NdsSplitLayout(frame.Width, frame.Height, gapPx, inner, out topRect, out bottomRect, out gap);
		if (!topRect.IsEmpty)
		{
			scale = topRect.Width;
		}
	}

	private void ResetNdsFreeLayout()
	{
		_ndsTopNorm = new RectangleF(0.02f, 0.01f, 0.96f, 0.47f);
		_ndsBottomNorm = new RectangleF(0.02f, 0.52f, 0.96f, 0.47f);
	}

	private static Rectangle NdsNormToPixel(RectangleF norm, Rectangle area, int top)
	{
		int num = area.Width;
		int num2 = area.Height - top;
		int num3 = area.X + (int)Math.Round(norm.X * (float)num);
		int num4 = area.Y + top + (int)Math.Round(norm.Y * (float)num2);
		int num5 = Math.Max(1, (int)Math.Round(norm.Width * (float)num));
		int num6 = Math.Max(1, (int)Math.Round(norm.Height * (float)num2));
		return new Rectangle(num3, num4, num5, num6);
	}

	private void DrawNdsFree(Graphics g, Bitmap frame, Rectangle area, int top)
	{
		if (frame == null || frame.Height < 2)
		{
			return;
		}
		EnsureNdsFreeLayout();
		Rectangle destRect = NdsNormToPixel(_ndsTopNorm, area, top);
		Rectangle destRect2 = NdsNormToPixel(_ndsBottomNorm, area, top);
		int num = frame.Height / 2;
		g.InterpolationMode = InterpolationMode.NearestNeighbor;
		g.PixelOffsetMode = PixelOffsetMode.Half;
		g.DrawImage(frame, destRect, new Rectangle(0, 0, frame.Width, num), GraphicsUnit.Pixel);
		g.DrawImage(frame, destRect2, new Rectangle(0, num, frame.Width, num), GraphicsUnit.Pixel);
		using (Pen pen = new Pen(Color.FromArgb(140, 150, 165)))
		{
			g.DrawRectangle(pen, destRect.X, destRect.Y, destRect.Width - 1, destRect.Height - 1);
			g.DrawRectangle(pen, destRect2.X, destRect2.Y, destRect2.Width - 1, destRect2.Height - 1);
		}
		int num2 = Math.Max(6, Dpi.S(8));
		using SolidBrush brush = new SolidBrush(Color.FromArgb(210, 226, 236));
		g.FillRectangle(brush, destRect.Right - num2, destRect.Bottom - num2, num2, num2);
		g.FillRectangle(brush, destRect2.Right - num2, destRect2.Bottom - num2, num2, num2);
	}

	private void EnsureNdsFreeLayout()
	{
		if (_ndsTopNorm.Width <= 0f || _ndsTopNorm.Height <= 0f || _ndsBottomNorm.Width <= 0f || _ndsBottomNorm.Height <= 0f)
		{
			ResetNdsFreeLayout();
		}
	}

	private void DrawNdsSplit(Graphics g, Bitmap frame, Rectangle area, int top)
	{
		NdsSplitRects(frame, area, top, out var topRect, out var bottomRect, out var _, out var gap);
		if (topRect.Width > 0 && bottomRect.Width > 0)
		{
			int num = frame.Height / 2;
			if (_ndsPortrait)
			{
				ScreenGeometry.DrawRotatedScreen(g, frame, new Rectangle(0, 0, frame.Width, num), topRect, PortraitClockwise);
				ScreenGeometry.DrawRotatedScreen(g, frame, new Rectangle(0, num, frame.Width, num), bottomRect, PortraitClockwise);
				Rectangle band = new Rectangle(topRect.Right, topRect.Y, gap, topRect.Height);
				DrawNdsHingeVertical(g, band);
			}
			else
			{
				g.DrawImage(frame, topRect, new Rectangle(0, 0, frame.Width, num), GraphicsUnit.Pixel);
				g.DrawImage(frame, bottomRect, new Rectangle(0, num, frame.Width, num), GraphicsUnit.Pixel);
				Rectangle band = new Rectangle(topRect.X, topRect.Bottom, topRect.Width, gap);
				DrawNdsHinge(g, band);
			}
		}
	}

	private void DrawNdsPortraitCombined(Graphics g, Bitmap frame, Rectangle area, int top)
	{
		int gap = 0; // 贴合：不留转轴
		Rectangle inner = new Rectangle(area.X, area.Y + top, area.Width, Math.Max(1, area.Height - top));
		ScreenGeometry.NdsPortraitLayout(frame.Width, frame.Height, gap, inner, out var left, out var right, out var _);
		if (left.Width <= 0 || right.Width <= 0) return;
		int half = frame.Height / 2;
		ScreenGeometry.DrawRotatedScreen(g, frame, new Rectangle(0, 0, frame.Width, half), left, PortraitClockwise);
		ScreenGeometry.DrawRotatedScreen(g, frame, new Rectangle(0, half, frame.Width, half), right, PortraitClockwise);
	}

	private static void DrawNdsHingeVertical(Graphics g, Rectangle band)
	{
		if (band.Width <= 0 || band.Height <= 0) return;
		using (LinearGradientBrush brush = new LinearGradientBrush(band,
			Color.FromArgb(26, 28, 32), Color.FromArgb(14, 15, 18), 0f))
		{
			g.FillRectangle(brush, band);
		}
		using (Pen edge = new Pen(Color.FromArgb(70, 74, 82)))
		{
			g.DrawLine(edge, band.Left, band.Top, band.Left, band.Bottom - 1);
			g.DrawLine(edge, band.Right - 1, band.Top, band.Right - 1, band.Bottom - 1);
		}
	}

	private static void DrawNdsHinge(Graphics g, Rectangle band)
	{
		if (band.Width <= 0 || band.Height <= 0) return;
		using (LinearGradientBrush brush = new LinearGradientBrush(band,
			Color.FromArgb(26, 28, 32), Color.FromArgb(14, 15, 18), 90f))
		{
			g.FillRectangle(brush, band);
		}
		using (Pen edge = new Pen(Color.FromArgb(70, 74, 82)))
		{
			g.DrawLine(edge, band.Left, band.Top, band.Right - 1, band.Top);
			g.DrawLine(edge, band.Left, band.Bottom - 1, band.Right - 1, band.Bottom - 1);
		}
	}

	private Rectangle FrameDestRect(Bitmap frame, Rectangle area, int top)
	{
		if (frame == null)
		{
			return Rectangle.Empty;
		}
		return FrameDestRect(frame.Width, frame.Height, area, top);
	}

	private Rectangle FrameDestRect(int frameW, int frameH, Rectangle area, int top)
	{
		int num = area.Width;
		int num2 = area.Height - top;
		if (num <= 0 || num2 <= 0 || frameW <= 0 || frameH <= 0)
		{
			return Rectangle.Empty;
		}
		int num3;
		int num4;
		int num5;
		int num6;
		if (_scaleMode == ScaleMode.Stretch)
		{
			num3 = num;
			num4 = num2;
			num5 = 0;
			num6 = 0;
		}
		else if (_scaleMode == ScaleMode.Fit)
		{
			/* SS/N64/GC/Wii 的输出帧高不等于显示高度（N64 核心给 640×240、SS 给 352×240、
			   Dolphin 给 640×528 含黑边），按“真机显示比例”（4:3）铺满窗口，而不是按位图比例。 */
			double aspectOverride = 0.0;
			if (_platform == RetroPlatform.SS || _platform == RetroPlatform.N64 ||
				_platform == RetroPlatform.GameCube || _platform == RetroPlatform.Wii ||
				_platform == RetroPlatform.PS2 || _platform == RetroPlatform.Xbox)
			{
				aspectOverride = CurrentAspect();
			}
			if (aspectOverride > 0.2 && aspectOverride < 5.0)
			{
				double wByHeight = num2 * aspectOverride;
				if (wByHeight <= num)
				{
					num3 = (int)Math.Round(wByHeight);
					num4 = num2;
				}
				else
				{
					num3 = num;
					num4 = (int)Math.Round(num / aspectOverride);
				}
				if (num3 < 1) num3 = 1;
				if (num4 < 1) num4 = 1;
				num5 = (num - num3) / 2;
				num6 = (num2 - num4) / 2;
			}
			else
			{
			double num7 = Math.Min((double)num / (double)frameW, (double)num2 / (double)frameH);
			num3 = (int)Math.Round((double)frameW * num7);
			num4 = (int)Math.Round((double)frameH * num7);
			if (num3 < 1)
			{
				num3 = 1;
			}
			if (num4 < 1)
			{
				num4 = 1;
			}
			num5 = (num - num3) / 2;
			num6 = (num2 - num4) / 2;
			}
		}
		else
		{
			int num8 = Math.Max(1, Math.Min(num / frameW, num2 / frameH));
			if ((long)frameW > num || (long)frameH > num2)
			{
				/* 整数倍但窗口连 1× 都放不下：以前会按 1× 居中画出画面外（画面被裁一刀）。
				   PSV 内部 2× 就是 1440×816，1280 宽的窗口必然落进这里。
				   这是"没得选"的情况，退回等比缩放，宁可差一点倍数也不要裁掉画面。 */
				double fitScale = Math.Min((double)num / (double)frameW, (double)num2 / (double)frameH);
				num3 = Math.Max(1, (int)Math.Round((double)frameW * fitScale));
				num4 = Math.Max(1, (int)Math.Round((double)frameH * fitScale));
				num5 = (num - num3) / 2;
				num6 = (num2 - num4) / 2;
			}
			else
			{
				num3 = frameW * num8;
				num4 = frameH * num8;
				num5 = (num - num3) / 2;
				num6 = (num2 - num4) / 2;
			}
		}
		return new Rectangle(area.X + num5, area.Y + top + num6, num3, num4);
	}

	/// <summary>把帧像素拷到一张可复用的 Bitmap（给 NDS/3DS 分屏等还走 GDI+ 的路径用）。</summary>
	private Bitmap SnapshotFrame(byte[] pixels, int w, int h, int stride)
	{
		if (_frameSnap == null || _frameSnapW != w || _frameSnapH != h)
		{
			if (_frameSnap != null) _frameSnap.Dispose();
			_frameSnap = new Bitmap(w, h, PixelFormat.Format32bppRgb);
			_frameSnapW = w;
			_frameSnapH = h;
		}
		BitmapData bd = _frameSnap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly,
			PixelFormat.Format32bppRgb);
		try
		{
			for (int y = 0; y < h; y++)
			{
				Marshal.Copy(pixels, y * stride, IntPtr.Add(bd.Scan0, y * bd.Stride), stride);
			}
		}
		finally
		{
			_frameSnap.UnlockBits(bd);
		}
		return _frameSnap;
	}

	/// <summary>
	/// 单屏快速缩放：GDI+ 双线性在 2287×1769 上实测 108ms/帧（直接堵住核心），
	/// StretchDIBits HALFTONE 只要 ~8ms、COLORONCOLOR ~1.6ms，60fps 足够。
	/// </summary>
	/// <summary>软件扫描线：只在游戏画面上每隔一行压暗，模拟 CRT；不碰核心帧。</summary>
	private void DrawScanlines(Graphics g, Rectangle area)
	{
		if (area.Width <= 0 || area.Height <= 0 || _scanlines <= 0) return;
		int alpha = Math.Max(1, Math.Min(255, (int)(_scanlines * 2.55)));
		using (Pen pen = new Pen(Color.FromArgb(alpha, 0, 0, 0), 1f))
		{
			for (int y = area.Y + 1; y < area.Bottom; y += 2)
			{
				g.DrawLine(pen, area.Left, y, area.Right - 1, y);
			}
		}
	}
	/// <summary>
	/// 只把"画面以外"的 4 条黑边补黑，不碰画面区域。
	/// 直画窗口（没有双缓冲）时不能整块刷黑再贴图：整块刷这一下也会被合成器看到，
	/// 表现为黑闪/白闪（22:2x 实测 6.7% 采样打到主题浅色 240 就是背景擦除那一下）。
	/// </summary>
	private void FillLetterboxGdi(Graphics g, Rectangle area, Rectangle frame)
	{
		if (area.Width <= 0 || area.Height <= 0) return;
		int top = frame.Top - area.Top;
		if (top > 0) FillRectGdi(g, new Rectangle(area.X, area.Y, area.Width, top));
		int bottom = area.Bottom - frame.Bottom;
		if (bottom > 0) FillRectGdi(g, new Rectangle(area.X, frame.Bottom, area.Width, bottom));
		int left = frame.Left - area.Left;
		if (left > 0) FillRectGdi(g, new Rectangle(area.X, frame.Y, left, frame.Height));
		int right = area.Right - frame.Right;
		if (right > 0) FillRectGdi(g, new Rectangle(frame.Right, frame.Y, right, frame.Height));
	}

	/// <summary>
	/// 用 GDI PatBlt 填一块纯黑（比 GDI+ 的 Graphics.Clear/FillRectangle 快得多：
	/// 4K 最大化时整窗 830 万像素，GDI+ 填充要十几毫秒，GDI 只要 1-2ms）。
	/// </summary>
	private void FillRectGdi(Graphics g, Rectangle r)
	{
		if (r.Width <= 0 || r.Height <= 0) return;
		IntPtr hdc = g.GetHdc();
		try
		{
			IntPtr brush = Gdi32.CreateSolidBrush(0x00000000);
			IntPtr old = Gdi32.SelectObject(hdc, brush);
			Gdi32.PatBlt(hdc, r.X, r.Y, r.Width, r.Height, 0x00F00021 /* PATCOPY */);
			Gdi32.SelectObject(hdc, old);
			Gdi32.DeleteObject(brush);
		}
		finally
		{
			g.ReleaseHdc(hdc);
		}
	}
	private void BlitFramePixels(Graphics g, byte[] pixels, int w, int h, Rectangle dest, bool smooth)
	{
		if (dest.Width <= 0 || dest.Height <= 0) return;
		/* HALFTONE（双线性）很贵：实测 PSV 4×（源 2880×1632）缩放一次 blit=9.4ms/帧，
		   加核心渲染就掉到 53fps。判据改成"目标面积 > 1.2Mpx 或 源像素 > 2Mpx 就用最近邻"——
		   目标大说明窗口大，源大说明内部分辨率开得高，这两种都不值得为了平滑丢掉 60fps。 */
		long destPixels = (long)dest.Width * dest.Height;
		long sourcePixels = (long)w * h;
		bool fast = !smooth || destPixels > 600000L || sourcePixels > 2000000L;
		long blitStart = Stopwatch.GetTimestamp();
		IntPtr hdc = g.GetHdc();
		try
		{
			Gdi32.SetStretchBltMode(hdc, fast ? 1 : 4); // 1=COLORONCOLOR（最近邻），4=HALFTONE（平滑）
			BitmapInfo bi = new BitmapInfo();
			bi.Header.Size = 40;
			bi.Header.Width = w;
			bi.Header.Height = -h;
			bi.Header.Planes = 1;
			bi.Header.BitCount = 32;
			bi.Header.Compression = 0;
			Gdi32.StretchDIBits(hdc, dest.X, dest.Y, dest.Width, dest.Height, 0, 0, w, h, pixels, ref bi, 0, 0x00CC0020);
		}
		finally
		{
			g.ReleaseHdc(hdc);
			_blitMs = (Stopwatch.GetTimestamp() - blitStart) * 1000.0 / Stopwatch.Frequency;
			BlitSmooth = !fast;
		}
	}

	/// <summary>上一帧位块是否走了平滑（HALFTONE）路径，调试 HUD 用。</summary>
	internal bool BlitSmooth { get; private set; }

	private static class Gdi32
	{
		[DllImport("gdi32.dll")]
		internal static extern int SetStretchBltMode(IntPtr hdc, int mode);

		[DllImport("gdi32.dll")]
		internal static extern IntPtr CreateSolidBrush(int color);

		[DllImport("gdi32.dll")]
		internal static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

		[DllImport("gdi32.dll")]
		internal static extern bool DeleteObject(IntPtr obj);

		[DllImport("gdi32.dll")]
		internal static extern bool PatBlt(IntPtr hdc, int x, int y, int w, int h, int rop);

		[DllImport("gdi32.dll")]
		internal static extern int StretchDIBits(IntPtr hdc, int xDest, int yDest, int wDest, int hDest,
			int xSrc, int ySrc, int wSrc, int hSrc, byte[] bits, ref BitmapInfo bmi, uint usage, uint rop);
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct BitmapInfoHeader
	{
		public int Size;
		public int Width;
		public int Height;
		public short Planes;
		public short BitCount;
		public int Compression;
		public int SizeImage;
		public int XPelsPerMeter;
		public int YPelsPerMeter;
		public int ClrUsed;
		public int ClrImportant;
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct BitmapInfo
	{
		public BitmapInfoHeader Header;
		public int Colors;
	}

	protected override void OnMouseDown(MouseEventArgs e)
	{
		base.OnMouseDown(e);
		if (_platform == RetroPlatform.PSV && e.Button == MouseButtons.Right)
		{
			/* Vita3K 以 L2 作为“背面触摸板”修饰键；右键拖动即背面触摸。 */
			_psvRearTouch = true;
			PressButton(0, 10, true);
			UpdateTouchPointer(e.Location, true);
			return;
		}
		if (e.Button == MouseButtons.Left)
		{
			if (_platform == RetroPlatform.Wii)
			{
				_wiiPointerDown = true;
				UpdateWiiPointer(e.Location, true);
				return;
			}
			if (NdsFreeInteractive() && NdsFreeHit(e.Location, out var screen, out var onHandle, out var _))
			{
				BeginNdsDragInput(screen, onHandle, e.Location);
			}
			else
			{
				UpdateTouchPointer(e.Location, down: true);
			}
		}
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		base.OnMouseMove(e);
		if (_psvRearTouch) { UpdateTouchPointer(e.Location, true); return; }
		if (_platform == RetroPlatform.Wii)
		{
			UpdateWiiPointer(e.Location, _wiiPointerDown);
		}
		int screen;
		bool onHandle;
		Rectangle rect;
		if (_ndsDragScreen != 0)
		{
			DragNdsTo(e.Location);
		}
		else if (_touchPending)
		{
			int num4 = Math.Abs(e.X - _ndsDragStartPixel.X);
			int num5 = Math.Abs(e.Y - _ndsDragStartPixel.Y);
			if (num4 + num5 > Dpi.S(4))
			{
				_touchPending = false;
				BeginNdsDrag(2, resize: false, _ndsDragStartPixel);
				DragNdsTo(e.Location);
			}
		}
		else if (_touchDown)
		{
			UpdateTouchPointer(e.Location, down: true);
		}
		else if (NdsFreeInteractive() && NdsFreeHit(e.Location, out screen, out onHandle, out rect))
		{
			Cursor = (onHandle ? Cursors.SizeNWSE : Cursors.SizeAll);
		}
		else if (Cursor != Cursors.Default && !_fullscreen)
		{
			Cursor = Cursors.Default;
		}
	}

	protected override void OnMouseUp(MouseEventArgs e)
	{
		base.OnMouseUp(e);
		if (_platform == RetroPlatform.PSV && e.Button == MouseButtons.Right && _psvRearTouch)
		{
			_psvRearTouch = false;
			UpdateTouchPointer(e.Location, false);
			PressButton(0, 10, false);
			return;
		}
		if (e.Button == MouseButtons.Left)
		{
			if (_platform == RetroPlatform.Wii)
			{
				_wiiPointerDown = false;
				UpdateWiiPointer(e.Location, false);
				return;
			}
			if (_ndsDragScreen != 0)
			{
				EndNdsDrag();
			}
			else if (_touchPending)
			{
				_touchPending = false;
				UpdateTouchPointer(e.Location, down: true);
				UpdateTouchPointer(e.Location, down: false);
			}
			else
			{
				UpdateTouchPointer(e.Location, down: false);
			}
		}
	}

	private bool NdsFreePointOnScreen(Point p)
	{
		if (_platform != RetroPlatform.NDS || !_ndsFreeLayout || _core == null || !_core.HasGame)
		{
			return false;
		}
		Rectangle contentArea = ContentArea;
		int top = ((_menu != null && _menu.Visible) ? _menu.Height : 0);
		EnsureNdsFreeLayout();
		return NdsNormToPixel(_ndsTopNorm, contentArea, top).Contains(p) || NdsNormToPixel(_ndsBottomNorm, contentArea, top).Contains(p);
	}

	private bool NdsFreeInteractive()
	{
		return _platform == RetroPlatform.NDS && _ndsFreeLayout && _core != null && _core.HasGame;
	}

	private bool NdsFreeHit(Point p, out int screen, out bool onHandle, out Rectangle rect)
	{
		screen = 0;
		onHandle = false;
		rect = Rectangle.Empty;
		if (!NdsFreeInteractive())
		{
			return false;
		}
		Rectangle contentArea = ContentArea;
		int top = ((_menu != null && _menu.Visible) ? _menu.Height : 0);
		EnsureNdsFreeLayout();
		Rectangle rectangle = NdsNormToPixel(_ndsTopNorm, contentArea, top);
		Rectangle rectangle2 = NdsNormToPixel(_ndsBottomNorm, contentArea, top);
		int num = Math.Max(8, Dpi.S(10));
		if (new Rectangle(rectangle.Right - num, rectangle.Bottom - num, num, num).Contains(p))
		{
			screen = 1;
			onHandle = true;
			rect = rectangle;
			return true;
		}
		if (new Rectangle(rectangle2.Right - num, rectangle2.Bottom - num, num, num).Contains(p))
		{
			screen = 2;
			onHandle = true;
			rect = rectangle2;
			return true;
		}
		if (rectangle.Contains(p))
		{
			screen = 1;
			rect = rectangle;
			return true;
		}
		if (rectangle2.Contains(p))
		{
			screen = 2;
			rect = rectangle2;
			return true;
		}
		return false;
	}

	private void BeginNdsDragInput(int screen, bool resize, Point at)
	{
		if (!resize && screen == 2)
		{
			_touchPending = true;
			_ndsDragScreen = 0;
			_ndsDragStartPixel = at;
		}
		else
		{
			BeginNdsDrag(screen, resize, at);
		}
	}

	private void BeginNdsDrag(int screen, bool resize, Point at)
	{
		_ndsDragScreen = screen;
		_ndsDragResize = resize;
		_ndsDragMoved = false;
		_ndsDragStartPixel = at;
		_ndsDragArea = ContentArea;
		_ndsDragTop = ((_menu != null && _menu.Visible) ? _menu.Height : 0);
		_ndsDragStartRect = ((screen == 1) ? _ndsTopNorm : _ndsBottomNorm);
	}

	private void DragNdsTo(Point p)
	{
		if (_ndsDragScreen == 0)
		{
			return;
		}
		int num = _ndsDragArea.Width;
		int num2 = _ndsDragArea.Height - _ndsDragTop;
		if (num <= 0 || num2 <= 0)
		{
			return;
		}
		double num3 = (double)(p.X - _ndsDragStartPixel.X) / (double)num;
		double num4 = (double)(p.Y - _ndsDragStartPixel.Y) / (double)num2;
		if (Math.Abs(num3) > 0.0005 || Math.Abs(num4) > 0.0005)
		{
			_ndsDragMoved = true;
		}
		RectangleF ndsDragStartRect = _ndsDragStartRect;
		if (_ndsDragResize)
		{
			ndsDragStartRect.Width = (float)Math.Max(0.059999998658895493, Math.Min(1.0, (double)_ndsDragStartRect.Width + num3));
			ndsDragStartRect.Height = (float)Math.Max(0.059999998658895493, Math.Min(1.0, (double)_ndsDragStartRect.Height + num4));
			if (ndsDragStartRect.Right > 1f)
			{
				ndsDragStartRect.Width = 1f - ndsDragStartRect.X;
			}
			if (ndsDragStartRect.Bottom > 1f)
			{
				ndsDragStartRect.Height = 1f - ndsDragStartRect.Y;
			}
		}
		else
		{
			ndsDragStartRect.X = (float)Math.Max(0.0, Math.Min(1.0 - (double)ndsDragStartRect.Width, (double)_ndsDragStartRect.X + num3));
			ndsDragStartRect.Y = (float)Math.Max(0.0, Math.Min(1.0 - (double)ndsDragStartRect.Height, (double)_ndsDragStartRect.Y + num4));
		}
		if (_ndsDragScreen == 1)
		{
			_ndsTopNorm = ndsDragStartRect;
		}
		else
		{
			_ndsBottomNorm = ndsDragStartRect;
		}
		Invalidate();
	}

	private void EndNdsDrag()
	{
		if (_ndsDragScreen != 0 && _ndsDragMoved)
		{
			SaveSettings(SettingsPath);
			ShowTitleInfo("NDS 画面布局已调整（设置 → NDS 可重置）");
		}
		_ndsDragScreen = 0;
		_ndsDragResize = false;
		_ndsDragMoved = false;
		Cursor = Cursors.Default;
		Invalidate();
	}

	private System.Windows.Forms.Timer _winDiagTimer;

	private static string WinText(IntPtr h)
	{
		if (h == IntPtr.Zero) return "-";
		var sb = new System.Text.StringBuilder(256);
		GetWindowText(h, sb, 256);
		var cn = new System.Text.StringBuilder(256);
		GetClassName(h, cn, 256);
		return h.ToString() + "|" + cn.ToString() + "|" + sb.ToString();
	}

	private void StartWindowDiag()
	{
		if (Environment.GetEnvironmentVariable("RETROTOOL_WINDOW_DEBUG") != "1") return;
		try
		{
			_winDiagTimer = new System.Windows.Forms.Timer { Interval = 700 };
			_winDiagTimer.Tick += delegate
			{
				try
				{
					string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "window.log");
					Directory.CreateDirectory(Path.GetDirectoryName(path));
					IntPtr fg = GetForegroundWindow();
					IntPtr prev = GetWindow(Handle, 3);
					IntPtr next = GetWindow(Handle, 2);
					File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss.fff") +
						" self=" + WinText(Handle) + " vis=" + IsWindowVisible(Handle) + " en=" + IsWindowEnabled(Handle) +
						" state=" + WindowState + " canFocus=" + CanFocus + " containsFocus=" + ContainsFocus +
						" fg=" + WinText(fg) + " prev=" + WinText(prev) + " next=" + WinText(next) +
						" bottomForm=" + ((_bottomForm == null || _bottomForm.IsDisposed) ? "-" : WinText(_bottomForm.Handle)) + "\r\n", Encoding.UTF8);
				}
				catch { }
			};
			_winDiagTimer.Start();
		}
		catch { }
	}
	/// <summary>Wii 红外指针：鼠标在画面内移动即更新 pointer（Dolphin 的 ir_mode=2 读 pointer）。</summary>
	private void UpdateWiiPointer(Point p, bool down)
	{
		if (_platform != RetroPlatform.Wii || _core == null || !_core.HasGame)
		{
			return;
		}
		Rectangle contentArea = ContentArea;
		int top = ((_menu != null && _menu.Visible) ? _menu.Height : 0);
		Rectangle rect;
		lock (_core.FrameLock)
		{
			Bitmap frame = _core.FrameBitmap;
			if (frame == null) return;
			rect = FrameDestRect(frame, contentArea, top);
		}
		if (rect.Width <= 0 || rect.Height <= 0) return;
		int x = Math.Max(rect.X, Math.Min(rect.Right - 1, p.X));
		int y = Math.Max(rect.Y, Math.Min(rect.Bottom - 1, p.Y));
		int nx = (int)Math.Round((double)(x - rect.X) / rect.Width * 65534.0 - 32767.0);
		int ny = (int)Math.Round((double)(y - rect.Y) / rect.Height * 65534.0 - 32767.0);
		_core.SetPointer(nx, ny, down);
	}

	/// <summary>
	/// WiiU 主窗口触摸：仅 PAD 单屏时整帧就是 PAD；单窗口电视+PAD 时只有下半的 PAD 区域可点。
	/// 核心的指针是“整张合帧”的归一化坐标，所以这里先把点击换算回 PAD 在合帧里的像素，再归一化。
	/// </summary>
	private void UpdateWiiUTouchPointer(Point p, bool down)
	{
		if (_ndsDualScreen) return; // 双窗口由 PAD 窗口自己处理
		if (_wiiuPadHeld) return;   // 手柄触摸板正按着，鼠标不抢指针
		Rectangle contentArea = ContentArea;
		int top = (_menu != null && _menu.Visible) ? _menu.Height : 0;

		int frameW, frameH;
		Rectangle padSrc;
		lock (_core.FrameLock)
		{
			Bitmap frame = _core.FrameBitmap;
			if (frame == null || frame.Width < 2 || frame.Height < 2) return;
			frameW = frame.Width;
			frameH = frame.Height;
			padSrc = ScreenGeometry.WiiUPadRect(frame);
		}

		int px, py;
		if (_wiiuView == "Tv")
		{
			// 电视画面没有触摸层；鼠标点击不往 PAD 送。
			return;
		}
		if (_wiiuView == "Pad")
		{
			Rectangle dest = FrameDestRect(frameW, frameH, contentArea, top);
			if (dest.Width <= 8 || dest.Height <= 8) return;
			if (!down && !dest.Contains(p))
			{
				if (!_touchDown) return;
				p = new Point(Math.Max(dest.X, Math.Min(dest.Right - 1, p.X)),
					Math.Max(dest.Y, Math.Min(dest.Bottom - 1, p.Y)));
			}
			int x = Math.Max(dest.X, Math.Min(dest.Right - 1, p.X));
			int y = Math.Max(dest.Y, Math.Min(dest.Bottom - 1, p.Y));
			double fx = (double)(x - dest.X) / dest.Width;
			double fy = (double)(y - dest.Y) / dest.Height;
			px = (int)Math.Round(fx * 65534.0 - 32767.0);
			py = (int)Math.Round(fy * 65534.0 - 32767.0);
		}
		else
		{
			Rectangle tv, pad;
			WiiUStackRects(contentArea, top, out tv, out pad);
			if (pad.Width <= 8 || pad.Height <= 8) return;
			if (!down && !pad.Contains(p))
			{
				if (!_touchDown) return;
				p = new Point(Math.Max(pad.X, Math.Min(pad.Right - 1, p.X)),
					Math.Max(pad.Y, Math.Min(pad.Bottom - 1, p.Y)));
			}
			int x = Math.Max(pad.X, Math.Min(pad.Right - 1, p.X));
			int y = Math.Max(pad.Y, Math.Min(pad.Bottom - 1, p.Y));
			double fx = (double)(x - pad.X) / pad.Width;
			double fy = (double)(y - pad.Y) / pad.Height;
			int fpx = padSrc.X + (int)Math.Round(fx * (padSrc.Width - 1));
			int fpy = padSrc.Y + (int)Math.Round(fy * (padSrc.Height - 1));
			px = (int)Math.Round((double)fpx / frameW * 65534.0 - 32767.0);
			py = (int)Math.Round((double)fpy / frameH * 65534.0 - 32767.0);
		}
		px = Math.Max(-32767, Math.Min(32767, px));
		py = Math.Max(-32767, Math.Min(32767, py));
		_core.SetPointer(px, py, down);
		_touchDown = down;
		if (Environment.GetEnvironmentVariable("RETROTOOL_TOUCH_DEBUG") == "1")
		{
			try
			{
				File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "touch.log"),
					DateTime.Now.ToString("HH:mm:ss.fff") + " WiiU mouse=" + p + " padSrc=" + padSrc
					+ " ptr=" + px + "," + py + " down=" + down + " view=" + _wiiuView + "\r\n");
			}
			catch { }
		}
	}

	private void UpdateTouchPointer(Point p, bool down)
	{
		/* PSV 是单屏触摸：鼠标落在画面内就换算成 0..65534 的绝对指针坐标。 */
		if (_platform == RetroPlatform.PSV && _core != null && _core.HasGame)
		{
			/* 手指在 PS5 手柄触摸板上时，指针归触摸板（见 FeedPsvTouchpad），鼠标不抢。 */
			if (_psvTouchpadHeld) return;
			Rectangle psvRect;
			lock (_core.FrameLock)
			{
				Bitmap bmp = _core.FrameBitmap;
				if (bmp == null) return;
				psvRect = FrameDestRect(bmp, ContentArea, (_menu != null && _menu.Visible) ? _menu.Height : 0);
			}
			if (psvRect.Width <= 16 || psvRect.Height <= 16) return;
			if (!down && !psvRect.Contains(p)) return;
			int px = (int)Math.Round((double)(p.X - psvRect.X) / psvRect.Width * 65534.0 - 32767.0);
			int py = (int)Math.Round((double)(p.Y - psvRect.Y) / psvRect.Height * 65534.0 - 32767.0);
			px = Math.Max(-32767, Math.Min(32767, px));
			py = Math.Max(-32767, Math.Min(32767, py));
			_core.SetPointer(px, py, down);
			if (Environment.GetEnvironmentVariable("RETROTOOL_TOUCH_DEBUG") == "1")
			{
				try
				{
					string log = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "touch.log");
					Directory.CreateDirectory(Path.GetDirectoryName(log));
					File.AppendAllText(log, DateTime.Now.ToString("HH:mm:ss.fff") + " PSV mouse=" + p +
						" rect=" + psvRect + " ptr=" + px + "," + py + " down=" + down + "\r\n");
				}
				catch { }
			}
			return;
		}
		if (_platform == RetroPlatform.WiiU && _core != null && _core.HasGame)
		{
			UpdateWiiUTouchPointer(p, down);
			return;
		}
		if (!IsTwoScreenPlatform || _core == null || !_core.HasGame || _ndsDualScreen)
		{
			return;
		}		Rectangle contentArea = ContentArea;
		int top = ((_menu != null && _menu.Visible) ? _menu.Height : 0);
		Rectangle bottomRect = Rectangle.Empty;
		int num = 0;
		bool portraitTouch = false;
		bool ndsFreeLayout = _ndsFreeLayout;
		Rectangle rectangle;
		lock (_core.FrameLock)
		{
			Bitmap frameBitmap = _core.FrameBitmap;
			if (frameBitmap == null)
			{
				rectangle = Rectangle.Empty;
			}
			else if (ndsFreeLayout)
			{
				EnsureNdsFreeLayout();
				Rectangle rectangle2 = NdsNormToPixel(_ndsTopNorm, contentArea, top);
				bottomRect = NdsNormToPixel(_ndsBottomNorm, contentArea, top);
				rectangle = rectangle2;
				num = frameBitmap.Height / 2;
			}
			else if (_platform == RetroPlatform.NDS && _ndsSplitView)
			{
				NdsSplitRects(frameBitmap, contentArea, top, out var rectangle2, out bottomRect, out var _, out var _);
				rectangle = rectangle2;
				num = frameBitmap.Height / 2;
				portraitTouch = _ndsPortrait;
			}
			else if (_platform == RetroPlatform.NDS && _ndsPortrait)
			{
				Rectangle innerP = new Rectangle(contentArea.X, contentArea.Y + top, contentArea.Width,
					Math.Max(1, contentArea.Height - top));
				ScreenGeometry.NdsPortraitLayout(frameBitmap.Width, frameBitmap.Height, 0, innerP,
					out var topP, out bottomRect, out var _);
				rectangle = topP;
				num = frameBitmap.Height / 2;
				portraitTouch = true;
			}
			else if (_platform == RetroPlatform.ThreeDS && _threeDsPortrait)
			{
				Rectangle innerP = new Rectangle(contentArea.X, contentArea.Y + top, contentArea.Width,
					Math.Max(1, contentArea.Height - top));
				ScreenGeometry.ThreeDsPortraitLayout(innerP, out var topP, out bottomRect, out var _);
				rectangle = topP;
				portraitTouch = true;
			}
			else if (_platform == RetroPlatform.ThreeDS && frameBitmap.Height >= 2)
			{
				int gap3;
				Rectangle top3;
				ScreenGeometry.ThreeDsSplitLayout(frameBitmap.Width, frameBitmap.Height, ScreenGeometry.ThreeDsRealGapPx,
					contentArea, out top3, out bottomRect, out gap3);
				rectangle = top3;
			}
			else
			{
				rectangle = FrameDestRect(frameBitmap, contentArea, top);
			}
		}
		int num4;
		int num5;
		if (ndsFreeLayout)
		{
			if (bottomRect.Width <= 0 || !bottomRect.Contains(p))
			{
				return;
			}
			double num2 = (double)(p.X - bottomRect.X) / (double)bottomRect.Width * 256.0;
			double num3 = (double)num + (double)(p.Y - bottomRect.Y) / (double)bottomRect.Height * (double)num;
			num4 = (int)Math.Round(num2 / 256.0 * 65534.0 - 32767.0);
			num5 = (int)Math.Round(num3 / 384.0 * 65534.0 - 32767.0);
		}
		else if (_platform == RetroPlatform.NDS && _ndsSplitView)
		{
			if (bottomRect.Width <= 0 || !bottomRect.Contains(p))
			{
				return;
			}
			if (portraitTouch)
			{
				double fx = (double)(p.X - bottomRect.X) / Math.Max(1, bottomRect.Width);
				double fy = (double)(p.Y - bottomRect.Y) / Math.Max(1, bottomRect.Height);
				ScreenGeometry.UnrotateNormalized(ref fx, ref fy, PortraitClockwise);
				double frameX = fx * 256.0;
				double frameY = num + fy * num;
				num4 = (int)Math.Round(frameX / 256.0 * 65534.0 - 32767.0);
				num5 = (int)Math.Round(frameY / 384.0 * 65534.0 - 32767.0);
			}
			else
			{
				double num6 = (double)bottomRect.Width / 256.0;
				double num2 = (double)(p.X - bottomRect.X) / num6;
				double num3 = (double)num + (double)(p.Y - bottomRect.Y) / num6;
				num4 = (int)Math.Round(num2 / 256.0 * 65534.0 - 32767.0);
				num5 = (int)Math.Round(num3 / 384.0 * 65534.0 - 32767.0);
			}
		}
		else if (portraitTouch && _platform == RetroPlatform.NDS)
		{
			if (bottomRect.Width <= 0 || !bottomRect.Contains(p))
			{
				return;
			}
			double fx = (double)(p.X - bottomRect.X) / Math.Max(1, bottomRect.Width);
			double fy = (double)(p.Y - bottomRect.Y) / Math.Max(1, bottomRect.Height);
			ScreenGeometry.UnrotateNormalized(ref fx, ref fy, PortraitClockwise);
			double frameX = fx * 256.0;
			double frameY = num + fy * num;
			num4 = (int)Math.Round(frameX / 256.0 * 65534.0 - 32767.0);
			num5 = (int)Math.Round(frameY / 384.0 * 65534.0 - 32767.0);
		}
		else if (portraitTouch && _platform == RetroPlatform.ThreeDS)
		{
			if (bottomRect.Width <= 0 || !bottomRect.Contains(p))
			{
				return;
			}
			double fx = (double)(p.X - bottomRect.X) / Math.Max(1, bottomRect.Width);
			double fy = (double)(p.Y - bottomRect.Y) / Math.Max(1, bottomRect.Height);
			ScreenGeometry.UnrotateNormalized(ref fx, ref fy, PortraitClockwise);
			double frameX = 40.0 + fx * 320.0;
			double frameY = 240.0 + fy * 240.0;
			num4 = (int)Math.Round(frameX / 400.0 * 65534.0 - 32767.0);
			num5 = (int)Math.Round(frameY / 480.0 * 65534.0 - 32767.0);
		}
		else if (_platform == RetroPlatform.ThreeDS)
		{
			if (bottomRect.Width <= 0 || !bottomRect.Contains(p))
			{
				return;
			}
			double sx = (double)bottomRect.Width / 320.0;
			double sy = (double)bottomRect.Height / 240.0;
			double fx = 40.0 + (double)(p.X - bottomRect.X) / sx;
			double fy = 240.0 + (double)(p.Y - bottomRect.Y) / sy;
			num4 = (int)Math.Round(fx / 400.0 * 65534.0 - 32767.0);
			num5 = (int)Math.Round(fy / 480.0 * 65534.0 - 32767.0);
		}
		else
		{
			if (rectangle.Width <= 0 || rectangle.Height <= 0)
			{
				return;
			}
			int num7 = p.X - rectangle.X;
			int num8 = p.Y - rectangle.Y;
			if (num7 < 0)
			{
				num7 = 0;
			}
			if (num7 >= rectangle.Width)
			{
				num7 = rectangle.Width - 1;
			}
			if (num8 < 0)
			{
				num8 = 0;
			}
			if (num8 >= rectangle.Height)
			{
				num8 = rectangle.Height - 1;
			}
			num4 = (int)Math.Round((double)num7 / (double)rectangle.Width * 65534.0 - 32767.0);
			num5 = (int)Math.Round((double)num8 / (double)rectangle.Height * 65534.0 - 32767.0);
		}
		_core.SetPointer(num4, num5, down);
		if (Environment.GetEnvironmentVariable("RETROTOOL_TOUCH_DEBUG") == "1")
		{
			try
			{
				string touchLog = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "touch.log");
				Directory.CreateDirectory(Path.GetDirectoryName(touchLog));
				File.AppendAllText(touchLog, DateTime.Now.ToString("HH:mm:ss.fff") + " client=" + base.ClientSize.Width + "x" + base.ClientSize.Height + " content=" + contentArea + " top=" + top + " dest=" + rectangle + " bottom=" + bottomRect + " p=" + p.X + "," + p.Y + " ds=" + num4 + "," + num5 + " split=" + _ndsSplitView + " dual=" + _ndsDualScreen + " free=" + _ndsFreeLayout + " full=" + _fullscreen + " border=" + _frameBorder + " menuH=" + ((_menu != null && _menu.Visible) ? _menu.Height : -1) + "\r\n", Encoding.UTF8);
			}
			catch { }
		}
		_touchDown = down;
		if (Environment.GetEnvironmentVariable("RETROTOOL_TOUCH_DEBUG") == "1")
		{
			ShowTitleInfo("touch " + num4 + "," + num5 + (down ? " down" : " up") + (_ndsSplitView ? " split" : " combined") + " dest=" + rectangle.X + "," + rectangle.Y + "," + rectangle.Width + "x" + rectangle.Height + " click=" + p.X + "," + p.Y);
		}
	}

	private void DrawWindowFrame(Graphics g)
	{
		int frameBorder = _frameBorder;
		if (_fullscreen || frameBorder <= 0)
		{
			return;
		}
		int num = base.ClientSize.Width;
		int num2 = base.ClientSize.Height;
		int num3 = ((_menu != null && _menu.Visible) ? _menu.Height : 0);
		if (num3 > num2 - frameBorder)
		{
			num3 = num2 - frameBorder;
		}
		using (SolidBrush brush = new SolidBrush(Color.FromArgb(52, 56, 64)))
		{
			g.FillRectangle(brush, 0, num3, frameBorder, num2 - num3);
			g.FillRectangle(brush, num - frameBorder, num3, frameBorder, num2 - num3);
			g.FillRectangle(brush, 0, num2 - frameBorder, num, frameBorder);
		}
		int num4 = Math.Max(1, Dpi.S(1));
		using SolidBrush brush2 = new SolidBrush(Color.FromArgb(92, 98, 110));
		g.FillRectangle(brush2, frameBorder - num4, num3, num4, num2 - num3);
		g.FillRectangle(brush2, num - frameBorder, num3, num4, num2 - num3);
		g.FillRectangle(brush2, frameBorder - num4, num2 - frameBorder, num - 2 * frameBorder + 2 * num4, num4);
	}

	private void DrawLinkBanner(Graphics g, Rectangle area, int top)
	{
		if (_linkMessage.Length != 0 && !(DateTime.Now > _linkMessageUntil))
		{
			if (_osdFont == null)
			{
				_osdFont = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
			}
			Size size = TextRenderer.MeasureText(g, _linkMessage, _osdFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
			int num = Dpi.S(6);
			int num2 = area.X + area.Width - size.Width - Dpi.S(10) - num;
			int num3 = area.Y + top + Dpi.S(8);
			using (SolidBrush brush = new SolidBrush(Color.FromArgb(170, 0, 0, 0)))
			{
				g.FillRectangle(brush, new Rectangle(num2 - num, num3 - num, size.Width + num * 2, size.Height + num * 2));
			}
			TextRenderer.DrawText(g, _linkMessage, _osdFont, new Rectangle(num2, num3, size.Width, size.Height), Color.White, TextFormatFlags.NoPadding);
		}
	}

	private void DrawOsd(Graphics g, Rectangle area, int top)
	{
		if (_osdFont == null)
		{
			_osdFont = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
		}
		string text = "帧 " + _frameIndex + "   " + SpeedLabel();
		string text2 = "";
		string[] array = new string[12]
		{
			"B", "", "Sel", "Start", "↑", "↓", "←", "→", "A", "",
			"L", "R"
		};
		if (_frameMode)
		{
			for (int i = 0; i < _frameCombo.Count; i++)
			{
				int num = _frameCombo[i];
				if (num >= 0 && num < array.Length && array[num].Length != 0)
				{
					if (text2.Length > 0)
					{
						text2 += " ";
					}
					text2 += array[num];
				}
			}
		}
		else
		{
			for (int i = 0; i < array.Length; i++)
			{
				if (array[i].Length != 0 && _liveButtons[i])
				{
					if (text2.Length > 0)
					{
						text2 += " ";
					}
					text2 += array[i];
				}
			}
		}
		if (text2.Length > 0)
		{
			text = text + "   " + text2;
		}
		Point point = new Point(area.X + Dpi.S(10), area.Y + top + Dpi.S(8));
		Size size = TextRenderer.MeasureText(g, text, _osdFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
		int num2 = Dpi.S(4);
		using (SolidBrush brush = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
		{
			g.FillRectangle(brush, new Rectangle(point.X - num2, point.Y - num2, size.Width + num2 * 2, size.Height + num2 * 2));
		}
		TextRenderer.DrawText(g, text, _osdFont, new Rectangle(point.X, point.Y, size.Width, size.Height), Color.White, TextFormatFlags.NoPadding);
	}

	protected override bool IsInputKey(Keys keyData)
	{
		if (keyData == Keys.Tab)
		{
			return true;
		}
		for (int i = 0; i < Actions.All.Length; i++)
		{
			if ((_keys != null && keyData == _keys.Get(Actions.All[i])) ||
				(_systemKeys != null && keyData == _systemKeys.Get(Actions.All[i])))
			{
				return true;
			}
		}
		return base.IsInputKey(keyData);
	}

	protected override void OnPreviewKeyDown(PreviewKeyDownEventArgs e)
	{
		if (e.KeyCode == Keys.Tab)
		{
			e.IsInputKey = true;
		}
		base.OnPreviewKeyDown(e);
	}

	protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
	{
		if (HandleCommandKey(keyData))
		{
			return true;
		}
		return base.ProcessCmdKey(ref msg, keyData);
	}

	internal bool HandleCommandKey(Keys keyData)
	{
		bool flag = (keyData & Keys.Control) == Keys.Control;
		bool flag2 = (keyData & Keys.Shift) == Keys.Shift;
		if (HasGame && keyData == _systemKeys.Get("framestep"))
		{
			StepFrame();
			return true;
		}
		if (HasGame && keyData == _systemKeys.Get("rewindstep"))
		{
			StepBackFrame();
			return true;
		}
		if (flag && !flag2 && (keyData & Keys.Alt) == 0)
		{
			if ((keyData & Keys.KeyCode) == Keys.Up)
			{
				AdjustVolume(10);
				return true;
			}
			if ((keyData & Keys.KeyCode) == Keys.Down)
			{
				AdjustVolume(-10);
				return true;
			}
		}
		if (flag != flag2)
		{
			int num = FunctionKeySlot(keyData & Keys.KeyCode);
			if (num > 0)
			{
				if (HasGame)
				{
					if (flag)
					{
						SaveState(num);
					}
					else
					{
						LoadState(num);
					}
				}
				return true;
			}
		}
		return false;
	}

	private static int FunctionKeySlot(Keys key)
	{
		return key switch
		{
			Keys.F1 => 1, 
			Keys.F2 => 2, 
			Keys.F3 => 3, 
			Keys.F4 => 4, 
			Keys.F5 => 5, 
			Keys.F6 => 6, 
			Keys.F7 => 7, 
			Keys.F8 => 8, 
			Keys.F9 => 9, 
			Keys.F10 => 10, 
			Keys.F11 => 11, 
			Keys.F12 => 12, 
			_ => 0, 
		};
	}

	internal void HandleGameKeyDown(Keys keyCode)
	{
		KeyEventArgs e = new KeyEventArgs(keyCode);
		OnKeyDown(e);
	}

	internal void HandleGameKeyUp(Keys keyCode)
	{
		KeyEventArgs e = new KeyEventArgs(keyCode);
		OnKeyUp(e);
	}

	protected override void OnKeyDown(KeyEventArgs e)
	{
		base.OnKeyDown(e);
		/* Ctrl+Shift+D：调试模式（绿框 + 秒表 + 帧率 + 色卡 + 音频示波器）
		   Ctrl+Shift+O：帧率/卡顿 OSD（**不能再用 Ctrl+Shift+F**：那是微软拼音"简/繁切换"的
		   系统级热键，按下会把用户的输入法切成繁体——2026-12-01 用户实测踩到，已改 O）
		   不用 F3/F4：默认键位里它们是"内存搜索/逐帧"，抢了会破坏原有功能。 */
		if (e.KeyCode == Keys.D && e.Control && e.Shift)
		{
			SetDebugMode(!_debugMode);
			UpdateDebugMenu();
			e.Handled = true;
			return;
		}
		if (e.KeyCode == Keys.O && e.Control && e.Shift)
		{
			_showFps = !_showFps;
			UpdateDebugMenu();
			Invalidate();
			e.Handled = true;
			return;
		}
		if (_rewindPause)
		{
			if (e.KeyCode == Keys.Escape)
			{
				CancelRewind();
				e.Handled = true;
				return;
			}
			if (MatchesAction(e, "rewind") || MatchesAction(e, "rewindstep"))
			{
				StepRewindPause(-1);
				e.Handled = true;
				return;
			}
			if (MatchesAction(e, "framestep"))
			{
				StepRewindPause(1);
				e.Handled = true;
				return;
			}
			if (TryInjectRewindResumeKey(e.KeyCode))
			{
				e.Handled = true;
				return;
			}
			FinishRewindResume();
		}
		if (e.KeyCode == Keys.F1)
		{
			OpenSystemSettings();
			e.Handled = true;
		}
		else if (e.KeyCode == Keys.F2)
		{
			SetScaleMode((ScaleMode)((int)(_scaleMode + 1) % 3));
			e.Handled = true;
		}
		else
		{
			if (!HasGame)
			{
				return;
			}
			if (MatchesAction(e, "framestep"))
			{
				StepFrame();
				e.Handled = true;
				return;
			}
			if (MatchesAction(e, "rewindstep"))
			{
				StepBackFrame();
				e.Handled = true;
				return;
			}
			if (MatchesAction(e, "rewind"))
			{
				StartRewind();
				e.Handled = true;
				return;
			}
			if (MatchesAction(e, "memorysearch"))
			{
				OpenMemorySearch();
				e.Handled = true;
				return;
			}
			if (MatchesAction(e, "pause"))
			{
				TogglePause();
				e.Handled = true;
				return;
			}
			if (MatchesAction(e, "fullscreen"))
			{
				ToggleFullscreen();
				e.Handled = true;
				return;
			}
			if (MatchesAction(e, "fastforward"))
			{
				_fastForward = true;
				UpdateAudioMute();
				e.Handled = true;
				return;
			}
			if (HandleStickKey(e.KeyCode, true, 0))
			{
				e.Handled = true;
				return;
			}
			string tabId = PlatformRegistry.TabIdFor(_platform);
			int coreKey = _keys.CoreKeyFor(e.KeyCode, tabId);
			if (coreKey >= 0)
			{
				SetLiveCoreKey(coreKey, true);
				e.Handled = true;
				return;
			}
			int num = _keys.LibretroIdFor(e.KeyCode, tabId);
			if (num >= 0)
			{
				PressButton(0, num, down: true);
				e.Handled = true;
			}
			else if (HandleStickKey(e.KeyCode, true, 1))
			{
				e.Handled = true;
			}
			else if (_keys2 != null)
			{
				int num2 = _keys2.LibretroIdFor(e.KeyCode, tabId);
				if (num2 >= 0)
				{
					PressButton(1, num2, down: true);
					e.Handled = true;
				}
			}
		}
	}

	protected override void OnKeyUp(KeyEventArgs e)
	{
		base.OnKeyUp(e);
		if (!HasGame)
		{
			return;
		}
		if (MatchesAction(e, "rewind"))
		{
			StopRewind();
			e.Handled = true;
			return;
		}
		if (MatchesAction(e, "fastforward"))
		{
			_fastForward = false;
			UpdateAudioMute();
			e.Handled = true;
			return;
		}
		if (HandleStickKey(e.KeyCode, false, 0))
		{
			e.Handled = true;
			return;
		}
		string tabId = PlatformRegistry.TabIdFor(_platform);
		int coreKey = _keys.CoreKeyFor(e.KeyCode, tabId);
		if (coreKey >= 0)
		{
			SetLiveCoreKey(coreKey, false);
			e.Handled = true;
			return;
		}
		int num = _keys.LibretroIdFor(e.KeyCode, tabId);
		if (num >= 0)
		{
			PressButton(0, num, down: false);
			e.Handled = true;
		}
		else if (HandleStickKey(e.KeyCode, false, 1))
		{
			e.Handled = true;
		}
		else if (_keys2 != null)
		{
			int num2 = _keys2.LibretroIdFor(e.KeyCode, tabId);
			if (num2 >= 0)
			{
				PressButton(1, num2, down: false);
				e.Handled = true;
			}
		}
	}

	private bool MatchesAction(KeyEventArgs e, string action)
	{
		Keys keys = _systemKeys.Get(action);
		return keys != Keys.None && (e.KeyData & ~Keys.Alt) == keys;
	}

	private void OpenStateManager()
	{
		if (!HasGame || _stateFile == null)
		{
			return;
		}
		bool paused = _paused;
		_paused = true;
		UpdateTitle();
		Invalidate();
		try
		{
			using StateManagerForm stateManagerForm = new StateManagerForm(_stateFile, _gameName, delegate(int slot)
			{
				LoadState(slot);
			}, delegate(int slot)
			{
				SaveState(slot);
			}, () => UndoLastState());
			stateManagerForm.ShowDialog(this);
		}
		finally
		{
			_paused = paused;
			RefreshSlotLists();
			UpdateTitle();
			Invalidate();
		}
	}

	private byte[] CaptureSnapshot()
	{
		if (_core == null)
		{
			return null;
		}
		lock (_core.FrameLock)
		{
			Bitmap frameBitmap = _core.FrameBitmap;
			if (frameBitmap == null)
			{
				return null;
			}
			try
			{
				using Bitmap bitmap = new Bitmap(frameBitmap.Width, frameBitmap.Height, PixelFormat.Format32bppRgb);
				using (Graphics graphics = Graphics.FromImage(bitmap))
				{
					graphics.DrawImage(frameBitmap, 0, 0, frameBitmap.Width, frameBitmap.Height);
				}
				using MemoryStream memoryStream = new MemoryStream();
				bitmap.Save(memoryStream, ImageFormat.Png);
				return memoryStream.ToArray();
			}
			catch
			{
				return null;
			}
		}
	}

	private void OpenMemorySearch()
	{
		if (!HasGame)
		{
			return;
		}
		if (_memoryForm != null && !_memoryForm.IsDisposed)
		{
			_memoryForm.Activate();
			return;
		}
		_paused = true;
		UpdateTitle();
		Invalidate();
		_memoryForm = new MemorySearchForm(_core, delegate(bool paused)
		{
			_paused = paused;
			UpdateTitle();
			Invalidate();
		}, _gameName, _romPath);
		_memoryForm.FormClosed += delegate
		{
			_memoryForm = null;
		};
		_memoryForm.Show(this);
	}

	private void SetNdsPortrait(string mode)
	{
		bool oldPortrait = _ndsPortrait;
		bool oldSplit = _ndsSplitView;
		bool oldDual = _ndsDualScreen;
		int oldGap = _ndsScreenGap;
		_ndsPortrait = !string.Equals(mode, "Off", StringComparison.Ordinal);
		_ndsPortraitCw = !string.Equals(mode, "CCW", StringComparison.Ordinal);
		UpdateNdsPortraitMenu();
		if (_platform == RetroPlatform.NDS && _core != null && _core.HasGame)
		{
			UpdateBottomWindow();
			if (_bottomForm != null && !_bottomForm.IsDisposed)
			{
				_bottomForm.Portrait = BottomPortrait;
				_bottomForm.PortraitClockwise = BottomPortraitClockwise;
			}
			ReflowNdsWindowAfterLayout(oldDual, oldSplit, oldPortrait, oldGap);
			if (_ndsDualScreen)
			{
				if (_ndsPortrait)
				{
					ArrangeNdsPortraitDual();
				}
				else
				{
					if (_bottomForm != null && !_bottomForm.IsDisposed) _bottomForm.TopInset = 0;
					AlignAndFitBottom();
					_bottomAutoAligned = true;
				}
			}
			Invalidate();
			ShowTitleInfo("NDS 竖屏方向：" + (string.Equals(mode, "Off", StringComparison.Ordinal) ? "关闭" :
				(string.Equals(mode, "CCW", StringComparison.Ordinal) ? "逆时针 90°" : "顺时针 90°")) + "（立即生效）");
		}
		SaveSettings(SettingsPath);
	}

	private void SetThreeDsPortrait(string mode)
	{
		bool oldPortrait = _threeDsPortrait;
		bool oldDual = _ndsDualScreen;
		_threeDsPortrait = !string.Equals(mode, "Off", StringComparison.Ordinal);
		_threeDsPortraitCw = !string.Equals(mode, "CCW", StringComparison.Ordinal);
		if (_platform == RetroPlatform.ThreeDS && _core != null && _core.HasGame)
		{
			UpdateBottomWindow();
			if (_bottomForm != null && !_bottomForm.IsDisposed)
			{
				_bottomForm.Portrait = BottomPortrait;
				_bottomForm.PortraitClockwise = BottomPortraitClockwise;
			}
			ReflowThreeDsWindowAfterLayout(oldDual, oldPortrait);
			if (_ndsDualScreen)
			{
				if (_threeDsPortrait) ArrangeThreeDsPortraitDual();
				else
				{
					if (_bottomForm != null && !_bottomForm.IsDisposed) _bottomForm.TopInset = 0;
					AlignAndFitBottom();
					_bottomAutoAligned = true;
				}
			}
			Invalidate();
			ShowTitleInfo("3DS 竖屏方向：" + (string.Equals(mode, "Off", StringComparison.Ordinal) ? "关闭" :
				(string.Equals(mode, "CCW", StringComparison.Ordinal) ? "逆时针 90°" : "顺时针 90°")) + "（立即生效）");
		}
		SaveSettings(SettingsPath);
	}

	private void UpdateNdsPortraitMenu()
	{
		if (_miNdsPortraitItems == null) return;
		string current = _ndsPortrait ? (_ndsPortraitCw ? "CW" : "CCW") : "Off";
		foreach (ToolStripMenuItem item in _miNdsPortraitItems)
		{
			if (item == null) continue;
			item.Checked = string.Equals((string)item.Tag, current, StringComparison.Ordinal);
		}
	}

	private void OpenSystemSettings()
	{
		bool paused = _paused;
		_paused = true;
		bool flag = false;
		bool flag2 = false;
		bool flag3 = false;
		bool ndsRenderChanged = false;
		bool oldNdsPortrait = _ndsPortrait;
		bool oldNdsSplit = _ndsSplitView;
		bool oldNdsDual = _ndsDualScreen;
		int oldNdsGap = _ndsScreenGap;
		bool oldThreeDsPortrait = _threeDsPortrait;
		bool flag4 = false;
		bool pspChanged = false;
		bool wiiuNeedsReload = false;
		try
		{
			LoadTrace("settings open begin");
			string lockedTabId = (HasGame ? PlatformRegistry.TabIdFor(_platform) : null);
			Dictionary<string, string> dataDirsBefore = PlatformData.Snapshot();
			using SystemSettingsForm systemSettingsForm = new SystemSettingsForm(_scaleMode, _inactiveMode, _volume, _audioDevice, _speedMuteAudio, _gbModelChoice, _gbPalette, _sgbBorders, _bootAnimation, lockedTabId, _ndsLayout, _ndsScreenGap, _ndsTouchMode, _ndsConsoleMode, _ndsBootDirectly, (_ndsDualScreen ? "Free" : (_ndsSplitView ? "Split" : "Combined")), _ndsGbaPath, _ndsGbaAsk, _ndsAudioInterp, _ndsDualScreen, _bottomTopmost, _windowFree, _ndsBottomChromeless, _ndsBottomFullscreen, _platform == RetroPlatform.ThreeDS && _ndsDualScreen, _3dMode, _3dFactor, _motion3d, _micSource, _camImage, _fullscreen, _backgroundImage, _motionSpeed, _motionReturn, _pspResolution, _pspCpuCore, _pspAutoFrameSkip, _pspFastMemory, _pspFrameDup, null, _psMemoryCardPath, _psCard2Path,
				_pad1Index, _pad2Index, _rumbleEnabled,
				_ndsPortrait ? (_ndsPortraitCw ? "CW" : "CCW") : "Off",
				_threeDsPortrait ? (_threeDsPortraitCw ? "CW" : "CCW") : "Off",
				_ssRegion, _ssCart, _rewindOn, _rewindSec, _simpleSettings, _scanlines, _theme, _language,
				PlatformData.Snapshot(), _wiiuView);
			LoadTrace("settings form built");
			string backgroundBefore = _backgroundImage;
			systemSettingsForm.BackgroundChanged += delegate
			{
				string picked = systemSettingsForm.ResultBackgroundImage;
				if (string.Equals(picked, _backgroundImage, StringComparison.OrdinalIgnoreCase)) return;
				_backgroundImage = picked;
				LogBackground("picked: " + picked + " exists=" + File.Exists(picked));
				ReleaseBackground();
				ApplyBackgroundWindowSize();
				Invalidate();
				try { SaveSettings(SettingsPath); } catch { }
			};
			DialogResult settingsResult = systemSettingsForm.ShowDialog(this);
			LoadTrace("settings closed");
			if (settingsResult != DialogResult.OK && !string.Equals(backgroundBefore, _backgroundImage, StringComparison.OrdinalIgnoreCase))
			{
				/* 取消：恢复原来的背景 */
				_backgroundImage = backgroundBefore;
				ReleaseBackground();
				Invalidate();
				try { SaveSettings(SettingsPath); } catch { }
			}
			if (settingsResult == DialogResult.OK)
			{
				/* 数据目录：只在用户改过的机种上做迁移/junction；取消则完全不碰。 */
				Dictionary<string, string> dataDirsAfter = systemSettingsForm.ResultDataDirs;
				List<string> dataDirErrors = null;
				foreach (PlatformDataDef dataDef in PlatformData.Defs)
				{
					string beforeValue;
					dataDirsBefore.TryGetValue(dataDef.Id, out beforeValue);
					string afterValue;
					dataDirsAfter.TryGetValue(dataDef.Id, out afterValue);
					if (string.Equals(beforeValue ?? "", afterValue ?? "", StringComparison.OrdinalIgnoreCase)) continue;
					PlatformData.Set(dataDef.Id, afterValue);
					Cursor previousCursor = Cursor;
					Cursor = Cursors.WaitCursor;
					try
					{
						string dataMsg;
						if (!PlatformData.Apply(dataDef.Id, out dataMsg))
						{
							if (dataDirErrors == null) dataDirErrors = new List<string>();
							dataDirErrors.Add(dataMsg);
						}
					}
					finally
					{
						Cursor = previousCursor;
					}
				}
				if (dataDirErrors != null)
				{
					MessageBox.Show(this, string.Join("\r\n\r\n", dataDirErrors.ToArray()),
						"数据目录切换失败", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				}
				_psMemoryCardPath = systemSettingsForm.ResultPsMemoryCard;
			_psCard2Path = systemSettingsForm.ResultPsCard2;
			_rewindOn.Clear(); _rewindSec.Clear();
			foreach (var kv in systemSettingsForm.ResultRewindOn) _rewindOn[kv.Key] = kv.Value;
			foreach (var kv in systemSettingsForm.ResultRewindSec) _rewindSec[kv.Key] = kv.Value;
			ApplyRewindFor(_platform);
				try { MemoryCardManager.Ensure(_psMemoryCardPath); } catch { }
				_ssRegion = systemSettingsForm.ResultSsRegion;
				_ssCart = systemSettingsForm.ResultSsCart;
				string languageBefore = _language;
				_language = systemSettingsForm.ResultLanguage;
				if (!string.Equals(languageBefore, _language, StringComparison.Ordinal))
				{
					ShowTitleInfo(Localization.T("语言设置已保存，重启后生效"));
				}
				bool padChanged = _pad1Index != systemSettingsForm.ResultPad1Index ||
					_pad2Index != systemSettingsForm.ResultPad2Index;
				_pad1Index = systemSettingsForm.ResultPad1Index;
				_pad2Index = systemSettingsForm.ResultPad2Index;
				_rumbleEnabled = systemSettingsForm.ResultRumbleEnabled;
				if (_core != null) _core.RumbleEnabled = _rumbleEnabled;
				if (padChanged || !_rumbleEnabled)
				{
					StopRumble();
				}
				_scaleMode = systemSettingsForm.ResultScaleMode;
				_inactiveMode = systemSettingsForm.ResultInactiveMode;
				if (!string.IsNullOrEmpty(_wfcProfile)) _inactiveMode = InactiveMode.None;
				string resultAudioDevice = systemSettingsForm.ResultAudioDevice;
				bool reopenDevice = !string.Equals(_audioDevice, resultAudioDevice, StringComparison.OrdinalIgnoreCase);
				_volume = systemSettingsForm.ResultVolume;
				_audioDevice = resultAudioDevice;
				_speedMuteAudio = systemSettingsForm.ResultSpeedMuteAudio;
				string resultGbModel = systemSettingsForm.ResultGbModel;
				string resultGbPalette = systemSettingsForm.ResultGbPalette;
				bool resultSgbBorders = systemSettingsForm.ResultSgbBorders;
				flag = !string.Equals(_gbModelChoice, resultGbModel, StringComparison.Ordinal) || !string.Equals(_gbPalette, resultGbPalette, StringComparison.Ordinal) || _sgbBorders != resultSgbBorders;
				_gbModelChoice = resultGbModel;
				_gbPalette = resultGbPalette;
				_sgbBorders = resultSgbBorders;
				flag2 = systemSettingsForm.ResultBootAnimation != _bootAnimation;
				_bootAnimation = systemSettingsForm.ResultBootAnimation;
				if (_miBoot != null && _miBoot.Checked != _bootAnimation)
				{
					_miBoot.Checked = _bootAnimation;
				}
				bool flag6 = !string.Equals(_ndsGbaPath, systemSettingsForm.ResultNdsGbaPath, StringComparison.OrdinalIgnoreCase);
				string resultPortrait = systemSettingsForm.ResultNdsPortrait;
				bool portraitChanged = _ndsPortrait != !string.Equals(resultPortrait, "Off", StringComparison.Ordinal) ||
					(_ndsPortrait && _ndsPortraitCw != string.Equals(resultPortrait, "CW", StringComparison.Ordinal));
				ndsRenderChanged = !string.Equals(_ndsLayout, systemSettingsForm.ResultNdsLayout, StringComparison.Ordinal)
					|| _ndsScreenGap != systemSettingsForm.ResultNdsScreenGap
					|| !string.Equals(_ndsTouchMode, systemSettingsForm.ResultNdsTouchMode, StringComparison.Ordinal)
					|| portraitChanged;
				/* 控制台模式 / 开机直启 / Slot-2 GBA 卡仍然需要重载核心；画面排列不再触发重载。 */
				flag3 = !string.Equals(_ndsConsoleMode, systemSettingsForm.ResultNdsConsoleMode, StringComparison.Ordinal)
					|| _ndsBootDirectly != systemSettingsForm.ResultNdsBootDirectly || flag6;
				_ndsLayout = systemSettingsForm.ResultNdsLayout;
				_ndsScreenGap = systemSettingsForm.ResultNdsScreenGap;
				_ndsTouchMode = systemSettingsForm.ResultNdsTouchMode;
				_ndsPortrait = !string.Equals(resultPortrait, "Off", StringComparison.Ordinal);
				_ndsPortraitCw = !string.Equals(resultPortrait, "CCW", StringComparison.Ordinal);
				string result3dsPortrait = systemSettingsForm.ResultThreeDsPortrait;
				bool tdsPortraitChanged = _threeDsPortrait != !string.Equals(result3dsPortrait, "Off", StringComparison.Ordinal) ||
					(_threeDsPortrait && _threeDsPortraitCw != string.Equals(result3dsPortrait, "CW", StringComparison.Ordinal));
				_threeDsPortrait = !string.Equals(result3dsPortrait, "Off", StringComparison.Ordinal);
				_threeDsPortraitCw = !string.Equals(result3dsPortrait, "CCW", StringComparison.Ordinal);
				ndsRenderChanged |= tdsPortraitChanged;
				_ndsConsoleMode = systemSettingsForm.ResultNdsConsoleMode;
				_ndsBootDirectly = systemSettingsForm.ResultNdsBootDirectly;
				_ndsGbaPath = systemSettingsForm.ResultNdsGbaPath;
				_ndsGbaAsk = systemSettingsForm.ResultNdsGbaAsk;
				_ndsAudioInterp = systemSettingsForm.ResultNdsAudioInterp;
				string resultNdsView = systemSettingsForm.ResultNdsView;
				bool viewDirty = systemSettingsForm.ResultNdsViewDirty;
				bool threeDsDualDirty = systemSettingsForm.ResultThreeDsDualDirty;
				if (_platform == RetroPlatform.WiiU && systemSettingsForm.ResultWiiuViewDirty)
				{
					string newWiiuView = systemSettingsForm.ResultWiiuView;
					if (!string.Equals(_wiiuView, newWiiuView, StringComparison.OrdinalIgnoreCase))
					{
						bool wasDual = _ndsDualScreen;
						_wiiuView = newWiiuView;
						_ndsDualScreen = _wiiuView == "Dual";
						if (_ndsDualScreen && !wasDual)
						{
							_wiiuBottomBounds = Rectangle.Empty;
							_bottomAutoAligned = true;
						}
						bool applied = _core != null && _core.SetScreenLayout(WiiULayoutCode(_wiiuView));
						if (!applied && HasGame) wiiuNeedsReload = true;
						ndsRenderChanged = true;
					}
				}
				bool flag7;
				bool flag8;
				if (_platform == RetroPlatform.ThreeDS)
				{
					flag7 = threeDsDualDirty ? systemSettingsForm.ResultThreeDsDual : _ndsDualScreen;
					flag8 = false;
					if (threeDsDualDirty) _threeDsDualPreference = flag7;
				}
				else if (_platform == RetroPlatform.WiiU)
				{
					/* WiiU 的双窗口只由上面的 _wiiuView 决定，不能被 NDS 的页面设置覆盖。 */
					flag7 = _ndsDualScreen;
					flag8 = false;
				}
				else
				{
					flag7 = viewDirty ? string.Equals(resultNdsView, "Free", StringComparison.Ordinal) : _ndsDualScreen;
					flag8 = viewDirty ? string.Equals(resultNdsView, "Split", StringComparison.Ordinal) : _ndsSplitView;
					if (viewDirty) _ndsViewPreference = resultNdsView;
				}
				ndsRenderChanged |= flag7 != _ndsDualScreen || flag8 != _ndsSplitView;
				if (flag7 && !_ndsDualScreen)
				{
					_ndsBottomBounds = Rectangle.Empty;
					_bottomAutoAligned = true;
				}
				_ndsDualScreen = flag7;
				_ndsFreeLayout = false;
				_ndsSplitView = flag8;
				_bottomTopmost = systemSettingsForm.ResultNdsBottomTopmost;
				_ndsBottomChromeless = systemSettingsForm.ResultNdsBottomChromeless;
				_ndsBottomFullscreen = systemSettingsForm.ResultNdsBottomFullscreen;
				_3dMode = systemSettingsForm.ResultThreedMode;
				_3dFactor = systemSettingsForm.ResultThreedFactor;
				_motion3d = systemSettingsForm.ResultMotion3d;
				_motionSpeed = systemSettingsForm.ResultMotionSpeed;
				_motionReturn = systemSettingsForm.ResultMotionReturn;
				if (_platform == RetroPlatform.ThreeDS && _core != null)
				{
					_motionLocked = false;
					_motPitchCur = _motYawCur = _motRollCur = 0f;
					_core.SetMotion(0f, -1f, 0f, 0f, 0f, 0f);
				}
				_micSource = systemSettingsForm.ResultMicSource;
				_camImage = systemSettingsForm.ResultCamImage;
				string resultPspRes = systemSettingsForm.ResultPspResolution;
				string resultPspCpu = systemSettingsForm.ResultPspCpuCore;
				bool resultPspAutoSkip = systemSettingsForm.ResultPspAutoFrameSkip;
				bool resultPspFastMem = systemSettingsForm.ResultPspFastMemory;
				bool resultPspDup = systemSettingsForm.ResultPspFrameDup;
				pspChanged = !string.Equals(_pspResolution, resultPspRes, StringComparison.Ordinal)
					|| !string.Equals(_pspCpuCore, resultPspCpu, StringComparison.Ordinal)
					|| _pspAutoFrameSkip != resultPspAutoSkip
					|| _pspFastMemory != resultPspFastMem
					|| _pspFrameDup != resultPspDup;
				_pspResolution = resultPspRes;
				_pspCpuCore = resultPspCpu;
				_pspAutoFrameSkip = resultPspAutoSkip;
				_pspFastMemory = resultPspFastMem;
				_pspFrameDup = resultPspDup;
				if (_core != null)
				{
					if (_platform == RetroPlatform.ThreeDS)
					{
						_core.SetCoreOption("citra_enable_motion", _motion3d ? "enabled" : "disabled");
					}
					if (Platforms.SupportsMicrophone(_platform))
					{
						_core.MicrophoneSource = ParseMicSource(_micSource);
					}
					_core.CameraImagePath = _camImage;
				}
				if (_platform == RetroPlatform.ThreeDS)
				{
					/* 3DS 双窗口偏好只由 _threeDsDualPreference 更新。 */
				}
				if (_bottomForm != null && !_bottomForm.IsDisposed)
				{
					_bottomForm.Portrait = _ndsPortrait;
					_bottomForm.PortraitClockwise = _ndsPortraitCw;
					_bottomForm.Chromeless = _ndsBottomChromeless;
					_bottomForm.FullscreenMode = _ndsBottomFullscreen;
					if (!_ndsBottomFullscreen && _bottomAutoAligned && !ndsRenderChanged)
					{
						AlignAndFitBottom();
					}
				}
				UpdateBottomWindow();
				UpdateBottomWindow();
				if (_core != null && _platform == RetroPlatform.NDS)
				{
					/* 画面排列/间距/触摸方式立即按固定核心 melonDS DS 的新键下发，不再要求重载 ROM。 */
					ApplyNdsCoreOptions(_core.NetpacketSupported && _ndsLinkRole > 0);
				}
				if (ndsRenderChanged)
				{
					if (_platform == RetroPlatform.NDS && HasGame)
					{
						ReflowNdsWindowAfterLayout(oldNdsDual, oldNdsSplit, oldNdsPortrait, oldNdsGap);
						if (_ndsDualScreen)
						{
							if (_ndsPortrait)
							{
								ArrangeNdsPortraitDual();
							}
							else
							{
								if (_bottomForm != null && !_bottomForm.IsDisposed) _bottomForm.TopInset = 0;
								AlignAndFitBottom();
								_bottomAutoAligned = true;
							}
						}
					}
					else if (_platform == RetroPlatform.ThreeDS && HasGame)
					{
						ReflowThreeDsWindowAfterLayout(oldNdsDual, oldThreeDsPortrait);
						if (_ndsDualScreen)
						{
							if (_threeDsPortrait) ArrangeThreeDsPortraitDual();
							else
							{
								if (_bottomForm != null && !_bottomForm.IsDisposed) _bottomForm.TopInset = 0;
								AlignAndFitBottom();
								_bottomAutoAligned = true;
							}
						}
					}
					else if (!_windowFree && HasGame)
					{
						ApplyDefaultWindowSize();
					}
					if (_platform == RetroPlatform.WiiU && _ndsDualScreen && HasGame)
					{
						// 主窗口按电视 16:9 重排后，再把 PAD 窗口贴到右侧。
						ArrangeWiiUDual();
					}
					Invalidate();
				}
				if (!flag7 && !_windowFree && HasGame && !ndsRenderChanged)
				{
					ApplyDefaultWindowSize();
				}
				Invalidate();
				_windowFree = systemSettingsForm.ResultWindowFree;
				string resultBackgroundImage = systemSettingsForm.ResultBackgroundImage;
				if (!string.Equals(resultBackgroundImage, _backgroundImage, StringComparison.OrdinalIgnoreCase))
				{
					_backgroundImage = resultBackgroundImage;
					ReleaseBackground();
					if (!HasGame) ApplyBackgroundWindowSize();
				}
				bool resultFullscreen = systemSettingsForm.ResultFullscreen;
				if (resultFullscreen != _fullscreen)
				{
					ToggleFullscreen();
				}
				SaveSettings(SettingsPath);
				UpdateNdsPortraitMenu();
				ApplyAudioSettings(reopenDevice);
				UpdateAudioMute();
				_autoPaused = false;
				UpdateScaleMenu();
				if (_scaleMode == ScaleMode.Integer && HasGame)
				{
					/* 缩放类型是即时生效的：整数倍顺便把窗口吸附到帧尺寸整数倍。 */
					SnapWindowToInteger();
				}
				UpdateTitle();
				Invalidate();
			}
		}
		finally
		{
			_paused = paused;
			UpdateTitle();
			Invalidate();
		}
		if ((flag || flag2 || flag3 || pspChanged) && HasGame)
		{
			flag4 = MessageBox.Show(this, "GB 机型 / 调色板 / 开机画面 / NDS 控制台模式、开机直启、Slot-2 / PSP 分辨率与 CPU 核心只在载入 ROM 时读取。\r\n\r\n现在重新载入当前 ROM 让设置生效吗？\r\n（没有存盘的进度会丢失）", "设置需要重新载入", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
		}
		if (flag4 && _romPath != null)
		{
			LoadRom(_romPath);
		}
		else if (ndsRenderChanged && !flag && !flag2 && !flag3 && !pspChanged)
		{
			ShowTitleInfo("NDS 画面设置已立即应用");
		}
		else if (flag || flag2 || flag3 || pspChanged)
		{
			ShowTitleInfo("设置已保存，重新打开 ROM 后生效");
		}
		if (wiiuNeedsReload)
		{
			ShowTitleInfo("WiiU 屏幕布局需要重载 ROM（当前核心不支持运行时切换）");
		}
	}

	private KeyBindingConfig LoadSystemKeys()
	{
		string path = Path.Combine(_configDir, "keys-system.txt");
		if (File.Exists(path)) return KeyBindingConfig.Load(path);
		string legacy = Path.Combine(_configDir, "keys.txt");
		KeyBindingConfig cfg = File.Exists(legacy) ? KeyBindingConfig.Load(legacy) : KeyBindingConfig.CreateDefault();
		try { cfg.Save(path); } catch { }
		return cfg;
	}

	private GamepadMapping GetPadMap(string tabId)
	{
		GamepadMapping map;
		if (_padMaps.TryGetValue(tabId, out map)) return map;
		string path = Path.Combine(_configDir, "gamepad-" + tabId + ".txt");
		if (File.Exists(path))
		{
			map = GamepadMapping.Load(path);
		}
		else
		{
			string legacy = Path.Combine(_configDir, "gamepad.txt");
			bool newPlatform = string.Equals(tabId, PlatformRegistry.FcId, StringComparison.Ordinal) ||
				string.Equals(tabId, PlatformRegistry.SsId, StringComparison.Ordinal) ||
				string.Equals(tabId, PlatformRegistry.SfcId, StringComparison.Ordinal) ||
				string.Equals(tabId, PlatformRegistry.MdId, StringComparison.Ordinal) ||
				string.Equals(tabId, PlatformRegistry.PceId, StringComparison.Ordinal) ||
				string.Equals(tabId, PlatformRegistry.N64Id, StringComparison.Ordinal) ||
				string.Equals(tabId, PlatformRegistry.GcId, StringComparison.Ordinal) ||
				string.Equals(tabId, "ps", StringComparison.Ordinal);
			map = (!newPlatform && File.Exists(legacy))
				? GamepadMapping.Load(legacy)
				: GamepadMapping.CreateDefaultFor(tabId);
			try { map.Save(path); } catch { }
		}
				/* 旧配置若仍是 Xbox 同名默认，按机种物理布局迁移（PS/任天堂系）。 */
		if (File.Exists(path) && map.IsPlainDefault())
		{
			GamepadMapping recommended = GamepadMapping.CreateDefaultFor(tabId);
			if (!recommended.IsPlainDefault())
			{
				map = recommended;
				try { map.Save(path); } catch { }
			}
		}_padMaps[tabId] = map;
		return map;
	}

	private KeyBindingConfig GetGameKeys(string tabId)
	{
		KeyBindingConfig cfg;
		if (_platformKeys.TryGetValue(tabId, out cfg)) return cfg;
		string path = Path.Combine(_configDir, "keys-" + tabId + ".txt");
		if (File.Exists(path))
		{
			cfg = KeyBindingConfig.Load(path);
		}
		else
		{
			string legacy = Path.Combine(_configDir, "keys.txt");
			/* keys.txt 是 GBA 时代的老全局配置（a=K/b=J/start=G）。只有 GB/GBC 继续沿用；
			   其它机种（包括后来接入的 GG/SMS/NGPC/PS2/Xbox/DC/MSX/X68000/PS3/X360/WiiU/PSV 等）
			   必须用各自机种的默认键，否则 SMS 会拿到 GBA 的 start=G，按 Enter 没反应。 */
			bool legacyCompatible = string.Equals(tabId, PlatformRegistry.GbcId, StringComparison.Ordinal) ||
				string.Equals(tabId, PlatformRegistry.GbaId, StringComparison.Ordinal);
			cfg = (legacyCompatible && File.Exists(legacy))
				? KeyBindingConfig.Load(legacy)
				: KeyBindingConfig.CreateDefaultFor(tabId);
			try { cfg.Save(path); } catch { }
		}
		if (string.Equals(tabId, PlatformRegistry.ThreeDsId, StringComparison.Ordinal) &&
			cfg.Get(Actions.StickUp) == Keys.None && cfg.Get(Actions.StickDown) == Keys.None &&
			cfg.Get(Actions.StickLeft) == Keys.None && cfg.Get(Actions.StickRight) == Keys.None)
		{
			/* 老配置没有键盘摇杆项：补上默认 T/F/G/H。 */
			cfg.Set(Actions.StickUp, Keys.T);
			cfg.Set(Actions.StickDown, Keys.G);
			cfg.Set(Actions.StickLeft, Keys.F);
			cfg.Set(Actions.StickRight, Keys.H);
			try { cfg.Save(path); } catch { }
		}
		if (string.Equals(tabId, PlatformRegistry.ThreeDsId, StringComparison.Ordinal) &&
			cfg.Get(Actions.MotionPitchUp) == Keys.None && cfg.Get(Actions.MotionRollRight) == Keys.None)
		{
			/* 老配置没有动作感应键：补上默认 PageUp/Down、Home/End、Insert/Delete。 */
			cfg.Set(Actions.MotionPitchUp, Keys.PageUp);
			cfg.Set(Actions.MotionPitchDown, Keys.PageDown);
			cfg.Set(Actions.MotionYawLeft, Keys.Home);
			cfg.Set(Actions.MotionYawRight, Keys.End);
			cfg.Set(Actions.MotionRollLeft, Keys.Insert);
			cfg.Set(Actions.MotionRollRight, Keys.Delete);
			cfg.Set(Actions.MotionLock, Keys.F8);
			try { cfg.Save(path); } catch { }
		}
		_platformKeys[tabId] = cfg;
		return cfg;
	}

	/// <summary>3P/4P 手柄映射（目前只有 NGC 用；文件 gamepad-&lt;机种&gt;-3p.txt/4p.txt）。</summary>
	private GamepadMapping GetPadMapN(string tabId, int player)
	{
		if (player <= 1) return GetPadMap(tabId);
		if (player == 2) return GetPadMap2(tabId);
		string path = Path.Combine(_configDir, "gamepad-" + tabId + "-" + player + "p.txt");
		GamepadMapping map = File.Exists(path) ? GamepadMapping.Load(path) : GamepadMapping.CreateDefaultFor(tabId);
		if (!File.Exists(path)) { try { map.Save(path); } catch { } }
		return map;
	}

	private GamepadMapping GetPadMap2(string tabId)
	{		GamepadMapping map;
		if (_padMaps2.TryGetValue(tabId, out map)) return map;
		string path = Path.Combine(_configDir, "gamepad-" + tabId + "-2p.txt");
		map = File.Exists(path) ? GamepadMapping.Load(path) : GamepadMapping.CreateDefaultFor(tabId);
		if (!File.Exists(path))
		{
			try { map.Save(path); } catch { }
		}
				if (File.Exists(path) && map.IsPlainDefault())
		{
			GamepadMapping recommended = GamepadMapping.CreateDefaultFor(tabId);
			if (!recommended.IsPlainDefault())
			{
				map = recommended;
				try { map.Save(path); } catch { }
			}
		}_padMaps2[tabId] = map;
		return map;
	}

	private KeyBindingConfig GetGameKeys2(string tabId)
	{
		KeyBindingConfig cfg;
		if (_platformKeys2.TryGetValue(tabId, out cfg)) return cfg;
		string path = Path.Combine(_configDir, "keys-" + tabId + "-2p.txt");
		cfg = File.Exists(path) ? KeyBindingConfig.Load(path) : KeyBindingConfig.CreateDefaultFor(tabId, 2);
		bool valid = cfg.Get(Actions.Up) != Keys.None || cfg.Get(Actions.A) != Keys.None ||
			cfg.Get(Actions.C) != Keys.None;
		if (!valid)
		{
			cfg = KeyBindingConfig.CreateDefaultFor(tabId, 2);
		}
		if (!File.Exists(path))
		{
			try { cfg.Save(path); } catch { }
		}
		_platformKeys2[tabId] = cfg;
		return cfg;
	}

	private void RefreshGameKeys()
	{
		string tabId = PlatformRegistry.TabIdFor(_platform);
		_keys = GetGameKeys(tabId);
		/* 手柄映射也必须跟着机种走：构造时默认是 GBA，载入 PSP 后若不刷新，
		   玩家在 PSP 页设的“○=B / ×=A”等映射不会生效（表现为手柄按键无效或错位）。 */
		_padMap = GetPadMap(tabId);
		if (Actions.SupportsTwoPlayers(tabId))
		{
			_keys2 = GetGameKeys2(tabId);
			_padMap2 = GetPadMap2(tabId);
		}
		else
		{
			_keys2 = null;
			_padMap2 = null;
		}
	}

	private void OpenKeySettings()
	{
		bool paused = _paused;
		_paused = true;
		try
		{
			using KeySettingsForm keySettingsForm = new KeySettingsForm(_systemKeys, _platformKeys, _padMaps, _platformKeys2, _padMaps2,
				_pad1Index, _pad2Index, HasGame ? PlatformRegistry.TabIdFor(_platform) : PlatformRegistry.GeneralId);
			if (keySettingsForm.ShowDialog(this) == DialogResult.OK)
			{
				_systemKeys = keySettingsForm.ResultSystem;
				_systemKeys.Save(Path.Combine(_configDir, "keys-system.txt"));
				foreach (KeyValuePair<string, KeyBindingConfig> kv in keySettingsForm.ResultPlatformKeys)
				{
					_platformKeys[kv.Key] = kv.Value;
					kv.Value.Save(Path.Combine(_configDir, "keys-" + kv.Key + ".txt"));
				}
				foreach (KeyValuePair<string, GamepadMapping> kv in keySettingsForm.ResultPlatformPads)
				{
					_padMaps[kv.Key] = kv.Value;
					kv.Value.Save(Path.Combine(_configDir, "gamepad-" + kv.Key + ".txt"));
				}
				foreach (KeyValuePair<string, KeyBindingConfig> kv in keySettingsForm.ResultPlatformKeys2)
				{
					_platformKeys2[kv.Key] = kv.Value;
					kv.Value.Save(Path.Combine(_configDir, "keys-" + kv.Key + "-2p.txt"));
				}
				foreach (KeyValuePair<string, GamepadMapping> kv in keySettingsForm.ResultPlatformPads2)
				{
					_padMaps2[kv.Key] = kv.Value;
					kv.Value.Save(Path.Combine(_configDir, "gamepad-" + kv.Key + "-2p.txt"));
				}
				_padMap = GetPadMap(PlatformRegistry.TabIdFor(_platform));
				RefreshGameKeys();
				UpdateMenuText();
			}
		}
		finally
		{
			_paused = paused;
			UpdateTitle();
			Invalidate();
		}
	}

	private void OpenLinkSettings()
	{
		bool paused = _paused;
		_paused = true;
		bool flag = false;
		try
		{
			using LinkForm linkForm = new LinkForm(_linkMode, _linkAddress, _linkPort);
			if (linkForm.ShowDialog(this) != DialogResult.OK)
			{
				return;
			}
			bool flag2 = linkForm.ResultMode != _linkMode || linkForm.ResultPort != _linkPort || !string.Equals(linkForm.ResultAddress, _linkAddress, StringComparison.OrdinalIgnoreCase);
			_linkMode = linkForm.ResultMode;
			_linkAddress = linkForm.ResultAddress;
			_linkPort = linkForm.ResultPort;
			if (LocalLinkActive())
			{
				DisableRewindForLink();
			}
			SaveSettings(SettingsPath);
			if (flag2 && HasGame)
			{
				flag = MessageBox.Show(this, "联机设置已保存，但核心只在载入 ROM 时读取它。\r\n\r\n现在重新载入当前 ROM 让设置生效吗？\r\n（没有存盘的进度会丢失）", "联机设置", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
			}
		}
		finally
		{
			_paused = paused;
			UpdateTitle();
			Invalidate();
		}
		if (flag && _romPath != null)
		{
			LoadRom(_romPath);
		}
		else if (_linkMode != LinkMode.Off)
		{
			ShowTitleInfo("联机设置已保存，重新载入 ROM 后生效");
		}
	}

	private void ApplyAudioSettings(bool reopenDevice)
	{
		if (_core == null)
		{
			return;
		}
		_core.AudioDeviceName = _audioDevice;
		if (reopenDevice && _core.HasGame)
		{
			bool flag;
			lock (_emuLock)
			{
				flag = _core.ReopenAudio();
			}
			if (!flag)
			{
				ShowTitleInfo("音频设备打不开，已临时关闭声音");
			}
		}
		ApplyVolume();
	}

	private void ApplyVolume()
	{
		if (_core != null)
		{
			float num = (float)_volume / 100f;
			if (_inactiveMode == InactiveMode.Volume20 && _inactiveVolumeDropped)
			{
				num *= 0.2f;
			}
			_core.AudioVolume = num;
		}
	}

	private void AdjustVolume(int delta)
	{
		int num = _volume + delta;
		if (num < 0)
		{
			num = 0;
		}
		if (num > 100)
		{
			num = 100;
		}
		if (num != _volume)
		{
			_volume = num;
			ApplyVolume();
			SaveSettings(SettingsPath);
		}
		if (HasGame)
		{
			ShowTitleInfo("音量 " + _volume + "%");
		}
	}

	private void ResetPlaybackState()
	{
		_speed = 1f;
		_frameMode = false;
		_rewindHeld = false;
		_rewinding = false;
		_pausedBeforeRewind = false;
		_pacingReset = true;
		_lastRewindTick = 0L;
		_fastForward = false;
		_frameCombo.Clear();
		_lastFrameInput = 0;
		ReleaseAllButtons();
		ResetRewindHistory(resetFrame: true);
		UpdateAudioMute();
		UpdateSpeedMenu();
	}

	private string SpeedLabel()
	{
		if (_frameMode)
		{
			return "逐帧";
		}
		return (int)Math.Round(_speed * 100f) + "%";
	}

	private void SetSpeed(float speed)
	{
		if (!HasGame)
		{
			return;
		}
		_frameCombo.Clear();
		if (speed <= 0.001f)
		{
			_lastFrameInput = 0;
			_frameMode = true;
			_paused = true;
			ShowTitleInfo("逐帧模式：" + KeyBindingConfig.KeyName(_systemKeys.Get("framestep")) + " 前进一帧");
		}
		else
		{
			_frameMode = false;
			_speed = speed;
			_paused = false;
		}
		_pacingReset = true;
		UpdateAudioMute();
		UpdateSpeedMenu();
		UpdateTitle();
		Invalidate();
		try
		{
			BeginInvoke((MethodInvoker)delegate
			{
				if (!base.IsDisposed)
				{
					Activate();
					Focus();
				}
			});
		}
		catch
		{
		}
	}

	private void NextFdsDisk()
	{
		if (_core == null || !_core.HasGame || _core.DiskCount <= 0)
		{
			ShowTitleInfo("当前内容没有换盘接口（FDS / GC-Wii 多盘 .m3u 才支持）");
			return;
		}
		int count = _core.DiskCount;
		int next = (_core.DiskIndex + 1) % count;
		if (_core.SetDiskIndex(next))
		{
			ShowTitleInfo("换到第 " + (next + 1) + "/" + count + " 张盘");
		}
	}

	private void TogglePause()
	{
		_frameCombo.Clear();
		if (_frameMode)
		{
			_frameMode = false;
			_speed = 1f;
			_paused = false;
		}
		else
		{
			_paused = !_paused;
		}
		_pacingReset = true;
		UpdateAudioMute();
		UpdateSpeedMenu();
		UpdateTitle();
		Invalidate();
		try
		{
			BeginInvoke((MethodInvoker)delegate
			{
				if (!base.IsDisposed)
				{
					Activate();
					Focus();
				}
			});
		}
		catch
		{
		}
	}

	private void UpdateSpeedMenu()
	{
		if (_miSpeedItems != null)
		{
			for (int i = 0; i < _miSpeedItems.Count; i++)
			{
				float num = (float)_miSpeedItems[i].Tag;
				bool flag = ((num <= 0.001f) ? _frameMode : (!_frameMode && Math.Abs(_speed - num) < 0.001f));
				_miSpeedItems[i].Checked = flag;
			}
		}
	}

	private void UpdateAudioMute()
	{
		if (_core != null)
		{
			bool muteAudio = _fastForward || _frameMode || _rewinding || _rewindPause || (_speedMuteAudio && Math.Abs(_speed - 1f) > 0.001f);
			_core.MuteAudio = muteAudio;
			_core.AudioSpeed = (_speedMuteAudio ? 1f : _speed);
		}
	}

	private ushort BuildInputMask()
	{
		ushort num = 0;
		for (int i = 0; i < _liveButtons.Length; i++)
		{
			/* 关键：每帧 Run 前会用这个 mask 覆盖核心按键位；只算键盘的话，
			   手柄在 PollGamepad 里设好的 _padButtons 会被这里清掉——
			   表现就是“手柄全按键无效，但摇杆（走 SetAnalog）有时有效”。 */
			if (_liveButtons[i] || _padButtons[i])
			{
				num |= (ushort)(1 << i);
			}
		}
		return num;
	}

	private void ApplyMask(ushort mask)
	{
		for (int i = 0; i < 16; i++)
		{
			_core.SetButton(i, (mask & (1 << i)) != 0);
		}
	}

	private void ApplyLiveButtons()
	{
		ApplyMask(BuildInputMask());
	}

	private bool HandleStickKey(Keys key, bool down, int port)
	{
		/* 只有原生摇杆机种才吃键盘摇杆；1P/2P 各自一套键。 */
		if (!Gamepad.HasNativeAnalog(_platform)) return false;
		KeyBindingConfig cfg = port == 1 ? _keys2 : _keys;
		if (cfg == null) return false;
		/* 同一个键既绑了游戏键（例如 Start=G）又绑了摇杆方向（StickDown=G）时，
		   优先当游戏键——否则摇杆会先把按键吃掉，菜单里“Start 没反应”。 */
		string tabForKeys = PlatformRegistry.TabIdFor(_platform);
		foreach (string gameAction in Actions.GameActionsFor(tabForKeys, port == 1 ? 2 : 1))
		{
			if (cfg.Get(gameAction) == key && key != Keys.None) return false;
		}
		if (port == 0)
		{
			if (key == cfg.Get(Actions.MotionLock))
			{
				if (down && !_motLockHeld)
				{
					_motLockHeld = true;
					_motionLocked = !_motionLocked;
					if (!_motionLocked)
					{
						_motPitchUp = _motPitchDown = _motYawLeft = _motYawRight = _motRollLeft = _motRollRight = false;
					}
				}
				else if (!down)
				{
					_motLockHeld = false;
				}
				return true;
			}
			bool motionAxis = key == cfg.Get(Actions.MotionPitchUp) || key == cfg.Get(Actions.MotionPitchDown) ||
				key == cfg.Get(Actions.MotionYawLeft) || key == cfg.Get(Actions.MotionYawRight) ||
				key == cfg.Get(Actions.MotionRollLeft) || key == cfg.Get(Actions.MotionRollRight);
			if (motionAxis && _motionLocked) return true;
		}

		bool changed = false;
		if (key == cfg.Get(Actions.StickUp)) { SetKbStick(port, 0, down); changed = true; }
		else if (key == cfg.Get(Actions.StickDown)) { SetKbStick(port, 1, down); changed = true; }
		else if (key == cfg.Get(Actions.StickLeft)) { SetKbStick(port, 2, down); changed = true; }
		else if (key == cfg.Get(Actions.StickRight)) { SetKbStick(port, 3, down); changed = true; }
		else if (key == cfg.Get(Actions.Stick2Up)) { SetKbStick(port, 4, down); changed = true; }
		else if (key == cfg.Get(Actions.Stick2Down)) { SetKbStick(port, 5, down); changed = true; }
		else if (key == cfg.Get(Actions.Stick2Left)) { SetKbStick(port, 6, down); changed = true; }
		else if (key == cfg.Get(Actions.Stick2Right)) { SetKbStick(port, 7, down); changed = true; }
		if (port == 0)
		{
			if (key == cfg.Get(Actions.MotionPitchUp)) { _motPitchUp = down; changed = true; }
			else if (key == cfg.Get(Actions.MotionPitchDown)) { _motPitchDown = down; changed = true; }
			else if (key == cfg.Get(Actions.MotionYawLeft)) { _motYawLeft = down; changed = true; }
			else if (key == cfg.Get(Actions.MotionYawRight)) { _motYawRight = down; changed = true; }
			else if (key == cfg.Get(Actions.MotionRollLeft)) { _motRollLeft = down; changed = true; }
			else if (key == cfg.Get(Actions.MotionRollRight)) { _motRollRight = down; changed = true; }
		}
		if (changed) ApplyKeyboardStick(port);
		return changed;
	}

	private void SetKbStick(int port, int which, bool down)
	{
		if (port == 1)
		{
			switch (which)
			{
				case 0: _kbP2StickUp = down; break;
				case 1: _kbP2StickDown = down; break;
				case 2: _kbP2StickLeft = down; break;
				case 3: _kbP2StickRight = down; break;
				case 4: _kbP2Stick2Up = down; break;
				case 5: _kbP2Stick2Down = down; break;
				case 6: _kbP2Stick2Left = down; break;
				case 7: _kbP2Stick2Right = down; break;
			}
			return;
		}
		switch (which)
		{
			case 0: _kbStickUp = down; break;
			case 1: _kbStickDown = down; break;
			case 2: _kbStickLeft = down; break;
			case 3: _kbStickRight = down; break;
			case 4: _kbStick2Up = down; break;
			case 5: _kbStick2Down = down; break;
			case 6: _kbStick2Left = down; break;
			case 7: _kbStick2Right = down; break;
		}
	}

	private void ApplyKeyboardStick()
	{
		ApplyKeyboardStick(0);
	}

	private void ApplyKeyboardStick(int port)
	{
		if (port == 1)
		{
			int x2, y2, rx2, ry2;
			Actions.StickVector(_kbP2StickUp, _kbP2StickDown, _kbP2StickLeft, _kbP2StickRight, out x2, out y2);
			Actions.StickVector(_kbP2Stick2Up, _kbP2Stick2Down, _kbP2Stick2Left, _kbP2Stick2Right, out rx2, out ry2);
			_kbP2AnalogX = x2;
			_kbP2AnalogY = y2;
			_kbP2AnalogRX = rx2;
			_kbP2AnalogRY = ry2;
			if (Gamepad.HasNativeAnalog(_platform) && _core != null && _core.HasGame)
				_core.SetAnalog(1, x2, y2, rx2, ry2);
			return;
		}
		int x, y, rx, ry;
		Actions.StickVector(_kbStickUp, _kbStickDown, _kbStickLeft, _kbStickRight, out x, out y);
		Actions.StickVector(_kbStick2Up, _kbStick2Down, _kbStick2Left, _kbStick2Right, out rx, out ry);
		_kbAnalogX = x;
		_kbAnalogY = y;
		_kbAnalogRX = rx;
		_kbAnalogRY = ry;
		if (Gamepad.HasNativeAnalog(_platform) && _core != null && _core.HasGame)
			_core.SetAnalog(0, x, y, rx, ry);
	}

	internal static float MoveToward(float current, float target, float maxDelta)
	{
		if (current < target) return Math.Min(target, current + maxDelta);
		if (current > target) return Math.Max(target, current - maxDelta);
		return target;
	}

	/// <summary>6 轴平滑：按键不会瞬间到位，而是按速率靠向目标；松开后较快回正。</summary>
	private void MotionTick(float dt)
	{
		if (_platform != RetroPlatform.ThreeDS || _core == null || !_core.HasGame) return;
		if (!_motion3d || _fullscreen || _motionLocked) return;

		float targetPitch = (_motPitchDown ? 1f : 0f) - (_motPitchUp ? 1f : 0f);
		float targetYaw = (_motYawRight ? 1f : 0f) - (_motYawLeft ? 1f : 0f);
		float targetRoll = (_motRollRight ? 1f : 0f) - (_motRollLeft ? 1f : 0f);
		bool returning = Math.Abs(targetPitch) < 0.001f && Math.Abs(targetYaw) < 0.001f && Math.Abs(targetRoll) < 0.001f;
		float rate = returning ? _motionReturn : _motionSpeed;   // 回正通常更快
		float step = rate * Math.Max(0.001f, dt);

		_motPitchCur = MoveToward(_motPitchCur, targetPitch, step);
		_motYawCur = MoveToward(_motYawCur, targetYaw, step);
		_motRollCur = MoveToward(_motRollCur, targetRoll, step);

		_core.SetMotion(_motRollCur * 0.6f, -1f + _motPitchCur * 0.3f, _motPitchCur * 0.2f,
			-_motPitchCur * 0.8f, _motRollCur * 0.8f, _motYawCur * 0.8f);
	}

private void PressButton(int id, bool down)
	{
		PressButton(0, id, down);
	}

	private bool[] LiveFor(int port)
	{
		switch (port)
		{
			case 1: return _liveButtons2;
			case 2: return _liveButtons3;
			case 3: return _liveButtons4;
			default: return _liveButtons;
		}
	}

	private bool[] PadForPort(int port)
	{
		switch (port)
		{
			case 1: return _padButtons2;
			case 2: return _padButtons3;
			case 3: return _padButtons4;
			default: return _padButtons;
		}
	}

	private void PressButton(int port, int id, bool down)
	{
		id = ResolveButtonId(port, id);
		if (id < 0) return;
		bool[] live = LiveFor(port);
		if (id < 0 || id >= live.Length)
		{
			return;
		}
		bool flag = live[id];
		live[id] = down;
		ApplyButton(port, id);
		if (port == 0 && down && _frameMode && !flag)
		{
			int num = _frameCombo.IndexOf(id);
			if (num >= 0)
			{
				_frameCombo.Clear();
				_frameCombo.Add(id);
			}
			else
			{
				_frameCombo.Add(id);
			}
			Invalidate();
		}
	}

	private void ApplyButton(int id)
	{
		ApplyButton(0, id);
	}

	private void ApplyButton(int port, int id)
	{
		bool[] live = LiveFor(port);
		bool[] pad = PadForPort(port);
		if (_core == null || id < 0 || id >= live.Length) return;
		_core.SetButton(port, id, live[id] || pad[id]);
	}

	private void SetPadButton(int id, bool down)
	{
		SetPadButton(0, id, down);
	}

	private void SetPadButton(int port, int id, bool down)
	{
		id = ResolveButtonId(port, id);
		if (id < 0) return;
		bool[] pad = PadForPort(port);
		if (id < 0 || id >= pad.Length) return;
		if (pad[id] == down) return;
		pad[id] = down;
		ApplyButton(port, id);
	}

	/// <summary>物理键盘按下/松开某个核心 RETRO_DEVICE_KEYBOARD 键（N-Gage 数字键）。</summary>
	private void SetLiveCoreKey(int retroKey, bool down)
	{
		if (retroKey < 0 || retroKey >= _liveCoreKeys.Length) return;
		_liveCoreKeys[retroKey] = down;
		ApplyCoreKey(retroKey);
	}

	/// <summary>手柄映射按下/松开某个核心 RETRO_DEVICE_KEYBOARD 键。</summary>
	private void SetPadCoreKey(int retroKey, bool down)
	{
		if (retroKey < 0 || retroKey >= _padCoreKeys.Length) return;
		_padCoreKeys[retroKey] = down;
		ApplyCoreKey(retroKey);
	}

	private void ApplyCoreKey(int retroKey)
	{
		if (_core == null) return;
		_core.SetKeyState(retroKey, _liveCoreKeys[retroKey] || _padCoreKeys[retroKey]);
	}

	private void ClearCoreKeys()
	{
		Array.Clear(_liveCoreKeys, 0, _liveCoreKeys.Length);
		Array.Clear(_padCoreKeys, 0, _padCoreKeys.Length);
		if (_core != null) _core.ClearKeyStates();
	}

	/// <summary>
	/// 街机 1~8 号键：键盘/手柄层只产生“面板槽位 16..23”，这里再翻成这个游戏真正的
	/// RetroPad 按钮位（3 键=1/2/3，6 键=1/2/3/5/6/7）。其它机种原样返回。
	/// </summary>
	private int ResolveButtonId(int port, int id)
	{
		if (id < ArcadeInputMap.ArcadeFirstActionId ||
			id >= ArcadeInputMap.ArcadeFirstActionId + ArcadeInputMap.PanelCount)
		{
			return id;
		}
		if (_platform != RetroPlatform.Arcade) return -1;
		int slot = id - ArcadeInputMap.ArcadeFirstActionId;
		int[] panel = ArcadePanel(port);
		return panel == null ? -1 : panel[slot];
	}

	private int[] ArcadePanel(int port)
	{
		if (port < 0 || port >= _arcadePanelIds.Length) return null;
		if (_arcadePanelIds[port] == null)
		{
			int[] panel = new int[ArcadeInputMap.PanelCount];
			for (int i = 0; i < panel.Length; i++) panel[i] = -1;
			_arcadePanelIds[port] = panel;
		}
		return _arcadePanelIds[port];
	}

	/// <summary>载入成功后，按核心报告的按键表建立 1~8 号键映射（每个玩家一套）。</summary>
	private void BuildArcadePanelMap()
	{
		for (int p = 0; p < _arcadePanelIds.Length; p++)
		{
			int[] panel = ArcadePanel(p);
			for (int i = 0; i < panel.Length; i++) panel[i] = -1;
		}
		if (_platform != RetroPlatform.Arcade || _core == null) return;

		StringBuilder log = new StringBuilder();
		log.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
		log.Append(" rom=").Append(_gameName ?? "?");
		string[] coreLog = LibretroCore.RecentLog;
		for (int port = 0; port < 2; port++)
		{
			int[] panel;
			string names;
			if (_core.InputDescriptors.Count > 0)
			{
				/* 有的核心会发 SET_INPUT_DESCRIPTORS（FBNeo 这一版不发，只有 SET_CONTROLLER_INFO）。 */
				List<InputDescriptor> buttons = ArcadeInputMap.CollectButtons(_core.InputDescriptors, port);
				panel = buttons.Count == 0 ? ArcadeInputMap.DefaultPanel() : ArcadeInputMap.BuildPanel(buttons);
				names = ArcadeInputMap.Describe(buttons);
				if (buttons.Count == 0) names = "(只有控制器信息，无按键描述)";
			}
			else
			{
				/* FBNeo 在载入时把每个输入打一行 `nSwitchCode 0x.. : P1 <名字>`，从这里取。 */
				List<ArcadeInputMap.CoreButton> buttons;
				panel = ArcadeInputMap.BuildPanelFromLog(coreLog, port + 1, out buttons);
				names = ArcadeInputMap.DescribeButtons(buttons);
				if (buttons.Count == 0)
				{
					if (ArcadeInputMap.PortMentioned(coreLog, port + 1))
					{
						/* 这个玩家确实只有投币/开始、没有动作键（如 Targ 的 2P）：全不映射。 */
						names = "(这个玩家没有动作键)";
					}
					else
					{
						/* 取不到（日志被冲掉/核心没打）：退回通用顺序，至少 8 个槽位都能按。 */
						panel = ArcadeInputMap.DefaultPanel();
						names = "(日志里没找到按键表)";
					}
				}
			}
			int[] dest = ArcadePanel(port);
			for (int i = 0; i < dest.Length; i++) dest[i] = panel[i];
			log.Append("  P").Append(port + 1)
				.Append(" [").Append(names).Append("]")
				.Append(" panel=").Append(ArcadeInputMap.DescribePanel(panel));
		}
		/* FBNeo 在“认得出 romset 但缺文件”时 retro_load_game 仍返回 true，只在画面里画红屏；
		   日志里会有一行 “ROM at index %d with name %s and CRC 0x%08x is required”。
		   把它写进 arcade-input.log 并在标题栏标出来。 */
		int missing = 0;
		for (int i = 0; i < coreLog.Length; i++)
		{
			string line = coreLog[i] ?? "";
			if (line.IndexOf("is required", StringComparison.OrdinalIgnoreCase) < 0 &&
				line.IndexOf("is missing", StringComparison.OrdinalIgnoreCase) < 0)
			{
				continue;
			}
			if (missing == 0) log.Append("  missing=");
			else log.Append(" | ");
			log.Append(line.Trim());
			missing++;
			if (missing >= 8) break;
		}
		try
		{
			string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
			Directory.CreateDirectory(dir);
			File.AppendAllText(Path.Combine(dir, "arcade-input.log"), log.ToString() + "\r\n", Encoding.UTF8);
		}
		catch { }
		/* 标题栏显示真实游戏名（FBNeo 的 romset 全名），比 filenames 友好。 */
		string desc = ArcadeInputMap.RomsetDescription(coreLog);
		if (!string.IsNullOrEmpty(desc) && string.IsNullOrEmpty(_titleInfo)) _titleInfo = "街机 · " + desc;
		if (missing > 0)
		{
			_titleInfo = (string.IsNullOrEmpty(_titleInfo) ? "街机" : _titleInfo) + "（缺 ROM 文件）";
		}
	}

	private void ReleasePadButtons()
	{
		ReleasePadButtons(0);
	}

	private void ReleasePadButtons(int port)
	{
		bool[] pad = PadForPort(port);
		for (int i = 0; i < pad.Length; i++)
		{
			if (!pad[i]) continue;
			pad[i] = false;
			ApplyButton(port, i);
		}
		if (port == 0 && _core != null && _core.HasGame) _core.SetAnalog(0, 0, 0, 0, 0);
		if (port == 1 && _core != null && _core.HasGame) _core.SetAnalog(1, 0, 0, 0, 0);
		if (port == 2 && _core != null && _core.HasGame) _core.SetAnalog(2, 0, 0, 0, 0);
		if (port == 3 && _core != null && _core.HasGame) _core.SetAnalog(3, 0, 0, 0, 0);
		/* 手柄断开/失焦时把“手柄层”的核心键盘键也松开（物理键盘层保留）。 */
		if (port == 0)
		{
			for (int i = 0; i < _padCoreKeys.Length; i++)
			{
				if (!_padCoreKeys[i]) continue;
				_padCoreKeys[i] = false;
				ApplyCoreKey(i);
			}
		}
	}

	private bool OurWindowActive()
	{
		if (ContainsFocus) return true;
		return _bottomForm != null && !_bottomForm.IsDisposed && _bottomForm.ContainsFocus;
	}

	/// <summary>
	/// 手柄是否仍然要求窗口在前台。
	/// 单机：手柄输入不占用系统输入，窗口失焦也继续响应（用户 2026-11-28 要求）。
	/// NDS 本机双实例联机：两个 RetroTool 同时跑，只让前台实例吃手柄，避免两边一起动。
	/// </summary>
	private bool PadRequiresFocus()
	{
		return _ndsLinkRole != 0;
	}

	/// <summary>轮询 XInput 手柄：按键映射到 libretro 键，摇杆按机种决定“原生模拟量”还是“十字键”。</summary>
	private bool _touchPadWasDown;

	/* WiiU PAD 触摸板（DualSense/DS4）：PSV 式交互——手指悬停显示圆环，按下才算接触。
	   坐标都是 PAD 屏幕 0..1。 */
	private bool _wiiuPadHover;
	private bool _wiiuPadContact;
	private float _wiiuPadX, _wiiuPadY;
	private bool _wiiuPadHeld;
	private bool _wiiuKeyboardOpen;
	private bool _wiiuKeyboardDismissed;
	private DateTime _wiiuKbdActiveSince;

	/// <summary>把 SDL 手柄的 6 轴喂给核心（WiiU 目前走 Cemu 的 sensor 接口）。</summary>
	/// <summary>
	/// 蓝牙 DualSense 必须"唤醒"一次扩展报告：读 feature 0x05 之后手柄才会在输入报告里带触摸板/六轴
	/// （否则 SDL 报 touchpads=0 accel=0 gyro=0，表现为"无线下触摸板和六轴失效"）。
	/// 每秒最多重试一次，覆盖"手柄刚连上/刚唤醒"的时机。
	/// </summary>
	private void WakeControllerExtended()
	{
		if (_padTimer == null && !HasGame) return;
		string log;
		bool ok = DualSenseHid.WakeExtendedMode(out log);
		WakeLog((ok ? "ok " : "retry ") + log);
		if (!ok) _controllerWoke = false;   // 失败就下次再试
		else
		{
			/* 蓝牙 DualSense 的麦克风一旦被打开，就会以 100 帧/秒把 Opus 音频帧
			   混进 0x31 输入报告（seq 低 4 位 = 2），SDL 会把它当成按键/摇杆 ——
			   表现为“没人碰手柄，游戏里却不停乱按”。每次确认连上就关一次麦。 */
			string mlog;
			if (Environment.GetEnvironmentVariable("RETROTOOL_DUALSENSE_MIC") == "0")
			{
				WakeLog("mic-skip disabled by RETROTOOL_DUALSENSE_MIC=0");
				return;
			}
			bool muted = DualSenseHid.MuteMicrophone(out mlog);
			WakeLog((muted ? "mic-muted " : "mic-skip ") + mlog);
		}
	}

	private void WakeLog(string text)
	{
		try
		{
			System.IO.File.AppendAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "controller-wake.log"),
				DateTime.Now.ToString("HH:mm:ss.fff") + " " + text + "\r\n");
		}
		catch { }
	}

	private bool _controllerWoke;
	/// <summary>如果输出设备是 DualSense，先切到内置扬声器并把端点音量拉满（Windows 默认走耳机、音量 0）。
	/// 蓝牙下这套 USB 专用 HID 报告不适用：跳过并记录（蓝牙音频端点是窄带耳机式，延迟明显更大）。</summary>
	private void PrepareControllerAudio()
	{
		if (string.IsNullOrEmpty(_audioDevice)) return;
		if (_audioDevice.IndexOf("DualSense", StringComparison.OrdinalIgnoreCase) < 0 &&
			_audioDevice.IndexOf("Wireless Controller", StringComparison.OrdinalIgnoreCase) < 0 &&
			_audioDevice.IndexOf("DUALSHOCK", StringComparison.OrdinalIgnoreCase) < 0)
		{
			return;
		}
		GamepadTransport.Info transport = GamepadTransport.Detect();
		_controllerTransport = transport.Kind;
		string log;
		bool ok;
		if (transport.Kind == GamepadTransport.Kind.Bluetooth)
		{
			/* 蓝牙 DualSense 的输出报告是 report id 0x31（78 字节、字段偏移不同），USB 那套发过去必失败。
			   这里明确跳过，并把"蓝牙音频延迟更大"写进日志，避免用户以为是模拟器卡。 */
			ok = false;
			log = "蓝牙连接：跳过 USB 专用音频控制报告（蓝牙音频端点延迟更大，建议改回系统输出以降低声画延迟）";
		}
		else
		{
			ok = DualSenseHid.SetInternalSpeaker(out log);
			if (transport.Kind == GamepadTransport.Kind.Usb) log = "[USB] " + log;
		}
		AudioEndpointVolume.SetVolumeByName(_audioDevice, 1.0f);
		try
		{
			System.IO.File.AppendAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "controller-audio.log"),
				DateTime.Now.ToString("HH:mm:ss.fff") + " 连接=" + GamepadTransport.Describe(transport.Kind)
				+ " vid=" + transport.VendorId.ToString("X4") + " pid=" + transport.ProductId.ToString("X4")
				+ " " + (ok ? "HID ok" : "HID skip/failed") + " " + log + "\r\n");
		}
		catch { }
	}

	/// <summary>最近一次检测到的手柄连接方式（有线/蓝牙），日志与界面提示用。</summary>
	private GamepadTransport.Kind _controllerTransport;
	private long _sensorRefreshAt;

	private void FeedMotion()
	{
		if (_core == null || !_core.HasGame) return;
		if (_platform != RetroPlatform.WiiU && _platform != RetroPlatform.Wii && _platform != RetroPlatform.GameCube) return;
		float ax, ay, az, gx, gy, gz;
		if (!Gamepad.GetMotion(_pad1Index, out ax, out ay, out az, out gx, out gy, out gz))
		{
			/* 没有 6 轴时给“平放”的重力，避免 GamePad 处在失重（0,0,0）姿态。 */
			if (_platform == RetroPlatform.WiiU) _core.SetMotion(0f, -1f, 0f, 0f, 0f, 0f);
			return;
		}
		/* libretro/Cemu 的 sensor 接口加速度单位是 G（静止时 Y≈-1），SDL 给的是 m/s²。
		   PSV 那条路径要保持 m/s²（Vita3K 自己除 9.80665），所以只对 WiiU 换算。 */
		if (_platform == RetroPlatform.WiiU)
		{
			ax /= 9.80665f;
			ay /= 9.80665f;
			az /= 9.80665f;
		}
		_core.SetMotion(ax, ay, az, gx, gy, gz);
	}

	/* ---------------- PSV：DualSense 全功能接入 ---------------- */

	private bool _psvTouchpadHeld;
	private bool _psvTouchpadSeen;
	private bool _psvLedSet;
	private bool _psvInputLog;
	private long _psvInputLogAt;
	/* 触摸板叠加显示（见 DrawPsvTouchOverlay） */
	private bool _psvPadHover;
	private float _psvPadX, _psvPadY;
	private bool _psvPadContact;
	private bool _psvRearMode;
	private string _scaleModeEnvValue;
	private bool _scaleModeEnvApplied;
	private ScaleMode _scaleModeBeforeEnv;
	/* 手柄轮询默认在 UI 线程（与键盘同一线程）。2026-12-01 实测：从渲染线程每帧调
	   SDL_GameControllerUpdate 会持续分配 USER 对象（约 250 个/秒），40~80 秒就把每进程
	   1 万个 USER 句柄耗光，随后 "创建窗口句柄时出错"，打开设置/菜单时崩溃。
	   放到 UI 线程后 60 秒稳定在 44 个。RETROTOOL_POLL_EMU=1 可退回渲染线程（复现用）。 */
	private readonly bool _pollOnEmuThread = Environment.GetEnvironmentVariable("RETROTOOL_POLL_EMU") == "1";
	/* USER 句柄接近上限时留一条记录（每进程上限 10000，出现过一次耗尽崩溃） */
	private bool _userHandleWarned;
	private int _userHandleCheckTick;
	/* 帧率 OSD（F3 切换；RETROTOOL_SHOW_FPS=1 可强制打开） */
	private bool _showFps = Environment.GetEnvironmentVariable("RETROTOOL_SHOW_FPS") == "1";
	private long _fpsWindowAt;
	private int _fpsWindowFrames;
	private double _fpsShown;
	private double _frameMsShown;
	private double _frameMsMax;
	private double _frameMsMaxShown;
	private int _fpsLongWindow;
	private int _fpsLongTotal;
	private Font _fpsFont;
	private bool _fpsTraceDone;
	/* 手柄状态快照（每 5 秒写 notes\pad-trace.log，用于"手柄突然失灵"这类问题取证） */
	private long _padTraceAt;
	private bool _padTraceLastConnected;
	/* 调试模式（F4 或 RETROTOOL_DEBUG=1）：真实画面绿框 + 秒表/帧率 HUD + 右侧色卡 + 音频示波器。
	   目的是"没人看着时，AI 只靠截图和日志就能判断运行状态是否正常"。 */
	private bool _debugMode = Environment.GetEnvironmentVariable("RETROTOOL_DEBUG") == "1";
	/* 只记帧率/卡顿日志、不画任何叠加（用来量"不做调试叠加时到底卡不卡"） */
	private readonly bool _fpsLogOn = Environment.GetEnvironmentVariable("RETROTOOL_FPS_LOG") == "1";
	private Stopwatch _gameClock;
	private AudioScope _audioScope;
	private Font _debugFont;
	private long _debugLogAt;
	private Rectangle _debugFrameRect;
	/* 前端每帧开销拆解：核心帧拷贝 vs 画面位块缩放（判断"卡在前端还是核心"用） */
	private double _copyMs;
	private double _blitMs;
	/* 核心 retro_run 每帧耗时（判断瓶颈在核心还是前端） */
	private double _coreMs;
	/* GPU present (plan A): RETROTOOL_PRESENT=d3d9. GDI path stays as fallback. */
	private readonly bool _d3dPresentEnabled = string.Equals(Environment.GetEnvironmentVariable("RETROTOOL_PRESENT"), "d3d9", StringComparison.OrdinalIgnoreCase);
	private D3dPresent _d3dPresent;
	private volatile bool _d3dPresenting;
	private bool _presentFlagLogged;
	private bool _d3dPresentErrorLogged;
	/* 4K 表面开销诊断：关背景擦除（默认 false = 原行为） */
	private readonly bool _noBgPaint;
	/* 上一帧直画到窗口的画面矩形：变了就整块补黑，避免旧画面残留在黑边里 */
	private Rectangle _lastBlitRect = Rectangle.Empty;
	/* 自己的绘制缓冲（见 PaintBuffer）：RETROTOOL_PAINTBUF=0 可关，回退到 WinForms 双缓冲 */
	private readonly bool _paintBufOn = Environment.GetEnvironmentVariable("RETROTOOL_PAINTBUF") != "0";
	private PaintBuffer _paintBuffer;
	/* 本帧走的绘制路径：buf=自己的缓冲（原子提交）/ direct=直画窗口 */
	private volatile bool _paintBufActive;
	/* 输入/上屏延迟统计（rate.log 里的 padAge / f2p） */
	private long _padPollAt;
	private double _padPollMsSum;
	private int _padPollMsCount;
	private double _padPollMsMax;
	private long _padPolls;
	private long _padPollsLast;
	private long _padPollRate;
	private double _padAgeSum;
	private int _padAgeCount;
	private double _padAgeMax;
	private double _padAgeShown;
	private long _frameProducedAt;
	private double _f2pSum;
	private int _f2pCount;
	private double _f2pMax;
	private double _f2pShown;
	/* 双缓冲策略：客户区 ≤ DoubleBufferMaxPixels 才开（见构造函数注释） */
	private readonly string _dbufEnv;
	private bool _dbufActive = true;
	private const long DoubleBufferMaxPixels = 1500000L;

	/// <summary>
	/// 按客户区像素数决定用不用 WinForms 双缓冲。
	/// 4K 最大化是 7.5Mpx，双缓冲的整窗后备位图 BitBlt 实测要 ~12–13ms/帧（4K 只有 50 paints/s）；
	/// 关掉后 60.6 paints/s。小窗口（≤1.5Mpx，约 1080p 以下）双缓冲只要 1–2ms，留着防闪烁。
	/// RETROTOOL_DBUF=on|off 强制（RETROTOOL_NO_DBUF=1 等价 off）。
	/// 例外见 CanPaintDirectToWindow()：GDI+ 画图（NDS 双屏/分屏、3DS、暂停/倒带遮罩、扫描线）在
	/// 直画窗口 DC 时反而慢得多（实测 NDS 4K 最大化：双缓冲 6.9ms/帧 → 直画 47.8ms/帧），
	/// 这类路径**必须**留双缓冲。
	/// </summary>
	private void UpdateDoubleBufferingPolicy()
	{
		bool want;
		if (_dbufEnv == "on") want = true;
		else if (_dbufEnv == "off") want = false;
		else if (_paintBufOn) want = false;   /* 用我们自己的 PaintBuffer，不用 WinForms 那套（4K 上它 12ms/帧） */
		else want = !CanPaintDirectToWindow() || (long)ClientSize.Width * ClientSize.Height <= DoubleBufferMaxPixels;
		if (want == _dbufActive) return;
		_dbufActive = want;
		/* 只切换双缓冲位，AllPaintingInWmPaint 保持开着（关了会让 WM_ERASEBKGND 抢着擦背景、反而闪） */
		SetStyle(ControlStyles.DoubleBuffer | ControlStyles.OptimizedDoubleBuffer, want);
		WindowSizeLog("doublebuffer=" + (want ? "on" : "off") + " client=" + ClientSize);
	}

	/// <summary>
	/// 这一帧用不用"自己的绘制缓冲"（<see cref="PaintBuffer"/>：整帧画完再一次 BitBlt 提交）。
	/// 判据就是"能不能直画"的反面：有叠加（调试 HUD / 帧率 OSD / 触摸环 / 扫描线 / 暂停倒带遮罩）
	/// 或走 GDI+ 画图（NDS 双屏/分屏、3DS）时必须缓冲，否则叠加会和画面抢图层；
	/// 纯单屏一次位块时直画最快（4K 实测 60.6 paints/s）。
	/// RETROTOOL_PAINTBUF=0 关掉（回退到 WinForms 双缓冲那条老路）。
	/// </summary>
	private bool UsePaintBackBuffer()
	{
		if (!_paintBufOn) return false;
		return !CanPaintDirectToWindow();
	}

	/// <summary>
	/// 这一帧是不是"一次 GDI 位块直写窗口"（单屏帧）且没有整窗 GDI+ 叠加。
	/// 只有这种帧才值得关双缓冲：GDI 的 StretchDIBits 直写窗口很快（4K 实测整体 2.2ms），
	/// 而 GDI+ 的 DrawImage/FillRectangle 直写窗口 DC 极慢（要反复取放 DC），
	/// 所以 NDS 双屏/分屏、3DS、暂停遮罩、倒带遮罩、扫描线、调试叠加一律走 PaintBuffer。
	/// </summary>
	private bool CanPaintDirectToWindow()
	{
		if (_core == null || !HasGame) return false;
		Size size = _core.FrameSize;
		if (size.Width <= 16 || size.Height < 2) return false;
		if (IsTwoScreenPlatform && _ndsDualScreen) return false;
		if (_platform == RetroPlatform.NDS && (_ndsSplitView || _ndsPortrait)) return false;
		if (_platform == RetroPlatform.ThreeDS) return false;
		if (_paused || _frameMode || _rewinding || _rewindPause) return false;
		if (_scanlines > 0) return false;
		/* 有任何"画在画面之上"的叠加时必须走双缓冲：直画时叠加和整幅贴图是两批 GDI 操作，
		   谁先落到窗口表面不保证 → 调试 HUD/绿框会和画面"抢图层"（22:2x 实测 HUD 区域亮度
		   在 8~199 之间乱跳，8.9% 采样判定为黑）。走双缓冲后一次 BitBlt 交出成图，顺序就固定了。 */
		if (_debugMode || _showFps) return false;
		/* 右上角的提示条（读档/载入/存档槽位等，显示几秒）也是逐帧重画的文字叠加，
		   直画时同样会和画面抢落地顺序（用户实测：加载 ROM 时那行字会闪）。 */
		if (_linkMessage.Length != 0 && !(DateTime.Now > _linkMessageUntil)) return false;
		/* 变速 OSD（帧号/倍速/按键提示）同理 */
		if (Math.Abs(_speed - 1f) > 0.001f) return false;
		if (_platform == RetroPlatform.PSV && (_psvPadHover || _psvRearMode)) return false;
		if (_waitingForLink) return false;
		return true;
	}

	/* per-paint cost in ms (Clear + overlays + frame), to see where a maximized window loses time */
	private double _paintMsSum;
	private int _paintMsCount;
	private double _paintMsShown;
	/* debug mode: self screenshot every 10s so an agent can read the HUD without asking the user */
	private long _selfShotAt;
	/* RETROTOOL_PROBE_AFTER=<秒>：游戏运行若干秒后探测一次核心选项（复现"专业核心选项"崩溃） */
	private readonly int _probeAfterSec = ParseIntEnv("RETROTOOL_PROBE_AFTER");
	private bool _probeDone;
	private int _probeTicks;

	private static int ParseIntEnv(string name)
	{
		int value;
		return int.TryParse(Environment.GetEnvironmentVariable(name), out value) ? value : 0;
	}

	private static void ProbeTrace(string text)
	{
		try
		{
			File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "probe-trace.log"),
				DateTime.Now.ToString("HH:mm:ss.fff") + " " + text + "\r\n");
		}
		catch
		{
		}
	}

	/// <summary>PSV 输入追踪（RETROTOOL_PSV_INPUT_LOG=1）：每 ~250ms 一行，证明手柄数据到了前端。</summary>
	private void PsvInputLog(string kind, string text)
	{
		if (!_psvInputLog) return;
		long now = Stopwatch.GetTimestamp();
		if (now - _psvInputLogAt < Stopwatch.Frequency / 4) return;
		_psvInputLogAt = now;
		try
		{
			string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
			Directory.CreateDirectory(dir);
			File.AppendAllText(Path.Combine(dir, "psv-input.log"),
				DateTime.Now.ToString("HH:mm:ss.fff") + " " + kind + " " + text + "\r\n");
		}
		catch
		{
		}
	}

	/// <summary>
	/// PS5 手柄六轴 → Vita SceMotion。核心按 libretro 传感器约定（m/s²、rad/s）换算，
	/// SDL 给的正是这两个单位，所以原样喂。手柄没有六轴时给“平放”的重力，
	/// 否则 Vita 会处在失重状态（改之前 PSV 上根本不喂，核心读到的就是 0,0,0）。
	/// </summary>
	private void FeedPsvMotion()
	{
		if (_platform != RetroPlatform.PSV || _core == null || !_core.HasGame) return;
		if (Environment.GetEnvironmentVariable("RETROTOOL_NO_MOTION") == "1") return;
		if (!_psvInputLog && Environment.GetEnvironmentVariable("RETROTOOL_PSV_INPUT_LOG") == "1") _psvInputLog = true;
		float ax, ay, az, gx, gy, gz;
		if (Gamepad.GetMotion(_pad1Index, out ax, out ay, out az, out gx, out gy, out gz))
		{
			_core.SetMotion(ax, ay, az, gx, gy, gz);
			PsvInputLog("motion", "accel=" + ax.ToString("0.00") + "," + ay.ToString("0.00") + "," + az.ToString("0.00")
				+ " gyro=" + gx.ToString("0.00") + "," + gy.ToString("0.00") + "," + gz.ToString("0.00"));
		}
		else
		{
			_core.SetMotion(0f, 9.80665f, 0f, 0f, 0f, 0f);
		}
	}

	/// <summary>
	/// PS5 手柄触摸板 → Vita 触摸屏（libretro POINTER）。核心把 L2 当作“后触修饰键”：
	/// 按住 L2 时同一块触摸板映射到 Vita 的背面触摸区（libretro_input.cpp 的 rear_modifier）。
	/// 只在按住/抬起那一帧写指针，不和鼠标抢。
	/// </summary>
	/* 触摸板边缘拉伸：把 [inset, 1-inset] 线性映射回 [0,1] 并夹紧。
	   DS5 的感应区比塑料表面小一圈，不校准的话手指摸到"看得见的边缘"时画面还差一截。 */
	private static float ExpandTouchEdge(float v, float inset)
	{
		if (v < 0f) v = 0f;
		if (v > 1f) v = 1f;
		if (inset <= 0.0001f) return v;
		if (inset > 0.45f) inset = 0.45f;
		float r = (v - inset) / (1f - 2f * inset);
		return r < 0f ? 0f : (r > 1f ? 1f : r);
	}

	/* 触摸板校准量（0..0.45）：默认 0.05，RETROTOOL_PSV_TOUCH_INSET 覆盖 */
	private readonly float _psvTouchInset;
	private static float ParseTouchInset()
	{
		string v = Environment.GetEnvironmentVariable("RETROTOOL_PSV_TOUCH_INSET");
		float f;
		if (!string.IsNullOrEmpty(v) && float.TryParse(v, System.Globalization.NumberStyles.Float,
			System.Globalization.CultureInfo.InvariantCulture, out f)) return f;
		/* 2026-12-02 实测（tools\bin\TouchpadCalibrate.exe，1308 个采样点）：
		   DualSense 触摸板本来就报满幅 X=[0.010,0.991] Y=[0.000,1.000]，
		   四边差值 ≤0.01 → **不需要拉伸**。默认 0；若某只手柄确实差得多，
		   用校准器量的值设 RETROTOOL_PSV_TOUCH_INSET。 */
		return 0f;
	}
	private void FeedPsvTouchpad(Gamepad.State st)
	{
		if (_platform != RetroPlatform.PSV || _core == null || !_core.HasGame) return;
		if (Environment.GetEnvironmentVariable("RETROTOOL_NO_TOUCHPAD") == "1") { ClearPsvTouchState(); return; }
		if (!_psvInputLog && Environment.GetEnvironmentVariable("RETROTOOL_PSV_INPUT_LOG") == "1") _psvInputLog = true;
		float x, y;
		bool finger;
		bool hasTouchpad = Gamepad.GetTouchpad(_pad1Index, out x, out y, out finger);
		if (!_psvTouchpadSeen)
		{
			_psvTouchpadSeen = true;
			/* 一次性直写（不走 250ms 节流）：先弄清 SDL 到底有没有把这块触摸板报出来 */
			try
			{
				string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
				Directory.CreateDirectory(dir);
				File.AppendAllText(Path.Combine(dir, "psv-input.log"),
					DateTime.Now.ToString("HH:mm:ss.fff") + " touchpad " + (hasTouchpad ? "present" : "NOT present") + "\r\n");
			}
			catch
			{
			}
		}
		if (!hasTouchpad)
		{
			ClearPsvTouchState();
			return;
		}
		/* 交互约定（用户定的）：
		   - 手指在触摸板上（未按下）= 画面上一个圆形虚影，显示它对应屏幕上哪一点；
		   - 按下触摸板 = 手指接触屏幕；按住并划动 = 在屏幕上拖动；
		   - 按住后触修饰键（默认 L2）= 这块触摸板改映射到 Vita 背面触摸板，
		     画面显示背面触摸板的半透明框，手指位置按比例落在这个框里。 */
		bool contact = st != null && st.TouchpadClick;
		bool rear = false;
		Gamepad.State pad = st ?? Gamepad.Poll(_pad1Index);
		rear = GamepadMapping.IsDown(PsvRearModifier(), pad);
		/* 核心只认 L2 当后触修饰键：自定义成别的键时，由前端替它按下 L2（松开时补一次 up，
		   不去动用户真的按下的 L2）。 */
		if (PsvRearModifier() != GamepadInput.LeftTrigger)
		{
			if (rear && !_psvSynthL2)
			{
				_psvSynthL2 = true;
				PressButton(0, 12, true);
			}
			else if (!rear && _psvSynthL2)
			{
				_psvSynthL2 = false;
				PressButton(0, 12, false);
			}
		}
		string sim = Environment.GetEnvironmentVariable("RETROTOOL_TOUCH_SIM");
		if (sim == "1" || sim == "2" || sim == "3" || sim == "4")
		{
			long ms = Stopwatch.GetTimestamp() / (Stopwatch.Frequency / 1000);
			double t = (ms % 4000) / 4000.0;
			x = (float)t;
			y = 0.5f;
			finger = true;
			contact = sim == "1" || sim == "3" || sim == "4";
			if (sim == "4")
			{
				/* 固定点，给"三种缩放模式是否对得上"做测量用 */
				x = 0.25f;
				y = 0.5f;
			}
			if (sim == "3")
			{
				rear = true;
				PressButton(0, 12, true);
			}
		}
		_psvPadHover = finger;
		/* 触摸板校准：DS5 的数字化感应区比塑料表面小一圈——手指摸到"看上去是边缘"的位置时，
		   SDL 只报 ~0.05/0.95，直接 0..1 映射到画面就会永远够不到屏幕四边（用户实测）。
		   这里按 inset 线性拉伸并夹紧，默认 0.05，可用 RETROTOOL_PSV_TOUCH_INSET 调。
		   触摸模拟（TOUCH_SIM）时不校准，保证固定点的像素验收仍然准确。 */
		if (sim != "1" && sim != "2" && sim != "3" && sim != "4")
		{
			x = ExpandTouchEdge(x, _psvTouchInset);
			y = ExpandTouchEdge(y, _psvTouchInset);
		}
		_psvPadX = x;
		_psvPadY = y;
		/* 兜底：万一某手柄/SDL 组合不上报触摸板 click（按钮 20），
		   RETROTOOL_PSV_TOUCH_CONTACT=finger 把"手指放上去"也算接触（退回旧行为）。 */
		if (string.Equals(Environment.GetEnvironmentVariable("RETROTOOL_PSV_TOUCH_CONTACT"), "finger",
			StringComparison.OrdinalIgnoreCase))
		{
			contact = finger;
		}
		_psvPadContact = contact;
		_psvRearMode = rear;
		int nx = (int)Math.Round(x * 65534.0 - 32767.0);
		int ny = (int)Math.Round(y * 65534.0 - 32767.0);
		nx = Math.Max(-32767, Math.Min(32767, nx));
		ny = Math.Max(-32767, Math.Min(32767, ny));
		if (contact)
		{
			_core.SetPointer(nx, ny, true);
			_psvTouchpadHeld = true;
			PsvInputLog("touchpad", "ptr=" + nx + "," + ny + " contact rear=" + rear);
		}
		else if (_psvTouchpadHeld)
		{
			/* 松手：发一次 up，之后不再写指针（鼠标可以照常用） */
			_core.SetPointer(nx, ny, false);
			_psvTouchpadHeld = false;
			PsvInputLog("touchpad", "ptr=" + nx + "," + ny + " release");
		}
	}

	private void ClearPsvTouchState()
	{
		_psvTouchpadHeld = false;
		_psvPadHover = false;
		_psvPadContact = false;
		_psvRearMode = false;
	}

	private GamepadInput _psvRearMod = (GamepadInput)(-1);
	private bool _psvSynthL2;

	/// <summary>后触修饰键：RETROTOOL_PSV_REAR_MOD（L2/R2/L1/R1/L3/R3…），默认 L2。</summary>
	private GamepadInput PsvRearModifier()
	{
		if ((int)_psvRearMod != -1) return _psvRearMod;
		string name = Environment.GetEnvironmentVariable("RETROTOOL_PSV_REAR_MOD");
		switch ((name ?? "").Trim().ToUpperInvariant())
		{
			case "R2": _psvRearMod = GamepadInput.RightTrigger; break;
			case "L1": _psvRearMod = GamepadInput.LeftShoulder; break;
			case "R1": _psvRearMod = GamepadInput.RightShoulder; break;
			case "L3": _psvRearMod = GamepadInput.LeftStick; break;
			case "R3": _psvRearMod = GamepadInput.RightStick; break;
			case "BACK": _psvRearMod = GamepadInput.Back; break;
			default: _psvRearMod = GamepadInput.LeftTrigger; break;
		}
		return _psvRearMod;
	}

	/// <summary>灯条 = 玩家 1 的蓝色（纯装饰，Vita 侧没有对应概念）。</summary>
	private void ApplyPsvLed()
	{
		if (_platform != RetroPlatform.PSV || _psvLedSet || _core == null || !_core.HasGame) return;
		_psvLedSet = true;
		try { Gamepad.SetLed(_pad1Index, 0, 90, 255); } catch { }
	}

	/// <summary>
	/// 调试模式开关：绿框（真实画面范围）+ 左上角 HUD（真实秒表/帧率/窗口与画面矩形/平台）
	/// + 右侧色卡 + 音频示波器。开一次就把音频 loopback 也带上。
	/// </summary>
	private void SetDebugMode(bool on)
	{
		_debugMode = on;
		if (_gameClock == null) _gameClock = new Stopwatch();
		if (on)
		{
			if (!_gameClock.IsRunning) _gameClock.Start();
			if (_audioScope == null) _audioScope = new AudioScope();
			_audioScope.Start();
			DebugTrace("ON   audio=" + _audioScope.Status);
		}
		else
		{
			if (_audioScope != null) _audioScope.Stop();
			_gameClock.Stop();
			DebugTrace("OFF");
		}
		Invalidate();
	}

	/// <summary>
	/// 调试模式下每 10 秒把窗口内容自己存一张到 notes\shot-HHmmss.png。
	/// 外部工具用 PrintWindow 抓不到 WinForms 自绘的客户区（实测全黑），
	/// 但 DrawToBitmap 在进程内是可行的（soak 工具一直这么截图），所以让程序自己截。
	/// </summary>
	private void CaptureSelfShot()
	{
		try
		{
			Point clientOrigin = PointToScreen(Point.Empty);
			int dx = Math.Max(0, clientOrigin.X - Left);
			int dy = Math.Max(0, clientOrigin.Y - Top);
			using (Bitmap full = new Bitmap(Width, Height))
			{
				DrawToBitmap(full, new Rectangle(0, 0, full.Width, full.Height));
				int cw = Math.Max(1, Math.Min(ClientSize.Width, full.Width - dx));
				int ch = Math.Max(1, Math.Min(ClientSize.Height, full.Height - dy));
				using (Bitmap bmp = full.Clone(new Rectangle(dx, dy, cw, ch), full.PixelFormat))
				{
					string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
					Directory.CreateDirectory(dir);
					bmp.Save(Path.Combine(dir, "shot-" + DateTime.Now.ToString("HHmmss") + ".png"), ImageFormat.Png);
				}
			}
		}
		catch
		{
		}
	}
	/// <summary>刷新"工具"菜单里两个开关的勾选状态。</summary>
	private void UpdateDebugMenu()
	{
		if (_miDebugMode != null) _miDebugMode.Checked = _debugMode;
		if (_miFpsOsd != null) _miFpsOsd.Checked = _showFps;
	}

	private void DebugTrace(string text)	{
		try
		{
			File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "debug-mode.log"),
				DateTime.Now.ToString("HH:mm:ss.fff") + " debug " + text + Environment.NewLine);
		}
		catch
		{
		}
	}

	private string AudioDebugLine()
	{
		if (_audioScope == null) return "音频 未启用";
		return string.Format("音频 {0}  peak {1:0.0} RMS {2:0.0} 削波 {3} {4}",
			_audioScope.HeardSound ? "有声" : "无声", _audioScope.PeakDb, _audioScope.RmsDb,
			_audioScope.ClipCount, _audioScope.Status);
	}

	/// <summary>调试模式叠加：绿框 + 左上角 HUD + 右侧色卡。</summary>
	private void DrawDebugHud(Graphics g, Rectangle area, int top, Rectangle frameRect)
	{
		if (_debugFont == null) _debugFont = new Font("Consolas", 10f, FontStyle.Bold);
		if (_gameClock == null) _gameClock = Stopwatch.StartNew();
		if (!_gameClock.IsRunning) _gameClock.Start();
		Rectangle frame = frameRect;
		if (frame.Width <= 4 && _core != null)
		{
			Size fs = _core.FrameSize;
			frame = FrameDestRect(fs.Width, fs.Height, area, top);
		}
		if (frame.Width <= 4)
		{
			frame = new Rectangle(area.X, area.Y + top, Math.Max(1, area.Width), Math.Max(1, area.Height - top));
		}
		DebugOverlay.DrawFrameBox(g, frame);
		DebugOverlay.DrawColorBars(g, frame);
		_debugFrameRect = frame;

		TimeSpan elapsed = _gameClock.Elapsed;
		string[] lines =
		{
			"DEBUG " + DateTime.Now.ToString("HH:mm:ss") + "  秒表 "
				+ string.Format("{0:00}:{1:00}:{2:00}.{3:000}", (int)elapsed.TotalHours, elapsed.Minutes, elapsed.Seconds, elapsed.Milliseconds),
			string.Format("fps {0:0.0}   {1:0.0} ms   max {2:0.0} ms   卡顿(>20ms) {3}", _fpsShown, _frameMsShown, _frameMsMaxShown, _fpsLongTotal),
			string.Format("窗口 {0}x{1}   画面 {2}x{3} @ ({4},{5})   缩放 {6}", ClientSize.Width, ClientSize.Height,
				frame.Width, frame.Height, frame.X, frame.Y, _scaleMode),
			"平台 " + Platforms.Name(_platform) + "   帧 " + (_core != null ? _core.FrameSize.Width + "x" + _core.FrameSize.Height : "-"),
			string.Format("核心 {0:0.0} ms   拷贝 {1:0.0} ms   位块 {2:0.0} ms{3}", _coreMs, _copyMs, _blitMs, BlitSmooth ? "（平滑）" : "（最近邻）"),
			AudioDebugLine(),
		};
		DebugOverlay.DrawHud(g, frame, lines, _debugFont);
	}

	/// <summary>把同一批数据写成一行到 notes\debug-state.log，给"不截图也能读数据"用。</summary>
	private void WriteDebugState(string frameText)
	{
		TimeSpan elapsed = _gameClock != null ? _gameClock.Elapsed : TimeSpan.Zero;
		string line = DateTime.Now.ToString("HH:mm:ss.fff") + " | " + DateTime.Now.ToString("HH:mm:ss")
			+ " 秒表=" + string.Format("{0:00}:{1:00}:{2:00}.{3:000}", (int)elapsed.TotalHours, elapsed.Minutes, elapsed.Seconds, elapsed.Milliseconds)
			+ " | fps=" + _fpsShown.ToString("0.0") + " frame=" + _frameMsShown.ToString("0.0") + "ms max=" + _frameMsMaxShown.ToString("0.0")
			+ "ms jank=" + _fpsLongTotal + " | " + frameText + " | " + AudioDebugLine()
			+ " | core=" + _coreMs.ToString("0.0") + "ms copy=" + _copyMs.ToString("0.0") + "ms blit=" + _blitMs.ToString("0.0") + "ms paint=" + _paintMsShown.ToString("0.0") + "ms"
			+ (BlitSmooth ? "smooth" : "nearest")
			+ " | 平台=" + Platforms.Name(_platform) + " 核心=" + (_core != null ? _core.FrameSize.Width + "x" + _core.FrameSize.Height : "-")
			+ " 缩放=" + _scaleMode + " 窗口=" + ClientSize.Width + "x" + ClientSize.Height
			+ " 呈现=" + (_d3dPresenting ? "d3d9" : "gdi");
		try
		{
			string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "debug-state.log");
			File.AppendAllText(file, line + Environment.NewLine);
			FileInfo info = new FileInfo(file);
			if (info.Exists && info.Length > 512 * 1024) File.Delete(file);
		}
		catch
		{
		}
	}

	/// <summary>
	/// 帧率/卡顿 OSD（F3 开关）：平均 fps、每帧耗时、上一秒内最长帧、累计 >20ms 的卡顿次数。
	/// 判断"镜头拉近卡不卡"看 max 那一列——它比平均 fps 更能反映肉眼的一顿一顿。
	/// </summary>
	private void DrawFpsOsd(Graphics g, Rectangle area, int top)
	{
		if (_fpsFont == null) _fpsFont = new Font("Consolas", 10.5f, FontStyle.Bold);
		string text = string.Format("{0:0.0} fps   {1:0.0} ms   max {2:0.0} ms   卡顿(>20ms) {3}   核心 {4:0.0}  拷贝 {5:0.0}  位块 {6:0.0}  绘制 {8:0.0}{7}",
			_fpsShown, _frameMsShown, _frameMsMaxShown, _fpsLongTotal, _coreMs, _copyMs, _blitMs,
			BlitSmooth ? "（平滑）" : "", _paintMsShown);
		Size size = TextRenderer.MeasureText(text, _fpsFont);
		Rectangle box = new Rectangle(area.X + 10, area.Y + top + 10, size.Width + 14, size.Height + 8);
		using (SolidBrush back = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
		{
			g.FillRectangle(back, box);
		}
		TextRenderer.DrawText(g, text, _fpsFont,
			new Rectangle(box.X + 7, box.Y + 4, size.Width, size.Height),
			Color.FromArgb(245, 235, 255, 130));
	}

	/// <summary>
	/// 触摸板叠加：前触模式画一个圆形虚影（按下变实心），后触模式再画半透明框表示
	/// Vita 背面触摸板的实际尺寸，手指位置按比例落在这个框里。
	/// 后触面板在 Vita 触摸坐标空间里是 y∈[108,889]（1088 高），与核心
	/// libretro_input.cpp 里 `108 + norm_y * 781` 的映射一致。
	/// </summary>
	private void DrawPsvTouchOverlay(Graphics g, Rectangle frame)
	{
		Rectangle panel = frame;
		if (_psvRearMode)
		{
			int y0 = frame.Y + (int)Math.Round(frame.Height * (108.0 / 1088.0));
			int y1 = frame.Y + (int)Math.Round(frame.Height * (889.0 / 1088.0));
			panel = new Rectangle(frame.X, y0, frame.Width, Math.Max(4, y1 - y0));
			using (SolidBrush fill = new SolidBrush(Color.FromArgb(46, 90, 170, 255)))
			{
				g.FillRectangle(fill, panel);
			}
			using (Pen pen = new Pen(Color.FromArgb(170, 130, 200, 255), 2f))
			{
				g.DrawRectangle(pen, panel);
			}
			if (_overlayFont == null) _overlayFont = new Font("Microsoft YaHei", 12f);
			/* 标签要按字体实际高度画，否则 300% DPI 下 12pt 字高 ~48px、塞进 26px 的矩形里
			   只会露出上半截（用户实测：左上角"后触"被裁掉一半）。 */
			Size labelSize = TextRenderer.MeasureText(g, "后触", _overlayFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
			int lx = panel.X + 8;
			int ly = panel.Y + 6;
			int lw = Math.Min(labelSize.Width + 12, Math.Max(20, panel.Width - 16));
			int lh = labelSize.Height + 6;
			/* 框太矮时把标签整体下移，保证不出界（后触面板高度随画面变化） */
			if (ly + lh > panel.Bottom) ly = Math.Max(panel.Y + 2, panel.Bottom - lh - 2);
			using (SolidBrush labelBack = new SolidBrush(Color.FromArgb(120, 0, 20, 60)))
			{
				g.FillRectangle(labelBack, new Rectangle(lx - 4, ly - 2, lw, lh));
			}
			TextRenderer.DrawText(g, "后触", _overlayFont,
				new Rectangle(lx, ly, lw, lh),
				Color.FromArgb(235, 205, 232, 255), TextFormatFlags.Left | TextFormatFlags.Top);
		}
		float nx = Math.Min(1f, Math.Max(0f, _psvPadX));
		float ny = Math.Min(1f, Math.Max(0f, _psvPadY));
		int px = panel.X + (int)Math.Round(panel.Width * nx);
		int py = panel.Y + (int)Math.Round(panel.Height * ny);
		int rad = Math.Max(9, Math.Min(panel.Width, panel.Height) / 14);
		Rectangle ring = new Rectangle(px - rad, py - rad, rad * 2, rad * 2);
		if (Environment.GetEnvironmentVariable("RETROTOOL_TOUCH_SIM") == "4")
			PsvInputLog("overlay", "mode=" + _scaleMode + " rect=" + frame.X + "," + frame.Y + "," + frame.Width + "x" + frame.Height
				+ " panel=" + panel.X + "," + panel.Y + "," + panel.Width + "x" + panel.Height + " point=" + px + "," + py);
		SmoothingMode smooth = g.SmoothingMode;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		if (_psvPadContact)
		{
			using (SolidBrush b = new SolidBrush(Color.FromArgb(190, 255, 255, 255))) g.FillEllipse(b, ring);
			using (Pen p = new Pen(Color.FromArgb(235, 40, 120, 255), 2.5f)) g.DrawEllipse(p, ring);
		}
		else
		{
			/* 悬停：中空圆环 + 中心小点，不遮挡画面 */
			using (SolidBrush b = new SolidBrush(Color.FromArgb(60, 255, 255, 255))) g.FillEllipse(b, ring);
			using (Pen p = new Pen(Color.FromArgb(190, 255, 255, 255), 2f)) g.DrawEllipse(p, ring);
			int dot = Math.Max(2, rad / 4);
			using (SolidBrush b2 = new SolidBrush(Color.FromArgb(210, 255, 255, 255)))
			{
				g.FillEllipse(b2, new Rectangle(px - dot, py - dot, dot * 2, dot * 2));
			}
		}
		g.SmoothingMode = smooth;
	}

	/// <summary>
	/// WiiU PAD 触摸叠加：与 PSV 完全同一套视觉（悬停=中空圆环+中心点，接触=实心圆+蓝边）。
	/// dest 是 PAD 画面在窗口里的矩形。
	/// </summary>
	internal void DrawWiiUPadTouchOverlay(Graphics g, Rectangle dest)
	{
		if (g == null || dest.Width <= 8 || dest.Height <= 8) return;
		if (!_wiiuPadHover && !_wiiuPadContact) return;
		float nx = Math.Min(1f, Math.Max(0f, _wiiuPadX));
		float ny = Math.Min(1f, Math.Max(0f, _wiiuPadY));
		int px = dest.X + (int)Math.Round(dest.Width * nx);
		int py = dest.Y + (int)Math.Round(dest.Height * ny);
		int rad = Math.Max(9, Math.Min(dest.Width, dest.Height) / 14);
		Rectangle ring = new Rectangle(px - rad, py - rad, rad * 2, rad * 2);
		SmoothingMode smooth = g.SmoothingMode;
		g.SmoothingMode = SmoothingMode.AntiAlias;
		if (_wiiuPadContact)
		{
			using (SolidBrush b = new SolidBrush(Color.FromArgb(190, 255, 255, 255))) g.FillEllipse(b, ring);
			using (Pen p = new Pen(Color.FromArgb(235, 40, 120, 255), 2.5f)) g.DrawEllipse(p, ring);
		}
		else
		{
			using (SolidBrush b = new SolidBrush(Color.FromArgb(60, 255, 255, 255))) g.FillEllipse(b, ring);
			using (Pen p = new Pen(Color.FromArgb(190, 255, 255, 255), 2f)) g.DrawEllipse(p, ring);
			int dot = Math.Max(2, rad / 4);
			using (SolidBrush b2 = new SolidBrush(Color.FromArgb(210, 255, 255, 255)))
			{
				g.FillEllipse(b2, new Rectangle(px - dot, py - dot, dot * 2, dot * 2));
			}
		}
		g.SmoothingMode = smooth;
	}

	/// <summary>PS5/DS4 触摸板 → WiiU GamePad 触摸（libretro POINTER）。</summary>
	private void FeedTouchpad(Gamepad.State st)
	{
		if (_core == null || !_core.HasGame) return;
		if (_platform == RetroPlatform.WiiU)
		{
			FeedWiiUTouchpad(st);
			return;
		}
		if (_platform != RetroPlatform.Wii && _platform != RetroPlatform.GameCube) return;
		float x, y;
		bool down;
		if (!Gamepad.GetTouchpad(_pad1Index, out x, out y, out down)) return;
		if (down || _touchPadWasDown)
		{
			int nx = (int)Math.Round(x * 65534.0 - 32767.0);
			int ny = (int)Math.Round(y * 65534.0 - 32767.0);
			_core.SetPointer(nx, ny, down);
		}
		_touchPadWasDown = down;
	}

	/// <summary>
	/// WiiU：手柄触摸板 → GamePad 触摸屏，交互跟 PSV 方案一致：
	/// 手指悬停 = 画面上一个圆环；按下触摸板 = 接触；按住拖动 = 连续拖动。
	/// 核心收到的是“整张合帧”的归一化坐标，所以先落到 PAD 在合帧里的矩形再归一化。
	/// </summary>
	private void FeedWiiUTouchpad(Gamepad.State st)
	{
		if (Environment.GetEnvironmentVariable("RETROTOOL_NO_TOUCHPAD") == "1")
		{
			ClearWiiUTouchState();
			return;
		}
		float x, y;
		bool finger;
		if (!Gamepad.GetTouchpad(_pad1Index, out x, out y, out finger))
		{
			ClearWiiUTouchState();
			return;
		}
		if (_wiiuView == "Tv")
		{
			// 只显示电视时，手柄触摸板没有对应画面，不往核心送触摸。
			ClearWiiUTouchState();
			return;
		}
		bool contact = st != null && st.TouchpadClick;
		if (string.Equals(Environment.GetEnvironmentVariable("RETROTOOL_WIIU_TOUCH_CONTACT"), "finger",
			StringComparison.OrdinalIgnoreCase))
		{
			contact = finger;
		}
		_wiiuPadHover = finger;
		_wiiuPadX = x;
		_wiiuPadY = y;
		_wiiuPadContact = contact;

		int frameW, frameH;
		Rectangle padSrc;
		lock (_core.FrameLock)
		{
			Bitmap frame = _core.FrameBitmap;
			if (frame == null || frame.Width < 2 || frame.Height < 2) return;
			frameW = frame.Width;
			frameH = frame.Height;
			padSrc = ScreenGeometry.WiiUPadRect(frame);
		}
		if (padSrc.Width < 2 || padSrc.Height < 2) return;
		int fpx = padSrc.X + (int)Math.Round(x * (padSrc.Width - 1));
		int fpy = padSrc.Y + (int)Math.Round(y * (padSrc.Height - 1));
		int nx = (int)Math.Round((double)fpx / frameW * 65534.0 - 32767.0);
		int ny = (int)Math.Round((double)fpy / frameH * 65534.0 - 32767.0);
		nx = Math.Max(-32767, Math.Min(32767, nx));
		ny = Math.Max(-32767, Math.Min(32767, ny));
		if (contact)
		{
			_core.SetPointer(nx, ny, true);
			_wiiuPadHeld = true;
		}
		else if (_wiiuPadHeld)
		{
			_core.SetPointer(nx, ny, false);
			_wiiuPadHeld = false;
		}
	}

	private void ClearWiiUTouchState()
	{
		_wiiuPadHover = false;
		_wiiuPadContact = false;
		_wiiuPadHeld = false;
	}

	/// <summary>手柄触摸板正在按下时，PAD 窗口的鼠标不要抢指针。</summary>
	internal bool WiiUTouchpadHeld { get { return _wiiuPadHeld; } }

	/// <summary>
	/// WiiU 软键盘：改造版核心会把 Cemu 自带的 imgui 键盘画进 PAD 画面，
	/// 前端只负责送键盘事件。判断依据是核心导出 retro_swkbd_native_frames()
	/// 的帧数：&gt; 0 表示原生键盘已经在画，不再弹自己的输入窗口；只有核心一直
	/// 没画（老核心 / 无 Vulkan 渲染路径）时，才在 1.5 秒后回退到
	/// WiiUKeyboardForm。用户取消后本次激活不再弹（active 变 false 后重置）。
	/// </summary>
	private void CheckWiiUSoftwareKeyboard()
	{
		if (_platform != RetroPlatform.WiiU || _core == null || !_core.HasGame || _smoke) return;
		bool active;
		try { active = _core.SoftwareKeyboardActive; } catch { active = false; }
		if (!active)
		{
			_wiiuKeyboardDismissed = false;
			_wiiuKeyboardOpen = false;
			_wiiuKbdActiveSince = default(DateTime);
			return;
		}
		if (_wiiuKeyboardOpen || _wiiuKeyboardDismissed) return;
		int nativeFrames = 0;
		try { nativeFrames = _core.SoftwareKeyboardNativeFrames; } catch { }
		if (nativeFrames > 0) return;
		/* 给原生键盘一点启动时间（第一帧还要建 imgui 后端和字体），再决定回退 */
		if (_wiiuKbdActiveSince == default(DateTime)) _wiiuKbdActiveSince = DateTime.UtcNow;
		if ((DateTime.UtcNow - _wiiuKbdActiveSince).TotalMilliseconds < 1500) return;
		if (InvokeRequired)
		{
			try { BeginInvoke(new Action(CheckWiiUSoftwareKeyboard)); } catch { }
			return;
		}
		_wiiuKeyboardOpen = true;
		try
		{
			using (WiiUKeyboardForm form = new WiiUKeyboardForm(this))
			{
				form.ShowDialog(this);
			}
		}
		finally
		{
			_wiiuKeyboardOpen = false;
			_wiiuKeyboardDismissed = true;
		}
	}

	/// <summary>软键盘：送一个可打印字符（核心 swkbd_keyInput）。</summary>
	internal void SendWiiUKeyboardChar(char c)
	{
		if (_core == null || c < 32 || c == 127) return;
		_core.SendKeyboardEvent(true, 0, c);
	}

	/// <summary>软键盘：送一个特殊键（8=Backspace，13=Enter）。</summary>
	internal void SendWiiUKeyboardKey(uint keycode)
	{
		if (_core == null) return;
		_core.SendKeyboardEvent(true, keycode, 0);
	}

	/// <summary>软键盘提交后的提示：首次片头黑屏是着色器编译。</summary>
	internal void NotifyWiiUKeyboardAccepted()
	{
		ShowTitleInfo("名字已提交，游戏加载中（首次可能黑屏几十秒到几分钟：编译着色器）");
	}

	/// <summary>“用 Mii 名”：核心看到 GamePad Start 会用账号 Mii 名 + 回车接受。</summary>
	internal void PressWiiUStart()
	{
		if (_core == null) return;
		_core.SetButton(0, 3, true);
		System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
		timer.Interval = 160;
		timer.Tick += delegate
		{
			timer.Stop();
			timer.Dispose();
			if (_core != null) _core.SetButton(0, 3, false);
		};
		timer.Start();
	}

	private void PollGamepad(bool force = false)
	{
		if (Environment.GetEnvironmentVariable("RETROTOOL_NO_INPUT") == "1") return;
		long now = Stopwatch.GetTimestamp();
		/* force：渲染线程跑帧前点名要一次新鲜采样，必须绕过限流，否则会拿着旧快照跑帧 */
		if (!force && now - _lastPadPoll < Stopwatch.Frequency / (_legacyPoll ? 120 : 250)) return;
		_lastPadPoll = now;
		bool active = _windowActive;
		if (!HasGame || _core == null || (!active && _ndsLinkRole != 0))
		{
			ReleasePadButtons();
			return;
		}
		CheckWiiUSoftwareKeyboard();

		if (!_controllerWoke)
		{
			_controllerWoke = true;
			WakeControllerExtended();
		}
		long pollStart = Stopwatch.GetTimestamp();
		Gamepad.State st = Gamepad.Poll(_pad1Index);
		_padPollAt = Stopwatch.GetTimestamp();
		_padPolls++;
		/* 手柄状态快照（每 5 秒一行）：下次再出现"手柄突然失灵"，这份日志能直接看出
		   是连不上（connected=0）还是读到了但没反应。 */
		if (_controllerTransport == GamepadTransport.Kind.Unknown) _controllerTransport = GamepadTransport.Detect().Kind;
		long padNow = Stopwatch.GetTimestamp();
		/* 蓝牙下传感器/触摸板可能晚到：每秒刷一次使能（很便宜） */
		if (padNow - _sensorRefreshAt > Stopwatch.Frequency)
		{
			_sensorRefreshAt = padNow;
			try { SdlInput.RefreshSensors(_pad1Index); } catch { }
		}
		if (padNow - _padTraceAt > Stopwatch.Frequency * 5)
		{
			_padTraceAt = padNow;
			if (st.Connected != _padTraceLastConnected || st.Connected)
			{
				_padTraceLastConnected = st.Connected;
				try
				{
					File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "pad-trace.log"),
						DateTime.Now.ToString("HH:mm:ss.fff") + " 连接=" + GamepadTransport.Describe(_controllerTransport) + " caps[" + SdlInput.Describe(_pad1Index) + "] connected=" + st.Connected + " buttons=0x"
						+ st.Buttons.ToString("X4") + " LX=" + st.LX.ToString("0.00") + " LY=" + st.LY.ToString("0.00") + " RX=" + st.RX.ToString("0.00") + " RY=" + st.RY.ToString("0.00")
						+ " LT=" + st.LT + " RT=" + st.RT + " touchClick=" + st.TouchpadClick + "\r\n");
				}
				catch { }
			}
		}
		FeedMotion();
		FeedTouchpad(st);
		FeedPsvMotion();
		FeedPsvTouchpad(st);
		ApplyPsvLed();
		PollGamepad2();
		if (!st.Connected)
		{
			ReleasePadButtons();
			ApplyKeyboardStick();
			return;
		}
		string[] p1Actions = Actions.GameActionsFor(PlatformRegistry.TabIdFor(_platform), 1);
		for (int i = 0; i < p1Actions.Length; i++)
		{
			string action = p1Actions[i];
			string tab = PlatformRegistry.TabIdFor(_platform);
			int lid = Actions.LibretroIdFor(tab, action);
			bool down = GamepadMapping.IsDown(_padMap.Get(action), st);
			if (lid >= 0)
			{
				SetPadButton(0, lid, down);
			}
			else
			{
				/* N-Gage 数字键 1/2/3/4/6/8/9：走核心 RETRO_DEVICE_KEYBOARD。 */
				int coreKey = Actions.CoreKeyFor(tab, action);
				if (coreKey >= 0) SetPadCoreKey(coreKey, down);
			}
		}

		bool padUp = GamepadMapping.IsDown(_padMap.Get(Actions.Up), st);
		bool padDown = GamepadMapping.IsDown(_padMap.Get(Actions.Down), st);
		bool padLeft = GamepadMapping.IsDown(_padMap.Get(Actions.Left), st);
		bool padRight = GamepadMapping.IsDown(_padMap.Get(Actions.Right), st);

		/* 物理十字键对“有原生摇杆”的机种（PSP/3DS）同样必须生效：
		   以前 4~7 只在 else 分支里设置，PSP/3DS 的十字键就完全丢了（菜单里像“手柄没反应”）。 */
		SetPadButton(4, padUp);
		SetPadButton(5, padDown);
		SetPadButton(6, padLeft);
		SetPadButton(7, padRight);

		/* 左右摇杆各自的灵敏度（0.5~2.0），只缩放模拟量，不影响按键。 */
		float rawLx = st.LX, rawLy = st.LY, rawRx = st.RX, rawRy = st.RY;
		if (_padMap.SwapSticks) { float t = rawLx; rawLx = rawRx; rawRx = t; t = rawLy; rawLy = rawRy; rawRy = t; }
		float lx = ClampStick(rawLx * _padMap.SensitivityLeft);
		float ly = ClampStick(rawLy * _padMap.SensitivityLeft);
		float rx = ClampStick(rawRx * _padMap.SensitivityRight);
		float ry = ClampStick(rawRy * _padMap.SensitivityRight);

		if (Gamepad.HasNativeAnalog(_platform))
		{
			/* 3DS/PSP：摇杆走原生模拟量，不再用摇杆按十字键。 */
			float mag = Math.Max(Math.Abs(lx), Math.Abs(ly));
			if (mag > 0.12f || Math.Max(Math.Abs(rx), Math.Abs(ry)) > 0.12f)
			{
				_core.SetAnalog((int)Math.Round(lx * 32767f), (int)Math.Round(-ly * 32767f),
					(int)Math.Round(rx * 32767f), (int)Math.Round(-ry * 32767f));
			}
			else if (_kbAnalogX != 0 || _kbAnalogY != 0 || _kbAnalogRX != 0 || _kbAnalogRY != 0)
			{
				_core.SetAnalog(_kbAnalogX, _kbAnalogY, _kbAnalogRX, _kbAnalogRY);
			}
			else
			{
				_core.SetAnalog(0, 0, 0, 0);
			}
		}
		else
		{
			/* 没有原生摇杆的机种：摇杆只映射“明显占优”的单个方向。 */
			bool up, down, left, right;
			Gamepad.StickToDPad(lx, -ly, out up, out down, out left, out right);
			SetPadButton(4, padUp || up);
			SetPadButton(5, padDown || down);
			SetPadButton(6, padLeft || left);
			SetPadButton(7, padRight || right);
		}
		/* NGC 的 3P/4P 用 XInput 2/3 号手柄，同一套键位映射；其它机种忽略。 */
		PollGamepadExtraPorts();
		/* 一次轮询的耗时（含 SDL 事件泵）：决定我们能不能把频率从 ~110/s 再往上提 */
		double pollMs = (Stopwatch.GetTimestamp() - pollStart) * 1000.0 / Stopwatch.Frequency;
		_padPollMsSum += pollMs;
		_padPollMsCount++;
		if (pollMs > _padPollMsMax) _padPollMsMax = pollMs;
	}

	/// <summary>NGC 3P/4P（端口 2/3）：只接 XInput 2/3，不占键盘、不受窗口焦点影响。</summary>
	private void PollGamepadExtraPorts()
	{
		if (_platform != RetroPlatform.GameCube || _core == null || !_core.HasGame || _padMap == null)
		{
			return;
		}
		string tabId = PlatformRegistry.TabIdFor(_platform);
		string[] actions = Actions.GameActionsFor(tabId, 1);
		for (int p = 2; p <= 3; p++)
		{
			Gamepad.State st = Gamepad.Poll(p);
			if (!st.Connected)
			{
				ReleasePadButtons(p);
				continue;
			}
			GamepadMapping map = GetPadMapN(tabId, p + 1);
			for (int i = 0; i < actions.Length; i++)
			{
				string action = actions[i];
				int lid = Actions.LibretroIdFor(tabId, action);
				if (lid < 0) continue;
				SetPadButton(p, lid, GamepadMapping.IsDown(map.Get(action), st));
			}
			SetPadButton(p, 4, GamepadMapping.IsDown(map.Get(Actions.Up), st));
			SetPadButton(p, 5, GamepadMapping.IsDown(map.Get(Actions.Down), st));
			SetPadButton(p, 6, GamepadMapping.IsDown(map.Get(Actions.Left), st));
			SetPadButton(p, 7, GamepadMapping.IsDown(map.Get(Actions.Right), st));
			float lx = st.LX, ly = st.LY, rx = st.RX, ry = st.RY;
			if (map.SwapSticks) { float t = lx; lx = rx; rx = t; t = ly; ly = ry; ry = t; }
			lx = ClampStick(lx * map.SensitivityLeft);
			ly = ClampStick(ly * map.SensitivityLeft);
			rx = ClampStick(rx * map.SensitivityRight);
			ry = ClampStick(ry * map.SensitivityRight);
			_core.SetAnalog(p, (int)Math.Round(lx * 32767f), (int)Math.Round(-ly * 32767f),
				(int)Math.Round(rx * 32767f), (int)Math.Round(-ry * 32767f));
		}
	}

	private void PollGamepad2()
	{
		string tabId = PlatformRegistry.TabIdFor(_platform);
		if (!Actions.SupportsTwoPlayers(tabId) || _padMap2 == null)
		{
			ReleasePadButtons(1);
			return;
		}
		Gamepad.State st = Gamepad.Poll(_pad2Index);
		if (!st.Connected)
		{
			ReleasePadButtons(1);
			ApplyKeyboardStick(1);
			return;
		}
		string[] actions = Actions.GameActionsFor(tabId, 2);
		for (int i = 0; i < actions.Length; i++)
		{
			string action = actions[i];
			int lid = Actions.LibretroIdFor(tabId, action);
			if (lid < 0) continue;
			SetPadButton(1, lid, GamepadMapping.IsDown(_padMap2.Get(action), st));
		}
		bool padUp = GamepadMapping.IsDown(_padMap2.Get(Actions.Up), st);
		bool padDown = GamepadMapping.IsDown(_padMap2.Get(Actions.Down), st);
		bool padLeft = GamepadMapping.IsDown(_padMap2.Get(Actions.Left), st);
		bool padRight = GamepadMapping.IsDown(_padMap2.Get(Actions.Right), st);
		SetPadButton(1, 4, padUp);
		SetPadButton(1, 5, padDown);
		SetPadButton(1, 6, padLeft);
		SetPadButton(1, 7, padRight);

		float rawLx2 = st.LX, rawLy2 = st.LY, rawRx2 = st.RX, rawRy2 = st.RY;
		if (_padMap2.SwapSticks) { float t = rawLx2; rawLx2 = rawRx2; rawRx2 = t; t = rawLy2; rawLy2 = rawRy2; rawRy2 = t; }
		float lx = ClampStick(rawLx2 * _padMap2.SensitivityLeft);
		float ly = ClampStick(rawLy2 * _padMap2.SensitivityLeft);
		if (Gamepad.HasNativeAnalog(_platform))
		{
			float rx = ClampStick(rawRx2 * _padMap2.SensitivityRight);
			float ry = ClampStick(rawRy2 * _padMap2.SensitivityRight);
			_core.SetAnalog(1, (int)Math.Round(lx * 32767f), (int)Math.Round(-ly * 32767f),
				(int)Math.Round(rx * 32767f), (int)Math.Round(-ry * 32767f));
		}
		else
		{
			bool up, down, left, right;
			Gamepad.StickToDPad(lx, -ly, out up, out down, out left, out right);
			SetPadButton(1, 4, padUp || up);
			SetPadButton(1, 5, padDown || down);
			SetPadButton(1, 6, padLeft || left);
			SetPadButton(1, 7, padRight || right);
		}
	}

	private void OnCoreRumble(uint port, uint effect, ushort strength)
	{
		if (!_rumbleEnabled || port > 1) return;
		int p = (int)port;
		if (effect == 0) _rumbleStrong[p] = strength;       // RETRO_RUMBLE_STRONG
		else if (effect == 1) _rumbleWeak[p] = strength;    // RETRO_RUMBLE_WEAK
		else return;
		int index = p == 0 ? _pad1Index : _pad2Index;
		Gamepad.SetVibration(index, _rumbleStrong[p], _rumbleWeak[p]);
	}

	private void StopRumble()
	{
		Array.Clear(_rumbleStrong, 0, _rumbleStrong.Length);
		Array.Clear(_rumbleWeak, 0, _rumbleWeak.Length);
		Gamepad.SetVibration(_pad1Index, 0, 0);
		Gamepad.SetVibration(_pad2Index, 0, 0);
	}

	private long _padPostTick;
	private string _padPostSig = "";

	/// <summary>轮询结束后再记一条：前端 padDown 和核心实际按钮位是否一致。</summary>
	private void PadDebugPost(Gamepad.State st, bool active)
	{
		try
		{
			string padDown = "";
			string coreDown = "";
			string hits = "";
			for (int i = 0; i < _padButtons.Length; i++)
			{
				if (_padButtons[i]) padDown += i + " ";
				if (_core != null && _core.GetButton(i)) coreDown += i + " ";
				if (_core != null && i < 12 && _core.GetInputHits(i) > 0) hits += i + ":" + _core.GetInputHits(i) + " ";
			}
			string sig = padDown + "|" + coreDown + "|" + (_core == null ? 0 : _core.FrameCount);
			long now = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
			if (sig == _padPostSig && now - _padPostTick < 2000) return;
			_padPostTick = now;
			_padPostSig = sig;

			string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
			Directory.CreateDirectory(dir);
			File.AppendAllText(Path.Combine(dir, "pad.log"),
				DateTime.Now.ToString("HH:mm:ss.fff") +
				" POST active=" + active + " connected=" + st.Connected +
				" paused=" + _paused + " frame=" + (_core == null ? 0 : _core.FrameCount) +
				" padDown=" + padDown.Trim() + " coreDown=" + coreDown.Trim() +
				" hits=" + hits.Trim() + "\r\n");
		}
		catch
		{
		}
	}

	private static float ClampStick(float v)
	{
		if (v < -1f) return -1f;
		if (v > 1f) return 1f;
		return v;
	}

	private long _padLogTick;
	private string _padLogSig = "";

	/// <summary>手柄诊断日志：notes\pad.log（有变化或每 2 秒一条，便于定位“手柄无效”）。</summary>
	private void PadDebugLog(Gamepad.State st, bool active)
	{
		try
		{
			long now = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
			string sig = st.Connected + "|" + st.Buttons + "|" +
				(int)Math.Round(st.LX * 100) + "|" + (int)Math.Round(st.LY * 100) + "|" +
				(int)Math.Round(st.RX * 100) + "|" + (int)Math.Round(st.RY * 100);
			bool changed = sig != _padLogSig;
			if (!changed && now - _padLogTick < 2000) return;
			if (!changed && !st.Connected && now - _padLogTick < 5000) return;
			_padLogTick = now;
			_padLogSig = sig;

			string pressed = "";
			for (int g = 1; g <= (int)GamepadInput.RightStick; g++)
			{
				GamepadInput gi = (GamepadInput)g;
				if (GamepadMapping.IsDown(gi, st)) pressed += gi + " ";
			}
			string padDown = "";
			for (int i = 0; i < _padButtons.Length; i++) if (_padButtons[i]) padDown += i + " ";

			string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
			Directory.CreateDirectory(dir);
			File.AppendAllText(Path.Combine(dir, "pad.log"),
				DateTime.Now.ToString("HH:mm:ss.fff") +
				" active=" + active + " connected=" + st.Connected +
				" hasGame=" + HasGame + " paused=" + _paused + " linkRole=" + _ndsLinkRole +
				" LX=" + st.LX.ToString("0.00") + " LY=" + st.LY.ToString("0.00") + " RX=" + st.RX.ToString("0.00") + " RY=" + st.RY.ToString("0.00") +
				" buttons=0x" + st.Buttons.ToString("X4") +
				" mapA=" + _padMap.Get(Actions.A) + " mapB=" + _padMap.Get(Actions.B) +
				" mapX=" + _padMap.Get(Actions.X) + " mapY=" + _padMap.Get(Actions.Y) +
				" pressed=" + pressed.Trim() + " padDown=" + padDown.Trim() + "\r\n");
		}
		catch
		{
		}
	}

	private void ReleaseAllButtons()
	{
		_kbStickUp = _kbStickDown = _kbStickLeft = _kbStickRight = false;
		_kbStick2Up = _kbStick2Down = _kbStick2Left = _kbStick2Right = false;
		_kbP2StickUp = _kbP2StickDown = _kbP2StickLeft = _kbP2StickRight = false;
		_kbP2Stick2Up = _kbP2Stick2Down = _kbP2Stick2Left = _kbP2Stick2Right = false;
		_kbAnalogX = _kbAnalogY = _kbAnalogRX = _kbAnalogRY = 0;
		_kbP2AnalogX = _kbP2AnalogY = _kbP2AnalogRX = _kbP2AnalogRY = 0;
		for (int i = 0; i < _liveButtons.Length; i++)
		{
			_liveButtons[i] = false;
			_liveButtons2[i] = false;
			_padButtons[i] = false;
			_padButtons2[i] = false;
			if (_core != null)
			{
				_core.SetButton(0, i, down: false);
				_core.SetButton(1, i, down: false);
			}
		}
	}

	private ushort ComboMask()
	{
		ushort num = 0;
		for (int i = 0; i < _frameCombo.Count; i++)
		{
			num |= (ushort)(1 << _frameCombo[i]);
		}
		return num;
	}

	private void RunOneFrame()
	{
		// NDS 联机：每帧把对端发来的无线帧排进核心（核心自己的等包路径也会回调我们）
		if (_core.NetpacketActive && !_core.NetpacketAsyncActive)
		{
			_core.PumpNetpacket();
		}
		// 帧同步：等对端也走完上一帧再开跑，让“对端上一帧的无线包”先到 socket 队列，
		// 核心里的 25ms 等包就会被大幅缩短（这就是卡顿的来源）。
		if (_ndsFrameSync != null && _ndsFrameSync.Active)
		{
			bool synced = _ndsFrameSync.Barrier(_frameIndex, _frameIndex <= 1 ? 15000 : 250, false);
			if (!synced)
			{
				_ndsSyncMisses++;
				if (_ndsSyncMisses > 120)
				{
					_ndsFrameSync.Stop();
					NdsLinkLog("frame sync off (peer timeout)");
				}
			}
			else
			{
				_ndsSyncMisses = 0;
			}
			if (_core.NetpacketActive && !_core.NetpacketAsyncActive)
			{
				_core.PumpNetpacket();
			}
		}
		ushort num = (_lastFrameInput = (_frameMode ? ComboMask() : BuildInputMask()));
		/* 正常游玩不要再每帧用 mask 覆盖核心按钮：键盘/手柄在按下/松开时已经通过
		   ApplyButton 写进核心了。这里每帧覆盖会与 UI 线程的 PollGamepad 抢写，
		   表现就是“手柄长按十字键偶尔才动一下”。只有单帧模式需要按组合 mask 驱动。 */
		if (_frameMode)
		{
			ApplyMask(num);
		}
		/* 速率诊断：每秒把 emu 帧率/绘制次数/窗口尺寸写一行（从渲染线程写，UI 卡住也能留下证据） */
		if (Environment.GetEnvironmentVariable("RETROTOOL_RATE_LOG") == "1")
		{
			_emuFrames++;
			long rateNow = Stopwatch.GetTimestamp();
			if (rateNow - _rateAt > Stopwatch.Frequency)
			{
				try
				{
					File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "rate.log"),
						DateTime.Now.ToString("HH:mm:ss.fff") + " emu=" + _emuFrames + "/s paints_delta=" + (PaintCount - _ratePaints)
						+ " window=" + ClientSize + " state=" + WindowState + " present=" + (_d3dPresenting ? "d3d9" : "gdi")
						+ " dbuf=" + (_dbufActive ? "on" : "off") + " mode=" + (_paintBufActive ? "buf" : "direct") + " bg=" + (_noBgPaint ? "off" : "on")
						+ " core=" + _coreMs.ToString("0.0") + " copy=" + _copyMs.ToString("0.0") + " blit=" + _blitMs.ToString("0.0") + " paint=" + _paintMsShown.ToString("0.0")
						+ " " + (_core != null ? _core.AnalogTrace() : "-")
						+ " padAge=" + _padAgeShown.ToString("0.0") + "/" + _padAgeMax.ToString("0.0") + "ms"
						+ " f2p=" + _f2pShown.ToString("0.0") + "/" + _f2pMax.ToString("0.0") + "ms"
						+ " freshTo=" + _freshPadTimeouts + "/" + _freshPadRequests + " padPoll=" + _padPollRate + " pollMs=" + (_padPollMsCount > 0 ? (_padPollMsSum / _padPollMsCount).ToString("0.00") : "0") + "/" + _padPollMsMax.ToString("0.0") + " audioQ=" + (_core != null ? _core.AudioQueuedMs.ToString("0") : "0") + "ms"
						+ " pok=" + (_d3dPresent != null ? _d3dPresent.PresentOk : 0) + " pfail=" + (_d3dPresent != null ? _d3dPresent.PresentFail : 0) + " perr=" + ((_d3dPresent != null && _d3dPresent.Error != null) ? _d3dPresent.Error : "-") + Environment.NewLine);
					/* 每秒结算一次输入延迟统计：padAge = 采样滞回（渲染线程开始跑帧时，手柄状态已有多旧），
					   f2p = 出帧到开始绘制（上屏延迟的一半，另一半是显示合成） */
					_padAgeShown = _padAgeCount > 0 ? _padAgeSum / _padAgeCount : 0;
					_f2pShown = _f2pCount > 0 ? _f2pSum / _f2pCount : 0;
					_padAgeMax = 0; _f2pMax = 0;
					_padAgeSum = 0; _padAgeCount = 0;
					_f2pSum = 0; _f2pCount = 0;
					_padPollRate = _padPolls - _padPollsLast;
					_padPollMsSum = 0; _padPollMsCount = 0; _padPollMsMax = 0;
					_padPollsLast = _padPolls;
				}
				catch { }
				_rateAt = rateNow; _emuFrames = 0; _ratePaints = (int)PaintCount;
			}
		}
		/* 跑帧前先要一次新鲜输入（最多等 2ms）：把手柄快照的"年龄"从平均一帧压到 ~1ms。
		   coreStart 在拿到快照之后取，这样 _coreMs 只统计 retro_run，不含等待。 */
		/* 2026-12-20 晚：NDS 联机时跳过这个“渲染线程 -> UI 线程 -> WaitOne(2ms)”往返。
		 * 11-28 用户确认稳定的那版前端没有它（输入延迟优化是之后加的）；每次最多 2ms 的随机
		 * 往返正好叠在核心 6~12ms 的 MP 等包上，把 1ms 的无线时间戳窗口搅坏 → 更多超时/整秒卡住。
		 * 联机时仍由 _timer(4ms) 在 UI 线程 PollGamepad，输入不断。 */
		if (_ndsLinkRole == 0)
		{
			RequestFreshPad(2);
		}
		long coreStart = Stopwatch.GetTimestamp();
		/* 输入延迟测量：渲染线程马上要用"最新一次轮询"的手柄快照跑这一帧，
		   记下快照已经有多旧（= 输入在采样这一步的延迟）。 */
		if (_padPollAt != 0)
		{
			double padAgeMs = (coreStart - _padPollAt) * 1000.0 / Stopwatch.Frequency;
			_padAgeSum += padAgeMs;
			_padAgeCount++;
			if (padAgeMs > _padAgeMax) _padAgeMax = padAgeMs;
		}
		_core.Run();
		_frameProducedAt = Stopwatch.GetTimestamp();
		_coreMs = (Stopwatch.GetTimestamp() - coreStart) * 1000.0 / Stopwatch.Frequency;
		_frameIndex++;
		// melonDS DS 把电池存档交给前端（retro_get_memory），这里每 5 秒落一次盘；
		// 关窗时 SaveSram 也会再写一次。
		if (_core.NetpacketSupported && _core.HasGame && Environment.TickCount - _ndsLinkLastAutoSave >= 5000)
		{
			_ndsLinkLastAutoSave = Environment.TickCount;
			try
			{
				SaveSram();
			}
			catch
			{
			}
			if (_ndsLinkRole > 0)
			{
				NdsLinkLog("run role=P" + _ndsLinkRole + " out=" + _core.NetpacketSent + " in=" + _core.NetpacketReceived +
					" link[" + ((_ndsLinkTransport == null) ? "-" : _ndsLinkTransport.Stats()) + "]");
			}
		}
		// 联机时的每秒性能采样：卡顿是“核心单帧被网络等待拖长”还是“前端重绘丢帧”，看这两个数
		if (_ndsLinkRole > 0 && _core != null && _core.NetpacketActive && Environment.GetEnvironmentVariable("RETROTOOL_NDSLINK_LOG") == "1")
		{
			DateTime now = DateTime.UtcNow;
			if (_ndsPerfAt == DateTime.MinValue)
			{
				_ndsPerfAt = now;
				_ndsPerfFrames = _core.FrameCount;
				_ndsPerfPaints = PaintCount;
				_ndsPerfSlow = _core.SlowFrames;
				_ndsPerfLongPaints = LongPaintGaps;
			}
			else if ((now - _ndsPerfAt).TotalSeconds >= 1.0)
			{
				double dt = (now - _ndsPerfAt).TotalSeconds;
				long frames = _core.FrameCount - _ndsPerfFrames;
				long paints = PaintCount - _ndsPerfPaints;
				long slow = _core.SlowFrames - _ndsPerfSlow;
				long longPaints = LongPaintGaps - _ndsPerfLongPaints;
				double maxFrame = _core.MaxFrameMs;
				double maxPaintGap = MaxPaintGapMs;
				_core.MaxFrameMs = 0.0;
				MaxPaintGapMs = 0.0;
				string audioStats = _core.AudioStats();
				long underrun = ParseAudioStat(audioStats, "underrun");
				long clicks = ParseAudioStat(audioStats, "clicks");
				long dropped = ParseAudioStat(audioStats, "dropped");
				long dUnderrun = underrun - _ndsPerfUnderrun;
				long dClicks = clicks - _ndsPerfClicks;
				long dDropped = dropped - _ndsPerfDropped;
				_ndsPerfUnderrun = underrun;
				_ndsPerfClicks = clicks;
				_ndsPerfDropped = dropped;
				NdsLinkLog(string.Format(
					"perf role=P{0} fps={1:0.0} paint={2:0.0} maxFrame={3:0.0}ms slow+={4} paintGapMax={5:0.0}ms longPaints={6} audio_underrun+={7} clicks+={8} dropped+={9}",
					_ndsLinkRole, frames / dt, paints / dt, maxFrame, slow, maxPaintGap, longPaints,
					dUnderrun, dClicks, dDropped));
				NdsLinkLog(string.Format("link role=P{0} np_out={1} np_in={2} [{3}]",
					_ndsLinkRole, _core.NetpacketSent, _core.NetpacketReceived,
					(_ndsLinkTransport == null) ? "n/a" : _ndsLinkTransport.Stats()));
				_ndsPerfAt = now;
				_ndsPerfFrames = _core.FrameCount;
				_ndsPerfPaints = PaintCount;
				_ndsPerfSlow = _core.SlowFrames;
				_ndsPerfLongPaints = LongPaintGaps;
			}
		}
		if (_threeDsLinkRole > 0 && _core != null && _core.HasGame)
		{
			DateTime now3 = DateTime.UtcNow;
			if (_threeDsPerfAt == DateTime.MinValue)
			{
				_threeDsPerfAt = now3;
				_threeDsPerfFrames = _core.FrameCount;
				_threeDsPerfSlow = _core.SlowFrames;
				ulong tx0, rx0; int role0, memberState0;
				_core.GetThreeDsLocalLinkStats(out tx0, out rx0, out role0, out memberState0);
				_threeDsPerfTx = tx0;
				_threeDsPerfRx = rx0;
			}
			else if ((now3 - _threeDsPerfAt).TotalSeconds >= 1.0)
			{
				double dt3 = (now3 - _threeDsPerfAt).TotalSeconds;
				long frames3 = _core.FrameCount - _threeDsPerfFrames;
				long slow3 = _core.SlowFrames - _threeDsPerfSlow;
				ulong tx3, rx3; int role3, memberState3;
				_core.GetThreeDsLocalLinkStats(out tx3, out rx3, out role3, out memberState3);
				ulong dtx3 = tx3 >= _threeDsPerfTx ? tx3 - _threeDsPerfTx : 0;
				ulong drx3 = rx3 >= _threeDsPerfRx ? rx3 - _threeDsPerfRx : 0;
				ThreeDsLinkLog(string.Format(
					"perf role=P{0} fps={1:0.0} maxFrame={2:0.0}ms slow+={3} uds_tx+={4} uds_rx+={5} total_tx={6} total_rx={7} member={8} coreRole={9}",
					_threeDsLinkRole, frames3 / dt3, _core.MaxFrameMs, slow3, dtx3, drx3, tx3, rx3, memberState3, role3));
				_threeDsPerfAt = now3;
				_threeDsPerfFrames = _core.FrameCount;
				_threeDsPerfSlow = _core.SlowFrames;
				_threeDsPerfTx = tx3;
				_threeDsPerfRx = rx3;
			}
		}
		if (_frameMode)
		{
			_frameCombo.Clear();
		}
		lock (_rewindLock)
		{
			_inputHistory[(int)(_frameIndex % 7800)] = num;
			if (Platforms.SupportsRewind(_platform))
			{
				int every = Platforms.RewindSnapshotIntervalFrames(_platform);
				if (_frameIndex % every == 0)
				{
					AddSnapshotLocked();
				}
			}
		}
		if (_plogOn)
		{
			LogPerf();
		}
	}

	/// <summary>
	/// RETROTOOL_PERF_LOG=1 时每秒写一行到 notes\perf.log：
	/// 核心 fps、重绘 fps、核心单帧最长、重绘间隔最长、音频欠载/爆音增量、倒带快照数、内存、客户区尺寸。
	/// </summary>
	private void LogPerf()
	{
		if (_core == null || !_core.HasGame) return;
		DateTime now = DateTime.UtcNow;
		if (_plogAt == DateTime.MinValue)
		{
			_plogAt = now;
			_plogFrames = _core.FrameCount;
			_plogPaints = PaintCount;
			_plogSlow = _core.SlowFrames;
			_plogLongPaints = LongPaintGaps;
			return;
		}
		double dt = (now - _plogAt).TotalSeconds;
		if (dt < 1.0) return;
		long frames = _core.FrameCount - _plogFrames;
		long paints = PaintCount - _plogPaints;
		long slow = _core.SlowFrames - _plogSlow;
		long longPaints = LongPaintGaps - _plogLongPaints;
		double maxFrame = _core.MaxFrameMs;
		double maxPaintGap = MaxPaintGapMs;
		_core.MaxFrameMs = 0.0;
		MaxPaintGapMs = 0.0;
		string audioStats = _core.AudioStats();
		long underrun = ParseAudioStat(audioStats, "underrun");
		long clicks = ParseAudioStat(audioStats, "clicks");
		long dropped = ParseAudioStat(audioStats, "dropped");
		long dUnderrun = underrun - _plogUnderrun;
		long dClicks = clicks - _plogClicks;
		long dDropped = dropped - _plogDropped;
		_plogUnderrun = underrun;
		_plogClicks = clicks;
		_plogDropped = dropped;
		int snaps = 0;
		lock (_rewindLock) { snaps = _snapshots.Count; }
		string line = string.Format(
			"{0:HH:mm:ss} platform={1} fps={2:0.0} paint={3:0.0} maxFrame={4:0.0} slow+={5} maxPaintGap={6:0.0} longPaints+={7} audio[underrun+{8} clicks+{9} dropped+{10}] snaps={11} rw={16} q={17} mem={12}MB client={13}x{14} scale={15}",
			DateTime.Now, Platforms.Name(_platform), frames / dt, paints / dt, maxFrame, slow, maxPaintGap,
			longPaints, dUnderrun, dClicks, dDropped, snaps, Environment.WorkingSet / (1024 * 1024),
			ClientSize.Width, ClientSize.Height, _scaleMode,
			_rewindEnabled ? "On/" + _rewindSeconds + "s" : "Off", _rawRewind.Count);
		try
		{
			string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "perf.log");
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.AppendAllText(path, line + "\r\n", Encoding.UTF8);
		}
		catch
		{
		}
		_plogAt = now;
		_plogFrames = _core.FrameCount;
		_plogPaints = PaintCount;
		_plogSlow = _core.SlowFrames;
		_plogLongPaints = LongPaintGaps;
	}

	private void ResetRewindHistory(bool resetFrame)
	{
		lock (_emuLock)
		{
			lock (_rewindLock)
			{
				if (resetFrame)
				{
					_frameIndex = 0L;
				}
				_lastFrameInput = 0;
				ReleaseFastRewindSnapshots();
				_snapshots.Clear();
				RawRewindSnapshot ignored;
				while (_rawRewind.TryDequeue(out ignored)) { if (ignored.Fast) ReturnFastRewindBuffer(ignored.Data); }
				_inputHistory = new ushort[7800];
				if (_core != null && _core.HasGame && _core.SupportsFastDelta) _core.DeltaReset();
				AddSnapshotLocked();
			}
		}
	}

	private void ClearRewindHistory()
	{
		lock (_rewindLock)
		{
			ReleaseFastRewindSnapshots();
			_snapshots.Clear();
			RawRewindSnapshot ignored;
			while (_rawRewind.TryDequeue(out ignored)) { if (ignored.Fast) ReturnFastRewindBuffer(ignored.Data); }
			_inputHistory = new ushort[7800];
			_frameIndex = 0L;
			if (_core != null && _core.HasGame && _core.SupportsFastDelta) _core.DeltaReset();
			for (int i = 0; i < _dcRewindBuffers.Length; i++) _dcRewindBuffers[i] = null;
		}
	}

	private void AddSnapshotLocked()
	{
		if (_core == null || !_core.HasGame || !_rewindEnabled || !Platforms.SupportsRewind(_platform) || RewindBlockedByLink() || (_snapshots.Count > 0 && _snapshots[_snapshots.Count - 1].Frame == _frameIndex))
		{
			return;
		}
		byte[] array;
		int arrayLength = -1;
		bool fastSnapshot = false;
		if (_platform == RetroPlatform.ThreeDS)
		{
			/* 3DS 普通 serialize 约 550 ms/次；只用 ttrewind 改造核心的稀疏内存快照（约 15 ms）。
			   没有该导出的旧核心：不做周期快照，保证游戏不卡顿（即时存档仍照常可用）。 */
			if (!_core.SupportsFastState)
			{
				return;
			}
			bool useDelta = _core.SupportsFastDelta;
			/* 3DS 快照约 24 MB/张（未压缩，避免后台 Deflate 占 CPU 和托管堆 GC）；
			   存满历史后直接复用最旧那张的缓冲，稳态下不再分配新数组。 */
			int snapEvery = Platforms.RewindSnapshotIntervalFrames(_platform);
			int maxSnaps = Math.Max(1, (_rewindSeconds * 60 + snapEvery - 1) / snapEvery + 1);
			while (_snapshots.Count >= maxSnaps)
			{
				RewindSnapshot oldest = _snapshots[0];
				_snapshots.RemoveAt(0);
				if (oldest.Fast) ReturnFastRewindBuffer(oldest.Data);
			}
			long wrote0 = Stopwatch.GetTimestamp();
			byte[] buf = TakeFastRewindBuffer();
			int fastMs;
			int len;
			bool ok = useDelta ? TrySerializeFastDeltaInto(buf, out len, out fastMs) : TrySerializeFastInto(buf, out len, out fastMs);
			if (!ok && len > buf.Length)
			{
				/* 游戏进入赛道后客户内存非零页会从 ~19 MB 涨到 ~45 MB，超过 28 MB 初始缓冲。
				   此时把最小缓冲档提高一次，并丢掉池里所有更小的缓冲，避免每秒都回落到旧小缓冲、
				   又重新 new 50 MB（那会每秒触发 LOH GC，声音和画面都卡）。 */
				_fastRewindMinBytes = Math.Max(_fastRewindMinBytes, len + 4 * 1024 * 1024);
				lock (_fastRewindPoolLock)
				{
					_fastRewindFree.RemoveAll(delegate(byte[] b) { return b.Length < _fastRewindMinBytes; });
				}
				buf = new byte[_fastRewindMinBytes];
				ok = useDelta ? TrySerializeFastDeltaInto(buf, out len, out fastMs) : TrySerializeFastInto(buf, out len, out fastMs);
			}
			if (!ok)
			{
				ReturnFastRewindBuffer(buf);
				return;
			}
			array = buf;
			arrayLength = len;
			fastSnapshot = true;
			SnapLog(string.Format("fast3ds delta={7} ms={0} size={1} total={2:0.0}ms mem={3}MB pool={4} snaps={5} cap={6}MB",
				fastMs, arrayLength,
				(Stopwatch.GetTimestamp() - wrote0) * 1000.0 / Stopwatch.Frequency,
				Environment.WorkingSet / (1024 * 1024), _fastRewindFree.Count, _snapshots.Count,
				buf.Length / (1024 * 1024), useDelta ? 1 : 0));
			_snapshots.Add(new RewindSnapshot { Frame = _frameIndex, Data = array, Fast = true, FastDelta = useDelta, Length = arrayLength });
			return;
		}
		else if (_platform == RetroPlatform.Dreamcast || _platform == RetroPlatform.X68000)
		{
			int slot = PickDcRewindBufferSlow();
			if (slot < 0) return;
			long wrote0 = Stopwatch.GetTimestamp();
			array = _core.SerializeInto(_dcRewindBuffers[slot]);
			arrayLength = array == null ? -1 : array.Length;
			_dcRewindBuffers[slot] = array;
			SnapLog(string.Format("serialize slot={0} n={1} b0={2} b1={3} q={4} took={5:0.0}ms mem={6}MB",
				slot, array == null ? -1 : array.Length,
				_dcRewindBuffers[0] == null ? -1 : _dcRewindBuffers[0].Length,
				_dcRewindBuffers[1] == null ? -1 : _dcRewindBuffers[1].Length,
				_rawRewind.Count, (Stopwatch.GetTimestamp() - wrote0) * 1000.0 / Stopwatch.Frequency,
				Environment.WorkingSet / (1024 * 1024)));
		}
		else
		{
			array = _core.Serialize();
			arrayLength = array == null ? -1 : array.Length;
		}
		if (array == null)
		{
			return;
		}
		if (_platform == RetroPlatform.PS || _platform == RetroPlatform.SS ||
			_platform == RetroPlatform.Dreamcast || _platform == RetroPlatform.X68000 ||
			_platform == RetroPlatform.NDS ||
			_platform == RetroPlatform.PSP || _platform == RetroPlatform.ThreeDo)
		{
			/* 大状态机种：序列化留在渲染线程，压缩交给后台；队列最多留 N 份，防止压缩跟不上时吃内存。
			   DC（Flycast）状态 36 MB、serialize 约 19 ms、Deflate 约 157 ms——压缩必须离开渲染线程，
			   否则每 12 帧一次 180 ms 停顿（实测 33fps / 每秒 3 次 180ms 长帧）。 */
			RawRewindSnapshot dropped;
			int cap = _platform == RetroPlatform.PSP ? 1 :
				((_platform == RetroPlatform.ThreeDS || _platform == RetroPlatform.Dreamcast) ? 2 : 3);
			while (_rawRewind.Count >= cap)
			{
				if (_rawRewind.TryDequeue(out dropped) && dropped.Fast) ReturnFastRewindBuffer(dropped.Data);
			}
			_rawRewind.Enqueue(new RawRewindSnapshot { Frame = _frameIndex, Data = array, Fast = fastSnapshot, Length = arrayLength });
			EnsureRewindWorker();
			return;
		}
		byte[] array2 = Compress(array);
		if (array2 != null)
		{
			RewindSnapshot rewindSnapshot = new RewindSnapshot();
			rewindSnapshot.Frame = _frameIndex;
			rewindSnapshot.Data = array2;
			_snapshots.Add(rewindSnapshot);
			int max = Math.Max(1, _rewindSeconds * Platforms.RewindRate(_platform));
			while (_snapshots.Count > max)
			{
				_snapshots.RemoveAt(0);
			}
		}
	}

	/// <summary>
	/// 挑一块没被后台压缩线程占用的 DC 状态缓冲区（两块都忙说明压缩跟不上，本次跳过快照）。
	/// 必须持有 _rewindLock 调用（AddSnapshotLocked 内）。
	/// </summary>
	private int PickDcRewindBufferSlow()
	{
		for (int i = 0; i < _dcRewindBuffers.Length; i++)
		{
			byte[] b = _dcRewindBuffers[i];
			bool busy = false;
			foreach (RawRewindSnapshot s in _rawRewind)
			{
				if (ReferenceEquals(s.Data, b)) { busy = true; break; }
			}
			if (!busy) return i;
		}
		return -1;
	}

	/// <summary>倒带快照诊断（RETROTOOL_SNAP_LOG=1）：记录每次 serialize/压缩的大小、耗时与内存。</summary>
	private void SnapLog(string message)
	{
		if (Environment.GetEnvironmentVariable("RETROTOOL_SNAP_LOG") != "1") return;
		try
		{
			string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "dc-snap.log");
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + "\r\n", Encoding.UTF8);
		}
		catch { }
	}

	private void EnsureRewindWorker()
	{		if (_rewindWorker != null) return;
		_rewindWorker = new Thread(RewindWorkerLoop);
		_rewindWorker.IsBackground = true;
		_rewindWorker.Name = "PS1-rewind-compress";
		_rewindWorker.Start();
	}

	private byte[] TakeFastRewindBuffer()
	{
		lock (_fastRewindPoolLock)
		{
			int best = -1;
			for (int i = 0; i < _fastRewindFree.Count; i++)
			{
				if (_fastRewindFree[i].Length < _fastRewindMinBytes) continue;
				if (best < 0 || _fastRewindFree[i].Length > _fastRewindFree[best].Length) best = i;
			}
			if (best >= 0)
			{
				byte[] b = _fastRewindFree[best];
				_fastRewindFree.RemoveAt(best);
				return b;
			}
		}
		return new byte[_fastRewindMinBytes];
	}

	private void ReturnFastRewindBuffer(byte[] buffer)
	{
		if (buffer == null) return;
		if (buffer.Length < _fastRewindMinBytes) return;
		lock (_fastRewindPoolLock)
		{
			if (_fastRewindFree.Count < 6) _fastRewindFree.Add(buffer);
		}
	}

	private void ReleaseFastRewindSnapshots()
	{
		for (int i = 0; i < _snapshots.Count; i++)
		{
			if (_snapshots[i].Fast) ReturnFastRewindBuffer(_snapshots[i].Data);
		}
	}

	private bool TrySerializeFastInto(byte[] buffer, out int length, out int ms)
	{
		length = 0;
		ms = 0;
		GCHandle handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
		try
		{
			return _core.SerializeFastInto(handle.AddrOfPinnedObject(), buffer.Length, out length, out ms);
		}
		finally
		{
			handle.Free();
		}
	}

	private bool TrySerializeFastDeltaInto(byte[] buffer, out int length, out int ms)
	{
		length = 0;
		ms = 0;
		GCHandle handle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
		try
		{
			return _core.SerializeFastDeltaInto(handle.AddrOfPinnedObject(), buffer.Length, out length, out ms);
		}
		finally
		{
			handle.Free();
		}
	}

	private void RewindWorkerLoop()
	{
		while (!IsDisposed)
		{
			RawRewindSnapshot raw;
			if (!_rawRewind.TryDequeue(out raw))
			{
				Thread.Sleep(20);
				continue;
			}
			int rawLength = raw.Length > 0 ? raw.Length : raw.Data.Length;
			byte[] packed = Compress(raw.Data, rawLength);
			if (raw.Fast) ReturnFastRewindBuffer(raw.Data);
			if (packed == null) continue;
			SnapLog(string.Format("packed raw={0} packed={1} mem={2}MB",
				rawLength, packed.Length, Environment.WorkingSet / (1024 * 1024)));
			lock (_rewindLock)
			{
				if (!_rewindEnabled || RewindBlockedByLink()) continue;
				_snapshots.Add(new RewindSnapshot { Frame = raw.Frame, Data = packed, Fast = raw.Fast, Length = packed.Length });
				int max = Math.Max(1, _rewindSeconds * Platforms.RewindRate(_platform));
				while (_snapshots.Count > max) _snapshots.RemoveAt(0);
			}
		}
	}

	private static byte[] Compress(byte[] data)
	{
		return Compress(data, data.Length);
	}

	private static byte[] Compress(byte[] data, int length)
	{
		try
		{
			using MemoryStream memoryStream = new MemoryStream();
			using (DeflateStream deflateStream = new DeflateStream(memoryStream, CompressionMode.Compress, leaveOpen: true))
			{
				deflateStream.Write(data, 0, length);
			}
			return memoryStream.ToArray();
		}
		catch
		{
			return null;
		}
	}

	private static byte[] Decompress(byte[] data)
	{
		try
		{
			using MemoryStream stream = new MemoryStream(data);
			using DeflateStream deflateStream = new DeflateStream(stream, CompressionMode.Decompress);
			using MemoryStream memoryStream = new MemoryStream();
			byte[] array = new byte[16384];
			int count;
			while ((count = deflateStream.Read(array, 0, array.Length)) > 0)
			{
				memoryStream.Write(array, 0, count);
			}
			return memoryStream.ToArray();
		}
		catch
		{
			return null;
		}
	}

	private bool RewindTo(long target)
	{
		if (_core == null || !HasGame || target < 0)
		{
			return false;
		}
		bool flag = false;
		try
		{
			/* 状态恢复 + 补跑必须和 retro_run 同线程：Flycast/PPSSPP 的 unserialize 会碰 GL，
			   UI 线程直接调会 0xC0000005。暂停时渲染线程也会执行投递过来的请求。 */
			RunOnEmuThread(delegate
			{
				lock (_rewindLock)
				{
					/* 3DS 反转增量快照：先把当前实时状态补存为一张 delta（shadow 同步到当前），
					   再从最新往回应用旧页直到目标快照，最后加载目标的归档。 */
					bool deltaReady = _platform == RetroPlatform.ThreeDS && _core.SupportsFastDelta;
					if (deltaReady)
					{
						AddSnapshotLocked();
						if (_snapshots.Count == 0 || _snapshots[_snapshots.Count - 1].Frame != _frameIndex)
						{
							return;
						}
					}
					int rewindIndex = -1;
					for (int num = _snapshots.Count - 1; num >= 0; num--)
					{
						if (_snapshots[num].Frame <= target)
						{
							rewindIndex = num;
							break;
						}
					}
					if (rewindIndex < 0)
					{
						return;
					}
					RewindSnapshot rewindSnapshot = _snapshots[rewindIndex];
					bool restored;
					if (rewindSnapshot.FastDelta)
					{
						int reverseCount = _snapshots.Count - rewindIndex - 1;
						byte[][] reverseBlobs = new byte[reverseCount][];
						int[] reverseLengths = new int[reverseCount];
						for (int i = 0; i < reverseCount; i++)
						{
							RewindSnapshot newer = _snapshots[rewindIndex + 1 + i];
							if (!newer.FastDelta) return;
							reverseBlobs[i] = newer.Data;
							reverseLengths[i] = newer.Length > 0 ? newer.Length : newer.Data.Length;
						}
						restored = _core.RestoreFastDelta(rewindSnapshot.Data,
							rewindSnapshot.Length > 0 ? rewindSnapshot.Length : rewindSnapshot.Data.Length,
							reverseBlobs, reverseLengths);
					}
					else
					{
						byte[] array = rewindSnapshot.Fast ? rewindSnapshot.Data : Decompress(rewindSnapshot.Data);
						restored = array != null && (rewindSnapshot.Fast
							? _core.UnserializeFast(array, rewindSnapshot.Length > 0 ? rewindSnapshot.Length : array.Length)
							: _core.Unserialize(array));
					}
					if (!restored)
					{
						return;
					}
					_frameIndex = rewindSnapshot.Frame;
					ushort lastFrameInput = 0;
					for (long num2 = rewindSnapshot.Frame + 1; num2 <= target; num2++)
					{
						ushort num3 = _inputHistory[(int)(num2 % 7800)];
						ApplyMask(num3);
						_core.Run();
						_frameIndex = num2;
						lastFrameInput = num3;
					}
					_lastFrameInput = lastFrameInput;
					for (int r = _snapshots.Count - 1; r >= 0; r--)
					{
						if (_snapshots[r].Frame > target)
						{
							if (_snapshots[r].Fast) ReturnFastRewindBuffer(_snapshots[r].Data);
							_snapshots.RemoveAt(r);
						}
					}
					flag = true;
				}
			});
		}
		catch
		{
			return false;
		}
		if (flag)
		{
			ApplyLiveButtons();
		}
		return flag;
	}

	private void StepFrame()
	{
		if (HasGame)
		{
			_frameMode = true;
			_paused = true;
			_pacingReset = true;
			UpdateAudioMute();
			lock (_emuLock)
			{
				RunOneFrame();
			}
			UpdateSpeedMenu();
			UpdateTitle();
			Invalidate();
		}
	}

	private void StepBackFrame()
	{
		if (HasGame)
		{
			_frameCombo.Clear();
			_frameMode = true;
			_paused = true;
			_pacingReset = true;
			UpdateAudioMute();
			if (!RewindTo(_frameIndex - 1))
			{
				ShowTitleInfo("已经到倒带范围的最前面");
			}
			UpdateSpeedMenu();
			UpdateTitle();
			Invalidate();
		}
	}

	/// <summary>按当前机种应用倒带开关/时长（快照每 12 帧一张 ≈ 5 张/秒）。</summary>
	private void ApplyTheme()
	{
		ThemeManager.Apply(this, _theme, ThemeManager.AccentFor(PlatformRegistry.TabIdFor(_platform)));
		if (_menu != null)
		{
			if (string.Equals(_theme, "dark", StringComparison.OrdinalIgnoreCase))
			{
				_menu.Renderer = new ToolStripSystemRenderer();
				_menu.BackColor = Color.FromArgb(48, 51, 56);
				_menu.ForeColor = Color.FromArgb(235, 236, 238);
			}
			else
			{
				_menu.Renderer = new ToolStripProfessionalRenderer();
				_menu.BackColor = SystemColors.Control;
				_menu.ForeColor = SystemColors.ControlText;
			}
		}
	}
	private void ApplyRewindFor(RetroPlatform platform)
	{
		string id = PlatformRegistry.TabIdFor(platform);
		/* 默认开：TryGetValue 找不到键时会把 out 参数写成 default(bool)=false，
		   不能直接 out 到 on/sec（旧写法会让所有没存过设置的机种倒带被静默关掉）。 */
		bool on = true; int sec = 10;
		bool savedOn;
		if (_rewindOn.TryGetValue(id, out savedOn)) on = savedOn;
		int savedSec;
		if (_rewindSec.TryGetValue(id, out savedSec)) sec = savedSec;
		if (sec != 5 && sec != 10 && sec != 30 && sec != 60) sec = 10;
		_rewindEnabled = on;
		_rewindSeconds = sec;
		if (LocalLinkActive())
		{
			DisableRewindForLink();
		}
	}
	/// <summary>当前窗口是否处于任一本地联机会话：GBA 联机线 / NDS 或 3DS 本地无线。</summary>
	private bool LocalLinkActive()
	{
		if (_platform == RetroPlatform.GBA && _linkMode != LinkMode.Off) return true;
		if (_platform == RetroPlatform.NDS && _ndsLinkRole > 0) return true;
		if (_platform == RetroPlatform.ThreeDS && _threeDsLinkRole > 0) return true;
		return false;
	}
	/// <summary>联机模式下禁用倒带：GBA 联机线 / NDS、3DS 本地无线；原生双手柄机种不受影响。</summary>
	private bool RewindBlockedByLink()
	{
		if (Platforms.IsNativeTwoPlayer(_platform)) return false;
		return LocalLinkActive();
	}
	/// <summary>
	/// 联机开启时自动、持久地关掉倒带：关当前机种开关、停止倒带状态、释放快照/压缩队列。
	/// 不碰用户的其它机种设置；联机结束后保持关闭，用户要倒带时再手动打开。
	/// </summary>
	private void DisableRewindForLink()
	{
		_rewindEnabled = false;
		string id = PlatformRegistry.TabIdFor(_platform);
		if (!string.IsNullOrEmpty(id)) _rewindOn[id] = false;
		_rewindHeld = false;
		_rewindPause = false;
		_rewinding = false;
		_rewindOriginalState = null;
		_rewindOriginalFast = false;
		lock (_rewindLock)
		{
			ReleaseFastRewindSnapshots();
			_snapshots.Clear();
			RawRewindSnapshot dropped;
			while (_rawRewind.TryDequeue(out dropped))
			{
				if (dropped.Fast) ReturnFastRewindBuffer(dropped.Data);
			}
		}
	}
	private void StepRewindPause(int direction)
	{
		if (!_rewindPause || !HasGame)
		{
			return;
		}
		int step = Platforms.RewindStepFrames(_platform);
		long target = _frameIndex + (direction < 0 ? -step : step);
		ShowTitleInfo("倒带步长 " + step + " 帧");
		if (target < 0 || !RewindTo(target))
		{
			ShowTitleInfo(direction < 0 ? "已经到倒带范围的最前面" : "已经到倒带范围的最后面");
			return;
		}
		_paused = true;
		_rewinding = false;
		UpdateTitle();
		Invalidate();
	}
	private void StartRewind()
	{
		if (!HasGame || _rewindHeld || _rewindPause)
		{
			return;
		}
		if (!Platforms.SupportsRewind(_platform))
		{
			ShowTitleInfo("这个机种暂不支持倒带（状态太大或保存太慢）");
			return;
		}
		if (_linkMode != LinkMode.Off || RewindBlockedByLink())
		{
			ShowTitleInfo("联机中已禁用倒带");
			return;
		}
		_frameCombo.Clear();
		_pausedBeforeRewind = _paused;
		_rewindSpeedBefore = _speed;
		_rewindFastForwardBefore = _fastForward;
		_paused = true;
		_rewindStartFrame = _frameIndex;
		_rewindPressAt = Stopwatch.GetTimestamp();
		_rewindAccum = 0;
		_rewindOriginalState = null;
		_rewindOriginalFast = false;
		if (_core != null && _core.HasGame)
		{
			try
			{
				if (_platform == RetroPlatform.ThreeDS && _core.SupportsFastState)
				{
					int fastMs = 0;
					RunOnEmuThread(delegate { _rewindOriginalState = _core.SerializeFast(out fastMs); });
					_rewindOriginalFast = _rewindOriginalState != null;
				}
				else
				{
					_rewindOriginalState = SerializeForState();
				}
			}
			catch { _rewindOriginalState = null; }
		}
		_rewindHeld = true;
		_rewinding = true;
		_rewindPause = false;
		_lastRewindTick = 0L;
		_core.FlushAudio();
		UpdateAudioMute();
		UpdateTitle();
		Invalidate();
		if (!RewindTo(_frameIndex - Platforms.RewindStepFrames(_platform)))
		{
			ShowTitleInfo("已经到倒带范围的最前面");
		}
	}

	private void StopRewind()
	{
		if (!_rewindHeld) return;
		_rewindHeld = false;
		_rewinding = false;
		_rewindPause = true;
		_paused = true;
		_rewindAccum = 0;
		_pacingReset = true;
		UpdateAudioMute();
		UpdateTitle();
		Invalidate();
	}

	private void FinishRewindResume()
	{
		if (!_rewindPause) return;
		_rewindPause = false;
		_rewindHeld = false;
		_rewinding = false;
		_rewindOriginalState = null;
		_rewindOriginalFast = false;
		_rewindAccum = 0;
		_fastForward = _rewindFastForwardBefore;
		_speed = _rewindSpeedBefore;
		_paused = false;
		_pacingReset = true;
		UpdateAudioMute();
		UpdateTitle();
		Invalidate();
	}

	private void CancelRewind()
	{
		if (!_rewindPause) return;
		byte[] original = _rewindOriginalState;
		long startFrame = _rewindStartFrame;
		if (original != null && _core != null)
		{
			try
			{
				RunOnEmuThread(delegate
				{
					if (_rewindOriginalFast) _core.UnserializeFast(original);
					else _core.Unserialize(original);
					_frameIndex = startFrame;
					ApplyLiveButtons();
				});
			}
			catch { }
		}
		/* 撤销倒带回到起点：全量快速状态已恢复，但 delta shadow 还停在被撤销的时间线，
		   且 _snapshots 已截断；重置增量链并补一张当前状态快照（旧历史丢弃，这是 ESC 取消的边界）。 */
		if (_core != null && _platform == RetroPlatform.ThreeDS && _core.SupportsFastDelta)
		{
			ResetRewindHistory(false);
		}
		_rewindPause = false;
		_rewindHeld = false;
		_rewinding = false;
		_rewindOriginalState = null;
		_rewindOriginalFast = false;
		_rewindAccum = 0;
		_fastForward = _rewindFastForwardBefore;
		_speed = _rewindSpeedBefore;
		_paused = _pausedBeforeRewind;
		_pacingReset = true;
		UpdateAudioMute();
		UpdateTitle();
		Invalidate();
	}

	private bool TryInjectRewindResumeKey(Keys keyCode)
	{
		bool injected = false;
		if (HandleStickKey(keyCode, true, 0))
		{
			injected = true;
		}
		else
		{
			string tabId = PlatformRegistry.TabIdFor(_platform);
			int id = _keys == null ? -1 : _keys.LibretroIdFor(keyCode, tabId);
			if (id >= 0)
			{
				PressButton(0, id, true);
				injected = true;
			}
			else if (HandleStickKey(keyCode, true, 1))
			{
				injected = true;
			}
			else if (_keys2 != null)
			{
				int id2 = _keys2.LibretroIdFor(keyCode, tabId);
				if (id2 >= 0)
				{
					PressButton(1, id2, true);
					injected = true;
				}
			}
		}
		// 先把按键写进核心输入，再放开 _paused；这样恢复后的第一帧就带着这个方向。
		if (injected) FinishRewindResume();
		return injected;
	}

	private void RewindTick()
	{
		if (!_rewindHeld) return;
		long now = Stopwatch.GetTimestamp();
		double held = (now - _rewindPressAt) / (double)Stopwatch.Frequency;
		if (held < 0.18) return; // 点按：StartRewind 已经倒了一帧，不继续
		if (_lastRewindTick == 0L)
		{
			_lastRewindTick = now;
			return;
		}
		double dt = (now - _lastRewindTick) / (double)Stopwatch.Frequency;
		if (dt <= 0) return;
		_lastRewindTick = now;
		// 从 5 帧/秒平滑加速到 120 帧/秒；逐帧点按仍然由 StartRewind 负责。
		int step = Platforms.RewindStepFrames(_platform);
		double rate = Math.Min(120.0, 5.0 + (held - 0.18) * 70.0);
		_rewindAccum += (rate / step) * dt;
		int steps = 0;
		while (_rewindAccum >= 1.0 && steps < 4)
		{
			if (!RewindTo(_frameIndex - step))
			{
				_rewindAccum = 0;
				StopRewind();
				ShowTitleInfo("已经到倒带范围的最前面");
				return;
			}
			_rewindAccum -= 1.0;
			steps++;
		}
		if (steps > 0)
		{
			UpdateTitle();
			Invalidate();
		}
	}
	private void ToggleFullscreen()
	{
		_fullscreen = !_fullscreen;
		if (_fullscreen)
		{
			base.Padding = new Padding(0);
			base.FormBorderStyle = FormBorderStyle.None;
			base.WindowState = FormWindowState.Maximized;
			if (_menu != null)
			{
				_menu.Visible = false;
			}
		}
		else
		{
			base.FormBorderStyle = FormBorderStyle.Sizable;
			base.WindowState = FormWindowState.Normal;
			if (_menu != null)
			{
				_menu.Visible = true;
			}
			UpdatePlayerButton();
		}
	}

	private void UpdateTitle()
	{
		string text;
		if (!HasGame)
		{
			text = (_platform == RetroPlatform.None) ? "RetroTool（默认模式）" : ("RetroTool (" + Platforms.Name(_platform) + ")");
		}
		else
		{
			string text2 = (_frameMode ? "  [逐帧]" : ((Math.Abs(_speed - 1f) > 0.001f) ? ("  [" + (int)Math.Round(_speed * 100f) + "%]") : ""));
			string text3 = ((_paused && !_frameMode) ? "  [暂停]" : "");
			string text4 = "";
			if (_linkMode != LinkMode.Off)
			{
				text4 = ((_linkMode == LinkMode.Host) ? ("  [联机:主机 " + _linkPort + "]") : ("  [联机:加入 " + _linkAddress + ":" + _linkPort + "]"));
			}
			if (_ndsLinkRole > 0)
			{
				text4 += "  [NDS 联机：P" + _ndsLinkRole + "]";
			}
			if (_threeDsLinkRole > 0)
			{
				text4 += "  [3DS 联机：P" + _threeDsLinkRole + "]";
			}
			text = $"{_gameName} [{Platforms.Name(_platform)}]  -  槽位 {_slot}/{SlotCapacity}  [{ScaleModeLabel(_scaleMode)}]{text2}{text3}{text4}";
		}
		if (!string.IsNullOrEmpty(_titleInfo))
		{
			text = text + "  |  " + _titleInfo;
		}
		if (HasGame && !string.IsNullOrEmpty(_firmwareWarnSuffix))
		{
			text = text + _firmwareWarnSuffix;
		}
		Text = text;
	}

	private void ShowTitleInfo(string info)
	{
		_titleInfo = info;
		UpdateTitle();
		if (_titleTimer != null)
		{
			_titleTimer.Stop();
			_titleTimer.Start();
		}
	}

	private void RunOnEmuThread(Action action)
	{
		if (_core == null)
		{
			action();
			return;
		}
		if (!_core.HwRenderRequested && !LoadsCoreOnEmuThread(_platform))
		{
			lock (_emuLock)
			{
				action();
			}
			return;
		}
		lock (_emuReqLock)
		{
			_emuReq = action;
			_emuReqError = null;
			_emuReqDone.Reset();
		}
		if (!_emuReqDone.Wait(10000))
		{
			lock (_emuReqLock)
			{
				_emuReq = null;
			}
			throw new TimeoutException("模拟线程 10 秒没有响应（即时存档/读档已取消）");
		}
		Exception ex;
		lock (_emuReqLock)
		{
			ex = _emuReqError;
			_emuReqError = null;
			_emuReq = null;
		}
		if (ex != null)
		{
			throw ex;
		}
	}

	/// <summary>渲染线程每帧在 _emuLock 内调用；执行 UI 线程投递的状态操作。</summary>
	private void ProcessEmuRequest()
	{
		Action request;
		lock (_emuReqLock)
		{
			request = _emuReq;
		}
		if (request == null)
		{
			return;
		}
		try
		{
			request();
		}
		catch (Exception ex)
		{
			lock (_emuReqLock)
			{
				_emuReqError = ex;
			}
		}
		finally
		{
			lock (_emuReqLock)
			{
				_emuReq = null;
			}
			_emuReqDone.Set();
		}
	}

	private byte[] SerializeForState()
	{
		byte[] data = null;
		RunOnEmuThread(delegate { data = _core.Serialize(); });
		return data;
	}

	private bool UnserializeForState(byte[] data)
	{
		bool ok = false;
		RunOnEmuThread(delegate { ok = _core.Unserialize(data); });
		return ok;
	}

	/// <summary>PSP 的 retro_serialize_size 也会碰 GPU/GL，必须和 serialize 一样在渲染线程问。</summary>
	private long SerializeSizeForState()
	{
		long n = 0;
		RunOnEmuThread(delegate { n = _core.SerializeSize; });
		return n;
	}

	/* ================== PSV 即时存档手动验收：画面留底 + 像素差异报告 ==================
	   为什么需要：真实游戏要靠触摸进入，自动化到不了存档点，所以由用户手动存读档；
	   但"画面是否真的回到了存档点"肉眼判断不可靠。这里在存/读那一刻各抓一帧存成 PNG，
	   并算出差异像素数与平均差，事后可以客观核对。
	   输出：notes\state-test\*.png 与 notes\state-test.log */
	private readonly System.Collections.Generic.Dictionary<int, string> _stateTestSaveBySlot =
		new System.Collections.Generic.Dictionary<int, string>();

	private string StateTestDir()
	{
		string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "state-test");
		try { Directory.CreateDirectory(dir); } catch { }
		return dir;
	}

	private void StateTestLog(string text)
	{
		try
		{
			File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "state-test.log"),
				DateTime.Now.ToString("HH:mm:ss.fff") + " " + text + Environment.NewLine, Encoding.UTF8);
		}
		catch { }
	}

	private void StateTestOnSave(int slot, byte[] png)
	{
		try
		{
			if (png == null || png.Length == 0) { StateTestLog("SAVE slot=" + slot + " capture-failed"); return; }
			string dir = StateTestDir();
			string name = DateTime.Now.ToString("MMdd-HHmmss") + "-slot" + slot + "-save.png";
			string path = Path.Combine(dir, name);
			File.WriteAllBytes(path, png);
			_stateTestSaveBySlot[slot] = path;
			string core = "";
			try { core = " size=" + SerializeSizeForState(); } catch { }
			StateTestLog("SAVE slot=" + slot + " image=" + name + core + " rom=" + Path.GetFileName(_romPath));
		}
		catch (Exception ex) { StateTestLog("SAVE-HOOK-EX " + ex.GetType().Name + ": " + ex.Message); }
	}

	private void StateTestOnLoad(int slot)
	{
		string saveImage;
		_stateTestSaveBySlot.TryGetValue(slot, out saveImage);
		string dir = StateTestDir();
		string stamp = DateTime.Now.ToString("MMdd-HHmmss");
		StateTestLog("LOAD slot=" + slot + " saveImage="
			+ (string.IsNullOrEmpty(saveImage) ? "(none)" : Path.GetFileName(saveImage)));
		try
		{
			System.Threading.Tasks.Task.Run(async delegate
			{
				await System.Threading.Tasks.Task.Delay(250);
				StateTestCaptureAndCompare(dir, stamp + "-slot" + slot + "-load250ms.png", saveImage, "LOAD+250ms");
				await System.Threading.Tasks.Task.Delay(1750);
				StateTestCaptureAndCompare(dir, stamp + "-slot" + slot + "-load2000ms.png", saveImage, "LOAD+2000ms");
			});
		}
		catch (Exception ex) { StateTestLog("LOAD-HOOK-EX " + ex.GetType().Name + ": " + ex.Message); }
	}

	private void StateTestCaptureAndCompare(string dir, string fileName, string saveImage, string tag)
	{
		string path = Path.Combine(dir, fileName);
		try
		{
			byte[] png = null;
			if (InvokeRequired)
				Invoke((MethodInvoker)delegate { png = CaptureSnapshot(); });
			else
				png = CaptureSnapshot();
			if (png == null || png.Length == 0) { StateTestLog(tag + " capture-failed"); return; }
			File.WriteAllBytes(path, png);
			string extra = "";
			if (!string.IsNullOrEmpty(saveImage) && File.Exists(saveImage))
			{
				int changed; double mean;
				StateTestDiff(saveImage, path, out changed, out mean);
				extra = " changedPixels=" + changed + " meanDiff=" + mean.ToString("0.000");
			}
			StateTestLog(tag + " image=" + fileName + extra);
		}
		catch (Exception ex) { StateTestLog(tag + "-EX " + ex.GetType().Name + ": " + ex.Message); }
	}

	/// <summary>比较两张 PNG：changedPixels=差异粗估（每 3 像素抽样，阈值 72/通道和），meanDiff=平均通道差。</summary>
	private static void StateTestDiff(string pathA, string pathB, out int changedPixels, out double meanDiff)
	{
		changedPixels = -1;
		meanDiff = -1.0;
		try
		{
			using (Bitmap a = new Bitmap(pathA))
			using (Bitmap b = new Bitmap(pathB))
			{
				if (a.Width != b.Width || a.Height != b.Height) return;
				Rectangle rect = new Rectangle(0, 0, a.Width, a.Height);
				BitmapData da = a.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
				BitmapData dbb = b.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
				try
				{
					int bytes = Math.Abs(da.Stride) * a.Height;
					byte[] bufA = new byte[bytes];
					byte[] bufB = new byte[bytes];
					System.Runtime.InteropServices.Marshal.Copy(da.Scan0, bufA, 0, bytes);
					System.Runtime.InteropServices.Marshal.Copy(dbb.Scan0, bufB, 0, bytes);
					long sum = 0;
					long samples = 0;
					long over = 0;
					for (int i = 0; i + 3 < bytes; i += 12)
					{
						int d = Math.Abs(bufA[i] - bufB[i]) + Math.Abs(bufA[i + 1] - bufB[i + 1])
							+ Math.Abs(bufA[i + 2] - bufB[i + 2]);
						sum += d;
						samples++;
						if (d > 72) over++;
					}
					meanDiff = samples > 0 ? (double)sum / (samples * 3.0) : -1.0;
					changedPixels = (int)(over * 3);
				}
				finally
				{
					a.UnlockBits(da);
					b.UnlockBits(dbb);
				}
			}
		}
		catch { }
	}

	private void SaveState(int slot)
	{
		if (!HasGame || _stateFile == null)
		{
			return;
		}
		/* 2026-12-04：PSV 即时存档暂停开发（读档后 2~12 秒坏画面/野指针尚未根治）。
		   即使旧配置或外部工具试图调用，也不允许再写 PSV 状态文件。 */
		if (_platform == RetroPlatform.PSV)
		{
			MessageBox.Show("PSV 即时存档功能已暂停开发，当前版本不提供。\r\n\r\n（已保存的游戏存档不受影响。）", "即时存档", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
			return;
		}
		try
		{
			if (slot < 1 || slot > 30)
			{
				MessageBox.Show("槽位不存在：" + slot, "即时存档", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				return;
			}
			byte[] array;
			byte[] thumbnailPng;
			array = SerializeForState();
			thumbnailPng = CaptureSnapshot();
			if (array == null)
			{
				MessageBox.Show("当前核心不支持即时存档。", "即时存档", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
				return;
			}
			StateTestOnSave(slot, thumbnailPng);
			while (slot > _stateFile.Capacity)
			{
				_stateFile.AddSlot();
			}
			PrepareUndo(1, slot, array);
			string slot2 = ((_platform != RetroPlatform.NDS) ? "" : ((_ndsGbaPath == null) ? "" : _ndsGbaPath));
			_stateFile.SetSlot(slot, array, thumbnailPng, slot2);
			_stateFile.Save();
			_slot = slot;
			RefreshSlotLists();
			ShowTitleInfo($"已存入 {slot} 号槽位（{DateTime.Now:HH:mm:ss}）· 可在管理器撤销");
		}
		catch (Exception ex)
		{
			MessageBox.Show("存档失败：\r\n\r\n" + ex.Message, "即时存档", MessageBoxButtons.OK, MessageBoxIcon.Hand);
		}
	}

	private void LoadState(int slot)
	{
		if (!HasGame || _stateFile == null)
		{
			return;
		}
		if (_platform == RetroPlatform.PSV)
		{
			MessageBox.Show("PSV 即时存档功能已暂停开发，当前版本不提供。\r\n\r\n（已保存的游戏存档不受影响。）", "即时读档", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
			return;
		}
		if (_linkMode != LinkMode.Off)
		{
			ShowTitleInfo("联机中已禁用即时读档");
			return;
		}
		try
		{
			if (!_stateFile.HasSlot(slot))
			{
				MessageBox.Show($"槽位 {slot} 还没有存档。", "即时读档", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
				return;
			}
			byte[] slotData = _stateFile.GetSlotData(slot);
			DateTime slotTime = _stateFile.GetSlotTime(slot);
			long serializeSize = SerializeSizeForState();
			/* PSV（Vita3K）的状态大小取决于"此刻提交了多少页"，玩一会儿就会变，
			   所以不能拿字节数当兼容性判据——核心自己会校验 magic/version/长度。 */
			if (_platform != RetroPlatform.PSV && serializeSize > 0 && slotData.Length != serializeSize)
			{
				MessageBox.Show(this, "这个存档的大小和当前核心不一致（" + slotData.Length + " B，核心需要 " + serializeSize + " B），可能来自别的核心版本，已拒绝读取。\r\n\r\n槽位：" + slot, "即时读档", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				return;
			}
			byte[] currentState = (serializeSize > 0 && serializeSize <= 32L * 1024 * 1024)
				? SerializeForState() : null;
			string slot2 = _stateFile.GetSlot2(slot);
			string text = ((_platform != RetroPlatform.NDS) ? "" : ((_ndsGbaPath == null) ? "" : _ndsGbaPath));
			if (_platform == RetroPlatform.NDS && slot2 != null && !string.Equals(slot2, text, StringComparison.OrdinalIgnoreCase))
			{
				if (slot2.Length > 0 && !File.Exists(slot2))
				{
					MessageBox.Show(this, "这个存档是在" + Slot2Label(slot2) + "时保存的，但那张 GBA ROM 现在找不到了：\r\n\r\n" + slot2 + "\r\n\r\n把那张 GBA ROM 放回原位置（或在设置里重新选）后再读档。", "即时读档", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				}
				else
				{
					string text2 = ((slot2.Length == 0) ? "设置 → NDS → GBA 卡槽（Slot-2）→ 清除" : ("设置 → NDS → GBA 卡槽（Slot-2）→ 选择「" + Path.GetFileName(slot2) + "」"));
					MessageBox.Show(this, "这个存档是在" + Slot2Label(slot2) + "时保存的，现在是" + Slot2Label(text) + "。\r\n\r\nmelonDS 的即时存档里带着卡带配置，配置不一样直接读档会把游戏搞崩，所以这次没有读。\r\n\r\n要读它请先" + text2 + "，然后重新打开这个 NDS 游戏再读档。\r\n（同一个配置下存的存档不受影响，正常读。）", "即时读档：Slot-2 配置不一样", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				}
				return;
			}
			PrepareUndo(2, slot, currentState);
			bool flag = UnserializeForState(slotData);
			if (!flag)
			{
				_stateFile.ClearUndoState();
				SaveStateFileQuietly();
				MessageBox.Show("读档失败：核心拒绝了这份状态。\r\n\r\n存档可能与当前 ROM 或核心不兼容。", "即时读档", MessageBoxButtons.OK, MessageBoxIcon.Hand);
				return;
			}
			_slot = slot;
			RefreshSlotLists();
			ResetRewindHistory(resetFrame: false);
			_frameCombo.Clear();
			Invalidate();
			StateTestOnLoad(slot);
			ShowTitleInfo($"已读取 {slot} 号槽位（存档于 {slotTime:MM-dd HH:mm}）· 可在管理器撤销");
		}
		catch (Exception ex)
		{
			MessageBox.Show("读档失败：\r\n\r\n" + ex.Message, "即时读档", MessageBoxButtons.OK, MessageBoxIcon.Hand);
		}
	}

	private void PrepareUndo(int kind, int slot, byte[] currentState)
	{
		if (currentState == null || _stateFile == null)
		{
			return;
		}
		/* PSP 一次状态 40~80 MB；再存一份撤销就翻倍（实测 .rhs 160 MB）。
		   状态特别大的机种不做撤销，文件只保留槽位本身。 */
		if (currentState.Length > 32L * 1024 * 1024)
		{
			_stateFile.ClearUndoState();
			try
			{
				_stateFile.Save();
			}
			catch
			{
			}
			return;
		}
		UndoRecord undoRecord = new UndoRecord();
		undoRecord.Kind = kind;
		undoRecord.Slot = slot;
		undoRecord.State = currentState;
		if (kind == 1 && _stateFile.HasSlot(slot))
		{
			undoRecord.HadOld = true;
			undoRecord.OldData = _stateFile.GetSlotData(slot);
			undoRecord.OldThumbnail = _stateFile.GetThumbnail(slot);
			undoRecord.OldNote = _stateFile.GetNote(slot);
		}
		_stateFile.SetUndoState(undoRecord.Serialize());
		try
		{
			_stateFile.Save();
		}
		catch (Exception ex)
		{
			MessageBox.Show("撤销点写入失败，本次存/读档将无法撤销：\r\n\r\n" + ex.Message, "即时存档", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
		}
	}

	private bool UndoLastState()
	{
		if (!HasGame || _stateFile == null)
		{
			return false;
		}
		if (_linkMode != LinkMode.Off)
		{
			ShowTitleInfo("联机中已禁用撤销存读");
			return false;
		}
		UndoRecord undoRecord = UndoRecord.TryParse(_stateFile.GetUndoState());
		if (undoRecord == null)
		{
			MessageBox.Show("没有可撤销的存/读档记录。", "撤销存读", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
			return false;
		}
		if (undoRecord.Kind == 2)
		{
			if (undoRecord.State == null)
			{
				MessageBox.Show("撤销记录已损坏。", "撤销存读", MessageBoxButtons.OK, MessageBoxIcon.Hand);
				return false;
			}
			bool flag;
			flag = UnserializeForState(undoRecord.State);
			if (!flag)
			{
				MessageBox.Show("撤销失败：核心拒绝了撤销状态。", "撤销存读", MessageBoxButtons.OK, MessageBoxIcon.Hand);
				return false;
			}
			_stateFile.ClearUndoState();
			SaveStateFileQuietly();
			_slot = undoRecord.Slot;
			RefreshSlotLists();
			ResetRewindHistory(resetFrame: false);
			_frameCombo.Clear();
			Invalidate();
			ShowTitleInfo("已撤销上一次读档：游戏已回到读档前的状态");
			return true;
		}
		if (undoRecord.Kind == 1)
		{
			if (undoRecord.Slot >= 1 && undoRecord.Slot <= _stateFile.Capacity)
			{
				if (undoRecord.HadOld && undoRecord.OldData != null)
				{
					_stateFile.SetSlot(undoRecord.Slot, undoRecord.OldData, undoRecord.OldThumbnail);
					_stateFile.SetNote(undoRecord.Slot, (undoRecord.OldNote == null) ? "" : undoRecord.OldNote);
				}
				else
				{
					_stateFile.RemoveSlot(undoRecord.Slot);
				}
			}
			_stateFile.ClearUndoState();
			SaveStateFileQuietly();
			_slot = undoRecord.Slot;
			RefreshSlotLists();
			Invalidate();
			ShowTitleInfo("已撤销上一次存档：槽位 " + undoRecord.Slot + (undoRecord.HadOld ? " 已恢复为原内容" : " 已移除"));
			return true;
		}
		return false;
	}

	private void SaveStateFileQuietly()
	{
		try
		{
			_stateFile.Save();
		}
		catch (Exception ex)
		{
			MessageBox.Show("写回即时存档文件失败：\r\n\r\n" + ex.Message, "即时存档", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
		}
	}

	private void LoadSram()
	{
		if (_core != null)
		{
			LoadMemoryFile(_core.GetSaveRam(), _core.GetSaveRamSize(), _sramPath);
			LoadMemoryFile(_core.GetRtcData(), _core.GetRtcSize(), _rtcPath);
		}
	}

	private void SaveSram()
	{
		if (_core != null && _core.HasGame)
		{
			_core.FlushRtc();
			SaveMemoryFile(_core.GetSaveRam(), _core.GetSaveRamSize(), _sramPath);
			if (_platform == RetroPlatform.PS) CopyBackPsCards();
			if (_platform == RetroPlatform.PS2) CopyBackPs2Cards();
			if (_platform == RetroPlatform.Dreamcast) SyncDcCardFromCore();
			SaveMemoryFile(_core.GetRtcData(), _core.GetRtcSize(), _rtcPath);
		}
	}

	private bool IsPcsxCore()
	{
		return _activeCorePath != null &&
			Path.GetFileName(_activeCorePath).IndexOf("pcsx", StringComparison.OrdinalIgnoreCase) >= 0;
	}

	private static void LoadMemoryFile(IntPtr p, long n, string path)
	{
		if (!(p == IntPtr.Zero) && n > 0 && !string.IsNullOrEmpty(path) && File.Exists(path))
		{
			byte[] array = File.ReadAllBytes(path);
			int length = (int)Math.Min(array.Length, n);
			Marshal.Copy(array, 0, p, length);
		}
	}

	private static void SaveMemoryFile(IntPtr p, long n, string path)
	{
		if (!(p == IntPtr.Zero) && n > 0 && !string.IsNullOrEmpty(path))
		{
			byte[] array = new byte[n];
			Marshal.Copy(p, array, 0, array.Length);
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllBytes(path, array);
		}
	}

	private void LoadSettings(string path)
	{
		_scaleMode = ScaleMode.Fit;
		_inactiveMode = InactiveMode.None;
		_lastRomDir = null;
		_volume = 100;
		_audioDevice = "";
		_speedMuteAudio = true;
		_linkMode = LinkMode.Off;
		_linkAddress = "127.0.0.1";
		_linkPort = 12345;
		_bootAnimation = true;
		_gbModelChoice = "Auto";
		_gbPalette = "Grayscale";
		_sgbBorders = true;
		_ndsLayout = "Top/Bottom";
		_ndsScreenGap = 0;
		_ndsTouchMode = "Touch";
		_ndsConsoleMode = "DS";
		_ndsBootDirectly = true;
		_ndsSplitView = true;
		_ndsViewPreference = "Split";
		_ndsPortrait = false;
		_ndsPortraitCw = true;
		_threeDsPortrait = false;
		_threeDsPortraitCw = true;
		_threeDsDualPreference = false;
		_ndsFreeLayout = false;
		_ndsDualScreen = false;
		_ndsBottomBounds = Rectangle.Empty;
		_bottomTopmost = false;
		_ndsBottomChromeless = false;
		_ndsBottomFullscreen = false;
		_3dMode = "off";
		_3dFactor = 100;
		_motion3d = true;
		_motionSpeed = 2.8f;
		_motionReturn = 6.0f;
		_pspResolution = "480x272";
		_pspCpuCore = "JIT";
		_pspAutoFrameSkip = false;
		_pspFastMemory = true;
		_pspFrameDup = true;
		_ssRegion = "auto";
		_ssCart = "auto";
		_micSource = "none";
		_camImage = "";
		_bottomAutoAligned = true;
		_ndsTopNorm = RectangleF.Empty;
		_ndsBottomNorm = RectangleF.Empty;
		_ndsGbaPath = "";
		_windowFree = false;
		_backgroundImage = "";
		_psMemoryCardPath = MemoryCardManager.DefaultCardPath;
		_pad1Index = 0;
		_pad2Index = 1;
		_rumbleEnabled = true;
		_language = "zh-CN";
		PlatformData.Reset();
		ReleaseBackground();
		if (!File.Exists(path))
		{
			ApplyUiLanguage();
			return;
		}
		string[] array = File.ReadAllLines(path, Encoding.UTF8);
		foreach (string text in array)
		{
			string text2 = text.Trim();
			int num = text2.IndexOf('=');
			if (num <= 0)
			{
				continue;
			}
			string text3 = text2.Substring(0, num).Trim();
			string text4 = text2.Substring(num + 1).Trim();
			if (string.Equals(text3, "bgimage", StringComparison.OrdinalIgnoreCase))
			{
				_backgroundImage = text4;
			}
			else if (PlatformData.IsSettingKey(text3))
			{
				PlatformData.LoadSetting(text3, text4);
			}
			else if (string.Equals(text3, "scale", StringComparison.OrdinalIgnoreCase))
			{
				try
				{
					_scaleMode = (ScaleMode)Enum.Parse(typeof(ScaleMode), text4, ignoreCase: true);
				}
				catch
				{
				}
			}
			else if (string.Equals(text3, "lastRomDir", StringComparison.OrdinalIgnoreCase))
			{
				_lastRomDir = text4;
			}
			else if (string.Equals(text3, "inactive", StringComparison.OrdinalIgnoreCase))
			{
				try
				{
					_inactiveMode = (InactiveMode)Enum.Parse(typeof(InactiveMode), text4, ignoreCase: true);
				}
				catch
				{
				}
			}
			else if (string.Equals(text3, "volume", StringComparison.OrdinalIgnoreCase))
			{
				if (int.TryParse(text4, out var result))
				{
					if (result < 0)
					{
						result = 0;
					}
					if (result > 100)
					{
						result = 100;
					}
					_volume = result;
				}
			}
			else if (string.Equals(text3, "fpscap", StringComparison.OrdinalIgnoreCase))
			{
				int.TryParse(text4, out _fpsCap);
			}
			else if (string.Equals(text3, "audiodevice", StringComparison.OrdinalIgnoreCase))
			{
				_audioDevice = text4;
			}
			else if (string.Equals(text3, "speedaudio", StringComparison.OrdinalIgnoreCase))
			{
				_speedMuteAudio = !string.Equals(text4, "pitch", StringComparison.OrdinalIgnoreCase);
			}
			else if (string.Equals(text3, "linkmode", StringComparison.OrdinalIgnoreCase))
			{
				try
				{
					_linkMode = (LinkMode)Enum.Parse(typeof(LinkMode), text4, ignoreCase: true);
				}
				catch
				{
					_linkMode = LinkMode.Off;
				}
			}
			else if (string.Equals(text3, "linkaddress", StringComparison.OrdinalIgnoreCase))
			{
				_linkAddress = (string.IsNullOrEmpty(text4) ? "127.0.0.1" : text4);
			}
			else if (string.Equals(text3, "linkport", StringComparison.OrdinalIgnoreCase))
			{
				if (int.TryParse(text4, out var result2) && result2 > 0 && result2 <= 65535)
				{
					_linkPort = result2;
				}
			}
			else if (text3.StartsWith("core.", StringComparison.OrdinalIgnoreCase))
			{
				/* 2026-12-20 起每个机种固定一个核心；旧 core.* 选择键一律忽略（保存时也不再写回）。 */
			}
			else if (text3.StartsWith("rewind_on_", StringComparison.OrdinalIgnoreCase))
			{
				_rewindOn[text3.Substring(10)] = text4 == "1";
			}
			else if (text3.StartsWith("rewind_sec_", StringComparison.OrdinalIgnoreCase))
			{
				int sec; if (int.TryParse(text4, out sec)) _rewindSec[text3.Substring(11)] = sec;
			}			else if (string.Equals(text3, "psmemcard", StringComparison.OrdinalIgnoreCase))
			{
				_psMemoryCardPath = string.IsNullOrEmpty(text4) ? MemoryCardManager.DefaultCardPath : text4;
			}
			else if (string.Equals(text3, "theme", StringComparison.OrdinalIgnoreCase))
			{
				_theme = string.IsNullOrEmpty(text4) ? "light" : text4;
			}
			else if (string.Equals(text3, "language", StringComparison.OrdinalIgnoreCase))
			{
				_language = string.IsNullOrEmpty(text4) ? "zh-CN" : text4;
			}			else if (string.Equals(text3, "scanlines", StringComparison.OrdinalIgnoreCase))
			{
				int sv; if (int.TryParse(text4, out sv)) _scanlines = Math.Max(0, Math.Min(100, sv));
			}
			else if (string.Equals(text3, "settingssimple", StringComparison.OrdinalIgnoreCase))
			{
				_simpleSettings = text4 == "1";
			}			else if (string.Equals(text3, "pscard2", StringComparison.OrdinalIgnoreCase))
			{
				_psCard2Path = string.IsNullOrEmpty(text4) ? Path.Combine(StorageLayout.PlatformSaveRoot(RetroPlatform.PS), "memorycard2.mcd") : text4;
			}
			else if (string.Equals(text3, "pad1", StringComparison.OrdinalIgnoreCase))
			{
				int v; if (int.TryParse(text4, out v)) _pad1Index = Math.Max(0, Math.Min(3, v));
			}
			else if (string.Equals(text3, "pad2", StringComparison.OrdinalIgnoreCase))
			{
				int v; if (int.TryParse(text4, out v)) _pad2Index = Math.Max(0, Math.Min(3, v));
			}
			else if (string.Equals(text3, "rumble", StringComparison.OrdinalIgnoreCase))
			{
				_rumbleEnabled = !string.Equals(text4, "Off", StringComparison.OrdinalIgnoreCase);
			}
			else if (string.Equals(text3, "psvstateexperiment", StringComparison.OrdinalIgnoreCase))
			{
				/* 2026-12-04：PSV 即时存档暂停开发，旧配置里的 On 不再生效；
				   下次 SaveSettings 会写回 Off。 */
				_psvStateExperiment = false;
			}
			else if (string.Equals(text3, "rewindcalib", StringComparison.OrdinalIgnoreCase))
			{
				/* 同属 PSV 即时存档/倒带可行性工作，暂停期间强制关闭。 */
				_rewindCalibEnabled = false;
			}
			else if (string.Equals(text3, "padbattery", StringComparison.OrdinalIgnoreCase))
			{
				_showPadBattery = !string.Equals(text4, "Off", StringComparison.OrdinalIgnoreCase);
			}
			else if (string.Equals(text3, "padspeaker", StringComparison.OrdinalIgnoreCase))
			{
				_padSpeakerEnabled = string.Equals(text4, "On", StringComparison.OrdinalIgnoreCase);
			}
			else if (string.Equals(text3, "bootanim", StringComparison.OrdinalIgnoreCase))
			{
				_bootAnimation = !string.Equals(text4, "Off", StringComparison.OrdinalIgnoreCase);
			}
			else if (string.Equals(text3, "gbmodel", StringComparison.OrdinalIgnoreCase))
			{
				_gbModelChoice = (GbDisplay.IsKnownModel(text4) ? text4 : "Auto");
			}
			else if (string.Equals(text3, "gbpal", StringComparison.OrdinalIgnoreCase))
			{
				_gbPalette = (GbDisplay.IsKnownPalette(text4) ? text4 : "Grayscale");
			}
			else if (string.Equals(text3, "sgbborders", StringComparison.OrdinalIgnoreCase))
			{
				_sgbBorders = !string.Equals(text4, "Off", StringComparison.OrdinalIgnoreCase);
			}
			else if (string.Equals(text3, "ndslayout", StringComparison.OrdinalIgnoreCase))
			{
				switch (text4)
				{
				default:
					if (!(text4 == "Bottom Only"))
					{
						continue;
					}
					break;
				case "Top/Bottom":
				case "Bottom/Top":
				case "Left/Right":
				case "Right/Left":
				case "Top Only":
					break;
				}
				_ndsLayout = text4;
			}
			else if (string.Equals(text3, "ndsgap", StringComparison.OrdinalIgnoreCase))
			{
				if (int.TryParse(text4, out var result3) && result3 >= 0 && result3 <= 200)
				{
					_ndsScreenGap = result3;
				}
			}
			else if (string.Equals(text3, "ndstouch", StringComparison.OrdinalIgnoreCase))
			{
				if (text4 == "Mouse" || text4 == "Touch" || text4 == "Joystick")
				{
					_ndsTouchMode = text4;
				}
			}
			else if (string.Equals(text3, "ndsconsole", StringComparison.OrdinalIgnoreCase))
			{
				if (text4 == "DS" || text4 == "DSi")
				{
					_ndsConsoleMode = text4;
				}
			}
			else if (string.Equals(text3, "ndsboot", StringComparison.OrdinalIgnoreCase))
			{
				_ndsBootDirectly = string.Equals(text4, "On", StringComparison.OrdinalIgnoreCase);
			}
			else if (string.Equals(text3, "ndsview", StringComparison.OrdinalIgnoreCase))
			{
				string view = string.Equals(text4, "Free", StringComparison.OrdinalIgnoreCase) ? "Free" :
					(string.Equals(text4, "Combined", StringComparison.OrdinalIgnoreCase) ? "Combined" : "Split");
				_ndsViewPreference = view;
				_ndsDualScreen = view == "Free";
				_ndsFreeLayout = false;
				_ndsSplitView = view == "Split";
			}
			else if (string.Equals(text3, "ndsportrait", StringComparison.OrdinalIgnoreCase))
			{
				/* 横竖屏方向只在本次运行有效，重启固定回横屏。 */
			}
			else if (string.Equals(text3, "ndsdual", StringComparison.OrdinalIgnoreCase))
			{
				/* 旧字段；以 ndsview 的呈现偏好为准，避免临时关闭下屏被误当永久设置。 */
			}
			else if (string.Equals(text3, "threeddual", StringComparison.OrdinalIgnoreCase))
			{
				_threeDsDualPreference = string.Equals(text4, "On", StringComparison.OrdinalIgnoreCase);
			}
			else if (string.Equals(text3, "threedportrait", StringComparison.OrdinalIgnoreCase))
			{
				/* 3DS 横竖屏不跨启动记忆。 */
			}
			else if (string.Equals(text3, "ndsbottomtop", StringComparison.OrdinalIgnoreCase))
			{
				_bottomTopmost = string.Equals(text4, "On", StringComparison.OrdinalIgnoreCase);
			}
			else if (string.Equals(text3, "threed", StringComparison.OrdinalIgnoreCase))
			{
				_3dMode = (string.IsNullOrEmpty(text4) ? "off" : text4);
			}
			else if (string.Equals(text3, "motion3d", StringComparison.OrdinalIgnoreCase))
			{
				_motion3d = string.Equals(text4, "On", StringComparison.OrdinalIgnoreCase);
			}
			else if (string.Equals(text3, "motionspeed", StringComparison.OrdinalIgnoreCase))
			{
				float f;
				if (float.TryParse(text4, out f)) _motionSpeed = Math.Max(0.5f, Math.Min(8f, f));
			}
			else if (string.Equals(text3, "motionreturn", StringComparison.OrdinalIgnoreCase))
			{
				float f;
				if (float.TryParse(text4, out f)) _motionReturn = Math.Max(0.5f, Math.Min(12f, f));
			}
			else if (text3.StartsWith("recent", StringComparison.OrdinalIgnoreCase))
			{
				if (int.TryParse(text3.Substring(6), out var result4) && result4 >= 0 && result4 < 10 && !string.IsNullOrEmpty(text4) && !_recent.Contains(text4))
				{
					_recent.Add(text4);
				}
			}
			else if (string.Equals(text3, "camimage", StringComparison.OrdinalIgnoreCase))
			{
				_camImage = text4 ?? "";
			}
			else if (string.Equals(text3, "micsrc", StringComparison.OrdinalIgnoreCase))
			{
				_micSource = (string.IsNullOrEmpty(text4) ? "none" : text4);
			}
			else if (string.Equals(text3, "threedfactor", StringComparison.OrdinalIgnoreCase))
			{
				if (int.TryParse(text4, out var result5))
				{
					_3dFactor = Math.Max(0, Math.Min(100, result5));
				}
			}
			else if (string.Equals(text3, "ndsbottomchromeless", StringComparison.OrdinalIgnoreCase))
			{
				_ndsBottomChromeless = string.Equals(text4, "On", StringComparison.OrdinalIgnoreCase);
			}
			else if (string.Equals(text3, "wiiuview", StringComparison.OrdinalIgnoreCase))
			{
				string wv = (text4 ?? "").Trim().ToLowerInvariant();
				if (wv == "tv") _wiiuView = "Tv";
				else if (wv == "pad") _wiiuView = "Pad";
				else if (wv == "dual") _wiiuView = "Dual";
				else if (wv == "both") _wiiuView = "Both";
			}
			else if (string.Equals(text3, "wiiubottom", StringComparison.OrdinalIgnoreCase))
			{
				_wiiuBottomBounds = ParseBounds(text4, _wiiuBottomBounds);
			}
			else if (string.Equals(text3, "ndsbottom", StringComparison.OrdinalIgnoreCase))
			{
				_ndsBottomBounds = ParseBounds(text4, _ndsBottomBounds);
			}
			else if (string.Equals(text3, "ndsbottomauto", StringComparison.OrdinalIgnoreCase))
			{
				_bottomAutoAligned = !string.Equals(text4, "Off", StringComparison.OrdinalIgnoreCase);
			}
			else if (string.Equals(text3, "ndsfreetop", StringComparison.OrdinalIgnoreCase))
			{
				_ndsTopNorm = ParseNormRect(text4, _ndsTopNorm);
			}
			else if (string.Equals(text3, "ndsfreebottom", StringComparison.OrdinalIgnoreCase))
			{
				_ndsBottomNorm = ParseNormRect(text4, _ndsBottomNorm);
			}
			else if (string.Equals(text3, "ndsgba", StringComparison.OrdinalIgnoreCase))
			{
				_ndsGbaPath = text4;
			}
			else if (string.Equals(text3, "ndsgbaask", StringComparison.OrdinalIgnoreCase))
			{
				_ndsGbaAsk = !string.Equals(text4, "Off", StringComparison.OrdinalIgnoreCase);
			}
			else if (string.Equals(text3, "ndsinterp", StringComparison.OrdinalIgnoreCase))
			{
				if (text4 == "None" || text4 == "Cosine" || text4 == "Cubic")
				{
					_ndsAudioInterp = text4;
				}
			}
			else if (string.Equals(text3, "windowfree", StringComparison.OrdinalIgnoreCase))
			{
				_windowFree = string.Equals(text4, "On", StringComparison.OrdinalIgnoreCase);
			}
			else if (string.Equals(text3, "pspres", StringComparison.OrdinalIgnoreCase))
			{
				if (text4 == "480x272" || text4 == "960x544" || text4 == "1440x816")
				{
					_pspResolution = text4;
				}
			}
			else if (string.Equals(text3, "pspcpu", StringComparison.OrdinalIgnoreCase))
			{
				if (text4 == "JIT" || text4 == "IR JIT" || text4 == "Interpreter")
				{
					_pspCpuCore = text4;
				}
			}
			else if (string.Equals(text3, "pspfs", StringComparison.OrdinalIgnoreCase))
			{
				_pspAutoFrameSkip = string.Equals(text4, "On", StringComparison.OrdinalIgnoreCase);
			}
			else if (string.Equals(text3, "pspfastmem", StringComparison.OrdinalIgnoreCase))
			{
				_pspFastMemory = !string.Equals(text4, "Off", StringComparison.OrdinalIgnoreCase);
			}
			else if (string.Equals(text3, "pspdup", StringComparison.OrdinalIgnoreCase))
			{
				_pspFrameDup = !string.Equals(text4, "Off", StringComparison.OrdinalIgnoreCase);
			}
			else if (string.Equals(text3, "ssregion", StringComparison.OrdinalIgnoreCase))
			{
				/* 核心选项值：auto/jp/na/eu/kr/tw/as/br/la */
				if (text4 == "auto" || text4 == "jp" || text4 == "na" || text4 == "eu" ||
					text4 == "kr" || text4 == "tw" || text4 == "as" || text4 == "br" || text4 == "la")
				{
					_ssRegion = text4;
				}
			}
			else if (string.Equals(text3, "sscart", StringComparison.OrdinalIgnoreCase))
			{
				/* 核心选项值：auto/none/backup/extram1/extram4/kof95/ultraman */
				if (text4 == "auto" || text4 == "none" || text4 == "backup" ||
					text4 == "extram1" || text4 == "extram4" || text4 == "kof95" || text4 == "ultraman")
				{
					_ssCart = text4;
				}
			}
		}
		ApplyUiLanguage();
	}

	private void ApplyUiLanguage()
	{
		string env = Environment.GetEnvironmentVariable("RETROTOOL_LANG");
		Localization.SetFromCode(string.IsNullOrEmpty(env) ? _language : env);
	}

	private static Rectangle ParseBounds(string text, Rectangle fallback)
	{
		try
		{
			string[] array = (text ?? "").Split(',');
			if (array.Length != 4)
			{
				return fallback;
			}
			int num = int.Parse(array[0], CultureInfo.InvariantCulture);
			int num2 = int.Parse(array[1], CultureInfo.InvariantCulture);
			int num3 = int.Parse(array[2], CultureInfo.InvariantCulture);
			int num4 = int.Parse(array[3], CultureInfo.InvariantCulture);
			if (num3 < 80 || num4 < 60)
			{
				return fallback;
			}
			return new Rectangle(num, num2, num3, num4);
		}
		catch
		{
			return fallback;
		}
	}

	private static string BoundsToString(Rectangle r)
	{
		if (r.Width <= 0 || r.Height <= 0)
		{
			return "";
		}
		return r.X + "," + r.Y + "," + r.Width + "," + r.Height;
	}

	private bool IsBottomOnOtherScreen()
	{
		if (_bottomForm == null || _bottomForm.IsDisposed || !_bottomForm.Visible)
		{
			return false;
		}
		try
		{
			Screen screen = Screen.FromHandle(_bottomForm.Handle);
			Screen screen2 = Screen.FromHandle(base.Handle);
			return !string.Equals(screen.DeviceName, screen2.DeviceName, StringComparison.OrdinalIgnoreCase);
		}
		catch
		{
			return false;
		}
	}

	private void Set3dMode(string mode, int factor)
	{
		_3dMode = (string.IsNullOrEmpty(mode) ? "off" : mode);
		_3dFactor = Math.Max(0, Math.Min(100, factor));
		try
		{
			SaveSettings(SettingsPath);
		}
		catch
		{
		}
		Update3dMenuState();
		ShowTitleInfo("3D 显示：" + ((_3dMode == "off") ? "关" : _3dMode) + "，强度 " + _3dFactor + "%（重载 ROM 生效）");
	}

	private static LibretroCore.MicSource ParseMicSource(string s)
	{
		if (string.Equals(s, "static", StringComparison.OrdinalIgnoreCase))
		{
			return LibretroCore.MicSource.Static;
		}
		if (string.Equals(s, "dualsense", StringComparison.OrdinalIgnoreCase))
		{
			return LibretroCore.MicSource.DualSense;
		}
		if (string.Equals(s, "noise", StringComparison.OrdinalIgnoreCase))
		{
			return LibretroCore.MicSource.Noise;
		}
		return LibretroCore.MicSource.None;
	}

	private void Update3dMenuState()
	{
		if (_mi3dMenu != null)
		{
			bool flag = _platform == RetroPlatform.ThreeDS;
			_mi3dMenu.Enabled = flag;
			_mi3dOff.Checked = _3dMode == "off";
			_mi3dAnaglyph.Checked = _3dMode == "anaglyph";
			_mi3dSbs.Checked = _3dMode == "side_by_side";
			_mi3dInterlaced.Checked = _3dMode == "interlaced";
			_mi3dReverse.Checked = _3dMode == "reverse-interlaced";
			_mi3dStrong.Checked = _3dFactor >= 80;
			_mi3dWeak.Checked = _3dFactor < 80;
			_mi3dMenu.Text = (flag ? "3D 显示（3DS）" : "3D 显示（仅 3DS）");
		}
	}

	private void UpdateBottomMenuState()
	{
		if (_miBottomChromeless != null && _miBottomFullscreen != null)
		{
			bool flag = _bottomForm != null && !_bottomForm.IsDisposed;
			_miBottomChromeless.Enabled = flag;
			_miBottomChromeless.Checked = _ndsBottomChromeless;
			bool flag2 = flag && IsBottomOnOtherScreen();
			_miBottomFullscreen.Enabled = flag && (flag2 || _ndsBottomFullscreen);
			_miBottomFullscreen.Checked = _ndsBottomFullscreen;
		}
	}

	private void AlignBottomBelowMain()
	{
		if (_bottomForm == null || _bottomForm.IsDisposed)
		{
			return;
		}
		int num = ((_menu != null && _menu.Visible) ? _menu.Height : 0);
		Rectangle contentArea = ContentArea;
		Rectangle r = new Rectangle(contentArea.X, contentArea.Y + num, contentArea.Width, Math.Max(1, contentArea.Height - num));
		Rectangle rectangle = RectangleToScreen(r);
		int num2 = Dpi.S(4);
		_bottomMovingProgrammatic = true;
		try
		{
			int frameBorder = _frameBorder;
			int num3 = rectangle.Width;
			int num4 = rectangle.Height;
			if (_platform == RetroPlatform.ThreeDS && _threeDsPortrait)
			{
				num4 = Math.Max(1, (int)Math.Round(rectangle.Height * 0.8));
				num3 = Math.Max(1, (int)Math.Round(num4 * 0.75));
			}
			else if (_platform == RetroPlatform.ThreeDS)
			{
				num4 = rectangle.Height;
				num3 = (int)Math.Round((double)num4 * 4.0 / 3.0);
			}
			else if (_ndsPortrait)
			{
				num4 = rectangle.Height;
				num3 = (int)Math.Round((double)num4 * 0.75);
			}
			_bottomForm.ClientSize = new Size(num3 + 2 * frameBorder, num4 + frameBorder);
			int num5 = rectangle.X + (rectangle.Width - num3) / 2 - frameBorder;
			/* 下屏外框顶放在主窗口外框底之后，避免下屏标题栏盖住主窗口底边。 */
			int bottomTop = base.Bounds.Bottom + num2;
			_bottomForm.Location = new Point(num5, bottomTop);
			for (int i = 0; i < 3; i++)
			{
				int num6 = num5 - _bottomForm.RectangleToScreen(_bottomForm.ClientRectangle).X;
				int num7 = bottomTop - _bottomForm.Bounds.Top;
				if (num6 == 0 && num7 == 0)
				{
					break;
				}
				_bottomForm.Location = new Point(_bottomForm.Left + num6, _bottomForm.Top + num7);
			}
			/* 自动对齐时下屏水平方向不能超出工作区；垂直方向交给 AlignAndFitBottom，
			   不能在这里向上夹，否则会缩进主窗口形成互相遮挡。 */
			Rectangle wa = Screen.FromRectangle(rectangle).WorkingArea;
			int dx = 0;
			if (_bottomForm.Right > wa.Right) dx = wa.Right - _bottomForm.Right;
			if (_bottomForm.Left + dx < wa.Left) dx = wa.Left - _bottomForm.Left;
			if (dx != 0) _bottomForm.Location = new Point(_bottomForm.Left + dx, _bottomForm.Top);
		}
		finally
		{
			_bottomMovingProgrammatic = false;
		}
		_ndsBottomBounds = _bottomForm.Bounds;
	}

	private void AlignAndFitBottom()
	{
		if (_bottomForm == null || _bottomForm.IsDisposed)
		{
			return;
		}
		Screen screen = Screen.FromRectangle(base.Bounds);
		Rectangle wa = screen.WorkingArea;
		for (int i = 0; i < 5; i++)
		{
			AlignBottomBelowMain();
			int overflow = _bottomForm.Bounds.Bottom - wa.Bottom;
			if (overflow <= 0)
			{
				return;
			}
			/* 先整体上移，尽量不缩小主窗口；只有已经顶到工作区上边才缩小。 */
			int targetTop = Math.Max(wa.Top + Dpi.S(8), base.Top - overflow);
			if (targetTop < base.Top)
			{
				base.Location = new Point(base.Left, targetTop);
				continue;
			}
			int menuH = ((_menu != null && _menu.Visible) ? _menu.Height : 0);
			int frameBorder = _frameBorder;
			int mainContentH = Math.Max(1, base.ClientSize.Height - menuH - frameBorder);
			int newContentH = mainContentH - overflow - Dpi.S(4);
			if (newContentH < Dpi.S(120))
			{
				break;
			}
			int newW = (int)Math.Round((double)newContentH * TopAspect);
			int maxW = Math.Max(1, wa.Width - Dpi.S(16) - 2 * frameBorder);
			if (newW > maxW)
			{
				newW = maxW;
				newContentH = (int)Math.Round((double)newW / TopAspect);
			}
			base.ClientSize = new Size(newW + 2 * frameBorder, newContentH + menuH + frameBorder);
			base.Location = new Point(base.Location.X, Math.Max(wa.Top + Dpi.S(8), base.Location.Y));
		}
		AlignBottomBelowMain();
	}
	private void FitMainForDualStack()
	{
		if (!_windowFree && !_fullscreen && base.WindowState != FormWindowState.Maximized)
		{
			Screen screen = Screen.FromRectangle(base.Bounds);
			Rectangle workingArea = screen.WorkingArea;
			int num = Dpi.S(8);
			int num2 = Dpi.S(4);
			int num3 = ((_menu != null && _menu.Visible) ? _menu.Height : 0);
			int num4 = Math.Max(0, base.Height - base.ClientSize.Height);
			int num5 = ((_bottomForm == null || _bottomForm.IsDisposed) ? (SystemInformation.CaptionHeight + SystemInformation.FrameBorderSize.Height * 2) : Math.Max(0, _bottomForm.Bounds.Height - _bottomForm.ClientSize.Height));
			int num6 = workingArea.Height - num * 2 - num2 - num4 - num5 - _frameBorder * 2;
			int num7 = Math.Max(Dpi.S(120), num6 / 2);
			int num8 = (int)Math.Round((double)num7 * TopAspect);
			int num9 = workingArea.Width - num * 2;
			if (num8 > num9)
			{
				num8 = num9;
				num7 = (int)Math.Round((double)num8 / TopAspect);
			}
			int frameBorder = _frameBorder;
			base.ClientSize = new Size(num8 + 2 * frameBorder, num7 + num3 + frameBorder);
			base.Location = new Point(workingArea.Left + (workingArea.Width - base.Width) / 2, workingArea.Top + num);
		}
	}

	private void FitMainNdsPortraitContentAspect()
	{
		int frame = Math.Max(0, _frameBorder);
		int menuH = (_menu != null && _menu.Visible) ? _menu.Height : 0;
		int cw = Math.Max(1, ClientSize.Width - frame * 2);
		int ch = Math.Max(1, ClientSize.Height - menuH - frame);
		double target = (_platform == RetroPlatform.ThreeDS) ? (240.0 / 400.0) : (192.0 / 256.0);
		int nw = cw, nh = ch;
		if ((double)cw / ch > target)
		{
			int candidateW = Math.Max(1, (int)Math.Round(ch * target));
			int chromeW = Math.Max(0, Width - ClientSize.Width);
			int minClientW = Math.Max(1, MinimumSize.Width - chromeW);
			if (candidateW + frame * 2 < minClientW)
			{
				/* 主窗口有最小宽度；宽度不能再窄时改为补高，避免两侧黑边。 */
				nw = cw;
				nh = Math.Max(1, (int)Math.Round(cw / target));
			}
			else
			{
				nw = candidateW;
			}
		}
		else
		{
			nh = Math.Max(1, (int)Math.Round(cw / target));
		}
		int clientW = nw + frame * 2;
		int clientH = nh + menuH + frame;
		if (clientW == ClientSize.Width && clientH == ClientSize.Height) return;
		SetClientSizeKeepingOnScreen(clientW, clientH, Bounds);
	}

	private int MainNdsPortraitScreenTopOffset()
	{
		int menuH = (_menu != null && _menu.Visible) ? _menu.Height : 0;
		int frame = Math.Max(0, _frameBorder);
		int availW = Math.Max(1, ClientSize.Width - frame * 2);
		int availH = Math.Max(1, ClientSize.Height - frame - menuH);
		int srcW = _platform == RetroPlatform.ThreeDS ? 240 : 192;
		int srcH = _platform == RetroPlatform.ThreeDS ? 400 : 256;
		int dy = NdsFitTop(availW, availH, srcW, srcH, _scaleMode);
		return Math.Max(0, Height - ClientSize.Height) + menuH + dy;
	}

	private int BottomNdsPortraitScreenTopOffset()
	{
		if (_bottomForm == null || _bottomForm.IsDisposed) return 0;
		int frame = Math.Max(0, _frameBorder);
		int availW = Math.Max(1, _bottomForm.ClientSize.Width - frame * 2);
		int availH = Math.Max(1, _bottomForm.ClientSize.Height - frame);
		int srcW = _platform == RetroPlatform.ThreeDS ? 240 : 192;
		int srcH = _platform == RetroPlatform.ThreeDS ? 320 : 256;
		int dy = NdsFitTop(availW, availH, srcW, srcH, _scaleMode);
		return Math.Max(0, _bottomForm.Height - _bottomForm.ClientSize.Height) + dy;
	}

	private static int NdsFitTop(int availW, int availH, int srcW, int srcH, ScaleMode mode)
	{
		if (mode == ScaleMode.Stretch) return 0;
		double s = Math.Min((double)availW / srcW, (double)availH / srcH);
		if (mode == ScaleMode.Integer) s = Math.Max(1, (int)s);
		int dh = Math.Max(1, (int)Math.Round(srcH * s));
		return (availH - dh) / 2;
	}

	/// <summary>
	/// WiiU 双窗口初始摆放：电视留在主窗口，PAD 窗口放在右侧、等高，比例按 854:480。
	/// 两屏没有固定间距，所以这里只做一次初始位置；之后主窗口移动/缩放不会带走 PAD。
	/// </summary>
	private void ArrangeWiiUDual()
	{
		if (_platform != RetroPlatform.WiiU || _bottomForm == null || _bottomForm.IsDisposed || !HasGame)
			return;
		_bottomForm.TopInset = 0;
		Rectangle main = Bounds;
		int h = Math.Max(Dpi.S(150), main.Height);
		int w = Math.Max(Dpi.S(200),
			(int)Math.Round(h * (double)ScreenGeometry.WiiUGamePadWidth / ScreenGeometry.WiiUGamePadHeight));
		Screen sc = Screen.FromRectangle(main) ?? Screen.PrimaryScreen;
		Rectangle wa = sc.WorkingArea;
		int x = main.Right;
		int y = main.Top;
		if (x + w > wa.Right)
		{
			x = Math.Max(wa.Left, main.Left);
			y = main.Bottom;
			if (y + h > wa.Bottom) y = Math.Max(wa.Top, wa.Bottom - h);
		}
		_bottomMovingProgrammatic = true;
		try
		{
			_bottomForm.Bounds = new Rectangle(x, y, w, h);
		}
		finally
		{
			_bottomMovingProgrammatic = false;
		}
		_wiiuBottomBounds = _bottomForm.Bounds;
	}

	private void ArrangeNdsPortraitDual()
	{
		if (!_ndsDualScreen || !_ndsPortrait || _bottomForm == null || _bottomForm.IsDisposed || !HasGame)
		{
			return;
		}
		/* 先按主窗口上屏的像素高度给下屏同样的竖屏尺寸。 */
		FitMainNdsPortraitContentAspect();
		AlignBottomBelowMain();
		_bottomForm.TopInset = 0;
		_bottomMovingProgrammatic = true;

		Screen screen = Screen.FromRectangle(base.Bounds) ?? Screen.PrimaryScreen;
		Rectangle wa = screen.WorkingArea;
		int gap = Dpi.S(4);
		int groupW = base.Width + gap + _bottomForm.Width;
		int groupH = Math.Max(base.Height, _bottomForm.Height);

		/* 整个左右组合先在屏幕工作区里居中，不再顶着上方。 */
		int mainX = wa.Left + Math.Max(0, (wa.Width - groupW) / 2);
		int mainY = wa.Top + Math.Max(0, (wa.Height - groupH) / 2);

		/* 工作区实在放不下时才整体等比缩小，优先保证两个窗口都在屏内。 */
		double factor = Math.Min(1.0, Math.Min((double)wa.Width / Math.Max(1, groupW),
			(double)wa.Height / Math.Max(1, groupH)));
		if (factor < 0.999)
		{
			int newMainW = Math.Max(1, (int)Math.Round(base.Width * factor));
			int newMainH = Math.Max(1, (int)Math.Round(base.Height * factor));
			int chromeW = Math.Max(0, base.Width - base.ClientSize.Width);
			int chromeH = Math.Max(0, base.Height - base.ClientSize.Height);
			base.ClientSize = new Size(Math.Max(1, newMainW - chromeW), Math.Max(1, newMainH - chromeH));
			int chromeBW = Math.Max(0, _bottomForm.Width - _bottomForm.ClientSize.Width);
			int chromeBH = Math.Max(0, _bottomForm.Height - _bottomForm.ClientSize.Height);
			_bottomForm.ClientSize = new Size(
				Math.Max(1, (int)Math.Round(_bottomForm.Width * factor) - chromeBW),
				Math.Max(1, (int)Math.Round(_bottomForm.Height * factor) - chromeBH));
			groupW = base.Width + gap + _bottomForm.Width;
			groupH = Math.Max(base.Height, _bottomForm.Height);
			mainX = wa.Left + Math.Max(0, (wa.Width - groupW) / 2);
			mainY = wa.Top + Math.Max(0, (wa.Height - groupH) / 2);
		}

		int menuH = (_menu != null && _menu.Visible) ? _menu.Height : 0;
		int mainChrome = Math.Max(0, base.Height - base.ClientSize.Height);
		int bottomChrome = Math.Max(0, _bottomForm.Height - _bottomForm.ClientSize.Height);
		int mainScreenTop = mainY + MainNdsPortraitScreenTopOffset();
		int bottomTop = mainScreenTop - BottomNdsPortraitScreenTopOffset();

		base.Location = new Point(mainX, mainY);
		_bottomForm.Location = new Point(base.Right + gap, bottomTop);

		/* 以两个窗口的并集为准做一次夹紧；竖向可不同高，但画面顶边保持同一水平线。 */
		int left = Math.Min(base.Left, _bottomForm.Left);
		int right = Math.Max(base.Right, _bottomForm.Right);
		int top = Math.Min(base.Top, _bottomForm.Top);
		int bottom = Math.Max(base.Bottom, _bottomForm.Bottom);
		int dx = 0, dy = 0;
		if (right > wa.Right) dx = wa.Right - right;
		if (left + dx < wa.Left) dx = wa.Left - left;
		if (bottom > wa.Bottom) dy = wa.Bottom - bottom;
		if (top + dy < wa.Top) dy = wa.Top - top;
		if (dx != 0) base.Location = new Point(base.Left + dx, base.Top);
		if (dy != 0) base.Location = new Point(base.Left, base.Top + dy);
		_bottomForm.Location = new Point(base.Right + gap, bottomTop + dy);

		_bottomMovingProgrammatic = false;
		_bottomAutoAligned = true;
		_ndsBottomBounds = _bottomForm.Bounds;
	}

	/// <summary>
	/// 程序自动移动/缩放了下屏：保持“自动”标记一小段时间，
	/// 让 Windows 稍后投递的 Move/ResizeEnd 不会把自动位置误判成用户手动位置。
	/// </summary>
	private void ArrangeThreeDsPortraitDual()
	{
		if (!_ndsDualScreen || !_threeDsPortrait || _bottomForm == null || _bottomForm.IsDisposed || !HasGame)
		{
			return;
		}
		FitMainNdsPortraitContentAspect();
		AlignBottomBelowMain();
		_bottomForm.TopInset = 0;
		HoldBottomAutoMove();
		Screen screen = Screen.FromRectangle(base.Bounds) ?? Screen.PrimaryScreen;
		Rectangle wa = screen.WorkingArea;
		int gap = Dpi.S(4);
		int groupW = base.Width + gap + _bottomForm.Width;
		int groupH = Math.Max(base.Height, _bottomForm.Height);
		int mainX = wa.Left + Math.Max(0, (wa.Width - groupW) / 2);
		int mainY = wa.Top + Math.Max(0, (wa.Height - groupH) / 2);
		int frame = Math.Max(0, _frameBorder);
		int menuH = (_menu != null && _menu.Visible) ? _menu.Height : 0;
		int mainScreenH = Math.Max(1, ClientSize.Height - menuH - frame);
		int bottomScreenH = Math.Max(1, _bottomForm.ClientSize.Height - frame);
		int mainScreenTop = mainY + MainNdsPortraitScreenTopOffset();
		int desiredBottomScreenTop = mainScreenTop + (mainScreenH - bottomScreenH) / 2;
		int bottomTop = desiredBottomScreenTop - BottomNdsPortraitScreenTopOffset();
		base.Location = new Point(mainX, mainY);
		_bottomForm.Location = new Point(base.Right + gap, bottomTop);
		int left = Math.Min(base.Left, _bottomForm.Left);
		int right = Math.Max(base.Right, _bottomForm.Right);
		int top = Math.Min(base.Top, _bottomForm.Top);
		int bottom = Math.Max(base.Bottom, _bottomForm.Bottom);
		int dx = 0, dy = 0;
		if (right > wa.Right) dx = wa.Right - right;
		if (left + dx < wa.Left) dx = wa.Left - left;
		if (bottom > wa.Bottom) dy = wa.Bottom - bottom;
		if (top + dy < wa.Top) dy = wa.Top - top;
		if (dx != 0) base.Location = new Point(base.Left + dx, base.Top);
		if (dy != 0) base.Location = new Point(base.Left, base.Top + dy);
		_bottomForm.Location = new Point(base.Right + gap, bottomTop + dy);
		_bottomAutoAligned = true;
		_ndsBottomBounds = _bottomForm.Bounds;
	}

	private void HoldBottomAutoMove()
	{
		_bottomMovingProgrammatic = true;
		if (_bottomAutoMoveTimer == null)
		{
			_bottomAutoMoveTimer = new System.Windows.Forms.Timer();
			_bottomAutoMoveTimer.Interval = 350;
			_bottomAutoMoveTimer.Tick += delegate
			{
				_bottomAutoMoveTimer.Stop();
				_bottomMovingProgrammatic = false;
			};
		}
		_bottomAutoMoveTimer.Stop();
		_bottomAutoMoveTimer.Start();
	}

	private void AutoFollowBottom()
	{
		/* 双窗口默认仍按上下对齐初始化，但用户拖动/缩放主窗口时不再自动带走下屏。
		   只在布局切换等显式操作里调用 AlignAndFitBottom。 */
		if (_ndsDualScreen && _bottomForm != null && !_bottomForm.IsDisposed)
		{
			UpdateBottomMenuState();
		}
	}

	private void UpdateBottomWindow()
	{
		if (!_ndsDualScreen || !IsTwoScreenPlatform || !HasGame || _smoke)
		{
			if (_bottomForm != null && !_bottomForm.IsDisposed)
			{
				if (_platform == RetroPlatform.WiiU) _wiiuBottomBounds = _bottomForm.Bounds;
				else _ndsBottomBounds = _bottomForm.Bounds;
				NdsBottomForm bottomForm = _bottomForm;
				_bottomForm = null;
				bottomForm.Hide();
				bottomForm.Dispose();
			}
			return;
		}
		if (_bottomForm != null && !_bottomForm.IsDisposed)
		{
			_bottomForm.ScreenScale = _scaleMode;
			if (_bottomForm.TopMost != _bottomTopmost)
			{
				_bottomForm.TopMost = _bottomTopmost;
			}
			if (_bottomForm.Chromeless != _ndsBottomChromeless)
			{
				_bottomForm.Chromeless = _ndsBottomChromeless;
			}
			if (_bottomForm.FullscreenMode != _ndsBottomFullscreen)
			{
				_bottomForm.FullscreenMode = _ndsBottomFullscreen;
			}
			UpdateBottomMenuState();
			return;
		}
		Rectangle bounds = (_platform == RetroPlatform.WiiU) ? _wiiuBottomBounds : _ndsBottomBounds;
		bool flag = !_bottomAutoAligned && bounds.Width >= 80 && bounds.Height >= 60;
		if (!flag)
		{
			Rectangle bounds2 = base.Bounds;
			if (_platform == RetroPlatform.WiiU)
			{
				/* WiiU 两屏没有固定间距：初始把 PAD 放在主窗口右侧、等高，
				   之后随便拖，主窗口移动不会把它带走。 */
				int padH = Math.Max(Dpi.S(150), bounds2.Height);
				int padW = Math.Max(Dpi.S(200), (int)Math.Round(padH * (double)ScreenGeometry.WiiUGamePadWidth / ScreenGeometry.WiiUGamePadHeight));
				bounds = new Rectangle(bounds2.Right + Dpi.S(4), bounds2.Top, padW, padH);
			}
			else
			{
				bounds = new Rectangle(bounds2.X, bounds2.Bottom + Dpi.S(4), Math.Max(Dpi.S(200), bounds2.Width), Math.Max(Dpi.S(150), (int)Math.Round((double)Math.Max(Dpi.S(200), bounds2.Width) * 3.0 / 4.0)));
			}
		}
		_bottomForm = new NdsBottomForm(_core, _scaleMode, bounds, _bottomTopmost, _frameBorder, _platform,
			BottomPortrait, BottomPortraitClockwise);
		_bottomForm.Chromeless = _ndsBottomChromeless;
		_bottomForm.CloseRequested += delegate
		{
			/* 关闭下屏窗口只是临时变成单窗口无缝模式；
			   偏好保持不变，下次启动仍按用户设置恢复双窗口。 */
			if (_platform == RetroPlatform.WiiU) _wiiuView = "Both";
			_ndsDualScreen = false;
			_ndsSplitView = false;
			try
			{
				SaveSettings(SettingsPath);
			}
			catch
			{
			}
			UpdateBottomWindow();
			Invalidate();
			ShowTitleInfo(_platform == RetroPlatform.WiiU
				? "已关闭 PAD 窗口（设置 → WiiU 可再打开）"
				: "已关闭下屏窗口（设置 → NDS 可再打开）");
		};
		_bottomForm.BoundsChanged += delegate
		{
			if (_bottomForm != null && !_bottomForm.IsDisposed)
			{
				if (_platform == RetroPlatform.WiiU) _wiiuBottomBounds = _bottomForm.Bounds;
				else _ndsBottomBounds = _bottomForm.Bounds;
				if (!_bottomMovingProgrammatic)
				{
					_bottomAutoAligned = false;
				}
			}
			UpdateBottomMenuState();
		};
		_bottomForm.AttachHost(this);
		_bottomForm.FormClosed += delegate
		{
			_bottomForm = null;
		};
		_bottomForm.Show();
		if (!flag)
		{
			_bottomAutoAligned = true;
			if (_platform == RetroPlatform.WiiU)
			{
				ArrangeWiiUDual();
			}
			else if (_ndsDualScreen && _ndsPortrait)
			{
				ArrangeNdsPortraitDual();
			}
			else
			{
				FitMainForDualStack();
				AlignAndFitBottom();
			}
		}
		if (_ndsBottomFullscreen && IsBottomOnOtherScreen())
		{
			_bottomForm.FullscreenMode = true;
		}
		UpdateBottomMenuState();
	}

	private static RectangleF ParseNormRect(string text, RectangleF fallback)
	{
		try
		{
			string[] array = (text ?? "").Split(',');
			if (array.Length != 4)
			{
				return fallback;
			}
			float val = float.Parse(array[0], CultureInfo.InvariantCulture);
			float val2 = float.Parse(array[1], CultureInfo.InvariantCulture);
			float num = float.Parse(array[2], CultureInfo.InvariantCulture);
			float num2 = float.Parse(array[3], CultureInfo.InvariantCulture);
			if (num <= 0.02f || num2 <= 0.02f)
			{
				return fallback;
			}
			return new RectangleF(Math.Max(0f, Math.Min(1f, val)), Math.Max(0f, Math.Min(1f, val2)), Math.Min(1f, num), Math.Min(1f, num2));
		}
		catch
		{
			return fallback;
		}
	}

	private static string NormRectToString(RectangleF r)
	{
		if (r.Width <= 0f || r.Height <= 0f)
		{
			return "";
		}
		return r.X.ToString("0.0000", CultureInfo.InvariantCulture) + "," + r.Y.ToString("0.0000", CultureInfo.InvariantCulture) + "," + r.Width.ToString("0.0000", CultureInfo.InvariantCulture) + "," + r.Height.ToString("0.0000", CultureInfo.InvariantCulture);
	}

	private void SaveSettings(string path)
	{
		Directory.CreateDirectory(_configDir);
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("bgimage=").Append((_backgroundImage == null) ? "" : _backgroundImage).Append('\n');
		PlatformData.AppendSettings(stringBuilder);
		stringBuilder.Append("scale=").Append((_scaleModeEnvApplied ? _scaleModeBeforeEnv : _scaleMode).ToString()).Append('\n');
		stringBuilder.Append("inactive=").Append(_inactiveMode.ToString()).Append('\n');
		stringBuilder.Append("volume=").Append(_volume).Append('\n');
		stringBuilder.Append("audiodevice=").Append(_audioDevice).Append('\n');
		stringBuilder.Append("fpscap=").Append(_fpsCap).Append('\n');
		stringBuilder.Append("speedaudio=").Append(_speedMuteAudio ? "mute" : "pitch").Append('\n');
		stringBuilder.Append("linkmode=").Append(_linkMode.ToString()).Append('\n');
		stringBuilder.Append("linkaddress=").Append((_linkAddress == null) ? "" : _linkAddress).Append('\n');
		stringBuilder.Append("linkport=").Append(_linkPort).Append('\n');
		stringBuilder.Append("bootanim=").Append(_bootAnimation ? "On" : "Off").Append('\n');
		stringBuilder.Append("gbmodel=").Append((_gbModelChoice == null) ? "Auto" : _gbModelChoice).Append('\n');
		stringBuilder.Append("gbpal=").Append((_gbPalette == null) ? "Grayscale" : _gbPalette).Append('\n');
		stringBuilder.Append("sgbborders=").Append(_sgbBorders ? "On" : "Off").Append('\n');
		stringBuilder.Append("ndslayout=").Append(_ndsLayout).Append('\n');
		stringBuilder.Append("ndsgap=").Append(_ndsScreenGap).Append('\n');
		stringBuilder.Append("ndstouch=").Append(_ndsTouchMode).Append('\n');
		stringBuilder.Append("ndsconsole=").Append(_ndsConsoleMode).Append('\n');
		stringBuilder.Append("ndsboot=").Append(_ndsBootDirectly ? "On" : "Off").Append('\n');
		stringBuilder.Append("ndsview=").Append(string.IsNullOrEmpty(_ndsViewPreference) ? "Split" : _ndsViewPreference).Append('\n');
		stringBuilder.Append("ndsportrait=Off").Append('\n');
		if (_bottomForm != null && !_bottomForm.IsDisposed)
		{
			_ndsBottomBounds = _bottomForm.Bounds;
		}
		stringBuilder.Append("ndsdual=").Append(_ndsViewPreference == "Free" ? "On" : "Off").Append('\n');
		stringBuilder.Append("threeddual=").Append(_threeDsDualPreference ? "On" : "Off").Append('\n');
		stringBuilder.Append("threedportrait=Off").Append('\n');
		stringBuilder.Append("ndsbottom=").Append(BoundsToString(_ndsBottomBounds)).Append('\n');
		stringBuilder.Append("wiiuview=").Append(string.IsNullOrEmpty(_wiiuView) ? "Both" : _wiiuView).Append('\n');
		stringBuilder.Append("wiiubottom=").Append(BoundsToString(_wiiuBottomBounds)).Append('\n');
		stringBuilder.Append("ndsbottomauto=").Append(_bottomAutoAligned ? "On" : "Off").Append('\n');
		stringBuilder.Append("ndsbottomtop=").Append(_bottomTopmost ? "On" : "Off").Append('\n');
		stringBuilder.Append("ndsbottomchromeless=").Append(_ndsBottomChromeless ? "On" : "Off").Append('\n');
		stringBuilder.Append("threed=").Append(string.IsNullOrEmpty(_3dMode) ? "off" : _3dMode).Append('\n');
		stringBuilder.Append("threedfactor=").Append(_3dFactor.ToString()).Append('\n');
		stringBuilder.Append("motion3d=").Append(_motion3d ? "On" : "Off").Append('\n');
		stringBuilder.Append("motionspeed=").Append(_motionSpeed.ToString("0.0")).Append('\n');
		stringBuilder.Append("motionreturn=").Append(_motionReturn.ToString("0.0")).Append('\n');
		stringBuilder.Append("micsrc=").Append(string.IsNullOrEmpty(_micSource) ? "none" : _micSource).Append('\n');
		stringBuilder.Append("camimage=").Append(_camImage ?? "").Append('\n');
		for (int i = 0; i < _recent.Count && i < 10; i++)
		{
			stringBuilder.Append("recent").Append(i).Append('=')
				.Append(_recent[i])
				.Append('\n');
		}
		stringBuilder.Append("ndsfreetop=").Append(NormRectToString(_ndsTopNorm)).Append('\n');
		stringBuilder.Append("ndsfreebottom=").Append(NormRectToString(_ndsBottomNorm)).Append('\n');
		stringBuilder.Append("ndsgba=").Append((_ndsGbaPath == null) ? "" : _ndsGbaPath).Append('\n');
		stringBuilder.Append("ndsgbaask=").Append(_ndsGbaAsk ? "On" : "Off").Append('\n');
		stringBuilder.Append("ndsinterp=").Append(_ndsAudioInterp).Append('\n');
		stringBuilder.Append("pspres=").Append(string.IsNullOrEmpty(_pspResolution) ? "480x272" : _pspResolution).Append('\n');
		stringBuilder.Append("pspcpu=").Append(string.IsNullOrEmpty(_pspCpuCore) ? "JIT" : _pspCpuCore).Append('\n');
		stringBuilder.Append("pspfs=").Append(_pspAutoFrameSkip ? "On" : "Off").Append('\n');
		stringBuilder.Append("pspfastmem=").Append(_pspFastMemory ? "On" : "Off").Append('\n');
		stringBuilder.Append("pspdup=").Append(_pspFrameDup ? "On" : "Off").Append('\n');
		stringBuilder.Append("ssregion=").Append(string.IsNullOrEmpty(_ssRegion) ? "auto" : _ssRegion).Append('\n');
		stringBuilder.Append("sscart=").Append(string.IsNullOrEmpty(_ssCart) ? "auto" : _ssCart).Append('\n');
		stringBuilder.Append("psmemcard=").Append(string.IsNullOrEmpty(_psMemoryCardPath) ? MemoryCardManager.DefaultCardPath : _psMemoryCardPath).Append('\n');
		stringBuilder.Append("pscard2=").Append(string.IsNullOrEmpty(_psCard2Path) ? Path.Combine(StorageLayout.PlatformSaveRoot(RetroPlatform.PS), "memorycard2.mcd") : _psCard2Path).Append('\n');
		foreach (KeyValuePair<string, bool> kv in _rewindOn)
		{
			stringBuilder.Append("rewind_on_").Append(kv.Key).Append('=').Append(kv.Value ? "1" : "0").Append('\n');
		}
		foreach (KeyValuePair<string, int> kv in _rewindSec)
		{
			stringBuilder.Append("rewind_sec_").Append(kv.Key).Append('=').Append(kv.Value).Append('\n');
		}
		stringBuilder.Append("pad1=").Append(_pad1Index).Append('\n');
		stringBuilder.Append("pad2=").Append(_pad2Index).Append('\n');
		stringBuilder.Append("rumble=").Append(_rumbleEnabled ? "On" : "Off").Append('\n');
		stringBuilder.Append("padspeaker=").Append(_padSpeakerEnabled ? "On" : "Off").Append('\n');
		stringBuilder.Append("padbattery=").Append(_showPadBattery ? "On" : "Off").Append('\n');
		stringBuilder.Append("rewindcalib=").Append(_rewindCalibEnabled ? "On" : "Off").Append('\n');
		stringBuilder.Append("psvstateexperiment=").Append(_psvStateExperiment ? "On" : "Off").Append('\n');
		stringBuilder.Append("windowfree=").Append(_windowFree ? "On" : "Off").Append('\n');
		stringBuilder.Append("language=").Append(string.IsNullOrEmpty(_language) ? "zh-CN" : _language).Append('\n');
		stringBuilder.Append("lastRomDir=").Append((_lastRomDir == null) ? "" : _lastRomDir).Append('\n');
		File.WriteAllText(path, stringBuilder.ToString(), Encoding.UTF8);
	}

	private static string ScaleModeLabel(ScaleMode mode)
	{
		return mode switch
		{
			ScaleMode.Integer => "整数倍", 
			ScaleMode.Fit => "等比缩放", 
			ScaleMode.Stretch => "拉伸", 
			_ => "", 
		};
	}

	private void ShowAbout()
	{
		string text = ((_core == null) ? "(未加载)" : (_core.CoreName + " " + _core.CoreVersion));
		string text2 = "(未启用)";
		if (_core != null && _core.AudioOpen)
		{
			text2 = _core.AudioOutputName + " / " + _core.AudioRate + " Hz / " + _volume + "%";
		}
		MessageBox.Show("RetroTool 0.8（GBA / GB 原型）\r\n\r\n核心：" + text + "\r\n音频：" + text2 + "\r\n构建：" + File.GetLastWriteTime(Application.ExecutablePath).ToString("yyyy-MM-dd HH:mm") + "\r\n\r\n开源项目，GPLv3。\r\nROM 与 BIOS 需自备。", "关于", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
	}

	private void FlushNdsSaveOnClose()
	{
		if (_core == null || !_core.HasGame || _platform != RetroPlatform.NDS)
		{
			return;
		}
		float audioVolume = 1f;
		try
		{
			audioVolume = _core.AudioVolume;
			_core.AudioVolume = 0f;
			DateTime dateTime = DateTime.Now.AddMilliseconds(3200.0);
			while (DateTime.Now < dateTime)
			{
				_core.Run();
				Thread.Sleep(8);
			}
		}
		catch
		{
		}
		finally
		{
			try
			{
				_core.AudioVolume = audioVolume;
			}
			catch
			{
			}
		}
	}

	/* 定时器精度：WinForms 的 Timer 底层是 SetTimer，默认精度 15.6ms。
	   不把精度提到 1ms，Interval=4 也只会按 ~15.6ms 走（实测轮询只有 50–63 次/秒）。
	   顺带把渲染循环的 Sleep/等待精度也提上去，帧间隔抖动更小。 */
	[DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint ms);
	[DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint ms);
	private bool _timerResRaised;

	private void RaiseTimerResolution()
	{
		if (_timerResRaised) return;
		try { timeBeginPeriod(1); _timerResRaised = true; } catch { }
	}

	/* 手柄高速轮询：WM_TIMER 是消息队列里优先级最低的消息，UI 线程只要一直在画帧
	   （每 16.7ms 一次 WM_PAINT），SetTimer 的 tick 就会被饿死——实测把 WinForms Timer
	   设成 4ms 后，实际轮询也只有 ~65 次/秒（其中 60 次还是 OnPaint 末尾补的那一次）。
	   所以改用线程池定时器：到点就往 UI 线程 Post 一个"轮询"委托。投递消息优先于 WM_TIMER，
	   UI 线程会很快处理（实测出帧→绘制只有 0.2ms，说明这条路径不堵）。
	   SDL 仍然只在 UI 线程调用（渲染线程调 SDL 会漏 USER 句柄，见 3.20）。 */
	/* RETROTOOL_LEGACY_POLL=1：回到旧的 15ms 定时器轮询（A/B 对照用） */
	private readonly bool _legacyPoll = Environment.GetEnvironmentVariable("RETROTOOL_LEGACY_POLL") == "1";
	private System.Threading.Timer _padTimer;
	private int _padPollPosted;

	/* 跑帧前同步取一次新鲜手柄状态：轮询本身只要 0.11ms，卡的是"相位"——
	   后台定时器与 60Hz 帧不同步，最坏要等一个完整帧（16.7ms）才轮到下一次采样。
	   这里由渲染线程投递一个轮询到 UI 线程并最多等 timeoutMs（SDL 只能在 UI 线程调）。
	   超时就用现有快照继续跑帧，绝不会把帧卡住。 */
	private readonly System.Threading.AutoResetEvent _padPollDone = new System.Threading.AutoResetEvent(false);
	private int _padPollRequested;
	private int _freshPadRequests;
	private int _freshPadTimeouts;

	private void RequestFreshPad(int timeoutMs)
	{
		if (_legacyPoll || _padTimer == null || !HasGame) return;
		/* 不用"只能有一个在飞"的门闩：后台定时器可能刚好有一个在排队，那时若直接返回
		   就等于拿旧快照跑帧（实测 padAge 会从 0.1ms 退化到 5ms）。这里每次重新要一个，
		   代价只有 0.1ms。 */
		_padPollDone.Reset();
		try
		{
			BeginInvoke((MethodInvoker)delegate
			{
				PollGamepad(true);
				_padPollDone.Set();
			});
			_freshPadRequests++;
			if (!_padPollDone.WaitOne(timeoutMs)) _freshPadTimeouts++;
		}
		catch
		{
		}
	}

	private void StartPadPoller()
	{
		if (_pollOnEmuThread || _padTimer != null) return;
		_padTimer = new System.Threading.Timer(delegate
		{
			/* 队列里已经有一个待处理的轮询就不再加，避免把 UI 消息队列灌满拖慢绘制 */
			if (System.Threading.Interlocked.Exchange(ref _padPollPosted, 1) != 0) return;
			try
			{
				BeginInvoke((MethodInvoker)delegate
				{
					System.Threading.Interlocked.Exchange(ref _padPollPosted, 0);
					PollGamepad();
				});
			}
			catch
			{
				System.Threading.Interlocked.Exchange(ref _padPollPosted, 0);
			}
		}, null, 4, 4);
	}

	protected override void OnFormClosing(FormClosingEventArgs e)
	{
		if (_padTimer != null) { try { _padTimer.Dispose(); _padTimer = null; } catch { } }
		if (_timerResRaised)
		{
			try { timeEndPeriod(1); } catch { }
			_timerResRaised = false;
		}
		LoadTrace("closing begin " + _platform);
		if (_platform == RetroPlatform.PSV)
		{
			try { SaveSram(); } catch { }
			try { TerminateProcess(GetCurrentProcess(), 0); } catch { }
			Environment.Exit(0);
		}
		CardUsage.Clear();
		/* 镜像到核心子目录的 BIOS 是临时的：退出时清掉（崩溃/断电留下的清单下次启动清）。 */
		BiosMirror.CleanAll();
		if (_platform == RetroPlatform.GameCube || _platform == RetroPlatform.Wii)
		{
			/* Dolphin 的 GL 线程在进程收尾时会和 NVIDIA 驱动打架（nvoglv64.dll 0xC0000005）。
			   存档由核心自己写；这里停掉模拟线程后直接结束进程，避免崩溃弹窗/卡死。 */
			_running = false;
			try { if (_thread != null && _thread.IsAlive) _thread.Join(1500); } catch { }
			LoadTrace("closing exit");
			/* Environment.Exit 会等 CLR 收尾（Dolphin 的线程持有 loader lock 时会卡死），
			   直接 TerminateProcess 才是确定能退出的做法。 */
			try { TerminateProcess(GetCurrentProcess(), 0); } catch { }
			Environment.Exit(0);
		}
		StopRumble();
		if (_memoryForm != null && !_memoryForm.IsDisposed)
		{
			_memoryForm.Close();
		}
		_running = false;
		bool flag = true;
		if (_thread != null && _thread.IsAlive)
		{
			flag = _thread.Join(2000);
		}
		if (flag)
		{
			try
			{
				SaveSram();
			}
			catch
			{
			}
		}
		if (_platform == RetroPlatform.PSV && _core != null && _core.VulkanActive)
		{
			LoadTrace("closing psv vulkan exit");
			try { TerminateProcess(GetCurrentProcess(), 0); } catch { }
			Environment.Exit(0);
		}
		if (_platform == RetroPlatform.Dreamcast || _platform == RetroPlatform.PS3 ||
			_platform == RetroPlatform.NGage)
		{
			/* Flycast 的退出收尾（GL/音频线程 + DLL 卸载）会 0xC0020001（KERNELBASE.dll，实测关窗必崩）；
			   RPCS3 libretro 的析构会 fatal error: Verification failed (fixed_typemap ~manual_typemap)，实测关窗必崩。
			   EKA2L1 libretro（N-Gage）：前端先销毁 GL 上下文再调 retro_unload_game，实测 0xC0000005；
			   teardown.log 显示崩在 glHost dispose 之后的 unload begin。存档/固件数据已在上面落盘，直接结束进程。
			   存档/固件数据已在上面 SaveSram 落盘，直接结束进程。 */
			LoadTrace("closing dc/ps3/ngage exit");
			try { TerminateProcess(GetCurrentProcess(), 0); } catch { }
			Environment.Exit(0);
		}
		if (_ndsLinkRole > 0)
		{
			StopNdsLink();
		}
		if (_threeDsLinkRole > 0)
		{
			StopThreeDsLink();
		}
		if (_bottomForm != null && !_bottomForm.IsDisposed)
		{
			_ndsBottomBounds = _bottomForm.Bounds;
			try
			{
				_bottomForm.Dispose();
			}
			catch
			{
			}
			_bottomForm = null;
		}
		if (flag && _core != null && _core.HasGame && _platform == RetroPlatform.NDS && !_core.NetpacketSupported)
		{
			Hide();
			FlushNdsSaveOnClose();
		}
		if (_timer != null)
		{
			_timer.Stop();
		}
		if (_titleTimer != null)
		{
			_titleTimer.Stop();
			_titleTimer.Dispose();
			_titleTimer = null;
		}
		if (_overlayFont != null)
		{
			_overlayFont.Dispose();
			_overlayFont = null;
		}
		if (_osdFont != null)
		{
			_osdFont.Dispose();
			_osdFont = null;
		}
		if (_noRomFont != null)
		{
			_noRomFont.Dispose();
			_noRomFont = null;
		}
		if (_core != null && flag && !_coreDisposedOnEmuThread)
		{
			_core.Dispose();
			_core = null;
			LibretroCore.ActiveCoreLoaded = false;
		}
		/* PCSX2 释放文件句柄后再回写一次 PS2 卡（SaveSram 时它可能还占着 Mcd00x.ps2）。 */
		if (_platform == RetroPlatform.PS2) CopyBackPs2Cards();
		/* Dolphin 的 GL 线程在进程收尾时会和 NVIDIA 驱动打架（nvoglv64.dll 0xC0000005），
		   smoke/正常关窗都复现。存档已在上面落盘，GC/Wii 直接结束进程，避免崩溃弹窗。 */
		if (_platform == RetroPlatform.GameCube || _platform == RetroPlatform.Wii)
		{
			Environment.Exit(0);
		}
		base.OnFormClosing(e);
	}
}
}
