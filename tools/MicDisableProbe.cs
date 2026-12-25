using System;
using System.Runtime.InteropServices;

namespace RetroTool
{
    /// <summary>
    /// 验证“DualSense 麦克风音频帧（0x31 + seq_tag=2）被 SDL 当成按键”：
    /// 统计开关麦克风前后 seq_tag=1/2 的包数。只发 0x32 的关麦报告，不改其它设置。
    /// 用法：MicDisableProbe.exe
    /// </summary>
    internal static class MicDisableProbe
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
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid g, string enumerator, IntPtr hwnd, uint flags);
        [DllImport("setupapi.dll")]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid g, uint index, ref SP_DEVICE_INTERFACE_DATA data);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, uint size, out uint required, IntPtr devInfo);
        [DllImport("setupapi.dll")] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr templ);
        [DllImport("kernel32.dll")]
        private static extern bool ReadFile(IntPtr h, byte[] buf, int toRead, out int read, IntPtr overlapped);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);

        private static IntPtr OpenRead()
        {
            Guid guid;
            HidD_GetHidGuid(out guid);
            IntPtr set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, 0x02 | 0x10);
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
                        string p = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                        IntPtr h = CreateFile(p, 0x80000000, 1 | 2, IntPtr.Zero, 3, 0, IntPtr.Zero);
                        if (h == new IntPtr(-1)) continue;
                        HIDD_ATTRIBUTES a = new HIDD_ATTRIBUTES();
                        a.Size = Marshal.SizeOf(a);
                        if (HidD_GetAttributes(h, ref a) && a.VendorID == 0x054C && (a.ProductID == 0x0CE6 || a.ProductID == 0x0DF2))
                            return h;
                        CloseHandle(h);
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return IntPtr.Zero;
        }

        private static void Count(string tag, IntPtr h, double secs)
        {
            long n1 = 0, n2 = 0, other = 0;
            byte[] buf = new byte[256];
            int read;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < secs)
            {
                if (!ReadFile(h, buf, buf.Length, out read, IntPtr.Zero)) break;
                if (read < 2 || buf[0] != 0x31) { other++; continue; }
                int t = buf[1] & 0x0F;
                if (t == 1) n1++;
                else if (t == 2) n2++;
                else other++;
            }
            Console.WriteLine(tag + " normal=" + n1 + " mic=" + n2 + " other=" + other +
                              "  (" + (n1 + n2 + other) + " reports / " + secs + "s)");
        }

        private static IntPtr OpenWrite()
        {
            Guid guid;
            HidD_GetHidGuid(out guid);
            IntPtr set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, 0x02 | 0x10);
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
                        string p = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                        IntPtr h = CreateFile(p, 0x40000000, 1 | 2, IntPtr.Zero, 3, 0, IntPtr.Zero);
                        if (h == new IntPtr(-1)) continue;
                        HIDD_ATTRIBUTES a = new HIDD_ATTRIBUTES();
                        a.Size = Marshal.SizeOf(a);
                        if (HidD_GetAttributes(h, ref a) && a.VendorID == 0x054C && (a.ProductID == 0x0CE6 || a.ProductID == 0x0DF2))
                            return h;
                        CloseHandle(h);
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return IntPtr.Zero;
        }

        [DllImport("kernel32.dll")]
        private static extern bool WriteFile(IntPtr h, byte[] buf, uint count, out uint written, IntPtr overlapped);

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

        private static bool SendMic(IntPtr w, bool off, byte seq)
        {
            byte[] r = new byte[142];
            r[0] = 0x32;
            r[1] = (byte)((seq & 0x0F) << 4);
            r[2] = 0x91;
            r[3] = 0x07;
            r[4] = off ? (byte)0xFE : (byte)0xFF;
            r[5] = 64;
            uint crc = BtCrc(r, 142 - 4);
            r[138] = (byte)(crc & 0xFF); r[139] = (byte)((crc >> 8) & 0xFF);
            r[140] = (byte)((crc >> 16) & 0xFF); r[141] = (byte)((crc >> 24) & 0xFF);
            uint written;
            bool ok = WriteFile(w, r, 142, out written, IntPtr.Zero);
            Console.WriteLine("send off=" + off + " ok=" + ok + " written=" + written + " err=" + Marshal.GetLastWin32Error());
            return ok;
        }

        private static int Main(string[] args)
        {
            bool enable = args.Length > 0 && string.Equals(args[0], "on", StringComparison.OrdinalIgnoreCase);
            bool count = args.Length > 0 && string.Equals(args[0], "count", StringComparison.OrdinalIgnoreCase);
            IntPtr h = OpenRead();
            if (h == IntPtr.Zero) { Console.WriteLine("no DualSense"); return 2; }
            if (count) { Count("count", h, 3.0); CloseHandle(h); return 0; }
            Count("before", h, 3.0);

            Console.WriteLine(enable ? "send ENABLE report ..." : "send DISABLE report ...");
            IntPtr w = OpenWrite();
            if (w == IntPtr.Zero) { Console.WriteLine("no write handle"); return 3; }
            SendMic(w, !enable, 0x0);
            System.Threading.Thread.Sleep(800);
            Count("after ", h, 5.0);
            CloseHandle(w);
            CloseHandle(h);
            return 0;
        }
    }
}
