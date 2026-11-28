using System;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Threading;

namespace RetroTool
{
    /// <summary>
    /// NDS 联机的帧同步（本机两个进程之间）。
    ///
    /// 为什么需要它：melonDS DS 在“等对端无线包”时会阻塞最多 25ms（核心里的
    /// RECV_TIMEOUT_MS）。两个实例各按自己的墙钟跑帧，对端的包什么时候到是随机的，
    /// 于是核心经常空等 25ms，玩家看到的就是卡顿、音乐断续。
    ///
    /// 做法：两边每帧结束后把“已完成到第几帧”写进命名共享内存，然后等对端追上同一帧
    /// 再开始下一帧。这样对端上一帧发出的无线包，在本地开始下一帧前就已经在 socket 队列里，
    /// 核心几乎不用等；代价是联机时两边锁在同一帧上（RetroArch netplay 也是这么做的）。
    ///
    /// 安全性：对端 250ms 没追上就放弃这一帧（计数、记录最大等待）；长时间追不上或对端
    /// 已离开就自动关掉同步，避免单人卡死。
    /// </summary>
    internal sealed class NdsFrameSync : IDisposable
    {
        private const int Size = 256;
        private const int Magic = 0x53465452;   // "RTFS"
        private const int Version = 2;
        private const int HeaderSize = 16;
        private const int SlotStep = 64;
        private const int FlagPlaying = 0;
        private const int FlagPaused = 1;
        private const int FlagLeft = 2;
        private const int LeadFrames = 1;       // 允许自己比对端多跑 1 帧，避免“同帧互等”

        private MemoryMappedFile _mmf;
        private MemoryMappedViewAccessor _view;
        private int _role;
        private bool _disposed;

        public bool Active { get; private set; }
        public long Timeouts { get; private set; }
        public long Frames { get; private set; }
        public double MaxWaitMs { get; private set; }
        public string Name { get; private set; }

        public bool Start(int role, uint token)
        {
            _role = role == 1 ? 1 : 0;
            Name = "Local\\RetroToolNdsLinkFrames-" + token.ToString("X8");
            try
            {
                _mmf = MemoryMappedFile.CreateOrOpen(Name, Size);
                _view = _mmf.CreateViewAccessor(0, Size, MemoryMappedFileAccess.ReadWrite);
                _view.Write(0, Magic);
                _view.Write(4, Version);
                _view.Write(8, (int)token);
                Publish(-1, FlagPlaying);
                Active = true;
                return true;
            }
            catch (Exception ex)
            {
                Log("frame sync start failed: " + ex.Message);
                Dispose();
                return false;
            }
        }

        private int SlotOffset(int role)
        {
            return HeaderSize + role * SlotStep;
        }

        public void Publish(long frame, int flags)
        {
            if (_view == null) return;
            long offset = SlotOffset(_role);
            _view.Write(offset, frame);
            _view.Write(offset + 8, flags);
            _view.Write(offset + 12, (int)Environment.TickCount);
            _view.Write(offset + 16, 1);   // 已初始化：区分“对端还没起来”和“对端在第 0 帧”
        }

        public bool PeerReady()
        {
            if (_view == null) return false;
            return _view.ReadInt32(SlotOffset(1 - _role) + 16) == 1;
        }

        public long PeerFrame()
        {
            if (_view == null) return long.MinValue;
            return _view.ReadInt64(SlotOffset(1 - _role));
        }

        public int PeerFlags()
        {
            if (_view == null) return FlagLeft;
            return _view.ReadInt32(SlotOffset(1 - _role) + 8);
        }

        public bool PeerAlive(int ms)
        {
            if (_view == null) return false;
            int stamp = _view.ReadInt32(SlotOffset(1 - _role) + 12);
            int now = Environment.TickCount;
            int diff = now - stamp;
            if (diff < 0) diff = now + (int.MaxValue - stamp);
            return diff <= ms;
        }

        /// <summary>
        /// 发布自己已完成到的帧，等对端也到这一帧；返回 false = 对端离开 / 超时 / 同步已关闭。
        /// 超时只影响这一帧（会继续跑），不会死锁。
        /// </summary>
        public bool Barrier(long frame, int timeoutMs, bool paused)
        {
            if (!Active) return false;
            Publish(frame, paused ? FlagPaused : FlagPlaying);

            long need = frame - LeadFrames;
            if (need < 0) need = 0;

            long startTicks = Stopwatch.GetTimestamp();
            int spin = 0;
            while (true)
            {
                int flags = PeerFlags();
                if (flags == FlagLeft)
                {
                    Active = false;
                    return false;
                }
                if (PeerReady() && PeerFrame() >= need)
                {
                    double waited = (Stopwatch.GetTimestamp() - startTicks) * 1000.0 / Stopwatch.Frequency;
                    if (waited > MaxWaitMs) MaxWaitMs = waited;
                    Frames++;
                    return true;
                }
                double ms = (Stopwatch.GetTimestamp() - startTicks) * 1000.0 / Stopwatch.Frequency;
                if (ms >= timeoutMs)
                {
                    Timeouts++;
                    if (ms > MaxWaitMs) MaxWaitMs = ms;
                    return false;
                }
                if (++spin < 2000)
                {
                    Thread.SpinWait(200);
                }
                else
                {
                    Thread.Sleep(0);
                }
            }
        }

        public void Leave()
        {
            try
            {
                if (_view != null) Publish(long.MaxValue, FlagLeft);
            }
            catch
            {
            }
            Active = false;
        }

        public void Stop()
        {
            Active = false;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Active = false;
            try
            {
                if (_view != null) { _view.Dispose(); _view = null; }
            }
            catch
            {
            }
            try
            {
                if (_mmf != null) { _mmf.Dispose(); _mmf = null; }
            }
            catch
            {
            }
        }

        private static void Log(string line)
        {
            if (Environment.GetEnvironmentVariable("RETROTOOL_NDSLINK_LOG") != "1") return;
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "nds-link.log");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss.fff") + " frame-sync " + line + "\r\n");
            }
            catch
            {
            }
        }
    }
}
