using System;
using System.Runtime.InteropServices;

namespace RetroTool
{
    /// <summary>
    /// 手柄的连接方式（有线/蓝牙）检测。
    ///
    /// 为什么要它：DualSense 的“切到内置扬声器”是 **USB 专用 HID 输出报告（report id 0x02）**；
    /// 蓝牙下输出报告是另一套（report id 0x31，长度和字段偏移都不同），照 USB 发过去只会失败
    /// （`notes\controller-audio.log` 里会写 "WriteFile 失败"）。而且蓝牙下的音频端点是
    /// 耳机式窄带端点，延迟比有线大得多——这是"无线手柄手感差"的一个真实来源，需要明确告知用户。
    ///
    /// 判定依据（Windows HID 设备接口路径）：
    ///   USB  → `\\?\hid#vid_054c&amp;pid_0ce6&amp;mi_03#...`
    ///   蓝牙 → `\\?\hid#{00001124-0000-1000-8000-00805f9b34fb}_vid&amp;0002054c_pid&amp;0ce6#...`
    ///          （00001124-... 是蓝牙 HID 服务的 UUID）
    /// </summary>
    internal static class GamepadTransport
    {
        public enum Kind
        {
            Unknown = 0,
            Usb = 1,
            Bluetooth = 2,
        }

        public struct Info
        {
            public Kind Kind;
            public ushort VendorId;
            public ushort ProductId;
            public string Path;
            public string Product;
        }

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

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct HIDD_DEVICE_STRING
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Buffer;
        }

        [DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] private static extern bool HidD_GetAttributes(IntPtr h, ref HIDD_ATTRIBUTES a);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)]
        private static extern bool HidD_GetProductString(IntPtr h, [MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder buf, uint len);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid g, string enumerator, IntPtr hwnd, uint flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid g, uint index, ref SP_DEVICE_INTERFACE_DATA data);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, uint size, out uint required, IntPtr devInfo);
        [DllImport("setupapi.dll")] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr templ);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);

        private const uint DIGCF_PRESENT = 2;
        private const uint DIGCF_DEVICEINTERFACE = 0x10;
        private const uint GENERIC_READ = 0x80000000;
        private const uint FILE_SHARE_READ = 1;
        private const uint FILE_SHARE_WRITE = 2;
        private const uint OPEN_EXISTING = 3;

        /// <summary>枚举 Sony 手柄的 HID 接口，返回第一个能认得出来的连接方式。</summary>
        public static Info Detect()
        {
            Info result = new Info();
            result.Kind = Kind.Unknown;
            Guid guid;
            HidD_GetHidGuid(out guid);
            IntPtr set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (set == new IntPtr(-1)) return result;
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
                        IntPtr h = CreateFile(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                        if (h == new IntPtr(-1)) continue;
                        try
                        {
                            HIDD_ATTRIBUTES attr = new HIDD_ATTRIBUTES();
                            attr.Size = Marshal.SizeOf(attr);
                            if (!HidD_GetAttributes(h, ref attr)) continue;
                            if (attr.VendorID != 0x054C) continue;
                            /* 054C:0CE6 = DualSense；0DF2 = DualSense Edge；
                               05C4 = DualShock 4；09CC = DualShock 4 v2 */
                            bool sonyPad = attr.ProductID == 0x0CE6 || attr.ProductID == 0x0DF2 ||
                                attr.ProductID == 0x05C4 || attr.ProductID == 0x09CC;
                            if (!sonyPad) continue;
                            /* 只要真正的控制接口（带 vid_/pid_ 的那条），跳过别的子接口 */
                            result.VendorId = attr.VendorID;
                            result.ProductId = attr.ProductID;
                            result.Path = path;
                            try
                            {
                                System.Text.StringBuilder sb = new System.Text.StringBuilder(128);
                                if (HidD_GetProductString(h, sb, 128)) result.Product = sb.ToString();
                            }
                            catch { }
                            result.Kind = path.IndexOf("00001124", StringComparison.OrdinalIgnoreCase) >= 0
                                ? Kind.Bluetooth
                                : Kind.Usb;
                            return result;
                        }
                        finally { CloseHandle(h); }
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(set);
            }
            return result;
        }

        public static string Describe(Kind kind)
        {
            if (kind == Kind.Usb) return "有线(USB)";
            if (kind == Kind.Bluetooth) return "蓝牙";
            return "未知";
        }
    }
}
