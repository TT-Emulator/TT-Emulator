using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Concentus;
using Concentus.Enums;

namespace RetroTool
{
    /// <summary>
    /// 把游戏音频送到 DualSense 的手柄扬声器。
    ///
    /// 有线与蓝牙走两条完全不同的路：
    ///   - **有线**：手柄是一个标准 USB 声卡（4 声道），走 Windows 音频端点即可（前端已有"切内置扬声器"的 HID 报告）；
    ///   - **蓝牙**：Windows **没有**手柄声卡，音频必须塞进 HID 输出报告 `0x36` 里：
    ///     398 字节 = 子包 0x11 头(7B) + 0x10 状态(63B) + 0x12 触觉线圈(64B) + 0x13 Opus(200B) + CRC-32，
    ///     每个报告承载一帧 10ms 的 Opus，约 10.67ms 发一个。
    ///
    /// 两个必须踩对的点（都是实测踩出来的）：
    ///   1. Opus 必须 **CELT-only**（`OPUS_APPLICATION_RESTRICTED_LOWDELAY`）。用手柄里的解码器
    ///      只认 CELT；用 AUDIO/VOIP 会编成 SILK/hybrid，手柄解不出来，只听得到功放上电的"咔哒"声。
    ///   2. 状态块里必须显式把音频通路切到**内置扬声器**并给音量：
    ///      valid_flag0 |= 0x20|0x80（扬声器音量使能 + 音频控制使能）、[5]=音量、[7]=0x30(右声道→内置喇叭)。
    ///      手柄默认通路是耳机、音量可能为 0，不设就永远没声。
    ///
    /// 协议来源：punktfunk pad_bt.rs（报文布局/CRC）、dualsense-bridge（feature 0x05 唤醒）、
    /// DS5Dongle（CELT 模式）、Linux hid-playstation。
    /// </summary>
    internal sealed class DualSenseAudio
    {
        private const int ReportLen = 398;
        private const int OpusBytes = 200;
        private const int BlockFrames = 512;       // 每个报告对应 512 个 48k 帧
        private const int SpeakerFrames = 480;     // 手柄每个报告播放 480 帧 Opus
        private const int RingFrames = BlockFrames * 4;

        private static readonly Lazy<DualSenseAudio> _lazy = new Lazy<DualSenseAudio>(() => new DualSenseAudio());
        public static DualSenseAudio Instance { get { return _lazy.Value; } }

        private readonly object _lock = new object();
        private readonly short[] _ring = new short[RingFrames * 2];
        private int _ringFrames;
        private IntPtr _dev;
        private Thread _writer;
        private volatile bool _running;
        private string _log;
        private long _reports, _writeFail, _underruns, _dropped;
        private double _maxEncMs, _maxWriteMs;
        private long _lastLogAt;

        public bool Enabled { get; private set; }
        public string Status { get { return _log ?? ""; } }
        public bool IsBluetooth { get; private set; }
        public bool Opened { get { return _dev != IntPtr.Zero; } }

        /* 蓝牙 HID 上"扬声器 0x36 媒体流"和"麦克风 0x32 会话"互斥（实测：开麦后 0x36 会把麦克风顶掉）。
           麦克风一开就暂停扬声器发送，关麦再恢复，避免两个流互相打架。 */
        private volatile bool _suspended;
        public bool Suspended { get { return _suspended; } }
        public void Suspend(bool on)
        {
            _suspended = on;
            if (on) lock (_lock) _ringFrames = 0;   // 丢掉积压，避免恢复时补放旧音频
        }

        /// <summary>打开手柄音频输出。返回 false 时 Status 里是原因。</summary>
        public bool Enable()
        {
            lock (_lock)
            {
                if (Enabled) return Opened;
                Enabled = true;
                _log = "";
                string path;
                bool bt;
                _dev = OpenPad(out path, out bt);
                IsBluetooth = bt;
                if (_dev == IntPtr.Zero)
                {
                    Enabled = false;
                    _log = "没找到可写的 DualSense HID 接口";
                    return false;
                }
                if (!bt)
                {
                    /* 有线：Windows 上它本来就是标准声卡，前端只要把端点切到内置扬声器（PrepareControllerAudio 已做）。
                       这里不重复推 HID 音频，避免和系统的 USB 音频通路打架。 */
                    Enabled = false;
                    _dev = IntPtr.Zero;
                    _log = "有线连接：走系统 USB 声卡，不用 HID 音频";
                    return false;
                }
                /* 扩展报告模式（0x36 媒体报告的前置条件） */
                byte[] feature = new byte[64];
                feature[0] = 0x05;
                try { HidD_GetFeature(_dev, feature, 64); } catch { }

                _running = true;
                _writer = new Thread(WriterLoop) { IsBackground = true, Name = "pad-speaker" };
                _writer.Start();
                _log = "蓝牙：已打开手柄扬声器（Opus/CELT 48k 立体声 10ms）";
                return true;
            }
        }

        public void Disable()
        {
            lock (_lock)
            {
                if (!Enabled) return;
                Enabled = false;
                _running = false;
                try { if (_writer != null) _writer.Join(400); } catch { }
                _writer = null;
                if (_dev != IntPtr.Zero) { try { CloseHandle(_dev); } catch { } _dev = IntPtr.Zero; }
                _log = "已关闭手柄扬声器";
            }
        }

        /// <summary>喂 48k 立体声 16bit 音频（核心渲染线程调用，绝不阻塞）。</summary>
        public void Push(IntPtr pcm, int frames)
        {
            if (!Enabled || pcm == IntPtr.Zero || frames <= 0) return;
            int take = Math.Min(frames, RingFrames);
            lock (_lock)
            {
                if (_ringFrames + take > RingFrames)
                {
                    /* 积压过多：丢掉最旧的（宁可断一下也不要越积越晚） */
                    int drop = _ringFrames + take - RingFrames;
                    if (drop > _ringFrames) drop = _ringFrames;
                    Array.Copy(_ring, drop * 2, _ring, 0, (_ringFrames - drop) * 2);
                    _ringFrames -= drop;
                    _dropped += drop;
                }
                Marshal.Copy(pcm, _ring, _ringFrames * 2, take * 2);
                _ringFrames += take;
            }
        }

        /// <summary>喂 48k 立体声 16bit（托管数组版，给"独立播放"工具用）。</summary>
        public void Push(short[] pcm, int frames)
        {
            if (!Enabled || pcm == null || frames <= 0) return;
            int take = Math.Min(frames, RingFrames);
            lock (_lock)
            {
                if (_ringFrames + take > RingFrames)
                {
                    int drop = _ringFrames + take - RingFrames;
                    if (drop > _ringFrames) drop = _ringFrames;
                    Array.Copy(_ring, drop * 2, _ring, 0, (_ringFrames - drop) * 2);
                    _ringFrames -= drop;
                    _dropped += drop;
                }
                Array.Copy(pcm, 0, _ring, _ringFrames * 2, take * 2);
                _ringFrames += take;
            }
        }
        /* ---- 预处理：高通 + 软限幅 ----
           手柄是单声道小喇叭，200Hz 以下根本发不出来；把低频送进去只会占满功放行程、听起来就是"爆音"。
           这里在编码前做一次二阶高通（180Hz，Q=0.707）+ tanh 软限幅，音量已在状态块里降到 75%。 */
        private readonly double[] _hpX1 = new double[2], _hpX2 = new double[2], _hpY1 = new double[2], _hpY2 = new double[2];
        private double _hpB0, _hpB1, _hpB2, _hpA1, _hpA2;
        private bool _hpReady;

        private void InitHighPass()
        {
            const double fs = 48000.0, fc = 180.0, q = 0.7071;
            double w0 = 2.0 * Math.PI * fc / fs;
            double cos = Math.Cos(w0), sin = Math.Sin(w0);
            double alpha = sin / (2.0 * q);
            double a0 = 1.0 + alpha;
            _hpB0 = (1.0 + cos) / 2.0 / a0;
            _hpB1 = -(1.0 + cos) / a0;
            _hpB2 = _hpB0;
            _hpA1 = -2.0 * cos / a0;
            _hpA2 = (1.0 - alpha) / a0;
            _hpReady = true;
        }

        /// <summary>就地处理一个立体声块（512 帧）：高通去低频 + 软限幅，再转回 16bit。</summary>
        private void PreProcess(short[] block, int frames)
        {
            if (!_hpReady) InitHighPass();
            for (int i = 0; i < frames; i++)
            {
                for (int c = 0; c < 2; c++)
                {
                    double x = block[i * 2 + c] / 32768.0;
                    double y = _hpB0 * x + _hpB1 * _hpX1[c] + _hpB2 * _hpX2[c] - _hpA1 * _hpY1[c] - _hpA2 * _hpY2[c];
                    _hpX2[c] = _hpX1[c]; _hpX1[c] = x;
                    _hpY2[c] = _hpY1[c]; _hpY1[c] = y;
                    /* 软限幅：小信号线性，大信号压向 ±0.95，避免硬削波的"炸" */
                    double shaped = Math.Tanh(y * 1.6) / Math.Tanh(1.6) * 0.95;
                    int v = (int)Math.Round(shaped * 32767.0);
                    if (v > 32767) v = 32767; else if (v < -32768) v = -32768;
                    block[i * 2 + c] = (short)v;
                }
            }
        }
        private void WriterLoop()
        {
            IOpusEncoder enc;
            try
            {
                enc = OpusCodecFactory.CreateEncoder(48000, 2, OpusApplication.OPUS_APPLICATION_RESTRICTED_LOWDELAY);
                enc.Bitrate = 160000;
                enc.UseVBR = false;
                enc.Complexity = 0;
            }
            catch (Exception ex)
            {
                _log = "Opus 编码器创建失败: " + ex.Message;
                return;
            }
            byte[] report = new byte[ReportLen];
            byte[] opus = new byte[OpusBytes];
            byte[] opusBlock = new byte[OpusBytes];
            short[] block = new short[BlockFrames * 2];
            short[] spk = new short[SpeakerFrames * 2];
            byte seq = 0, counter = 0;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            double nextAt = 0;
            while (_running)
            {
                int got;
                lock (_lock)
                {
                    got = Math.Min(_ringFrames, BlockFrames);
                    if (got > 0)
                    {
                        Array.Copy(_ring, 0, block, 0, got * 2);
                        Array.Copy(_ring, got * 2, _ring, 0, (_ringFrames - got) * 2);
                        _ringFrames -= got;
                    }
                }
                if (got == 0)
                {
                    _underruns++;
                }
                else if (got < BlockFrames)
                {
                    Array.Clear(block, got * 2, (BlockFrames - got) * 2);
                }
                if (got == 0)
                {
                    /* 没数据就发静音（保持声道打开，避免手柄认为流断了） */
                    Array.Clear(block, 0, block.Length);
                }

                if (got > 0) PreProcess(block, BlockFrames);

                /* 512 帧 → 480 帧（16:15 线性重采样，手柄每个报告只播 480 帧） */
                for (int j = 0; j < SpeakerFrames; j++)
                {
                    double pos = (double)j * BlockFrames / SpeakerFrames;
                    int i0 = (int)pos;
                    double frac = pos - i0;
                    int i1 = Math.Min(i0 + 1, BlockFrames - 1);
                    spk[j * 2] = (short)(block[i0 * 2] * (1 - frac) + block[i1 * 2] * frac);
                    spk[j * 2 + 1] = (short)(block[i0 * 2 + 1] * (1 - frac) + block[i1 * 2 + 1] * frac);
                }

                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                int len;
                try
                {
                    len = enc.Encode(new ReadOnlySpan<short>(spk), SpeakerFrames, new Span<byte>(opus), OpusBytes);
                }
                catch
                {
                    len = 0;
                }
                double encMs = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                if (encMs > _maxEncMs) _maxEncMs = encMs;

                if (len > 0)
                {
                    BuildReport(report, ref seq, ref counter, opus, len, opusBlock);
                    uint written;
                    long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
                    bool ok = WriteFile(_dev, report, ReportLen, out written, IntPtr.Zero);
                    double wrMs = (System.Diagnostics.Stopwatch.GetTimestamp() - t1) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    if (wrMs > _maxWriteMs) _maxWriteMs = wrMs;
                    if (ok) _reports++; else _writeFail++;
                }

                /* 麦克风占用时暂停发送（保持线程与句柄存活） */
                if (_suspended)
                {
                    lock (_lock) _ringFrames = 0;
                    Thread.Sleep(10);
                    nextAt = sw.Elapsed.TotalMilliseconds;
                    continue;
                }

                /* 10.67ms 一个报告 */
                nextAt += 1000.0 * BlockFrames / 48000.0;
                double nowMs = sw.Elapsed.TotalMilliseconds;
                double wait = nextAt - nowMs;
                if (wait > 1.0) Thread.Sleep((int)wait);
                else if (wait < -25.0) nextAt = nowMs;   // 落后太多就重新对齐
                MaybeLog(sw);
            }
        }

        private void MaybeLog(System.Diagnostics.Stopwatch sw)
        {
            long now = sw.ElapsedMilliseconds;
            if (now - _lastLogAt < 5000) return;
            _lastLogAt = now;
            try
            {
                string dir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
                System.IO.Directory.CreateDirectory(dir);
                System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "pad-speaker.log"),
                    string.Format("{0:HH:mm:ss.fff} reports={1} fail={2} underrun={3} dropped={4} encMax={5:0.00}ms wrMax={6:0.00}ms{7}",
                        DateTime.Now, _reports, _writeFail, _underruns, _dropped, _maxEncMs, _maxWriteMs, Environment.NewLine));
            }
            catch { }
            _maxEncMs = 0; _maxWriteMs = 0;
        }

        /// <summary>组 0x36 媒体报告（子包 0x11 头 / 0x10 状态 / 0x12 线圈 / 0x13 Opus + CRC-32）。</summary>
        private static void BuildReport(byte[] r, ref byte seq, ref byte counter, byte[] opus, int len, byte[] opusBlock)
        {
            Array.Clear(r, 0, ReportLen);
            r[0] = 0x36;
            r[1] = (byte)((seq & 0x0F) << 4);
            seq = (byte)((seq + 1) & 0x0F);
            /* 报文头 [7][8][9]（即 header[3..5]）是音频缓冲长度：
               DS4Windows 用 0x10（低延迟）或 0x80（大缓冲），0x60 是原默认。
               可用 RETROTOOL_PAD_BUF 覆盖做 A/B。 */
            byte bufLen = 0x60;
            string envBuf = Environment.GetEnvironmentVariable("RETROTOOL_PAD_BUF");
            int parsedBuf;
            if (!string.IsNullOrEmpty(envBuf) &&
                int.TryParse(envBuf, System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture, out parsedBuf) &&
                parsedBuf > 0 && parsedBuf <= 255)
            {
                bufLen = (byte)parsedBuf;
            }
            /* 头子包（音频控制 0x11）：[0] 的 bit7=使能、bit0=mask。
               原来写 0xFE（bit0=0）→ 每 10ms 把麦克风"取消使能"一次，麦克风只能进来零星几帧；
               改成 0xFF（bit7+bit0 都置位），让媒体流维持麦克风使能。 */
            byte[] header = { 0xFF, 0x60, 0x60, bufLen, bufLen, bufLen, counter };
            counter = (byte)(counter + 1);
            int at = 2;
            at = SubPacket(r, at, 0x11, header);
            /* 状态块 = DualSense 输出 common 块（Linux hid-playstation）：
                 [0] valid_flag0: bit5=扬声器音量使能(0x20)、bit6=麦克风音量使能(0x40)、bit7=音频控制使能(0x80)
                 [5] speaker_volume、[6] mic_volume(0..0x40)、[7] audio_control(bit5:4=输出通路)
               麦克风音量必须显式给：填 0 等于把增益压到 0，Opus 编码器会判定静音并停止发包
               （实测只剩 3~19 包/16s，看起来像"扬声器和麦克风互斥"，其实是增益被压零）。 */
            byte[] state = new byte[63];
            state[0] = 0x20 | 0x40 | 0x80;
            /* 扬声器音量：DS4Windows 注释说明固件范围是 0x3D-0x64（超范围不会更响，0 是静音） */
            state[5] = 0x64;
            state[6] = 0x40;          // 麦克风音量（0x40 = 最大）
            state[7] = 0x30;          // 音频通路：右声道 → 内置扬声器
            at = SubPacket(r, at, 0x10, state);
            at = SubPacket(r, at, 0x12, new byte[64]);   // 触觉线圈：0
            Array.Clear(opusBlock, 0, opusBlock.Length);
            Array.Copy(opus, opusBlock, Math.Min(len, OpusBytes));
            /* 子包类型决定音频通路（DS4Windows 常量表对得上本布局）：子包 id 0x13 → 报文字节 0x93 = 仅扬声器；
               子包 id 0x16 → 0x96 = **扬声器 + 麦克风合并**。麦克风开着时必须用 0x96，
               否则 0x93 会把麦克风会话顶掉（实测只剩 10 包/18 秒）。 */
            at = SubPacket(r, at, DualSenseMic.Instance.Opened ? (byte)0x16 : (byte)0x13, opusBlock);
            uint crc = BtCrc(r, ReportLen - 4);
            r[ReportLen - 4] = (byte)(crc & 0xFF);
            r[ReportLen - 3] = (byte)((crc >> 8) & 0xFF);
            r[ReportLen - 2] = (byte)((crc >> 16) & 0xFF);
            r[ReportLen - 1] = (byte)((crc >> 24) & 0xFF);
        }

        private static int SubPacket(byte[] r, int at, byte id, byte[] body)
        {
            r[at] = (byte)(0x80 | id);
            r[at + 1] = (byte)body.Length;
            Array.Copy(body, 0, r, at + 2, body.Length);
            return at + 2 + body.Length;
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

        /// <summary>蓝牙输出报告 CRC：先喂事务头 0xA2，再喂报告前 len 字节。</summary>
        private static uint BtCrc(byte[] report, int len)
        {
            uint crc = 0xFFFFFFFFu;
            crc = (crc >> 8) ^ CrcTable[(crc ^ 0xA2u) & 0xFF];
            for (int i = 0; i < len; i++) crc = (crc >> 8) ^ CrcTable[(crc ^ report[i]) & 0xFF];
            return crc ^ 0xFFFFFFFFu;
        }

        private static IntPtr OpenPad(out string path, out bool bluetooth)
        {
            path = null;
            bluetooth = false;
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
                        IntPtr h = CreateFile(p, 0x40000000, 1 | 2, IntPtr.Zero, 3, 0, IntPtr.Zero);
                        if (h == new IntPtr(-1)) continue;
                        HiddAttributes attr = new HiddAttributes();
                        attr.Size = Marshal.SizeOf(attr);
                        if (!HidD_GetAttributes(h, ref attr)) { CloseHandle(h); continue; }
                        if (attr.VendorID == 0x054C && (attr.ProductID == 0x0CE6 || attr.ProductID == 0x0DF2))
                        {
                            path = p;
                            bluetooth = p.IndexOf("00001124", StringComparison.OrdinalIgnoreCase) >= 0;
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
        private static extern bool WriteFile(IntPtr h, byte[] buf, uint count, out uint written, IntPtr ov);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    }
}
