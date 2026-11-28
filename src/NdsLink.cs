using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace RetroTool
{
    /// <summary>
    /// NDS 本机双实例联机传输层（libretro netpacket 的“线”）。
    ///
    /// 工作原理：
    ///   melonDS DS 核心（melondsds_libretro.dll）把模拟出来的 802.11 帧通过
    ///   RETRO_ENVIRONMENT_SET_NETPACKET_INTERFACE（78）交给前端；前端这里用 UDP 回环
    ///   把两个进程的包互相转交。相比共享内存，UDP 实现简单、天然支持以后改成局域网，
    ///   而且丢包/重排由核心自己按“不可靠/无序”处理（核心本来就按 8 字节时间戳对齐）。
    ///
    /// 端口约定：同一个“会话”里
    ///   1P（client_id 0）绑定 base，发给 base+1；
    ///   2P（client_id 1）绑定 base+1，发给 base。
    /// 包头带 token，防止同一台机器上两个不同会话串包。
    /// </summary>
    internal sealed class NdsLinkTransport : IDisposable
    {
        public const int HeaderSize = 16;
        private const uint Magic = 0x4C4E5452; // "RTNL"（小端）

        private Socket _sock;
        private IPEndPoint _peer;
        private byte[] _buf = new byte[65536];
        private byte[] _tx = new byte[65536];
        private uint _token;
        private int _myClientId;
        private int _peerClientId;
        private bool _disposed;

        public int LocalPort { get; private set; }
        public int PeerPort { get; private set; }
        public int MyClientId { get { return _myClientId; } }
        public bool Active { get { return _sock != null; } }

        public long SentPackets;
        public long RecvPackets;
        public long SentBytes;
        public long RecvBytes;
        public long DroppedPackets;
        public long SendErrors;
        public int LastSenderId = -1;
        public int LastPacketSize;
        public string LastError = "";
        public long DelayedPackets;
        public long LossDropped;

        private sealed class PendingSend
        {
            public long DueTicks;
            public byte[] Data;
        }

        private readonly List<PendingSend> _pending = new List<PendingSend>();
        private readonly Random _rng = new Random();
        private int _delayMs;
        private int _jitterMs;
        private int _lossPct;
        private int _tsAddUs;

        /// <summary>
        /// 绑定本机端口并指向对端。clientId：0 = 1P，1 = 2P。
        /// 端口被占用时最多重试 ~1.5 秒（上一个进程退出后 TIME_WAIT/UDP 释放）。
        /// peerAddress 为空 = 本机回环；局域网填对方 IP。
        /// 环境变量（测试/调优用）：
        ///   RETROTOOL_NDSLINK_DELAY_MS   每个方向的人为延迟（默认 0）
        ///   RETROTOOL_NDSLINK_JITTER_MS  延迟抖动 ±N ms（默认 0）
        ///   RETROTOOL_NDSLINK_LOSS_PCT   人为丢包百分比（默认 0）
        /// </summary>
        public bool Start(int clientId, int basePort, uint token, string bindAddress = null, string peerAddress = null)
        {
            if (_sock != null) return true;
            _myClientId = clientId;
            _peerClientId = 1 - clientId;
            _token = token;
            int.TryParse(Environment.GetEnvironmentVariable("RETROTOOL_NDSLINK_DELAY_MS") ?? "0", out _delayMs);
            int.TryParse(Environment.GetEnvironmentVariable("RETROTOOL_NDSLINK_JITTER_MS") ?? "0", out _jitterMs);
            int.TryParse(Environment.GetEnvironmentVariable("RETROTOOL_NDSLINK_LOSS_PCT") ?? "0", out _lossPct);
            if (_delayMs < 0) _delayMs = 0;
            if (_jitterMs < 0) _jitterMs = 0;
            if (_lossPct < 0) _lossPct = 0;
            if (_lossPct > 100) _lossPct = 100;
            int.TryParse(Environment.GetEnvironmentVariable("RETROTOOL_NDSLINK_TS_ADD_US") ?? "0", out _tsAddUs);

            LocalPort = basePort + clientId;
            PeerPort = basePort + _peerClientId;

            IPAddress address = IPAddress.Loopback;
            if (!string.IsNullOrEmpty(bindAddress))
            {
                IPAddress parsed;
                if (IPAddress.TryParse(bindAddress, out parsed)) address = parsed;
            }

            for (int attempt = 0; attempt < 15; attempt++)
            {
                Socket sock = null;
                try
                {
                    sock = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                    sock.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReceiveBuffer, 1 << 20);
                    sock.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.SendBuffer, 1 << 20);
                    // Windows 上给“没人监听”的 UDP 端口发包会收到 ICMP 端口不可达，
                    // 默认会让下一次 recv 抛 10054；关掉这个行为（SIO_UDP_CONNRESET）。
                    try
                    {
                        sock.IOControl(unchecked((int)0x9800000C), BitConverter.GetBytes(0), null);
                    }
                    catch
                    {
                    }
                    sock.Bind(new IPEndPoint(address, LocalPort));
                    _sock = sock;
                    IPAddress peerIp = IPAddress.Loopback;
                    if (!string.IsNullOrEmpty(peerAddress))
                    {
                        IPAddress parsedPeer;
                        if (IPAddress.TryParse(peerAddress, out parsedPeer)) peerIp = parsedPeer;
                    }
                    _peer = new IPEndPoint(peerIp, PeerPort);
                    LogLine("start ok client=" + clientId + " local=" + LocalPort + " peer=" + _peer +
                            " token=" + token.ToString("X8") + " delay=" + _delayMs + "ms jitter=" + _jitterMs + " tsAdd=" + _tsAddUs + "us" +
                            "ms loss=" + _lossPct + "%");
                    return true;
                }
                catch (SocketException ex)
                {
                    if (sock != null) { try { sock.Close(); } catch { } }
                    if (ex.SocketErrorCode == SocketError.AddressAlreadyInUse)
                    {
                        System.Threading.Thread.Sleep(100);
                        continue;
                    }
                    LogLine("start failed: " + ex.SocketErrorCode + " " + ex.Message);
                    LastError = ex.SocketErrorCode + " " + ex.Message;
                    return false;
                }
                catch (Exception ex)
                {
                    if (sock != null) { try { sock.Close(); } catch { } }
                    LogLine("start failed: " + ex.Message);
                    LastError = ex.Message;
                    return false;
                }
            }
            LogLine("start failed: port " + LocalPort + " still in use");
            LastError = "port " + LocalPort + " still in use";
            return false;
        }

        /// <summary>发一个 netpacket 包给对端（dest 只用于两处：0xFFFF=广播；0/1=指定玩家）。</summary>
        public bool Send(byte[] payload, int length, ushort dest)
        {
            if (_sock == null || payload == null || length <= 0) return false;
            if (length > _tx.Length - HeaderSize) return false;

            _tx[0] = (byte)'R';
            _tx[1] = (byte)'T';
            _tx[2] = (byte)'N';
            _tx[3] = (byte)'L';
            WriteU32(_tx, 4, _token);
            WriteU16(_tx, 8, (ushort)_myClientId);
            WriteU16(_tx, 10, dest);
            WriteU16(_tx, 12, (ushort)length);
            WriteU16(_tx, 14, 1);
            Buffer.BlockCopy(payload, 0, _tx, HeaderSize, length);
            if (_tsAddUs != 0 && length >= 8)
            {
                ulong ts = 0;
                for (int k = 0; k < 8; k++) ts = (ts << 8) | _tx[HeaderSize + k];
                ts += (ulong)_tsAddUs;
                for (int k = 7; k >= 0; k--) { _tx[HeaderSize + k] = (byte)(ts & 0xFF); ts >>= 8; }
            }

            int total = HeaderSize + length;
            if (_delayMs > 0 || _jitterMs > 0)
            {
                int dueMs = _delayMs + (_jitterMs > 0 ? _rng.Next(-_jitterMs, _jitterMs + 1) : 0);
                if (dueMs < 0) dueMs = 0;
                byte[] copy = new byte[total];
                Buffer.BlockCopy(_tx, 0, copy, 0, total);
                _pending.Add(new PendingSend
                {
                    DueTicks = System.Diagnostics.Stopwatch.GetTimestamp() +
                               (long)(dueMs * (double)System.Diagnostics.Stopwatch.Frequency / 1000.0),
                    Data = copy
                });
                DelayedPackets++;
                return true;
            }
            return SendRaw(_tx, total, length);
        }

        private bool SendRaw(byte[] buffer, int total, int payloadLength)
        {
            if (_lossPct > 0 && _rng.Next(100) < _lossPct)
            {
                LossDropped++;
                return false;
            }
            try
            {
                _sock.SendTo(buffer, total, SocketFlags.None, _peer);
                SentPackets++;
                SentBytes += payloadLength;
                return true;
            }
            catch (Exception ex)
            {
                SendErrors++;
                if (SendErrors <= 5) LogLine("send error: " + ex.Message);
                return false;
            }
        }

        /// <summary>把到期的“人为延迟”包真正发出去（在每帧收包前调用）。</summary>
        private void FlushDelayed()
        {
            if (_pending.Count == 0) return;
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                if (_pending[i].DueTicks <= now)
                {
                    byte[] data = _pending[i].Data;
                    SendRaw(data, data.Length, data.Length - HeaderSize);
                    _pending.RemoveAt(i);
                }
            }
        }

        /// <summary>非阻塞地取出一个包（返回时 LastSenderId 是发送方 client id）。</summary>
        public bool TryReceive(out byte[] payload)
        {
            payload = null;
            if (_sock == null) return false;
            FlushDelayed();

            for (int guard = 0; guard < 64; guard++)
            {
                int available;
                try
                {
                    available = _sock.Available;
                }
                catch (SocketException)
                {
                    return false;
                }
                if (available <= 0) return false;

                int received;
                try
                {
                    received = _sock.Receive(_buf);
                }
                catch (SocketException ex)
                {
                    if (ex.SocketErrorCode == SocketError.ConnectionReset) continue;
                    DroppedPackets++;
                    return false;
                }

                if (received < HeaderSize) { DroppedPackets++; continue; }
                if (_buf[0] != (byte)'R' || _buf[1] != (byte)'T' || _buf[2] != (byte)'N' || _buf[3] != (byte)'L')
                { DroppedPackets++; continue; }
                if (ReadU32(_buf, 4) != _token) { DroppedPackets++; continue; }

                ushort dest = ReadU16(_buf, 10);
                int len = ReadU16(_buf, 12);
                if (len <= 0 || len > received - HeaderSize) { DroppedPackets++; continue; }
                // 只接受发给自己的或广播包（两台实例时就是全部合法包）
                if (dest != 0xFFFF && dest != (ushort)_myClientId) { DroppedPackets++; continue; }

                payload = new byte[len];
                Buffer.BlockCopy(_buf, HeaderSize, payload, 0, len);
                LastSenderId = ReadU16(_buf, 8);
                LastPacketSize = len;
                RecvPackets++;
                RecvBytes += len;
                return true;
            }
            return false;
        }

        public string Stats()
        {
            return "sent=" + SentPackets + "/" + SentBytes + "B recv=" + RecvPackets + "/" + RecvBytes +
                   "B drop=" + DroppedPackets + " err=" + SendErrors +
                   " dly=" + DelayedPackets + " lost=" + LossDropped;
        }

        private static void WriteU16(byte[] b, int o, ushort v)
        {
            b[o] = (byte)(v & 0xFF);
            b[o + 1] = (byte)(v >> 8);
        }

        private static ushort ReadU16(byte[] b, int o)
        {
            return (ushort)(b[o] | (b[o + 1] << 8));
        }

        private static void WriteU32(byte[] b, int o, uint v)
        {
            b[o] = (byte)(v & 0xFF);
            b[o + 1] = (byte)((v >> 8) & 0xFF);
            b[o + 2] = (byte)((v >> 16) & 0xFF);
            b[o + 3] = (byte)((v >> 24) & 0xFF);
        }

        private static uint ReadU32(byte[] b, int o)
        {
            return (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));
        }

        private static void LogLine(string line)
        {
            if (Environment.GetEnvironmentVariable("RETROTOOL_NDSLINK_LOG") != "1") return;
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notes", "nds-link.log");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss.fff") + " " + line + "\r\n", Encoding.UTF8);
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_sock != null)
            {
                try
                {
                    LogLine("stop " + Stats());
                    _sock.Close();
                }
                catch
                {
                }
                _sock = null;
            }
        }
    }
}
