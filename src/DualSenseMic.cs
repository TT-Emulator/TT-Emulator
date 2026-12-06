using System;
using System.Runtime.InteropServices;
using System.Threading;
using Concentus;
using Concentus.Enums;

namespace RetroTool
{
    /// <summary>
    /// DualSense 麦克风（蓝牙）：读 HID 输入报告里的 Opus 音频帧并解码成 PCM。
    ///
    /// 协议（dualsense-bridge MIC-RESEARCH，交叉验证自 DS5Dongle / Linux hid-playstation）：
    ///   - **开启**：输出报告 `0x32`（142 字节）
    ///       [0]=0x32, [1]=seq&lt;&lt;4, [2]=0x91, [3]=0x07, [4]=0xFF(开)/0xFE(关),
    ///       [5..9]=audio_buffer_length(64), [10]=counter, [138..141]=CRC32(小端)
    ///     CRC 种子 0xA2，覆盖 report[0..137]。
    ///   - **接收**：输入报告 `0x31` 的"音频变体"（`buf[1] & 0x02` 置位），
    ///       `buf[3]` 起 71 字节一帧 Opus（48kHz **单声道** 480 样本 = 10ms）。
    ///   - **注意**：蓝牙下 HID 写是同步阻塞的，必须在独立线程里写、并限速（500ms 保活），
    ///     否则可能把 HID 会话写死（dualsense-bridge 在 macOS 上踩过）。
    /// </summary>
    internal sealed class DualSenseMic
    {
        private const int EnableReportLen = 142;

        private static readonly Lazy<DualSenseMic> _lazy = new Lazy<DualSenseMic>(() => new DualSenseMic());
        public static DualSenseMic Instance { get { return _lazy.Value; } }

        private readonly object _lock = new object();
        private readonly short[] _ring = new short[48000];   // 1 秒 48k 单声道
        private int _ringFrames;
        private IntPtr _readDev, _writeDev;
        private Thread _reader, _keepalive;
        private volatile bool _running;
        private const int SampleRate = 48000;

        public bool Opened { get { return _readDev != IntPtr.Zero; } }
        public string Status { get; private set; }
        public long FramesDecoded { get; private set; }
        public long AudioPackets { get; private set; }
        /* 收包分类统计：蓝牙 0x31 的 seq_tag 低 4 位 = 1 普通 / 2 麦克风（Linux 内核定义） */
        public long ReportsNormal { get; private set; }
        public long ReportsMic { get; private set; }
        public long ReportsOther { get; private set; }
        public long ReadCalls { get; private set; }
        public int LastPeak { get; private set; }
        public int AvailableFrames { get { lock (_lock) return _ringFrames; } }

        public DualSenseMic() { Status = "未启动"; }

        public bool Enable()
        {
            lock (_lock)
            {
                if (_running) return true;
                string path;
                _readDev = OpenHid(0x80000000, out path);       // 只读句柄：收音频帧
                _writeDev = OpenHid(0x40000000, out path);      // 写句柄：发 0x32 开启
                if (_readDev == IntPtr.Zero || _writeDev == IntPtr.Zero)
                {
                    Status = "找不到 DualSense HID（读=" + (_readDev != IntPtr.Zero) + " 写=" + (_writeDev != IntPtr.Zero) + "）";
                    CloseAll();
                    return false;
                }
                /* 扩展报告前置 */
                byte[] feature = new byte[64];
                feature[0] = 0x05;
                try { HidD_GetFeature(_readDev, feature, 64); } catch { }
                _running = true;
                _reader = new Thread(ReaderLoop) { IsBackground = true, Name = "pad-mic-read" };
                _reader.Start();
                _keepalive = new Thread(KeepAliveLoop) { IsBackground = true, Name = "pad-mic-enable" };
                _keepalive.Start();
                Status = "已开启（等音频帧）";
                return true;
            }
        }

        public void Disable()
        {
            lock (_lock)
            {
                _running = false;
                try { if (_reader != null) _reader.Join(300); } catch { }
                try { if (_keepalive != null) _keepalive.Join(600); } catch { }
                _reader = null;
                _keepalive = null;
                try { if (_writeDev != IntPtr.Zero) SendEnableReport(true); } catch { }   // 发关机报告
                CloseAll();
                Status = "已关闭";
            }
        }

        /// <summary>取解码后的 48k 单声道 PCM；不够就补 0（不阻塞）。</summary>
        public int Read(short[] dst, int frames)
        {
            int n;
            lock (_lock)
            {
                n = Math.Min(frames, _ringFrames);
                if (n > 0)
                {
                    Array.Copy(_ring, 0, dst, 0, n);
                    Array.Copy(_ring, n, _ring, 0, _ringFrames - n);
                    _ringFrames -= n;
                }
            }
            if (n < frames) Array.Clear(dst, n, frames - n);
            return n;
        }

        private void KeepAliveLoop()
        {
            /* 开麦报告：立即一次，之后每 500ms 保活（限速是安全要求，不是性能要求） */
            while (_running)
            {
                try { SendEnableReport(false); } catch (Exception ex) { Status = "开麦失败: " + ex.Message; }
                /* 保活间隔（ms）：0 = 只在开麦时发一次。反复发 0x32 可能不断重置麦克风缓冲，
                   用 RETROTOOL_MIC_KEEPALIVE_MS 做 A/B。 */
                int ka = 100;
                string envKa = Environment.GetEnvironmentVariable("RETROTOOL_MIC_KEEPALIVE_MS");
                int parsedKa;
                if (!string.IsNullOrEmpty(envKa) && int.TryParse(envKa, out parsedKa)) ka = parsedKa;
                if (ka <= 0) { while (_running) Thread.Sleep(50); break; }
                for (int i = 0; i < ka && _running; i += 10) Thread.Sleep(10);
            }
        }

        private void SendEnableReport(bool off)
        {
            byte[] r = new byte[EnableReportLen];
            r[0] = 0x32;
            r[1] = (byte)((_seq & 0x0F) << 4);
            _seq = (byte)((_seq + 1) & 0x0F);
            r[2] = 0x91;
            r[3] = 0x07;
            r[4] = off ? (byte)0xFE : (byte)0xFF;
            /* audio_buffer_length = 64（有效范围约 16..128），小端放在 [5..9] */
            r[5] = 64; r[6] = 0; r[7] = 0; r[8] = 0; r[9] = 0;
            r[10] = _counter;
            _counter = (byte)(_counter + 1);
            uint crc = BtCrc(r, EnableReportLen - 4);
            r[EnableReportLen - 4] = (byte)(crc & 0xFF);
            r[EnableReportLen - 3] = (byte)((crc >> 8) & 0xFF);
            r[EnableReportLen - 2] = (byte)((crc >> 16) & 0xFF);
            r[EnableReportLen - 1] = (byte)((crc >> 24) & 0xFF);
            uint written;
            if (!WriteFile(_writeDev, r, EnableReportLen, out written, IntPtr.Zero))
                throw new Exception("WriteFile err=" + Marshal.GetLastWin32Error());
        }

        private byte _seq, _counter;

        private void ReaderLoop()
        {
            IOpusDecoder dec;
            try
            {
                dec = OpusCodecFactory.CreateDecoder(SampleRate, 1);
            }
            catch (Exception ex)
            {
                Status = "Opus 解码器创建失败: " + ex.Message;
                return;
            }
            byte[] buf = new byte[256];
            short[] pcm = new short[480];
            while (_running)
            {
                uint read;
                if (!ReadFile(_readDev, buf, 256, out read, IntPtr.Zero) || read == 0)
                {
                    Thread.Sleep(5);
                    continue;
                }
                ReadCalls++;
                if (read < 8 || buf[0] != 0x31) { ReportsOther++; continue; }
                int seqTag = buf[1] & 0x0F;
                if (seqTag == 2) ReportsMic++;
                else if (seqTag == 1) ReportsNormal++;
                else ReportsOther++;
                if (seqTag != 2) continue;              // 只处理麦克风报告
                AudioPackets++;
                int frameLen = 71;
                if (read < 3 + frameLen) continue;
                int peak;
                try
                {
                    int n = dec.Decode(new ReadOnlySpan<byte>(buf, 3, frameLen), new Span<short>(pcm), 480, false);
                    if (n <= 0) continue;
                    lock (_lock)
                    {
                        int take = Math.Min(n, _ring.Length - _ringFrames);
                        Array.Copy(pcm, 0, _ring, _ringFrames, take);
                        _ringFrames += take;
                        if (_ringFrames > _ring.Length - 480)
                        {
                            /* 积压：丢最旧的半秒，保持实时 */
                            int drop = _ringFrames / 2;
                            Array.Copy(_ring, drop, _ring, 0, _ringFrames - drop);
                            _ringFrames -= drop;
                        }
                    }
                    FramesDecoded += n;
                    peak = 0;
                    for (int i = 0; i < n; i++) { int a = Math.Abs((int)pcm[i]); if (a > peak) peak = a; }
                    LastPeak = peak;
                    if (AudioPackets == 1) Status = "正在收音频帧";
                }
                catch (Exception ex)
                {
                    Status = "解码失败: " + ex.Message;
                }
            }
        }

        private void CloseAll()
        {
            try { if (_readDev != IntPtr.Zero) CloseHandle(_readDev); } catch { }
            try { if (_writeDev != IntPtr.Zero) CloseHandle(_writeDev); } catch { }
            _readDev = IntPtr.Zero;
            _writeDev = IntPtr.Zero;
            lock (_lock) _ringFrames = 0;
        }

        private static readonly uint[] CrcTable = BuildCrcTable();

        private static uint[] BuildCrcTable()
        {
            uint[] t = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++) c = ((c & 1) != 0) ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
                t[i] = c;
            }
            return t;
        }

        private static uint BtCrc(byte[] report, int len)
        {
            uint crc = 0xFFFFFFFFu;
            crc = (crc >> 8) ^ CrcTable[(crc ^ 0xA2u) & 0xFF];
            for (int i = 0; i < len; i++) crc = (crc >> 8) ^ CrcTable[(crc ^ report[i]) & 0xFF];
            return crc ^ 0xFFFFFFFFu;
        }

        private static IntPtr OpenHid(uint access, out string path)
        {
            path = null;
            Guid guid;
            HidD_GetHidGuid(out guid);
            IntPtr set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, 0x02 | 0x10);
            if (set == new IntPtr(-1)) return IntPtr.Zero;
            try
            {
                SpDeviceInterfaceData did = new SpDeviceInterfaceData();
                did.cbSize = Marshal.SizeOf(did);
                for (uint i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref did); i++)
                {
                    uint required = 0;
                    SetupDiGetDeviceInterfaceDetail(set, ref did, IntPtr.Zero, 0, out required, IntPtr.Zero);
                    if (required == 0) continue;
                    IntPtr buf = Marshal.AllocHGlobal((int)required);
                    try
                    {
                        Marshal.WriteInt32(buf, 8);
                        if (!SetupDiGetDeviceInterfaceDetail(set, ref did, buf, required, out required, IntPtr.Zero)) continue;
                        string p = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                        if (string.IsNullOrEmpty(p)) continue;
                        IntPtr h = CreateFile(p, access, 1 | 2, IntPtr.Zero, 3, 0, IntPtr.Zero);
                        if (h == new IntPtr(-1)) continue;
                        HiddAttributes attr = new HiddAttributes();
                        attr.Size = Marshal.SizeOf(attr);
                        if (!HidD_GetAttributes(h, ref attr)) { CloseHandle(h); continue; }
                        if (attr.VendorID == 0x054C && (attr.ProductID == 0x0CE6 || attr.ProductID == 0x0DF2))
                        {
                            path = p;
                            return h;
                        }
                        CloseHandle(h);
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return IntPtr.Zero;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SpDeviceInterfaceData
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HiddAttributes
        {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] private static extern bool HidD_GetAttributes(IntPtr h, ref HiddAttributes a);
        [DllImport("hid.dll")] private static extern bool HidD_GetFeature(IntPtr h, byte[] buf, uint len);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid g, string enumerator, IntPtr hwnd, uint flags);
        [DllImport("setupapi.dll")]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid g, uint index, ref SpDeviceInterfaceData data);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SpDeviceInterfaceData data, IntPtr detail, uint size, out uint required, IntPtr devInfo);
        [DllImport("setupapi.dll")] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr templ);
        [DllImport("kernel32.dll")]
        private static extern bool ReadFile(IntPtr h, byte[] buf, uint count, out uint read, IntPtr ov);
        [DllImport("kernel32.dll")]
        private static extern bool WriteFile(IntPtr h, byte[] buf, uint count, out uint written, IntPtr ov);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    }
}
