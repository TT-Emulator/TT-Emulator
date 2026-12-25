// S2.3 -> M1 lockstep: service owns the real melonDS Wifi state machine and a
// deterministic device clock measured in NDS ARM7/master cycles. The clock
// never advances from host QPC; it advances only through MmioAt/AdvanceTo.
#include "IWifiHost.h"
#include "Wifi.h"
#include "SPI_Firmware.h"
#include "Platform.h"

#include <cstdint>
#include <cstdarg>
#include <cstdio>
#include <cstring>
#include <cstdlib>
#include <vector>
#include <windows.h>

extern "C" void RetroWifiNetNotifyAidLow(unsigned int value);
extern "C" bool RetroToolWifiTakeStallRequest(void);

namespace {

uint64_t* g_irqMailbox = nullptr;
constexpr uint64_t kNoDeadline = UINT64_MAX;

bool WifiDbg() {
    static const bool on = []() {
        const char* e = std::getenv("RETROTOOL_WIFI_SERVICE_DEBUG");
        return e && e[0] == '1';
    }();
    return on;
}

bool WifiTrace() {
    static const bool on = []() {
        const char* e = std::getenv("RETROTOOL_WIFI_SERVICE_TRACE");
        return e && e[0] == '1';
    }();
    return on;
}

bool WifiTraceReads() {
    static const bool on = []() {
        const char* e = std::getenv("RETROTOOL_WIFI_SERVICE_TRACE_READS");
        return e && e[0] == '1';
    }();
    return on;
}

class ServiceWifiHost final : public melonDS::IWifiHost {
public:
    explicit ServiceWifiHost(int consoleType) : Console(consoleType) {
        // Minimal Firmware layout: Wifi::Reset only needs FirmwareBuffer pointer
        // (first field) with a readable FirmwareHeader. Zero header selects the
        // Type2Config all-zero RF table branch. Real firmware is a later step.
        unsigned char* p = HeaderBuf;
        std::memcpy(FwStorage, &p, sizeof(p));
    }

    void RegisterWifiTimer(melonDS::Wifi* wifi) noexcept override { Wifi = wifi; }
    void UnregisterWifiTimer() noexcept override { Wifi = nullptr; }
    void ScheduleWifiTimer(int delayCycles, bool periodic) noexcept override {
        const uint64_t d = delayCycles > 0 ? (uint64_t)delayCycles : 1ull;
        // Same units as Wifi::ScheduleTimer: NDS system cycles, not us.
        // First arm = current CPU/master timestamp + delay. Periodic keeps
        // the previous absolute deadline so a late poll catches up rather
        // than moving the phase forward.
        if (periodic && LastDueCycles != 0) NextDueCycles = LastDueCycles + d;
        else NextDueCycles = OriginCycles + d;
        PendingPeriodic = periodic;
        ++ScheduledCalls;
        if (WifiDbg()) std::fprintf(stderr, "[wdbg] sched#%llu origin=%llu delay_cycles=%llu due=%llu periodic=%d\n",
                                    ScheduledCalls, OriginCycles, (unsigned long long)d,
                                    (unsigned long long)NextDueCycles, (int)periodic);
    }
    void CancelWifiTimer() noexcept override {
        if (WifiTrace()) std::fprintf(stderr, "[wtrace] CANCEL now=%llu sched=%llu ustimer=%llu irq=%llu\n",
                                    OriginCycles, ScheduledCalls, UstimerCalls, IrqCount);
        NextDueCycles = kNoDeadline;
        LastDueCycles = 0;
        ++CancelCalls;
    }
    void RaiseWifiIrq() noexcept override {
        ++IrqCount;
        if (WifiTrace()) std::fprintf(stderr, "[wtrace] IRQ now=%llu n=%llu\n", OriginCycles, IrqCount);
        if (g_irqMailbox) __atomic_add_fetch(g_irqMailbox, 1ull, __ATOMIC_RELEASE);
    }
    int GetConsoleType() const noexcept override { return Console; }
    void* GetUserData() const noexcept override { return nullptr; }
    const melonDS::Firmware& GetWifiFirmware() const noexcept override {
        return *reinterpret_cast<const melonDS::Firmware*>(FwStorage);
    }
    uint64_t GetCurrentTimestamp() const noexcept override { return OriginCycles; }

    void ResetClock(uint64_t timestamp) noexcept {
        NowCycles = timestamp;
        OriginCycles = timestamp;
        NextDueCycles = kNoDeadline;
        LastDueCycles = 0;
    }

    alignas(melonDS::Firmware) unsigned char FwStorage[sizeof(melonDS::Firmware)] = {};
    alignas(8) unsigned char HeaderBuf[512] = {};
    melonDS::Wifi* Wifi = nullptr;
    int Console = 0;
    uint64_t NowCycles = 0;       // last scheduler/master timestamp processed
    uint64_t OriginCycles = 0;    // timestamp of current MMIO or timer callback
    uint64_t NextDueCycles = kNoDeadline;
    uint64_t LastDueCycles = 0;
    unsigned long long ScheduledCalls = 0;
    unsigned long long CancelCalls = 0;
    unsigned long long UstimerCalls = 0;
    unsigned long long IrqCount = 0;
    unsigned long long OverdueMmio = 0;
    bool PendingPeriodic = false;
};

ServiceWifiHost* g_host = nullptr;
melonDS::Wifi* g_wifi = nullptr;
bool g_initialized = false;
unsigned long long g_processed = 0;
uint64_t g_baseCycles = 0;

// Review round 37: device-clock stall while the MP host waits for a real
// reply. USTimer stops (exactly like the original blocking wait, so
// CmdCounter/USTimestamp/phase-2 keep their original relative timing) but the
// core CPU keeps running frames. The service main loop polls the transport
// and wakes the device when a real reply arrives or the wall timeout expires.
bool g_stallActive = false;
uint64_t g_stallResumeDue = kNoDeadline;
uint64_t g_stallStartQpc = 0;
uint64_t g_stallQpcFreq = 1;
unsigned long long g_stallTimeoutMs = 50;
unsigned long long g_stallJitterMs = 0;
// Review round 40: skip missed device ticks on resume (as if the wall wait
// never advanced Wi-Fi time, matching the blocking path's logical clock)
// instead of catching USTimer up to the core's global SysTimestamp.
bool g_stallSkipTicks = false;
bool g_mmioCatchup = false;
// Round 48: while the device clock is stalled, defer guest MMIO writes and
// apply them in timestamp order during the catch-up AdvanceTo, interleaved
// with the USTimer ticks. The old code applied them immediately against the
// frozen device state, violating the single virtual timeline.
bool g_stallDeferMmio = false;
struct DeferredMmio { uint64_t ts; unsigned addr; unsigned val; };
std::vector<DeferredMmio> g_deferredWrites;
unsigned long long g_deferredWriteCount = 0;
unsigned long long g_stallCount = 0;
unsigned long long g_stallTimeouts = 0;
unsigned long long g_stallResumed = 0;
unsigned long long g_stallMmioReads = 0;
unsigned long long g_stallMmioWrites = 0;
unsigned g_stallReadByAddr[0x1000 / 2] = {};
unsigned g_stallWriteByAddr[0x1000 / 2] = {};
struct StallWriteSample { unsigned addr; unsigned value; uint64_t ts; uint64_t devNow; };
StallWriteSample g_stallWriteSamples[32] = {};
int g_stallWriteSampleN = 0;

uint64_t StallElapsedMs() {
    LARGE_INTEGER v;
    QueryPerformanceCounter(&v);
    return (uint64_t)v.QuadPart * 1000ull / g_stallQpcFreq;
}

} // namespace

// Minimal Platform implementations for linking the real Wifi/WifiAP objects.
// Networking is not connected yet (S2.3 is hardware MMIO/timer only).
namespace melonDS { namespace Platform {

void Log(LogLevel level, const char* fmt, ...) {
    if (level < LogLevel::Warn) return;
    va_list ap;
    va_start(ap, fmt);
    std::vfprintf(stderr, fmt, ap);
    va_end(ap);
}
int Net_SendPacket(u8*, int len, void*) { return len; }
int Net_RecvPacket(u8*, void*) { return 0; }

} }

extern "C" void RetroWifiHwSetIrqMailbox(uint64_t* mailbox) {
    g_irqMailbox = mailbox;
}

extern "C" void RetroWifiHwFirmwareWord(unsigned int offset, unsigned int word) {
    if (g_host && offset + 4 <= 512) std::memcpy(g_host->HeaderBuf + offset, &word, 4);
}

extern "C" void RetroWifiHwFirmwareFinish(uint64_t timestamp) {
    if (g_host) g_host->ResetClock(timestamp);
    if (g_wifi) g_wifi->Reset();
}

extern "C" void RetroWifiHwInit(void) {
    if (g_initialized) return;
    LARGE_INTEGER f;
    QueryPerformanceFrequency(&f);
    g_stallQpcFreq = (uint64_t)f.QuadPart ? (uint64_t)f.QuadPart : 1;
    if (const char* st = std::getenv("RETROTOOL_MP_STALL_TIMEOUT_MS")) {
        long v = std::atol(st);
        if (v >= 1 && v <= 500) g_stallTimeoutMs = (unsigned long long)v;
    }
    if (const char* sj = std::getenv("RETROTOOL_MP_STALL_TIMEOUT_JITTER_MS")) {
        long v = std::atol(sj);
        if (v >= 0 && v <= 200) g_stallJitterMs = (unsigned long long)v;
    }
    if (const char* sk = std::getenv("RETROTOOL_MP_STALL_SKIP_TICKS")) g_stallSkipTicks = sk[0] == '1';
    if (const char* mc = std::getenv("RETROTOOL_MP_WIFI_MMIO_CATCHUP")) g_mmioCatchup = mc[0] == '1';
    if (const char* dm = std::getenv("RETROTOOL_MP_STALL_DEFER_MMIO")) g_stallDeferMmio = dm[0] == '1';
    g_host = new ServiceWifiHost(0);
    g_wifi = new melonDS::Wifi(*g_host);
    g_host->ResetClock(0);
    g_wifi->Reset();
    g_initialized = true;
}

// Advance the deterministic device clock to a core master timestamp. All due
// Wi-Fi timer callbacks run in order; late calls catch up, the clock never
// runs on its own while the core is paused or idle.
extern "C" unsigned int RetroWifiHwAdvanceTo(uint64_t target) {
    if (!g_initialized) return 0;
    if (target < g_host->NowCycles) return 0;
    unsigned int ran = 0;
    int guard = 0;
    while (g_host->NextDueCycles != kNoDeadline && g_host->NextDueCycles <= target && guard++ < 100000) {
        const uint64_t due = g_host->NextDueCycles;
        if (g_stallDeferMmio) {
            while (!g_deferredWrites.empty() && g_deferredWrites.front().ts < due) {
                const DeferredMmio w = g_deferredWrites.front();
                g_deferredWrites.erase(g_deferredWrites.begin());
                g_host->OriginCycles = w.ts;
                g_wifi->Write(w.addr, (melonDS::u16)w.val);
            }
        }
        g_host->LastDueCycles = due;
        g_host->NextDueCycles = kNoDeadline;
        g_host->NowCycles = target;
        g_host->OriginCycles = target;
        if (WifiDbg()) std::fprintf(stderr, "[wdbg] USTIMER due=%llu target=%llu n=%llu\n",
                                    (unsigned long long)due, (unsigned long long)target, g_host->UstimerCalls + 1);
        g_wifi->USTimer(0);
        ++g_host->UstimerCalls;
        ++ran;
        if (RetroToolWifiTakeStallRequest()) {
            g_stallActive = true;
            g_stallResumeDue = g_host->NextDueCycles;
            g_host->NextDueCycles = kNoDeadline;
            LARGE_INTEGER qpc;
            QueryPerformanceCounter(&qpc);
            g_stallStartQpc = (uint64_t)qpc.QuadPart * 1000ull / g_stallQpcFreq;
            ++g_stallCount;
            break;
        }
    }
    if (target > g_host->NowCycles) g_host->NowCycles = target;
    if (g_stallDeferMmio && !g_deferredWrites.empty()) {
        for (const auto& w : g_deferredWrites) {
            if (w.ts > target) break;
            g_host->OriginCycles = w.ts;
            g_wifi->Write(w.addr, (melonDS::u16)w.val);
        }
        size_t keep = 0;
        while (keep < g_deferredWrites.size() && g_deferredWrites[keep].ts <= target) ++keep;
        if (keep) g_deferredWrites.erase(g_deferredWrites.begin(), g_deferredWrites.begin() + keep);
    }
    g_host->OriginCycles = g_host->NowCycles;
    return ran;
}

extern "C" uint64_t RetroWifiHwNextDeadline(void) {
    if (!g_initialized || !g_host) return kNoDeadline;
    return g_host->NextDueCycles;
}

extern "C" unsigned long long RetroWifiHwOverdueMmio(void) {
    return (g_initialized && g_host) ? g_host->OverdueMmio : 0ull;
}

// CPU blocks (notably JIT) may overshoot a scheduler deadline: the original
// core still executes those MMIOs, then runs the due Event_Wifi in RunSystem.
// Therefore an MMIO timestamp ahead of NextDue must NOT reorder timers before
// the bus access. We only record that the next AdvanceTo has catch-up to do.
static void RetroWifiHwPrepareMmio(uint64_t timestamp) {
    if (!g_initialized || !g_host) return;
    if (g_host->NextDueCycles != kNoDeadline && g_host->NextDueCycles < timestamp) {
        ++g_host->OverdueMmio;
    }
    g_host->OriginCycles = timestamp;
}

extern "C" unsigned int RetroWifiHwRead16At(uint64_t timestamp, unsigned int addr) {
    if (!g_initialized) return 0;
    if (g_mmioCatchup && g_host->NextDueCycles != kNoDeadline && g_host->NextDueCycles < timestamp)
        RetroWifiHwAdvanceTo(timestamp);
    RetroWifiHwPrepareMmio(timestamp);
    ++g_processed;
    const unsigned int a = addr & 0x7FFE;
    if (g_stallActive) {
        ++g_stallMmioReads;
        if (a < 0x1000) ++g_stallReadByAddr[a >> 1];
    }
    const unsigned int r = g_wifi->Read(a);
    if (g_stallActive) g_host->NextDueCycles = kNoDeadline;
    if (WifiTraceReads())
        std::fprintf(stderr, "[wread] now=%llu addr=%04X val=%04X\n", (unsigned long long)timestamp, a, r);
    return r;
}

extern "C" void RetroWifiHwWrite16At(uint64_t timestamp, unsigned int addr, unsigned int value) {
    if (!g_initialized) return;
    if (g_mmioCatchup && g_host->NextDueCycles != kNoDeadline && g_host->NextDueCycles < timestamp)
        RetroWifiHwAdvanceTo(timestamp);
    RetroWifiHwPrepareMmio(timestamp);
    ++g_processed;
    const unsigned int a = addr & 0x7FFE;
    if (g_stallActive) {
        ++g_stallMmioWrites;
        if (a < 0x1000) ++g_stallWriteByAddr[a >> 1];
        if (g_stallWriteSampleN < 32) {
            g_stallWriteSamples[g_stallWriteSampleN++] =
                { a, value, timestamp, g_host->NowCycles };
        }
    }
    if (g_stallActive && g_stallDeferMmio) {
        g_deferredWrites.push_back({timestamp, a, (unsigned)value & 0xFFFFu});
        ++g_deferredWriteCount;
        return;
    }
    if (WifiTrace()) {
        if ((a >= 0x0150 && a <= 0x01B0) || a == 0x0010 || a == 0x0012 || a == 0x0028 || a == 0x002A || a == 0x0036 ||
            a == 0x0038 || a == 0x003C || a == 0x0040 || a == 0x0048 || a == 0x0210 || a == 0x021C) {
            std::fprintf(stderr, "[wtrace] W16 now=%llu addr=%04X val=%04X\n", (unsigned long long)timestamp, a, value);
        }
    }
    g_wifi->Write(a, (melonDS::u16)value);
    if (g_stallActive) g_host->NextDueCycles = kNoDeadline;
}

extern "C" bool RetroWifiHwStallActive(void) {
    return g_initialized && g_stallActive;
}

extern "C" bool RetroWifiHwStallExpired(void) {
    if (!g_initialized || !g_stallActive) return false;
    unsigned long long timeout = g_stallTimeoutMs;
    if (g_stallJitterMs) {
        // Deterministic per-attempt jitter breaks lock to the peer's frame
        // phase (an exact ~16.7ms retry cadence can keep landing in the same
        // not-ready half of every frame).
        const unsigned long long span = g_stallJitterMs * 2 + 1;
        const unsigned long long mix = (g_stallCount * 2654435761ull) >> 16;
        const long long t = (long long)timeout + (long long)(mix % span) -
                            (long long)g_stallJitterMs;
        timeout = (unsigned long long)(t < 1 ? 1 : t);
    }
    return StallElapsedMs() - g_stallStartQpc >= timeout;
}

extern "C" void RetroWifiHwResumeStallAt(uint64_t coreNow) {
    if (!g_initialized || !g_stallActive) return;
    g_stallActive = false;
    ++g_stallResumed;
    if (g_stallSkipTicks) {
        uint64_t delta = g_stallResumeDue > g_host->LastDueCycles
            ? g_stallResumeDue - g_host->LastDueCycles : 268;
        uint64_t base = coreNow ? coreNow : g_host->NowCycles;
        // Heartbeat may be tens of microseconds stale; put the first tick
        // safely ahead of the core's current timestamp so NextTarget treats
        // it as future rather than as an overdue catch-up deadline.
        g_host->LastDueCycles = base;
        g_host->NextDueCycles = base + delta + 3000;
    } else {
        g_host->NextDueCycles = g_stallResumeDue;
    }
}

extern "C" void RetroWifiHwResumeStall(void) {
    RetroWifiHwResumeStallAt(g_host ? g_host->NowCycles : 0);
}

extern "C" void RetroWifiHwStallStats(unsigned long long* count, unsigned long long* timeouts,
                                      unsigned long long* resumed) {
    if (count) *count = g_stallCount;
    if (timeouts) *timeouts = g_stallTimeouts;
    if (resumed) *resumed = g_stallResumed;
}

extern "C" void RetroWifiHwNoteStallTimeout(void) { ++g_stallTimeouts; }

extern "C" void RetroWifiHwPrintStallMmio(void) {
    std::printf("[rtws] stall_mmio reads=%llu writes=%llu\n",
                g_stallMmioReads, g_stallMmioWrites);
    for (int i = 0; i < g_stallWriteSampleN; ++i) {
        std::printf("[rtws] stall_w16 #%d addr=%04X val=%04X ts=%llu dev=%llu\n",
                    i, g_stallWriteSamples[i].addr, g_stallWriteSamples[i].value,
                    (unsigned long long)g_stallWriteSamples[i].ts,
                    (unsigned long long)g_stallWriteSamples[i].devNow);
    }
    std::printf("[rtws] stall_write_addrs");
    int shown = 0;
    for (int a = 0; a < 0x1000 / 2 && shown < 32; ++a) {
        if (g_stallWriteByAddr[a]) {
            std::printf(" %04X=%u", a * 2, g_stallWriteByAddr[a]);
            ++shown;
        }
    }
    std::printf("\n");
    std::printf("[rtws] stall_read_addrs");
    shown = 0;
    for (int a = 0; a < 0x1000 / 2 && shown < 32; ++a) {
        if (g_stallReadByAddr[a]) {
            std::printf(" %04X=%u", a * 2, g_stallReadByAddr[a]);
            ++shown;
        }
    }
    std::printf("\n");
}

// Legacy untimestamped entry points for the pre-M1 standalone transport test.
// The real core uses only *At / AdvanceTo after the v3 ABI switch.
extern "C" unsigned int RetroWifiHwRead16(unsigned int addr) {
    return g_initialized ? RetroWifiHwRead16At(g_host->NowCycles, addr) : 0u;
}

extern "C" void RetroWifiHwWrite16(unsigned int addr, unsigned int value) {
    if (g_initialized) RetroWifiHwWrite16At(g_host->NowCycles, addr, value);
}

extern "C" void RetroWifiHwPowerAt(int on, uint64_t timestamp) {
    if (WifiTrace()) std::fprintf(stderr, "[wtrace] POWER on=%d now=%llu\n", on, (unsigned long long)timestamp);
    if (!g_initialized) return;
    RetroWifiHwPrepareMmio(timestamp);
    g_wifi->SetPowerCnt(on ? 2u : 0u);
}

extern "C" void RetroWifiHwPower(int on) {
    if (!g_initialized) return;
    RetroWifiHwPowerAt(on, g_host->NowCycles);
}

extern "C" void RetroWifiHwStats(unsigned long long* scheduled, unsigned long long* cancels,
                                 unsigned long long* ustimers, unsigned long long* irqs,
                                 unsigned long long* processed) {
    if (!g_initialized) { if (processed) *processed = 0; return; }
    if (scheduled) *scheduled = g_host->ScheduledCalls;
    if (cancels) *cancels = g_host->CancelCalls;
    if (ustimers) *ustimers = g_host->UstimerCalls;
    if (irqs) *irqs = g_host->IrqCount;
    if (processed) *processed = g_processed;
}

// The service links the same Wifi.cpp object as the core. When the core's
// opt-in proxy build is active it references this function; inside the service
// process the env is cleared, and this stub just satisfies the linker.
extern "C" uint32_t RetroToolWifiServiceRpc(uint32_t, uint32_t, uint32_t, uint64_t, uint64_t*) {
    return 0xFFFFFFFFu;
}
extern "C" bool RetroToolWifiServiceLoadFirmware(const void*, unsigned int, uint64_t) {
    return false;
}
extern "C" bool RetroToolWifiServiceTakeIrq(void) {
    return false;
}
extern "C" bool RetroToolWifiServiceWrite16Async(uint32_t, uint32_t) {
    return false;
}
