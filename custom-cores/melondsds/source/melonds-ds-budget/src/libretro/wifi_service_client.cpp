// RetroTool independent NDS Wi-Fi service client (stage 1).
// The core attaches to the service's shared memory and lets the service's
// QPC-anchored virtual clock (ARM7 33.513982 MHz units) pace emulation.
#include "retrotool_wifi_service.h"

#include <windows.h>
#include <cstdio>
#include <cstdlib>
#include <cstring>

namespace {
using namespace retrotool::wifi_service;

Shared* g_shared = nullptr;
HANDLE g_hMap = nullptr;
void* g_view = nullptr;
bool g_tried = false;
uint32_t g_seq = 0;
uint32_t g_rpcSeq = 0;
uint64_t g_lastPace = 0;
bool g_haveLast = false;
uint64_t g_waitCalls = 0;
uint64_t g_waitUs = 0;
uint64_t g_maxLagUs = 0;
int g_behindSamples = 0;
uint64_t g_leadCycles = 0;
uint64_t g_leadOutstanding = 0;
bool g_leadInit = false;
bool g_leadAvailable = false;

uint64_t QpcNow() {
    LARGE_INTEGER v;
    QueryPerformanceCounter(&v);
    return (uint64_t)v.QuadPart;
}

uint64_t QpcToUs(uint64_t delta, uint64_t freq) {
    if (!freq) return 0;
    return (uint64_t)((__int128)delta * 1000000 / (__int128)freq);
}

Shared* TryAttach() {
    if (g_tried) return g_shared;
    g_tried = true;
    char name[512];
    DWORD n = GetEnvironmentVariableA("RETROTOOL_WIFI_SERVICE_MAP", name, (DWORD)sizeof(name));
    if (n == 0 || n >= sizeof(name)) return nullptr;

    // The launcher normally starts the service first; tolerate a short race.
    for (int i = 0; i < 200; ++i) {
        g_hMap = OpenFileMappingA(FILE_MAP_ALL_ACCESS, FALSE, name);
        if (g_hMap) break;
        Sleep(1);
    }
    if (!g_hMap) {
        std::fprintf(stderr, "[rtws] open mapping failed (%lu): %s\n", GetLastError(), name);
        return nullptr;
    }
    g_view = MapViewOfFile(g_hMap, FILE_MAP_ALL_ACCESS, 0, 0, kSharedSize);
    if (!g_view) {
        std::fprintf(stderr, "[rtws] MapViewOfFile failed: %lu\n", GetLastError());
        return nullptr;
    }
    Shared* s = (Shared*)g_view;
    for (int i = 0; i < 1000; ++i) {
        if (__atomic_load_n(&s->magic, __ATOMIC_ACQUIRE) == kMagic) break;
        Sleep(1);
    }
    if (__atomic_load_n(&s->magic, __ATOMIC_ACQUIRE) != kMagic ||
        s->version != kVersion || s->struct_size != sizeof(Shared)) {
        std::fprintf(stderr, "[rtws] bad ABI magic=%08X version=%u size=%u/%zu\n",
                     s->magic, s->version, s->struct_size, sizeof(Shared));
        return nullptr;
    }
    g_shared = s;
    const char* leadEnv = std::getenv("RETROTOOL_WIFI_SERVICE_LEAD_US");
    std::fprintf(stderr, "[rtws] attached pid=%lu role=%u map=%s lead_env_us=%s\n",
                 s->service_pid, s->role, name, leadEnv ? leadEnv : "0");
    return s;
}

void Connect(Shared* s, uint64_t startCycles) {
    const uint64_t beforeRequest = QpcNow();
    store64(&s->start_cycles, startCycles);
    const uint32_t seq = load32(&s->connect_seq) + 1;
    store32(&s->connect_seq, seq);
    LARGE_INTEGER f;
    QueryPerformanceFrequency(&f);
    const uint64_t t0 = QpcNow();
    for (;;) {
        if (load32(&s->ack_seq) == seq) break;
        if (QpcToUs(QpcNow() - t0, (uint64_t)f.QuadPart) > 2000000ull) {
            std::fprintf(stderr, "[rtws] connect timeout seq=%u\n", seq);
            break;
        }
        // Busy-spin: SwitchToThread/Sleep(1) overshoots by tens of ms in this
        // environment and turned every re-anchor into a 75 ms freeze.
        YieldProcessor();
    }
    // The service anchored its epoch when it saw the request; by the time this
    // thread wakes up, the service clock has already advanced by the wake-up
    // latency. Shift the start forward by that latency so the clock equals
    // startCycles at the instant the core resumes. Otherwise the stale lead
    // would let the core burst a whole frame without ever being paced.
    const uint64_t now = QpcNow();
    const uint64_t oldStart = load64(&s->start_cycles);
    const uint64_t cur = VirtualCyclesAt(s, now);
    const uint64_t elapsed = cur > oldStart ? cur - oldStart : 0;
    const uint64_t shifted = startCycles > elapsed ? startCycles - elapsed : 0;
    store64(&s->start_cycles, shifted);
    g_seq = seq;
    // Do not log here: even one stderr write after the service anchored its
    // epoch was measured at 75 ms under redirected stdio, which looked like a
    // huge clock lead and caused re-anchor storms. Final counters live in the
    // service's shared block instead.
    (void)beforeRequest;
}
} // namespace

extern "C" void RetroToolWifiServicePace(uint64_t sysTimestamp) {
    Shared* s = g_shared ? g_shared : TryAttach();
    if (!s) return;
    // 3.73/3.81: the frontend already paces the core. Letting the service's
    // QPC-derived virtual clock block the emulation thread as well created
    // two wall-clock pace owners, stretched every frame to ~16.7ms and blocked
    // the catch-up burst needed after a long MP wait. Default off for the HW
    // service path; RETROTOOL_WIFI_SERVICE_PACE=1 restores the old pacing.
    // Device time stays driven only by MmioAt/AdvanceTo; the heartbeat is
    // still published for the experimental stall path.
    static const bool paceDisabled = []() {
        const char* env = std::getenv("RETROTOOL_WIFI_SERVICE_PACE");
        return env == nullptr || *env == '\0' || env[0] != '1';
    }();
    if (paceDisabled) {
        static uint64_t lastHeartbeat = 0;
        if (sysTimestamp - lastHeartbeat >= kArm7ClockHz / 16000ull) {
            lastHeartbeat = sysTimestamp;
            store64(&s->cpu_sys_cycles, sysTimestamp);
            add64(&s->cpu_heartbeat, 1);
        }
        return;
    }
    if (!g_leadInit) {
        g_leadInit = true;
        const char* env = std::getenv("RETROTOOL_WIFI_SERVICE_LEAD_US");
        if (env && *env) {
            long us = std::strtol(env, nullptr, 10);
            if (us > 0 && us <= 50000) {
                g_leadCycles = (uint64_t)us * kArm7ClockHz / 1000000ull;
                g_leadAvailable = g_leadCycles > 0;
            }
        }
    }

    // Get called at every NDS scheduling slice (~64 cycles); pace at most
    // every 256 ARM7 cycles (~7.6 us) which matches the Wi-Fi 8 us tick.
    if (g_haveLast && sysTimestamp >= g_lastPace && sysTimestamp - g_lastPace < 256) return;

    if (!g_haveLast || sysTimestamp < g_lastPace) {
        Connect(s, sysTimestamp);
        g_leadOutstanding = g_leadCycles; // initial credit: let client burst up to one lead ahead of the wall clock
        g_haveLast = true;
        g_lastPace = sysTimestamp;
        return;
    }
    g_lastPace = sysTimestamp;
    LARGE_INTEGER f;
    QueryPerformanceFrequency(&f);
    const uint64_t freq = (uint64_t)f.QuadPart;
    uint64_t target = VirtualCyclesAt(s, QpcNow()) + g_leadCycles;
    static const bool dbg = []() {
        const char* e = std::getenv("RETROTOOL_WIFI_SERVICE_LOG");
        return e && *e && *e != '0';
    }();
    static int dbgCount = 0;
    // Re-anchor when the service clock is far AHEAD of emulation (e.g. while the
    // core was halted/loading after the previous connect). A free-running clock
    // that is tens of ms ahead would never exert back-pressure because the core
    // would remain behind it even while bursting a whole frame. Re-anchoring
    // keeps the service as the rate master without accumulating a stale offset.
    constexpr uint64_t kRearmAheadCycles = kArm7ClockHz * 3 / 1000; // 3 ms
    if (target > sysTimestamp + kRearmAheadCycles + g_leadOutstanding) {
        if (++g_behindSamples >= 4) {
            g_behindSamples = 0;
            if (dbg) std::fprintf(stderr, "[rtws-pace] REANCHOR sys=%llu target=%llu ahead_us=%llu samples=%d\n",
                                  (unsigned long long)sysTimestamp, (unsigned long long)target,
                                  (unsigned long long)((target - sysTimestamp) * 1000000ull / kArm7ClockHz),
                                  g_behindSamples);
            // target includes g_leadCycles. Anchor V so target == sysTimestamp
            // holds again once the core resumes; if the core has not yet
            // accumulated the full lead, keep the remaining credit so it can
            // still burst ahead on the first real frames.
            uint64_t anchor = sysTimestamp;
            if (sysTimestamp > g_leadCycles) {
                anchor = sysTimestamp - g_leadCycles;
                g_leadOutstanding = 0;
            } else {
                g_leadOutstanding = g_leadCycles;
            }
            Connect(s, anchor);
            g_lastPace = sysTimestamp;
            return;
        }
        return;
    }
    g_behindSamples = 0;
    if (g_leadOutstanding && target <= sysTimestamp + kRearmAheadCycles) g_leadOutstanding = 0;
    if (dbg && dbgCount < 24) {
        std::fprintf(stderr, "[rtws-pace] sys=%llu target=%llu delta=%lld\n",
                     (unsigned long long)sysTimestamp, (unsigned long long)target,
                     (long long)(sysTimestamp - target));
        ++dbgCount;
    }
    if (sysTimestamp > target) {
        const uint64_t waitStart = QpcNow();
        for (;;) {
            target = VirtualCyclesAt(s, QpcNow()) + g_leadCycles;
            if (target >= sysTimestamp) break;
            const uint64_t lag = sysTimestamp - target;
            const uint64_t lagUs = lag * 1000000ull / kArm7ClockHz;
            (void)lagUs;
            YieldProcessor();
            if (load32(&s->stop_requested)) break;
            if (QpcToUs(QpcNow() - waitStart, freq) > 500000ull) break; // never freeze forever
        }
        const uint64_t waited = QpcToUs(QpcNow() - waitStart, freq);
        ++g_waitCalls;
        g_waitUs += waited;
        if (waited > g_maxLagUs) g_maxLagUs = waited;
        if (dbg && dbgCount < 40) {
            std::fprintf(stderr, "[rtws-pace] WAITED sys=%llu target=%llu waited_us=%llu\n",
                         (unsigned long long)sysTimestamp, (unsigned long long)target,
                         (unsigned long long)waited);
            ++dbgCount;
        }
        store64(&s->cpu_wait_calls, g_waitCalls);
        store64(&s->cpu_wait_us, g_waitUs);
        store64(&s->cpu_max_lag_us, g_maxLagUs);
    }
    // Heartbeat: cheap enough at ~130k/s? Write only when virtual time moved >500 us.
    static uint64_t lastHeartbeatCycles = 0;
    // Round 40: the service reads this heartbeat when resuming a stalled
    // device clock without catch-up. 0.5ms staleness was enough to pull a
    // few stray ticks back in; 64us keeps the resume timestamp accurate.
    if (sysTimestamp - lastHeartbeatCycles >= kArm7ClockHz / 16000ull) {
        lastHeartbeatCycles = sysTimestamp;
        store64(&s->cpu_sys_cycles, sysTimestamp);
        add64(&s->cpu_heartbeat, 1);
    }
}

extern "C" void RetroToolWifiServiceShutdown(void) {
    if (g_shared) store32(&g_shared->stop_requested, 1);
}

extern "C" uint32_t RetroToolWifiServiceRpc(uint32_t op, uint32_t addr, uint32_t value,
                                            uint64_t arg, uint64_t* aux) {
    Shared* s = g_shared ? g_shared : TryAttach();
    if (!s) return 0xFFFFFFFFu;
    WifiRpcRings* r = RpcRingsOf(s);
    const uint32_t myseq = ++g_rpcSeq;
    WifiRpcMsg m = {};
    m.code = op;
    m.seq = myseq;
    m.addr = addr;
    m.value = value;
    m.arg = arg;
    const uint32_t tail = load32(&r->cmd_tail);
    r->cmds[tail % kRpcRingEntries] = m;
    store32(&r->cmd_tail, tail + 1);
    LARGE_INTEGER f;
    QueryPerformanceFrequency(&f);
    const uint64_t t0 = QpcNow();
    for (;;) {
        const uint32_t head = load32(&r->evt_head);
        const uint32_t etail = load32(&r->evt_tail);
        if (head != etail) {
            WifiRpcMsg e = r->evts[head % kRpcRingEntries];
            store32(&r->evt_head, head + 1);
            if (e.seq != myseq) continue;
            if (aux) *aux = e.aux;
            if (e.code == kWifiEvtError) return 0xFFFFFFFEu;
            if (e.code == kWifiEvtReadResult || e.code == kWifiEvtWriteAck) return e.value;
            return e.code;
        }
        if (QpcToUs(QpcNow() - t0, (uint64_t)f.QuadPart) > 2000000ull) return 0xFFFFFFFDu;
        YieldProcessor();
    }
}

extern "C" bool RetroToolWifiServiceWrite16Async(uint32_t addr, uint32_t value) {
    Shared* s = g_shared ? g_shared : TryAttach();
    if (!s) return false;
    WifiRpcRings* r = RpcRingsOf(s);
    // Async writes don't need their acknowledgements; drain stale events so a
    // later synchronous read still has a free response slot.
    const uint32_t et = load32(&r->evt_tail);
    if (load32(&r->evt_head) != et) store32(&r->evt_head, et);
    uint32_t tail = load32(&r->cmd_tail);
    while ((uint32_t)(tail - load32(&r->cmd_head)) >= kRpcRingEntries) {
        YieldProcessor();
        tail = load32(&r->cmd_tail);
    }
    WifiRpcMsg m = {};
    m.code = kWifiOpWrite16;
    m.seq = ++g_rpcSeq;
    m.addr = addr;
    m.value = value;
    r->cmds[tail % kRpcRingEntries] = m;
    store32(&r->cmd_tail, tail + 1);
    return true;
}

extern "C" bool RetroToolWifiServiceTakeIrq(void) {
    if (!g_shared) return false;
    static uint64_t lastSeq = 0;
    const uint64_t cur = load64(WifiIrqSeqPtr(g_shared));
    if (cur == lastSeq) return false;
    lastSeq = cur;
    return true;
}

extern "C" uint64_t RetroToolWifiServiceNextDeadlineCycles(void) {
    Shared* s = g_shared ? g_shared : TryAttach();
    if (!s) return UINT64_MAX;
    const uint64_t v = load64(WifiNextDeadlinePtr(s));
    return v == 0 ? UINT64_MAX : v;
}

extern "C" bool RetroToolWifiServiceAdvanceTo(uint64_t timestamp) {
    const uint32_t r = RetroToolWifiServiceRpc(kWifiOpAdvanceTo, 0, 0, timestamp, nullptr);
    return r == kWifiEvtTimeAdvanced;
}

// r83 diagnostics: latest guest SysTimestamp published by the heartbeat (64us
// granularity). Read-only; used by the diagnostic probe to compare guest
// virtual time against wall time. Returns 0 until the service is attached.
extern "C" uint64_t RetroToolWifiServiceCpuSysCycles(void) {
    Shared* s = g_shared ? g_shared : TryAttach();
    if (!s) return 0;
    return load64(&s->cpu_sys_cycles);
}

extern "C" bool RetroToolWifiServiceFrameBoundary(void) {
    // One transport-only notification per emulated frame. It resets mp.cpp's
    // per-frame network wait budget and expires the 3s handshake window on
    // wall time; it does not advance the Wi-Fi device clock.
    if (!g_shared) return false;
    return RetroToolWifiServiceRpc(kWifiOpBeginFrame, 0, 0, 0, nullptr) == kWifiEvtFrameAck;
}

extern "C" bool RetroToolWifiServiceLoadFirmware(const void* header, unsigned int length, uint64_t timestamp) {
    if (!header || length > 512) return false;
    const unsigned char* p = (const unsigned char*)header;
    for (unsigned int off = 0; off < length; off += 4) {
        uint32_t word = 0;
        const unsigned int n = length - off >= 4 ? 4 : length - off;
        std::memcpy(&word, p + off, n);
        const uint32_t r = RetroToolWifiServiceRpc(kWifiOpFirmwareWord, off, word, 0, nullptr);
        if (r != kWifiEvtWriteAck) return false;
    }
    return RetroToolWifiServiceRpc(kWifiOpFirmwareFinish, 0, 0, timestamp, nullptr) == kWifiEvtWriteAck;
}
