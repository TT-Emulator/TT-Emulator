using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace RetroTool
{
    internal enum RetroPixelFormat
    {
        F0RGB1555 = 0,
        XRGB8888 = 1,
        RGB565 = 2
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RetroGameInfo
    {
        public IntPtr path;
        public IntPtr data;
        public UIntPtr size;
        public IntPtr meta;
    }

    /// <summary>
    /// 核心通过 SET_INPUT_DESCRIPTORS 发来的“这个游戏实际有哪些按键”。
    /// 街机就靠它拿到 FBNeo 给每个键分配的 RetroPad 按钮位（不同基板/不同游戏不一样）。
    /// </summary>
    internal sealed class InputDescriptor
    {
        public int Port;
        public int Device;
        public int Index;
        public int Id;
        public string Description;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RetroInputDescriptor
    {
        public uint port;
        public uint device;
        public uint index;
        public uint id;
        public IntPtr description;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RetroControllerDescription
    {
        public IntPtr desc;
        public uint id;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RetroControllerInfo
    {
        public IntPtr types;
        public uint num_types;
    }

    /// <summary>核心通过 SET_SUBSYSTEM_INFO 发来的“多卡内容”描述（NDS：Slot 1 NDS + Slot 2 GBA）。</summary>
    internal sealed class SubsystemInfo
    {
        public string Desc;
        public string Ident;
        public int NumRoms;
        public string Extensions;
        public bool NeedFullpath;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DiskControlCallback
    {
        public IntPtr SetEjectState;
        public IntPtr GetEjectState;
        public IntPtr GetImageIndex;
        public IntPtr SetImageIndex;
        public IntPtr GetNumImages;
        public IntPtr GetInitialImage;
        public IntPtr AddImageIndex;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct DiskControlExtCallback
    {
        public DiskControlCallback Base;
        public IntPtr SetInitialImage;
        public IntPtr GetImagePath;
        public IntPtr GetImageLabel;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RetroSubsystemInfo
    {
        public IntPtr desc;
        public IntPtr ident;
        public IntPtr roms;
        public uint num_roms;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RetroSubsystemRomInfo
    {
        public IntPtr desc;
        public IntPtr extensions;
        [MarshalAs(UnmanagedType.I1)] public bool need_fullpath;
        [MarshalAs(UnmanagedType.I1)] public bool block_extract;
        [MarshalAs(UnmanagedType.I1)] public bool required;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RetroSystemInfo
    {
        public IntPtr library_name;
        public IntPtr library_version;
        public IntPtr valid_extensions;
        [MarshalAs(UnmanagedType.I1)] public bool need_fullpath;
        [MarshalAs(UnmanagedType.I1)] public bool block_extract;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RetroGameGeometry
    {
        public uint base_width;
        public uint base_height;
        public uint max_width;
        public uint max_height;
        public float aspect_ratio;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RetroSystemTiming
    {
        public double fps;
        public double sample_rate;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RetroSystemAvInfo
    {
        public RetroGameGeometry geometry;
        public RetroSystemTiming timing;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RetroMemoryDescriptor
    {
        public ulong flags;
        public IntPtr ptr;
        public UIntPtr offset;
        public UIntPtr start;
        public UIntPtr select;
        public UIntPtr disconnect;
        public UIntPtr len;
        public IntPtr addrspace;
    }

    internal sealed class MemoryRegion
    {
        public string Name;
        public uint Address;
        public IntPtr Pointer;
        public int Length;

        public override string ToString()
        {
            return string.Format("{0}  0x{1:X8}  {2} KB", Name, Address, Length / 1024);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate bool EnvCb(uint cmd, IntPtr data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void VideoCb(IntPtr data, uint width, uint height, UIntPtr pitch);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void AudioSampleCb(short left, short right);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate UIntPtr AudioBatchCb(IntPtr data, UIntPtr frames);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void InputPollCb();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate short InputStateCb(uint port, uint device, uint index, uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void SetEnvFn(EnvCb cb);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void SetVideoFn(VideoCb cb);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void SetAudioSampleFn(AudioSampleCb cb);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void SetAudioBatchFn(AudioBatchCb cb);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void SetInputPollFn(InputPollCb cb);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void SetInputStateFn(InputStateCb cb);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate bool RumbleSetStateFn(uint port, uint effect, ushort strength);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void VoidFn();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void RtcFlushFn();

    /// <summary>RetroTool 扩展：直接选择核心的屏幕布局（0=电视 1=PAD 2=左右 3=上下 4=画中画 5=电视+PAD 原生合帧）。</summary>
    internal delegate void ScreenLayoutFn(uint layout);

    /// <summary>RetroTool 扩展：WiiU 软件键盘是否在等待输入。</summary>
    [return: MarshalAs(UnmanagedType.I1)]
    internal delegate bool BoolFn();

    /// <summary>RetroTool 扩展：核心已经画了多少帧 Cemu 自带的 imgui 软键盘。</summary>
    internal delegate uint UInt32Fn();

    /// <summary>libretro 键盘回调（RETRO_ENVIRONMENT_SET_KEYBOARD_CALLBACK）。</summary>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void KeyboardEventCb(bool down, uint keycode, uint character);

    [StructLayout(LayoutKind.Sequential)]
    internal struct RetroKeyboardCallback
    {
        public IntPtr keyboard_event;
    }    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void GetSystemInfoFn(out RetroSystemInfo info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void GetAvInfoFn(out RetroSystemAvInfo info);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate bool LoadGameFn(ref RetroGameInfo info);
    internal delegate bool LoadGameSpecialFn(uint gameType, IntPtr info, UIntPtr numInfo);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate UIntPtr SizeFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate bool SerializeFn(IntPtr data, UIntPtr size);
    /* Azahar ttrewind 改造核心的快速倒带快照导出（可选，没有就返回 null）。 */
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate IntPtr FastStateSaveFn(out UIntPtr size, out int ms);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal delegate bool FastStateSaveIntoFn(IntPtr dst, UIntPtr cap, out UIntPtr size, out int ms);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal delegate bool FastStateLoadFn(IntPtr data, UIntPtr size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void FastDeltaVoidFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal delegate bool FastDeltaSaveIntoFn(IntPtr dst, UIntPtr cap, out UIntPtr size, out int ms);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal delegate bool FastDeltaRestoreFn(IntPtr target, UIntPtr targetSize, IntPtr reversePtrs,
        IntPtr reverseSizes, UIntPtr reverseCount);
    /* Azahar 本地联机扩展（RetroTool 自编译核心才有）：本地双开房间的启动/停止/计数。 */
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal delegate bool LocalLinkStartFn(int role, int port, uint token);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void LocalLinkStopFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void LocalLinkStatsFn(out ulong tx, out ulong rx, out int role, out int memberState);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate IntPtr MemDataFn(uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate UIntPtr MemSizeFn(uint id);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void SetControllerFn(uint port, uint device);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate bool DiskSetEjectFn(bool ejected);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate bool DiskGetEjectFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate uint DiskGetImageFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate bool DiskSetImageFn(uint index);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate uint DiskGetNumImagesFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate uint DiskGetInitialImageFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate bool DiskAddImageFn(uint index);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate bool DiskSetInitialImageFn(uint index, IntPtr path);
    /// <summary>联机时让核心在“等音频”的空档里处理一次链路收发（核心导出，旧核心没有）。</summary>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int PumpLinkFn(int timeoutMs);
    /// <summary>帧锁步：等对端也走到同一帧（核心导出，旧核心没有）。</summary>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int SyncFrameFn(int frame, int timeoutMs);
    /// <summary>只推进联机连接/握手，不跑模拟帧（核心导出，旧核心没有）。</summary>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int ServiceLinkFn(int timeoutMs);

    // ---- libretro netpacket（NDS 本地无线 = melonDS DS 的 LAN multiplayer）----
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void NetpacketStartFn(ushort clientId, IntPtr sendFn, IntPtr pollReceiveFn);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void NetpacketSendFn(int flags, IntPtr buf, UIntPtr len, ushort clientId);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void NetpacketReceiveFn(IntPtr buf, UIntPtr len, ushort clientId);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void NetpacketPollReceiveFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void NetpacketVoidFn();
    /// <summary>RetroTool 自编核心：让阻塞在等包里的 emulation worker 立即安全返回。</summary>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void NetpacketCancelFn();

    [StructLayout(LayoutKind.Sequential)]
    internal struct RetroNetpacketCallback
    {
        public IntPtr start;
        public IntPtr receive;
        public IntPtr stop;
        public IntPtr poll;
        public IntPtr connected;
        public IntPtr disconnected;
        public IntPtr protocol_version;
    }

    /// <summary>从 SET_CORE_OPTIONS(_V2) 捕获的核心选项定义（供专业设置/功能矩阵使用）。</summary>
    internal sealed class CoreOptionDef
    {
        public string Key;
        public string Desc;
        public string Info;
        public string Category;
        public string DefaultValue;
        public readonly List<KeyValuePair<string, string>> Values = new List<KeyValuePair<string, string>>();
        public override string ToString()
        {
            return string.IsNullOrEmpty(Category) ? Key : Category + " / " + Key;
        }
    }
    internal sealed class LibretroCore : IDisposable
    {
        private const uint DEVICE_JOYPAD = 1;
        private const uint DEVICE_NONE = 0;
        private const uint DEVICE_POINTER = 6;
        private const uint DEVICE_ANALOG = 5;
        private const uint DEVICE_KEYBOARD = 3;
        private const uint MEMORY_SAVE_RAM = 0;
        private const uint MEMORY_RTC = 1;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string lpFileName);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string lpProcName);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FreeLibrary(IntPtr hModule);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetDllDirectory(string lpPathName);

        private IntPtr _handle;
        private string _corePath;

        private SetEnvFn _setEnv;
        private SetVideoFn _setVideo;
        private SetAudioSampleFn _setAudioSample;
        private SetAudioBatchFn _setAudioBatch;
        private SetInputPollFn _setInputPoll;
        private SetInputStateFn _setInputState;
        private VoidFn _init;
        private VoidFn _deinit;
        private GetSystemInfoFn _getSystemInfo;
        private GetAvInfoFn _getAvInfo;
        private LoadGameFn _loadGame;
        private LoadGameSpecialFn _loadGameSpecial;
        private VoidFn _unloadGame;
        private VoidFn _run;
        private VoidFn _reset;
        private SizeFn _serializeSize;
        private SerializeFn _serialize;
        private SerializeFn _unserialize;
        private FastStateSaveFn _fastStateSave;
        private FastStateSaveIntoFn _fastStateSaveInto;
        private FastStateLoadFn _fastStateLoad;
        private FastDeltaVoidFn _fastDeltaReset;
        private FastDeltaVoidFn _fastDeltaSyncShadow;
        private FastDeltaSaveIntoFn _fastDeltaSaveInto;
        private FastDeltaRestoreFn _fastDeltaRestore;
        private LocalLinkStartFn _localLinkStart;
        private LocalLinkStopFn _localLinkStop;
        private LocalLinkStatsFn _localLinkStats;
        private MemDataFn _getMemoryData;
        private MemSizeFn _getMemorySize;
        private SetControllerFn _setControllerPort;
        private DiskSetEjectFn _diskSetEject;
        private DiskGetEjectFn _diskGetEject;
        private DiskGetImageFn _diskGetImage;
        private DiskSetImageFn _diskSetImage;
        private DiskGetNumImagesFn _diskGetNumImages;
        private PumpLinkFn _pumpLink;
        private RtcFlushFn _rtcFlush;
        private ScreenLayoutFn _setScreenLayout;
        private BoolFn _swkbdActive;
        private UInt32Fn _swkbdNativeFrames;
        private KeyboardEventCb _keyboardEventCb;
        private SyncFrameFn _syncFrame;
        private ServiceLinkFn _serviceLink;

        // netpacket：核心通过 SET_NETPACKET_INTERFACE 交来的回调（NDS 本地无线用）
        private RetroNetpacketCallback _netpacketCb;
        private NetpacketSendFn _npSendCb;
        private NetpacketReceiveFn _npRecvCb;
        private NetpacketVoidFn _npStopCb;
        private NetpacketVoidFn _npPollCb;
        private NetpacketCancelFn _npCancel;
        private int _npClientId = -1;
        private string _username = "RetroTool";

        // ---- NDS 联机异步模拟（模拟线程与呈现线程解耦，见 3.3 §2.43）----
        // 核心的 MP 等包（NextPacketBlock）仍保留原来的同步语义；它只负责在独立线程上
        // 跑 retro_run，前端每 16.7ms 的 Run() 变成一次“呈现 tick”。模拟允许比显示多
        // 跑几帧作为抖动缓冲，worker 的慢帧不会阻塞呈现和音频输出。
        private System.Threading.Thread _npWorker;
        private readonly object _npWorkerGate = new object();
        private volatile bool _npWorkerStop;
        private volatile bool _npAsyncActive;
        private long _npAsyncCompleted;
        private long _npAsyncPresented;
        private long _npAsyncUnderflows;
        private int _npAsyncLead = 4;

        /// <summary>netpacket 传输层（null = 不联机）。由前端在 StartNetpacket 之前设置。</summary>
        public NdsLinkTransport NdsLink;

        /// <summary>核心是否支持 netpacket（melonDS DS 支持；老 melonDS 不支持）。</summary>
        public bool NetpacketSupported { get { return _netpacketCb.start != IntPtr.Zero; } }

        public bool NetpacketActive { get { return _npClientId >= 0; } }

        public int NetpacketClientId { get { return _npClientId; } }

        /// <summary>核心交给前端的包数 / 交给核心的包数（诊断用）。</summary>
        public long NetpacketSent;
        public long NetpacketPolls;
        public long NetpacketFlushes;
        public double NetpacketWaitSpanMs;
        public double NetpacketWaitMaxMs;
        public long NetpacketPollBursts;
        public long NetpacketReceived;

        /// <summary>当前自编核心是否导出了中止等包的 API（旧核心/官方核心为 false）。</summary>
        public bool NetpacketAsyncSupported { get { return _npCancel != null; } }
        /// <summary>异步模拟 worker 是否正在运行。</summary>
        public bool NetpacketAsyncActive { get { return _npAsyncActive; } }
        public int NetpacketAsyncLead { get { return _npAsyncLead; } }
        public long NetpacketAsyncCompleted { get { return System.Threading.Interlocked.Read(ref _npAsyncCompleted); } }
        public long NetpacketAsyncPresented { get { return System.Threading.Interlocked.Read(ref _npAsyncPresented); } }
        public long NetpacketAsyncUnderflows { get { return System.Threading.Interlocked.Read(ref _npAsyncUnderflows); } }
        /// <summary>测试探针用：异步 worker 每次跑第 index 帧（0 起）之前回调，便于按模拟帧号注入脚本输入。</summary>
        public Action<long> NetpacketAsyncBeforeFrame;

        /// <summary>前端用户名（netpacket 的 MAC 由它派生，两个实例必须不同）。</summary>
        public string Username
        {
            get { return _username; }
            set { _username = string.IsNullOrEmpty(value) ? "RetroTool" : value; }
        }

        private EnvCb _envCb;
        private VideoCb _videoCb;
        private AudioSampleCb _audioSampleCb;
        private AudioBatchCb _audioBatchCb;
        private InputPollCb _inputPollCb;
        private InputStateCb _inputStateCb;
        private RumbleSetStateFn _rumbleSetStateCb;
        public event Action<uint, uint, ushort> Rumble;
        public bool RumbleEnabled = true;

        /* ---- 核心日志（RETRO_ENVIRONMENT_GET_LOG_INTERFACE） ----
           PPSSPP 等核心只有拿到日志接口才会打开自己的日志；没有它，核心启动失败/卡住时
           前端什么都看不到。回调是 C 的变参函数；PPSSPP 固定按 ("[%s] %s", 两个字符串)
           调用，这里按格式串里 %s 的个数取参数，其余情况只打印格式串。 */
        /* x64 cdecl 变参：level/fmt 之后的前 4 个参数在寄存器/栈上，按固定参数读。
           FBNeo 的 “ROM at index %d with name %s and CRC 0x%08x is required” 需要 3 个。 */
        private delegate void LogPrintfCb(int level, IntPtr fmt, IntPtr arg1, IntPtr arg2, IntPtr arg3, IntPtr arg4);
        private static readonly LogPrintfCb LogPrintfKeepAlive = CoreLogPrintf;
        private static readonly object CoreLogLock = new object();
        /* 核心日志默认只丢弃：melonDS 这类核心每帧都打日志，逐条写文件会把模拟拖到
           几 fps（实测 NDS 冒烟 30 秒都退不出来）。排查时设 RETROTOOL_CORE_LOG=1 才落盘。
           PSV 即时存档实验打开时会由菜单自动打开（测试需要 notes\core.log 里的诊断行）。 */
        private static bool CoreLogToFile =
            Environment.GetEnvironmentVariable("RETROTOOL_CORE_LOG") == "1";

        /// <summary>PSV 即时存档实验打开时自动开启核心日志落盘（否则用户从资源管理器启动拿不到诊断）。</summary>
        public static void SetCoreLogToFile(bool on)
        {
            if (!on) return;
            CoreLogToFile = true;
            /* 由实验打开的日志要"安静"模式：present-src / retro_run.* 是每帧级别的行
               （实测约 26 行/秒），逐行 File.AppendAllText 会在渲染热路径上反复开关文件，
               可能造成卡顿甚至贴图抖动。存档诊断需要的是 unserialize/kstate/veh 那些行。 */
            CoreLogQuiet = true;
        }

        /* 安静模式：丢掉每帧级别的高频行，其余照常 */
        private static bool CoreLogQuiet;

        private readonly List<IntPtr> _envStrings = new List<IntPtr>();
        private readonly Dictionary<string, string> _coreOptions = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly List<CoreOptionDef> _coreOptionDefs = new List<CoreOptionDef>();
        public IReadOnlyList<CoreOptionDef> CoreOptions { get { return _coreOptionDefs; } }
        private readonly bool[] _buttons = new bool[16];
        private readonly bool[] _buttons2 = new bool[16];
        /* N64 最多 4 个手柄口、NGC 也是 4 口：port0~3 都保留一套按钮/摇杆。 */
        private readonly bool[] _buttons3 = new bool[16];
        private readonly bool[] _buttons4 = new bool[16];
        private const int MaxPorts = 4;

        private bool[] PadFor(uint port)
        {
            switch (port)
            {
                case 0: return _buttons;
                case 1: return _buttons2;
                case 2: return _buttons3;
                case 3: return _buttons4;
                default: return null;
            }
        }
        private readonly int[] _inputHits = new int[16];

        /// <summary>核心输入回调里看到该按钮为按下的累计次数（诊断用）。</summary>
        public int GetInputHits(int id)
        {
            return (id >= 0 && id < _inputHits.Length) ? System.Threading.Volatile.Read(ref _inputHits[id]) : 0;
        }
        private RetroPixelFormat _pixelFormat = RetroPixelFormat.F0RGB1555;
        private RetroSystemInfo _systemInfo;
        private RetroSystemAvInfo _av;
        private string _systemDir;

        /// <summary>系统目录（核心通过 GET_SYSTEM_DIRECTORY 拿）。3DS 用 system\3ds\（放 sysdata 等）。</summary>
        public string SystemDirectory
        {
            get { return _systemDir; }
            set
            {
                if (string.IsNullOrEmpty(value)) return;
                _systemDir = value;
                try { Directory.CreateDirectory(_systemDir); } catch { }
            }
        }
        private string _saveDir;
        private string _defaultSaveDir;
        private bool _loaded;

        private AudioPlayer _audio;
        private readonly short[] _sampleBuf = new short[1024];
        private int _sampleCount;
        private int _audioTapBatches;
        private readonly List<MemoryRegion> _memoryRegions = new List<MemoryRegion>();

        public bool UseAudio = true;
        public volatile bool MuteAudio;
        /// <summary>PS1 核心只走软件渲染；拒绝 SET_HW_RENDER，避免 SwanStation 建 GL 后黑屏。</summary>
        public bool AllowHwRender = true;
        /// <summary>PS3：拒绝 Vulkan 的 SET_HW_RENDER，让 RPCS3 走“帧拷回内存”的软件呈现。</summary>
        public bool RejectVulkan;
        public bool VulkanActive { get { return _vulkanHost != null; } }
        /// <summary>核心通过 RETRO_ENVIRONMENT_SHUTDOWN 请求收尾（Vulkan 设备丢失时）。</summary>
        public volatile bool ShutdownRequested;
        private VulkanHost _vulkanHost;
        private IntPtr _vulkanNegotiation;
        /// <summary>Vulkan 设备是否已按协商接口建好（见 case 41 的延迟创建）。</summary>
        private bool _vulkanDeviceCreated;
        /// <summary>诊断用：硬件渲染核心不回读 FBO（排查“卡在 glReadPixels”时设 true）。</summary>
        public bool SkipHwReadback;
        /// <summary>诊断：非空时每隔 N 帧把“核心原始帧”（不经过窗口缩放）存成 PNG。</summary>
        public string FrameDumpDir;
        /// <summary>当前帧尺寸（核心原始分辨率），供“原生 1×”窗口使用。</summary>
        public Size FrameSize
        {
            get { return new Size(_frameW, _frameH); }
        }
        private int _frameDumpCounter;

        private void MaybeDumpFrame()
        {
            if (string.IsNullOrEmpty(FrameDumpDir)) return;
            int n = System.Threading.Interlocked.Increment(ref _frameDumpCounter);
            int every = 300;
            int.TryParse(Environment.GetEnvironmentVariable("RETROTOOL_DUMP_FRAME_EVERY"), out every);
            if (every < 1) every = 300;
            if (n % every != 0) return;
            try
            {
                lock (FrameLock)
                {
                    if (_frame == null) return;
                    Directory.CreateDirectory(FrameDumpDir);
                    using (Bitmap copy = new Bitmap(_frame))
                    {
                        copy.Save(Path.Combine(FrameDumpDir, "raw-" + n.ToString("D6") + ".png"),
                            ImageFormat.Png);
                    }
                }
            }
            catch
            {
            }
        }
        /// <summary>
        /// 在 SET_HW_RENDER 当次就把 GL 上下文建好并调用 context_reset（RetroArch 的行为）。
        /// GLideN64 / glsm 在 load 阶段就要用 GL；只在“核心在渲染线程上 load”时开。
        /// </summary>
        public bool CreateHwContextInline;

        private Bitmap _frame;
        private byte[] _tmp;

        /* ---- 硬件渲染（3DS：Citra/Azahar/Panda3DS） ---- */
        private bool _hwRequested;                 // 核心调过 SET_HW_RENDER
        private int _hwContextType;
        private IntPtr _hwContextReset;

        private bool _hwDepth, _hwStencil;
        private int _hwVersionMajor = 3, _hwVersionMinor = 3;
        private GlHost _glHost;
        private byte[] _hwPixels;


        /// <summary>核心是否要求硬件渲染（Citra/Azahar/Panda3DS 都是 true）。</summary>
        public bool HwRenderRequested { get { return _hwRequested; } }

        /// <summary>
        /// 核心是否只接受路径（need_fullpath）：N64/GC/Wii 这类大内容核心为 true，
        /// 前端不必（也不应该）把整个镜像读进内存。Init 之后才有值。
        /// </summary>
        public bool NeedFullPath { get { return _systemInfo.need_fullpath; } }

        /// <summary>GL 上下文信息（诊断用）。</summary>
        public string GlInfo
        {
            get
            {
                if (_hwFailed) return "GL 上下文创建失败";
                return _glHost == null ? "" : _glHost.Version() + (_glHost.Error.Length > 0 ? " err=" + _glHost.Error : "");
            }
        }

        private delegate void HwResetFn();
        private delegate IntPtr HwGetFramebufferFn();
        private delegate IntPtr HwGetProcAddressFn(string name);
        private HwGetFramebufferFn _hwGetFboCb;
        private HwGetProcAddressFn _hwProcCb;

        /// <summary>核心问“我该往哪个 FBO 画” —— 返回我们自己的离屏 FBO。</summary>
        private IntPtr HwGetFramebuffer()
        {
            if (_glHost == null) return IntPtr.Zero;
            int w = _av.geometry.max_width > 0 ? (int)_av.geometry.max_width : 1024;
            int h = _av.geometry.max_height > 0 ? (int)_av.geometry.max_height : 768;
            if (w < 512) w = 512;
            if (h < 384) h = 384;
            return _glHost.EnsureFramebuffer(w, h);
        }

        /// <summary>核心通过这里取 GL 函数（wglGetProcAddress + opengl32 兜底）。</summary>
        private IntPtr HwGetProcAddress(string name)
        {
            if (_glHost == null) return IntPtr.Zero;
            return _glHost.GetProcAddress(name);
        }
        private byte[] _out;
        private IntPtr _gamePathPtr;
        private IntPtr _gameDataPtr;

        public readonly object FrameLock = new object();
        public volatile bool FrameReady;
        public string CoreName = "";
        public string CoreVersion = "";
        public string RomHash = "";
        public long RomSize;
        /// <summary>当前 ROM 的机种（LoadGame 之前由前端设置）。只影响内存区命名等前端行为。</summary>
        public RetroPlatform Platform = RetroPlatform.GBA;

        public LibretroCore()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            // 给核心一个固定根目录，用于写 notes\link-diag-*.txt 遥测
            Environment.SetEnvironmentVariable("RETROTOOL_HOME", baseDir);
            _systemDir = Path.Combine(baseDir, "system");
            _defaultSaveDir = Path.Combine(baseDir, "saves", "Native");
            _saveDir = _defaultSaveDir;
            Directory.CreateDirectory(_systemDir);
            Directory.CreateDirectory(_saveDir);
            for (int p = 0; p < SensorPorts; p++) _accel[p, 1] = -1.0f; // 无传感器时：平放、重力向下
        }

        /// <summary>
        /// 核心通过 RETRO_ENVIRONMENT_SET_MESSAGE 发来的提示（联机状态等）。
        /// 在模拟线程触发，订阅方需要自己切回 UI 线程。
        /// </summary>
        public event Action<string> CoreMessage;

        private readonly List<InputDescriptor> _inputDescriptors = new List<InputDescriptor>();
        private readonly List<List<string>> _controllerDevices = new List<List<string>>();

        /// <summary>核心在载入游戏时报告的实际按键表（SET_INPUT_DESCRIPTORS）。</summary>
        public IList<InputDescriptor> InputDescriptors
        {
            get { return _inputDescriptors; }
        }

        /// <summary>核心报告的每个手柄口可选的设备类型（SET_CONTROLLER_INFO）。</summary>
        public IList<List<string>> ControllerDevices
        {
            get { return _controllerDevices; }
        }

        public Bitmap FrameBitmap
        {
            get { return _frame; }
        }

        public bool HasGame
        {
            get { return _loaded; }
        }

        public RetroSystemAvInfo AvInfo
        {
            get { return _av; }
        }

        public string PixelFormatName
        {
            get { return _pixelFormat.ToString(); }
        }

        public bool AudioOpen
        {
            get { return _audio != null && _audio.IsOpen; }
        }

        private bool _audioGapHeuristics = true;
        private static void AudioFlagLog(string s)
        {
            if (Environment.GetEnvironmentVariable("RETROTOOL_AUDIO_DBG") == null) return;
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "audio-flag.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + "\r\n", Encoding.UTF8);
            }
            catch { }
        }
        public bool AudioGapHeuristics
        {
            get { return _audioGapHeuristics; }
            set
            {
                _audioGapHeuristics = value;
                AudioFlagLog("set gap=" + value + " audioNull=" + (_audio == null));
                if (_audio != null) _audio.GapHeuristics = value;
            }
        }

        public int AudioInputRate
        {
            get { return _audio == null ? 0 : _audio.InputRate; }
        }

        public string AudioStats()
        {
            if (_audio == null) return "n/a";
            return "underrun=" + _audio.UnderrunFrames + " clicks=" + _audio.AudibleUnderruns + " dropped=" + _audio.DroppedSamples + " fades=" + _audio.FadeCount +
                " ramps=" + _audio.RampCount + " gap=" + _audio.GapHeuristics;
        }

        public int AudioRate
        {
            get { return _audio == null ? 0 : _audio.OutputRate; }
        }

        public bool AudioDeviceLost
        {
            get { return _audio != null && _audio.DeviceLost; }
        }

        /// <summary>当前实际使用的输出设备名（用于“关于”和诊断）。</summary>
        public string AudioOutputName
        {
            get { return _audio == null ? "" : _audio.DeviceName; }
        }

        /// <summary>设置里选择的设备名；空字符串表示系统默认设备。</summary>
        public string AudioDeviceName = "";

        public int AudioDeviceId
        {
            get { return AudioPlayer.FindDeviceId(AudioDeviceName); }
        }

        private float _volume = 1.0f;
        private float _audioSpeed = 1.0f;

        public float AudioVolume
        {
            get { return _volume; }
            set
            {
                if (value < 0f) value = 0f;
                if (value > 1f) value = 1f;
                _volume = value;
                if (_audio != null)
                {
                    _audio.Volume = value;
                }
            }
        }

        /// <summary>声音跟随游戏变速（变调）；1.0 为正常速度。</summary>
        public float AudioSpeed
        {
            get { return _audioSpeed; }
            set
            {
                if (value < 0.1f) value = 0.1f;
                if (value > 2f) value = 2f;
                _audioSpeed = value;
                if (_audio != null)
                {
                    _audio.Speed = value;
                }
            }
        }

        public double AudioQueuedMs
        {
            get { return _audio == null ? 0 : _audio.QueuedMilliseconds; }
        }

        public double AudioBufferMs
        {
            get { return _audio == null ? 0 : _audio.BufferMilliseconds; }
        }

        public MemoryRegion[] MemoryRegions
        {
            get { return _memoryRegions.ToArray(); }
        }

        /// <summary>
        /// 本进程已经加载/初始化过 libretro 核心（游戏运行中）。RPCS3/Cemu 这类“框架型”核心的 DLL
        /// 初始化会调用 SetUnhandledExceptionFilter；和已经初始化过的核心同进程加载会直接
        /// “RPCS3(libretro) fatal error: SetUnhandledExceptionFilter() failed.” + 0xC0000005
        /// （实测：Flycast 跑着时打开系统设置 → 扫描核心 → 进程崩）。
        /// 这类核心在游戏运行中改走子进程 CoreInfoProbe.exe 探测，绝不在本进程 LoadLibrary。
        /// </summary>
        public static volatile bool ActiveCoreLoaded;

        /// <summary>当前正在运行的核心实例（Load 时登记、Dispose 时清空），供"运行中读选项"用。</summary>
        private static LibretroCore ActiveInstance;

        private static bool MustProbeInHelperProcess(string corePath)
        {
            string file = Path.GetFileName(corePath) ?? "";
            return string.Equals(file, "rpcs3_libretro.dll", StringComparison.OrdinalIgnoreCase)
                || string.Equals(file, "cemu_libretro.dll", StringComparison.OrdinalIgnoreCase)
                || string.Equals(file, "xenia_edge_libretro.dll", StringComparison.OrdinalIgnoreCase)
                || string.Equals(file, "vita3k_libretro.dll", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>用 tools\bin\CoreInfoProbe.exe 在独立进程里读 library_name/version（安全，慢一点）。</summary>
        private static bool PeekSystemInfoInHelperProcess(string corePath, out string name, out string version)
        {
            name = "";
            version = "";
            try
            {
                string exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "bin", "CoreInfoProbe.exe");
                if (!File.Exists(exe))
                {
                    exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools", "CoreInfoProbe.exe");
                }
                if (!File.Exists(exe)) return false;
                System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(
                    exe, "\"" + Path.GetFullPath(corePath) + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd();
                    p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(20000))
                    {
                        try { p.Kill(); } catch { }
                        return false;
                    }
                    foreach (string raw in stdout.Split('\n'))
                    {
                        string line = raw.Trim();
                        if (line.StartsWith("name=", StringComparison.Ordinal)) name = line.Substring(5).Trim();
                        else if (line.StartsWith("version=", StringComparison.Ordinal)) version = line.Substring(8).Trim();
                    }
                }
                return !string.IsNullOrEmpty(name);
            }
            catch { return false; }
        }

        /// <summary>
        /// 只读出核心的 library_name / library_version（用于“添加核心”时识别），
        /// 不初始化核心、不注册回调、不碰视频。
        /// </summary>
        public static bool PeekSystemInfo(string corePath, out string name, out string version)
        {
            name = "";
            version = "";
            if (ActiveCoreLoaded && MustProbeInHelperProcess(corePath))
            {
                return PeekSystemInfoInHelperProcess(corePath, out name, out version);
            }
            IntPtr handle = IntPtr.Zero;
            try
            {
                handle = LoadLibrary(Path.GetFullPath(corePath));
                if (handle == IntPtr.Zero) return false;
                IntPtr fn = GetProcAddress(handle, "retro_get_system_info");
                if (fn == IntPtr.Zero) return false;
                GetSystemInfoFn getInfo = (GetSystemInfoFn)Marshal.GetDelegateForFunctionPointer(fn, typeof(GetSystemInfoFn));
                RetroSystemInfo info;
                getInfo(out info);
                name = PtrToStr(info.library_name);
                version = PtrToStr(info.library_version);
                return !string.IsNullOrEmpty(name);
            }
            catch { return false; }
            finally
            {
                if (handle != IntPtr.Zero) FreeLibrary(handle);
            }
        }
        public void Load(string corePath)
        {
            _corePath = Path.GetFullPath(corePath);
            string dir = Path.GetDirectoryName(_corePath);
            /* 新布局：cores\<机种>\core\xxx.dll → 自动用同机种 bios\ 作为系统目录（探针/测试直接受益）。 */
            if (string.Equals(Path.GetFileName(dir), "core", StringComparison.OrdinalIgnoreCase))
            {
                string bios = Path.Combine(Path.GetDirectoryName(dir), "bios");
                if (Directory.Exists(bios)) _systemDir = bios;
            }
            SetDllDirectory(dir);
            _handle = LoadLibrary(_corePath);
            if (_handle == IntPtr.Zero)
            {
                throw new Exception("加载核心失败：" + _corePath + "\r\n错误码：" + Marshal.GetLastWin32Error());
            }
            ActiveInstance = this;

            _setEnv = GetFn<SetEnvFn>("retro_set_environment");
            _setVideo = GetFn<SetVideoFn>("retro_set_video_refresh");
            _setAudioSample = GetFn<SetAudioSampleFn>("retro_set_audio_sample");
            _setAudioBatch = GetFn<SetAudioBatchFn>("retro_set_audio_sample_batch");
            _setInputPoll = GetFn<SetInputPollFn>("retro_set_input_poll");
            _setInputState = GetFn<SetInputStateFn>("retro_set_input_state");
            _init = GetFn<VoidFn>("retro_init");
            _deinit = GetFn<VoidFn>("retro_deinit");
            _getSystemInfo = GetFn<GetSystemInfoFn>("retro_get_system_info");
            _getAvInfo = GetFn<GetAvInfoFn>("retro_get_system_av_info");
            _loadGame = GetFn<LoadGameFn>("retro_load_game");
            _loadGameSpecial = GetFn<LoadGameSpecialFn>("retro_load_game_special");
            _unloadGame = GetFn<VoidFn>("retro_unload_game");
            _run = GetFn<VoidFn>("retro_run");
            _reset = GetFn<VoidFn>("retro_reset");
            _serializeSize = GetFn<SizeFn>("retro_serialize_size");
            _serialize = GetFn<SerializeFn>("retro_serialize");
            _unserialize = GetFn<SerializeFn>("retro_unserialize");
            IntPtr fastSavePtr = GetProcAddress(_handle, "retro_fast_state_save");
            if (fastSavePtr != IntPtr.Zero)
                _fastStateSave = (FastStateSaveFn)Marshal.GetDelegateForFunctionPointer(fastSavePtr, typeof(FastStateSaveFn));
            IntPtr fastSaveIntoPtr = GetProcAddress(_handle, "retro_fast_state_save_into");
            if (fastSaveIntoPtr != IntPtr.Zero)
                _fastStateSaveInto = (FastStateSaveIntoFn)Marshal.GetDelegateForFunctionPointer(fastSaveIntoPtr, typeof(FastStateSaveIntoFn));
            IntPtr fastLoadPtr = GetProcAddress(_handle, "retro_fast_state_load");
            if (fastLoadPtr != IntPtr.Zero)
                _fastStateLoad = (FastStateLoadFn)Marshal.GetDelegateForFunctionPointer(fastLoadPtr, typeof(FastStateLoadFn));
            IntPtr fastDeltaResetPtr = GetProcAddress(_handle, "retro_fast_state_delta_reset");
            if (fastDeltaResetPtr != IntPtr.Zero)
                _fastDeltaReset = (FastDeltaVoidFn)Marshal.GetDelegateForFunctionPointer(fastDeltaResetPtr, typeof(FastDeltaVoidFn));
            IntPtr fastDeltaSyncPtr = GetProcAddress(_handle, "retro_fast_state_delta_sync_shadow");
            if (fastDeltaSyncPtr != IntPtr.Zero)
                _fastDeltaSyncShadow = (FastDeltaVoidFn)Marshal.GetDelegateForFunctionPointer(fastDeltaSyncPtr, typeof(FastDeltaVoidFn));
            IntPtr fastDeltaSavePtr = GetProcAddress(_handle, "retro_fast_state_save_delta_into");
            if (fastDeltaSavePtr != IntPtr.Zero)
                _fastDeltaSaveInto = (FastDeltaSaveIntoFn)Marshal.GetDelegateForFunctionPointer(fastDeltaSavePtr, typeof(FastDeltaSaveIntoFn));
            IntPtr fastDeltaRestorePtr = GetProcAddress(_handle, "retro_fast_state_restore_delta");
            if (fastDeltaRestorePtr != IntPtr.Zero)
                _fastDeltaRestore = (FastDeltaRestoreFn)Marshal.GetDelegateForFunctionPointer(fastDeltaRestorePtr, typeof(FastDeltaRestoreFn));
            IntPtr localStartPtr = GetProcAddress(_handle, "retro_local_link_start");
            if (localStartPtr != IntPtr.Zero)
                _localLinkStart = (LocalLinkStartFn)Marshal.GetDelegateForFunctionPointer(localStartPtr, typeof(LocalLinkStartFn));
            IntPtr localStopPtr = GetProcAddress(_handle, "retro_local_link_stop");
            if (localStopPtr != IntPtr.Zero)
                _localLinkStop = (LocalLinkStopFn)Marshal.GetDelegateForFunctionPointer(localStopPtr, typeof(LocalLinkStopFn));
            IntPtr localStatsPtr = GetProcAddress(_handle, "retro_local_link_stats");
            if (localStatsPtr != IntPtr.Zero)
                _localLinkStats = (LocalLinkStatsFn)Marshal.GetDelegateForFunctionPointer(localStatsPtr, typeof(LocalLinkStatsFn));
            _getMemoryData = GetFn<MemDataFn>("retro_get_memory_data");
            _getMemorySize = GetFn<MemSizeFn>("retro_get_memory_size");
            _setControllerPort = GetFn<SetControllerFn>("retro_set_controller_port_device");
            // 联机泵是自制核心才有的导出；官方核心没有，保持为 null 即可。
            IntPtr pumpPtr = GetProcAddress(_handle, "retro_netlink_pump");
            if (pumpPtr != IntPtr.Zero)
            {
                _pumpLink = (PumpLinkFn)Marshal.GetDelegateForFunctionPointer(pumpPtr, typeof(PumpLinkFn));
            }
            IntPtr cancelPtr = GetProcAddress(_handle, "retro_tt_mp_cancel");
            if (cancelPtr != IntPtr.Zero)
            {
                _npCancel = (NetpacketCancelFn)Marshal.GetDelegateForFunctionPointer(cancelPtr, typeof(NetpacketCancelFn));
            }
            IntPtr syncPtr = GetProcAddress(_handle, "retro_netlink_sync_frame");
            if (syncPtr != IntPtr.Zero)
            {
                _syncFrame = (SyncFrameFn)Marshal.GetDelegateForFunctionPointer(syncPtr, typeof(SyncFrameFn));
            }
            IntPtr servicePtr = GetProcAddress(_handle, "retro_netlink_service");
            if (servicePtr != IntPtr.Zero)
            {
                _serviceLink = (ServiceLinkFn)Marshal.GetDelegateForFunctionPointer(servicePtr, typeof(ServiceLinkFn));
            }
            // GB RTC 落盘前先把时钟写进核心的 RTC 块（自制核心导出；官方核心没有）。
            IntPtr rtcPtr = GetProcAddress(_handle, "retro_rtc_flush");
            if (rtcPtr != IntPtr.Zero)
            {
                _rtcFlush = (RtcFlushFn)Marshal.GetDelegateForFunctionPointer(rtcPtr, typeof(RtcFlushFn));
            }
            // Cemu 双屏：直接切布局（官方核心没有这个导出，调用方会回退到重载 ROM）。
            IntPtr layoutPtr = GetProcAddress(_handle, "retro_set_screen_layout");
            if (layoutPtr != IntPtr.Zero)
            {
                _setScreenLayout = (ScreenLayoutFn)Marshal.GetDelegateForFunctionPointer(layoutPtr, typeof(ScreenLayoutFn));
            }
            IntPtr swkbdPtr = GetProcAddress(_handle, "retro_swkbd_active");
            if (swkbdPtr != IntPtr.Zero)
            {
                _swkbdActive = (BoolFn)Marshal.GetDelegateForFunctionPointer(swkbdPtr, typeof(BoolFn));
            }
            // 改造版核心把 Cemu 的 imgui 软键盘画进画面；这个计数用来判断
            // “原生键盘真的画出来了”，没有就回退到前端窗口。
            IntPtr swkbdNativePtr = GetProcAddress(_handle, "retro_swkbd_native_frames");
            if (swkbdNativePtr != IntPtr.Zero)
            {
                _swkbdNativeFrames = (UInt32Fn)Marshal.GetDelegateForFunctionPointer(swkbdNativePtr, typeof(UInt32Fn));
            }
        }

        /// <summary>WiiU 软件键盘是否在等待输入（改造版 Cemu 才有这个导出）。</summary>
        internal bool SoftwareKeyboardActive
        {
            get
            {
                if (_swkbdActive == null || !_loaded) return false;
                try { return _swkbdActive(); } catch { return false; }
            }
        }

        /// <summary>
        /// 核心已经把 Cemu 自带 imgui 软键盘画进画面的帧数（改造版 Cemu 才有）。
        /// 大于 0 说明原生键盘在 PAD 画面上，前端不要再弹自己的输入窗口。
        /// </summary>
        internal int SoftwareKeyboardNativeFrames
        {
            get
            {
                if (_swkbdNativeFrames == null || !_loaded) return 0;
                try { return (int)_swkbdNativeFrames(); } catch { return 0; }
            }
        }

        /// <summary>这个核心是否支持前端键盘回调（WiiU 软键盘/名字输入用）。</summary>
        internal bool KeyboardCallbackAvailable { get { return _keyboardEventCb != null; } }

        /// <summary>把一次键盘事件交给核心（核心只在软件键盘打开时使用）。</summary>
        internal void SendKeyboardEvent(bool down, uint keycode, uint character)
        {
            KeyboardEventCb cb = _keyboardEventCb;
            if (cb == null) return;
            try { cb(down, keycode, character); } catch { }
        }

        /// <summary>这个核心是否支持运行时直切屏幕布局（Cemu 双屏改造版才有）。</summary>
        internal bool SupportsScreenLayoutSwitch { get { return _setScreenLayout != null; } }

        /// <summary>运行时直切布局；核心不支持时返回 false（调用方需要重载 ROM 才生效）。</summary>
        internal bool SetScreenLayout(int layout)
        {
            if (_setScreenLayout == null || !_loaded) return false;
            try
            {
                _setScreenLayout((uint)layout);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>把 GB RTC 时钟写进内存 RTC 块；不支持的核心什么都不做。</summary>
        public void FlushRtc()
        {
            /* 没有载入游戏时绝不能调：mGBA 的 retro_rtc_flush 会去访问 core 的 GB 对象，
               空载时是空指针 —— 实测“空窗口 → 菜单打开 ROM”会在这里 0xC0000005 崩掉。 */
            if (_rtcFlush != null && _loaded)
            {
                _rtcFlush();
            }
        }

        /// <summary>
        /// 等音频队列时调用：让核心处理一次链路收发，最多等 timeoutMs 毫秒。
        /// 返回实际等掉的毫秒数（0 = 当前没有联机会话 / 不需要等），
        /// 调用方应补睡剩余时间，否则会快进。
        /// </summary>
        public int PumpLink(int timeoutMs)
        {
            if (_pumpLink == null) return 0;
            return _pumpLink(timeoutMs);
        }

        /// <summary>
        /// 帧锁步：等对端也走到同一帧，最多等 timeoutMs 毫秒。没有联机时立即返回。
        /// </summary>
        public int SyncFrame(int frame, int timeoutMs)
        {
            if (_syncFrame == null) return 0;
            return _syncFrame(frame, timeoutMs);
        }

        /// <summary>旧核心没有这个导出；没有时前端按原行为立刻开跑。</summary>
        public bool CanServiceLink
        {
            get { return _serviceLink != null; }
        }

        /// <summary>
        /// 只推进 TCP 连接/握手，不跑模拟帧；返回连接状态（4 = READY）。
        /// </summary>
        public int ServiceLink(int timeoutMs)
        {
            if (_serviceLink == null) return 0;
            return _serviceLink(timeoutMs);
        }

        /// <summary>
        /// 开始 netpacket 会话（NDS 本地无线）。必须在 LoadGame 之后调用：
        /// melonDS DS 收到 start 后才会把模拟的 802.11 帧交给前端，而不是丢进本进程的
        /// 单机 AP。clientId：0 = 1P（房主侧），1 = 2P。
        /// </summary>
        public bool StartNetpacket(int clientId)
        {
            if (_npClientId >= 0) return true;
            if (_netpacketCb.start == IntPtr.Zero)
            {
                return false;
            }
            if (NdsLink == null || !NdsLink.Active)
            {
                return false;
            }

            if (_npRecvCb == null)
            {
                _npRecvCb = (NetpacketReceiveFn)Marshal.GetDelegateForFunctionPointer(
                    _netpacketCb.receive, typeof(NetpacketReceiveFn));
            }
            if (_netpacketCb.stop != IntPtr.Zero && _npStopCb == null)
            {
                _npStopCb = (NetpacketVoidFn)Marshal.GetDelegateForFunctionPointer(
                    _netpacketCb.stop, typeof(NetpacketVoidFn));
            }
            if (_netpacketCb.poll != IntPtr.Zero && _npPollCb == null)
            {
                _npPollCb = (NetpacketVoidFn)Marshal.GetDelegateForFunctionPointer(
                    _netpacketCb.poll, typeof(NetpacketVoidFn));
            }

            _npSendCb = new NetpacketSendFn(OnNetpacketSend);
            NetpacketStartFn start = (NetpacketStartFn)Marshal.GetDelegateForFunctionPointer(
                _netpacketCb.start, typeof(NetpacketStartFn));
            NetpacketPollReceiveFn poll = new NetpacketPollReceiveFn(OnNetpacketPollReceive);

            start((ushort)clientId, Marshal.GetFunctionPointerForDelegate(_npSendCb),
                  Marshal.GetFunctionPointerForDelegate(poll));
            _npPollReceiveKeepAlive = poll;
            _npClientId = clientId;
            return true;
        }

        private NetpacketPollReceiveFn _npPollReceiveKeepAlive;

        /// <summary>结束 netpacket 会话（核心会恢复到单机行为）。</summary>
        public void StopNetpacket()
        {
            if (_npClientId < 0) return;
            StopNetpacketWorker();
            if (_npWorker != null && _npWorker.IsAlive)
            {
                // worker 没能在取消后退出时绝不能并发调用核心 stop/unload（会破坏核心状态）。
                return;
            }
            try
            {
                if (_npStopCb != null) _npStopCb();
            }
            catch
            {
            }
            _npClientId = -1;
        }

        /// <summary>
        /// 启动 NDS 联机异步模拟 worker。要求 StartNetpacket 已成功，且核心里有
        /// retro_tt_mp_cancel（用于让阻塞在 NextPacketBlock 的 worker 安全返回）。
        /// leadFrames=0 时读 RETROTOOL_MP_ASYNC_LEAD_FRAMES，默认 4 帧（约 67ms 抖动缓冲）。
        /// 用户实测 30 帧（约 500ms）延迟属于故障，而且大 lead 会让 2P 首次入会成功率很低；
        /// 4 帧 + 核心 6→12ms 等待是低延迟/入会成功率的折中（见 handover 3.3 §2.44）。
        /// </summary>
        public bool StartNetpacketAsync(int leadFrames = 0)
        {
            if (_npClientId < 0 || _npCancel == null || !_loaded) return false;
            lock (_npWorkerGate)
            {
                if (_npWorker != null && _npWorker.IsAlive) return true;
                if (leadFrames <= 0)
                {
                    int.TryParse(Environment.GetEnvironmentVariable("RETROTOOL_MP_ASYNC_LEAD_FRAMES") ?? "4", out leadFrames);
                }
                if (leadFrames < 1) leadFrames = 1;
                if (leadFrames > 30) leadFrames = 30;
                _npAsyncLead = leadFrames;
                _npWorkerStop = false;
                System.Threading.Interlocked.Exchange(ref _npAsyncCompleted, 0);
                System.Threading.Interlocked.Exchange(ref _npAsyncPresented, 0);
                System.Threading.Interlocked.Exchange(ref _npAsyncUnderflows, 0);
                _npAsyncActive = true;
                System.Threading.Thread t = new System.Threading.Thread(NetpacketWorkerLoop);
                t.IsBackground = true;
                t.Name = "RetroTool-NDS-netpacket";
                _npWorker = t;
                t.Start();
                return true;
            }
        }

        /// <summary>
        /// worker 自己调用核心的 RunNativeFrame；主呈现线程只调用 Run() 的呈现 tick。
        /// 当已比呈现 tick 多跑 lead 帧时在 gate 上休眠；呈现 tick 前进或 Stop 时被唤醒。
        /// </summary>
        private void NetpacketWorkerLoop()
        {
            try
            {
                while (true)
                {
                    lock (_npWorkerGate)
                    {
                        while (!_npWorkerStop &&
                               System.Threading.Interlocked.Read(ref _npAsyncCompleted) >=
                               System.Threading.Interlocked.Read(ref _npAsyncPresented) + _npAsyncLead)
                        {
                            System.Threading.Monitor.Wait(_npWorkerGate, 2);
                        }
                        if (_npWorkerStop) break;
                    }

                    Action<long> before = NetpacketAsyncBeforeFrame;
                    if (before != null)
                    {
                        try { before(System.Threading.Interlocked.Read(ref _npAsyncCompleted)); }
                        catch { }
                    }
                    PumpNetpacket();
                    RunNativeFrame();

                    lock (_npWorkerGate)
                    {
                        System.Threading.Interlocked.Increment(ref _npAsyncCompleted);
                        System.Threading.Monitor.PulseAll(_npWorkerGate);
                    }
                }
            }
            catch (Exception ex)
            {
                // 绝不能静默吞掉：把异常写进 notes\netpacket-async.log（只在出错时写）。
                try
                {
                    string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
                    Directory.CreateDirectory(dir);
                    File.AppendAllText(Path.Combine(dir, "netpacket-async.log"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + " worker exception: " + ex + "\r\n", Encoding.UTF8);
                }
                catch { }
            }
            finally
            {
                lock (_npWorkerGate)
                {
                    _npAsyncActive = false;
                    System.Threading.Monitor.PulseAll(_npWorkerGate);
                }
            }
        }

        /// <summary>让异步 worker 退出并等它 join；只能在主线程/UI 线程调用，不能从 worker 里调。</summary>
        private void StopNetpacketWorker()
        {
            System.Threading.Thread t;
            lock (_npWorkerGate)
            {
                _npWorkerStop = true;
                t = _npWorker;
                System.Threading.Monitor.PulseAll(_npWorkerGate);
            }
            if (t == null) return;
            try
            {
                if (_npCancel != null) _npCancel();
            }
            catch { }
            if (!t.Join(5000) && t.IsAlive)
            {
                // 再通知一次并给一个更长的兜底；正常核心在收到 cancel 后 <1 帧就会退出。
                try { if (_npCancel != null) _npCancel(); } catch { }
                t.Join(5000);
            }
            lock (_npWorkerGate)
            {
                if (System.Object.ReferenceEquals(_npWorker, t) && !t.IsAlive)
                {
                    _npWorker = null;
                }
            }
        }

        /// <summary>异步模式下主呈现线程每帧调用的呈现 tick（不进入核心）。</summary>
        private void PresentNetpacketFrame()
        {
            lock (_npWorkerGate)
            {
                long tick = System.Threading.Interlocked.Increment(ref _npAsyncPresented);
                if (System.Threading.Interlocked.Read(ref _npAsyncCompleted) < tick)
                {
                    System.Threading.Interlocked.Increment(ref _npAsyncUnderflows);
                }
                System.Threading.Monitor.PulseAll(_npWorkerGate);
            }
        }

        /// <summary>
        /// 每帧调用一次（在 retro_run 之前）：把对端发来的包交给核心。
        /// 核心自己的“等包”路径也会回调我们的 pollReceive，这里只是把帧间隙到达的包
        /// 提前排进核心的队列，避免游戏在关键握手窗口里“没听到”对端。
        /// </summary>
        public void PumpNetpacket()
        {
            if (_npClientId < 0 || NdsLink == null) return;

            try
            {
                byte[] packet;
                while (NdsLink.TryReceive(out packet))
                {
                    DeliverNetpacket(packet, (ushort)NdsLink.LastSenderId);
                }
                if (_npPollCb != null) _npPollCb();
            }
            catch (Exception ex)
            {
                if (Environment.GetEnvironmentVariable("RETROTOOL_NDSLINK_LOG") == "1")
                {
                    try
                    {
                        string p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "nds-link.log");
                        Directory.CreateDirectory(Path.GetDirectoryName(p));
                        File.AppendAllText(p, DateTime.Now.ToString("HH:mm:ss.fff") +
                            " pump error: " + ex.Message + "\r\n", Encoding.UTF8);
                    }
                    catch
                    {
                    }
                }
            }
        }

        private void DeliverNetpacket(byte[] packet, ushort sender)
        {
            if (_npRecvCb == null || packet == null || packet.Length == 0) return;
            IntPtr buf = Marshal.AllocHGlobal(packet.Length);
            try
            {
                Marshal.Copy(packet, 0, buf, packet.Length);
                _npRecvCb(buf, (UIntPtr)(uint)packet.Length, sender);
                NetpacketReceived++;
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }

        /// <summary>核心要发包时回调（在 retro_run 线程上）。</summary>
        private void OnNetpacketSend(int flags, IntPtr buf, UIntPtr len, ushort clientId)
        {
            int length = (int)len.ToUInt64();
            if (length == 0) { NetpacketFlushes++; return; }   // FLUSH_HINT 空包
            if (buf == IntPtr.Zero || NdsLink == null) return;
            byte[] packet = new byte[length];
            Marshal.Copy(buf, packet, 0, length);
            NdsLink.Send(packet, length, clientId);
            NetpacketSent++;
        }

        /// <summary>核心“等包”时回调（在 retro_run 内部），把对端包立刻喂回去。</summary>
        private void OnNetpacketPollReceive()
        {
            NetpacketPolls++;
            long pollAt = System.Diagnostics.Stopwatch.GetTimestamp();
            if (_npPollFirst == 0) _npPollFirst = pollAt;
            _npPollLast = pollAt;
            if (NdsLink == null) return;
            byte[] packet;
            while (NdsLink.TryReceive(out packet))
            {
                DeliverNetpacket(packet, (ushort)NdsLink.LastSenderId);
            }
        }

        /// <summary>3DS 本地双开联机由自编译 Azahar 核心提供房间/成员传输（不走 netpacket）。</summary>
        internal bool SupportsLocalLink
        {
            get { return _localLinkStart != null && _localLinkStop != null; }
        }

        /// <summary>必须在 Init 之后、LoadGame 之前调用，保证 NWM::UDS 先拿到房间分配的 MAC。</summary>
        internal bool StartThreeDsLocalLink(int role, int port, uint token)
        {
            // 必须在 LoadGame 之前调用（_loaded 此刻仍为 false），因此只看核心句柄/导出是否就绪。
            if (_handle == IntPtr.Zero || !SupportsLocalLink) return false;
            return _localLinkStart(role, port, token);
        }

        internal void StopThreeDsLocalLink()
        {
            try
            {
                if (_localLinkStop != null) _localLinkStop();
            }
            catch
            {
            }
        }

        internal void GetThreeDsLocalLinkStats(out ulong tx, out ulong rx, out int role, out int memberState)
        {
            tx = 0;
            rx = 0;
            role = 0;
            memberState = 0;
            try
            {
                if (_localLinkStats != null) _localLinkStats(out tx, out rx, out role, out memberState);
            }
            catch
            {
            }
        }


        public void Init()
        {
            _getSystemInfo(out _systemInfo);
            CoreName = PtrToStr(_systemInfo.library_name);
            CoreVersion = PtrToStr(_systemInfo.library_version);

            _envCb = new EnvCb(OnEnvironment);
            _videoCb = new VideoCb(OnVideo);
            _audioSampleCb = new AudioSampleCb(OnAudioSample);
            _audioBatchCb = new AudioBatchCb(OnAudioBatch);
            _inputPollCb = new InputPollCb(OnInputPoll);
            _inputStateCb = new InputStateCb(OnInputState);

            /* 回调顺序按核心区分：
               - Mesen 必须在 retro_init() 之后再设置 video/audio/input，否则加载游戏 AV 0xC0000005；
               - mGBA（GBA/GB/GBC）等核心在 retro_init() 里就会碰这些回调，必须先设置。
               environment 始终在 init 前，核心初始化时要用它读选项/系统目录。 */
            bool mesen = CoreName != null && CoreName.IndexOf("Mesen", StringComparison.OrdinalIgnoreCase) >= 0;
            _setEnv(_envCb);
            if (!mesen)
            {
                _setVideo(_videoCb);
                _setAudioSample(_audioSampleCb);
                _setAudioBatch(_audioBatchCb);
                _setInputPoll(_inputPollCb);
                _setInputState(_inputStateCb);
            }
            _init();
            _setVideo(_videoCb);
            _setAudioSample(_audioSampleCb);
            _setAudioBatch(_audioBatchCb);
            _setInputPoll(_inputPollCb);
            _setInputState(_inputStateCb);
        }

        /// <summary>核心声明的 content 子系统（NDS 核心：NDS Rom + GBA Rom）。</summary>
        public readonly System.Collections.Generic.List<SubsystemInfo> Subsystems =
            new System.Collections.Generic.List<SubsystemInfo>();

        private readonly System.Collections.Generic.List<IntPtr> _specialKeepAlive =
            new System.Collections.Generic.List<IntPtr>();

        private void ParseSubsystems(IntPtr data)
        {
            Subsystems.Clear();
            if (data == IntPtr.Zero) return;

            int size = Marshal.SizeOf(typeof(RetroSubsystemInfo));
            for (int i = 0; i < 16; i++)
            {
                IntPtr p = new IntPtr(data.ToInt64() + (long)i * size);
                RetroSubsystemInfo raw = (RetroSubsystemInfo)Marshal.PtrToStructure(p, typeof(RetroSubsystemInfo));
                if (raw.ident == IntPtr.Zero && raw.desc == IntPtr.Zero) break;

                SubsystemInfo s = new SubsystemInfo();
                s.Desc = PtrToStr(raw.desc);
                s.Ident = PtrToStr(raw.ident);
                s.NumRoms = (int)raw.num_roms;
                s.Extensions = "";
                if (raw.roms != IntPtr.Zero && raw.num_roms > 0)
                {
                    RetroSubsystemRomInfo rom0 = (RetroSubsystemRomInfo)Marshal.PtrToStructure(
                        raw.roms, typeof(RetroSubsystemRomInfo));
                    s.Extensions = PtrToStr(rom0.extensions);
                    s.NeedFullpath = rom0.need_fullpath;
                }
                Subsystems.Add(s);
                SubsystemLog(s.Desc + " | ident=" + s.Ident + " | roms=" + s.NumRoms +
                    " | ext=" + s.Extensions + " | fullpath=" + s.NeedFullpath);
            }
        }

        private static void SubsystemLog(string line)
        {
            if (Environment.GetEnvironmentVariable("RETROTOOL_SUBSYS_LOG") != "1") return;
            try
            {
                string log = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "subsystem.log");
                Directory.CreateDirectory(Path.GetDirectoryName(log));
                File.AppendAllText(log, DateTime.Now.ToString("HH:mm:ss.fff") + " " + line + "\r\n", Encoding.UTF8);
            }
            catch
            {
            }
        }

        /// <summary>
        /// 多内容加载（NDS + Slot-2 GBA 卡）。gameType 用核心在 SET_SUBSYSTEM_INFO 里给的 ident
        /// 对应的编号（= 数组下标），paths 的顺序就是子系统 rom 的顺序。
        /// </summary>
        public bool LoadGameSpecial(int gameType, string[] paths)
        {
            _memoryRegions.Clear();
            _inputDescriptors.Clear();
            if (paths == null || paths.Length == 0) return false;

            byte[] first = File.ReadAllBytes(paths[0]);
            RomSize = first.Length;
            RomHash = StateSlotFile.HashBytes(first);

            int n = paths.Length;
            int structSize = Marshal.SizeOf(typeof(RetroGameInfo));
            IntPtr array = Marshal.AllocHGlobal(structSize * n);
            try
            {
                for (int i = 0; i < n; i++)
                {
                    byte[] rom = i == 0 ? first : File.ReadAllBytes(paths[i]);
                    IntPtr pathPtr = StringToHGlobalUtf8(paths[i]);
                    IntPtr dataPtr = Marshal.AllocHGlobal(rom.Length);
                    Marshal.Copy(rom, 0, dataPtr, rom.Length);
                    _specialKeepAlive.Add(pathPtr);
                    _specialKeepAlive.Add(dataPtr);

                    RetroGameInfo info = new RetroGameInfo();
                    info.path = pathPtr;
                    info.data = dataPtr;
                    info.size = new UIntPtr((uint)rom.Length);
                    info.meta = IntPtr.Zero;
                    if (_systemInfo.need_fullpath)
                    {
                        info.data = IntPtr.Zero;
                        info.size = UIntPtr.Zero;
                    }
                    Marshal.StructureToPtr(info, new IntPtr(array.ToInt64() + (long)i * structSize), false);
                }

                bool ok = _loadGameSpecial((uint)gameType, array, new UIntPtr((uint)n));
                if (!ok) return false;
                return AfterLoad();
            }
            finally
            {
                Marshal.FreeHGlobal(array);
            }
        }

        public bool LoadGame(string romPath)
        {
            _memoryRegions.Clear();
            _inputDescriptors.Clear();

            if (_systemInfo.need_fullpath)
            {
                /* N64/GC/Wii 這类核心只吃路径（need_fullpath）：不要把整张镜像读进内存
                   （GC/Wii ISO 1.4 GB）。RomHash 用“头 1 MB + 尾 1 MB + 文件长度”采样，
                   足够区分不同镜像，也用于即时存档的 ROM 校验。 */
                FileInfo fi = new FileInfo(romPath);
                RomSize = fi.Exists ? fi.Length : 0;
                /* ≤1 GB 仍用整份 SHA-256（SS/PS 的旧 .rhs 就是整份哈希，不能变）；
                   GC（1.36 GB）/Wii（4.7 GB）用取样哈希，避免每次载入多花几秒。 */
                RomHash = (fi.Exists && fi.Length <= 1024L * 1024L * 1024L)
                    ? StateSlotFile.HashFile(romPath)
                    : HashFileSampled(romPath, RomSize);
                _gamePathPtr = StringToHGlobalUtf8(romPath);
                _gameDataPtr = IntPtr.Zero;

                RetroGameInfo bigInfo = new RetroGameInfo();
                bigInfo.path = _gamePathPtr;
                bigInfo.data = IntPtr.Zero;
                bigInfo.size = UIntPtr.Zero;
                bigInfo.meta = IntPtr.Zero;

                if (!_loadGame(ref bigInfo)) return false;
                return AfterLoad();
            }

            byte[] rom = File.ReadAllBytes(romPath);
            RomSize = rom.Length;
            RomHash = StateSlotFile.HashBytes(rom);
            _gamePathPtr = StringToHGlobalUtf8(romPath);
            _gameDataPtr = Marshal.AllocHGlobal(rom.Length);
            Marshal.Copy(rom, 0, _gameDataPtr, rom.Length);

            RetroGameInfo info = new RetroGameInfo();
            info.path = _gamePathPtr;
            info.data = _gameDataPtr;
            info.size = new UIntPtr((uint)rom.Length);
            info.meta = IntPtr.Zero;

            if (_systemInfo.need_fullpath)
            {
                info.data = IntPtr.Zero;
                info.size = UIntPtr.Zero;
            }

            bool ok = _loadGame(ref info);
            if (!ok)
            {
                return false;
            }

            return AfterLoad();
        }

        /// <summary>
        /// 空内容启动：只跑 BIOS。单卡 multiboot 的子机就是“空卡开机”，
        /// BIOS 会停在联机下载等待，等母机把程序传过来。要求核心支持
        /// 无内容启动（netlink 核心 2026-10-31 起支持；旧核心会返回 false）。
        /// </summary>
        public bool LoadNoGame()
        {
            _memoryRegions.Clear();
            RomSize = 0;
            RomHash = string.Empty;
            _gamePathPtr = IntPtr.Zero;
            _gameDataPtr = IntPtr.Zero;

            RetroGameInfo info = new RetroGameInfo();
            info.path = IntPtr.Zero;
            info.data = IntPtr.Zero;
            info.size = UIntPtr.Zero;
            info.meta = IntPtr.Zero;

            if (!_loadGame(ref info))
            {
                return false;
            }

            return AfterLoad();
        }

        /// <summary>
        /// 设置手柄端口。DC（Flycast）有特殊要求：它要“4 个端口都被 front-end 初始化过”之后
        /// 才会在 retro_set_controller_port_device 里调用 update_variables(false)，
        /// 解析扩展槽选项（reicast_device_portN_slot1=VMU）。只设端口 0 的话扩展槽永远是 None，
        /// 主设备/VMU 根本不会创建 → 游戏一直提示“需要记忆卡”。
        /// 所以 DC 必须把 0/1 设成 JOYPAD、2/3 设成 NONE（RetroArch 也是这么做的）。
        /// </summary>
        private void SetupControllerPorts()
        {
            if (_setControllerPort == null) return;
            if (Environment.GetEnvironmentVariable("RETROTOOL_DC_PORTS_LOG") == "1")
            {
                try
                {
                    string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
                    Directory.CreateDirectory(dir);
                    File.AppendAllText(Path.Combine(dir, "dc-ports.log"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + " enter: platform=" + Platform +
                        " loaded=" + _loaded + "\r\n", Encoding.UTF8);
                }
                catch { }
            }
            _setControllerPort(0, DEVICE_JOYPAD);
            if (Platform == RetroPlatform.Dreamcast)
            {
                _setControllerPort(1, DEVICE_JOYPAD);
                _setControllerPort(2, DEVICE_NONE);
                _setControllerPort(3, DEVICE_NONE);
                return;
            }
            /* 原生双打机种：把 2P 端口也设为手柄。GB/GBC/NDS 等单打机种不设，避免多余端口。 */
            if (Platform == RetroPlatform.FC || Platform == RetroPlatform.SFC ||
                Platform == RetroPlatform.MD || Platform == RetroPlatform.Pce || Platform == RetroPlatform.PceCd ||
                Platform == RetroPlatform.PS || Platform == RetroPlatform.Arcade ||
                Platform == RetroPlatform.NeoGeo)
            {
                _setControllerPort(1, DEVICE_JOYPAD);
            }
        }

        private bool AfterLoad()
        {
            _loaded = true;
            SetupControllerPorts();
            _getAvInfo(out _av);

            if (UseAudio)
            {
                if (_audio != null && _audio.IsOpen)
                {
                    // 复用已打开的设备：只清缓冲+淡入。每次换 ROM 都关流/开流会
                    // 让设备唤醒、并把上一局波形截断，听感就是一声“啪”。
                    _audio.Flush();
                    _audio.Volume = _volume;
                    _audio.Speed = _audioSpeed;
                }
                else
                {
                    if (_audio != null)
                    {
                        _audio.Close();
                        _audio = null;
                    }

                    _audio = new AudioPlayer();
                    _audio.GapHeuristics = _audioGapHeuristics;
                    if (Environment.GetEnvironmentVariable("RETROTOOL_NO_AUDIO_OPEN") == "1")
                    {
                        _audio = null;
                    }
                    else if (!_audio.Open((int)_av.timing.sample_rate, AudioDeviceId))
                    {
                        _audio = null;
                    }
                    else
                    {
                        _audio.Volume = _volume;
                        _audio.Speed = _audioSpeed;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// 关闭并用当前 AudioDeviceName / AudioVolume 重新打开音频。
        /// 调用方必须持有模拟锁（与 retro_run 互斥），避免送数据和关闭并发。
        /// </summary>
        /// <summary>倒带/暂停时清空已排队音频，避免松开倒带后还听到旧声音。</summary>
        public void FlushAudio()
        {
            try
            {
                FlushSamples();
                if (_audio != null) _audio.Flush();
            }
            catch { }
        }
        public bool ReopenAudio()
        {
            if (_audio != null)
            {
                _audio.Close();
                _audio = null;
            }

            if (!_loaded || !UseAudio) return false;

            AudioPlayer player = new AudioPlayer();
            player.GapHeuristics = _audioGapHeuristics;
            AudioFlagLog("create player gap=" + _audioGapHeuristics);
            if (!player.Open((int)_av.timing.sample_rate, AudioDeviceId))
            {
                return false;
            }

            player.Volume = _volume;
            player.Speed = _audioSpeed;
            _audio = player;
            return true;
        }

        /// <summary>已经跑过的帧数（诊断用：前端排帧 vs 核心实际帧）。</summary>
        public long FrameCount;

        /// <summary>每跑完一帧在渲染线程上回调（前端用它触发重绘）。</summary>
        public Action FrameDone;

        /// <summary>诊断：相邻两帧的最大间隔（ms）与“>40ms 的长间隔”次数。</summary>
        public double MaxRunGapMs;
        public long LongRunGaps;
        public long RunGapTiny;    // <5ms：连发
        public long RunGapMid;     // 5~25ms：正常
        public long RunGapLong;    // 25~40ms：憋帧
        public double MaxFrameMs;  // 单帧核心耗时峰值
        public long SlowFrames;    // 单帧核心耗时 >20ms 的次数
        private long _lastRunAt;
        private long _npPollFirst;
        private long _npPollLast;

        /// <summary>
        /// 前端每帧调用。普通模式直接跑核心一帧；NDS 联机异步模式下只推进“呈现 tick”，
        /// 真正的 retro_run 由 NetpacketWorkerLoop 在后台线程执行（慢帧不阻塞呈现/音频）。
        /// </summary>
        public void Run()
        {
            if (_npAsyncActive)
            {
                PresentNetpacketFrame();
                return;
            }
            RunNativeFrame();
        }

        /// <summary>真正调用核心 retro_run 一帧并更新耗时统计（普通 Run 与异步 worker 共用）。</summary>
        private void RunNativeFrame()
        {
            if (_loaded)
            {
                EnsureHwRender();
                long now = System.Diagnostics.Stopwatch.GetTimestamp();
                if (_lastRunAt != 0)
                {
                    double gap = (now - _lastRunAt) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    if (gap > MaxRunGapMs) MaxRunGapMs = gap;
                    if (gap > 40.0) LongRunGaps++;
                    if (gap < 5.0) RunGapTiny++;
                    else if (gap < 25.0) RunGapMid++;
                    else RunGapLong++;
                }
                _lastRunAt = now;

                _npPollFirst = 0;
                _npPollLast = 0;
                long frameStart = System.Diagnostics.Stopwatch.GetTimestamp();
                _run();
                FrameCount++;

                double frameMs = (System.Diagnostics.Stopwatch.GetTimestamp() - frameStart) * 1000.0 /
                    System.Diagnostics.Stopwatch.Frequency;
                if (frameMs > MaxFrameMs) MaxFrameMs = frameMs;
                if (frameMs > 20.0) SlowFrames++;
                NetpacketWaitSpanMs = (_npPollFirst != 0 && _npPollLast > _npPollFirst)
                    ? (_npPollLast - _npPollFirst) * 1000.0 / System.Diagnostics.Stopwatch.Frequency : 0.0;
                if (NetpacketWaitSpanMs > NetpacketWaitMaxMs) NetpacketWaitMaxMs = NetpacketWaitSpanMs;
                NetpacketWaitSpanMs = (_npPollFirst != 0 && _npPollLast > _npPollFirst)
                    ? (_npPollLast - _npPollFirst) * 1000.0 / System.Diagnostics.Stopwatch.Frequency : 0.0;
                if (NetpacketWaitSpanMs > NetpacketWaitMaxMs) NetpacketWaitMaxMs = NetpacketWaitSpanMs;

                Action done = FrameDone;
                if (done != null) done();
            }
        }

        /// <summary>
        /// 核心要求硬件渲染时，必须在“调用 retro_run 的线程”上建 GL 上下文并 make current，
        /// 然后调核心的 context_reset。
        /// 注意：不能在 SET_HW_RENDER（retro_load_game）里建——那是前端 UI 线程，
        /// 上下文在 A 线程建好再拿到渲染线程 make current 会 0xC0000005（实测 PPSSPP）。
        /// PPSSPP 的 GLEW 初始化发生在 context_reset，所以第一次 Run 里建也来得及。
        /// </summary>
        private void EnsureHwContext()
        {
            if (_hwContextType == 6)
            {
                if (_vulkanHost == null)
                {
                    _vulkanHost = new VulkanHost();
                    if (!EnsureVulkanDevice()) { _vulkanHost = null; _hwFailed = true; }
                    else _hwResetPending = true;
                }
                return;
            }
            if (!_hwRequested || _glHost != null) return;

            GlHost host = new GlHost();
            int major = _hwVersionMajor >= 3 ? _hwVersionMajor : 3;
            int minor = _hwVersionMajor >= 3 ? _hwVersionMinor : 3;
            if (!host.Create(major, minor))
            {
                try { host.Dispose(); } catch { }
                _glHost = null;
                _hwFailed = true;
                return;
            }
            _glHost = host;
            _hwResetPending = true;
            host.MakeCurrent();
        }

        private bool _hwResetPending;

        /// <summary>
        /// 建 Vulkan 设备，且只在核心的协商接口登记之后建——核心的 create_device 回调就在那里，
        /// 由核心建设备才能带上它需要的扩展（std430 uniform 布局、shader interlock /
        /// rasterization order、image format list 等）；否则核心只能收养前端的裸设备、
        /// 走降级渲染路径（3D 场景发白）。
        /// </summary>
        private bool EnsureVulkanDevice()
        {
            if (_vulkanHost == null) return false;
            if (_vulkanDeviceCreated) return true;
            if (_vulkanNegotiation != IntPtr.Zero) _vulkanHost.SetNegotiation(_vulkanNegotiation);
            if (!_vulkanHost.Create())
            {
                try { System.IO.File.AppendAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "vulkan.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " vulkan create failed: " + (VulkanHost.LastError ?? "") + "\\r\\n"); } catch { }
                return false;
            }
            _vulkanDeviceCreated = true;
            try { System.IO.File.AppendAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "vulkan.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " vulkan device created by core, negotiation=" + (_vulkanNegotiation != IntPtr.Zero) + "\\r\\n"); } catch { }
            return true;
        }

        private void EnsureHwRender()
        {
            if (!_hwRequested) return;
            EnsureHwContext();
            if (_hwContextType == 6)
            {
                if (_vulkanHost == null || !_hwResetPending) return;
                _hwResetPending = false;
                if (_hwContextReset != IntPtr.Zero)
                {
                    HwResetFn resetVk = (HwResetFn)Marshal.GetDelegateForFunctionPointer(_hwContextReset, typeof(HwResetFn));
                    resetVk();
                }
                return;
            }
            if (_glHost == null || !_hwResetPending) return;

            _glHost.MakeCurrent();
            _hwResetPending = false;
            if (_hwContextReset != IntPtr.Zero)
            {
                HwResetFn reset = (HwResetFn)Marshal.GetDelegateForFunctionPointer(_hwContextReset, typeof(HwResetFn));
                reset();
            }
        }

        private bool _hwFailed;

        public void UnloadGame()
        {
            FlushSamples();

            if (_audio != null)
            {
                // 不关设备：换 ROM 时只清缓冲，避免关流/开流的爆音。
                _audio.Flush();
            }

            if (_loaded)
            {
                _unloadGame();
                _loaded = false;
            }
            _memoryRegions.Clear();
            RomHash = "";
            RomSize = 0;

            if (_gamePathPtr != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_gamePathPtr);
                _gamePathPtr = IntPtr.Zero;
            }
            if (_gameDataPtr != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_gameDataPtr);
                _gameDataPtr = IntPtr.Zero;
            }
        }

        public void Reset()
        {
            if (_loaded)
            {
                _reset();
            }
        }

        public byte[] Serialize()
        {
            if (!_loaded) return null;
            UIntPtr size = _serializeSize();
            long n = (long)size.ToUInt64();
            if (n <= 0) return null;

            IntPtr buf = Marshal.AllocHGlobal((int)n);
            try
            {
                if (!_serialize(buf, size)) return null;
                byte[] data = new byte[n];
                Marshal.Copy(buf, data, 0, data.Length);
                return data;
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }

        /// <summary>
        /// 快速倒带快照（Azahar ttrewind 核心）：非内存状态 + 稀疏 4KB 内存页，不走 zstd，
        /// 实测约 15 ms（原生普通 serialize 约 550 ms）。旧核心没有导出时返回 null。
        /// </summary>
        public bool SupportsFastState
        {
            get { return (_fastStateSave != null || _fastStateSaveInto != null) && _fastStateLoad != null; }
        }

        /// <summary>快速倒带快照直接写入调用方的固定缓冲区（避免 23 MB 托管数组分配/复制）。</summary>
        public bool SerializeFastInto(IntPtr dst, int capacity, out int length, out int ms)
        {
            length = 0;
            ms = 0;
            if (!_loaded || _fastStateSaveInto == null) return false;
            UIntPtr size;
            int internalMs;
            bool ok = _fastStateSaveInto(dst, new UIntPtr((uint)capacity), out size, out internalMs);
            ms = internalMs;
            long n = (long)size.ToUInt64();
            length = n > int.MaxValue ? -1 : (int)n;
            return ok && length > 0;
        }

        public byte[] SerializeFast(out int ms)
        {
            ms = 0;
            if (!_loaded || _fastStateSave == null) return null;
            UIntPtr size = UIntPtr.Zero;
            int internalMs = 0;
            IntPtr p = _fastStateSave(out size, out internalMs);
            ms = internalMs;
            long n = (long)size.ToUInt64();
            if (p == IntPtr.Zero || n <= 0 || n > int.MaxValue) return null;
            byte[] data = new byte[(int)n];
            Marshal.Copy(p, data, 0, (int)n);
            return data;
        }

        /// <summary>反转增量快速快照（ttrewind1.1）：每张只存状态归档 + 相对上一张的旧页内容。</summary>
        public bool SupportsFastDelta
        {
            get { return _fastDeltaReset != null && _fastDeltaSyncShadow != null && _fastDeltaSaveInto != null && _fastDeltaRestore != null; }
        }

        public void DeltaReset()
        {
            if (_fastDeltaReset != null) _fastDeltaReset();
        }

        public void DeltaSyncShadow()
        {
            if (_fastDeltaSyncShadow != null) _fastDeltaSyncShadow();
        }

        public bool SerializeFastDeltaInto(IntPtr dst, int capacity, out int length, out int ms)
        {
            length = 0;
            ms = 0;
            if (!_loaded || _fastDeltaSaveInto == null) return false;
            UIntPtr size;
            int internalMs;
            bool ok = _fastDeltaSaveInto(dst, new UIntPtr((uint)capacity), out size, out internalMs);
            ms = internalMs;
            long n = (long)size.ToUInt64();
            length = n > int.MaxValue ? -1 : (int)n;
            return ok && length > 0;
        }

        /// <summary>把 live 内存按 reverse 链旧页倒退到 target，然后加载 target 的状态归档。</summary>
        public bool RestoreFastDelta(byte[] target, int targetLength, byte[][] reverseBlobs, int[] reverseLengths)
        {
            if (!_loaded || _fastDeltaRestore == null || target == null || targetLength <= 0 || targetLength > target.Length)
                return false;
            int count = reverseBlobs == null ? 0 : reverseBlobs.Length;
            if (count > 0 && (reverseLengths == null || reverseLengths.Length != count)) return false;
            GCHandle targetPin = GCHandle.Alloc(target, GCHandleType.Pinned);
            List<GCHandle> pins = new List<GCHandle>();
            IntPtr ptrs = IntPtr.Zero, sizes = IntPtr.Zero;
            try
            {
                if (count > 0)
                {
                    ptrs = Marshal.AllocHGlobal(IntPtr.Size * count);
                    sizes = Marshal.AllocHGlobal(IntPtr.Size * count);
                    for (int i = 0; i < count; i++)
                    {
                        GCHandle pin = GCHandle.Alloc(reverseBlobs[i], GCHandleType.Pinned);
                        pins.Add(pin);
                        Marshal.WriteIntPtr(ptrs, i * IntPtr.Size, pin.AddrOfPinnedObject());
                        Marshal.WriteIntPtr(sizes, i * IntPtr.Size, new IntPtr(reverseLengths[i]));
                    }
                }
                return _fastDeltaRestore(targetPin.AddrOfPinnedObject(), new UIntPtr((uint)targetLength),
                    ptrs, sizes, new UIntPtr((uint)count));
            }
            catch
            {
                return false;
            }
            finally
            {
                for (int i = 0; i < pins.Count; i++) pins[i].Free();
                if (ptrs != IntPtr.Zero) Marshal.FreeHGlobal(ptrs);
                if (sizes != IntPtr.Zero) Marshal.FreeHGlobal(sizes);
                targetPin.Free();
            }
        }

        public bool UnserializeFast(byte[] data)
        {
            return UnserializeFast(data, data == null ? 0 : data.Length);
        }

        public bool UnserializeFast(byte[] data, int length)
        {
            if (!_loaded || _fastStateLoad == null || data == null || length <= 0 || length > data.Length) return false;
            IntPtr buf = Marshal.AllocHGlobal(length);
            try
            {
                Marshal.Copy(data, 0, buf, length);
                return _fastStateLoad(buf, new UIntPtr((uint)length));
            }
            catch
            {
                return false;
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }

        /// <summary>
        /// 序列化进“可复用缓冲区”。DC（Flycast）状态 36 MB，每秒 new 一次会在 LOH 上制造
        /// 36 MB/s 垃圾，实测每几秒一次 100~150 ms 的 GC 停顿；复用后就只剩序列化本身的 ~19 ms。
        /// 调用方负责保证 buffer 不与后台压缩线程共享（前端用两份轮换）。
        /// </summary>
        public byte[] SerializeInto(byte[] buffer)
        {
            if (!_loaded) return null;
            UIntPtr size = _serializeSize();
            long n = (long)size.ToUInt64();
            if (n <= 0) return null;
            if (buffer == null || buffer.Length != n) buffer = new byte[n];

            IntPtr buf = Marshal.AllocHGlobal((int)n);
            try
            {
                if (!_serialize(buf, size)) return null;
                Marshal.Copy(buf, buffer, 0, (int)n);
                return buffer;
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }

        /// <summary>核心 serialize 一份状态需要多少字节（melonDS 约 6.5 MB）。0 = 核心没报。</summary>
        public long SerializeSize
        {
            get
            {
                if (_serializeSize == null) return 0;
                return (long)_serializeSize().ToUInt64();
            }
        }

        /// <summary>
        /// need_fullpath 的大镜像取样哈希：头 1 MB + 尾 1 MB + 长度（SHA-256）。
        /// GC/Wii 的 ISO 有 1.4 GB，整份哈希每次载入要多花 1~2 秒，取样足够做“同 ROM”判断。
        /// </summary>
        private static string HashFileSampled(string path, long size)
        {
            try
            {
                const int chunk = 1024 * 1024;
                using (FileStream fs = File.OpenRead(path))
                {
                    List<byte> buf = new List<byte>(chunk * 2 + 8);
                    byte[] tmp = new byte[chunk];
                    int n = fs.Read(tmp, 0, tmp.Length);
                    for (int i = 0; i < n; i++) buf.Add(tmp[i]);
                    if (size > chunk * 2)
                    {
                        fs.Seek(-chunk, SeekOrigin.End);
                        n = fs.Read(tmp, 0, tmp.Length);
                        for (int i = 0; i < n; i++) buf.Add(tmp[i]);
                    }
                    byte[] len = BitConverter.GetBytes(size);
                    for (int i = 0; i < len.Length; i++) buf.Add(len[i]);
                    return StateSlotFile.HashBytes(buf.ToArray());
                }
            }
            catch
            {
                return "";
            }
        }

        public bool Unserialize(byte[] data)
        {
            if (!_loaded || data == null) return false;
            IntPtr buf = Marshal.AllocHGlobal(data.Length);
            try
            {
                Marshal.Copy(data, 0, buf, data.Length);
                return _unserialize(buf, new UIntPtr((uint)data.Length));
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }

        public IntPtr GetMemoryData(uint id)
        {
            /* 空载时绝不能问核心要内存：mGBA 的 retro_get_memory_size 在没 load_game 时
               会空指针访问（实测 0xC0000005，WER 报 mgba_libretro.dll）。 */
            if (!_loaded) return IntPtr.Zero;
            return _getMemoryData(id);
        }

        public long GetMemorySize(uint id)
        {
            if (!_loaded) return 0;
            return (long)_getMemorySize(id).ToUInt64();
        }

        public IntPtr GetSaveRam()
        {
            return GetMemoryData(MEMORY_SAVE_RAM);
        }

        public long GetSaveRamSize()
        {
            return GetMemorySize(MEMORY_SAVE_RAM);
        }

        /// <summary>GB MBC3+RTC 卡（宝可梦金/银/水晶等）的时钟数据；其他卡返回 0。</summary>
        public IntPtr GetRtcData()
        {
            return GetMemoryData(MEMORY_RTC);
        }

        public long GetRtcSize()
        {
            return GetMemorySize(MEMORY_RTC);
        }

        /// <summary>
        /// 存档目录（核心通过 GET_SAVE_DIRECTORY 拿）。melonDS 自己按“ROM 名.sav”写盘，
        /// 所以 NDS 可以在 LoadGame 之前指到 saves\Native\NDS\<游戏>\ 里。
        /// 传 null 恢复默认（saves\Native）。
        /// </summary>
        public string SaveDirectory
        {
            get { return _saveDir; }
            set
            {
                _saveDir = string.IsNullOrEmpty(value) ? _defaultSaveDir : value;
                Directory.CreateDirectory(_saveDir);
            }
        }

        public void SetButton(int id, bool down)
        {
            SetButton(0, id, down);
        }

        /// <summary>port 0 = 1P，port 1 = 2P，port 2/3 = 3P/4P（N64/NGC 四口）。</summary>
        public void SetButton(int port, int id, bool down)
        {
            bool[] target = (port >= 0 && port < MaxPorts) ? PadFor((uint)port) : null;
            if (target != null && id >= 0 && id < target.Length)
            {
                target[id] = down;
            }
        }

        /// <summary>松开所有按键（探针/测试工具用；模拟“手完全离开手柄”）。</summary>
        public void ClearButtons()
        {
            for (int i = 0; i < _buttons.Length; i++) _buttons[i] = false;
            for (int i = 0; i < _buttons2.Length; i++) _buttons2[i] = false;
            for (int i = 0; i < _buttons3.Length; i++) _buttons3[i] = false;
            for (int i = 0; i < _buttons4.Length; i++) _buttons4[i] = false;
        }

        public bool GetButton(int id)
        {
            return GetButton(0, id);
        }

        public bool GetButton(int port, int id)
        {
            bool[] source = (port >= 0 && port < MaxPorts) ? PadFor((uint)port) : null;
            if (source != null && id >= 0 && id < source.Length)
            {
                return source[id];
            }
            return false;
        }

        /// <summary>
        /// 设置 libretro 核心选项；核心通过 RETRO_ENVIRONMENT_GET_VARIABLE 读取。
        /// 必须在 retro_load_game 之前设置才生效（核心一般在初始化时读取一次）。
        /// </summary>
        [StructLayout(LayoutKind.Sequential)]
        private struct RetroCoreOptionValue
        {
            public IntPtr Value;
            public IntPtr Label;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RetroCoreOptionV2Def
        {
            public IntPtr Key;
            public IntPtr Desc;
            public IntPtr DescCategorized;
            public IntPtr Info;
            public IntPtr InfoCategorized;
            public IntPtr CategoryKey;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 128)]
            public RetroCoreOptionValue[] Values;
            public IntPtr DefaultValue;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RetroCoreOptionV1Def
        {
            public IntPtr Key;
            public IntPtr Desc;
            public IntPtr Info;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 128)]
            public RetroCoreOptionValue[] Values;
            public IntPtr DefaultValue;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RetroCoreOptionV2Category
        {
            public IntPtr Key;
            public IntPtr Desc;
            public IntPtr Info;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RetroCoreOptionsV2
        {
            public IntPtr Definitions;
            public IntPtr Categories;
        }

        private static string ReadUtf8(IntPtr p)
        {
            if (p == IntPtr.Zero) return "";
            int n = 0;
            while (true)
            {
                byte b;
                try { b = Marshal.ReadByte(p, n); } catch { break; }
                if (b == 0) break;
                n++;
                if (n > 8192) break;
            }
            if (n <= 0) return "";
            byte[] buf = new byte[n];
            Marshal.Copy(p, buf, 0, n);
            return Encoding.UTF8.GetString(buf);
        }

        private static List<KeyValuePair<string, string>> ReadValues(RetroCoreOptionValue[] values)
        {
            var list = new List<KeyValuePair<string, string>>();
            if (values == null) return list;
            foreach (var v in values)
            {
                if (v.Value == IntPtr.Zero) break;
                list.Add(new KeyValuePair<string, string>(ReadUtf8(v.Value), ReadUtf8(v.Label)));
            }
            return list;
        }

        private void AddCapturedOption(string key, string desc, string info, string category, string def,
            List<KeyValuePair<string, string>> values)
        {
            if (string.IsNullOrEmpty(key)) return;
            foreach (var existing in _coreOptionDefs)
            {
                if (string.Equals(existing.Key, key, StringComparison.Ordinal)) return;
            }
            var d = new CoreOptionDef
            {
                Key = key, Desc = desc, Info = info, Category = category, DefaultValue = def
            };
            if (values != null) d.Values.AddRange(values);
            _coreOptionDefs.Add(d);
        }

        private void ParseCoreOptionsV1(IntPtr defs)
        {
            if (defs == IntPtr.Zero) return;
            int size = Marshal.SizeOf(typeof(RetroCoreOptionV1Def));
            for (int i = 0; i < 4096; i++)
            {
                IntPtr p = new IntPtr(defs.ToInt64() + (long)i * size);
                var d = (RetroCoreOptionV1Def)Marshal.PtrToStructure(p, typeof(RetroCoreOptionV1Def));
                if (d.Key == IntPtr.Zero) break;
                AddCapturedOption(ReadUtf8(d.Key), ReadUtf8(d.Desc), ReadUtf8(d.Info), "", ReadUtf8(d.DefaultValue),
                    ReadValues(d.Values));
            }
        }

        private void ParseCoreOptionsV1Intl(IntPtr data)
        {
            if (data == IntPtr.Zero) return;
            IntPtr us = Marshal.ReadIntPtr(data, 0);
            if (us != IntPtr.Zero) ParseCoreOptionsV1(us);
        }

        private void ParseCoreOptionsV2(IntPtr data)
        {
            if (data == IntPtr.Zero) return;
            var top = (RetroCoreOptionsV2)Marshal.PtrToStructure(data, typeof(RetroCoreOptionsV2));
            var cats = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (top.Categories != IntPtr.Zero)
            {
                int cs = Marshal.SizeOf(typeof(RetroCoreOptionV2Category));
                for (int i = 0; i < 1024; i++)
                {
                    IntPtr p = new IntPtr(top.Categories.ToInt64() + (long)i * cs);
                    var c = (RetroCoreOptionV2Category)Marshal.PtrToStructure(p, typeof(RetroCoreOptionV2Category));
                    if (c.Key == IntPtr.Zero) break;
                    cats[ReadUtf8(c.Key)] = ReadUtf8(c.Desc);
                }
            }
            if (top.Definitions == IntPtr.Zero) return;
            int size = Marshal.SizeOf(typeof(RetroCoreOptionV2Def));
            for (int i = 0; i < 4096; i++)
            {
                IntPtr p = new IntPtr(top.Definitions.ToInt64() + (long)i * size);
                var d = (RetroCoreOptionV2Def)Marshal.PtrToStructure(p, typeof(RetroCoreOptionV2Def));
                if (d.Key == IntPtr.Zero) break;
                string catKey = ReadUtf8(d.CategoryKey);
                string cat;
                if (!cats.TryGetValue(catKey, out cat)) cat = catKey;
                AddCapturedOption(ReadUtf8(d.Key), ReadUtf8(d.Desc), ReadUtf8(d.Info), cat,
                    ReadUtf8(d.DefaultValue), ReadValues(d.Values));
            }
        }

        private void ParseCoreOptionsV2Intl(IntPtr data)
        {
            if (data == IntPtr.Zero) return;
            IntPtr us = Marshal.ReadIntPtr(data, 0);
            if (us != IntPtr.Zero) ParseCoreOptionsV2(us);
        }
        /// <summary>只加载核心并 Init，读取 SET_CORE_OPTIONS 定义（供专业设置弹窗）。</summary>
        public static List<CoreOptionDef> ProbeCoreOptions(string corePath)
        {
            var list = new List<CoreOptionDef>();
            if (string.IsNullOrEmpty(corePath) || !File.Exists(corePath)) return list;
            string full;
            try { full = Path.GetFullPath(corePath); } catch { full = corePath; }
            /* 游戏运行中：同一个核心 DLL 再 LoadLibrary 拿到的是同一个模块实例，
               retro_set_environment / retro_init / retro_deinit 会直接作用到正在运行的游戏上
               （实测：PSV 跑着时点"专业核心选项"→ 0xC0000005 / 0xC0000409 崩溃）。
               这种情况只返回运行实例已经解析好的选项，绝不再碰 DLL。 */
            if (ActiveCoreLoaded)
            {
                LibretroCore live = ActiveInstance;
                if (live != null && live._corePath != null
                    && string.Equals(live._corePath, full, StringComparison.OrdinalIgnoreCase))
                {
                    IReadOnlyList<CoreOptionDef> defs = live.CoreOptions;
                    if (defs != null)
                    {
                        for (int i = 0; i < defs.Count; i++) list.Add(defs[i]);
                    }
                    return list;
                }
                /* 换一个"框架型"核心也不在本进程加载（同 PeekSystemInfo 的规则） */
                if (MustProbeInHelperProcess(full)) return list;
            }
            try
            {
                using (LibretroCore c = new LibretroCore())
                {
                    c.UseAudio = false;
                    c.Load(full);
                    c.Init();
                    list.AddRange(c.CoreOptions);
                }
            }
            catch { }
            return list;
        }
        public void SetCoreOption(string key, string value)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (value == null)
            {
                _coreOptions.Remove(key);
            }
            else
            {
                _coreOptions[key] = value;
            }
        }

        public void ClearCoreOptions()
        {
            _coreOptions.Clear();
        }

        private T GetFn<T>(string name) where T : class
        {
            IntPtr p = GetProcAddress(_handle, name);
            if (p == IntPtr.Zero)
            {
                throw new Exception("核心缺少导出函数：" + name);
            }
            return (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
        }

        private static string PtrToStr(IntPtr p)
        {
            if (p == IntPtr.Zero) return "";
            return Marshal.PtrToStringAnsi(p);
        }

        /// <summary>读取核心给的 UTF-8 字符串（.NET Framework 没有 PtrToStringUTF8）。</summary>
        private static string PtrToUtf8(IntPtr p)
        {
            if (p == IntPtr.Zero) return "";

            int len = 0;
            while (Marshal.ReadByte(p, len) != 0)
            {
                len++;
                if (len > 4096) break;
            }
            if (len == 0) return "";

            byte[] buf = new byte[len];
            Marshal.Copy(p, buf, 0, len);
            return Encoding.UTF8.GetString(buf);
        }

        // RETRO_ENVIRONMENT_SET_MESSAGE: struct retro_message { const char* msg; unsigned frames; }
        private void ReadCoreMessage(IntPtr data)
        {
            if (data == IntPtr.Zero) return;

            string text = PtrToUtf8(Marshal.ReadIntPtr(data));
            if (text.Length == 0) return;

            Action<string> handler = CoreMessage;
            if (handler != null)
            {
                handler(text);
            }
        }

        /// <summary>SET_INPUT_DESCRIPTORS：retro_input_descriptor 数组，description==NULL 结束。</summary>
        private void ParseInputDescriptors(IntPtr data)
        {
            _inputDescriptors.Clear();
            if (data == IntPtr.Zero) return;
            try
            {
                int size = Marshal.SizeOf(typeof(RetroInputDescriptor));
                for (int i = 0; i < 512; i++)
                {
                    IntPtr at = new IntPtr(data.ToInt64() + (long)i * size);
                    RetroInputDescriptor d = (RetroInputDescriptor)Marshal.PtrToStructure(
                        at, typeof(RetroInputDescriptor));
                    if (d.description == IntPtr.Zero) break;
                    _inputDescriptors.Add(new InputDescriptor
                    {
                        Port = (int)d.port,
                        Device = (int)d.device,
                        Index = (int)d.index,
                        Id = (int)d.id,
                        Description = PtrToUtf8(d.description),
                    });
                }
            }
            catch
            {
            }
        }

        /// <summary>SET_CONTROLLER_INFO：retro_controller_info 数组，num_types==0 结束。</summary>
        private void ParseControllerInfo(IntPtr data)
        {
            _controllerDevices.Clear();
            if (data == IntPtr.Zero) return;
            try
            {
                int size = Marshal.SizeOf(typeof(RetroControllerInfo));
                int dsize = Marshal.SizeOf(typeof(RetroControllerDescription));
                for (int port = 0; port < 16; port++)
                {
                    IntPtr at = new IntPtr(data.ToInt64() + (long)port * size);
                    RetroControllerInfo ci = (RetroControllerInfo)Marshal.PtrToStructure(
                        at, typeof(RetroControllerInfo));
                    if (ci.num_types == 0) break;
                    List<string> names = new List<string>();
                    for (int i = 0; i < ci.num_types && i < 32; i++)
                    {
                        IntPtr dat = new IntPtr(ci.types.ToInt64() + (long)i * dsize);
                        RetroControllerDescription d = (RetroControllerDescription)Marshal.PtrToStructure(
                            dat, typeof(RetroControllerDescription));
                        names.Add(PtrToUtf8(d.desc));
                    }
                    _controllerDevices.Add(names);
                }
                if (Environment.GetEnvironmentVariable("RETROTOOL_ENV_LOG") == "1")
                {
                    StringBuilder sb = new StringBuilder();
                    for (int p = 0; p < _controllerDevices.Count; p++)
                    {
                        sb.Append("P").Append(p + 1).Append(':');
                        for (int i = 0; i < _controllerDevices[p].Count; i++)
                        {
                            sb.Append(i == 0 ? " " : " | ").Append(_controllerDevices[p][i]);
                        }
                        sb.Append("\r\n");
                    }
                    string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
                    Directory.CreateDirectory(dir);
                    File.WriteAllText(Path.Combine(dir, "controller-info.log"), sb.ToString(), Encoding.UTF8);
                }
            }
            catch
            {
            }
        }

        private readonly bool _envLog =
            Environment.GetEnvironmentVariable("RETROTOOL_ENV_LOG") == "1";

        private bool OnEnvironment(uint cmd, IntPtr data)
        {
            if (_envLog)
            {
                try
                {
                    string p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "env.log");
                    Directory.CreateDirectory(Path.GetDirectoryName(p));
                    File.AppendAllText(p, DateTime.Now.ToString("HH:mm:ss.fff") + " cmd=" + cmd +
                        " (0x" + cmd.ToString("X") + ")\r\n", Encoding.UTF8);
                }
                catch
                {
                }
            }
            uint c = cmd & 0xFFFF;

            switch (c)
            {
                case 1: // SET_ROTATION
                    return true;
                case 2: // GET_OVERSCAN
                    return false;
                case 3: // GET_CAN_DUPE
                    Marshal.WriteByte(data, 1);
                    return true;
                case 6: // SET_MESSAGE
                    ReadCoreMessage(data);
                    return true;
                case 7: // SHUTDOWN
                    /* 核心要前端收尾。Vita3K 在 Vulkan 设备丢失（驱动报错 / GPU 故障）后
                       每帧都失败，只能请前端重开；MainForm 会带存档退出并用 OpenGL 重开本作。 */
                    ShutdownRequested = true;
                    return true;
                case 8: // SET_PERFORMANCE_LEVEL
                    return true;
                case 9: // GET_SYSTEM_DIRECTORY
                    return WriteStringPtr(data, _systemDir);
                case 10: // SET_PIXEL_FORMAT
                    _pixelFormat = (RetroPixelFormat)Marshal.ReadInt32(data);
                    return true;
                case 11: // SET_INPUT_DESCRIPTORS
                    /* 街机：FBNeo 在这里报告“这个游戏有哪些键、各映射到 RetroPad 哪个按钮位”，
                       前端据此把 1~8 号面板键翻成真正的核心按钮（不同基板/不同游戏不一样）。 */
                    ParseInputDescriptors(data);
                    return true;
                case 12: // SET_KEYBOARD_CALLBACK（WiiU 软键盘/名字输入）
                    if (data == IntPtr.Zero) return false;
                    {
                        RetroKeyboardCallback kb = (RetroKeyboardCallback)Marshal.PtrToStructure(
                            data, typeof(RetroKeyboardCallback));
                        if (kb.keyboard_event == IntPtr.Zero) return false;
                        _keyboardEventCb = (KeyboardEventCb)Marshal.GetDelegateForFunctionPointer(
                            kb.keyboard_event, typeof(KeyboardEventCb));
                    }
                    return true;
                case 13: // SET_DISK_CONTROL_INTERFACE（FDS 等换盘）
                    if (data == IntPtr.Zero) return false;
                    BindDiskControl(Marshal.PtrToStructure<DiskControlCallback>(data));
                    return true;
                case 14: // SET_HW_RENDER：核心要硬件渲染（Citra/Azahar/Panda3DS/PPSSPP）
                    if (data == IntPtr.Zero || !AllowHwRender) return false;
                    {
                        int ctxType = Marshal.ReadInt32(data, 0);
                        try { System.IO.File.AppendAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "vulkan.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " case14 ctx=" + ctxType + " enabled=" + VulkanHost.Enabled + " allow=" + AllowHwRender + "\\r\\n"); } catch { }
                        if (ctxType < 1 || ctxType > 5)
                        {
                            /* D3D 一律拒绝；Vulkan 只在 RejectVulkan（PS3）时拒绝：
                               RPCS3 收到 false 会改走“frames are copied back through memory”
                               的软件呈现路径，前端才能拿到像素；Cemu 等其它核心保持原行为。 */
                            if (ctxType == 6 && !RejectVulkan) { /* 继续按 GL 处理（旧行为） */ }
                            else return false;
                        }
                        _hwRequested = true;
                        _hwContextType = ctxType;
                        if (ctxType == 6 && VulkanHost.Enabled)
                        {
                            /* 设备不能在这里就建：核心的调用顺序是“先 SET_HW_RENDER（case 14），
                               再交协商接口（case 43）”，而核心的 create_device 回调只有拿到
                               协商接口才存在。早建就只能用前端自己的裸设备——Vita3K 会因此
                               “RetroArch made the device itself”，丢掉 std430 uniform 布局、
                               shader interlock / rasterization order、format list 等扩展，
                               3D 场景走降级路径（实测画面发白）。真正的 Create 放到 case 41，
                               那时协商接口已登记，设备由核心按自己的需求创建。 */
                            if (_vulkanHost == null)
                            {
                                _vulkanHost = new VulkanHost();
                                _vulkanDeviceCreated = false;
                                if (_vulkanNegotiation != IntPtr.Zero) _vulkanHost.SetNegotiation(_vulkanNegotiation);
                            }
                            _hwContextReset = Marshal.ReadIntPtr(data, 8);
                            _hwDepth = Marshal.ReadByte(data, 32) != 0;
                            _hwStencil = Marshal.ReadByte(data, 33) != 0;
                            _hwResetPending = true;
                            return true;
                        }
                    }
                    /* 约定：context_reset 由“核心”填（前端在上下文就绪后调用）；
                       get_current_framebuffer / get_proc_address 由“前端”填（核心调用）。 */
                    _hwContextReset = Marshal.ReadIntPtr(data, 8);
                    _hwDepth = Marshal.ReadByte(data, 32) != 0;
                    _hwStencil = Marshal.ReadByte(data, 33) != 0;
                    _hwVersionMajor = Marshal.ReadInt32(data, 36);
                    _hwVersionMinor = Marshal.ReadInt32(data, 40);
                    if (_hwVersionMajor < 3) { _hwVersionMajor = 3; _hwVersionMinor = 3; }
                    /* 同一核心换 ROM（Ctrl+R / 同机种再载入）时 _glHost 还在，EnsureHwContext 不会再
                       新建上下文；不把 pending 置回 true 的话新游戏的第一次 Run 不会调 context_reset，
                       3DS(Azahar) 重载同一 ROM 会卡死在旧 GL 状态（实测）。 */
                    _hwResetPending = true;

                    _hwGetFboCb = HwGetFramebuffer;
                    _hwProcCb = HwGetProcAddress;
                    Marshal.WriteIntPtr(data, 16, Marshal.GetFunctionPointerForDelegate(_hwGetFboCb));
                    Marshal.WriteIntPtr(data, 24, Marshal.GetFunctionPointerForDelegate(_hwProcCb));
                    /* 注意：这里只登记回调，不能在 SET_HW_RENDER 里建 GL 上下文。
                       retro_load_game 在前端可能是 UI 线程调用，而渲染在另一条线程；
                       上下文建在 A 线程再拿到 B 线程 make current 会 0xC0000005。
                       真正的创建留到第一次 Run（渲染线程）里做，见 EnsureHwRender。 */
                    /* 某些核心（mupen 的 glsm/GLideN64）在 retro_load_game 里就要调 GL：
                       如果核心是在渲染线程上 load 的，这里可以安全地把上下文当场建好并 reset
                       （等价 RetroArch 的行为）。默认关闭，由前端按机种打开。 */
                    if (CreateHwContextInline)
                    {
                        EnsureHwContext();
                        if (_glHost != null)
                        {
                            _glHost.MakeCurrent();
                            _hwResetPending = false;
                            if (_hwContextReset != IntPtr.Zero)
                            {
                                HwResetFn reset = (HwResetFn)Marshal.GetDelegateForFunctionPointer(
                                    _hwContextReset, typeof(HwResetFn));
                                reset();
                            }
                        }
                    }
                    return true;
                case 15: // GET_VARIABLE
                    return WriteCoreVariable(data);
                case 16: // SET_VARIABLES
                    return true;
                case 17: // GET_VARIABLE_UPDATE
                    Marshal.WriteByte(data, 0);
                    return true;
                case 18: // SET_SUPPORT_NO_GAME
                    return true;
                case 19: // GET_LIBRETRO_PATH
                    return WriteStringPtr(data, _corePath);
                case 23: // SET_RUMBLE_INTERFACE
                    if (data == IntPtr.Zero) return false;
                    if (_rumbleSetStateCb == null) _rumbleSetStateCb = OnRumbleSetState;
                    Marshal.WriteIntPtr(data, Marshal.GetFunctionPointerForDelegate(_rumbleSetStateCb));
                    return true;
                case 27: // GET_LOG_INTERFACE
                    if (data == IntPtr.Zero) return false;
                    Marshal.WriteIntPtr(data, Marshal.GetFunctionPointerForDelegate(LogPrintfKeepAlive));
                    return true;
                case 73: // GET_HW_RENDER_CONTEXT_NEGOTIATION_INTERFACE_SUPPORT
                    if (data == IntPtr.Zero) return false;
                    Marshal.WriteInt32(data, 0, 0); // RETRO_HW_RENDER_INTERFACE_VULKAN
                    Marshal.WriteInt32(data, 4, 1); // v1 create_device
                    return true;
                case 43: // SET_HW_RENDER_CONTEXT_NEGOTIATION_INTERFACE（Vulkan）
                    if (data == IntPtr.Zero) return false;
                    _vulkanNegotiation = data;
                    /* 必须在建设备之前交给 VulkanHost：核心的 create_device1/2 就在这个结构里，
                       设备由核心建才能带上它需要的扩展（见 case 14 的说明）。 */
                    if (_vulkanHost != null) _vulkanHost.SetNegotiation(data);
                    return true;
                case 41: // GET_HW_RENDER_INTERFACE（Vulkan）
                    if (data == IntPtr.Zero || _vulkanHost == null) return false;
                    if (!EnsureVulkanDevice()) return false;
                    Marshal.WriteIntPtr(data, _vulkanHost.BuildInterface());
                    return true;
                case 31: // GET_SAVE_DIRECTORY
                    if (Environment.GetEnvironmentVariable("RETROTOOL_SAVEDIR_LOG") == "1")
                    {
                        try
                        {
                            string log = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "savedir.log");
                            Directory.CreateDirectory(Path.GetDirectoryName(log));
                            File.AppendAllText(log, DateTime.Now.ToString("HH:mm:ss.fff") + " " + _saveDir + "\r\n", Encoding.UTF8);
                        }
                        catch
                        {
                        }
                    }
                    return WriteStringPtr(data, _saveDir);
                case 32: // SET_SYSTEM_AV_INFO
                    _av = (RetroSystemAvInfo)Marshal.PtrToStructure(data, typeof(RetroSystemAvInfo));
                    if (Environment.GetEnvironmentVariable("RETROTOOL_AV_LOG") == "1")
                    {
                        try
                        {
                            string log = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "av.log");
                            Directory.CreateDirectory(Path.GetDirectoryName(log));
                            File.AppendAllText(log, string.Format("{0:HH:mm:ss.fff} rate={1} fps={2:0.###} av={3}x{4}\r\n",
                                DateTime.Now, _av.timing.sample_rate, _av.timing.fps,
                                _av.geometry.base_width, _av.geometry.base_height), Encoding.UTF8);
                        }
                        catch { }
                    }
                    return true;

                case 33: // SET_PROC_ADDRESS_CALLBACK
                    return false;
                case 34: // SET_SUBSYSTEM_INFO
                    ParseSubsystems(data);
                    return true;
                case 35: // SET_CONTROLLER_INFO
                    ParseControllerInfo(data);
                    return true;
                case 36: // SET_MEMORY_MAPS
                    ParseMemoryMap(data);
                    return true;
                case 37: // SET_GEOMETRY
                    _av.geometry = (RetroGameGeometry)Marshal.PtrToStructure(data, typeof(RetroGameGeometry));
                    return true;
                case 38: // GET_USERNAME
                    return WriteStringPtr(data, _username);
                case 39: // GET_LANGUAGE
                    Marshal.WriteInt32(data, 0);
                    return true;
                case 44: // SET_SERIALIZATION_QUIRKS
                    return true;
                case 51: // GET_INPUT_BITMASKS
                    return false;
                case 52: // GET_CORE_OPTIONS_VERSION
                    /* 仅探针/专业设置捕获时声明 v2；正常运行仍用 v0，避免行为变化。 */
                    Marshal.WriteInt32(data, 1);
                    return true;
                case 53: // SET_CORE_OPTIONS
                    ParseCoreOptionsV1(data);
                    return true;
                case 54: // SET_CORE_OPTIONS_INTL
                    ParseCoreOptionsV1Intl(data);
                    return true;
                case 55: // SET_CORE_OPTIONS_DISPLAY
                    return true;
                case 56: // GET_PREFERRED_HW_RENDER：我们只提供 OpenGL Core（3）
                    if (data != IntPtr.Zero) Marshal.WriteInt32(data, 3);
                    return true;
                case 57: // GET_DISK_CONTROL_INTERFACE_VERSION
                    if (data != IntPtr.Zero) Marshal.WriteInt32(data, 1);
                    return true;
                case 58: // SET_DISK_CONTROL_EXT_INTERFACE（Dolphin/GC-Wii 多盘 m3u 用这个）
                    if (data == IntPtr.Zero) return false;
                    /* 扩展结构的前 7 个函数指针与基础结构完全一致，按基础结构读即可。 */
                    BindDiskControl(Marshal.PtrToStructure<DiskControlCallback>(data));
                    return true;
                case 67: // SET_CORE_OPTIONS_V2
                    ParseCoreOptionsV2(data);
                    return true;
                case 68: // SET_CORE_OPTIONS_V2_INTL
                    ParseCoreOptionsV2Intl(data);
                    return true;
                case 69: // SET_CORE_OPTIONS_UPDATE_DISPLAY_CALLBACK
                    return true;
                case 78: // SET_NETPACKET_INTERFACE（melonDS DS：本地无线 = LAN multiplayer）
                    if (data == IntPtr.Zero) return false;
                    _netpacketCb = (RetroNetpacketCallback)Marshal.PtrToStructure(
                        data, typeof(RetroNetpacketCallback));
                    return _netpacketCb.start != IntPtr.Zero;
                case 25:
                case 65561: // GET_SENSOR_INTERFACE（6 轴：加速度计 + 陀螺仪）
                    try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "sensor-trace.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " GET_SENSOR_INTERFACE data=" + data + "\r\n"); } catch { }
                    if (data == IntPtr.Zero) return false;
                    if (_sensorSetStateCb == null)
                    {
                        _sensorSetStateCb = new SensorSetStateCb(SensorSetState);
                        _sensorGetInputCb = new SensorGetInputCb(SensorGetInput);
                    }
                    {
                        RetroSensorInterface iface = new RetroSensorInterface();
                        iface.set_state = Marshal.GetFunctionPointerForDelegate(_sensorSetStateCb);
                        iface.get_input = Marshal.GetFunctionPointerForDelegate(_sensorGetInputCb);
                        Marshal.StructureToPtr(iface, data, false);
                    }
                    return true;

                case 26:
                case 65562: // GET_CAMERA_INTERFACE（核心填好回调，前端给它喂图片帧）
                    if (data == IntPtr.Zero) return false;
                    try { StartCameraPump(data); } catch { }
                    return true;

                case 75: // GET_MICROPHONE_INTERFACE（实验变体 65611 掩码后也是 75）
                    if (data == IntPtr.Zero) return false;
                    /* PCE/PCE CD：核心不实现麦克风，直接拒绝接口，避免任何核心/外部组合
                       把 DualSense 麦克风打开（它的 0x31 音频帧会被 SDL 当成手柄输入）。 */
                    if (!Platforms.SupportsMicrophone(Platform))
                    {
                        if (Environment.GetEnvironmentVariable("RETROTOOL_MIC_LOG") == "1")
                        {
                            MicLog("denied platform=" + Platform);
                        }
                        return false;
                    }
                    if (_micOpenCb == null)
                    {
                        _micOpenCb = new MicOpenCb(MicOpen);
                        _micCloseCb = new MicCloseCb(MicClose);
                        _micGetParamsCb = new MicGetParamsCb(MicGetParams);
                        _micSetStateCb = new MicSetStateCb(MicSetState);
                        _micGetStateCb = new MicGetStateCb(MicGetState);
                        _micReadCb = new MicReadCb(MicRead);
                    }
                    {
                        RetroMicrophoneInterface iface = new RetroMicrophoneInterface();
                        iface.version = 1;
                        iface.open_mic = Marshal.GetFunctionPointerForDelegate(_micOpenCb);
                        iface.close_mic = Marshal.GetFunctionPointerForDelegate(_micCloseCb);
                        iface.get_params = Marshal.GetFunctionPointerForDelegate(_micGetParamsCb);
                        iface.set_state = Marshal.GetFunctionPointerForDelegate(_micSetStateCb);
                        iface.get_state = Marshal.GetFunctionPointerForDelegate(_micGetStateCb);
                        iface.read_mic = Marshal.GetFunctionPointerForDelegate(_micReadCb);
                        Marshal.StructureToPtr(iface, data, false);
                    }
                    MicInterfaceProvided = true;
                    return true;

                default:
                    if (Environment.GetEnvironmentVariable("RETROTOOL_ENV_TRACE") == "1")
                    {
                        try
                        {
                            string log = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "env-trace.log");
                            Directory.CreateDirectory(Path.GetDirectoryName(log));
                            File.AppendAllText(log, DateTime.Now.ToString("HH:mm:ss.fff") + " cmd=" + cmd + "\r\n", Encoding.UTF8);
                        }
                        catch
                        {
                        }
                    }
                    return false;
            }
        }

        private void ParseMemoryMap(IntPtr data)
        {
            _memoryRegions.Clear();

            IntPtr descPtr = Marshal.ReadIntPtr(data, 0);
            int count = Marshal.ReadInt32(data, IntPtr.Size);
            if (descPtr == IntPtr.Zero || count <= 0) return;

            int size = Marshal.SizeOf(typeof(RetroMemoryDescriptor));
            List<uint> seen = new List<uint>();

            for (int i = 0; i < count; i++)
            {
                IntPtr p = new IntPtr((long)descPtr + (long)i * size);
                RetroMemoryDescriptor d = (RetroMemoryDescriptor)Marshal.PtrToStructure(p, typeof(RetroMemoryDescriptor));

                if (d.ptr == IntPtr.Zero || d.len == UIntPtr.Zero) continue;

                uint addr = (uint)d.start.ToUInt64();
                int len = (int)d.len.ToUInt64();
                if (len <= 0) continue;
                if (seen.Contains(addr)) continue;
                seen.Add(addr);

                IntPtr ptr = d.ptr;
                long offset = (long)d.offset.ToUInt64();
                if (offset > 0 && offset < len)
                {
                    ptr = new IntPtr((long)ptr + offset);
                    len -= (int)offset;
                }

                MemoryRegion r = new MemoryRegion();
                r.Name = RegionName(addr);
                r.Address = addr;
                r.Pointer = ptr;
                r.Length = len;
                _memoryRegions.Add(r);
            }
        }

        private string RegionName(uint addr)
        {
            return Platforms.RegionName(Platform, addr);
        }

        private bool WriteStringPtr(IntPtr data, string value)
        {
            if (value == null) return false;
            IntPtr p = StringToHGlobalUtf8(value);
            _envStrings.Add(p);
            Marshal.WriteIntPtr(data, p);
            return true;
        }

        private static readonly object RecentLogLock = new object();
        private static readonly List<string> _recentLog = new List<string>();

        private static void RecentLogAdd(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            lock (RecentLogLock)
            {
                _recentLog.Add(text);
                if (_recentLog.Count > 400) _recentLog.RemoveRange(0, _recentLog.Count - 400);
            }
        }

        /// <summary>最近的核心日志（内存里，最多 400 行）；街机载入失败时用来给用户看原文。</summary>
        public static string[] RecentLog
        {
            get { lock (RecentLogLock) { return _recentLog.ToArray(); } }
        }

        public static void ClearRecentLog()
        {
            lock (RecentLogLock) { _recentLog.Clear(); }
        }

        private static string LogLevelName(int level)
        {
            switch (level)
            {
                case 0: return "D";
                case 1: return "I";
                case 2: return "W";
                case 3: return "E";
                default: return "?";
            }
        }

        /// <summary>
        /// 核心日志回调（x64 变参）。libretro 的 log_cb 是 printf 风格，除了 %s 还有
        /// %d/%08x（FBNeo 报“缺哪个 ROM、CRC 多少”就靠它），所以这里做一个小格式化器。
        /// </summary>
        private static void CoreLogPrintf(int level, IntPtr fmt, IntPtr arg1, IntPtr arg2, IntPtr arg3, IntPtr arg4)
        {
            try
            {
                string f = fmt == IntPtr.Zero ? "" : Marshal.PtrToStringAnsi(fmt);
                if (f == null) f = "";
                IntPtr[] args = new IntPtr[4] { arg1, arg2, arg3, arg4 };
                string text = FormatCoreLog(f, args);
                text = text.Replace("\r", "").Replace("\n", " ");

                /* 街机载入失败时要把 FBNeo 的 "missing file" / "Romset is unknown" 原文给用户看，
                   所以最近 400 行无论是否落盘都留在内存里。 */
                RecentLogAdd(text);
                if (!CoreLogToFile) return;

                /* 安静模式（PSV 即时存档实验自动开启日志时）：丢掉每帧级别的高频行。
                   present-src 约 26 行/秒，逐行开关文件会压在渲染热路径上。 */
                if (CoreLogQuiet)
                {
                    string t = text;
                    if (t.Contains("present-src") || t.Contains("retro_run.tick")
                        || t.Contains("retro_run.vk_sync") || t.Contains("retro_run.vk_blit")
                        || t.Contains("retro_run.enter") || t.Contains("timing: process_batches"))
                        return;
                }

                lock (CoreLogLock)
                {
                    string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
                    Directory.CreateDirectory(dir);
                    File.AppendAllText(Path.Combine(dir, "core.log"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + " [" + LogLevelName(level) + "] " + text + "\r\n",
                        Encoding.UTF8);
                }
            }
            catch
            {
            }
        }

        /// <summary>printf 风格日志的小格式化器：支持 %s %d %u %x %08x %c %p 与宽度。</summary>
        private static string FormatCoreLog(string fmt, IntPtr[] args)
        {
            if (fmt.Length == 0) return "";
            if (fmt.IndexOf('%') < 0) return fmt;
            StringBuilder sb = new StringBuilder(fmt.Length + 32);
            int ai = 0;
            for (int i = 0; i < fmt.Length; i++)
            {
                char c = fmt[i];
                if (c != '%')
                {
                    sb.Append(c);
                    continue;
                }
                if (i + 1 >= fmt.Length)
                {
                    sb.Append('%');
                    break;
                }
                int start = i;
                i++;
                /* EKA2L1 / spdlog 风格：log_cb(level, "%.*s\n", len, text)。
                   精度由下一个 int 参数给出，随后才是字符串指针；不支持时日志全变成 "%*s"。 */
                if (i + 2 < fmt.Length && fmt[i] == '.' && fmt[i + 1] == '*' && fmt[i + 2] == 's')
                {
                    if (ai + 1 >= args.Length)
                    {
                        sb.Append("%.*s");
                    }
                    else
                    {
                        int prec = (int)args[ai++];
                        IntPtr sp = args[ai++];
                        if (sp == IntPtr.Zero) sb.Append("(null)");
                        else if (prec > 0)
                        {
                            if (prec > 16384) prec = 16384;
                            byte[] bytes = new byte[prec];
                            Marshal.Copy(sp, bytes, 0, prec);
                            sb.Append(Encoding.UTF8.GetString(bytes));
                        }
                    }
                    i += 2;
                    continue;
                }
                while (i < fmt.Length && "-+ #0".IndexOf(fmt[i]) >= 0) i++;
                string width = "";
                while (i < fmt.Length && fmt[i] >= '0' && fmt[i] <= '9')
                {
                    width += fmt[i];
                    i++;
                }
                if (i < fmt.Length && fmt[i] == '.')
                {
                    i++;
                    while (i < fmt.Length && fmt[i] >= '0' && fmt[i] <= '9') i++;
                }
                while (i < fmt.Length && (fmt[i] == 'l' || fmt[i] == 'h' || fmt[i] == 'z' || fmt[i] == 'j')) i++;
                if (i >= fmt.Length)
                {
                    sb.Append(fmt.Substring(start));
                    break;
                }
                char conv = fmt[i];
                if (conv == '%')
                {
                    sb.Append('%');
                    continue;
                }
                if (ai >= args.Length)
                {
                    sb.Append('%').Append(conv);
                    continue;
                }
                IntPtr v = args[ai++];
                switch (char.ToLowerInvariant(conv))
                {
                    case 's':
                        sb.Append(v == IntPtr.Zero ? "(null)" : Marshal.PtrToStringAnsi(v));
                        break;
                    case 'c':
                        sb.Append((char)(int)v);
                        break;
                    case 'd':
                    case 'i':
                        sb.Append(((int)v).ToString(System.Globalization.CultureInfo.InvariantCulture));
                        break;
                    case 'u':
                        sb.Append(((uint)v).ToString(System.Globalization.CultureInfo.InvariantCulture));
                        break;
                    case 'x':
                    case 'X':
                        {
                            string w = width.TrimStart('0');
                            string hex = w.Length == 0
                                ? ((uint)v).ToString("x")
                                : ((uint)v).ToString("x" + w);
                            if (conv == 'X') hex = hex.ToUpperInvariant();
                            sb.Append(hex);
                            break;
                        }
                    case 'p':
                        sb.Append("0x").Append(((ulong)v).ToString("x"));
                        break;
                    default:
                        sb.Append('%').Append(conv);
                        ai--;
                        break;
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// 把字符串写进非托管内存，按 UTF-8 编码。libretro 约定所有传给核心的 char* 都是 UTF-8。
        /// 用 StringToHGlobalAnsi 会按系统 ANSI 码页（本机 936/GBK）编码：核心拿 GBK 字节去
        /// fopen 含中文的存档目录/文件名时会失败，而且失败是静默的（melonDS 的 SRAM 落盘
        /// 只在 fopen 成功时打印）。2026-11-26 实测：英文存档目录能写 .sav，中文目录一个字节都不写。
        /// </summary>
        private static IntPtr StringToHGlobalUtf8(string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value ?? "");
            IntPtr p = Marshal.AllocHGlobal(bytes.Length + 1);
            Marshal.Copy(bytes, 0, p, bytes.Length);
            Marshal.WriteByte(p, bytes.Length, 0);
            return p;
        }

        // retro_variable { const char* key; const char* value; }
        private bool WriteCoreVariable(IntPtr data)
        {
            if (data == IntPtr.Zero) return false;
            string key = PtrToStr(Marshal.ReadIntPtr(data));
            string value;
            if (key.Length == 0 || !_coreOptions.TryGetValue(key, out value) || value == null)
            {
                if (_envLog)
                {
                    try
                    {
                        string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
                        Directory.CreateDirectory(dir);
                        File.AppendAllText(Path.Combine(dir, "env.log"),
                            DateTime.Now.ToString("HH:mm:ss.fff") + " VAR " + key + " -> (default)\r\n",
                            Encoding.UTF8);
                    }
                    catch { }
                }
                return false;
            }
            if (_envLog)
            {
                try
                {
                    string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
                    Directory.CreateDirectory(dir);
                    File.AppendAllText(Path.Combine(dir, "env.log"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + " VAR " + key + " -> " + value + "\r\n",
                        Encoding.UTF8);
                }
                catch { }
            }
            /* libretro 核心选项按 UTF-8 传（核心用 strcmp 比较，例如 GB 调色板名里的 ↑↓←→）。
               StringToHGlobalAnsi 会按系统 ANSI 码页（本机 936/GBK）编码，对不上核心里的
               UTF-8 字符串，核心就会静默忽略这个选项。 */
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            IntPtr p = Marshal.AllocHGlobal(bytes.Length + 1);
            Marshal.Copy(bytes, 0, p, bytes.Length);
            Marshal.WriteByte(p, bytes.Length, 0);
            _envStrings.Add(p);
            Marshal.WriteIntPtr(data, IntPtr.Size, p);
            return true;
        }

        private void OnVideo(IntPtr data, uint width, uint height, UIntPtr pitch)
        {
            if (_hwRequested)
            {
                if (data == IntPtr.Zero) { FrameReady = true; return; }
                OnVideoHw(data, width, height);
                return;
            }

            if (data == IntPtr.Zero)
            {
                FrameReady = true;
                return;
            }

            int w = (int)width;
            int h = (int)height;
            int p = (int)pitch.ToUInt64();
            if (w <= 0 || h <= 0) return;

            lock (FrameLock)
            {
                try
                {
                EnsureFrame(w, h);
                BitmapData bd = _frame.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                try
                {
                    for (int y = 0; y < h; y++)
                    {
                        IntPtr src = new IntPtr((long)data + (long)y * p);
                        IntPtr dst = new IntPtr((long)bd.Scan0 + (long)y * bd.Stride);

                        if (_pixelFormat == RetroPixelFormat.XRGB8888)
                        {
                            Marshal.Copy(src, _tmp, 0, w * 4);
                            Marshal.Copy(_tmp, 0, dst, w * 4);
                        }
                        else if (_pixelFormat == RetroPixelFormat.RGB565)
                        {
                            Marshal.Copy(src, _tmp, 0, w * 2);
                            int si = 0;
                            int di = 0;
                            for (int x = 0; x < w; x++)
                            {
                                int v = _tmp[si] | (_tmp[si + 1] << 8);
                                _out[di] = (byte)((v & 0x1F) * 255 / 31);
                                _out[di + 1] = (byte)(((v >> 5) & 0x3F) * 255 / 63);
                                _out[di + 2] = (byte)(((v >> 11) & 0x1F) * 255 / 31);
                                _out[di + 3] = 255;
                                si += 2;
                                di += 4;
                            }
                            Marshal.Copy(_out, 0, dst, w * 4);
                        }
                        else
                        {
                            Marshal.Copy(src, _tmp, 0, w * 2);
                            int si = 0;
                            int di = 0;
                            for (int x = 0; x < w; x++)
                            {
                                int v = _tmp[si] | (_tmp[si + 1] << 8);
                                _out[di] = (byte)((v & 0x1F) * 255 / 31);
                                _out[di + 1] = (byte)(((v >> 5) & 0x1F) * 255 / 31);
                                _out[di + 2] = (byte)(((v >> 10) & 0x1F) * 255 / 31);
                                _out[di + 3] = 255;
                                si += 2;
                                di += 4;
                            }
                            Marshal.Copy(_out, 0, dst, w * 4);
                        }
                    }
                }
                finally
                {
                    _frame.UnlockBits(bd);
                }
                }
                catch (InvalidOperationException)
                {
                    /* 有窗口正在用这张 Bitmap（GDI+ 忙）：这帧不画，下帧再来。 */
                    return;
                }
            }

            MaybeDumpFrame();
            FrameReady = true;
        }

        /// <summary>
        /// 把当前帧像素拷到调用方缓冲（只在这段拷贝期间持有 FrameLock）。
        /// 绘制线程拿这份拷贝慢慢缩放/画，绝不能在画的时候一直占着 FrameLock：
        /// 大窗口下 GDI+ 缩放一帧要 100ms 量级，会把核心 Run() 一起堵住（表现为掉到 25fps + 音频欠载）。
        /// </summary>
        public byte[] CopyFramePixels(ref byte[] buffer, out int width, out int height, out int stride)
        {
            width = 0;
            height = 0;
            stride = 0;
            lock (FrameLock)
            {
                if (_frame == null) return null;
                width = _frame.Width;
                height = _frame.Height;
                BitmapData bd = null;
                try
                {
                    bd = _frame.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly,
                        PixelFormat.Format32bppRgb);
                    stride = bd.Stride;
                    int need = stride * height;
                    if (buffer == null || buffer.Length < need) buffer = new byte[need];
                    for (int y = 0; y < height; y++)
                    {
                        Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), buffer, y * stride, stride);
                    }
                    return buffer;
                }
                catch (InvalidOperationException)
                {
                    width = height = stride = 0;
                    return null;
                }
                finally
                {
                    if (bd != null)
                    {
                        try { _frame.UnlockBits(bd); } catch { }
                    }
                }
            }
        }

        /// <summary>硬件渲染帧：核心画进我们的 FBO（data 就是 FBO id），这里读回来转成 Bitmap。</summary>
        private void OnVideoHw(IntPtr fbo, uint width, uint height)
        {
            /* 诊断开关：跳过 glReadPixels。用来区分“核心自己卡住”和“前端回读 FBO 卡住”。 */
            if (SkipHwReadback)
            {
                FrameReady = true;
                return;
            }
            int w = (int)width;
            int h = (int)height;
            if (w <= 0 || h <= 0) return;
            if (_hwContextType == 6)
            {
                if (_vulkanHost == null) return;
                Bitmap vk = _vulkanHost.Capture(_vulkanHost.CurrentImage, w, h);
                if (vk != null)
                {
                    lock (FrameLock) { _frame = vk; _frameW = w; _frameH = h; }
                    FrameReady = true;
                }
                return;
            }
            if (_glHost == null) return;

            int need = w * h * 4;
            bool trace = Environment.GetEnvironmentVariable("RETROTOOL_HW_TRACE") == "1";
            IntPtr buf = Marshal.AllocHGlobal(need);
            try
            {
                /* libretro 约定：video_cb 的 data == RETRO_HW_FRAME_BUFFER_VALID（(void*)-1）表示
                   “用前端当前 FBO”；0 也按前端 FBO 处理。xemu / RPCS3 / Cemu / Xenia 都会传 -1，
                   以前直接把 -1 绑成 GL framebuffer → 读回来全是 0（黑/纯色）。 */
                IntPtr target = (fbo == new IntPtr(-1) || fbo == IntPtr.Zero) ? IntPtr.Zero : fbo;
                int readFbo;
                if (Environment.GetEnvironmentVariable("RETROTOOL_HW_DEFAULT_FBO") == "1")
                {
                    readFbo = 0;
                }
                else if (target == IntPtr.Zero)
                {
                    readFbo = -1;
                }
                else if (target.ToInt64() > 0xFFFF)
                {
                    /* RPCS3 实测传的是指针样式的值（约 0x7FFD…，不是 FBO id），
                       当 FBO 绑会读到垃圾；这种情况按“当前 FBO”读。 */
                    readFbo = -1;
                }
                else
                {
                    readFbo = (int)target.ToInt64();
                }
                /* 直接读 BGRA（GL_BGRA）：与 Format32bppRgb 的内存顺序一致，每行一次 memcpy。
                   以前用 GL_RGBA + 逐像素换序，1280×720 每帧 92 万像素的托管循环会把
                   Cemu 从 58fps 拖到 16fps（实测），这里换成整行拷贝。 */
                if (Environment.GetEnvironmentVariable("RETROTOOL_HW_READ_CURRENT") == "1")
                {
                    /* 诊断：核心可能自己绑了 FBO（GamePad 画面），直接读“当前绑定”而不是我们的 FBO。 */
                    _glHost.ReadPixelsFromCurrentBgra(w, h, buf);
                }
                else
                {
                    _glHost.ReadPixelsFromBgra(readFbo, w, h, buf);
                }
                uint glErr = _glHost.LastGlError();

                lock (FrameLock)
                {
                    try
                    {
                        EnsureFrame(w, h);
                        BitmapData bd = _frame.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly,
                            PixelFormat.Format32bppRgb);
                        try
                        {
                            for (int y = 0; y < h; y++)
                            {
                                IntPtr src = new IntPtr((long)buf + (long)(h - 1 - y) * w * 4);  // GL 原点在左下
                                IntPtr dst = new IntPtr((long)bd.Scan0 + (long)y * bd.Stride);
                                CopyMemory(dst, src, (UIntPtr)(uint)(w * 4));
                            }
                        }
                        finally
                        {
                            _frame.UnlockBits(bd);
                        }
                    }
                    catch (InvalidOperationException)
                    {
                        /* 有窗口正在用这张 Bitmap（GDI+ 忙）：这帧不画，下帧再来。 */
                        return;
                    }
                }

                if (trace)
                {
                    try
                    {
                        if (_hwPixels == null || _hwPixels.Length < need) _hwPixels = new byte[need];
                        Marshal.Copy(buf, _hwPixels, 0, need);
                        uint sum = 0;
                        for (int i = 0; i < need; i += 4096) sum = sum * 31 + _hwPixels[i];
                        string line = DateTime.Now.ToString("HH:mm:ss.fff") + " fbo=" + fbo.ToInt64() +
                            " cur=" + _glHost.CurrentFramebuffer() + " own=" + _glHost.FramebufferId +
                            " w=" + w + " h=" + h + " err=0x" + glErr.ToString("X") + " sum=" + sum + "\r\n";
                        string log = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "hw-trace.log");
                        Directory.CreateDirectory(Path.GetDirectoryName(log));
                        File.AppendAllText(log, line, Encoding.UTF8);
                    }
                    catch
                    {
                    }
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }

            MaybeDumpFrame();
            FrameReady = true;
        }

        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")]
        private static extern void CopyMemory(IntPtr dest, IntPtr src, UIntPtr count);

        private int _frameW;
        private int _frameH;

        private void EnsureFrame(int w, int h)
        {
            /* 不读 _frame.Width/Height：那张 Bitmap 可能正被另一个窗口绘图中，
               GDI+ 会抛 “对象当前正在其他地方使用”。尺寸用缓存值判断。 */
            if (_frame != null && _frameW == w && _frameH == h)
            {
                return;
            }

            if (_frame != null)
            {
                _frame.Dispose();
                _frame = null;
            }

            _frame = new Bitmap(w, h, PixelFormat.Format32bppRgb);
            _frameW = w;
            _frameH = h;
            _tmp = new byte[w * 4];
            _out = new byte[w * 4];
        }

        private void OnAudioSample(short left, short right)
        {
            if (_audio == null || MuteAudio) return;

            _sampleBuf[_sampleCount * 2] = left;
            _sampleBuf[_sampleCount * 2 + 1] = right;
            _sampleCount++;

            if (_sampleCount >= 512)
            {
                FlushSamples();
            }
        }

        private void FlushSamples()
        {
            if (_sampleCount > 0 && _audio != null)
            {
                _audio.Write(_sampleBuf, _sampleCount);
            }
            _sampleCount = 0;
        }

        private UIntPtr OnAudioBatch(IntPtr data, UIntPtr frames)
        {
            if (MuteAudio) return frames;

            int n = (int)frames.ToUInt64();
            if (n > 0 && _audio != null)
            {
                if (_sampleCount > 0)
                {
                    FlushSamples();
                }
                TapAudioBatch(data, n);
                /* 手柄扬声器（蓝牙）：把核心音频直接塞 HID；内部有环形缓冲+写线程，不阻塞渲染 */
                if (DualSenseAudio.Instance.Enabled) DualSenseAudio.Instance.Push(data, n);
                DumpAudioBatch(data, n);
                if (Environment.GetEnvironmentVariable("RETROTOOL_AUDIO_BATCH_LOG") == "1")
                {
                    try
                    {
                        _audioBatchTotal += n;
                        _audioBatchCount++;
                        if (_audioBatchCount <= 4000)
                        {
                            string log = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "audio-batch.log");
                            Directory.CreateDirectory(Path.GetDirectoryName(log));
                            File.AppendAllText(log, string.Format("{0:HH:mm:ss.fff} n={1} total={2} rate={3}\r\n",
                                DateTime.Now, n, _audioBatchTotal,
                                _audio == null ? 0 : _audio.OutputRate), Encoding.UTF8);
                        }
                    }
                    catch { }
                }
                _audio.Write(data, n);
            }
            return frames;
        }

        /// <summary>
        /// 诊断：RETROTOOL_AUDIO_TAP=1 时把前 12 个音频批次的开头样本写到
        /// notes\audio-tap-&lt;pid&gt;.txt，用来判断爆音是核心给的数据还是播放层引入的。
        /// </summary>
        private System.IO.FileStream _audioDump;
        private long _audioDumpBytes;
        private long _audioBatchTotal;
        private long _audioBatchCount;

        /// <summary>RETROTOOL_AUDIO_DUMP=&lt;path&gt;：把核心音频原样落到 16bit 立体声裸 PCM（诊断用）。</summary>
        private void DumpAudioBatch(IntPtr data, int frames)
        {
            string path = Environment.GetEnvironmentVariable("RETROTOOL_AUDIO_DUMP");
            if (string.IsNullOrEmpty(path) || frames <= 0) return;
            try
            {
                if (_audioDump == null)
                {
                    _audioDump = new System.IO.FileStream(path, System.IO.FileMode.Create,
                        System.IO.FileAccess.Write, System.IO.FileShare.Read);
                }
                int bytes = frames * 4;
                byte[] buf = new byte[bytes];
                Marshal.Copy(data, buf, 0, bytes);
                _audioDump.Write(buf, 0, bytes);
                _audioDumpBytes += bytes;
            }
            catch
            {
            }
        }

        private void TapAudioBatch(IntPtr data, int frames)
        {
            if (_audioTapBatches >= 12) return;
            if (Environment.GetEnvironmentVariable("RETROTOOL_AUDIO_TAP") == null) return;
            ++_audioTapBatches;

            int count = Math.Min(frames * 2, 512);
            short[] tmp = new short[count];
            Marshal.Copy(data, tmp, 0, count);

            int firstNonZero = -1;
            int peak = 0;
            for (int i = 0; i < count; i++)
            {
                int a = Math.Abs((int)tmp[i]);
                if (a > peak) peak = a;
                if (firstNonZero < 0 && a > 0) firstNonZero = i;
            }

            StringBuilder sb = new StringBuilder();
            sb.Append("batch=").Append(_audioTapBatches).Append(" frames=").Append(frames)
              .Append(" firstNonZero=").Append(firstNonZero).Append(" peak=").Append(peak)
              .Append(" head=");
            int head = Math.Min(count, 16);
            for (int i = 0; i < head; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(tmp[i]);
            }
            sb.Append('\n');

            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "audio-tap-" +
                    System.Diagnostics.Process.GetCurrentProcess().Id + ".txt"), sb.ToString());
            }
            catch
            {
            }
        }

        private void OnInputPoll()
        {
        }

        private void BindDiskControl(DiskControlCallback d)
        {
            if (d.SetEjectState != IntPtr.Zero)
                _diskSetEject = (DiskSetEjectFn)Marshal.GetDelegateForFunctionPointer(d.SetEjectState, typeof(DiskSetEjectFn));
            if (d.GetEjectState != IntPtr.Zero)
                _diskGetEject = (DiskGetEjectFn)Marshal.GetDelegateForFunctionPointer(d.GetEjectState, typeof(DiskGetEjectFn));
            if (d.GetImageIndex != IntPtr.Zero)
                _diskGetImage = (DiskGetImageFn)Marshal.GetDelegateForFunctionPointer(d.GetImageIndex, typeof(DiskGetImageFn));
            if (d.SetImageIndex != IntPtr.Zero)
                _diskSetImage = (DiskSetImageFn)Marshal.GetDelegateForFunctionPointer(d.SetImageIndex, typeof(DiskSetImageFn));
            if (d.GetNumImages != IntPtr.Zero)
                _diskGetNumImages = (DiskGetNumImagesFn)Marshal.GetDelegateForFunctionPointer(d.GetNumImages, typeof(DiskGetNumImagesFn));
        }

        public int DiskCount
        {
            get { return _diskGetNumImages == null ? 0 : (int)_diskGetNumImages(); }
        }

        public int DiskIndex
        {
            get { return _diskGetImage == null ? -1 : (int)_diskGetImage(); }
        }

        public bool SetDiskIndex(int index)
        {
            if (_diskSetImage == null || index < 0 || DiskCount <= 0 || index >= DiskCount) return false;
            if (_diskSetEject != null) _diskSetEject(true);
            bool ok = _diskSetImage((uint)index);
            if (_diskSetEject != null) _diskSetEject(false);
            return ok;
        }

        private bool OnRumbleSetState(uint port, uint effect, ushort strength)
        {
            if (RumbleEnabled)
            {
                Action<uint, uint, ushort> handler = Rumble;
                if (handler != null) handler(port, effect, strength);
            }
            return true;
        }

        private short OnInputState(uint port, uint device, uint index, uint id)
        {
            if (port >= MaxPorts) return 0;
            /* 2026-12-15：RETRO_DEVICE_KEYBOARD（N-Gage 数字键等）。键盘端口固定 0。 */
            if (device == DEVICE_KEYBOARD)
            {
                if (port == 0 && id < _keyStates.Length && _keyStates[id]) return 1;
                return 0;
            }
            bool[] pad = PadFor(port);
            if (pad == null) return 0;
            if (device == DEVICE_JOYPAD && id < pad.Length && pad[id])
            {
                if (port == 0) System.Threading.Interlocked.Increment(ref _inputHits[id]);
                return 1;
            }
            if (device == DEVICE_ANALOG)
            {
                /* index 0 = 左摇杆，index 1 = 右摇杆；PS1 双摇杆 / N64 / NGC 都走这里。 */
                short ax, ay, rx, ry;
                GetAnalog(port, out ax, out ay, out rx, out ry);
                /* 诊断：核心到底有没有来问右摇杆（"右摇杆无效"时先看这个计数） */
                if (port == 0)
                {
                    if (index == 0) System.Threading.Interlocked.Increment(ref _analogQueriesLeft);
                    else if (index == 1)
                    {
                        System.Threading.Interlocked.Increment(ref _analogQueriesRight);
                        _lastAnalogRightX = rx;
                        _lastAnalogRightY = ry;
                    }
                }
                if (ax == 0 && ay == 0)
                {
                    if (pad[6]) ax = -32767;   // LEFT
                    if (pad[7]) ax = 32767;    // RIGHT
                    if (pad[4]) ay = -32767;   // UP（libretro 约定：Y 轴向上为负）
                    if (pad[5]) ay = 32767;    // DOWN
                }
                if (index == 0)
                {
                    if (id == 0) return ax;
                    if (id == 1) return ay;
                }
                if (index == 1)
                {
                    if (id == 0) return rx;
                    if (id == 1) return ry;
                }
                return 0;
            }
            /* 触摸（NDS/DS 核心）与 Wii 红外指针（Dolphin 的 ir_mode=2 走 pointer）：
               libretro 指针坐标是 -32767..32767，id 0/1 = X/Y，2 = 按下。 */
            if (device == DEVICE_POINTER && port == 0)
            {
                System.Threading.Interlocked.Increment(ref _pointerQueries);
                if (Environment.GetEnvironmentVariable("RETROTOOL_POINTER_LOG") == "1" && _pointerQueries <= 4000 && (id != 2 || _pointerDown))
                {
                    try
                    {
                        File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "pointer.log"),
                            DateTime.Now.ToString("HH:mm:ss.fff") + " port=" + port + " device=" + device +
                            " index=" + index + " id=" + id + "\r\n");
                    }
                    catch { }
                }
                /* 只支持单指：index 0 之外一律“没有按下”。核心按 libretro 约定从
                   index 0 递增读到第一个未按下的触点为止，如果每个 index 都回按下，
                   它会把同一个指针当成 8 个手指（Vita 前触会收到 8 点同位置的多点触摸）。 */
                if (index > 0) return 0;
                if (id == 0) return _pointerX;
                if (id == 1) return _pointerY;
                if (id == 2) return _pointerDown ? (short)1 : (short)0;
            }
            return 0;
        }
        private int _inputLogCount;
        /* 前端喂给核心 RETRO_DEVICE_KEYBOARD 的按下位图（retro_key 0..511）。 */
        private readonly bool[] _keyStates = new bool[512];

        /// <summary>设置/清除一个 retro_key 的按下状态（由 MainForm 的按键映射调用）。</summary>
        public void SetKeyState(int retroKey, bool down)
        {
            if (retroKey < 0 || retroKey >= _keyStates.Length) return;
            _keyStates[retroKey] = down;
        }

        public void ClearKeyStates()
        {
            Array.Clear(_keyStates, 0, _keyStates.Length);
        }

        private short _pointerX;
        private short _pointerY;
        private bool _pointerDown;
        private int _pointerQueries;

        /* ---------------- 模拟摇杆（3DS 摇杆 / C 摇杆） ---------------- */

        private short _analogX;
        private short _analogY;
        /* 诊断计数：核心每秒会问几十次，问不到 index 1 说明是核心侧；问了但值一直是 0 说明是前端侧 */
        private long _analogQueriesLeft;
        private long _analogQueriesRight;
        private volatile int _lastAnalogRightX;
        private volatile int _lastAnalogRightY;

        internal string AnalogTrace()
        {
            return "aqL=" + System.Threading.Interlocked.Read(ref _analogQueriesLeft)
                + " aqR=" + System.Threading.Interlocked.Read(ref _analogQueriesRight)
                + " rx=" + _lastAnalogRightX + " ry=" + _lastAnalogRightY;
        }
        private short _analogRX;
        private short _analogRY;
        private short _analogX2;
        private short _analogY2;
        private short _analogRX2;
        private short _analogRY2;
        private short _analogX3, _analogY3, _analogRX3, _analogRY3;
        private short _analogX4, _analogY4, _analogRX4, _analogRY4;

        public void SetAnalog(int x, int y, int rx, int ry)
        {
            SetAnalog(0, x, y, rx, ry);
        }

        public void SetAnalog(int port, int x, int y, int rx, int ry)
        {
            short sx = ClampShort(x), sy = ClampShort(y), srx = ClampShort(rx), sry = ClampShort(ry);
            switch (port)
            {
                case 0: _analogX = sx; _analogY = sy; _analogRX = srx; _analogRY = sry; break;
                case 1: _analogX2 = sx; _analogY2 = sy; _analogRX2 = srx; _analogRY2 = sry; break;
                case 2: _analogX3 = sx; _analogY3 = sy; _analogRX3 = srx; _analogRY3 = sry; break;
                case 3: _analogX4 = sx; _analogY4 = sy; _analogRX4 = srx; _analogRY4 = sry; break;
            }
        }

        private void GetAnalog(uint port, out short x, out short y, out short rx, out short ry)
        {
            switch (port)
            {
                case 1: x = _analogX2; y = _analogY2; rx = _analogRX2; ry = _analogRY2; break;
                case 2: x = _analogX3; y = _analogY3; rx = _analogRX3; ry = _analogRY3; break;
                case 3: x = _analogX4; y = _analogY4; rx = _analogRX4; ry = _analogRY4; break;
                default: x = _analogX; y = _analogY; rx = _analogRX; ry = _analogRY; break;
            }
        }

        private static short ClampShort(int v)
        {
            if (v < -32767) v = -32767;
            if (v > 32767) v = 32767;
            return (short)v;
        }

        /* ---------------- 6 轴（加速度计 + 陀螺仪） ---------------- */

        private const int SensorPorts = 4;
        private readonly bool[] _sensorAccelEnabled = new bool[SensorPorts];
        private readonly bool[] _sensorGyroEnabled = new bool[SensorPorts];
        private readonly float[,] _accel = new float[SensorPorts, 3];
        private readonly float[,] _gyro = new float[SensorPorts, 3];
        private long _sensorGetCalls;

        internal delegate bool SensorSetStateCb(uint port, int action, uint rate);
        internal delegate float SensorGetInputCb(uint port, uint id);

        [StructLayout(LayoutKind.Sequential)]
        internal struct RetroSensorInterface
        {
            public IntPtr set_state;
            public IntPtr get_input;
        }

        private SensorSetStateCb _sensorSetStateCb;
        private SensorGetInputCb _sensorGetInputCb;

        internal long SensorGetCalls { get { return System.Threading.Interlocked.Read(ref _sensorGetCalls); } }
        internal bool SensorAccelEnabled { get { return _sensorAccelEnabled[0]; } }
        internal bool SensorGyroEnabled { get { return _sensorGyroEnabled[0]; } }

        /// <summary>设置 6 轴数值：加速度单位 G（静止 Y=-1），陀螺仪单位 rad/s。</summary>
        public void SetMotion(float ax, float ay, float az, float gx, float gy, float gz)
        {
            SetMotion(0, ax, ay, az, gx, gy, gz);
        }

        /// <summary>按 libretro 端口设置 6 轴（P1=0）。</summary>
        public void SetMotion(int port, float ax, float ay, float az, float gx, float gy, float gz)
        {
            int p = (port >= 0 && port < SensorPorts) ? port : 0;
            _accel[p, 0] = ax; _accel[p, 1] = ay; _accel[p, 2] = az;
            _gyro[p, 0] = gx; _gyro[p, 1] = gy; _gyro[p, 2] = gz;
        }

        private bool SensorSetState(uint port, int action, uint rate)
        {
            int p = port < SensorPorts ? (int)port : 0;
            try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "sensor-trace.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " SET port=" + port + " action=" + action + " rate=" + rate + "\r\n"); } catch { }
            switch (action)
            {
                case 0: _sensorAccelEnabled[p] = true; return true;    // ACCELEROMETER_ENABLE
                case 1: _sensorAccelEnabled[p] = false; return true;   // DISABLE
                case 2: _sensorGyroEnabled[p] = true; return true;     // GYROSCOPE_ENABLE
                case 3: _sensorGyroEnabled[p] = false; return true;    // DISABLE
            }
            return false;
        }

        private float SensorGetInput(uint port, uint id)
        {
            System.Threading.Interlocked.Increment(ref _sensorGetCalls);
            int p = port < SensorPorts ? (int)port : 0;
            if (_sensorGetCalls <= 6)
            {
                try
                {
                    File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "sensor-trace.log"),
                        DateTime.Now.ToString("HH:mm:ss.fff") + " GET port=" + port + " id=" + id + "\r\n");
                }
                catch { }
            }
            switch (id)
            {
                case 0: return _accel[p, 0];
                case 1: return _accel[p, 1];
                case 2: return _accel[p, 2];
                case 3: return _gyro[p, 0];
                case 4: return _gyro[p, 1];
                case 5: return _gyro[p, 2];
            }
            return 0f;
        }

        /* ---------------- 摄像头（图片输入；支持 3DS 3D 照片 MPO 拆左右） ---------------- */

        private IntPtr _cameraStruct;
        private System.Threading.Thread _cameraThread;
        private volatile bool _cameraRunning;
        private string _cameraImagePath = "";
        private Bitmap _cameraImage;
        private bool _cameraStartedByUs;
        private uint _cameraWidth;
        private uint _cameraHeight;

        internal delegate bool CameraStartCb();
        internal delegate void CameraStopCb();
        internal delegate void CameraFrameRawCb(IntPtr buffer, uint width, uint height, UIntPtr pitch);
        internal delegate void CameraLifetimeCb();

        /// <summary>设置摄像头图片（空字符串 = 关闭）。MPO（3DS 3D 照片）自动取左图。</summary>
        public string CameraImagePath
        {
            get { return _cameraImagePath; }
            set
            {
                _cameraImagePath = value ?? "";
                try
                {
                    if (_cameraImage != null) { _cameraImage.Dispose(); _cameraImage = null; }
                    if (_cameraImagePath.Length > 0 && File.Exists(_cameraImagePath))
                    {
                        _cameraImage = LoadCameraImage(_cameraImagePath);
                    }
                }
                catch
                {
                    _cameraImage = null;
                }
            }
        }

        /// <summary>把 3DS 的 3D 照片（MPO = 多张 JPEG 拼接）拆成多张图片。</summary>
        internal static List<Bitmap> SplitMpo(string path)
        {
            List<Bitmap> list = new List<Bitmap>();
            byte[] all = File.ReadAllBytes(path);
            List<int> starts = new List<int>();
            for (int i = 0; i + 1 < all.Length; i++)
            {
                if (all[i] == 0xFF && all[i + 1] == 0xD8) starts.Add(i);   // SOI
            }
            if (starts.Count == 0)
            {
                using (MemoryStream ms = new MemoryStream(all))
                {
                    list.Add(new Bitmap(ms));
                }
                return list;
            }
            for (int k = 0; k < starts.Count; k++)
            {
                int begin = starts[k];
                int end = (k + 1 < starts.Count) ? starts[k + 1] : all.Length;
                if (end - begin < 2) continue;
                byte[] part = new byte[end - begin];
                Array.Copy(all, begin, part, 0, part.Length);
                try
                {
                    using (MemoryStream ms = new MemoryStream(part))
                    {
                        list.Add(new Bitmap(ms));
                    }
                }
                catch
                {
                }
            }
            return list;
        }

        private static Bitmap LoadCameraImage(string path)
        {
            if (path.EndsWith(".mpo", StringComparison.OrdinalIgnoreCase))
            {
                List<Bitmap> frames = SplitMpo(path);
                if (frames.Count == 0) return null;
                Bitmap first = frames[0];
                for (int i = 1; i < frames.Count; i++) frames[i].Dispose();
                return first;
            }
            byte[] bytes = File.ReadAllBytes(path);
            using (MemoryStream ms = new MemoryStream(bytes))
            {
                return new Bitmap(ms);
            }
        }

        private void StartCameraPump(IntPtr camStruct)
        {
            StopCameraPump();
            _cameraStruct = camStruct;
            if (camStruct == IntPtr.Zero) return;

            try
            {
                _cameraWidth = (uint)Marshal.ReadInt32(camStruct, 8);
                _cameraHeight = (uint)Marshal.ReadInt32(camStruct, 12);
            }
            catch { }
            if (_cameraWidth == 0 || _cameraWidth > 2048) _cameraWidth = 640;
            if (_cameraHeight == 0 || _cameraHeight > 2048) _cameraHeight = 480;
            if (_cameraImage == null) return;

            IntPtr startPtr = Marshal.ReadIntPtr(camStruct, 16);
            IntPtr stopPtr = Marshal.ReadIntPtr(camStruct, 24);
            IntPtr framePtr = Marshal.ReadIntPtr(camStruct, 32);
            if (framePtr == IntPtr.Zero) return;

            CameraStartCb start = startPtr != IntPtr.Zero
                ? (CameraStartCb)Marshal.GetDelegateForFunctionPointer(startPtr, typeof(CameraStartCb)) : null;
            CameraStopCb stop = stopPtr != IntPtr.Zero
                ? (CameraStopCb)Marshal.GetDelegateForFunctionPointer(stopPtr, typeof(CameraStopCb)) : null;
            CameraFrameRawCb frame = (CameraFrameRawCb)Marshal.GetDelegateForFunctionPointer(framePtr, typeof(CameraFrameRawCb));

            _cameraStartedByUs = false;
            if (start != null)
            {
                try { _cameraStartedByUs = start(); } catch { }
            }

            int w = (int)_cameraWidth;
            int h = (int)_cameraHeight;
            _cameraRunning = true;
            _cameraThread = new System.Threading.Thread(delegate()
            {
                try
                {
                    while (_cameraRunning && !_disposed)
                    {
                        using (Bitmap frameBmp = new Bitmap(w, h, PixelFormat.Format32bppRgb))
                        {
                            using (Graphics g = Graphics.FromImage(frameBmp))
                            {
                                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
                                g.DrawImage(_cameraImage, new Rectangle(0, 0, w, h));
                            }
                            BitmapData bd = frameBmp.LockBits(new Rectangle(0, 0, w, h),
                                ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
                            try
                            {
                                frame(bd.Scan0, (uint)w, (uint)h, (UIntPtr)(uint)bd.Stride);
                            }
                            finally
                            {
                                frameBmp.UnlockBits(bd);
                            }
                        }
                        System.Threading.Thread.Sleep(66);   // ~15fps
                    }
                }
                catch
                {
                }
                finally
                {
                    if (stop != null && _cameraStartedByUs)
                    {
                        try { stop(); } catch { }
                    }
                }
            });
            _cameraThread.IsBackground = true;
            _cameraThread.Start();
        }

        private void StopCameraPump()
        {
            _cameraRunning = false;
            System.Threading.Thread t = _cameraThread;
            _cameraThread = null;
            if (t != null && t.IsAlive)
            {
                try { t.Join(500); } catch { }
            }
            _cameraStruct = IntPtr.Zero;
        }

        /* ---------------- 麦克风（模拟：静音/底噪/噪声） ---------------- */

        public enum MicSource { None = 0, Static = 1, Noise = 2, DualSense = 3 }

        private MicSource _micSource = MicSource.None;
        private int _micRate = 42000;
        private bool _micOpen;
        private bool _micActive;
        private Random _micRandom = new Random(20261127);

        /// <summary>核心是否向本前端要过麦克风接口（WiiU 麦克风桥的握手证据）。</summary>
        internal bool MicInterfaceProvided;

        public MicSource MicrophoneSource
        {
            get { return _micSource; }
            set { _micSource = value; }
        }

        internal delegate IntPtr MicOpenCb(IntPtr p);
        internal delegate void MicCloseCb(IntPtr mic);
        internal delegate bool MicGetParamsCb(IntPtr mic, IntPtr p);
        internal delegate bool MicSetStateCb(IntPtr mic, bool state);
        internal delegate bool MicGetStateCb(IntPtr mic, out bool state);
        internal delegate IntPtr MicReadCb(IntPtr mic, IntPtr samples, UIntPtr count);

        [StructLayout(LayoutKind.Sequential)]
        internal struct RetroMicrophoneParams
        {
            public uint rate;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct RetroMicrophoneInterface
        {
            public uint version;
            public IntPtr open_mic;
            public IntPtr close_mic;
            public IntPtr get_params;
            public IntPtr set_state;
            public IntPtr get_state;
            public IntPtr read_mic;
            public IntPtr context;
        }

        private MicOpenCb _micOpenCb;
        private MicCloseCb _micCloseCb;
        private MicGetParamsCb _micGetParamsCb;
        private MicSetStateCb _micSetStateCb;
        private MicGetStateCb _micGetStateCb;
        private MicReadCb _micReadCb;

        /// <summary>测试用：直接读一段麦克风样本（16-bit 单声道）。</summary>
        internal short[] ReadMicSamplesForTest(int frames)
        {
            short[] buf = new short[frames];
            GenerateMic(buf, frames);
            _micReadCalls++;
            if (_micSource == MicSource.DualSense && (DateTime.UtcNow - _micLogAt).TotalSeconds >= 5)
            {
                _micLogAt = DateTime.UtcNow;
                MicLog("read");
            }
            return buf;
        }

        /* 手柄麦克风（DualSense 蓝牙）：48k 单声道 → 核心要求的采样率（16k/48k），线性插值。
           数据由 DualSenseMic 的后台线程解码 Opus 后放进环形缓冲。 */
        private short[] _dsMicBuf = new short[8192];
        private short[] _dsMicTmp = new short[4096];
        private int _dsMicLen;
        private double _dsMicPos;

        private void PullDualSenseMic(short[] dst, int frames)
        {
            double step = 48000.0 / Math.Max(8000, _micRate);
            int need = (int)Math.Ceiling(_dsMicPos + frames * step) + 2;
            if (need > _dsMicBuf.Length)
            {
                short[] bigger = new short[Math.Max(need, _dsMicBuf.Length * 2)];
                Array.Copy(_dsMicBuf, bigger, _dsMicLen);
                _dsMicBuf = bigger;
            }
            if (_dsMicLen < need)
            {
                int want = Math.Min(need - _dsMicLen, _dsMicTmp.Length);
                int got = DualSenseMic.Instance.Read(_dsMicTmp, want);
                if (got > 0)
                {
                    Array.Copy(_dsMicTmp, 0, _dsMicBuf, _dsMicLen, got);
                    _dsMicLen += got;
                }
            }
            for (int i = 0; i < frames; i++)
            {
                double pos = _dsMicPos + i * step;
                int i0 = (int)pos;
                double frac = pos - i0;
                int a = i0 < _dsMicLen ? _dsMicBuf[i0] : 0;
                int b = (i0 + 1) < _dsMicLen ? _dsMicBuf[i0 + 1] : a;
                dst[i] = (short)(a + (b - a) * frac);
            }
            _dsMicPos += frames * step;
            int consumed = (int)_dsMicPos;
            if (consumed > 0)
            {
                if (consumed >= _dsMicLen) { _dsMicLen = 0; }
                else
                {
                    Array.Copy(_dsMicBuf, consumed, _dsMicBuf, 0, _dsMicLen - consumed);
                    _dsMicLen -= consumed;
                }
                _dsMicPos -= consumed;
            }
        }
        private void GenerateMic(short[] dst, int frames)
        {
            switch (_micSource)
            {
                case MicSource.None:
                    for (int i = 0; i < frames; i++) dst[i] = 0;
                    break;
                case MicSource.DualSense:
                    PullDualSenseMic(dst, frames);
                    break;                case MicSource.Static:
                    for (int i = 0; i < frames; i++) dst[i] = (short)(_micRandom.Next(-120, 120));
                    break;
                default:
                    /* 模拟“吹气/说话”：低频包络 + 噪声 */
                    for (int i = 0; i < frames; i++)
                    {
                        double env = 0.5 + 0.5 * Math.Sin(i * 0.03);
                        dst[i] = (short)(_micRandom.Next(-3000, 3000) * env);
                    }
                    break;
            }
        }

        private IntPtr MicOpen(IntPtr p)
        {
            _micOpen = true;
            /* 手柄麦克风：核心一开麦就启动 HID 音频流（Opus 解码在后台线程） */
            if (_micSource == MicSource.DualSense)
            {
                if (!DualSenseMic.Instance.Enable()) MicLog("open_failed: " + DualSenseMic.Instance.Status);
                else MicLog("opened");
            }
            if (p != IntPtr.Zero)
            {
                RetroMicrophoneParams prm = (RetroMicrophoneParams)Marshal.PtrToStructure(p, typeof(RetroMicrophoneParams));
                if (prm.rate >= 8000 && prm.rate <= 192000) _micRate = (int)prm.rate;
            }
            return new IntPtr(1);
        }

        private void MicClose(IntPtr mic)
        {
            _micOpen = false;
            _micActive = false;
            if (_micSource == MicSource.DualSense)
            {
                DualSenseMic.Instance.Disable();
                MicLog("closed packets=" + DualSenseMic.Instance.AudioPackets);
            }
        }

        private bool MicGetParams(IntPtr mic, IntPtr p)
        {
            if (p == IntPtr.Zero) return false;
            RetroMicrophoneParams prm = new RetroMicrophoneParams();
            prm.rate = (uint)_micRate;
            Marshal.StructureToPtr(prm, p, false);
            return true;
        }

        private DateTime _micLogAt;
        private long _micReadCalls;

        /* 麦克风诊断日志：核心每次来读都计数，5 秒落一行，便于验证"游戏真的在用麦" */
        private void MicLog(string msg)
        {
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "pad-mic.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " " + msg
                    + " readCalls=" + _micReadCalls
                    + (DualSenseMic.Instance.Opened ? " packets=" + DualSenseMic.Instance.AudioPackets + " peak=" + DualSenseMic.Instance.LastPeak : "")
                    + Environment.NewLine);
            }
            catch { }
        }

        private bool MicSetState(IntPtr mic, bool state)
        {
            _micActive = state;
            return _micOpen;
        }

        private bool MicGetState(IntPtr mic, out bool state)
        {
            state = _micActive;
            return _micOpen;
        }

        private IntPtr MicRead(IntPtr mic, IntPtr samples, UIntPtr count)
        {
            int frames = (int)count.ToUInt64();
            if (!_micOpen || !_micActive || frames <= 0) return IntPtr.Zero;
            short[] buf = new short[frames];
            GenerateMic(buf, frames);
            _micReadCalls++;
            if (_micSource == MicSource.DualSense && (DateTime.UtcNow - _micLogAt).TotalSeconds >= 5)
            {
                _micLogAt = DateTime.UtcNow;
                MicLog("read");
            }
            Marshal.Copy(buf, 0, samples, frames);
            return new IntPtr(frames);
        }

        /// <summary>设置指针（触摸）状态；x/y 范围 -32767..32767，超出会被夹住。</summary>
        /// <summary>核心查询 RETRO_DEVICE_POINTER 的累计次数（诊断 Wii 红外/NDS 触摸是否被核心读取）。</summary>
        public int PointerQueries
        {
            get { return System.Threading.Volatile.Read(ref _pointerQueries); }
        }

        public void SetPointer(int x, int y, bool down)
        {
            if (x < -32767) x = -32767;
            if (x > 32767) x = 32767;
            if (y < -32767) y = -32767;
            if (y > 32767) y = 32767;
            _pointerX = (short)x;
            _pointerY = (short)y;
            _pointerDown = down;
        }

        public void ClearPointer()
        {
            _pointerDown = false;
        }

        private volatile bool _disposed;

        private static void TeardownTrace(string step)
        {
            if (Environment.GetEnvironmentVariable("RETROTOOL_TEARDOWN_TRACE") != "1") return;
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "teardown.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " " + step + "\r\n", Encoding.UTF8);
            }
            catch { }
        }

        public void Dispose()
        {
            TeardownTrace("dispose begin " + CoreName + " " + CoreVersion);
            _disposed = true;
            if (object.ReferenceEquals(ActiveInstance, this)) ActiveInstance = null;
            if (_handle == IntPtr.Zero) return;

            try
            {
                if (_glHost != null)
                {
                    TeardownTrace("glHost dispose begin");
                    _glHost.Dispose();
                    TeardownTrace("glHost dispose end");
                    _glHost = null;
                }
            }
            catch
            {
            }

            try
            {
                if (_audioDump != null)
                {
                    _audioDump.Flush();
                    _audioDump.Dispose();
                    _audioDump = null;
                }
            }
            catch
            {
            }

            try
            {
                StopCameraPump();
                if (_cameraImage != null) { _cameraImage.Dispose(); _cameraImage = null; }
            }
            catch
            {
            }

            try
            {
                StopNetpacket();
                TeardownTrace("unload begin");
                UnloadGame();
                TeardownTrace("unload end; deinit begin");
                _deinit();
                TeardownTrace("deinit end");
            }
            catch
            {
            }

            for (int i = 0; i < _envStrings.Count; i++)
            {
                Marshal.FreeHGlobal(_envStrings[i]);
            }
            _envStrings.Clear();

            if (_frame != null)
            {
                _frame.Dispose();
                _frame = null;
            }

            if (_audio != null)
            {
                _audio.Dispose();
                _audio = null;
            }

            FreeLibrary(_handle);
            _handle = IntPtr.Zero;
        }
    }
}
