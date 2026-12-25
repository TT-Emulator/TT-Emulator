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
#include "mp.hpp"
#include "environment.hpp"
#include <chrono>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <ctime>
#include <libretro.h>
#include <retro_assert.h>
#include <retro_endianness.h>
using namespace MelonDsDs;

// How many successive timeouts before
// the player gets notified they are not supposed to use a VPN.
constexpr int SUCCESSIVE_TIMEOUTS_WARNING = 6;

// RetroTool (TT) patch: the upstream value is 25ms. Two RetroTool instances on the
// same machine wait for each other's emulated 802.11 frames, and every one of these
// blocking waits stretches the emulated frame (measured: 150ms stalls, 52fps).
// Our tuned default for local two-instance play is 6ms; a longer value is needed on
// real LAN/WAN links, so it can be overridden with RETROTOOL_MP_RECV_TIMEOUT_MS
// (1..2000, milliseconds). See handover/3.3-NDS.md §2.16.
long RecvTimeoutMs() {
    static const long value = []() -> long {
        const char *env = std::getenv("RETROTOOL_MP_RECV_TIMEOUT_MS");
        if (env != nullptr && *env != '\0') {
            char *end = nullptr;
            const long parsed = std::strtol(env, &end, 10);
            if (end != env && parsed >= 1 && parsed <= 2000) {
                return parsed;
            }
        }
        return 6;
    }();
    return value;
}

// Adaptive timeout: start at the base value (5ms) and step up by 1ms per full timeout
// until the max (8ms); any received packet resets to the base. This keeps steady-state
// frames short while still surviving the lobby->race transition that occasionally
// needs a longer wait (observed: 1 drop in 6 runs at fixed 5ms).
long RecvTimeoutMaxMs() {
    static const long value = []() -> long {
        const char *env = std::getenv("RETROTOOL_MP_RECV_TIMEOUT_MAX_MS");
        if (env != nullptr && *env != '\0') {
            char *end = nullptr;
            const long parsed = std::strtol(env, &end, 10);
            if (end != env && parsed >= 1 && parsed <= 2000) {
                return parsed;
            }
        }
        return 8;
    }();
    return value;
}

static long g_mpCurrentTimeoutMs = -1;

long CurrentRecvTimeoutMs() {
    if (g_mpCurrentTimeoutMs < 0) g_mpCurrentTimeoutMs = RecvTimeoutMs();
    return g_mpCurrentTimeoutMs;
}

void NoteMpTimeout() {
    const long maxTimeout = RecvTimeoutMaxMs();
    if (g_mpCurrentTimeoutMs < maxTimeout) g_mpCurrentTimeoutMs++;
}

void NoteMpPacket() {
    g_mpCurrentTimeoutMs = RecvTimeoutMs();
}
// RetroTool (TT): during the MP handshake (first seconds after the first packet), cap the
// total time spent waiting per emulated frame. Waits themselves keep the normal 6-12ms
// semantics; only the per-frame total is bounded (avoids 3-4 stacked timeouts = 50-70ms).
long HandshakeTimeoutMs() {
    static const long value = []() -> long {
        const char *env = std::getenv("RETROTOOL_MP_HANDSHAKE_TIMEOUT_MS");
        if (env != nullptr && *env != '\0') {
            char *end = nullptr;
            const long parsed = std::strtol(env, &end, 10);
            if (end != env && parsed >= 0 && parsed <= 2000) return parsed;
        }
        return 24;
    }();
    return value;
}

long HandshakeSeconds() {
    static const long value = []() -> long {
        const char *env = std::getenv("RETROTOOL_MP_HANDSHAKE_SEC");
        if (env != nullptr && *env != '\0') {
            char *end = nullptr;
            const long parsed = std::strtol(env, &end, 10);
            if (end != env && parsed >= 0 && parsed <= 30) return parsed;
        }
        return 3;
    }();
    return value;
}

void MpState::BeginFrame() noexcept {
    _frameWaitedMs = 0.0;
    if (_handshakeActive && std::chrono::steady_clock::now() >= _handshakeUntil) {
        _handshakeActive = false;
    }
}
// RetroTool (TT) diagnostics: per-second MP wait counters, enabled with
// RETROTOOL_MP_STATS=1 (they are cheap and only print to stderr).
static long g_mpCalls = 0;
static long g_mpPolls = 0;
static long g_mpDrained = 0;
static long g_mpTimeouts = 0;
static double g_mpWaitMs = 0.0;

static void MpStatsTick(long recvTimeoutMs) {
    static const bool enabled = []() {
        const char *env = std::getenv("RETROTOOL_MP_STATS");
        return env != nullptr && *env != '\0' && *env != '0';
    }();
    if (!enabled) return;
    static auto last = std::chrono::steady_clock::now();
    static bool banner = false;
    if (!banner) {
        std::fprintf(stderr, "[mpstats] build=ttver6-20261221 recv_timeout_ms=%ld max=%ld\n", recvTimeoutMs, RecvTimeoutMaxMs());
        banner = true;
    }
    const auto now = std::chrono::steady_clock::now();
    const double dt = std::chrono::duration<double>(now - last).count();
    if (dt >= 1.0) {
        std::fprintf(stderr, "[mpstats] calls=%ld timeouts=%ld polls=%ld drained=%ld wait_ms=%.1f over=%.2fs\n",
                     g_mpCalls, g_mpTimeouts, g_mpPolls, g_mpDrained, g_mpWaitMs, dt);
        g_mpCalls = 0;
        g_mpTimeouts = 0;
        g_mpPolls = 0;
        g_mpDrained = 0;
        g_mpWaitMs = 0.0;
        last = now;
    }
}

uint64_t swapToNetwork(uint64_t n) {
    return swap_if_little64(n);
}

Packet Packet::parsePk(const void *buf, uint64_t len) {
    // Necessary because arithmetic on void* is forbidden
    const char *indexableBuf = (const char *)buf;
    const char *data = indexableBuf + HeaderSize;
    retro_assert(len >= HeaderSize);
    size_t dataLen = len - HeaderSize;
    uint64_t timestamp = swapToNetwork(*(const uint64_t*)(indexableBuf));
    uint8_t aid = *(const uint8_t*)(indexableBuf + 8);
    uint8_t type = *(const uint8_t*)(indexableBuf + 9);
    // type 2 means cmd frame
    // type 1 means reply frame
    // type 0 means anything else
    retro_assert(type == 2 || type == 1 || type == 0);
    Packet::Type pkType;
    switch (type) {
        case 0:
            pkType = Other;
            break;
        case 1:
            pkType = Reply;
            break;
        case 2:
            pkType = Cmd;
            break;
    }
    return Packet(data, dataLen, timestamp, aid, pkType);
}

Packet::Packet(const void *data, uint64_t len, uint64_t timestamp, uint8_t aid, Packet::Type type) :
    _data((unsigned char*)data, (unsigned char*)data + len),
    _timestamp(timestamp),
    _aid(aid),
    _type(type){
}

std::vector<uint8_t> Packet::ToBuf() const {
    std::vector<uint8_t> ret;
    ret.reserve(HeaderSize + Length());
    uint64_t netTimestamp = swapToNetwork(_timestamp);
    ret.insert(ret.end(), (const char *)&netTimestamp, ((const char *)&netTimestamp) + sizeof(uint64_t));
    ret.push_back(_aid);
    uint8_t numericalType = 0;
    switch(_type) {
        case Other:
            numericalType = 0;
            break;
        case Reply:
            numericalType = 1;
            break;
        case Cmd:
            numericalType = 2;
            break;
    }
    ret.push_back(numericalType);
    ret.insert(ret.end(), _data.begin(), _data.end());
    return ret;
}

bool MpState::IsReady() const noexcept {
    return _sendFn != nullptr && _pollFn != nullptr;
}

void MpState::SetSendFn(retro_netpacket_send_t sendFn) noexcept {
    if (sendFn != nullptr) {
        retro::set_warn_message("LAN Multiplayer will NOT work using VPNs or tunnels such as Hamachi!");
    }
    _sendFn = sendFn;
}

void MpState::SetPollFn(retro_netpacket_poll_receive_t pollFn) noexcept {
    _pollFn = pollFn;
}

void MpState::PacketReceived(const void *buf, size_t len, uint16_t client_id, uint32_t exchange) noexcept {
    retro_assert(IsReady());
    Packet p = Packet::parsePk(buf, len);
    p.SetExchange(exchange);
    if(p.PacketType() == Packet::Type::Cmd) {
        _hostId = client_id;
        //retro::debug("Host client id is {}", client_id);
    }
    if (p.PacketType() == Packet::Type::Reply)
        _pendingReplies.push_back(std::move(p));
    else
        receivedPackets.push_back(std::move(p));
    if (!_sawPacket) {
        _sawPacket = true;
        _handshakeActive = true;
        _handshakeUntil = std::chrono::steady_clock::now() + std::chrono::seconds(HandshakeSeconds());
    }
}

std::optional<Packet> MpState::NextPacket() noexcept {
    retro_assert(IsReady());
    if(receivedPackets.empty()) {
        _sendFn(RETRO_NETPACKET_FLUSH_HINT, NULL, 0, RETRO_NETPACKET_BROADCAST);
        _pollFn();
    }
    while(!receivedPackets.empty()) {
        Packet p = std::move(receivedPackets.front());
        receivedPackets.pop_front();
        _timeoutCount = 0;
        return p;
    }
    return std::nullopt;
}

// RetroTool (TT, ttver6): non-blocking network drain for the virtual-time reply
// wait. Wifi.cpp calls this from its Wi-Fi timer tick while the emulated reply
// window (phase 2) is running. Only asks the frontend to hand over packets that
// have already arrived; never blocks.
void MpState::PollNetpacket() noexcept {
    if (_pollFn == nullptr) return;
    _pollFn();
}

bool MpState::HasPendingRealReply() const noexcept {
    for (const auto& p : _pendingReplies) {
        // Only a real (AID != 0) reply wakes the device clock early. A blank
        // reply is "not ready": keep the device stalled for the bounded grace
        // window so the peer's guest can become ready before the retry.
        if (p.PacketType() == Packet::Type::Reply && p.Aid() != 0) return true;
    }
    return false;
}

// RetroTool (TT, ttver6): take the first queued Reply addressed to slave `aid`.
// Blank replies (aid 0, "not ready") are discarded and counted. Everything else
// (other aids, other packet types) stays queued in its original order.
std::optional<Packet> MpState::TakeReplyFor(uint8_t aid, int* blankCount) noexcept {
    for (auto it = _pendingReplies.begin(); it != _pendingReplies.end(); ) {
        if (it->Aid() == aid) {
            Packet p = std::move(*it);
            _pendingReplies.erase(it);
            return p;
        }
        if (it->Aid() == 0) {
            it = _pendingReplies.erase(it);
            if (blankCount != nullptr) (*blankCount)++;
            continue;
        }
        ++it;
    }
    return std::nullopt;
}

std::optional<Packet> MpState::NextPacketBlock(long timeoutOverrideUs) noexcept {
    retro_assert(IsReady());
    if (!_pendingReplies.empty()) {
        _timeoutCount = 0;
        Packet p = std::move(_pendingReplies.front());
        _pendingReplies.pop_front();
        return p;
    }
    if (receivedPackets.empty()) {
        long recvTimeoutUs;
        if (timeoutOverrideUs >= 0) {
            // RetroTool (TT, ttver5): host reply window uses the hardware value
            // handed down by Wifi.cpp (10+W_CmdReplyTime per client + overhead),
            // not the tuned 6-8 ms wall-clock timeout.
            recvTimeoutUs = timeoutOverrideUs;
        } else {
            long recvTimeoutMs = CurrentRecvTimeoutMs();
            if (_handshakeActive) {
                const long handshakeBudget = HandshakeTimeoutMs();
                if (handshakeBudget > 0) {
                    const double remain = (double)handshakeBudget - _frameWaitedMs;
                    if (remain <= 0.0) return std::nullopt;
                    long allow = (long)std::ceil(remain);
                    if (allow < 1) allow = 1;
                    recvTimeoutMs = std::min<long>(recvTimeoutMs, allow);
                }
            }
            recvTimeoutUs = recvTimeoutMs * 1000;
        }
        g_mpCalls++;
        const auto waitStart = std::chrono::steady_clock::now();
        const auto deadline = waitStart + std::chrono::microseconds(recvTimeoutUs);
        for(;;) {
            _sendFn(RETRO_NETPACKET_FLUSH_HINT, NULL, 0, RETRO_NETPACKET_BROADCAST);
            _pollFn();
            g_mpPolls++;
            if(!_pendingReplies.empty()) {
                const double waitedMs = std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - waitStart).count();
                g_mpWaitMs += waitedMs;
                if (_handshakeActive) _frameWaitedMs += waitedMs;
                g_mpDrained++;
                MpStatsTick(recvTimeoutUs / 1000);
                NoteMpPacket();
                _timeoutCount = 0;
                Packet p = std::move(_pendingReplies.front());
                _pendingReplies.pop_front();
                return p;
            }
            if(!receivedPackets.empty()) {
                const double waitedMs = std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - waitStart).count();
                g_mpWaitMs += waitedMs;
                if (_handshakeActive) _frameWaitedMs += waitedMs;
                g_mpDrained++;
                MpStatsTick(recvTimeoutUs / 1000);
                NoteMpPacket();
                return NextPacket();
            }
            if (std::chrono::steady_clock::now() >= deadline) break;
        }
        {
            const double waitedMs = std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - waitStart).count();
            g_mpWaitMs += waitedMs;
            if (_handshakeActive) _frameWaitedMs += waitedMs;
        }
        g_mpTimeouts++;
        MpStatsTick(recvTimeoutUs / 1000);
        NoteMpTimeout();
    } else {
        NoteMpPacket();
        return NextPacket();
    }
    _timeoutCount++;
    if (_timeoutCount >= SUCCESSIVE_TIMEOUTS_WARNING && !_warnedHighLatency) {
        retro::set_warn_message("LAN Multiplayer will NOT work using VPNs or tunnels such as Hamachi!");
        _warnedHighLatency = true;
    }
    retro::debug("Timeout while waiting for packet");
    return std::nullopt;
}

void MpState::SendPacket(const Packet &p) noexcept {
    _lastSendExchange = p.Exchange();
    retro_assert(IsReady());
    uint16_t dest = RETRO_NETPACKET_BROADCAST;
    if(p.PacketType() == Packet::Type::Cmd) {
        _hostId = std::nullopt;
    }
    if(p.PacketType() == Packet::Type::Reply && _hostId.has_value()) {
        dest = _hostId.value();
    }
    _sendFn(RETRO_NETPACKET_UNSEQUENCED | RETRO_NETPACKET_UNRELIABLE | RETRO_NETPACKET_FLUSH_HINT, p.ToBuf().data(), p.Length() + HeaderSize, dest);
}
