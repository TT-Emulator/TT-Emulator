#pragma once
#include <cstdint>

namespace melonDS
{

class Wifi;
class Firmware;

// RetroTool (TT, S2.1): the hardware-facing surface Wifi needs from its owner.
// NDS implements this by forwarding to its event scheduler / IRQ / firmware.
// A standalone Wi-Fi service can implement the same interface with its own
// virtual-time wheel, firmware snapshot and IRQ mailbox.
class IWifiHost
{
public:
    virtual ~IWifiHost() = default;

    virtual void RegisterWifiTimer(Wifi* wifi) noexcept = 0;
    virtual void UnregisterWifiTimer() noexcept = 0;
    // Wifi::ScheduleTimer passes a delay in NDS SysTimestamp cycles (268/269
    // for an 8us Wi-Fi tick), not microseconds. Hosts with another clock
    // domain must convert using their profile's exact rational frequency.
    virtual void ScheduleWifiTimer(int delayCycles, bool periodic) noexcept = 0;
    virtual void CancelWifiTimer() noexcept = 0;
    virtual void RaiseWifiIrq() noexcept = 0;
    virtual int GetConsoleType() const noexcept = 0;
    virtual void* GetUserData() const noexcept = 0;
    virtual const Firmware& GetWifiFirmware() const noexcept = 0;
    // Current ARM7/system-cycle timestamp for a guest bus access or timer
    // callback. Lockstep-service hosts send this with every MMIO request.
    virtual uint64_t GetCurrentTimestamp() const noexcept = 0;
};

}
