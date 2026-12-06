using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace RetroTool
{
    /// <summary>
    /// 直接读 DualSense 的 HID 输入报告取电量（SDL 在蓝牙下报 UNKNOWN，所以走原始 HID）。
    /// 协议（Linux hid-playstation 与多个开源实现一致）：
    ///   输入报告（0x01 精简 / 0x31 扩展）第 **53** 字节低 4 位 = 电量 0..10（×10 即百分比），
    ///   第 **54** 字节低 4 位 = 充电状态：0 放电、1 充电中、2 已充满、10 未充电…
    /// </summary>
    internal static class PadBatteryHid
    {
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

        private static string StatusName(int s)
        {
            switch (s)
            {
                case 0: return "放电中";
                case 1: return "充电中";
                case 2: return "已充满";
                case 10: return "未充电";
                default: return "状态" + s;
            }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            int secs = 4;
            if (args.Length > 0) int.TryParse(args[0], out secs);
            string path;
            IntPtr dev = OpenPadRead(out path);
            if (dev == IntPtr.Zero) { Console.WriteLine("没找到可读的 DualSense HID"); return 1; }
            Console.WriteLine("hid=" + path);
            /* 先唤醒扩展报告（蓝牙必须；否则可能只收到 0x01） */
            byte[] feature = new byte[64];
            feature[0] = 0x05;
            try { HidD_GetFeature(dev, feature, 64); } catch { }

            byte[] buf = new byte[256];
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int seen = 0;
            while (sw.Elapsed.TotalSeconds < secs)
            {
                uint read;
                if (!ReadFile(dev, buf, 256, out read, IntPtr.Zero) || read == 0)
                {
                    Thread.Sleep(5);
                    continue;
                }
                if (seen++ > 400) continue;
                int level = buf[53] & 0x0F;
                int status = buf[54] & 0x0F;
                if (seen == 2)
                {
                    /* 整包 dump：定位电量字节到底在哪 */
                    var sb = new System.Text.StringBuilder();
                    for (int i = 0; i < (int)read; i++)
                    {
                        if (i % 16 == 0) sb.Append(Environment.NewLine).Append(i.ToString("X2")).Append(": ");
                        sb.Append(buf[i].ToString("X2")).Append(' ');
                    }
                    Console.WriteLine("整包(" + read + " 字节):" + sb);
                }
                if (seen <= 3 || seen % 60 == 0)
                {
                    Console.WriteLine(string.Format("  #{0} len={1} id=0x{2:X2} 电量={3}0% 状态={4}（byte53=0x{5:X2} byte54=0x{6:X2}）",
                        seen, read, buf[0], level, StatusName(status), buf[53], buf[54]));
                }
            }
            CloseHandle(dev);
            Console.WriteLine("收到报告 " + seen + " 个");
            return 0;
        }
    }
}
