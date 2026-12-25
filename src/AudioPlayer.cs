using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace RetroTool
{
    internal sealed class AudioDeviceInfo
    {
        public int Id;
        public string Name;

        public override string ToString()
        {
            return Name;
        }
    }

    internal sealed class AudioPlayer : IDisposable
    {
        /// <summary>waveOut 的 WAVE_MAPPER，表示系统默认输出设备。</summary>
        public const int DefaultDevice = -1;

        private const int BufferCount = 4;
        private const uint CALLBACK_FUNCTION = 0x00030000;
        private const uint WOM_DONE = 0x03BD;

        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEFORMATEX
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WAVEOUTCAPS
        {
            public ushort wMid;
            public ushort wPid;
            public uint vDriverVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szPname;
            public uint dwFormats;
            public ushort wChannels;
            public ushort wReserved1;
            public uint dwSupport;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEHDR
        {
            public IntPtr lpData;
            public uint dwBufferLength;
            public uint dwBytesRecorded;
            public IntPtr dwUser;
            public uint dwFlags;
            public uint dwLoops;
            public IntPtr lpNext;
            public IntPtr reserved;
        }

        [DllImport("winmm.dll")]
        private static extern int waveOutOpen(out IntPtr hWaveOut, uint uDeviceID, ref WAVEFORMATEX lpFormat,
                                              IntPtr dwCallback, IntPtr dwInstance, uint dwFlags);
        [DllImport("winmm.dll")]
        private static extern int waveOutClose(IntPtr hWaveOut);
        [DllImport("winmm.dll")]
        private static extern int waveOutPrepareHeader(IntPtr hWaveOut, IntPtr lpWaveOutHdr, uint uSize);
        [DllImport("winmm.dll")]
        private static extern int waveOutUnprepareHeader(IntPtr hWaveOut, IntPtr lpWaveOutHdr, uint uSize);
        [DllImport("winmm.dll")]
        private static extern int waveOutWrite(IntPtr hWaveOut, IntPtr lpWaveOutHdr, uint uSize);
        [DllImport("winmm.dll")]
        private static extern int waveOutReset(IntPtr hWaveOut);
        [DllImport("winmm.dll")]
        private static extern uint waveOutGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "waveOutGetDevCapsW")]
        private static extern int waveOutGetDevCaps(UIntPtr uDeviceID, ref WAVEOUTCAPS lpCaps, uint cbCaps);

        /// <summary>枚举系统里所有 waveOut 输出设备。设备号从 0 开始，可直接传给 Open。</summary>
        public static AudioDeviceInfo[] GetDevices()
        {
            uint count = waveOutGetNumDevs();
            AudioDeviceInfo[] list = new AudioDeviceInfo[count];
            int n = 0;

            for (uint i = 0; i < count; i++)
            {
                WAVEOUTCAPS caps = new WAVEOUTCAPS();
                caps.szPname = "";
                int result = waveOutGetDevCaps(new UIntPtr(i), ref caps,
                    (uint)Marshal.SizeOf(typeof(WAVEOUTCAPS)));
                if (result != 0) continue;

                AudioDeviceInfo info = new AudioDeviceInfo();
                info.Id = (int)i;
                info.Name = string.IsNullOrEmpty(caps.szPname)
                    ? ("音频设备 " + (i + 1))
                    : caps.szPname.Trim();
                list[n] = info;
                n++;
            }

            if (n == list.Length) return list;

            AudioDeviceInfo[] trimmed = new AudioDeviceInfo[n];
            Array.Copy(list, trimmed, n);
            return trimmed;
        }

        /// <summary>把设置里保存的设备名解析成设备号；找不到时返回系统默认设备。</summary>
        public static int FindDeviceId(string name)
        {
            if (string.IsNullOrEmpty(name)) return DefaultDevice;

            AudioDeviceInfo[] devices = GetDevices();
            for (int i = 0; i < devices.Length; i++)
            {
                if (string.Equals(devices[i].Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return devices[i].Id;
                }
            }
            return DefaultDevice;
        }

        public static string GetDeviceName(int id)
        {
            if (id == DefaultDevice) return "系统默认设备";

            AudioDeviceInfo[] devices = GetDevices();
            for (int i = 0; i < devices.Length; i++)
            {
                if (devices[i].Id == id) return devices[i].Name;
            }
            return "系统默认设备";
        }

        /// <summary>成功播放过的提示音次数（测试/诊断用）。</summary>
        public static int PlayedToneCount;

        /// <summary>
        /// 生成 Windows 风格的和弦琶音：C5 → E5 → G5 → C6，每个音带指数衰减和轻微泛音。
        /// 返回交错立体声（左、右、左、右…）。设置窗口的“试听”和音量确认音都用它。
        /// </summary>
        public static short[] BuildChime(int sampleRate)
        {
            if (sampleRate <= 0) sampleRate = 44100;

            double[] freqs = new double[] { 523.25, 659.26, 783.99, 1046.50 };
            int[] offsetsMs = new int[] { 0, 65, 130, 195 };
            const int NoteMs = 420;
            const int TailMs = 80;

            int totalMs = 195 + NoteMs + TailMs;
            int total = sampleRate * totalMs / 1000;
            int noteFrames = sampleRate * NoteMs / 1000;
            int fadeIn = sampleRate * 6 / 1000;
            if (fadeIn < 1) fadeIn = 1;

            double[] mix = new double[total];

            for (int n = 0; n < freqs.Length; n++)
            {
                int start = sampleRate * offsetsMs[n] / 1000;
                // 越高的音衰减越快，听感更像钟/风铃而不是长音。
                double tau = 0.130 - n * 0.015;

                for (int i = 0; i < noteFrames && start + i < total; i++)
                {
                    double t = (double)i / sampleRate;
                    double env = Math.Exp(-t / tau);
                    if (i < fadeIn) env *= (double)i / fadeIn;

                    double w = 2.0 * Math.PI * freqs[n] * t;
                    double s = Math.Sin(w) + 0.24 * Math.Sin(2.0 * w) + 0.07 * Math.Sin(3.0 * w);
                    mix[start + i] += s * env;
                }
            }

            // 结尾 40ms 淡出，避免被截断出“咔”声。
            int fadeOut = sampleRate * 40 / 1000;
            if (fadeOut < 1) fadeOut = 1;
            if (fadeOut > total) fadeOut = total;
            for (int i = 0; i < fadeOut; i++)
            {
                mix[total - fadeOut + i] *= (double)(fadeOut - i) / fadeOut;
            }

            double peak = 0.0;
            for (int i = 0; i < mix.Length; i++)
            {
                double a = Math.Abs(mix[i]);
                if (a > peak) peak = a;
            }
            double gain = peak > 0.0001 ? 0.55 / peak : 0.0;

            short[] samples = new short[total * 2];
            for (int i = 0; i < total; i++)
            {
                short s = (short)(mix[i] * gain * 32767.0);
                samples[i * 2] = s;
                samples[i * 2 + 1] = s;
            }
            return samples;
        }

        /// <summary>播放 Windows 风格和弦提示音；会阻塞到播完，调用方自己开线程。</summary>
        public static bool PlayChime(int deviceId, float volume)
        {
            short[] samples = BuildChime(44100);
            int frames = samples.Length / 2;
            return PlayBuffer(deviceId, volume, samples, frames);
        }

        /// <summary>播放单音（诊断/测试用）；会阻塞到播完。</summary>
        public static bool PlayTone(int deviceId, float volume, double frequency, int milliseconds)
        {
            int rate = 44100;
            int frames = rate * milliseconds / 1000;
            if (frames < 1) frames = 1;

            short[] tone = new short[frames * 2];
            int fade = rate / 100;
            if (fade < 1) fade = 1;

            for (int i = 0; i < frames; i++)
            {
                double env = 1.0;
                if (i < fade) env = (double)i / fade;
                else if (frames - i < fade) env = (double)(frames - i) / fade;

                double t = (double)i / rate;
                short s = (short)(Math.Sin(2.0 * Math.PI * frequency * t) * 6000.0 * env);
                tone[i * 2] = s;
                tone[i * 2 + 1] = s;
            }

            return PlayBuffer(deviceId, volume, tone, frames);
        }

        private static bool PlayBuffer(int deviceId, float volume, short[] samples, int frames)
        {
            AudioPlayer player = new AudioPlayer();
            try
            {
                if (!player.Open(44100, deviceId)) return false;

                player.Volume = volume;
                player.Write(samples, frames);

                int rate = player.OutputRate;
                int ms = rate > 0 ? frames * 1000 / rate : frames / 44;
                Thread.Sleep(ms + 200);

                Interlocked.Increment(ref PlayedToneCount);
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                player.Close();
            }
        }

        private delegate void WaveOutProc(IntPtr hwo, uint uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2);

        private IntPtr _hwo;
        private WaveOutProc _proc;
        private int _inputRate;
        private int _outputRate;
        private bool _resample;
        private int _bufferFrames;
        private int _bufferBytes;

        private byte[][] _buffers;
        private GCHandle[] _pins;
        private IntPtr[] _headers;
        private bool[] _free;

        private Thread _feeder;
        private volatile bool _running;
        private volatile bool _closing;
        private AutoResetEvent _event;

        private readonly object _ringLock = new object();
        private short[] _ring;
        private int _ringRead;
        private int _ringCount;
        private int _maxRingSamples;

        private short[] _mix;
        private short[] _tmp;
        private short[] _resampleOut;
        private double _resamplePos;
        private volatile float _volume = 1.0f;
        private volatile float _speed = 1.0f;
        private volatile int _fadeRemaining;
        /// <summary>GB 家族专用：静音→大电平的 5ms 平滑 + 静音间隔后重新淡入。GBA/NDS 必须关，否则会削掉音乐波形。</summary>
        public bool GapHeuristics = true;
        // 只在前 4 秒内做“上电阶跃”处理：那是 APU 上电/初始化窗口；
        // 之后的音乐再触发就只会把波形削平（GB 20 秒里会触发 1200+ 次）。
        private long _heuristicUntil;
        private const double HeuristicSeconds = 4.0;

        public long UnderrunFrames;
        /// <summary>环形缓冲满时丢掉的样本数（诊断用：丢掉=波形断口=毛爆）。</summary>
        public long DroppedSamples;
        /// <summary>“有声音的时候”发生的欠载次数（诊断用：这才是能听见的毛爆）。</summary>
        public long AudibleUnderruns;
        private int _lastBufferPeak;
        public int FadeCount;
        public int RampCount;
        private int _fadeLength = 1;
        private volatile bool _waitingForSignal = true;
        private int _silentRun;
        private int _silenceThreshold = 1;
        private int _rampRemaining;
        private int _rampTotal = 1;
        private int _rampLength = 1;
        private float _rampFromL;
        private float _rampFromR;
        private short _lastL;
        private short _lastR;

        private int _deviceId = DefaultDevice;
        private volatile bool _deviceLost;

        public float Volume
        {
            get { return _volume; }
            set
            {
                if (value < 0f) value = 0f;
                if (value > 1f) value = 1f;
                _volume = value;
            }
        }

        /// <summary>
        /// 游戏速度倍率。声音按同样倍率变调（0.5=慢一半、音调降低），
        /// 这样慢放/快放时输出的采样率仍能跟上 waveOut。
        /// </summary>
        public float Speed
        {
            get { return _speed; }
            set
            {
                if (value < 0.1f) value = 0.1f;
                if (value > 2f) value = 2f;
                if (Math.Abs(value - _speed) < 0.0005f) return;

                _speed = value;
                _resamplePos = 0.0;
                _resample = true;
            }
        }

        /// <summary>实际打开的设备号；未打开时可读取最近一次使用的设备。</summary>
        public int DeviceId
        {
            get { return _deviceId; }
        }

        public string DeviceName
        {
            get { return GetDeviceName(_deviceId); }
        }

        /// <summary>设备被拔掉/失效后 waveOutWrite 会失败，此时视为已关闭，由调用方回退到定时器。</summary>
        public bool DeviceLost
        {
            get { return _deviceLost; }
        }

        public int OutputRate
        {
            get { return _outputRate; }
        }

        public bool IsOpen
        {
            get { return _hwo != IntPtr.Zero && !_deviceLost; }
        }

        public double QueuedMilliseconds
        {
            get
            {
                lock (_ringLock)
                {
                    if (_outputRate <= 0) return 0;
                    return (double)_ringCount / 2.0 / _outputRate * 1000.0;
                }
            }
        }

        public double BufferMilliseconds
        {
            get
            {
                if (_outputRate <= 0) return 0;
                return (double)_bufferFrames * BufferCount / _outputRate * 1000.0;
            }
        }

        public bool Open(int sampleRate)
        {
            return Open(sampleRate, DefaultDevice);
        }

        /// <summary>
        /// 打开音频输出。优先用指定设备；该设备打不开时自动退回系统默认设备。
        /// 采样率按 48k / 44.1k / 核心原速依次尝试。
        /// </summary>
        public bool Open(int sampleRate, int deviceId)
        {
            if (sampleRate <= 0) sampleRate = 44100;
            _inputRate = sampleRate;
            _proc = new WaveOutProc(OnWaveOut);
            _event = new AutoResetEvent(false);

            int[] devices;
            if (deviceId == DefaultDevice)
            {
                devices = new int[] { DefaultDevice };
            }
            else
            {
                devices = new int[] { deviceId, DefaultDevice };
            }

            /* 默认先用核心原生采样率（GBA/GB 是 32768）：线性重采样会把方波/高频音乐
               变成“沙沙/爆音”，交给 Windows 混音器做高质量重采样更干净。
               RETROTOOL_AUDIO_RATE_MODE=fixed 可退回旧的 48k 优先行为。 */
            bool fixedRate = string.Equals(Environment.GetEnvironmentVariable("RETROTOOL_AUDIO_RATE_MODE"),
                "fixed", StringComparison.OrdinalIgnoreCase);
            for (int d = 0; d < devices.Length; d++)
            {
                if (!fixedRate && TryOpen(sampleRate, devices[d])) return true;
                if (TryOpen(48000, devices[d])) return true;
                if (TryOpen(44100, devices[d])) return true;
                if (fixedRate && sampleRate != 48000 && sampleRate != 44100 && TryOpen(sampleRate, devices[d])) return true;
            }
            return false;
        }

        private bool TryOpen(int rate, int deviceId)
        {
            _outputRate = rate;
            _resample = (rate != _inputRate) || Math.Abs(_speed - 1.0f) > 0.0005f;
            _bufferFrames = Math.Max(128, rate / 100);
            _bufferBytes = _bufferFrames * 4;
            _mix = new short[_bufferFrames * 2];

            WAVEFORMATEX fmt = new WAVEFORMATEX();
            fmt.wFormatTag = 1;
            fmt.nChannels = 2;
            fmt.nSamplesPerSec = (uint)rate;
            fmt.wBitsPerSample = 16;
            fmt.nBlockAlign = 4;
            fmt.nAvgBytesPerSec = (uint)(rate * 4);
            fmt.cbSize = 0;

            IntPtr hwo;
            int result = waveOutOpen(out hwo, unchecked((uint)deviceId), ref fmt,
                Marshal.GetFunctionPointerForDelegate(_proc), IntPtr.Zero, CALLBACK_FUNCTION);
            if (result != 0)
            {
                return false;
            }

            _hwo = hwo;
            _deviceId = deviceId;
            _deviceLost = false;
            _ring = new short[rate * 2];
            _ringRead = 0;
            // 预填 30ms 静音：联机时两帧之间会有锁步等待，音频是突发写入的；
            // 没有这点垫底，环形缓冲会周期性掉到 0，听起来就是“卡/爆音”。
            /* 预填必须盖住整条 waveOut 缓冲链（BufferCount 个 10ms 块）+ 一点余量：
               只填 30ms 时，关闭“音频队列憋帧”改成墙钟排帧后，启动会连续欠载
               40→80ms（实测 NDS 1304→2612 个样本），补零就是波形断口 = 毛爆。 */
            int prefillFrames = Math.Max(1, _bufferFrames * BufferCount + rate / 100);
            for (int i = 0; i < prefillFrames * 2 && i < _ring.Length; ++i)
            {
                _ring[i] = 0;
            }
            _ringCount = Math.Min(prefillFrames * 2, _ring.Length);
            /* 2026-12-20 晚：随 NDS 联机一起回到 11-28 的同步直跑路径，环形上限恢复当时的 0.24s。
               0.80s 是给 ttver2 异步 worker 一次灌入几十帧音频用的；同步模式没有这个来源，
               而且大上限会让异常堆积的音频延迟更大。 */
            _maxRingSamples = (int)(rate * 0.24);
            _resamplePos = 0;
            // 设备刚打开/换 ROM 后，波形从静音突然跳到非零会“啪”一声；
            // 用 10ms 线性淡入盖住这个跳变。
            _fadeLength = Math.Max(1, rate / 100);
            _fadeRemaining = 0;
            _waitingForSignal = true;
            _heuristicUntil = System.Diagnostics.Stopwatch.GetTimestamp() +
                (long)(HeuristicSeconds * System.Diagnostics.Stopwatch.Frequency);
            _silenceThreshold = Math.Max(1, rate / 50);
            _silentRun = _silenceThreshold;
            _rampLength = Math.Max(1, rate / 200);
            _rampRemaining = 0;
            _lastL = 0;
            _lastR = 0;

            _buffers = new byte[BufferCount][];
            _pins = new GCHandle[BufferCount];
            _headers = new IntPtr[BufferCount];
            _free = new bool[BufferCount];

            for (int i = 0; i < BufferCount; i++)
            {
                _buffers[i] = new byte[_bufferBytes];
                _pins[i] = GCHandle.Alloc(_buffers[i], GCHandleType.Pinned);

                WAVEHDR hdr = new WAVEHDR();
                hdr.lpData = _pins[i].AddrOfPinnedObject();
                hdr.dwBufferLength = (uint)_bufferBytes;

                _headers[i] = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WAVEHDR)));
                Marshal.StructureToPtr(hdr, _headers[i], false);
                waveOutPrepareHeader(_hwo, _headers[i], (uint)Marshal.SizeOf(typeof(WAVEHDR)));
                _free[i] = true;
            }

            _running = true;
            _feeder = new Thread(FeedLoop);
            _feeder.IsBackground = true;
            _feeder.Start();
            return true;
        }

        public void Write(IntPtr data, int frames)
        {
            if (!IsOpen || frames <= 0) return;

            int samples = frames * 2;
            if (_tmp == null || _tmp.Length < samples)
            {
                _tmp = new short[samples];
            }
            Marshal.Copy(data, _tmp, 0, samples);
            Write(_tmp, frames);
        }

        public void Write(short[] data, int frames)
        {
            if (!IsOpen || frames <= 0) return;

            if (_resample)
            {
                AppendResampled(data, frames);
            }
            else
            {
                AppendRaw(data, frames * 2);
            }
        }

        private void AppendRaw(short[] src, int count)
        {
            lock (_ringLock)
            {
                if (_ringCount + count > _maxRingSamples)
                {
                    int drop = _ringCount + count - _maxRingSamples;
                DroppedSamples += drop;
                    if (drop >= _ringCount)
                    {
                        _ringRead = 0;
                        _ringCount = 0;
                    }
                    else
                    {
                        _ringRead = (_ringRead + drop) % _ring.Length;
                        _ringCount -= drop;
                    }
                }

                if (_ringCount + count > _ring.Length)
                {
                    return;
                }

                int write = (_ringRead + _ringCount) % _ring.Length;
                int first = Math.Min(count, _ring.Length - write);
                Array.Copy(src, 0, _ring, write, first);
                if (first < count)
                {
                    Array.Copy(src, first, _ring, 0, count - first);
                }
                _ringCount += count;
            }
        }

        /// <summary>
        /// 换 ROM 时不清设备、只清缓冲：清掉上一局残留的采样，垫 30ms 静音，
        /// 并重新做一次 10ms 淡入，避免“上一局音乐突然被切断 + 新一局从半波开始”的爆音。
        /// 调用方必须持有模拟锁（与 Write 互斥）。
        /// </summary>
        public void Flush()
        {
            if (!IsOpen)
            {
                return;
            }

            lock (_ringLock)
            {
                _ringRead = 0;
                _ringCount = 0;
                int prefillFrames = Math.Max(1, _outputRate * 30 / 1000);
                int n = Math.Min(prefillFrames * 2, _ring.Length);
                for (int i = 0; i < n; i++)
                {
                    _ring[i] = 0;
                }
                _ringCount = n;
            }
            _resamplePos = 0;
            _fadeRemaining = 0;
            _waitingForSignal = true;
            _heuristicUntil = System.Diagnostics.Stopwatch.GetTimestamp() +
                (long)(HeuristicSeconds * System.Diagnostics.Stopwatch.Frequency);
            _silentRun = _silenceThreshold;
            _rampRemaining = 0;
            _lastL = 0;
            _lastR = 0;
        }

        private void AppendResampled(short[] src, int frames)
        {
            double step = (double)_inputRate * _speed / _outputRate;
            int maxOut = (int)(frames / step) + 4;
            int need = maxOut * 2;

            if (_resampleOut == null || _resampleOut.Length < need)
            {
                _resampleOut = new short[need];
            }

            int n = 0;
            double pos = _resamplePos;

            while (pos < frames)
            {
                int i = (int)pos;
                double f = pos - i;
                int j = i + 1 < frames ? i + 1 : i;

                short l = (short)(src[i * 2] * (1.0 - f) + src[j * 2] * f);
                short r = (short)(src[i * 2 + 1] * (1.0 - f) + src[j * 2 + 1] * f);

                _resampleOut[n * 2] = l;
                _resampleOut[n * 2 + 1] = r;
                n++;
                pos += step;
            }

            _resamplePos = pos - frames;
            if (n > 0)
            {
                AppendRaw(_resampleOut, n * 2);
            }
        }

        private void FeedLoop()
        {
            while (_running)
            {
                _event.WaitOne(2);
                if (!_running) break;

                for (int i = 0; i < BufferCount; i++)
                {
                    if (!_free[i]) continue;

                    FillBuffer(i);
                    _free[i] = false;
                    int result = waveOutWrite(_hwo, _headers[i], (uint)Marshal.SizeOf(typeof(WAVEHDR)));
                    if (result != 0)
                    {
                        // 设备被拔掉或驱动失效：停止送数据，RunLoop 会自动退回定时器节奏。
                        _deviceLost = true;
                        _running = false;
                        break;
                    }
                }
            }
        }

        private static readonly bool _dbg =
            Environment.GetEnvironmentVariable("RETROTOOL_AUDIO_DBG") != null;

        private static void Dbg(string s)
        {
            if (!_dbg) return;
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "audio-dbg-" +
                    System.Diagnostics.Process.GetCurrentProcess().Id + ".txt"),
                    DateTime.Now.ToString("HH:mm:ss.fff ") + s + "\n");
            }
            catch
            {
            }
        }

        private void FillBuffer(int index)
        {
            short[] mix = _mix;
            lock (_ringLock)
            {
                int need = mix.Length;
                int avail = Math.Min(need, _ringCount);

                for (int i = 0; i < avail; i++)
                {
                    mix[i] = _ring[(_ringRead + i) % _ring.Length];
                }

                _ringRead = (_ringRead + avail) % _ring.Length;
                _ringCount -= avail;

                if (avail < need)
                {
                    UnderrunFrames += need - avail;
                    if (_lastBufferPeak > 250) AudibleUnderruns++;
                    Dbg("underrun avail=" + avail + "/" + need + " total=" + UnderrunFrames +
                        " prevPeak=" + _lastBufferPeak);
                }

                for (int i = avail; i < need; i++)
                {
                    mix[i] = 0;
                }
            }

            WAVEHDR hdr = (WAVEHDR)Marshal.PtrToStructure(_headers[index], typeof(WAVEHDR));


            bool gapActive = GapHeuristics &&
                System.Diagnostics.Stopwatch.GetTimestamp() < _heuristicUntil;

            // GB APU 在声道 DAC 打开时会从“接近 0”直接跳到 -0.16 满幅（DC 阶跃），
            // 方波边沿则是从大电平跳到大电平。这里只把“从静音跳到大电平”的跳变
            // 用 5ms 线性过渡抹开，不动方波。
            for (int i = 0; i + 1 < mix.Length; i += 2)
            {
                int l = mix[i];
                int r = mix[i + 1];

                /* 只处理“真静音之后的第一下大跳变”（APU 上电/初始化），
                   而不是音乐里的普通起音：要求前面已经安静 >=20ms。 */
                if (gapActive && _rampRemaining <= 0
                    && _silentRun >= _silenceThreshold
                    && Math.Abs((int)_lastL) < 1200 && Math.Abs((int)_lastR) < 1200
                    && (Math.Abs(l) > 1500 || Math.Abs(r) > 1500))
                {
                    _rampFromL = _lastL;
                    _rampFromR = _lastR;
                    _rampTotal = _rampLength;
                    _rampRemaining = _rampLength;
                    RampCount++;
                    Dbg("ramp start at mix[" + i + "] last=" + _lastL + "/" + _lastR +
                        " now=" + l + "/" + r);
                }

                if (_rampRemaining > 0)
                {
                    float t = 1f - (float)_rampRemaining / _rampTotal;
                    l = (int)(_rampFromL + (l - _rampFromL) * t);
                    r = (int)(_rampFromR + (r - _rampFromR) * t);
                    mix[i] = (short)l;
                    mix[i + 1] = (short)r;
                    --_rampRemaining;
                }

                _lastL = (short)l;
                _lastR = (short)r;
            }

            // 淡入：设备刚开/换 ROM 时，GB APU 会先吐一个很大的单样本（实测 6045，
            // 约 0.18 满幅）；某些 ROM（宝可梦金/银/水晶）在 0.4s 后还会再来一个。
            // 规律是“从一段静音里突然出现一个大样本”，所以不只做一次：只要静音
            // >=20ms 后又出现 |x|>=1000 的样本，就重新起 10ms 淡入。
            int start = 0;
            int fade = _fadeRemaining;
            if (fade <= 0)
            {
                for (int i = 0; i + 1 < mix.Length; i += 2)
                {
                    int a = Math.Max(Math.Abs((int)mix[i]), Math.Abs((int)mix[i + 1]));
                    if (a >= 1000)
                    {
                        Dbg("onset a=" + a + " fade=" + fade + " wait=" + _waitingForSignal +
                            " silent=" + _silentRun + "/" + _silenceThreshold);
                        if (_waitingForSignal || (gapActive && _silentRun >= _silenceThreshold))
                        {
                            start = i;
                            fade = _fadeLength;
                            _waitingForSignal = false;
                            FadeCount++;
                            Dbg("fade start at sample " + i + " gain0");
                        }
                        break;
                    }
                }
            }

            for (int i = 0; i + 1 < mix.Length; i += 2)
            {
                int a = Math.Max(Math.Abs((int)mix[i]), Math.Abs((int)mix[i + 1]));
                if (a < 250)
                {
                    if (_silentRun < 1000000) ++_silentRun;
                }
                else
                {
                    _silentRun = 0;
                }
            }

            if (fade > 0)
            {
                for (int i = start; i + 1 < mix.Length && fade > 0; i += 2)
                {
                    float g = 1f - (float)fade / _fadeLength;
                    if (g < 0f) g = 0f;
                    mix[i] = (short)(mix[i] * g);
                    mix[i + 1] = (short)(mix[i + 1] * g);
                    --fade;
                }
                _fadeRemaining = fade;
            }

            if (_dbg)
            {
                for (int i = 0; i + 1 < mix.Length; i++)
                {
                    if (Math.Abs((int)mix[i]) >= 4000)
                    {
                        Dbg("BIG mix=" + mix[i] + " i=" + i + " fade=" + _fadeRemaining +
                            " wait=" + _waitingForSignal + " silent=" + _silentRun);
                        break;
                    }
                }
            }

            float v = _volume;
            if (v < 0.999f)
            {
                for (int i = 0; i < mix.Length; i++)
                {
                    mix[i] = (short)(mix[i] * v);
                }
            }

            int peakNow = 0;
            for (int i = 0; i < mix.Length; i++)
            {
                int a = Math.Abs((int)mix[i]);
                if (a > peakNow) peakNow = a;
            }
            _lastBufferPeak = peakNow;

            Marshal.Copy(mix, 0, hdr.lpData, mix.Length);
            DumpOutput(mix);
        }

        private System.IO.FileStream _outDump;

        /// <summary>诊断：RETROTOOL_AUDIO_OUT_DUMP=&lt;path&gt; 把真正送去声卡的 16bit 立体声落盘。</summary>
        private void DumpOutput(short[] mix)
        {
            string path = Environment.GetEnvironmentVariable("RETROTOOL_AUDIO_OUT_DUMP");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (_outDump == null)
                {
                    _outDump = new System.IO.FileStream(path, System.IO.FileMode.Create,
                        System.IO.FileAccess.Write, System.IO.FileShare.Read);
                }
                byte[] buf = new byte[mix.Length * 2];
                Buffer.BlockCopy(mix, 0, buf, 0, buf.Length);
                _outDump.Write(buf, 0, buf.Length);
            }
            catch
            {
            }
        }

        private void OnWaveOut(IntPtr hwo, uint uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2)
        {
            if (_closing || uMsg != WOM_DONE) return;

            IntPtr[] headers = _headers;
            if (headers == null) return;

            for (int i = 0; i < headers.Length; i++)
            {
                if (headers[i] == dwParam1)
                {
                    _free[i] = true;
                    _event.Set();
                    break;
                }
            }
        }

        public void Close()
        {
            if (_hwo == IntPtr.Zero) return;

            _running = false;
            _closing = true;
            _event.Set();

            if (_feeder != null)
            {
                _feeder.Join(500);
                _feeder = null;
            }

            // 让已排队的 4 个缓冲自然播完，避免 waveOutReset 把波形切断出“咔”声。
            double bufferMs = BufferMilliseconds;
            int drain = (int)Math.Min(60.0, bufferMs > 0 ? bufferMs : 40.0);
            if (drain > 0)
            {
                Thread.Sleep(drain);
            }

            waveOutReset(_hwo);

            for (int i = 0; i < _headers.Length; i++)
            {
                waveOutUnprepareHeader(_hwo, _headers[i], (uint)Marshal.SizeOf(typeof(WAVEHDR)));
            }

            waveOutClose(_hwo);
            _hwo = IntPtr.Zero;

            for (int i = 0; i < _headers.Length; i++)
            {
                Marshal.FreeHGlobal(_headers[i]);
                if (_pins[i].IsAllocated)
                {
                    _pins[i].Free();
                }
            }

            _headers = null;
            _buffers = null;
            _pins = null;
            _free = null;
            _closing = false;
            _deviceLost = false;
        }

        private void DumpStats()
        {
            if (Environment.GetEnvironmentVariable("RETROTOOL_AUDIO_STATS") != "1") return;
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "audio-stats.txt"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " underrunFrames=" + UnderrunFrames +
                    " fades=" + FadeCount + " ramps=" + RampCount +
                    " pid=" + System.Diagnostics.Process.GetCurrentProcess().Id + "\r\n");
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            DumpStats();
            Close();
        }

        /// <summary>核心给的采样率（GBA/GB 目前是 32768）。</summary>
        public int InputRate
        {
            get { return _inputRate; }
        }
    }
}
