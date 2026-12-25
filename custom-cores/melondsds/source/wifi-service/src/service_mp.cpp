// S2.6b: service-side real LAN multiplayer plumbing.
// Reuses the existing MelonDsDs::MpState packet queues and the same RTNL UDP
// wire format as RetroTool NdsLinkTransport, but runs inside the Wi-Fi service
// process on its own port pair (probe still owns its original ports).
#include <winsock2.h>
#include <ws2tcpip.h>
#include <windows.h>

#include <algorithm>
#include <chrono>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <deque>
#include <vector>

#include <libretro.h>
#include <fmt/format.h>
#include "net/mp.hpp"
#include "Platform.h"

namespace {
using namespace MelonDsDs;

MpState g_mp;
SOCKET g_sock = INVALID_SOCKET;
sockaddr_in g_peer = {};
uint32_t g_token = 0;
uint16_t g_myClientId = 0;
bool g_netReady = false;
long g_adaptiveCapUs = 2000;
unsigned long long g_netSent = 0;
unsigned long long g_netRecv = 0;
unsigned long long g_netRecvBytes = 0;
unsigned long long g_mpOther = 0;
unsigned long long g_mpCmd = 0;
unsigned long long g_mpReplyReal = 0;
unsigned long long g_mpReplyBlank = 0;
unsigned long long g_mpClaim = 0;
unsigned long long g_mpOldReply = 0;
unsigned long long g_mpBlankSignal = 0;
// Graceful-leave experiment: when the other service process shuts down it
// sends one RTNL control frame kind 4 (GOODBYE). Once seen, blocking waits in
// this process must fail fast instead of paying 6ms per 8us Wi-Fi tick while
// the peer no longer exists.
bool g_peerGone = false;
unsigned long long g_peerGoneFrames = 0;
bool g_leaving = false;
int g_delayMs = 0;
// Temporary RetroTool experiment UI: deterministic simulated loss on MP frames
// only (command/reply/ACK wire types 1 and 2), never on transport control.
int g_lossPct = 0;
uint32_t g_lossState = 0x9E3779B9u;
unsigned long long g_lossCandidates = 0;
unsigned long long g_lossDropped = 0;
int g_sockRcvBuf = 0;
int g_sockSndBuf = 0;
bool g_readyGate = false;
// r87 experiment: end the blocking reply wait as soon as a blank (AID0) reply
// arrives, so the game-level retry starts after one RTT instead of after the
// whole wait cap. Opt-in; single-client masks only (same rule as the old
// in-process RETROTOOL_MP_BLANK_RETURN experiment).
bool g_blankReturnSvc = false;
unsigned long long g_blankEarly = 0;
bool g_myAidReady = false;
bool g_prevAidReady = false;
bool g_readyTrace = false;
bool g_suppressBlank = false;
bool g_replayLast = false;
bool g_busyProtocol = false;
std::vector<uint8_t> g_lastHostCmd;
bool g_hasLastHostCmd = false;
bool g_cmdReplayUsed = false;
bool g_stopWait = false;
bool g_hostExchangePending = false;
unsigned long long g_hostCmdSuppressed = 0;
unsigned long long g_staleReplyDropped = 0;
bool g_useExchangeId = false;
uint32_t g_hostNextExchange = 0;
uint32_t g_hostPendingExchange = 0;
uint32_t g_clientCurrentExchange = 0;
unsigned long long g_exchangeAssigned = 0;
unsigned long long g_exchangeMatched = 0;
unsigned long long g_exchangeStale = 0;
unsigned long long g_exchangeReplay = 0;
uint64_t g_exchangeReplyTimestamp = 0;
bool g_exchangeMulti = false;
std::deque<uint32_t> g_outstandingExchange;
std::deque<uint32_t> g_replayUsedExchange;
std::deque<uint32_t> g_clientExchangeQueue;
uint32_t g_lastHostExchange = 0;
uint32_t g_forceReplayExchange = 0;
unsigned long long g_exchangeEvicted = 0;
unsigned long long g_clientReplyZero = 0;
unsigned long long g_clientReplyNonzero = 0;
uint64_t g_lastAssignedCmdTs = 0;
bool g_lastAssignedCmdTsValid = false;
std::deque<std::pair<uint64_t, uint32_t>> g_tsToExchange;
uint32_t g_currentExpectedExchange = 0;
bool g_exchTrace = false;
int g_exchTraceCount = 0;
uint64_t Fnv64(const uint8_t* p, int n) {
    uint64_t h = 1469598103934665603ull;
    for (int i = 0; i < n; ++i) { h ^= p[i]; h *= 1099511628211ull; }
    return h;
}
unsigned long long g_busySent = 0;
unsigned long long g_readySent = 0;
unsigned long long g_cmdReplayed = 0;
void SvcSendControl(uint8_t kind);
unsigned long long g_readyRises = 0;
// Review round 39: while the device clock is stalled awaiting a reply, a
// blank reply means the client guest is not ready yet (W_AIDLow==0). Re-send
// the same still-pending host CMD at a bounded wall interval (transport-level
// retry probe) until a real reply arrives; unlike the old BUSY/READY protocol
// this never replays already-completed exchanges and never outlives the stall.
std::vector<uint8_t> g_stallRetryCmd;
int g_stallRetryMs = 0;
bool g_stallRetryRunning = false;
uint64_t g_stallRetryNext = 0;
unsigned long long g_stallRetrySends = 0;
// Review round 39: client-driven READY edge (rising edge of the authoritative
// ttCanReply predicate) asks a stalled host to retransmit its single pending
// CMD once. No exchange-id, no gating of CMD delivery, no replay of completed
// exchanges.
bool g_readySignal = false;
unsigned long long g_readySignalSent = 0;
unsigned long long g_readySignalReplayed = 0;
// Review round 40: send-before gate. Client periodically announces its
// authoritative ttCanReply state (READY/NOTREADY). A host CMD is withheld at
// the transport boundary until the peer says it is ready, so the Wi-Fi device
// clock can stay stalled while the client guest finishes its A_WAITIRQ phase.
// Each READY token is consumed by at most one real CMD.
bool g_preReadyGate = false;
bool g_gateBypass = false;
bool g_preReadyOneShot = false;
int g_gateMinIntervalMs = 0;
uint64_t g_lastGateSendMs = 0;
bool g_peerReady = false;
bool g_peerReadyKnown = false;
uint64_t g_peerReadyLastMs = 0;
bool g_clientReadyActual = false;
uint64_t g_clientLastReadyMs = 0;
std::vector<uint8_t> g_pendingGateCmd;
bool g_hasPendingGateCmd = false;
unsigned long long g_preGateHeld = 0;
unsigned long long g_preGateReleased = 0;
unsigned long long g_preGateDropped = 0;
unsigned long long g_readyKeepalive = 0;
unsigned long long g_notReadySent = 0;
unsigned long long g_peerReadyExpired = 0;
// Round 45 experiment: keep the host in the original blocking reply-wait path
// (which is known to reach the race) but let the client's host-packet receive
// poll be non-blocking. CheckRX(2) is retried every USTimer tick once its
// NextSync deadline is reached, so this avoids freezing the client CPU in
// NextPacketBlock for 6-8ms waiting for the host frame.
bool g_nonblockHostRx = false;
// Review round 41: low-overhead in-memory sequence log (dump once on exit
// only when RETROTOOL_MP_EXCH_DUMP is set). No per-event I/O during play.
struct ExchRec {
    uint64_t ms;
    char kind;       // 'C' host real CMD seen / 'R' accepted reply
    uint16_t len;
    uint16_t mask;   // host CMD: MPClientMask from the Wi-Fi frame
    uint16_t aid;    // accepted reply aid
    uint64_t hash;   // FNV64 of Wi-Fi payload (excludes MpState 10B header)
};
std::vector<ExchRec> g_exchLog;
const char* g_exchDumpPath = nullptr;
bool g_exchDumpInit = false;
void LogExch(char kind, uint16_t len, uint16_t mask, uint16_t aid, uint64_t hash) {
    if (!g_exchDumpInit) {
        g_exchDumpInit = true;
        g_exchDumpPath = std::getenv("RETROTOOL_MP_EXCH_DUMP");
    }
    if (!g_exchDumpPath || !*g_exchDumpPath) return;
    g_exchLog.push_back(ExchRec{GetTickCount64(), kind, len, mask, aid, hash});
}
bool g_hasHeldCmd = false;
std::vector<uint8_t> g_heldCmd;
uint16_t g_heldSender = 0;
unsigned long long g_heldReplaced = 0;
unsigned long long g_heldDelivered = 0;
unsigned long long g_blankSuppressed = 0;
extern "C" void RetroToolWifiSetReadyObserver(void (*fn)(int, unsigned, unsigned));
unsigned long long g_delayedPackets = 0;
struct PendingFrame {
    std::chrono::steady_clock::time_point due;
    std::vector<uint8_t> data;
};
std::deque<PendingFrame> g_pendingFrames;

// ---- r83 blocking-wait diagnostics -----------------------------------------
// Low-overhead counters around the two blocking transport waits
// (host MP_RecvReplies and client MP_RecvHostPacketEx).  Per-frame accumulators
// are closed at the core's BeginFrame RPC.  Printed once at service exit by
// RetroWifiNetDumpBlockDiag(); no per-event I/O, nothing on the default path.
namespace {
struct SlowFrameRec {
    unsigned long long frame;
    double waitUs, replyUs, hostrxUs;
    unsigned long long replyCalls, replyTimeouts, hostrxCalls, hostrxNone;
    unsigned long long tick; // GetTickCount64() when the frame closed (r86 timeline)
};
struct BlockDiag {
    // host MP_RecvReplies blocking branch
    unsigned long long replyCalls, replyFull, replyPartial, replyNone;
    unsigned long long replyTimeouts, replyPkts, replyAccepted, replyOld, replyBlank;
    unsigned long long replyOldAgeSum, replyOldAgeMax;
    double replyUsTotal, replyMaxUs;
    unsigned long long replyHist[10];
    // client MP_RecvHostPacketEx blocking branch
    unsigned long long hostrxCalls, hostrxOk, hostrxNone;
    double hostrxUsTotal, hostrxMaxUs;
    unsigned long long hostrxHist[10];
    // per-frame (retro_run boundary via the BeginFrame RPC)
    unsigned long long frames, frameWithWait, frameBothWait;
    double frameReplyUs, frameHostrxUs;
    double frameMaxUs, frameTotalUs;
    unsigned long long frameHist[12];
    unsigned long long frameReplyHist[12];
    bool haveFrame;
    // r85: per-frame call counters + a bounded list of slow frames (>=20ms
    // total blocking) to see whether a long frame is one long wait or many waits.
    unsigned long long curReplyCalls, curReplyTimeouts, curHostrxCalls, curHostrxNone;
    std::vector<SlowFrameRec> slow;
    unsigned long long slowCount;
} g_bd;

int BdCallBucketUs(double us) {
    static const int lim[9] = {200, 500, 1000, 2000, 3000, 4000, 6000, 8000, 12000};
    for (int i = 0; i < 9; ++i) if (us < lim[i]) return i;
    return 9;
}
int BdFrameBucketUs(double us) {
    static const int lim[11] = {1000, 2000, 4000, 6000, 8000, 12000, 16000, 24000, 32000, 48000, 64000};
    for (int i = 0; i < 11; ++i) if (us < lim[i]) return i;
    return 11;
}
void BdFrameClose() {
    if (!g_bd.haveFrame) { g_bd.haveFrame = true; return; }
    const double tot = g_bd.frameReplyUs + g_bd.frameHostrxUs;
    g_bd.frames++;
    g_bd.frameTotalUs += tot;
    if (tot > g_bd.frameMaxUs) g_bd.frameMaxUs = tot;
    if (tot > 0.0) g_bd.frameWithWait++;
    if (g_bd.frameReplyUs > 0.0 && g_bd.frameHostrxUs > 0.0) g_bd.frameBothWait++;
    g_bd.frameHist[BdFrameBucketUs(tot)]++;
    g_bd.frameReplyHist[BdFrameBucketUs(g_bd.frameReplyUs)]++;
    if (tot >= 20000.0) {
        g_bd.slowCount++;
        if (g_bd.slow.size() < 600) {
            g_bd.slow.push_back(SlowFrameRec{g_bd.frames, tot, g_bd.frameReplyUs, g_bd.frameHostrxUs,
                                              g_bd.curReplyCalls, g_bd.curReplyTimeouts,
                                              g_bd.curHostrxCalls, g_bd.curHostrxNone, GetTickCount64()});
        }
    }
    g_bd.curReplyCalls = 0;
    g_bd.curReplyTimeouts = 0;
    g_bd.curHostrxCalls = 0;
    g_bd.curHostrxNone = 0;
    g_bd.frameReplyUs = 0.0;
    g_bd.frameHostrxUs = 0.0;
}
} // namespace

uint32_t TtReplyMaxAge() {
    const char* env = std::getenv("RETROTOOL_MP_REPLY_MAX_AGE");
    if (env && *env) {
        char* end = nullptr;
        unsigned long long v = std::strtoull(env, &end, 10);
        if (end != env) return (uint32_t)v;
    }
    return 32;
}

bool SvcVtReplyEnabled() {
    static const bool value = []() {
        const char* env = std::getenv("RETROTOOL_MP_VT_REPLY");
        return env == nullptr || *env == '\0' || env[0] != '0';
    }();
    return value;
}

long SvcReplyWaitMaxUs() {
    static const long value = []() {
        const char* env = std::getenv("RETROTOOL_MP_RECV_TIMEOUT_MAX_MS");
        if (env && *env) {
            const long ms = std::atol(env);
            if (ms >= 1 && ms <= 20) return ms * 1000L;
        }
        // r83: the host's reply-wait budget must cover at least one transport
        // round trip. The injected one-way delay is a configured transport
        // property (g_delayMs), so the budget is derived from it instead of a
        // fixed 8ms ceiling that is shorter than the 8ms RTT at 4ms one-way.
        long v = 8000L;
        if (g_delayMs > 0) {
            const long rttBase = 2L * (long)g_delayMs * 1000L + 2000L;
            if (rttBase + 4000L > v) v = rttBase + 4000L;
        }
        return v;
    }();
    return value;
}

void WriteU16(uint8_t* b, size_t o, uint16_t v) { b[o] = v & 0xFF; b[o + 1] = v >> 8; }
uint16_t ReadU16(const uint8_t* b, size_t o) { return (uint16_t)b[o] | ((uint16_t)b[o + 1] << 8); }

void SvcSendRaw(const uint8_t* data, int len) {
    const int sent = sendto(g_sock, (const char*)data, len, 0, (const sockaddr*)&g_peer, sizeof(g_peer));
    if (sent == len) ++g_netSent;
}

void FlushDelayed() {
    if (g_pendingFrames.empty()) return;
    const auto now = std::chrono::steady_clock::now();
    for (auto it = g_pendingFrames.begin(); it != g_pendingFrames.end(); ) {
        if (it->due <= now) {
            SvcSendRaw(it->data.data(), (int)it->data.size());
            it = g_pendingFrames.erase(it);
        } else {
            ++it;
        }
    }
}

void SvcSendControl(uint8_t kind) {
    uint8_t frame[17] = {};
    frame[0] = 'R'; frame[1] = 'T'; frame[2] = 'N'; frame[3] = 'L';
    std::memcpy(frame + 4, &g_token, 4);
    WriteU16(frame, 8, g_myClientId);
    WriteU16(frame, 10, (uint16_t)(1 - g_myClientId));
    WriteU16(frame, 12, 1);
    WriteU16(frame, 14, 2); // transport control, never fed to the Wi-Fi device
    frame[16] = kind;      // 1 = BUSY (client reply not ready), 2 = READY
    SvcSendRaw(frame, 17);
}

void RETRO_CALLCONV SvcSend(int flags, const void* buf, size_t len, uint16_t clientId) {
    (void)flags;
    if (!g_netReady || !buf || len == 0 || len > 65500) return;
    const uint8_t* payload = (const uint8_t*)buf;
    // Simulated LAN loss: only already-associated MP command/reply/ACK wire
    // types (1/2). Type-0 association/control helpers and RTNL control frames
    // stay lossless so a single startup drop cannot deadlock the experiment.
    if (g_lossPct > 0 && len >= 10 && (payload[9] == 1 || payload[9] == 2)) {
        g_lossState ^= g_lossState << 13;
        g_lossState ^= g_lossState >> 17;
        g_lossState ^= g_lossState << 5;
        ++g_lossCandidates;
        if ((int)(g_lossState % 100u) < g_lossPct) {
            ++g_lossDropped;
            return;
        }
    }
    if (g_myClientId == 0 && len >= 10 && payload[8] == 0 && payload[9] == 2 && len != 54) {
        g_stallRetryCmd.assign(payload, payload + len);
        uint16_t gm = len >= 50 ? (uint16_t)(payload[48] | ((uint16_t)payload[49] << 8)) : 0;
        LogExch('C', (uint16_t)len, gm, 0, Fnv64(payload + 10, (int)len - 10));
        if (g_preReadyGate && !g_gateBypass) {
            const uint64_t nowMs = GetTickCount64();
            const bool tooSoon = g_gateMinIntervalMs > 0 && g_lastGateSendMs != 0 &&
                nowMs - g_lastGateSendMs < (uint64_t)g_gateMinIntervalMs;
            if ((g_peerReadyKnown && !g_peerReady) || tooSoon) {
                if (g_hasPendingGateCmd) ++g_preGateDropped;
                g_pendingGateCmd.assign(payload, payload + len);
                g_hasPendingGateCmd = true;
                ++g_preGateHeld;
                return;
            }
            g_lastGateSendMs = nowMs;
            if (g_preReadyOneShot) {
                // A READY is only valid for one real host CMD. The next one
                // must wait for the client guest to toggle notready->ready
                // again after it has actually processed this CMD.
                if (g_peerReadyKnown) g_peerReady = false;
                else { g_peerReadyKnown = true; g_peerReady = false; }
            }
        }
    }
    if (g_busyProtocol && g_myClientId == 1 && len >= 10 && payload[9] == 1 && payload[8] == 0) {
        ++g_busySent;
        SvcSendControl(1);
        return;
    }
    if (g_busyProtocol && g_myClientId == 0 && len >= 10 && payload[9] == 2 && len != 54) {
        if (g_stopWait && g_hostExchangePending) {
            ++g_hostCmdSuppressed;
            return;
        }
        const bool sameExchange = g_hasLastHostCmd && g_lastHostCmd.size() == len &&
            std::memcmp(g_lastHostCmd.data(), payload, 8) == 0;
        if (!sameExchange) {
            g_lastHostCmd.assign(payload, payload + len);
            g_hasLastHostCmd = true;
            g_cmdReplayUsed = false;
        }
        if (g_stopWait) g_hostExchangePending = true;
    }
    if (g_suppressBlank && g_myClientId == 1 && len >= 10 && payload[9] == 1 && payload[8] == 0) {
        // Client game processed the CMD but its reply slot is not ready yet.
        // Keep the host exchange pending; do not deliver an AID0 blank reply.
        ++g_blankSuppressed;
        return;
    }
    uint32_t exchangeId = 0;
    bool v3 = false;
    if (g_useExchangeId && g_myClientId == 0 && len >= 10 && payload[9] == 2 && len != 54) {
        if (g_exchangeMulti) {
            const bool replay = g_forceReplayExchange != 0;
            uint64_t cmdTs = 0;
            std::memcpy(&cmdTs, payload, 8);
            const bool retrySame = !replay && g_lastAssignedCmdTsValid && g_lastAssignedCmdTs == cmdTs;
            if (replay) {
                exchangeId = g_forceReplayExchange;
                g_forceReplayExchange = 0;
            } else if (retrySame) {
                exchangeId = g_lastHostExchange;
            } else {
                exchangeId = ++g_hostNextExchange;
                ++g_exchangeAssigned;
                g_lastAssignedCmdTs = cmdTs;
                g_lastAssignedCmdTsValid = true;
                g_outstandingExchange.push_back(exchangeId);
                while (g_outstandingExchange.size() > 64) {
                    g_outstandingExchange.pop_front();
                    ++g_exchangeEvicted;
                }
            }
            g_lastHostExchange = exchangeId;
            uint64_t mapTs = 0;
            std::memcpy(&mapTs, payload, 8);
            bool mapped = false;
            for (auto& kv : g_tsToExchange) if (kv.first == mapTs) { kv.second = exchangeId; mapped = true; }
            if (!mapped) {
                g_tsToExchange.push_back({mapTs, exchangeId});
                while (g_tsToExchange.size() > 128) g_tsToExchange.pop_front();
            }
            g_lastHostCmd.assign(payload, payload + len);
            g_hasLastHostCmd = true;
        } else {
            if (g_hostPendingExchange == 0) {
                g_hostPendingExchange = ++g_hostNextExchange;
                ++g_exchangeAssigned;
            }
            exchangeId = g_hostPendingExchange;
        }
        v3 = true;
    } else if (g_useExchangeId && g_myClientId == 1 && len >= 10 && payload[9] == 1) {
        if (g_exchangeMulti) {
            // Bound when Wifi actually dequeues the CMD (MP_RecvHostPacket),
            // not guessed when the Reply is emitted.
            exchangeId = g_mp.LastSendExchange();
        } else {
            exchangeId = g_clientCurrentExchange;
        }
        if (exchangeId == 0) ++g_clientReplyZero;
        else ++g_clientReplyNonzero;
        v3 = true;
    }
    if (g_exchTrace && v3 && g_exchTraceCount < 2000) {
        ++g_exchTraceCount;
        std::fprintf(stderr, "[exchtrace] %s role=%u id=%u len=%zu type=%u aid=%u hash=%016llX\n",
                     g_myClientId == 0 ? "TXCMD" : "REPLY", g_myClientId, exchangeId, len,
                     (unsigned)payload[9], (unsigned)payload[8], (unsigned long long)Fnv64(payload, (int)len));
    }
    uint8_t frame[20 + 65500];
    frame[0] = 'R'; frame[1] = 'T'; frame[2] = 'N'; frame[3] = 'L';
    std::memcpy(frame + 4, &g_token, 4);
    WriteU16(frame, 8, g_myClientId);
    WriteU16(frame, 10, clientId);
    WriteU16(frame, 12, (uint16_t)(v3 ? len + 4 : len));
    WriteU16(frame, 14, v3 ? 3 : 1);
    if (v3) {
        std::memcpy(frame + 16, &exchangeId, 4);
        std::memcpy(frame + 20, buf, len);
    } else {
        std::memcpy(frame + 16, buf, len);
    }
    if (g_delayMs > 0) {
        // Transport-only latency injection. Hardware virtual time never sees
        // wall time; the delayed datagram is simply not handed to the device's
        // UDP poll until its host-side due time.
        PendingFrame p;
        p.due = std::chrono::steady_clock::now() + std::chrono::milliseconds(g_delayMs);
        p.data.assign(frame, frame + (v3 ? 20 : 16) + len);
        g_pendingFrames.push_back(std::move(p));
        ++g_delayedPackets;
        return;
    }
    SvcSendRaw(frame, (int)((v3 ? 20 : 16) + len));
}

extern "C" void RetroToolWifiReadyObserver(int ready, unsigned aid, unsigned mask) {
    if (g_readyGate && mask == 0) {
        // No valid host clientmask has been observed yet (Reset or an early
        // AIDLow write). Keep the probe path open so the first real CMD can
        // reach Wifi and teach us the authoritative mask.
        g_myAidReady = true;
        return;
    }
    g_myAidReady = ready != 0;
    const bool rising = g_myAidReady && !g_prevAidReady;
    if (rising) ++g_readyRises;
    if (g_readyTrace && g_myAidReady != g_prevAidReady)
        std::fprintf(stderr, "[rtws-ready] tick=%llu rising=%d held=%d aid=%u mask=%u\n",
                     (unsigned long long)GetTickCount64(), g_myAidReady ? 1 : 0,
                     g_hasHeldCmd ? 1 : 0, aid, mask);
    g_prevAidReady = g_myAidReady;
    if (g_busyProtocol && g_netReady && g_myClientId == 1 && g_myAidReady && mask != 0) {
        ++g_readySent;
        SvcSendControl(2);
    }
    if (g_readySignal && g_netReady && g_myClientId == 1 && rising && g_myAidReady && mask != 0) {
        ++g_readySignalSent;
        SvcSendControl(2);
    }
    if (g_preReadyGate && g_netReady && g_myClientId == 1) {
        const bool readyNow = g_myAidReady && mask != 0;
        if (readyNow != g_clientReadyActual) {
            g_clientReadyActual = readyNow;
            g_clientLastReadyMs = GetTickCount64();
            SvcSendControl(readyNow ? 2 : 3);
            if (readyNow) ++g_readyKeepalive; else ++g_notReadySent;
        }
    }
    if (g_readyGate && g_netReady && g_myClientId == 1 && g_myAidReady && g_hasHeldCmd) {
        g_mp.PacketReceived(g_heldCmd.data(), g_heldCmd.size(), g_heldSender);
        if (!g_replayLast) {
            g_heldCmd.clear();
            g_hasHeldCmd = false;
        }
        ++g_heldDelivered;
    }
}

void SvcPoll() {
    if (!g_netReady) return;
    FlushDelayed();
    for (int guard = 0; guard < 128; ++guard) {
        uint8_t frame[65536];
        sockaddr_in from;
        int fromLen = sizeof(from);
        int n = recvfrom(g_sock, (char*)frame, sizeof(frame), 0, (sockaddr*)&from, &fromLen);
        if (n == SOCKET_ERROR) {
            const int err = WSAGetLastError();
            if (err == WSAEWOULDBLOCK) return;
            if (err == WSAECONNRESET) continue;
            return;
        }
        if (n < 16) continue;
        if (frame[0] != 'R' || frame[1] != 'T' || frame[2] != 'N' || frame[3] != 'L') continue;
        uint32_t tok = 0;
        std::memcpy(&tok, frame + 4, 4);
        if (tok != g_token) continue;
        const uint16_t sender = ReadU16(frame, 8);
        const uint16_t dest = ReadU16(frame, 10);
        int len = ReadU16(frame, 12);
        if (len <= 0 || len > n - 16) continue;
        if (dest != 0xFFFF && dest != g_myClientId) continue;
        if (ReadU16(frame, 14) == 2 && len >= 1 && frame[16] == 4) {
            if (!g_peerGone) ++g_peerGoneFrames;
            g_peerGone = true;
            continue; // control frame, never feed it to the Wi-Fi device
        }
        int off = 16;
        uint32_t exchangeId = 0;
        bool v3 = false;
        if (g_useExchangeId && ReadU16(frame, 14) == 3) {
            if (len < 4) continue;
            std::memcpy(&exchangeId, frame + 16, 4);
            off = 20;
            len -= 4;
            if (len <= 0) continue;
            v3 = true;
        }
    if (g_busyProtocol && ReadU16(frame, 14) == 2) {
            const bool multiReady = g_exchangeMulti && g_hasLastHostCmd &&
                std::find(g_outstandingExchange.begin(), g_outstandingExchange.end(), g_lastHostExchange) != g_outstandingExchange.end() &&
                std::find(g_replayUsedExchange.begin(), g_replayUsedExchange.end(), g_lastHostExchange) == g_replayUsedExchange.end();
            if (g_myClientId == 0 && len >= 1 && frame[16] == 2 && g_hasLastHostCmd &&
                (!g_stopWait || g_hostExchangePending) &&
                (g_exchangeMulti ? multiReady :
                 (g_useExchangeId ? (g_hostPendingExchange != 0) : !g_cmdReplayUsed))) {
                ++g_cmdReplayed;
                if (g_useExchangeId) ++g_exchangeReplay;
                if (g_exchangeMulti) {
                    g_forceReplayExchange = g_lastHostExchange;
                    g_replayUsedExchange.push_back(g_lastHostExchange);
                }
                SvcSend(0, g_lastHostCmd.data(), g_lastHostCmd.size(), 1);
                if (!g_useExchangeId) g_cmdReplayUsed = true;
            }
            continue;
        }
        if (g_preReadyGate && ReadU16(frame, 14) == 2) {
            if (g_myClientId == 0 && len >= 1) {
                const uint8_t kind = frame[16];
                if (kind == 2) {
                    g_peerReady = true;
                    g_peerReadyKnown = true;
                    g_peerReadyLastMs = GetTickCount64();
                    const uint64_t nowGate = GetTickCount64();
                    const bool gateIntervalOk = g_gateMinIntervalMs == 0 || g_lastGateSendMs == 0 ||
                        nowGate - g_lastGateSendMs >= (uint64_t)g_gateMinIntervalMs;
                    if (g_hasPendingGateCmd && gateIntervalOk) {
                        std::vector<uint8_t> pending = g_pendingGateCmd;
                        g_hasPendingGateCmd = false;
                        g_gateBypass = true;
                        SvcSend(0, pending.data(), pending.size(), 1);
                        g_gateBypass = false;
                        g_lastGateSendMs = GetTickCount64();
                        if (g_preReadyOneShot) g_peerReady = false;
                        ++g_preGateReleased;
                    }
                } else if (kind == 3) {
                    g_peerReady = false;
                    g_peerReadyKnown = true;
                }
            }
            continue;
        }
        if (g_readySignal && ReadU16(frame, 14) == 2) {
            if (g_myClientId == 0 && len >= 1 && frame[16] == 2 && !g_mp.HasPendingRealReply() &&
                !g_stallRetryCmd.empty()) {
                ++g_readySignalReplayed;
                SvcSend(0, g_stallRetryCmd.data(), g_stallRetryCmd.size(), 1);
            }
            continue;
        }
        if (v3 && g_myClientId == 0 && len >= 10 && frame[off + 9] == 1) {
            bool match = exchangeId != 0 && exchangeId == g_hostPendingExchange;
            if (g_exchangeMulti) {
                auto it = std::find(g_outstandingExchange.begin(), g_outstandingExchange.end(), exchangeId);
                match = exchangeId != 0 && exchangeId == g_currentExpectedExchange && it != g_outstandingExchange.end();
                if (match) g_outstandingExchange.erase(it);
            }
            if (!match) {
                ++g_exchangeStale;
                continue;
            }
            ++g_exchangeMatched;
            if (g_exchTrace && g_exchTraceCount < 2000) {
                ++g_exchTraceCount;
                std::fprintf(stderr, "[exchtrace] ACCEPT role=0 id=%u len=%d type=%u aid=%u hash=%016llX\n",
                             exchangeId, len, (unsigned)frame[off + 9], (unsigned)frame[off + 8],
                             (unsigned long long)Fnv64(frame + off, len));
            }
            if (!g_exchangeMulti) g_hostPendingExchange = 0;
            std::memcpy(frame + off, &g_exchangeReplyTimestamp, 8);
        }
        if (v3 && g_myClientId == 1 && len >= 10 && frame[off + 9] == 2 && len != 54) {
            if (g_exchangeMulti) g_clientExchangeQueue.push_back(exchangeId);
            g_clientCurrentExchange = exchangeId;
        }
        const bool isCmd = len >= 10 && frame[off + 9] == 2;
        if (g_myClientId == 1 && isCmd && len != 54) {
            // r86 timeline: client received a host CMD (payload hash excludes the 10B MpState header)
            LogExch('r', (uint16_t)len, 0, (uint16_t)frame[off + 8],
                    Fnv64(frame + off + 10, len - 10));
        }
        if (g_exchTrace && v3 && g_myClientId == 1 && isCmd && len != 54 && g_exchTraceCount < 2000) {
            ++g_exchTraceCount;
            std::fprintf(stderr, "[exchtrace] RXCMD role=1 id=%u len=%d type=%u aid=%u hash=%016llX\n",
                         exchangeId, len, (unsigned)frame[off + 9], (unsigned)frame[off + 8],
                         (unsigned long long)Fnv64(frame + off, len));
        }
        if (g_stopWait && g_myClientId == 0 && len >= 10 && frame[off + 9] == 1) {
            if (!g_hostExchangePending) {
                ++g_staleReplyDropped;
                continue;
            }
            g_hostExchangePending = false;
        }
        // Gate only real host CMD payloads. ACKs are also Type::Cmd but carry
        // 44 data bytes (netpacket payload 54); the client needs ACKs even while
        // its reply slot is not ready, otherwise its game state stops advancing.
        if (!g_busyProtocol && g_readyGate && g_myClientId == 1 && isCmd && len != 54 && !g_myAidReady) {
            g_heldCmd.assign(frame + off, frame + off + len);
            g_heldSender = sender;
            g_hasHeldCmd = true;
            ++g_heldReplaced;
            if (g_replayLast) {
                g_mp.PacketReceived(frame + off, (size_t)len, sender);
            } else {
                continue;
            }
        } else if (!g_busyProtocol && g_readyGate && g_myClientId == 1 && isCmd && len != 54 && g_replayLast) {
            g_heldCmd.assign(frame + off, frame + off + len);
            g_heldSender = sender;
            g_hasHeldCmd = true;
        }
        g_mp.PacketReceived(frame + off, (size_t)len, sender, v3 ? exchangeId : 0);
        ++g_netRecv;
        g_netRecvBytes += len;
    }
}

uint8_t* ReplySlot(uint8_t* packets, int nclient) {
    return packets + (nclient - 1) * 1024;
}

} // namespace

extern "C" bool RetroWifiNetInit(int role, int portBase) {
    if (role <= 0 || role > 2 || portBase <= 0) return false;
    WSADATA wsa;
    if (WSAStartup(MAKEWORD(2, 2), &wsa) != 0) return false;
    g_myClientId = (uint16_t)(role - 1);
    g_token = 0x52540000u ^ (uint32_t)portBase;
    g_delayMs = 0;
    g_readyGate = false;
    g_peerGone = false;
    g_peerGoneFrames = 0;
    g_leaving = false;
    g_myAidReady = false;
    g_hasHeldCmd = false;
    g_heldCmd.clear();
    if (const char* rg = std::getenv("RETROTOOL_MP_VT_READY_GATE")) g_readyGate = rg[0] != '0';
    g_prevAidReady = g_myAidReady = false;
    // Open once so the first host CMD reaches the real Wi-Fi state machine,
    // which then supplies the authoritative clientmask via the observer.
    g_myAidReady = true;
    g_readyRises = 0;
    if (const char* rt = std::getenv("RETROTOOL_MP_READY_TRACE")) g_readyTrace = rt[0] != '0';
    if (const char* sb = std::getenv("RETROTOOL_MP_VT_SUPPRESS_BLANK")) g_suppressBlank = sb[0] != '0';
    // r88: blank-return was verified on MKDS 1/2/4/6ms 240s + Tetris DS 0ms
    // (3.78), so it is the default for the experimental service now.
    // RETROTOOL_MP_BLANK_RETURN_SVC=0 restores the previous wait-until-cap path.
    g_blankReturnSvc = true;
    if (const char* brs = std::getenv("RETROTOOL_MP_BLANK_RETURN_SVC"))
        g_blankReturnSvc = !(brs[0] == '0' || brs[0] == 'n' || brs[0] == 'N');
    if (const char* rp = std::getenv("RETROTOOL_MP_VT_REPLAY_LAST")) g_replayLast = rp[0] != '0';
    if (const char* bp = std::getenv("RETROTOOL_MP_VT_BUSY_PROTOCOL")) g_busyProtocol = bp[0] != '0';
    if (const char* sw = std::getenv("RETROTOOL_MP_VT_STOP_AND_WAIT")) g_stopWait = sw[0] != '0';
    if (const char* ex = std::getenv("RETROTOOL_MP_VT_EXCHANGE_ID")) g_useExchangeId = ex[0] != '0';
    if (const char* em = std::getenv("RETROTOOL_MP_VT_EXCHANGE_MULTI")) g_exchangeMulti = em[0] != '0';
    if (const char* et = std::getenv("RETROTOOL_MP_EXCHANGE_TRACE")) g_exchTrace = et[0] != '0';
    if (const char* rs = std::getenv("RETROTOOL_MP_VT_READY_SIGNAL")) g_readySignal = rs[0] != '0';
    if (const char* pr = std::getenv("RETROTOOL_MP_VT_PRE_READY_GATE")) g_preReadyGate = pr[0] != '0';
    if (const char* os = std::getenv("RETROTOOL_MP_PRE_READY_ONESHOT")) g_preReadyOneShot = os[0] == '1';
    if (const char* nb = std::getenv("RETROTOOL_MP_NONBLOCK_HOST_RX")) g_nonblockHostRx = nb[0] != '0';
    if (const char* gi = std::getenv("RETROTOOL_MP_GATE_MIN_INTERVAL_MS")) {
        int v = std::atoi(gi);
        if (v >= 0 && v <= 200) g_gateMinIntervalMs = v;
    }
    if (const char* srm = std::getenv("RETROTOOL_MP_STALL_RETRY_MS")) {
        int v = std::atoi(srm);
        if (v > 0 && v <= 100) g_stallRetryMs = v;
    }
    if (const char* d = std::getenv("RETROTOOL_NDSLINK_DELAY_MS")) {
        int v = std::atoi(d);
        if (v > 0) g_delayMs = v > 1000 ? 1000 : v;
    }
    g_lossPct = 0;
    g_lossCandidates = 0;
    g_lossDropped = 0;
    if (const char* lp = std::getenv("RETROTOOL_NDSLINK_LOSS_PCT")) {
        int v = std::atoi(lp);
        if (v > 0) g_lossPct = v > 100 ? 100 : v;
    }
    g_lossState = 0x9E3779B9u ^ (uint32_t)portBase ^ ((uint32_t)role << 24);
    if (g_lossState == 0) g_lossState = 0xA341316Cu;
    // r83: start the blocking reply wait at one RTT + margin when a transport
    // delay is configured (0ms keeps the historical 2ms start). The adaptive
    // growth in MP_RecvReplies still applies up to SvcReplyWaitMaxUs().
    if (g_delayMs > 0) {
        long base = 2L * (long)g_delayMs * 1000L + 2000L;
        const long mx = SvcReplyWaitMaxUs();
        if (base > mx) base = mx;
        g_adaptiveCapUs = base;
    }
    g_sock = socket(AF_INET, SOCK_DGRAM, IPPROTO_UDP);
    if (g_sock == INVALID_SOCKET) return false;
    // Parity with NdsLink.cs: the in-process transport requests 1 MiB UDP
    // buffers and disables Windows' per-port ICMP "connection reset" error.
    // Without these, a burst of host retries can overflow the default receive
    // buffer in the service process even though the same run in-process works.
    {
        const int size = 1 << 20;
        setsockopt(g_sock, SOL_SOCKET, SO_RCVBUF, (const char*)&size, sizeof(size));
        setsockopt(g_sock, SOL_SOCKET, SO_SNDBUF, (const char*)&size, sizeof(size));
        int len = (int)sizeof(g_sockRcvBuf);
        getsockopt(g_sock, SOL_SOCKET, SO_RCVBUF, (char*)&g_sockRcvBuf, &len);
        len = (int)sizeof(g_sockSndBuf);
        getsockopt(g_sock, SOL_SOCKET, SO_SNDBUF, (char*)&g_sockSndBuf, &len);
        DWORD disable = 0, returned = 0;
        WSAIoctl(g_sock, 0x9800000C /* SIO_UDP_CONNRESET */, &disable, sizeof(disable),
                 nullptr, 0, &returned, nullptr, nullptr);
    }
    sockaddr_in local = {};
    local.sin_family = AF_INET;
    local.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
    local.sin_port = htons((u_short)(portBase + g_myClientId));
    if (bind(g_sock, (sockaddr*)&local, sizeof(local)) != 0) {
        std::fprintf(stderr, "[rtws-net] bind %d failed err=%d\n", portBase + g_myClientId, WSAGetLastError());
        closesocket(g_sock); g_sock = INVALID_SOCKET;
        return false;
    }
    g_peer.sin_family = AF_INET;
    g_peer.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
    g_peer.sin_port = htons((u_short)(portBase + (1 - g_myClientId)));
    u_long nonblock = 1;
    ioctlsocket(g_sock, FIONBIO, &nonblock);
    g_netReady = true;
    g_mp.SetSendFn(SvcSend);
    g_mp.SetPollFn(SvcPoll);
    RetroToolWifiSetReadyObserver(RetroToolWifiReadyObserver);
    std::fprintf(stderr, "[rtws-net] role=%d local=%d peer=%d token=%08X\n",
                 role, portBase + g_myClientId, portBase + (1 - g_myClientId), g_token);
    return true;
}

extern "C" void RetroWifiNetBeginFrame(void) {
    BdFrameClose();
    if (g_netReady) g_mp.BeginFrame();
}

// Called by the service main loop when it is about to exit. Tell the peer
// once so its blocking wait returns immediately; best-effort UDP sendto.
extern "C" void RetroWifiNetNotifyLeaving(void) {
    if (!g_netReady || g_peerGone || g_leaving) return;
    g_leaving = true; // sender-side marker; peer_gone stat only means received
    std::fprintf(stderr, "[rtws-loss] pct=%d candidates=%llu dropped=%llu seed=%08X\n",
                 g_lossPct, g_lossCandidates, g_lossDropped, (unsigned)g_lossState);
    SvcSendControl(4);
}

extern "C" int RetroWifiNetPeerGone(void) {
    return g_peerGone ? 1 : 0;
}

extern "C" void RetroWifiNetStats(unsigned long long* sent, unsigned long long* recv,
                                  unsigned long long* recvBytes) {
    if (sent) *sent = g_netSent;
    if (recv) *recv = g_netRecv;
    if (recvBytes) *recvBytes = g_netRecvBytes;
}

extern "C" void RetroWifiNetMpStats(unsigned long long* other, unsigned long long* cmd,
                                     unsigned long long* replyReal, unsigned long long* replyBlank,
                                     unsigned long long* claimed, unsigned long long* oldReply,
                                     unsigned long long* blankSignal) {
    if (other) *other = g_mpOther;
    if (cmd) *cmd = g_mpCmd;
    if (replyReal) *replyReal = g_mpReplyReal;
    if (replyBlank) *replyBlank = g_mpReplyBlank;
    if (claimed) *claimed = g_mpClaim;
    if (oldReply) *oldReply = g_mpOldReply;
    if (blankSignal) *blankSignal = g_mpBlankSignal;
}

extern "C" void RetroWifiNetDelayStats(int* delayMs, unsigned long long* delayed, unsigned long long* pending) {
    if (delayMs) *delayMs = g_delayMs;
    if (delayed) *delayed = g_delayedPackets;
    if (pending) *pending = (unsigned long long)g_pendingFrames.size();
}

extern "C" void RetroWifiNetSocketStats(int* rcvBuf, int* sndBuf) {
    if (rcvBuf) *rcvBuf = g_sockRcvBuf;
    if (sndBuf) *sndBuf = g_sockSndBuf;
}

extern "C" void RetroWifiNetGateStats(int* readyGate, unsigned long long* heldReplaced, unsigned long long* heldDelivered) {
    if (readyGate) *readyGate = g_readyGate ? 1 : 0;
    if (heldReplaced) *heldReplaced = g_heldReplaced;
    if (heldDelivered) *heldDelivered = g_heldDelivered;
}

extern "C" unsigned long long RetroWifiNetBlankSuppressed(void) {
    return g_blankSuppressed;
}

extern "C" unsigned long long RetroWifiNetReadyRises(void) { return g_readyRises; }

namespace retro {
void fmt_log(retro_log_level, fmt::string_view, fmt::format_args) noexcept {}
bool set_warn_message(const char*) { return false; }
}

namespace melonDS { namespace Platform {

void MP_Begin(void*) {}
void MP_End(void*) {}

int MP_SendPacket(u8* data, int len, u64 timestamp, void*) {
    if (!g_netReady) return 0;
    ++g_mpOther;
    g_mp.SendPacket(MelonDsDs::Packet(data, len, timestamp, 0, MelonDsDs::Packet::Type::Other));
    return len;
}

int MP_SendCmd(u8* data, int len, u64 timestamp, void*) {
    if (!g_netReady) return 0;
    ++g_mpCmd;
    g_mp.SendPacket(MelonDsDs::Packet(data, len, timestamp, 0, MelonDsDs::Packet::Type::Cmd));
    return len;
}

int MP_SendAck(u8* data, int len, u64 timestamp, void*) {
    if (!g_netReady) return 0;
    ++g_mpCmd;
    g_mp.SendPacket(MelonDsDs::Packet(data, len, timestamp, 0, MelonDsDs::Packet::Type::Cmd));
    return len;
}

int MP_SendReplyEx(u8* data, int len, u64 timestamp, u16 aid, u32 exchange, void*) {
    if (!g_netReady) return 0;
    if (aid == 0 || len == 0) ++g_mpReplyBlank;
    else ++g_mpReplyReal;
    MelonDsDs::Packet reply(data, len, timestamp, (u8)aid, MelonDsDs::Packet::Type::Reply);
    reply.SetExchange(exchange);
    g_mp.SendPacket(reply);
    if (g_myClientId == 1) {
        LogExch('S', (uint16_t)len, 0, aid,
                (len > 0 && data) ? Fnv64((const uint8_t*)data, len) : 0ull);
    }
    return len;
}
int MP_SendReply(u8* data, int len, u64 timestamp, u16 aid, void* ud) {
    return MP_SendReplyEx(data, len, timestamp, aid, 0, ud);
}
u32 MP_GetLastSentExchange(void*) { return g_lastHostExchange; }
void MP_SetExpectedExchange(u32 exchange, void*) { g_currentExpectedExchange = exchange; }

static int Deconstruct(u8* data, u64* timestamp, std::optional<MelonDsDs::Packet>& p) {
    if (!p.has_value()) return 0;
    const uint64_t len = p->Length();
    std::memcpy(data, p->Data(), (size_t)std::min<uint64_t>(len, 2048));
    *timestamp = p->Timestamp();
    return (int)len;
}

int MP_RecvPacket(u8* data, u64* timestamp, void*) {
    if (!g_netReady) return 0;
    auto p = g_mp.NextPacket();
    return Deconstruct(data, timestamp, p);
}

int MP_RecvHostPacketEx(u8* data, u64* timestamp, u32* exchange, void*) {
    if (!g_netReady) return 0;
    if (g_peerGone) return 0; // peer left; let PumpFor/final frames finish fast
    if (!SvcVtReplyEnabled() && !g_nonblockHostRx) {
        const auto bdStart = std::chrono::steady_clock::now();
        auto p = g_mp.NextPacketBlock();
        const double bdUs = std::chrono::duration<double, std::micro>(
            std::chrono::steady_clock::now() - bdStart).count();
        g_bd.hostrxCalls++;
        g_bd.curHostrxCalls++;
        g_bd.hostrxUsTotal += bdUs;
        if (bdUs > g_bd.hostrxMaxUs) g_bd.hostrxMaxUs = bdUs;
        g_bd.hostrxHist[BdCallBucketUs(bdUs)]++;
        g_bd.frameHostrxUs += bdUs;
        if (p.has_value()) g_bd.hostrxOk++; else { g_bd.hostrxNone++; g_bd.curHostrxNone++; }
        if (exchange && p.has_value() && p->Exchange() != 0) *exchange = p->Exchange();
        return Deconstruct(data, timestamp, p);
    }
    for (;;) {
        auto p = g_mp.NextPacket();
        if (!p.has_value()) return 0;
        if (exchange && p->Exchange() != 0) *exchange = p->Exchange();
        if (g_exchangeMulti && p->PacketType() == MelonDsDs::Packet::Type::Cmd && p->Length() != 54) {
            if (!g_clientExchangeQueue.empty()) {
                g_clientCurrentExchange = g_clientExchangeQueue.front();
                g_clientExchangeQueue.pop_front();
            } else {
                g_clientCurrentExchange = 0;
            }
        }
        if (p->Length() > 2048) continue; // guard RXBuffer[2048], same as core ttver10
        return Deconstruct(data, timestamp, p);
    }
}
int MP_RecvHostPacket(u8* data, u64* timestamp, void* ud) {
    return MP_RecvHostPacketEx(data, timestamp, nullptr, ud);
}

void MP_PollNetpacket(void*) {
    if (g_netReady) g_mp.PollNetpacket();
}

static u64 g_ttExchTs = 0;
static bool g_ttVtBlankSeen = false;

bool MP_TryClaimReply(u8* packets, u16 clientbit, void*) {
    if (!g_netReady) return false;
    int nclient = 0;
    for (int i = 1; i < 16; ++i) if (clientbit & (1u << i)) { nclient = i; break; }
    if (!nclient) return false;
    const u64 ageMax = TtReplyMaxAge();
    const u64 minTs = g_ttExchTs >= ageMax ? g_ttExchTs - ageMax : 0;
    int nBlank = 0;
    for (;;) {
        auto op = g_mp.TakeReplyFor((uint8_t)nclient, &nBlank);
        if (!op.has_value()) break;
        if (op->Timestamp() < minTs) { ++g_mpOldReply; continue; }
        ++g_mpClaim;
        LogExch('R', (uint16_t)op->Length(), 0, (uint16_t)op->Aid(),
                Fnv64((const uint8_t*)op->Data(), (int)op->Length()));
        std::memcpy(ReplySlot(packets, nclient), op->Data(),
                    (size_t)std::min<uint64_t>(op->Length(), 1024));
        return true;
    }
    if (nBlank > 0) { g_ttVtBlankSeen = true; g_mpBlankSignal += (unsigned long long)nBlank; }
    return false;
}

bool MP_TakeBlankSignal(void*) {
    const bool seen = g_ttVtBlankSeen;
    g_ttVtBlankSeen = false;
    return seen;
}

u16 MP_RecvReplies(u8* packets, u64 timestamp, u16 aidmask, void*) {
    if (!g_netReady) return 0;
    if (g_peerGone) return 0; // peer left; do not block on replies that cannot come
    if (!SvcVtReplyEnabled()) {
        // ttver5d-compatible path: bounded wall-clock waiting inside the Wi-Fi
        // delay callback. Lockstep keeps hardware virtual time frozen while the
        // transport waits for a real peer packet, then the reply is consumed at
        // that same virtual instant. Starts at 2ms, grows only on empty timeouts
        // to at most 8ms; this is transport waiting, not an independent clock.
        const auto bdStart = std::chrono::steady_clock::now();
        unsigned long long bdOld = 0, bdBlank = 0, bdTimeouts = 0, bdOldAgeSum = 0, bdOldAgeMax = 0;
        unsigned long long bdAccepted = 0;
        const u64 ageMax = TtReplyMaxAge();
        const auto start = std::chrono::steady_clock::now();
        u16 ret = 0;
        int nPackets = 0;
        for (;;) {
            if ((ret & aidmask) == aidmask) break;
            const auto elapsedUs = std::chrono::duration_cast<std::chrono::microseconds>(
                std::chrono::steady_clock::now() - start).count();
            const long long remainUs = (long long)g_adaptiveCapUs - elapsedUs;
            if (remainUs <= 0) break;
            auto op = g_mp.NextPacketBlock((long)(remainUs > 200000 ? 200000 : remainUs));
            if (!op.has_value()) { ++bdTimeouts; break; }
            ++nPackets;
            const auto& p = *op;
            if (p.Timestamp() < timestamp - std::min<u64>(timestamp, ageMax)) {
                ++g_mpOldReply;
                ++bdOld;
                const u64 age = timestamp - p.Timestamp();
                bdOldAgeSum += age;
                if (age > bdOldAgeMax) bdOldAgeMax = age;
                continue;
            }
            if (p.PacketType() != MelonDsDs::Packet::Type::Reply) continue;
            if (p.Aid() == 0) {
                ++g_mpBlankSignal;
                ++bdBlank;
                if (g_blankReturnSvc && aidmask != 0 && (aidmask & (aidmask - 1)) == 0) {
                    ++g_blankEarly;
                    break;
                }
                continue;
            }
            ++g_mpClaim;
            ++bdAccepted;
            LogExch('R', (uint16_t)p.Length(), 0, (uint16_t)p.Aid(),
                    Fnv64((const uint8_t*)p.Data(), (int)p.Length()));
            ret |= (u16)(1u << p.Aid());
            std::memcpy(&packets[(p.Aid() - 1) * 1024], p.Data(),
                        (size_t)std::min<uint64_t>(p.Length(), 1024));
        }
        const double elapsedMs = std::chrono::duration<double, std::milli>(
            std::chrono::steady_clock::now() - start).count();
        if (nPackets == 0) {
            if (g_adaptiveCapUs < SvcReplyWaitMaxUs()) g_adaptiveCapUs += 1000;
        } else if ((ret & aidmask) == aidmask && elapsedMs < 1.0) {
            g_adaptiveCapUs = std::min(2000L, SvcReplyWaitMaxUs());
        }
        const double bdUs = std::chrono::duration<double, std::micro>(
            std::chrono::steady_clock::now() - bdStart).count();
        g_bd.replyCalls++;
        g_bd.curReplyCalls++;
        g_bd.replyUsTotal += bdUs;
        if (bdUs > g_bd.replyMaxUs) g_bd.replyMaxUs = bdUs;
        g_bd.replyHist[BdCallBucketUs(bdUs)]++;
        g_bd.frameReplyUs += bdUs;
        if ((ret & aidmask) == aidmask) g_bd.replyFull++;
        else if (ret == 0) g_bd.replyNone++;
        else g_bd.replyPartial++;
        g_bd.replyTimeouts += bdTimeouts;
        g_bd.curReplyTimeouts += bdTimeouts;
        if (bdTimeouts > 0) LogExch('T', (uint16_t)bdTimeouts, (uint16_t)ret, 0, 0);
        g_bd.replyPkts += (unsigned long long)nPackets;
        g_bd.replyOld += bdOld;
        g_bd.replyBlank += bdBlank;
        g_bd.replyAccepted += bdAccepted;
        g_bd.replyOldAgeSum += bdOldAgeSum;
        if (bdOldAgeMax > g_bd.replyOldAgeMax) g_bd.replyOldAgeMax = bdOldAgeMax;
        return ret;
    }
    g_ttExchTs = timestamp;

    g_exchangeReplyTimestamp = timestamp;
    g_ttVtBlankSeen = false;
    g_mp.PollNetpacket();
    u16 ret = 0;
    for (int nc = 1; nc < 16; ++nc) {
        const u16 bit = (u16)(1u << nc);
        if (!(aidmask & bit)) continue;
        if (MP_TryClaimReply(packets, bit, nullptr)) ret |= bit;
    }
    return ret;
}

} } // namespace melonDS::Platform

extern "C" void RetroWifiNetBusyStats(int* on, unsigned long long* busySent,
                                      unsigned long long* readySent, unsigned long long* replayed) {
    if (on) *on = g_busyProtocol ? 1 : 0;
    if (busySent) *busySent = g_busySent;
    if (readySent) *readySent = g_readySent;
    if (replayed) *replayed = g_cmdReplayed;
}

extern "C" void RetroWifiNetExchangeStats(int* on, unsigned* pending, unsigned long long* assigned,
                                          unsigned long long* matched, unsigned long long* stale,
                                          unsigned long long* replayed) {
    if (on) *on = g_useExchangeId ? 1 : 0;
    if (pending) *pending = g_hostPendingExchange;
    if (assigned) *assigned = g_exchangeAssigned;
    if (matched) *matched = g_exchangeMatched;
    if (stale) *stale = g_exchangeStale;
    if (replayed) *replayed = g_exchangeReplay;
}

extern "C" void RetroWifiNetClientReplyIdStats(unsigned long long* zero, unsigned long long* nonzero) {
    if (zero) *zero = g_clientReplyZero;
    if (nonzero) *nonzero = g_clientReplyNonzero;
}

// Review round 37: transport-only poll from the service main loop while the
// Wi-Fi device clock is stalled awaiting a real MP reply. Packets are only
// queued in MpState; the device consumes them when AdvanceTo resumes.
static unsigned long long g_stallPolls = 0;
static unsigned long long g_stallWakeRows = 0;

extern "C" void RetroWifiNetServicePoll(void) {
    if (!g_netReady) return;
    ++g_stallPolls;
    g_mp.PollNetpacket();
}

extern "C" bool RetroWifiNetHasPendingRealReply(void) {
    if (!g_netReady) return false;
    const bool has = g_mp.HasPendingRealReply();
    if (has) ++g_stallWakeRows;
    return has;
}

extern "C" void RetroWifiNetStallPollStats(unsigned long long* polls, unsigned long long* wakeRows) {
    if (polls) *polls = g_stallPolls;
    if (wakeRows) *wakeRows = g_stallWakeRows;
}

extern "C" void RetroWifiNetStallPoll(int active) {
    if (!g_netReady) return;
    g_mp.PollNetpacket();
    if (!active) {
        g_stallRetryRunning = false;
        if (g_hasPendingGateCmd) {
            g_hasPendingGateCmd = false;
            ++g_preGateDropped;
        }
        return;
    }
    if (g_myClientId != 0 || g_stallRetryMs <= 0 || g_stallRetryCmd.empty()) return;
    const uint64_t now = GetTickCount64();
    if (!g_stallRetryRunning) {
        g_stallRetryRunning = true;
        g_stallRetryNext = now + (uint64_t)g_stallRetryMs;
        return;
    }
    if (now >= g_stallRetryNext) {
        g_stallRetryNext = now + (uint64_t)g_stallRetryMs;
        ++g_stallRetrySends;
        SvcSend(0, g_stallRetryCmd.data(), g_stallRetryCmd.size(), 1);
    }
}

extern "C" void RetroWifiNetMaintenance(void) {
    if (!g_netReady || !g_preReadyGate) return;
    const uint64_t now = GetTickCount64();
    if (g_myClientId == 1) {
        if (!g_preReadyOneShot && g_clientReadyActual && now - g_clientLastReadyMs >= 2) {
            // Keepalive: READY is a level, refreshed often enough that the
            // host always has a fresh one-shot token when its CMD is ready.
            g_clientLastReadyMs = now;
            ++g_readyKeepalive;
            SvcSendControl(2);
        }
    } else if (g_myClientId == 0) {
        if (!g_preReadyOneShot && g_peerReady && now - g_peerReadyLastMs > 12) {
            g_peerReady = false; // stale token; wait for the next keepalive
            ++g_peerReadyExpired;
        }
        if (g_preReadyGate && g_hasPendingGateCmd && g_peerReady &&
            (g_gateMinIntervalMs == 0 || now - g_lastGateSendMs >= (uint64_t)g_gateMinIntervalMs)) {
            std::vector<uint8_t> pending = g_pendingGateCmd;
            g_hasPendingGateCmd = false;
            g_gateBypass = true;
            SvcSend(0, pending.data(), pending.size(), 1);
            g_gateBypass = false;
            g_lastGateSendMs = now;
            if (g_preReadyOneShot) g_peerReady = false;
            ++g_preGateReleased;
        }
    }
}

extern "C" void RetroWifiNetStallRetryStats(int* on, unsigned long long* sends) {
    if (on) *on = g_stallRetryMs;
    if (sends) *sends = g_stallRetrySends;
}

extern "C" void RetroWifiNetReadySignalStats(int* on, unsigned long long* sent, unsigned long long* replayed) {
    if (on) *on = g_readySignal ? 1 : 0;
    if (sent) *sent = g_readySignalSent;
    if (replayed) *replayed = g_readySignalReplayed;
}

extern "C" void RetroWifiNetPreReadyStats(int* on, unsigned long long* held, unsigned long long* released,
                                          unsigned long long* dropped, unsigned long long* keepalive,
                                          unsigned long long* notReady, unsigned long long* expired) {
    if (on) *on = g_preReadyGate ? 1 : 0;
    if (held) *held = g_preGateHeld;
    if (released) *released = g_preGateReleased;
    if (dropped) *dropped = g_preGateDropped;
    if (keepalive) *keepalive = g_readyKeepalive;
    if (notReady) *notReady = g_notReadySent;
    if (expired) *expired = g_peerReadyExpired;
}

extern "C" void RetroWifiNetDumpExchLog(void) {
    const char* path = std::getenv("RETROTOOL_MP_EXCH_DUMP");
    if (!path || !*path) return;
    char buf[1200];
    std::snprintf(buf, sizeof(buf), "%s.svc%u", path, (unsigned)(g_myClientId + 1));
    FILE* f = std::fopen(buf, "w");
    if (!f) return;
    std::fprintf(f, "kind\tms\tlen\tmask\taid\thash\n");
    for (const auto& r : g_exchLog) {
        std::fprintf(f, "%c\t%llu\t%u\t%u\t%u\t%016llX\n", r.kind,
                     (unsigned long long)r.ms, (unsigned)r.len, (unsigned)r.mask,
                     (unsigned)r.aid, (unsigned long long)r.hash);
    }
    std::fclose(f);
}

// L2 transport-only test hooks (not wired into the production service main;
// a separate unit-test executable links this object directly). They exercise
// the same MpState/RTNL send/poll/delay path used by the service, without
// requiring a game or Wifi register setup.
extern "C" int RetroWifiNetTestReady(void) { return g_netReady ? 1 : 0; }
extern "C" void RetroWifiNetTestFlush(void) { if (g_netReady) SvcPoll(); }
extern "C" int RetroWifiNetTestSendRaw(unsigned type, unsigned aid, const unsigned char* data,
                                        int len, unsigned long long ts, unsigned exchange) {
    if (!g_netReady || !data || len <= 0 || len > 2048) return 0;
    Packet p(data, (uint64_t)len, (uint64_t)ts, (uint8_t)aid, (Packet::Type)type);
    p.SetExchange(exchange);
    g_mp.SendPacket(p);
    return 1;
}
extern "C" int RetroWifiNetTestPollAndTake(unsigned char* outData, int cap, unsigned long long* outTs,
                                           unsigned* outAid, unsigned* outType, unsigned* outExchange) {
    if (!g_netReady || !outData || cap <= 0) return 0;
    g_mp.PollNetpacket();
    auto p = g_mp.NextPacket();
    if (!p.has_value()) return 0;
    if ((int)p->Length() > cap) return -1;
    std::memcpy(outData, p->Data(), (size_t)p->Length());
    if (outTs) *outTs = p->Timestamp();
    if (outAid) *outAid = p->Aid();
    if (outType) *outType = (unsigned)p->PacketType();
    if (outExchange) *outExchange = p->Exchange();
    return (int)p->Length();
}
extern "C" int RetroWifiNetTestHasPendingRealReply(void) {
    return (g_netReady && g_mp.HasPendingRealReply()) ? 1 : 0;
}
extern "C" void RetroWifiNetTestInjectRaw(const unsigned char* buf, int len, unsigned sender) {
    if (g_netReady && buf && len > 0) g_mp.PacketReceived(buf, (size_t)len, (uint16_t)sender, 0);
}
extern "C" int RetroWifiNetTestTakeReplyFor(unsigned aid, unsigned char* outData, int cap, unsigned long long* outTs,
                                            unsigned* outAid, unsigned* outExchange, int* blankCount) {
    if (!g_netReady || !outData || cap <= 0) return 0;
    auto p = g_mp.TakeReplyFor((uint8_t)aid, blankCount);
    if (!p.has_value()) return 0;
    if ((int)p->Length() > cap) return -1;
    std::memcpy(outData, p->Data(), (size_t)p->Length());
    if (outTs) *outTs = p->Timestamp();
    if (outAid) *outAid = p->Aid();
    if (outExchange) *outExchange = p->Exchange();
    return (int)p->Length();
}

// r83: dump the blocking-wait counters collected above (once, at service exit).
extern "C" void RetroWifiNetDumpBlockDiag(void) {
    BdFrameClose(); // close the last (partial) frame
    std::printf("[rtws] blk_reply calls=%llu full=%llu partial=%llu none=%llu timeouts=%llu pkts=%llu "
                "accepted=%llu old=%llu blank=%llu oldage_avg=%.0f oldage_max=%llu "
                "us_total=%.0f us_max=%.0f avg_us=%.0f hist_us=",
                g_bd.replyCalls, g_bd.replyFull, g_bd.replyPartial, g_bd.replyNone, g_bd.replyTimeouts,
                g_bd.replyPkts, g_bd.replyAccepted, g_bd.replyOld, g_bd.replyBlank,
                g_bd.replyOld ? (double)g_bd.replyOldAgeSum / (double)g_bd.replyOld : 0.0,
                g_bd.replyOldAgeMax, g_bd.replyUsTotal, g_bd.replyMaxUs,
                g_bd.replyCalls ? g_bd.replyUsTotal / (double)g_bd.replyCalls : 0.0);
    for (int i = 0; i < 10; ++i) std::printf("%s%llu", i ? "," : "", g_bd.replyHist[i]);
    std::printf("\n");
    std::printf("[rtws] blk_hostrx calls=%llu ok=%llu none=%llu us_total=%.0f us_max=%.0f avg_us=%.0f hist_us=",
                g_bd.hostrxCalls, g_bd.hostrxOk, g_bd.hostrxNone, g_bd.hostrxUsTotal, g_bd.hostrxMaxUs,
                g_bd.hostrxCalls ? g_bd.hostrxUsTotal / (double)g_bd.hostrxCalls : 0.0);
    for (int i = 0; i < 10; ++i) std::printf("%s%llu", i ? "," : "", g_bd.hostrxHist[i]);
    std::printf("\n");
    std::printf("[rtws] blk_frame frames=%llu with_wait=%llu both=%llu wait_us_total=%.0f wait_us_max=%.0f "
                "reply_us_total=%.0f hostrx_us_total=%.0f hist_frame_us=",
                g_bd.frames, g_bd.frameWithWait, g_bd.frameBothWait, g_bd.frameTotalUs, g_bd.frameMaxUs,
                g_bd.replyUsTotal, g_bd.hostrxUsTotal);
    for (int i = 0; i < 12; ++i) std::printf("%s%llu", i ? "," : "", g_bd.frameHist[i]);
    std::printf(" hist_reply_us=");
    for (int i = 0; i < 12; ++i) std::printf("%s%llu", i ? "," : "", g_bd.frameReplyHist[i]);
    std::printf("\n");
    std::printf("[rtws] blk_misc adaptive_cap_us=%ld reply_accepted_total=%llu old_reply_total=%llu blank_early=%llu blank_return_svc=%d\n",
                g_adaptiveCapUs, g_mpClaim, g_mpOldReply, g_blankEarly, g_blankReturnSvc ? 1 : 0);
    // r85: bounded list of frames whose total blocking exceeded 20ms.
    std::printf("[rtws] blk_slow count=%llu listed=%zu (f wait_us reply_us hostrx_us rc rt hc hn)\n",
                g_bd.slowCount, g_bd.slow.size());
    const size_t nSlow = g_bd.slow.size() < 40 ? g_bd.slow.size() : 40;
    for (size_t i = 0; i < nSlow; ++i) {
        const SlowFrameRec& s = g_bd.slow[i];
        std::printf("[rtws] blk_slow f=%llu wait=%.0f reply=%.0f hostrx=%.0f rc=%llu rt=%llu hc=%llu hn=%llu tick=%llu\n",
                    s.frame, s.waitUs, s.replyUs, s.hostrxUs, s.replyCalls, s.replyTimeouts,
                    s.hostrxCalls, s.hostrxNone, s.tick);
    }
}
