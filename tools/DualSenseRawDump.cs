using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace RetroTool
{
    /// <summary>
    /// DualSense 原始 HID 输入报告 dump：用来在**蓝牙**下把触摸板/六轴的字节偏移对齐。
    ///
    /// 背景：蓝牙下 SDL 报告 touchpads=0/accel=0/gyro=0（通用 HID 驱动，没有扩展报告能力），
    /// 所以前端拿不到触摸和六轴。绕开 SDL 直接读 HID 是唯一的路，但报告布局要先用真实数据对齐。
    ///
    /// 用法：DualSenseRawDump.exe [秒数]
    ///   运行期间请：① 按住触摸板并划一下 ② 把手柄前后左右倾斜 ③ 推一下左右摇杆
    /// 输出：每个字节的最小/最大值（"会变的字节"一目了然）+ 前几个完整报告。
    /// </summary>
    internal static class DualSenseRawDump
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
        [DllImport("hid.dll")] private static extern bool HidD_GetFeature(IntPtr h, byte[] buf, uint len);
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

        [STAThread]
        private static int Main(string[] args)
        {
            int secs = 20;
            if (args.Length > 0) int.TryParse(args[0], out secs);

            Guid guid;
            HidD_GetHidGuid(out guid);
            IntPtr set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, 0x02 | 0x10);
            if (set == new IntPtr(-1)) { Console.WriteLine("枚举失败"); return 1; }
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
            if (dev == IntPtr.Zero) { Console.WriteLine("没找到 DualSense HID 接口"); return 2; }

            Console.WriteLine("hid=" + chosen);
            Console.WriteLine("连接方式=" + (chosen.IndexOf("00001124", StringComparison.OrdinalIgnoreCase) >= 0 ? "蓝牙" : "有线"));
            /* 关键：蓝牙 DualSense 默认只发 0x01 兼容报告（触摸/六轴全 0）。
               读一次 feature report 0x05（标定数据）后，手柄才会切到 0x31 扩展报告。 */
            byte[] feature = new byte[64];
            feature[0] = 0x05;
            bool featureOk = false;
            try { featureOk = HidD_GetFeature(dev, feature, 64); } catch { }
            Console.WriteLine("feature 0x05 读取=" + (featureOk ? "成功" : "失败"));
            if (featureOk)
            {
                System.Text.StringBuilder fb = new System.Text.StringBuilder("  feature 前 16 字节:");
                for (int i = 0; i < 16; i++) fb.Append(' ').Append(feature[i].ToString("X2"));
                Console.WriteLine(fb.ToString());
            }
            Console.WriteLine("开始采集 " + secs + " 秒：请按住触摸板划一下 + 前后左右倾斜手柄 + 推摇杆");

            byte[] rbuf = new byte[128];
            int read;
            List<byte[]> keep = new List<byte[]>();
            int[] minV = new int[80];
            int[] maxV = new int[80];
            for (int i = 0; i < minV.Length; i++) { minV[i] = 255; maxV[i] = 0; }
            int reports = 0;
            DateTime end = DateTime.Now.AddSeconds(secs);
            while (DateTime.Now < end)
            {
                if (!ReadFile(dev, rbuf, rbuf.Length, out read, IntPtr.Zero)) break;
                if (read <= 0) continue;
                reports++;
                if (keep.Count < 4)
                {
                    byte[] copy = new byte[read];
                    Buffer.BlockCopy(rbuf, 0, copy, 0, read);
                    keep.Add(copy);
                }
                for (int i = 0; i < read && i < minV.Length; i++)
                {
                    if (rbuf[i] < minV[i]) minV[i] = rbuf[i];
                    if (rbuf[i] > maxV[i]) maxV[i] = rbuf[i];
                }
            }
            CloseHandle(dev);

            Console.WriteLine("reports=" + reports);
            foreach (byte[] r in keep)
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("report id=0x").Append(r[0].ToString("X2")).Append(" len=").Append(r.Length).Append(" :");
                for (int i = 0; i < r.Length && i < 48; i++) sb.Append(' ').Append(r[i].ToString("X2"));
                Console.WriteLine(sb.ToString());
            }
            StringBuilder vary = new StringBuilder("会变的字节: ");
            for (int i = 0; i < minV.Length; i++)
            {
                if (minV[i] != 255 && maxV[i] - minV[i] >= 8)
                    vary.Append(i).Append("[").Append(minV[i]).Append("-").Append(maxV[i]).Append("] ");
            }
            Console.WriteLine(vary.ToString());
            Console.WriteLine("把以上输出发回给我，我据此对齐触摸板/六轴字段。");
            return 0;
        }
    }
}
