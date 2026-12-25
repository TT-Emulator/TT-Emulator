using System;
using System.Runtime.InteropServices;

namespace RetroTool
{
    /// <summary>
    /// 通过 HID 输出报告把 DualSense 的音频输出路径切到“内置扬声器”，
    /// 并设置扬声器音量（Windows 只暴露 4ch 端点，默认走耳机路径）。
    /// </summary>
    internal static class DualSenseHid
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDD_ATTRIBUTES
        {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] private static extern bool HidD_GetAttributes(IntPtr h, ref HIDD_ATTRIBUTES a);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid g, string enumerator, IntPtr hwnd, uint flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid g, uint index, ref SP_DEVICE_INTERFACE_DATA data);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, uint size, out uint required, IntPtr devInfo);
        [DllImport("setupapi.dll")] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr templ);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(IntPtr h, byte[] buf, uint count, out uint written, IntPtr ov);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);

        private const uint DIGCF_PRESENT = 2;
        private const uint DIGCF_DEVICEINTERFACE = 0x10;
        private const uint GENERIC_WRITE = 0x40000000;
        private const uint GENERIC_READ = 0x80000000;
        private const uint FILE_SHARE_READ = 1;
        private const uint FILE_SHARE_WRITE = 2;
        private const uint OPEN_EXISTING = 3;

        /// <summary>
        /// 关掉蓝牙 DualSense 的麦克风（输出报告 0x32，[4]=0xFE）。
        ///
        /// 为什么必须做：手柄一旦被任何程序打开过麦克风，就会在**同一条 0x31 输入报告**里
        /// 以 100 帧/秒夹带 Opus 音频帧（seq 低 4 位 = 2；普通输入帧 = 1）。SDL 2.30/2.32 的
        /// DualSense 驱动不区分这两种帧，把 Opus 字节当成按键/摇杆/扳机，表现就是游戏里
        /// “没人碰手柄却在不停乱按”。前端在打开手柄时先发一次关麦报告即可根治。
        /// 核心真正要用麦克风时 DualSenseMic.Enable() 会再发 0xFF 打开，互不冲突。
        /// </summary>
        public static bool MuteMicrophone(out string log)
        {
            log = "";
            Guid guid;
            HidD_GetHidGuid(out guid);
            IntPtr set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (set == new IntPtr(-1))
            {
                log = "枚举失败";
                return false;
            }
            try
            {
                SP_DEVICE_INTERFACE_DATA did = new SP_DEVICE_INTERFACE_DATA();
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
                        string path = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                        if (string.IsNullOrEmpty(path)) continue;
                        /* 0x32 关麦报告只适用于蓝牙；有线走 0x02 那一套，这里明确跳过。 */
                        if (path.IndexOf("00001124", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        IntPtr h = CreateFile(path, GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
                            IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                        if (h == new IntPtr(-1)) continue;
                        try
                        {
                            HIDD_ATTRIBUTES attr = new HIDD_ATTRIBUTES();
                            attr.Size = Marshal.SizeOf(attr);
                            if (!HidD_GetAttributes(h, ref attr)) continue;
                            if (attr.VendorID != 0x054C || (attr.ProductID != 0x0CE6 && attr.ProductID != 0x0DF2)) continue;

                            byte[] r = new byte[142];
                            r[0] = 0x32;
                            r[1] = (byte)((_micSeq & 0x0F) << 4);
                            _micSeq = (byte)((_micSeq + 1) & 0x0F);
                            r[2] = 0x91;
                            r[3] = 0x07;
                            r[4] = 0xFE;            // 关麦
                            r[5] = 64;              // audio_buffer_length
                            r[10] = _micCounter;
                            _micCounter = (byte)(_micCounter + 1);
                            uint crc = BtCrc(r, 142 - 4);
                            r[138] = (byte)(crc & 0xFF);
                            r[139] = (byte)((crc >> 8) & 0xFF);
                            r[140] = (byte)((crc >> 16) & 0xFF);
                            r[141] = (byte)((crc >> 24) & 0xFF);
                            uint written;
                            if (!WriteFile(h, r, 142, out written, IntPtr.Zero))
                            {
                                log = "写关麦报告失败 err=" + Marshal.GetLastWin32Error();
                                return false;
                            }
                            log = "已发送关麦报告 pid=0x" + attr.ProductID.ToString("X4") + " written=" + written;
                            return true;
                        }
                        finally
                        {
                            CloseHandle(h);
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buf);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(set);
            }
            log = "没有找到蓝牙 DualSense";
            return false;
        }

        private static readonly uint[] CrcTable = BuildCrcTable();
        private static byte _micSeq;
        private static byte _micCounter;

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

        /// <summary>
        /// 蓝牙 DualSense 默认只发 **0x01 兼容报告**（摇杆/按键有，触摸和六轴全是 0），
        /// 主机必须读一次 **feature report 0x05（标定数据）**，手柄才会切到 **0x31 扩展报告**。
        /// 切过去之后 SDL 就能正常看到触摸板/加速度/陀螺仪（实测：切换前 touchpads=0 accel=0 gyro=0，
        /// 切换后 touchpads=1 fingers=2 accel=1 gyro=1）。
        /// 有线下做这一步也无害（本来就在扩展模式）。
        /// </summary>
        public static bool WakeExtendedMode(out string log)
        {
            log = "";
            Guid guid;
            HidD_GetHidGuid(out guid);
            IntPtr set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (set == new IntPtr(-1))
            {
                log = "枚举失败";
                return false;
            }
            try
            {
                SP_DEVICE_INTERFACE_DATA did = new SP_DEVICE_INTERFACE_DATA();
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
                        string path = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                        if (string.IsNullOrEmpty(path)) continue;
                        IntPtr h = CreateFile(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
                            IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                        if (h == new IntPtr(-1))
                        {
                            /* 只读也行：读 feature 报告不需要写权限 */
                            h = CreateFile(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE,
                                IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                        }
                        if (h == new IntPtr(-1)) continue;
                        try
                        {
                            HIDD_ATTRIBUTES attr = new HIDD_ATTRIBUTES();
                            attr.Size = Marshal.SizeOf(attr);
                            if (!HidD_GetAttributes(h, ref attr)) continue;
                            if (attr.VendorID != 0x054C ||
                                (attr.ProductID != 0x0CE6 && attr.ProductID != 0x0DF2 &&
                                 attr.ProductID != 0x05C4 && attr.ProductID != 0x09CC))
                            {
                                continue;
                            }
                            byte[] feature = new byte[64];
                            feature[0] = 0x05;
                            bool ok = HidD_GetFeature(h, feature, 64);
                            bool bt = path.IndexOf("00001124", StringComparison.OrdinalIgnoreCase) >= 0;
                            log = (bt ? "蓝牙" : "有线") + " 唤醒扩展报告=" + (ok ? "成功" : "失败")
                                + " pid=0x" + attr.ProductID.ToString("X4");
                            if (ok) return true;
                        }
                        finally
                        {
                            CloseHandle(h);
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buf);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(set);
            }
            if (log.Length == 0) log = "没有找到 Sony HID 手柄";
            return false;
        }

        [DllImport("hid.dll")]
        private static extern bool HidD_GetFeature(IntPtr h, byte[] buf, uint len);

        /// <summary>切到内置扬声器并设置音量；返回是否成功。</summary>
        public static bool SetInternalSpeaker(out string log)
        {
            log = "";
            Guid guid;
            HidD_GetHidGuid(out guid);
            IntPtr set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (set == new IntPtr(-1))
            {
                log = "SetupDiGetClassDevs 失败";
                return false;
            }
            try
            {
                SP_DEVICE_INTERFACE_DATA did = new SP_DEVICE_INTERFACE_DATA();
                did.cbSize = Marshal.SizeOf(did);
                for (uint i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref did); i++)
                {
                    uint required = 0;
                    SetupDiGetDeviceInterfaceDetail(set, ref did, IntPtr.Zero, 0, out required, IntPtr.Zero);
                    if (required == 0)
                    {
                        continue;
                    }
                    IntPtr buf = Marshal.AllocHGlobal((int)required);
                    try
                    {
                        Marshal.WriteInt32(buf, 8); // x64 下 cbSize = 8
                        if (!SetupDiGetDeviceInterfaceDetail(set, ref did, buf, required, out required, IntPtr.Zero))
                        {
                            continue;
                        }
                        string path = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                        if (string.IsNullOrEmpty(path)) continue;
                        IntPtr h = CreateFile(path, GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
                            IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                        if (h == new IntPtr(-1)) continue;
                        try
                        {
                            HIDD_ATTRIBUTES attr = new HIDD_ATTRIBUTES();
                            attr.Size = Marshal.SizeOf(attr);
                            HidD_GetAttributes(h, ref attr);
                            if (attr.VendorID != 0x054C || (attr.ProductID != 0x0CE6 && attr.ProductID != 0x0DF2))
                            {
                                continue;
                            }
                            /* USB DualSense 输出报告：report id 0x02 + 62 字节 common */
                            byte[] rep = new byte[48]; // Windows HID 输出报告长度（含 report id）
                            rep[0] = 0x02;
                            const int o = 1;
                            rep[o + 0] = 0x80 | 0x20; // AUDIO_CONTROL_ENABLE | SPEAKER_VOLUME_ENABLE
                            rep[o + 1] = 0x02;        // POWER_SAVE_CONTROL_ENABLE
                            rep[o + 5] = 0x64;        // 扬声器音量
                            rep[o + 7] = 0x30;        // audio_flags: 3 << 4 = 右声道到内置扬声器
                            rep[o + 9] = 0x00;        // 清掉 speaker/headphone mute
                            uint written;
                            if (WriteFile(h, rep, (uint)rep.Length, out written, IntPtr.Zero))
                            {
                                log = "已切到内置扬声器（HID 报告已发送）";
                                return true;
                            }
                            log = "WriteFile 失败: " + Marshal.GetLastWin32Error();
                        }
                        finally
                        {
                            CloseHandle(h);
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buf);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(set);
            }
            log = "没有找到 DualSense HID 接口";
            return false;
        }
    }
}
