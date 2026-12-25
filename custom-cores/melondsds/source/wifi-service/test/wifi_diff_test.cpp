// L1 generic device-level differential test: in-process melonDS Wifi vs
// independent Wi-Fi service. Same deterministic MMIO/timing script is fed to
// both; compare every read, deadline, IRQ count and USTimer count.
// This is NOT a game acceptance test: it is the first generic contract check.
#include "retrotool_wifi_service.h"
#include "IWifiHost.h"
#include "Wifi.h"
#include "SPI_Firmware.h"
#include "Platform.h"

#include <windows.h>
#include <cstdarg>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <cstdlib>
#include <vector>

using namespace retrotool::wifi_service;

namespace {
constexpr uint64_t kNoDeadline = UINT64_MAX;
int g_fails = 0;
unsigned long long g_checks = 0;

class DiffHost final : public melonDS::IWifiHost {
public:
    explicit DiffHost(int consoleType) : Console(consoleType) {
        unsigned char* p = HeaderBuf;
        std::memcpy(FwStorage, &p, sizeof(p));
    }
    void RegisterWifiTimer(melonDS::Wifi* wifi) noexcept override { Wifi = wifi; }
    void UnregisterWifiTimer() noexcept override { Wifi = nullptr; }
    void ScheduleWifiTimer(int delayCycles, bool periodic) noexcept override {
        const uint64_t d = delayCycles > 0 ? (uint64_t)delayCycles : 1ull;
        if (periodic && LastDueCycles != 0) NextDueCycles = LastDueCycles + d;
        else NextDueCycles = OriginCycles + d;
        PendingPeriodic = periodic;
        ++ScheduledCalls;
    }
    void CancelWifiTimer() noexcept override {
        NextDueCycles = kNoDeadline;
        LastDueCycles = 0;
        ++CancelCalls;
    }
    void RaiseWifiIrq() noexcept override { ++IrqCount; }
    int GetConsoleType() const noexcept override { return Console; }
    void* GetUserData() const noexcept override { return nullptr; }
    const melonDS::Firmware& GetWifiFirmware() const noexcept override {
        if (FwPtr) return *FwPtr;
        return *reinterpret_cast<const melonDS::Firmware*>(FwStorage);
    }
    uint64_t GetCurrentTimestamp() const noexcept override { return OriginCycles; }

    alignas(melonDS::Firmware) unsigned char FwStorage[sizeof(melonDS::Firmware)] = {};
    const melonDS::Firmware* FwPtr = nullptr;
    alignas(8) unsigned char HeaderBuf[512] = {};
    melonDS::Wifi* Wifi = nullptr;
    int Console = 0;
    uint64_t NowCycles = 0;
    uint64_t OriginCycles = 0;
    uint64_t NextDueCycles = kNoDeadline;
    uint64_t LastDueCycles = 0;
    unsigned long long ScheduledCalls = 0;
    unsigned long long CancelCalls = 0;
    unsigned long long UstimerCalls = 0;
    unsigned long long IrqCount = 0;
    bool PendingPeriodic = false;
};

void LocalAdvanceTo(DiffHost& host, melonDS::Wifi& wifi, uint64_t target) {
    if (target < host.NowCycles) return;
    int guard = 0;
    while (host.NextDueCycles != kNoDeadline && host.NextDueCycles <= target && guard++ < 200000) {
        const uint64_t due = host.NextDueCycles;
        host.LastDueCycles = due;
        host.NextDueCycles = kNoDeadline;
        host.NowCycles = target;
        host.OriginCycles = target;
        wifi.USTimer(0);
        ++host.UstimerCalls;
    }
    if (target > host.NowCycles) host.NowCycles = target;
    host.OriginCycles = host.NowCycles;
}
}

namespace melonDS { namespace Platform {
void Log(LogLevel level, const char* fmt, ...) {
    if (level < LogLevel::Warn) return;
    va_list ap; va_start(ap, fmt); std::vfprintf(stderr, fmt, ap); va_end(ap);
}
void MP_Begin(void*) {}
void MP_End(void*) {}
int MP_SendPacket(u8*, int len, u64, void*) { return len; }
int MP_RecvPacket(u8*, u64*, void*) { return 0; }
int MP_SendCmd(u8*, int len, u64, void*) { return len; }
int MP_SendReply(u8*, int len, u64, u16, void*) { return len; }
int MP_SendAck(u8*, int len, u64, void*) { return len; }
int MP_SendReplyEx(u8*, int len, u64, u16, u32, void*) { return len; }
int MP_RecvHostPacket(u8*, u64*, void*) { return 0; }
int MP_RecvHostPacketEx(u8*, u64*, u32*, void*) { return 0; }
u16 MP_RecvReplies(u8*, u64, u16, void*) { return 0; }
void MP_PollNetpacket(void*) {}
bool MP_TryClaimReply(u8*, u16, void*) { return false; }
bool MP_TakeBlankSignal(void*) { return false; }
u32 MP_GetLastSentExchange(void*) { return 0; }
void MP_SetExpectedExchange(u32, void*) {}
int Net_SendPacket(u8*, int len, void*) { return len; }
int Net_RecvPacket(u8*, void*) { return 0; }
} }

int main(int argc, char** argv) {
    if (argc < 2) { std::fprintf(stderr, "usage: wifi_diff_test <mapName>\n"); return 2; }
    char mapEnv[512];
    std::snprintf(mapEnv, sizeof(mapEnv), "RETROTOOL_WIFI_SERVICE_MAP=%s", argv[1]);
    _putenv(mapEnv);
    SetEnvironmentVariableA("RETROTOOL_WIFI_SERVICE_HW", "0");

    DiffHost host(0);
    melonDS::Wifi wifi(host);
    wifi.Reset();

    auto check = [&](const char* what, unsigned long long a, unsigned long long b, uint64_t ts) {
        ++g_checks;
        if (a != b) {
            ++g_fails;
            if (g_fails <= 30)
                std::printf("[wifi-diff] FAIL %s ts=%llu local=0x%llX service=0x%llX\n",
                            what, (unsigned long long)ts, a, b);
        }
    };

    auto localRead = [&](uint64_t ts, unsigned addr, unsigned* out) {
        if (ts >= host.NextDueCycles && host.NextDueCycles != kNoDeadline) {
            // The service executes MMIO immediately at ts (PrepareMmio only
            // records overdue); mirror that exact behavior by NOT catching up.
        }
        host.OriginCycles = ts;
        *out = wifi.Read(addr & 0x7FFE);
    };
    auto serviceRead = [&](uint64_t ts, unsigned addr) -> unsigned {
        uint64_t aux = 0;
        uint32_t r = RetroToolWifiServiceRpc(kWifiOpMmioRead16At, addr & 0x7FFE, 0, ts, &aux);
        if (r == 0xFFFFFFFEu || r == 0xFFFFFFFFu || r == 0xFFFFFFFDu) return 0xDEAD0000u | (r & 0xFFFF);
        return r & 0xFFFF;
    };
    auto doRead = [&](uint64_t ts, unsigned addr) {
        unsigned a = 0, b = 0;
        localRead(ts, addr, &a);
        b = serviceRead(ts, addr);
        char name[64];
        std::snprintf(name, sizeof(name), "read@%04X", addr & 0x7FFE);
        check(name, a, b, ts);
        return a;
    };
    auto localWrite = [&](uint64_t ts, unsigned addr, unsigned val) {
        host.OriginCycles = ts;
        wifi.Write(addr & 0x7FFE, (melonDS::u16)val);
    };
    auto serviceWrite = [&](uint64_t ts, unsigned addr, unsigned val) {
        uint64_t aux = 0;
        RetroToolWifiServiceRpc(kWifiOpMmioWrite16At, addr & 0x7FFE, val, ts, &aux);
    };
    auto doWrite = [&](uint64_t ts, unsigned addr, unsigned val) {
        localWrite(ts, addr, val);
        serviceWrite(ts, addr, val);
    };
    auto doPower = [&](uint64_t ts, bool on) {
        host.OriginCycles = ts;
        wifi.SetPowerCnt(on ? 2u : 0u);
        uint64_t aux = 0;
        RetroToolWifiServiceRpc(on ? kWifiOpWifiPowerOn : kWifiOpWifiPowerOff, 0, 0, ts, &aux);
    };
    auto doAdvance = [&](uint64_t ts) {
        LocalAdvanceTo(host, wifi, ts);
        uint64_t aux = 0;
        RetroToolWifiServiceRpc(kWifiOpAdvanceTo, 0, 0, ts, &aux);
    };
    auto compareClocks = [&](uint64_t ts) {
        uint64_t deadline = RetroToolWifiServiceNextDeadlineCycles();
        check("deadline", host.NextDueCycles, deadline, ts);
        uint64_t aux = 0;
        uint32_t r = RetroToolWifiServiceRpc(kWifiOpGetHwStats, 0, 0, 0, &aux);
        check("ustimer_count", host.UstimerCalls, aux, ts);
        check("irq_count", host.IrqCount, r & 0xFFFFFFFFu, ts);
        (void)deadline;
    };

    uint64_t aux = 0;
    uint32_t ping = RetroToolWifiServiceRpc(kWifiOpPing, 0, 0, 0x1234, &aux);
    if (ping != kWifiEvtPong) {
        std::printf("[wifi-diff] attach failed ping=%08X aux=%llX\n", ping, (unsigned long long)aux);
        return 3;
    }

    if (argc >= 3 && (std::strcmp(argv[2], "fw") == 0 || std::strcmp(argv[2], "fwfuzz") == 0)) {
        FILE* f = std::fopen("C:\\Users\\wxj85\\Desktop\\RetroTool\\cores\\NINTENDO_DS\\bios\\firmware.bin", "rb");
        if (!f) { std::printf("[wifi-diff] fw open failed\n"); return 4; }
        if (std::fread(host.HeaderBuf, 1, 512, f) != 512) { std::fclose(f); return 4; }
        std::fclose(f);
        const bool fwok = RetroToolWifiServiceLoadFirmware(host.HeaderBuf, 512, 0);
        host.NowCycles = 0; host.OriginCycles = 0; host.NextDueCycles = kNoDeadline; host.LastDueCycles = 0;
        host.UstimerCalls = host.IrqCount = host.ScheduledCalls = host.CancelCalls = 0;
        wifi.Reset();
        if (!fwok) { std::printf("[wifi-diff] service firmware load failed\n"); return 4; }
        std::printf("[wifi-diff] firmware mode: raw 512-byte header loaded from firmware.bin\n");
    }

    if (argc >= 3 && (std::strcmp(argv[2], "fuzz") == 0 || std::strcmp(argv[2], "fwfuzz") == 0)) {
        uint64_t rng = 0x123456789ABCDEFull;
        auto rnd = [&]() {
            rng ^= rng << 7;
            rng ^= rng >> 9;
            rng ^= rng << 8;
            return rng;
        };
        uint64_t t = 100000;
        doAdvance(t);
        doWrite(t, melonDS::Wifi::W_PowerUS, 0);
        doPower(t, true);
        compareClocks(t);
        const int steps = 2500;
        for (int i = 0; i < steps; ++i) {
            const uint64_t r = rnd();
            const int kind = (int)(r % 10);
            if (kind < 3) {
                const unsigned addr = ((rnd() & 1) ? (0x4000u + (rnd() % 0x2000u))
                                                   : (rnd() % 0x0200u)) & 0x7FFE;
                doRead(t, addr);
            } else if (kind < 6) {
                const unsigned addr = (rnd() % 0x0200u) & 0x7FFE;
                doWrite(t, addr, (unsigned)(rnd() & 0xFFFF));
            } else if (kind < 8) {
                const unsigned addr = 0x4000u + (rnd() % 0x2000u);
                doWrite(t, addr & 0x7FFE, (unsigned)(rnd() & 0xFFFF));
            } else {
                t += 1 + (rnd() % 40000);
                doAdvance(t);
                compareClocks(t);
                if ((i % 50) == 0) {
                    for (unsigned a = 0; a < 0x200; a += 2) doRead(t, a);
                }
            }
        }
        compareClocks(t);
        uint64_t d = host.NextDueCycles;
        if (d != kNoDeadline) doAdvance(d);
        compareClocks(t);
        std::printf("[wifi-diff] FUZZ checks=%llu fails=%d result=%s\n",
                    g_checks, g_fails, g_fails == 0 ? "PASS" : "FAIL");
        return g_fails == 0 ? 0 : 1;
    }

    // 1. Reset-visible registers + reads with side effects.
    for (unsigned a = 0; a < 0x200; a += 2) doRead(0, a);
    doRead(0, 0x4000); doRead(0, 0x5FFE);
    // 2. Power on + RAM/register writes + read-back (same timestamps both).
    const uint64_t T0 = 100000;
    doAdvance(T0);
    doWrite(T0, melonDS::Wifi::W_PowerUS, 0);
    doPower(T0, true);
    compareClocks(T0);
    doWrite(T0 + 1, melonDS::Wifi::W_AIDLow, 1);
    doWrite(T0 + 2, 0x4000, 0xBEEF);
    doWrite(T0 + 3, 0x5FFE, 0x1234);
    doWrite(T0 + 4, 0x4123, 0xA55A);
    check("ram_beef", doRead(T0 + 5, 0x4000), 0xBEEF, T0 + 5);
    check("ram_5ffe", doRead(T0 + 6, 0x5FFE), 0x1234, T0 + 6);
    check("ram_4123", doRead(T0 + 7, 0x4123), 0xA55A, T0 + 7);
    check("aid_read", doRead(T0 + 8, melonDS::Wifi::W_AIDLow), 1, T0 + 8);
    // 2b. Force Wi-Fi IRQ edges via W_IFSet while W_IE is open, then clear.
    doWrite(T0 + 9, melonDS::Wifi::W_IE, 0xFFFF);
    doWrite(T0 + 10, melonDS::Wifi::W_IFSet, 0x001F);
    compareClocks(T0 + 10);
    doWrite(T0 + 11, melonDS::Wifi::W_IF, 0xFFFF);
    doWrite(T0 + 12, melonDS::Wifi::W_IFSet, 0x0100);
    compareClocks(T0 + 12);
    doWrite(T0 + 13, melonDS::Wifi::W_IF, 0xFFFF);
    // 3. Advance tick by tick and compare full register window/clock/irq.
    uint64_t t = T0;
    for (int i = 0; i < 160; ++i) {
        uint64_t d = host.NextDueCycles;
        if (d == kNoDeadline) break;
        t = d;
        doAdvance(t);
        if (i % 8 == 0) {
            compareClocks(t);
            for (unsigned a = 0; a < 0x200; a += 2) doRead(t, a);
            doRead(t, 0x4000); doRead(t, 0x5FFE);
        }
    }
    // 4. USCompare/IE/IF and a couple of writes during ticking.
    doAdvance(t + 200);
    compareClocks(t + 200);
    for (unsigned a = 0; a < 0x200; a += 2) doRead(t + 200, a);
    // Full Wi-Fi RAM 0x4000..0x5FFE write pattern + read-back diff.
    for (unsigned a = 0x4000; a <= 0x5FFE; a += 2) {
        const unsigned v = (a * 0x9E37u ^ 0xA55Au) & 0xFFFFu;
        doWrite(t + 200, a, v);
    }
    for (unsigned a = 0x4000; a <= 0x5FFE; a += 2) doRead(t + 200, a);
    doWrite(t + 201, melonDS::Wifi::W_IE, 0xFFFF);
    doWrite(t + 202, melonDS::Wifi::W_IF, 0xFFFF);
    doWrite(t + 203, melonDS::Wifi::W_USCompareCnt, 1);
    doWrite(t + 204, melonDS::Wifi::W_USCompare0, 0x0400);
    doWrite(t + 205, melonDS::Wifi::W_USCompare1, 0);
    doWrite(t + 206, melonDS::Wifi::W_USCompare2, 0);
    doWrite(t + 207, melonDS::Wifi::W_USCompare3, 0);
    doWrite(t + 208, melonDS::Wifi::W_USCountCnt, 1);
    for (int i = 0; i < 220; ++i) {
        uint64_t d = host.NextDueCycles;
        if (d == kNoDeadline) break;
        doAdvance(d);
        if (i % 5 == 0) {
            compareClocks(d);
            for (unsigned a = 0; a < 0x200; a += 2) doRead(d, a);
        }
    }
    // 5. Power off cancels the timer; further advance must not tick.
    uint64_t endT = t + 1000;
    doAdvance(endT);
    doPower(endT, false);
    compareClocks(endT);
    doAdvance(endT + 100000);
    compareClocks(endT + 100000);

    std::printf("[wifi-diff] checks=%llu fails=%d result=%s\n",
                g_checks, g_fails, g_fails == 0 ? "PASS" : "FAIL");
    return g_fails == 0 ? 0 : 1;
}
