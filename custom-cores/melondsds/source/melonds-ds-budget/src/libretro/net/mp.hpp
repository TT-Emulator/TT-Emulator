/*
    Copyright 2024 Bernardo Gomes Negri

    melonDS DS is free software: you can redistribute it and/or modify it under
    the terms of the GNU General Public License as published by the Free
    Software Foundation, either version 3 of the License, or (at your option)
    any later version.

    melonDS DS is distributed in the hope that it will be useful, but WITHOUT ANY
    WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS
    FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details.

    You should have received a copy of the GNU General Public License along
    with melonDS DS. If not, see http://www.gnu.org/licenses/.
*/
#pragma once
#include <chrono>
#include <cstdint>
#include <deque>
#include <optional>
#include <vector>
#include <libretro.h>

namespace MelonDsDs {
// timestamp, aid, and isReply, respectively.
constexpr size_t HeaderSize = sizeof(uint64_t) + sizeof(uint8_t) + sizeof(uint8_t);

class Packet {
public:
    enum Type {
        Reply, Cmd, Other
    };

    static Packet parsePk(const void *buf, uint64_t len);
    explicit Packet(const void *data, uint64_t len, uint64_t timestamp, uint8_t aid, Packet::Type type);

    [[nodiscard]] uint64_t Timestamp() const noexcept {
        return _timestamp;
    };
    [[nodiscard]] uint8_t Aid() const noexcept {
        return _aid;
    };
    [[nodiscard]] Packet::Type PacketType() const noexcept {
        return _type;
    }
    [[nodiscard]] const void *Data() const noexcept {
        return _data.data();
    };
    [[nodiscard]] uint64_t Length() const noexcept {
        return _data.size();
    };
    [[nodiscard]] uint32_t Exchange() const noexcept { return _exchange; }
    void SetExchange(uint32_t exchange) noexcept { _exchange = exchange; }

    std::vector<uint8_t> ToBuf() const;
private:
    uint64_t _timestamp;
    uint8_t _aid;
    Packet::Type _type;
    std::vector<uint8_t> _data;
    uint32_t _exchange = 0;
};

class MpState {
public:
    void PacketReceived(const void *buf, size_t len, uint16_t client_id, uint32_t exchange = 0) noexcept;
    void SetSendFn(retro_netpacket_send_t sendFn) noexcept;
    void SetPollFn(retro_netpacket_poll_receive_t pollFn) noexcept;
    bool IsReady() const noexcept;
    void SendPacket(const Packet &p) noexcept;
    std::optional<Packet> NextPacket() noexcept;
    // timeoutOverrideUs < 0: tuned wall-clock timeout (legacy behaviour).
    // timeoutOverrideUs >= 0: wait at most this many microseconds of wall time.
    std::optional<Packet> NextPacketBlock(long timeoutOverrideUs = -1) noexcept;
    // RetroTool (TT, ttver6): non-blocking. Asks the frontend to deliver whatever
    // has already arrived into our queue; never waits.
    void PollNetpacket() noexcept;
    // Review round 37: non-destructive check used by the service's transport
    // poll while the Wi-Fi device clock is stalled awaiting a real reply.
    [[nodiscard]] bool HasPendingRealReply() const noexcept;
    // RetroTool (TT, ttver6): pull the first queued Reply for slave `aid` (1..15).
    // Blank replies (aid 0) are discarded; all other packets keep their order.
    std::optional<Packet> TakeReplyFor(uint8_t aid, int* blankCount = nullptr) noexcept;
    void BeginFrame() noexcept;
    [[nodiscard]] uint32_t LastSendExchange() const noexcept { return _lastSendExchange; }
private:
    bool _warnedHighLatency = false;
    int _timeoutCount = 0;
    retro_netpacket_send_t _sendFn;
    retro_netpacket_poll_receive_t _pollFn;
    std::optional<uint16_t> _hostId;
    std::chrono::steady_clock::time_point _handshakeUntil;
    bool _handshakeActive = false;
    double _frameWaitedMs = 0.0;
    bool _sawPacket = false;
    uint32_t _lastSendExchange = 0;
    std::deque<Packet> receivedPackets;
    // RetroTool (TT, ttver10): Replies have their own FIFO. Generic NextPacket
    // (CheckRX(0) on the host between exchanges) must never consume or discard a
    // late real Reply; only the virtual-time claim path TakeReplyFor reads it.
    std::deque<Packet> _pendingReplies;
};
}
