using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Concentus;
using Concentus.Enums;

namespace RetroTool
{
    /// <summary>
    /// DualSense 蓝牙扬声器测试：直接往 HID 发 0x36 媒体报告（3kHz 触觉 + 10ms Opus 一帧），
    /// 验证"蓝牙下 PC 也能推手柄喇叭"这条链路。
    ///
    /// 协议来源（2026-12 查证）：
    ///   - 报告 0x36，398 字节：子包 0x11 头(7B) / 0x10 状态(63B) / 0x12 线圈(64B) / 0x13 Opus(200B)，
    ///     末尾 4 字节是 CRC-32（先喂一个 0xA2，再喂报告前 394 字节）
    ///   - Opus：48kHz 立体声，10ms/帧（480 样本），CBR 160kbps
    ///   - 每 512 帧一个报告（约 10.67ms）
    /// 参考：punktfunk 的 pad_bt.rs、dualsense-bridge、DS5Dongle。
    ///
    /// 用法：PadSpeakerTest.exe [秒数] [tone|silence]
    /// </summary>
    internal static class PadSpeakerTest
    {
        private const int ReportLen = 398;
        private const int OpusBytes = 200;
        private const int BlockFrames = 512;      // 每报告对应 512 个 48k 帧
        private const int SpeakerFrames = 480;    // 手柄每报告播放 480 帧 Opus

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
        private static extern bool WriteFile(IntPtr h, byte[] buf, uint count, out uint written, IntPtr ov);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
        [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint ms);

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

        /// <summary>蓝牙输出报告 CRC：先喂事务头 0xA2，再喂报告（不含末尾 4 字节 CRC）。</summary>
        private static uint BtCrc(byte[] report, int len)
        {
            uint crc = 0xFFFFFFFFu;
            crc = (crc >> 8) ^ CrcTable[(crc ^ 0xA2u) & 0xFF];
            for (int i = 0; i < len; i++) crc = (crc >> 8) ^ CrcTable[(crc ^ report[i]) & 0xFF];
            return crc ^ 0xFFFFFFFFu;
        }

        private static IntPtr OpenPad(out string path, out bool bluetooth)
        {
            path = null;
            bluetooth = false;
            Guid guid;
            HidD_GetHidGuid(out guid);
            IntPtr set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, 0x02 | 0x10);
            if (set == new IntPtr(-1)) return IntPtr.Zero;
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
                        if (string.IsNullOrEmpty(p)) continue;
                        IntPtr h = CreateFile(p, 0x40000000 /*GENERIC_WRITE*/, 1 | 2, IntPtr.Zero, 3, 0, IntPtr.Zero);
                        if (h == new IntPtr(-1)) continue;
                        HIDD_ATTRIBUTES attr = new HIDD_ATTRIBUTES();
                        attr.Size = Marshal.SizeOf(attr);
                        if (!HidD_GetAttributes(h, ref attr)) { CloseHandle(h); continue; }
                        if (attr.VendorID == 0x054C && (attr.ProductID == 0x0CE6 || attr.ProductID == 0x0DF2))
                        {
                            path = p;
                            bluetooth = p.IndexOf("00001124", StringComparison.OrdinalIgnoreCase) >= 0;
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

        [STAThread]
        private static int Main(string[] args)
        {
            int secs = 6;
            if (args.Length > 0) int.TryParse(args[0], out secs);
            bool tone = !(args.Length > 1 && args[1].Equals("silence", StringComparison.OrdinalIgnoreCase));

            string path;
            bool bt;
            IntPtr dev = OpenPad(out path, out bt);
            if (dev == IntPtr.Zero) { Console.WriteLine("没找到可写的 DualSense HID 接口"); return 1; }
            Console.WriteLine("hid=" + path);
            Console.WriteLine("连接=" + (bt ? "蓝牙" : "有线") + "  模式=" + (tone ? "440Hz 正弦（应该能听到）" : "静音"));

            /* 扩展报告模式（音频报告的前置条件） */
            byte[] feature = new byte[64];
            feature[0] = 0x05;
            bool woke = HidD_GetFeature(dev, feature, 64);
            Console.WriteLine("feature 0x05 唤醒=" + woke);
            timeBeginPeriod(1);

            /* 必须用 CELT-only（RESTRICTED_LOWDELAY）：手柄里的 Opus 解码器是嵌入式低延迟实现，
               用 AUDIO/VOIP 会编成 SILK/hybrid，手柄解不出来 → 只有功放开启的"咔哒"声（实测）。 */
            IOpusEncoder enc = OpusCodecFactory.CreateEncoder(48000, 2, OpusApplication.OPUS_APPLICATION_RESTRICTED_LOWDELAY);
            enc.Bitrate = 160000;
            enc.UseVBR = false;
            enc.Complexity = 0;

            byte[] report = new byte[ReportLen];
            byte[] opus = new byte[OpusBytes];
            short[] pcm512 = new short[BlockFrames * 2];
            short[] pcm480 = new short[SpeakerFrames * 2];
            byte seq = 0, counter = 0;
            long sent = 0, failed = 0;
            double maxEncodeMs = 0, maxWriteMs = 0;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            double phase = 0;
            double nextAt = 0;

            while (sw.Elapsed.TotalSeconds < secs)
            {
                /* 生成 512 帧立体声 48k（正弦或静音），再按 16:15 重采样成 480 帧 */
                for (int i = 0; i < BlockFrames; i++)
                {
                    short v = 0;
                    if (tone)
                    {
                        v = (short)(Math.Sin(phase) * 0.18 * 32767);
                        phase += 2 * Math.PI * 440.0 / 48000.0;
                        if (phase > 2 * Math.PI) phase -= 2 * Math.PI;
                    }
                    pcm512[i * 2] = v;
                    pcm512[i * 2 + 1] = v;
                }
                for (int j = 0; j < SpeakerFrames; j++)
                {
                    double pos = (double)j * BlockFrames / SpeakerFrames;
                    int i0 = (int)pos;
                    double frac = pos - i0;
                    int i1 = Math.Min(i0 + 1, BlockFrames - 1);
                    pcm480[j * 2] = (short)(pcm512[i0 * 2] * (1 - frac) + pcm512[i1 * 2] * frac);
                    pcm480[j * 2 + 1] = (short)(pcm512[i0 * 2 + 1] * (1 - frac) + pcm512[i1 * 2 + 1] * frac);
                }

                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                int len = enc.Encode(new ReadOnlySpan<short>(pcm480), SpeakerFrames, new Span<byte>(opus), OpusBytes);
                double encMs = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                if (encMs > maxEncodeMs) maxEncodeMs = encMs;

                /* 组 0x36 报告 */
                Array.Clear(report, 0, ReportLen);
                report[0] = 0x36;
                report[1] = (byte)((seq & 0x0F) << 4);
                seq = (byte)((seq + 1) & 0x0F);
                byte[] header = { 0xFE, 0x60, 0x60, 0x60, 0x60, 0x60, counter };
                counter = (byte)(counter + 1);
                int at = 2;
                at = SubPacket(report, at, 0x11, header);
                /* 状态块 = 手柄输出的 common 块（63 字节）。这里的音频字段是必须的：
                   手柄默认音频通路是"耳机"、音量可能为 0，不显式设置就听不到内置喇叭。
                   valid_flag0: bit5=扬声器音量使能(0x20)、bit7=音频控制使能(0x80)
                   [5]=扬声器音量, [7]=audio_flags（0x30 = 右声道送内置扬声器）, [9]=0 清静音 */
                byte[] state = new byte[63];
                state[0] = 0x20 | 0x80;
                state[5] = 0xFF;
                state[7] = 0x30;
                state[9] = 0x00;
                at = SubPacket(report, at, 0x10, state);
                at = SubPacket(report, at, 0x12, new byte[64]);              // 线圈样本：0
                byte[] opusBlock = new byte[OpusBytes];
                Array.Copy(opus, opusBlock, Math.Min(len, OpusBytes));
                at = SubPacket(report, at, 0x13, opusBlock);
                uint crc = BtCrc(report, ReportLen - 4);
                report[ReportLen - 4] = (byte)(crc & 0xFF);
                report[ReportLen - 3] = (byte)((crc >> 8) & 0xFF);
                report[ReportLen - 2] = (byte)((crc >> 16) & 0xFF);
                report[ReportLen - 1] = (byte)((crc >> 24) & 0xFF);

                long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
                uint written;
                bool ok = WriteFile(dev, report, ReportLen, out written, IntPtr.Zero);
                double wrMs = (System.Diagnostics.Stopwatch.GetTimestamp() - t1) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                if (wrMs > maxWriteMs) maxWriteMs = wrMs;
                if (ok) sent++; else failed++;
                if (sent + failed <= 3 || !ok)
                {
                    Console.WriteLine(string.Format("  #{0} write={1} written={2} err={3} opusLen={4} enc={5:0.00}ms wr={6:0.00}ms",
                        sent + failed, ok ? "ok" : "FAIL", written, ok ? 0 : Marshal.GetLastWin32Error(), len, encMs, wrMs));
                }

                /* 每 ~10.67ms 一个报告 */
                nextAt += 1000.0 * BlockFrames / 48000.0;
                double now = sw.Elapsed.TotalMilliseconds;
                double wait = nextAt - now;
                if (wait > 0.5) System.Threading.Thread.Sleep((int)wait);
                else if (wait < -20) nextAt = now;   // 落后太多就重新对齐，别追帧
            }

            timeEndPeriod(1);
            CloseHandle(dev);
            Console.WriteLine(string.Format("完成：发送 {0} 个报告，失败 {1}，约 {2:0.0}/秒，Opus 编码最大 {3:0.00}ms，写入最大 {4:0.00}ms",
                sent, failed, sent / Math.Max(0.001, secs), maxEncodeMs, maxWriteMs));
            return failed == 0 ? 0 : 2;
        }

        private static int SubPacket(byte[] r, int at, byte id, byte[] body)
        {
            r[at] = (byte)(0x80 | id);
            r[at + 1] = (byte)body.Length;
            Array.Copy(body, 0, r, at + 2, body.Length);
            return at + 2 + body.Length;
        }
    }
}
