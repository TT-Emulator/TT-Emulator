// S2.2 headless proof-of-concept: instantiate the real melonDS Wifi state
// machine with an IWifiHost that has NO NDS object (only firmware + a virtual
// timer + IRQ counter). This is a standalone test executable, not yet the
// service's production hardware path.
#include "NDS.h"
#include "Wifi.h"
#include "SPI_Firmware.h"
#include "Platform.h"

#include <cstdarg>
#include <cstdio>
#include <cstring>

namespace {

class HeadlessWifiHost final : public melonDS::IWifiHost {
public:
    explicit HeadlessWifiHost(int consoleType) : Console(consoleType) {
        // Firmware's only state used by Wifi::Reset is FirmwareBuffer (first
        // field): a pointer to at least FirmwareHeader (512 bytes). Build that
        // minimal layout without linking the full firmware loader.
        unsigned char* p = HeaderBuf;
        std::memcpy(FwStorage, &p, sizeof(p));
    }

    void RegisterWifiTimer(melonDS::Wifi* wifi) noexcept override { Wifi = wifi; }
    void UnregisterWifiTimer() noexcept override { Wifi = nullptr; }
    void ScheduleWifiTimer(int delayCycles, bool periodic) noexcept override {
        PendingDelayCycles = delayCycles;
        PendingPeriodic = periodic;
        ++ScheduledCalls;
    }
    void CancelWifiTimer() noexcept override { ++CancelCalls; PendingDelayCycles = 0; }
    void RaiseWifiIrq() noexcept override { ++IrqCount; }
    int GetConsoleType() const noexcept override { return Console; }
    void* GetUserData() const noexcept override { return nullptr; }
    const melonDS::Firmware& GetWifiFirmware() const noexcept override {
        // Zero-filled header: RFVersion=0 takes the Type2Config branch with
        // all-zero RF tables. We only need Reset()/USTimer() to run; real
        // firmware parsing is a later wiring step.
        return *reinterpret_cast<const melonDS::Firmware*>(FwStorage);
    }
    uint64_t GetCurrentTimestamp() const noexcept override { return 0; }

    alignas(melonDS::Firmware) unsigned char FwStorage[sizeof(melonDS::Firmware)] = {};
    alignas(8) unsigned char HeaderBuf[512] = {};
    melonDS::Wifi* Wifi = nullptr;
    int Console = 0;
    int PendingDelayCycles = 0;
    bool PendingPeriodic = false;
    unsigned long long ScheduledCalls = 0;
    unsigned long long CancelCalls = 0;
    unsigned long long IrqCount = 0;
};

} // namespace

// Minimal Platform implementations required to link the real Wifi.cpp/WifiAP.cpp.
namespace melonDS { namespace Platform {

void Log(LogLevel level, const char* fmt, ...) {
    if (level < LogLevel::Warn) return;
    va_list ap;
    va_start(ap, fmt);
    std::vfprintf(stderr, fmt, ap);
    va_end(ap);
}

void MP_Begin(void*) {}
void MP_End(void*) {}
int MP_SendPacket(u8*, int len, u64, void*) { return len; }
int MP_RecvPacket(u8*, u64*, void*) { return 0; }
int MP_SendCmd(u8*, int len, u64, void*) { return len; }
int MP_SendReply(u8*, int len, u64, u16, void*) { return len; }
int MP_SendAck(u8*, int len, u64, void*) { return len; }
int MP_RecvHostPacket(u8*, u64*, void*) { return 0; }
u16 MP_RecvReplies(u8*, u64, u16, void*) { return 0; }
void MP_PollNetpacket(void*) {}
bool MP_TryClaimReply(u8*, u16, void*) { return false; }
bool MP_TakeBlankSignal(void*) { return false; }
int Net_SendPacket(u8*, int len, void*) { return len; }
int Net_RecvPacket(u8*, void*) { return 0; }

} } // namespace melonDS::Platform

int main() {
    HeadlessWifiHost host(0);
    melonDS::Wifi wifi(host);
    wifi.Reset();
    bool ok = true;
    auto check = [&](const char* name, bool pass) {
        std::printf("[wifi-headless] %s: %s\n", name, pass ? "PASS" : "FAIL");
        if (!pass) ok = false;
    };
    check("register_reset_aid0", wifi.Read(melonDS::Wifi::W_AIDLow) == 0);
    wifi.Write(melonDS::Wifi::W_AIDLow, 1);
    check("register_write_read", wifi.Read(melonDS::Wifi::W_AIDLow) == 1);
    check("timer_registered", host.Wifi == &wifi);
    const unsigned long long scheduledBefore = host.ScheduledCalls;
    host.Console = 0;
    wifi.Write(melonDS::Wifi::W_PowerUS, 0);
    wifi.SetPowerCnt(1u << 1);
    check("poweron_schedules_timer", host.ScheduledCalls > scheduledBefore && host.PendingDelayCycles > 0);
    check("timer_delay_is_core_cycles", host.PendingDelayCycles >= 268 && host.PendingDelayCycles <= 269);
    // Drive the real USTimer directly as the service's virtual time wheel would.
    for (int i = 0; i < 2000; ++i) wifi.USTimer(0);
    check("ustimer_ran_and_rescheduled", host.ScheduledCalls >= scheduledBefore + 2000);
    check("ustimer_periodic_reschedule", host.PendingPeriodic && host.PendingDelayCycles >= 268 && host.PendingDelayCycles <= 269);
    wifi.SetPowerCnt(0);
    check("poweroff_cancels_timer", host.CancelCalls > 0);
    std::printf("[wifi-headless] result=%s scheduled=%llu cancels=%llu irqs=%llu\n",
                ok ? "PASS" : "FAIL", host.ScheduledCalls, host.CancelCalls, host.IrqCount);
    return ok ? 0 : 1;
}

extern "C" uint32_t RetroToolWifiServiceRpc(uint32_t, uint32_t, uint32_t, uint64_t, uint64_t*) {
    return 0xFFFFFFFFu;
}
