using System;
using System.Runtime.InteropServices;

namespace RetroTool
{
    /// <summary>诊断 DualSense HID 接口：列出路径、usage、输出报告长度，并尝试发送切换扬声器报告。</summary>
    internal static class DualSenseHidProbe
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

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDP_CAPS
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
        }

        [DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] private static extern bool HidD_GetAttributes(IntPtr h, ref HIDD_ATTRIBUTES a);
        [DllImport("hid.dll")] private static extern bool HidD_GetPreparsedData(IntPtr h, out IntPtr data);
        [DllImport("hid.dll")] private static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")] private static extern int HidP_GetCaps(IntPtr data, ref HIDP_CAPS caps);
        [DllImport("hid.dll")] private static extern bool HidD_SetOutputReport(IntPtr h, byte[] buf, int len);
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

        private static void Main()
        {
            Guid guid;
            HidD_GetHidGuid(out guid);
            IntPtr set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, 2 | 0x10);
            if (set == new IntPtr(-1))
            {
                Console.WriteLine("SetupDiGetClassDevs failed " + Marshal.GetLastWin32Error());
                return;
            }
            SP_DEVICE_INTERFACE_DATA did = new SP_DEVICE_INTERFACE_DATA();
            did.cbSize = Marshal.SizeOf(did);
            for (uint i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref did); i++)
            {
                uint required;
                SetupDiGetDeviceInterfaceDetail(set, ref did, IntPtr.Zero, 0, out required, IntPtr.Zero);
                    if (required == 0)
                {
                    Console.WriteLine("detail size failed " + Marshal.GetLastWin32Error());
                    continue;
                }
                IntPtr buf = Marshal.AllocHGlobal((int)required);
                try
                {
                    Marshal.WriteInt32(buf, 8);
                    if (!SetupDiGetDeviceInterfaceDetail(set, ref did, buf, required, out required, IntPtr.Zero))
                    {
                        Console.WriteLine("detail failed " + Marshal.GetLastWin32Error());
                        continue;
                    }
                    string path = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                    IntPtr h = CreateFile(path, 0x40000000, 1 | 2, IntPtr.Zero, 3, 0, IntPtr.Zero);
                    if (h == new IntPtr(-1))
                    {
                        Console.WriteLine("open failed " + Marshal.GetLastWin32Error() + " " + path);
                        continue;
                    }
                    try
                    {
                        HIDD_ATTRIBUTES attr = new HIDD_ATTRIBUTES();
                        attr.Size = Marshal.SizeOf(attr);
                        HidD_GetAttributes(h, ref attr);
                        HIDP_CAPS caps = new HIDP_CAPS();
                        IntPtr pp;
                        if (HidD_GetPreparsedData(h, out pp))
                        {
                            HidP_GetCaps(pp, ref caps);
                            HidD_FreePreparsedData(pp);
                        }
                        Console.WriteLine("DEV vid=" + attr.VendorID.ToString("X4") + " pid=" + attr.ProductID.ToString("X4") +
                            " usage=" + caps.UsagePage.ToString("X4") + ":" + caps.Usage.ToString("X4") +
                            " out=" + caps.OutputReportByteLength + "  " + path);
                        if (attr.VendorID != 0x054C) continue;
                        byte[] rep = new byte[63];
                        rep[0] = 0x02;
                        rep[1] = 0x80 | 0x20;
                        rep[2] = 0x02;
                        rep[6] = 0x64;
                        rep[8] = 0x30;
                        uint written;
                        bool ok = WriteFile(h, rep, (uint)rep.Length, out written, IntPtr.Zero);
                        Console.WriteLine("  WriteFile=" + ok + " written=" + written + " err=" + Marshal.GetLastWin32Error());
                        byte[] rep2 = new byte[64];
                        Array.Copy(rep, rep2, 63);
                        bool ok2 = HidD_SetOutputReport(h, rep2, 64);
                        Console.WriteLine("  SetOutputReport=" + ok2 + " err=" + Marshal.GetLastWin32Error());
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
            SetupDiDestroyDeviceInfoList(set);
        }
    }
}
