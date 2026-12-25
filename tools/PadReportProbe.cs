using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// 逐条打印 DualSense HID 输入报告（id/长度/前 48 字节），用来定位“SDl 偶尔读到手柄乱按键”
    /// 到底是哪一类报告被当成手柄状态。只读、不改任何设置。
    /// 用法：PadReportProbe.exe [秒数]
    /// </summary>
    internal static class PadReportProbe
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
        [DllImport("hid.dll")] private static extern bool HidD_GetPreparsedData(IntPtr h, out IntPtr p);
        [DllImport("hid.dll")] private static extern bool HidD_FreePreparsedData(IntPtr p);
        [DllImport("hid.dll")] private static extern int HidP_GetCaps(IntPtr p, byte[] caps);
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

        private static int Main(string[] args)
        {
            int secs = 10;
            if (args.Length > 0) int.TryParse(args[0], out secs);

            Guid guid;
            HidD_GetHidGuid(out guid);
            IntPtr set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, 0x02 | 0x10);
            if (set == new IntPtr(-1)) { Console.WriteLine("enumerate failed"); return 1; }
            IntPtr dev = IntPtr.Zero;
            string chosen = null;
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
                        IntPtr h = CreateFile(path, 0x80000000, 1 | 2, IntPtr.Zero, 3, 0, IntPtr.Zero);
                        if (h == new IntPtr(-1)) continue;
                        HIDD_ATTRIBUTES attr = new HIDD_ATTRIBUTES();
                        attr.Size = Marshal.SizeOf(attr);
                        bool ok = HidD_GetAttributes(h, ref attr);
                        if (ok && attr.VendorID == 0x054C && (attr.ProductID == 0x0CE6 || attr.ProductID == 0x0DF2))
                        {
                            dev = h;
                            chosen = path;
                            break;
                        }
                        CloseHandle(h);
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            if (dev == IntPtr.Zero) { Console.WriteLine("no DualSense HID"); return 2; }

            Console.WriteLine("hid=" + chosen);
            Console.WriteLine("transport=" + (chosen.IndexOf("00001124", StringComparison.OrdinalIgnoreCase) >= 0 ? "bluetooth" : "usb"));
            /* 报告长度分布 */
            Dictionary<int, int> lengths = new Dictionary<int, int>();
            byte[] rbuf = new byte[256];
            int read;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            long reports = 0;
            var log = new StringBuilder();
            while (sw.Elapsed.TotalSeconds < secs)
            {
                if (!ReadFile(dev, rbuf, rbuf.Length, out read, IntPtr.Zero)) break;
                if (read <= 0) continue;
                reports++;
                int key = (rbuf[0] << 8) | read;
                if (!lengths.ContainsKey(key)) lengths[key] = 0;
                lengths[key]++;
                /* 只打印“摇杆/扳机字节明显越界”的报告，或前 16 字节出现大面积 FF。 */
                bool odd = false;
                if (read >= 20)
                {
                    for (int k = 10; k <= 13; k++)
                    {
                        if (rbuf[k] < 60 || rbuf[k] > 200) { odd = true; break; }
                    }
                    if (!odd && (rbuf[14] > 160 || rbuf[15] > 160)) odd = true;
                    if (!odd && rbuf[17] == 0xFF) odd = true;
                }
                if (odd)
                {
                    var sb = new StringBuilder();
                    sb.Append(sw.ElapsedMilliseconds).Append("ms id=0x").Append(rbuf[0].ToString("X2")).Append(" len=").Append(read).Append(" :");
                    for (int k = 0; k < read && k < 48; k++) sb.Append(' ').Append(rbuf[k].ToString("X2"));
                    log.AppendLine(sb.ToString());
                }
            }
            CloseHandle(dev);
            Console.WriteLine("reports=" + reports);
            foreach (var kv in lengths) Console.WriteLine("id=0x" + (kv.Key >> 8).ToString("X2") + " len=" + (kv.Key & 0xFF) + " n=" + kv.Value);
            Console.WriteLine("--- odd reports ---");
            Console.Write(log.ToString());
            return 0;
        }
    }
}
