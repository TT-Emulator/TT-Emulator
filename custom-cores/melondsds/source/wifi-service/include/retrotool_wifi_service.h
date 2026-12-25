#pragma once
// RetroTool NDS Wi-Fi hardware service: shared-memory ABI (stage 2 transport).
// Both the service process and the libretro core include this header.
#include <cstddef>
#include <cstdint>

namespace retrotool::wifi_service {

constexpr uint32_t kMagic = 0x52545753u; // 'RTWS'
constexpr uint32_t kVersion = 4;
constexpr uint32_t kSharedSize = 1u << 20; // 1 MiB reserved for future hardware state/rings
constexpr uint64_t kArm7ClockHz = 33513982ull; // ARM7 / Wi-Fi timer clock
constexpr uint64_t kTickUs = 8;                // Wifi::USTimer interval
constexpr uint32_t kMaxMapName = 256;

// The first 256 bytes are the control clock ABI; the rest is reserved for the
// register file / command rings when the Wi-Fi state machine moves out of the core.
struct alignas(64) Shared {
    uint32_t magic;
    uint32_t version;
    uint32_t struct_size;
    uint32_t service_pid;

    uint32_t stop_requested;
    uint32_t cpu_pid;
    uint32_t connect_seq;
    uint32_t ack_seq;

    uint32_t connected;
    uint32_t last_error;
    uint32_t role;
    uint32_t flags;

    uint64_t qpc_freq;
    uint64_t start_cycles;
    uint64_t epoch_qpc;
    uint64_t virtual_cycles;

    uint64_t virtual_us;
    uint64_t ticks_emitted;
    uint64_t service_loops;
    uint64_t connect_count;

    uint64_t cpu_sys_cycles;
    uint64_t cpu_heartbeat;
    uint64_t cpu_wait_calls;
    uint64_t cpu_wait_us;

    uint64_t cpu_max_lag_us;
    uint64_t cpu_ahead_us;
    uint64_t reserved_head[12];

    uint8_t reserved[kSharedSize - 256];
};
static_assert(sizeof(Shared) <= kSharedSize, "Shared control block too large");
static_assert(offsetof(Shared, reserved) == 256, "control ABI must stay in first 256 bytes");

// ---- Stage 2: core <-> service hardware command/event rings -----------------
// The core is the single producer of commands (cmd_tail) and consumer of events.
// The service is the single producer of events (evt_tail) and consumer of cmds.
// A message is published by writing its slot then a release-store of tail; the
// consumer acquire-loads tail before reading. head is advanced by the consumer.
constexpr uint32_t kRpcOffset = 4096;
constexpr uint32_t kRpcRingEntries = 1024;

enum WifiRpcOp : uint32_t {
    kWifiOpNop = 0,
    kWifiOpPing = 1,
    kWifiOpRead16 = 2,
    kWifiOpWrite16 = 3,
    kWifiOpRead32 = 4,
    kWifiOpWrite32 = 5,
    kWifiOpGetClock = 6,
    kWifiOpWifiPowerOn = 7,
    kWifiOpWifiPowerOff = 8,
    kWifiOpGetHwStats = 9,
    kWifiOpFirmwareWord = 10,
    kWifiOpFirmwareFinish = 11,
    // Lockstep ABI v3. "At" operations carry the ARM7 master timestamp in
    // arg and never free-run the device clock themselves.
    kWifiOpMmioRead16At = 12,
    kWifiOpMmioWrite16At = 13,
    kWifiOpAdvanceTo = 14,
    kWifiOpGetNextDeadline = 15,
    kWifiOpBeginFrame = 16,
};

enum WifiRpcEvent : uint32_t {
    kWifiEvtError = 0,
    kWifiEvtPong = 1,
    kWifiEvtReadResult = 2,
    kWifiEvtWriteAck = 3,
    kWifiEvtClock = 4,
    kWifiEvtTimeAdvanced = 5,
    kWifiEvtFrameAck = 6,
};

struct alignas(16) WifiRpcMsg {
    uint32_t code;   // op (cmd) or event kind (evt)
    uint32_t seq;    // echoed from cmd
    uint32_t addr;   // register/IO address or status
    uint32_t value;  // 32-bit payload
    uint64_t arg;    // extra argument
    uint64_t aux;    // output: virtual cycles or error detail
};
static_assert(sizeof(WifiRpcMsg) == 32, "WifiRpcMsg must stay 32 bytes");

struct alignas(64) WifiRpcRings {
    uint32_t cmd_head;
    uint32_t cmd_tail;
    uint32_t evt_head;
    uint32_t evt_tail;
    uint32_t pad[12];
    WifiRpcMsg cmds[kRpcRingEntries];
    WifiRpcMsg evts[kRpcRingEntries];
};
static_assert(offsetof(WifiRpcRings, cmds) == 64, "rings header must be 64 bytes");
static_assert(kRpcOffset + sizeof(WifiRpcRings) < kSharedSize, "RPC rings exceed shared block");

inline WifiRpcRings* RpcRingsOf(Shared* s) {
    return reinterpret_cast<WifiRpcRings*>(reinterpret_cast<uint8_t*>(s) + kRpcOffset);
}
inline const WifiRpcRings* RpcRingsOf(const Shared* s) {
    return reinterpret_cast<const WifiRpcRings*>(reinterpret_cast<const uint8_t*>(s) + kRpcOffset);
}

inline uint32_t load32(const uint32_t* p) { return __atomic_load_n(p, __ATOMIC_ACQUIRE); }
inline void store32(uint32_t* p, uint32_t v) { __atomic_store_n(p, v, __ATOMIC_RELEASE); }
inline uint64_t load64(const uint64_t* p) { return __atomic_load_n(p, __ATOMIC_ACQUIRE); }
inline void store64(uint64_t* p, uint64_t v) { __atomic_store_n(p, v, __ATOMIC_RELEASE); }
inline void add64(uint64_t* p, uint64_t v) { __atomic_add_fetch(p, v, __ATOMIC_ACQ_REL); }

inline uint64_t VirtualCyclesAt(const Shared* s, uint64_t now_qpc) {
    const uint64_t freq = load64(&s->qpc_freq);
    const uint64_t epoch = load64(&s->epoch_qpc);
    if (freq == 0 || now_qpc <= epoch) return load64(&s->start_cycles);
    const __int128 elapsed = (__int128)(now_qpc - epoch) * (__int128)kArm7ClockHz;
    return load64(&s->start_cycles) + (uint64_t)(elapsed / (__int128)freq);
}

// Shared control reserved slot: service increments with release semantics on
// every Wifi IRQ edge; the core polls it once per frame and raises IRQ_Wifi.
constexpr uint32_t kIrqSeqSlot = 0;
inline uint64_t* WifiIrqSeqPtr(Shared* s) { return &s->reserved_head[kIrqSeqSlot]; }

// Service publishes its next scheduled device event in ARM7/SysTimestamp
// cycles. UINT64_MAX means no timer is scheduled. The core includes this in
// NDS::NextTarget(); the service advances only when told via kWifiOpAdvanceTo.
constexpr uint32_t kNextDeadlineSlot = 1;
inline uint64_t* WifiNextDeadlinePtr(Shared* s) { return &s->reserved_head[kNextDeadlineSlot]; }

} // namespace retrotool::wifi_service

extern "C" {
// Called from NDS::RunFrame at slice boundaries. Paces the emulated ARM7/Wi-Fi
// clock to the independent service clock. No-op if RETROTOOL_WIFI_SERVICE_MAP
// is not set.
void RetroToolWifiServicePace(uint64_t sys_timestamp);
void RetroToolWifiServiceShutdown(void);
// Stage 2: synchronous core-side hardware register RPC (exercised by the
// standalone core_rpc_test; the real Wifi state machine will call this next).
uint32_t RetroToolWifiServiceRpc(uint32_t op, uint32_t addr, uint32_t value,
                                 uint64_t arg, uint64_t* aux);
bool RetroToolWifiServiceTakeIrq(void);
bool RetroToolWifiServiceLoadFirmware(const void* header, unsigned int length, uint64_t timestamp);
bool RetroToolWifiServiceWrite16Async(uint32_t addr, uint32_t value);
// v3 lockstep: service device clock advances only through these calls.
uint64_t RetroToolWifiServiceNextDeadlineCycles(void);
bool RetroToolWifiServiceAdvanceTo(uint64_t timestamp);
bool RetroToolWifiServiceFrameBoundary(void);
}
