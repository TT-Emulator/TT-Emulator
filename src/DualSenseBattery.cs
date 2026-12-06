using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace RetroTool
{
    /// <summary>
    /// DualSense 电量/充电状态读取。
    ///
    /// 为什么不走 SDL：实测 `SDL_JoystickCurrentPowerLevel()` 对蓝牙 DualSense 返回 UNKNOWN(-1)，
    /// 且 SDL 源码自己注释承认 BT/ USB 判断不可靠。所以直接读 HID 输入报告。
    ///
    /// 协议（Linux 内核 `drivers/hid/hid-playstation.c`，`struct dualsense_input_report`）：
    ///   报告（0x01 USB / 0x31 蓝牙）去掉首字节 ReportID 后，`status[3]` 位于 payload 偏移 **52**，
    ///   即读缓冲的 **buf[53]**：
    ///     - bit0-3 = 电量档（0..10，×10+5 得到百分比，10 = 100%）
    ///     - bit4-7 = 充电状态：0 放电、1 充电中、2 已充满、0xA/0xB 异常（电压/温度）、0xF 错误
    ///
    /// Windows 会把输入报告同时投递给所有打开的句柄，所以这里另开只读句柄**不会**抢 SDL 的输入。
    /// </summary>
    internal sealed class DualSenseBattery
    {
        private static readonly Lazy<DualSenseBattery> _lazy = new Lazy<DualSenseBattery>(() => new DualSenseBattery());
        public static DualSenseBattery Instance { get { return _lazy.Value; } }

        /// <summary>-1 = 未知；否则 0..100</summary>
        public int Percent { get; private set; }
        /// <summary>0 放电 / 1 充电 / 2 已充满 / 10-11 异常 / 15 错误；-1 未知</summary>
        public int ChargeState { get; private set; }
        /// <summary>最近一次收到有效电量报告的时间（UTC）</summary>
        public DateTime LastSeenUtc { get; private set; }
        /// <summary>是否读到过有效数据</summary>
        public bool HasValue { get { return Percent >= 0; } }
        /// <summary>蓝牙/有线（按 HID 路径判断）</summary>
        public bool IsBluetooth { get; private set; }
        /// <summary>最近一次原始 status 字节，诊断用</summary>
        public int RawStatus { get; private set; }

        public string StatusText
        {
            get
            {
                if (!HasValue) return "电量未知";
                switch (ChargeState)
                {
                    case 1: return Percent + "% 充电中";
                    case 2: return Percent + "% 已充满";
                    case 10: return Percent + "% 充电异常(电压/温度)";
                    case 11: return Percent + "% 充电异常(温度)";
                    case 15: return Percent + "% 充电错误";
                    case 0: return Percent + "%";
                    default: return Percent + "% (状态" + ChargeState + ")";
                }
            }
        }

        /// <summary>是否需要提示低电量（放电且 ≤ 阈值）</summary>
        public bool IsLowBattery(int threshold)
        {
            return HasValue && ChargeState == 0 && Percent >= 0 && Percent <= threshold;
        }

        private Thread _thread;
        private volatile bool _running;
        private IntPtr _dev;
        private readonly object _lock = new object();
        private DateTime _lastLogUtc = DateTime.MinValue;
        private int _statusIndex = 53;
        private int _last53, _last54;

        public void Start()
        {
            lock (_lock)
            {
                if (_running) return;
                _running = true;
                _thread = new Thread(Loop) { IsBackground = true, Name = "pad-battery" };
                _thread.Start();
            }
        }

        public void Stop()
        {
            lock (_lock)
            {
                _running = false;
                try { if (_thread != null) _thread.Join(300); } catch { }
                _thread = null;
                if (_dev != IntPtr.Zero) { try { CloseHandle(_dev); } catch { } _dev = IntPtr.Zero; }
            }
        }

        private void Loop()
        {
            byte[] buf = new byte[256];
            while (_running)
            {
                if (_dev == IntPtr.Zero)
                {
                    if (!TryOpen())
                    {
                        /* 手柄没连/睡着了：降频重试，不打扰 */
                        Percent = -1;
                        ChargeState = -1;
                        for (int i = 0; i < 40 && _running; i++) Thread.Sleep(100);
                        continue;
                    }
                }
                uint read;
                if (!ReadFile(_dev, buf, 256, out read, IntPtr.Zero) || read == 0)
                {
                    Thread.Sleep(50);
                    continue;
                }
                if (read < 64) continue;
                /* 0x01 = USB 精简/扩展，0x31 = 蓝牙扩展。
                   **偏移随传输方式不同**（SDL_hidapi_ps5.c 的派发逻辑）：
                     - USB 0x01：payload 从 buf[1] 起 → battery/status 在 buf[53]
                     - 蓝牙 0x31：payload 从 buf[2] 起（ReportID 后还有一个 flags 字节）
                       → battery/status 在 buf[54]
                   用错偏移会读到摇杆/触摸数据（表现为 25% 之类的假值）。 */
                bool bt = buf[0] == 0x31;
                if (!bt && buf[0] != 0x01) continue;
                int statusIndex = bt ? 54 : 53;
                int status = buf[statusIndex];
                int data = status & 0x0F;
                int charging = (status >> 4) & 0x0F;
                int percent;
                if (charging == 2) percent = 100;
                else if (charging == 0 || charging == 1)
                {
                    if (data > 10) { /* 非法档位，保持上一次值 */ continue; }
                    percent = Math.Min(data * 10 + 5, 100);
                }
                else
                {
                    /* 未定义的充电状态位（实测偶尔出现 8 之类）：保持上一次读数，
                       否则会把满电误显示成 0%（红色告警会误报）。 */
                    continue;
                }
                Percent = percent;
                ChargeState = charging;
                _statusIndex = statusIndex;
                _last53 = buf[53]; _last54 = buf[54];
                RawStatus = status;
                LastSeenUtc = DateTime.UtcNow;
                MaybeLog();
            }
        }

        private void MaybeLog()
        {
            DateTime now = DateTime.UtcNow;
            if ((now - _lastLogUtc).TotalSeconds < 30) return;
            _lastLogUtc = now;
            try
            {
                string dir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes");
                System.IO.Directory.CreateDirectory(dir);
                System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "pad-battery.log"),
                    string.Format("{0:HH:mm:ss.fff} status=0x{1:X2}(idx={2}) 电量={3} 充电={4} 蓝牙={5} 旁证[53]=0x{6:X2} [54]=0x{7:X2}{8}",
                        DateTime.Now, RawStatus, _statusIndex, Percent, ChargeState, IsBluetooth ? 1 : 0, _last53, _last54, Environment.NewLine));
            }
            catch { }
        }

        private bool TryOpen()
        {
            string path;
            IntPtr h = OpenPadRead(out path);
            if (h == IntPtr.Zero) return false;
            IsBluetooth = path != null && path.IndexOf("00001124", StringComparison.OrdinalIgnoreCase) >= 0;
            /* 蓝牙下先读 feature 0x05 唤醒扩展报告，否则可能只有精简报告 */
            byte[] feature = new byte[64];
            feature[0] = 0x05;
            try { HidD_GetFeature(h, feature, 64); } catch { }
            _dev = h;
            return true;
        }

        private static IntPtr OpenPadRead(out string path)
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
                        IntPtr h = CreateFile(p, 0x80000000, 1 | 2, IntPtr.Zero, 3, 0, IntPtr.Zero);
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
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    }
}
