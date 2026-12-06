using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// DualSense/DS4 HID 报告率探针：直接打开 HID 设备读输入报告，量"手柄→电脑"这一段的最小粒度。
    ///
    /// 用途：输入延迟预算的第一段。蓝牙/有线下的报告间隔不同（有线 DualSense 约 250Hz=4ms，
    /// 蓝牙常见 125Hz=8ms），这一段的**平均延迟 ≈ 报告间隔 / 2**，是我们改代码也压不掉的部分。
    /// 只读不写，不抢游戏（HID 读共享），可与 RetroTool 同时跑。
    ///
    /// 用法：HidRateProbe.exe [秒数]
    /// </summary>
    internal static class HidRateProbe
    {
        private const uint GENERIC_READ = 0x80000000;
        private const uint FILE_SHARE_READ = 1;
        private const uint FILE_SHARE_WRITE = 2;
        private const uint OPEN_EXISTING = 3;
        private const uint FILE_FLAG_OVERLAPPED = 0x40000000;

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

        [DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid guid);
        [DllImport("hid.dll")] private static extern bool HidD_GetAttributes(IntPtr h, ref HIDD_ATTRIBUTES attr);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid guid, IntPtr enumerator, IntPtr hwnd, uint flags);
        [DllImport("setupapi.dll")]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid guid, uint index, ref SP_DEVICE_INTERFACE_DATA data);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, int size, out int needed, IntPtr info);
        [DllImport("setupapi.dll")] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sec, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadFile(IntPtr h, byte[] buf, int toRead, out int read, IntPtr overlapped);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] private static extern uint GetLastError();

        private const uint DIGCF_PRESENT = 0x02;
        private const uint DIGCF_DEVICEINTERFACE = 0x10;

        [STAThread]
        private static int Main(string[] args)
        {
            double secs = 3;
            if (args.Length > 0) double.TryParse(args[0], out secs);
            Guid hidGuid;
            HidD_GetHidGuid(out hidGuid);
            IntPtr set = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (set == new IntPtr(-1)) { Console.WriteLine("SetupDiGetClassDevs failed"); return 1; }
            int found = 0;
            try
            {
                SP_DEVICE_INTERFACE_DATA did = new SP_DEVICE_INTERFACE_DATA();
                did.cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));
                for (uint i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hidGuid, i, ref did); i++)
                {
                    int needed = 0;
                    SetupDiGetDeviceInterfaceDetail(set, ref did, IntPtr.Zero, 0, out needed, IntPtr.Zero);
                    if (needed <= 0) continue;
                    IntPtr detail = Marshal.AllocHGlobal(needed);
                    try
                    {
                        /* cbSize 在 64 位下是 8（含 4 字节对齐） */
                        Marshal.WriteInt32(detail, 8);
                        if (!SetupDiGetDeviceInterfaceDetail(set, ref did, detail, needed, out needed, IntPtr.Zero)) continue;
                        string path = Marshal.PtrToStringUni(IntPtr.Add(detail, 4));
                        IntPtr h = CreateFile(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                        if (h == new IntPtr(-1)) continue;
                        try
                        {
                            HIDD_ATTRIBUTES attr = new HIDD_ATTRIBUTES();
                            attr.Size = Marshal.SizeOf(typeof(HIDD_ATTRIBUTES));
                            if (!HidD_GetAttributes(h, ref attr)) continue;
                            /* 054C = Sony */
                            if (attr.VendorID != 0x054C) continue;
                            found++;
                            Console.WriteLine(string.Format("Sony HID vid=0x{0:X4} pid=0x{1:X4}", attr.VendorID, attr.ProductID));
                            Console.WriteLine("  path=" + path);
                            bool bt = path.IndexOf("00001124", StringComparison.OrdinalIgnoreCase) >= 0;
                            Console.WriteLine("  连接方式=" + (bt ? "蓝牙（BT HID 服务）" : "有线（USB）"));
                            byte[] buf = new byte[128];
                            int n = 0;
                            /* 先丢弃前面几个包（可能是握手/配置包） */
                            for (int k = 0; k < 5; k++) { if (!ReadFile(h, buf, buf.Length, out n, IntPtr.Zero)) break; }
                            List<double> gaps = new List<double>();
                            long last = 0;
                            long end = StopwatchTicks() + (long)(secs * System.Diagnostics.Stopwatch.Frequency);
                            int packets = 0;
                            while (StopwatchTicks() < end)
                            {
                                if (!ReadFile(h, buf, buf.Length, out n, IntPtr.Zero)) break;
                                long now = StopwatchTicks();
                                if (n <= 0) continue;
                                packets++;
                                if (last != 0) gaps.Add((now - last) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                                last = now;
                            }
                            if (gaps.Count > 0)
                            {
                                gaps.Sort();
                                double sum = 0;
                                foreach (double g in gaps) sum += g;
                                Console.WriteLine(string.Format("  reports={0} in {1}s = {2:0.0} 次/秒, 间隔 median={3:0.00}ms avg={4:0.00}ms min={5:0.00}ms max={6:0.00}ms",
                                    packets, secs, packets / secs, gaps[gaps.Count / 2], sum / gaps.Count, gaps[0], gaps[gaps.Count - 1]));
                                Console.WriteLine(string.Format("  → 手柄→电脑 这一段的平均延迟 ≈ 间隔/2 = {0:0.0}ms", gaps[gaps.Count / 2] / 2));
                            }
                            else Console.WriteLine("  收不到输入报告（可能被独占占用）");
                        }
                        finally { CloseHandle(h); }
                    }
                    finally { Marshal.FreeHGlobal(detail); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            if (found == 0) Console.WriteLine("没找到 Sony HID 手柄");
            return 0;
        }

        private static long StopwatchTicks()
        {
            return System.Diagnostics.Stopwatch.GetTimestamp();
        }
    }
}
