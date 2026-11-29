using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace RetroTool
{
    /// <summary>
    /// 高精度排帧等待。Windows 的 Thread.Sleep 精度只有 ~1ms，而且在本进程里实测
    /// Sleep(14) 偶尔会睡成 ~29ms（每秒约 8 次）——每次就是“一帧停两帧的时间”的卡顿。
    /// 这里用 CreateWaitableTimerExW(CREATE_WAITABLE_TIMER_HIGH_RESOLUTION)（Win10 1803+），
    /// 唤醒精度 ~0.5ms；系统不支持时退回 Sleep。只在等待 &gt;1ms 时用定时器，几乎不占 CPU。
    /// </summary>
    internal static class FrameClock
    {
        private const uint CREATE_WAITABLE_TIMER_HIGH_RESOLUTION = 0x00000002;
        private const uint TIMER_ALL_ACCESS = 0x1F0003;
        private const uint SYNCHRONIZE = 0x00100000;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateWaitableTimerExW(IntPtr attrs, string name, uint flags, uint access);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetWaitableTimer(IntPtr handle, ref long dueTime, int period,
            IntPtr completion, IntPtr arg, bool resume);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

        private static IntPtr _timer = IntPtr.Zero;
        private static bool _tried;

        [DllImport("winmm.dll")]
        private static extern uint timeBeginPeriod(uint milliseconds);

        static FrameClock()
        {
            /* 高精度等待定时器不可用时，系统定时器分辨率默认 15.6 ms：
               Flycast 每帧要等 ~2 ms 会被睡成 ~15 ms，60fps 直接掉到 30fps。
               把进程定时器精度提到 1 ms，退化的普通定时器也能等准。 */
            try { timeBeginPeriod(1); } catch { }
        }

        private static IntPtr GetTimer()
        {
            if (_timer != IntPtr.Zero) return _timer;
            if (_tried) return IntPtr.Zero;
            _tried = true;
            try
            {
                _timer = CreateWaitableTimerExW(IntPtr.Zero, null, CREATE_WAITABLE_TIMER_HIGH_RESOLUTION,
                    TIMER_ALL_ACCESS);
                if (_timer == IntPtr.Zero)
                {
                    _timer = CreateWaitableTimerExW(IntPtr.Zero, null, 0, TIMER_ALL_ACCESS);
                }
            }
            catch
            {
                _timer = IntPtr.Zero;
            }
            return _timer;
        }

        /// <summary>等到 stopwatch 的 targetMs 时刻（绝对毫秒）。</summary>
        public static void WaitUntil(Stopwatch sw, double targetMs)
        {
            for (;;)
            {
                double remain = targetMs - sw.Elapsed.TotalMilliseconds;
                if (remain <= 0.2) return;

                if (remain > 40.0)
                {
                    // 落后很多（换 ROM/暂停恢复）：先粗睡，剩下用定时器收尾。
                    System.Threading.Thread.Sleep((int)(remain - 30.0));
                    continue;
                }

                IntPtr h = GetTimer();
                if (h == IntPtr.Zero)
                {
                    if (remain > 1.0) System.Threading.Thread.Sleep((int)(remain - 1.0));
                    System.Threading.Thread.SpinWait(200);
                    continue;
                }

                long due = -(long)(remain * 10000.0);   // 负数 = 相对时间，单位 100ns
                if (!SetWaitableTimer(h, ref due, 0, IntPtr.Zero, IntPtr.Zero, false))
                {
                    if (remain > 1.0) System.Threading.Thread.Sleep((int)(remain - 1.0));
                    System.Threading.Thread.SpinWait(200);
                    continue;
                }

                WaitForSingleObject(h, 0xFFFFFFFF);
            }
        }
    }
}
