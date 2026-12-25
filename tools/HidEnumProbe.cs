using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// 列出 DualSense 的全部 HID 顶层集合（usage page / usage / 报告长度），
    /// 并从“游戏手柄”接口（usagePage=1 usage=5）读 3 秒原始报告，
    /// 用于区分 SDL 读的是哪个接口、乱码报告来自哪个接口。
    /// </summary>
    internal static class HidEnumProbe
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

        private static ushort U16(byte[] b, int off) { return (ushort)(b[off] | (b[off + 1] << 8)); }

        private static int Main(string[] args)
        {
            Guid guid;
            HidD_GetHidGuid(out guid);
            IntPtr set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, 0x02 | 0x10);
            var paths = new List<string>();
            var usages = new List<string>();
            var caps = new List<byte[]>();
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
                        IntPtr h = CreateFile(path, 0, 1 | 2, IntPtr.Zero, 3, 0, IntPtr.Zero);
                        if (h == new IntPtr(-1)) continue;
                        HIDD_ATTRIBUTES attr = new HIDD_ATTRIBUTES();
                        attr.Size = Marshal.SizeOf(attr);
                        bool ok = HidD_GetAttributes(h, ref attr);
                        if (ok && attr.VendorID == 0x054C && (attr.ProductID == 0x0CE6 || attr.ProductID == 0x0DF2))
                        {
                            byte[] c = new byte[1024];
                            IntPtr pp;
                            if (HidD_GetPreparsedData(h, out pp))
                            {
                                if (HidP_GetCaps(pp, c) == 0x00110000) // HIDP_STATUS_SUCCESS
                                {
                                    paths.Add(path);
                                    usages.Add("usagePage=" + U16(c, 2) + " usage=" + U16(c, 0) +
                                               " inLen=" + U16(c, 4) + " outLen=" + U16(c, 6) + " featLen=" + U16(c, 8));
                                    caps.Add(c);
                                }
                                else usages.Add("caps failed");
                                HidD_FreePreparsedData(pp);
                            }
                        }
                        CloseHandle(h);
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }

            for (int i = 0; i < paths.Count; i++)
            {
                Console.WriteLine("[" + i + "] " + usages[i]);
                Console.WriteLine("    " + paths[i]);
            }

            /* 从 usagePage=1 usage=5（游戏手柄）读 3 秒 */
            for (int i = 0; i < paths.Count; i++)
            {
                if (!usages[i].Contains("usagePage=1 usage=5")) continue;
                Console.WriteLine("=== reading gamepad interface [" + i + "] 3s ===");
                IntPtr h = CreateFile(paths[i], 0x80000000, 1 | 2, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (h == new IntPtr(-1)) { Console.WriteLine("open failed"); continue; }
                byte[] buf = new byte[256];
                int read;
                int n = 0, bad = 0;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (sw.Elapsed.TotalSeconds < 3.0)
                {
                    if (!ReadFile(h, buf, buf.Length, out read, IntPtr.Zero)) break;
                    if (read <= 0) continue;
                    n++;
                    /* 判定“乱码报告”：byte2..9 与已知固定值 80 7A 82 7D 00 00 01 08 不同 */
                    bool abnormal = read >= 10 &&
                        !(buf[2] == 0x80 && buf[3] == 0x7A && buf[4] == 0x82 && buf[5] == 0x7D &&
                          buf[6] == 0x00 && buf[7] == 0x00 && buf[8] == 0x01 && buf[9] == 0x08);
                    if (abnormal)
                    {
                        bad++;
                        if (bad <= 8)
                        {
                            var sb = new StringBuilder();
                            sb.Append(sw.ElapsedMilliseconds).Append("ms id=0x").Append(buf[0].ToString("X2")).Append(" len=").Append(read).Append(" :");
                            for (int k = 0; k < read && k < 40; k++) sb.Append(' ').Append(buf[k].ToString("X2"));
                            Console.WriteLine(sb.ToString());
                        }
                    }
                }
                CloseHandle(h);
                Console.WriteLine("reports=" + n + " abnormal=" + bad);
            }
            return 0;
        }
    }
}
