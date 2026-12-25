// RetroTool NDS Wi-Fi hardware service (stage 1: independent clock master).
// This is a separate OS process. It owns the master QPC-anchored virtual clock;
// the emulator core attaches through shared memory and is paced by it.
#include "retrotool_wifi_service.h"

#include <windows.h>
#include <cstdio>
#include <cstdlib>
#include <cstring>

using namespace retrotool::wifi_service;

static uint64_t QpcNow() {
    LARGE_INTEGER v;
    QueryPerformanceCounter(&v);
    return (uint64_t)v.QuadPart;
}

static bool ProcessAlive(DWORD pid) {
    HANDLE h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid);
    if (!h) return false;
    DWORD code = 0;
    bool alive = GetExitCodeProcess(h, &code) && code == STILL_ACTIVE;
    CloseHandle(h);
    return alive;
}

// ---- Stage 2.3: the service owns the real melonDS Wifi state machine. -------
// Implemented in service_wifi_hw.cpp (linked with the real Wifi/WifiAP objs).
extern "C" void RetroWifiHwInit(void);
extern "C" void RetroWifiHwSetIrqMailbox(uint64_t* mailbox);
extern "C" void RetroWifiHwFirmwareWord(unsigned int offset, unsigned int word);
extern "C" void RetroWifiHwFirmwareFinish(uint64_t timestamp);
extern "C" bool RetroWifiNetInit(int role, int portBase);
extern "C" void RetroWifiNetStats(unsigned long long* sent, unsigned long long* recv,
                                  unsigned long long* recvBytes);
extern "C" void RetroWifiNetNotifyLeaving(void);
extern "C" int RetroWifiNetPeerGone(void);
extern "C" void RetroWifiNetMpStats(unsigned long long* other, unsigned long long* cmd,
                                     unsigned long long* replyReal, unsigned long long* replyBlank,
                                     unsigned long long* claimed, unsigned long long* oldReply,
                                     unsigned long long* blankSignal);
extern "C" void RetroWifiNetBeginFrame(void);
extern "C" void RetroWifiNetDumpBlockDiag(void);
extern "C" void RetroWifiNetDelayStats(int* delayMs, unsigned long long* delayed, unsigned long long* pending);
extern "C" void RetroWifiNetSocketStats(int* rcvBuf, int* sndBuf);
extern "C" void RetroWifiNetGateStats(int* readyGate, unsigned long long* heldReplaced, unsigned long long* heldDelivered);
extern "C" unsigned long long RetroWifiNetBlankSuppressed(void);
extern "C" unsigned long long RetroWifiNetReadyRises(void);
extern "C" void RetroToolWifiTxGuardStats(unsigned long long* count, int* slot, unsigned* com, unsigned* busy);
extern "C" void RetroWifiNetBusyStats(int* on, unsigned long long* busySent,
                                      unsigned long long* readySent, unsigned long long* replayed);
extern "C" void RetroWifiNetExchangeStats(int* on, unsigned* pending, unsigned long long* assigned,
                                          unsigned long long* matched, unsigned long long* stale,
                                          unsigned long long* replayed);
extern "C" void RetroWifiNetClientReplyIdStats(unsigned long long* zero, unsigned long long* nonzero);
extern "C" unsigned int RetroWifiHwRead16(unsigned int addr);
extern "C" void RetroWifiHwWrite16(unsigned int addr, unsigned int value);
extern "C" unsigned int RetroWifiHwRead16At(uint64_t timestamp, unsigned int addr);
extern "C" void RetroWifiHwWrite16At(uint64_t timestamp, unsigned int addr, unsigned int value);
extern "C" unsigned int RetroWifiHwAdvanceTo(uint64_t target);
extern "C" uint64_t RetroWifiHwNextDeadline(void);
extern "C" unsigned long long RetroWifiHwOverdueMmio(void);
extern "C" bool RetroWifiHwStallActive(void);
extern "C" bool RetroWifiHwStallExpired(void);
extern "C" void RetroWifiHwResumeStall(void);
extern "C" void RetroWifiHwResumeStallAt(uint64_t coreNow);
extern "C" void RetroWifiHwStallStats(unsigned long long* count, unsigned long long* timeouts,
                                      unsigned long long* resumed);
extern "C" void RetroWifiHwNoteStallTimeout(void);
extern "C" void RetroWifiHwPrintStallMmio(void);
extern "C" void RetroWifiNetServicePoll(void);
extern "C" bool RetroWifiNetHasPendingRealReply(void);
extern "C" void RetroWifiNetStallPoll(int active);
extern "C" void RetroWifiNetStallRetryStats(int* on, unsigned long long* sends);
extern "C" void RetroWifiNetReadySignalStats(int* on, unsigned long long* sent, unsigned long long* replayed);
extern "C" void RetroWifiNetMaintenance(void);
extern "C" void RetroWifiNetPreReadyStats(int* on, unsigned long long* held, unsigned long long* released,
                                          unsigned long long* dropped, unsigned long long* keepalive,
                                          unsigned long long* notReady, unsigned long long* expired);
extern "C" void RetroWifiNetDumpExchLog(void);
extern "C" void RetroWifiNetStallPollStats(unsigned long long* polls, unsigned long long* wakeRows);
extern "C" void RetroToolWifiMpDiag(unsigned long long* ackTotal, unsigned long long* ackOk,
                                    unsigned long long* ackFail, unsigned long long* retry,
                                    unsigned long long* cmdTimeout, unsigned long long* irq12);
extern "C" void RetroToolWifiCmdRxDiag(unsigned long long* total, unsigned long long* ready,
                                       unsigned long long* aidZero, unsigned long long* maskNoAid);
extern "C" void RetroWifiHwPower(int on);
extern "C" void RetroWifiHwPowerAt(int on, uint64_t timestamp);
extern "C" void RetroWifiHwStats(unsigned long long* scheduled, unsigned long long* cancels,
                                 unsigned long long* ustimers, unsigned long long* irqs,
                                 unsigned long long* processed);
static uint64_t g_serviceWifiProcessed = 0;
static uint64_t g_rpcOpCounts[32] = {};
static uint64_t g_rpcRejected[32] = {};
static uint64_t g_rpcRejectedOther = 0;
static uint64_t g_hwEpochQpc = 0;
static uint64_t g_hwQpcFreq = 1;

static void ServicePublish(WifiRpcRings* r, const WifiRpcMsg& m) {
    uint32_t tail = load32(&r->evt_tail);
    uint32_t head = load32(&r->evt_head);
    if ((uint32_t)(tail - head) >= kRpcRingEntries) return; // consumer must keep up
    r->evts[tail % kRpcRingEntries] = m;
    store32(&r->evt_tail, tail + 1);
}

static void ServiceProcessRpc(Shared* s) {
    WifiRpcRings* r = RpcRingsOf(s);
    uint32_t head = load32(&r->cmd_head);
    const uint32_t tail = load32(&r->cmd_tail);
    while (head != tail) {
        WifiRpcMsg c = r->cmds[head % kRpcRingEntries];
        if (c.code < 32) ++g_rpcOpCounts[c.code];
        WifiRpcMsg e = {};
        e.seq = c.seq;
        e.addr = 0;
        e.value = 0;
        e.arg = 0;
        e.aux = 0;
        switch ((WifiRpcOp)c.code) {
        case kWifiOpNop:
            e.code = kWifiEvtPong;
            break;
        case kWifiOpPing:
            e.code = kWifiEvtPong;
            e.aux = c.arg;
            break;
        case kWifiOpRead16:
            if ((c.addr & 1u) || c.addr + 2 > 0x8000) {
                e.code = kWifiEvtError;
                e.addr = 1;
                ++g_rpcRejected[c.code];
            } else {
                e.code = kWifiEvtReadResult;
                e.value = RetroWifiHwRead16(c.addr);
            }
            break;
        case kWifiOpWrite16:
            if ((c.addr & 1u) || c.addr + 2 > 0x8000) {
                e.code = kWifiEvtError;
                e.addr = 1;
                ++g_rpcRejected[c.code];
            } else {
                RetroWifiHwWrite16(c.addr, c.value);
                e.code = kWifiEvtWriteAck;
                e.addr = c.addr;
                e.value = c.value & 0xFFFFu;
            }
            break;
        case kWifiOpRead32:
            if ((c.addr & 3u) || c.addr + 4 > 0x8000) {
                e.code = kWifiEvtError;
                e.addr = 1;
                ++g_rpcRejected[c.code];
            } else {
                e.code = kWifiEvtReadResult;
                e.value = (uint32_t)RetroWifiHwRead16(c.addr) |
                          ((uint32_t)RetroWifiHwRead16(c.addr + 2) << 16);
            }
            break;
        case kWifiOpWrite32:
            if ((c.addr & 3u) || c.addr + 4 > 0x8000) {
                e.code = kWifiEvtError;
                e.addr = 1;
                ++g_rpcRejected[c.code];
            } else {
                RetroWifiHwWrite16(c.addr, c.value & 0xFFFFu);
                RetroWifiHwWrite16(c.addr + 2, c.value >> 16);
                e.code = kWifiEvtWriteAck;
                e.addr = c.addr;
                e.value = c.value;
            }
            break;
        case kWifiOpGetClock:
            e.code = kWifiEvtClock;
            e.aux = load64(&s->virtual_cycles);
            break;
        case kWifiOpWifiPowerOn:
            RetroWifiHwPowerAt(1, c.arg);
            e.code = kWifiEvtWriteAck;
            break;
        case kWifiOpWifiPowerOff:
            RetroWifiHwPowerAt(0, c.arg);
            e.code = kWifiEvtWriteAck;
            break;
        case kWifiOpGetHwStats: {
            unsigned long long sched = 0, cancel = 0, ust = 0, irq = 0, processed = 0;
            RetroWifiHwStats(&sched, &cancel, &ust, &irq, &processed);
            e.code = kWifiEvtReadResult;
            e.value = (uint32_t)irq;
            e.aux = ust;
            e.addr = (uint32_t)cancel;
            g_serviceWifiProcessed = processed;
            break;
        }
        case kWifiOpFirmwareWord: {
            if ((c.addr & 3u) || c.addr + 4 > 512) {
                e.code = kWifiEvtError;
                e.addr = 1;
            } else {
                RetroWifiHwFirmwareWord(c.addr, c.value);
                e.code = kWifiEvtWriteAck;
                e.addr = c.addr;
                e.value = kWifiEvtWriteAck; // generic RPC returns e.value for WriteAck
            }
            break;
        }
        case kWifiOpFirmwareFinish: {
            RetroWifiHwFirmwareFinish(c.arg);
            e.code = kWifiEvtWriteAck;
            e.value = kWifiEvtWriteAck;
            break;
        }
        case kWifiOpMmioRead16At:
            if ((c.addr & 1u) || c.addr + 2 > 0x8000) {
                e.code = kWifiEvtError;
                e.addr = 1;
                ++g_rpcRejected[c.code];
            } else {
                e.code = kWifiEvtReadResult;
                e.value = RetroWifiHwRead16At(c.arg, c.addr);
            }
            break;
        case kWifiOpMmioWrite16At:
            if ((c.addr & 1u) || c.addr + 2 > 0x8000) {
                e.code = kWifiEvtError;
                e.addr = 1;
                ++g_rpcRejected[c.code];
            } else {
                RetroWifiHwWrite16At(c.arg, c.addr, c.value);
                e.code = kWifiEvtWriteAck;
                e.addr = c.addr;
                e.value = c.value & 0xFFFFu;
            }
            break;
        case kWifiOpAdvanceTo:
            e.code = kWifiEvtTimeAdvanced;
            e.value = RetroWifiHwAdvanceTo(c.arg);
            break;
        case kWifiOpGetNextDeadline:
            e.code = kWifiEvtReadResult;
            e.aux = RetroWifiHwNextDeadline();
            break;
        case kWifiOpBeginFrame:
            RetroWifiNetBeginFrame();
            e.code = kWifiEvtFrameAck;
            break;
        default:
            e.code = kWifiEvtError;
            e.addr = 2;
            if (c.code < 32) ++g_rpcRejected[c.code];
            else ++g_rpcRejectedOther;
            break;
        }
        ++g_serviceWifiProcessed;
        // Publish the deterministic next deadline; the clock itself is never
        // advanced here. Only MmioAt/AdvanceTo move device time.
        store64(WifiNextDeadlinePtr(s), RetroWifiHwNextDeadline());
        ServicePublish(r, e);
        ++head;
        store32(&r->cmd_head, head);
    }
}

static bool ServiceClientWaitEvent(WifiRpcRings* r, uint32_t& evtHead, WifiRpcMsg& out, int timeoutMs) {
    const uint64_t t0 = QpcNow();
    LARGE_INTEGER f;
    QueryPerformanceFrequency(&f);
    for (;;) {
        const uint32_t tail = load32(&r->evt_tail);
        if (load32(&r->evt_head) != tail) {
            evtHead = load32(&r->evt_head);
            if (evtHead != tail) {
                out = r->evts[evtHead % kRpcRingEntries];
                store32(&r->evt_head, evtHead + 1);
                return true;
            }
        }
        if ((QpcNow() - t0) * 1000ull / (uint64_t)f.QuadPart > (uint64_t)timeoutMs) return false;
        YieldProcessor();
    }
}

static bool ServiceClientCall(WifiRpcRings* r, uint32_t& cmdTail, uint32_t seq, uint32_t op,
                              uint32_t addr, uint32_t value, uint64_t arg, WifiRpcMsg& out) {
    WifiRpcMsg c = {};
    c.code = op;
    c.seq = seq;
    c.addr = addr;
    c.value = value;
    c.arg = arg;
    r->cmds[cmdTail % kRpcRingEntries] = c;
    store32(&r->cmd_tail, cmdTail + 1);
    ++cmdTail;
    uint32_t evtHead = load32(&r->evt_head);
    // skip unrelated events if any
    for (;;) {
        if (!ServiceClientWaitEvent(r, evtHead, out, 2000)) return false;
        if (out.seq == seq) return true;
    }
}

static int RunServiceClientTest(const char* mapName) {
    HANDLE h = nullptr;
    for (int i = 0; i < 2000 && !h; ++i) {
        h = OpenFileMappingA(FILE_MAP_ALL_ACCESS, FALSE, mapName);
        if (!h) Sleep(1);
    }
    if (!h) {
        std::fprintf(stderr, "[rtws-test] open mapping failed: %lu\n", GetLastError());
        return 20;
    }
    Shared* s = (Shared*)MapViewOfFile(h, FILE_MAP_ALL_ACCESS, 0, 0, kSharedSize);
    if (!s) return 21;
    for (int i = 0; i < 2000 && __atomic_load_n(&s->magic, __ATOMIC_ACQUIRE) != kMagic; ++i) Sleep(1);
    if (s->magic != kMagic || s->version != kVersion) {
        std::fprintf(stderr, "[rtws-test] bad magic/version magic=%08X version=%u want=%u\n",
                     s->magic, s->version, kVersion);
        return 22;
    }
    WifiRpcRings* r = RpcRingsOf(s);
    // Start the service's virtual clock the same way the core client does, so
    // GetClock/clock_advances exercise both the RPC ring and the clock ABI.
    store64(&s->start_cycles, 1000000ull);
    const uint32_t connSeq = load32(&s->connect_seq) + 1;
    store32(&s->connect_seq, connSeq);
    for (int i = 0; i < 2000 && load32(&s->ack_seq) != connSeq; ++i) YieldProcessor();
    uint32_t cmdTail = load32(&r->cmd_tail);
    WifiRpcMsg out{};
    int fails = 0;
    auto check = [&](const char* name, bool ok) {
        std::printf("[rtws-test] %s: %s\n", name, ok ? "PASS" : "FAIL");
        if (!ok) ++fails;
    };
    uint32_t seq = 1;
    bool ok = ServiceClientCall(r, cmdTail, seq++, kWifiOpPing, 0, 0, 0x123456789ABCDEF0ull, out);
    check("ping", ok && out.code == kWifiEvtPong && out.aux == 0x123456789ABCDEF0ull);
    ok = ServiceClientCall(r, cmdTail, seq++, kWifiOpWrite16, 0x0028, 0x0005, 0, out);
    check("write16", ok && out.code == kWifiEvtWriteAck);
    ok = ServiceClientCall(r, cmdTail, seq++, kWifiOpRead16, 0x0028, 0, 0, out);
    check("read16", ok && out.code == kWifiEvtReadResult && out.value == 0x0005);
    ok = ServiceClientCall(r, cmdTail, seq++, kWifiOpWrite32, 0x0028, 0x00010005, 0, out);
    check("write32", ok && out.code == kWifiEvtWriteAck);
    ok = ServiceClientCall(r, cmdTail, seq++, kWifiOpRead32, 0x0028, 0, 0, out);
    check("read32", ok && out.code == kWifiEvtReadResult && out.value == 0x00010005);
    ok = ServiceClientCall(r, cmdTail, seq++, kWifiOpGetClock, 0, 0, 0, out);
    const uint64_t c1 = out.aux;
    check("getclock", ok && out.code == kWifiEvtClock && c1 > 0);
    // back-to-back 200 pings: exercise ring wraparound/producer-consumer
    bool batchOk = true;
    for (int i = 0; i < 200; ++i) {
        ok = ServiceClientCall(r, cmdTail, seq++, kWifiOpPing, 0, 0, (uint64_t)i, out);
        if (!ok || out.code != kWifiEvtPong || out.aux != (uint64_t)i) batchOk = false;
    }
    check("batch200", batchOk);
    ok = ServiceClientCall(r, cmdTail, seq++, kWifiOpGetClock, 0, 0, 0, out);
    const uint64_t c2 = out.aux;
    check("clock_advances", ok && out.code == kWifiEvtClock && out.aux >= c1);
    ok = ServiceClientCall(r, cmdTail, seq++, kWifiOpWrite16, 0x0036, 0, 0, out);
    check("powerus_clear", ok && out.code == kWifiEvtWriteAck);
    ok = ServiceClientCall(r, cmdTail, seq++, kWifiOpWifiPowerOn, 0, 0, 0, out);
    check("wifi_power_on", ok && out.code == kWifiEvtWriteAck);
    Sleep(30);
    ok = ServiceClientCall(r, cmdTail, seq++, kWifiOpGetHwStats, 0, 0, 0, out);
    check("qpc_sleep_does_not_advance", ok && out.code == kWifiEvtReadResult && out.aux == 0);
    // v3: the clock is lockstep-driven. 200000 master cycles at 33.5MHz is
    // about 5.97ms and must produce ~200000/268 = 746 Wi-Fi ticks; nothing
    // advances while the host merely sleeps.
    ok = ServiceClientCall(r, cmdTail, seq++, kWifiOpAdvanceTo, 0, 0, 200000ull, out);
    check("advance_to_200k", ok && out.code == kWifiEvtTimeAdvanced && out.value > 700 && out.value < 800);
    ok = ServiceClientCall(r, cmdTail, seq++, kWifiOpGetHwStats, 0, 0, 0, out);
    const unsigned long long ustimers = out.aux;
    check("service_timer_drives_ustimer", ok && out.code == kWifiEvtReadResult && ustimers > 700);
    ok = ServiceClientCall(r, cmdTail, seq++, kWifiOpWifiPowerOff, 0, 0, 0, out);
    check("wifi_power_off", ok && out.code == kWifiEvtWriteAck);
    const uint64_t irqBefore = load64(WifiIrqSeqPtr(s));
    ok = ServiceClientCall(r, cmdTail, seq++, kWifiOpWrite16, 0x0012, 0xFFFF, 0, out);
    check("wifi_ie_enable", ok && out.code == kWifiEvtWriteAck);
    ok = ServiceClientCall(r, cmdTail, seq++, kWifiOpWrite16, 0x021C, 0x0001, 0, out);
    check("wifi_irq_set", ok && out.code == kWifiEvtWriteAck);
    const uint64_t irqAfter = load64(WifiIrqSeqPtr(s));
    check("irq_mailbox_delivered", irqAfter > irqBefore);
    ok = ServiceClientCall(r, cmdTail, seq++, kWifiOpRead16, 0x0001, 0, 0, out);
    check("bad_address", ok && out.code == kWifiEvtError);
    store32(&s->stop_requested, 1);
    std::printf("[rtws-test] result=%s clock_before=%llu clock_after=%llu ustimer_calls=%llu\n", fails == 0 ? "PASS" : "FAIL",
                (unsigned long long)c1, (unsigned long long)c2, ustimers);
    UnmapViewOfFile(s);
    CloseHandle(h);
    return fails == 0 ? 0 : 23;
}

int main(int argc, char** argv) {
    // Never let the service's own Wifi::Read/Write take the core-side RPC proxy
    // branch when the parent sets RETROTOOL_WIFI_SERVICE_HW=1 for the core.
    SetEnvironmentVariableA("RETROTOOL_WIFI_SERVICE_HW", "0");
    _putenv("RETROTOOL_WIFI_SERVICE_HW=0");
    SetEnvironmentVariableA("RETROTOOL_WIFI_LOCAL_TRACE", "0");
    _putenv("RETROTOOL_WIFI_LOCAL_TRACE=0");
    const char* mapName = nullptr;
    DWORD parentPid = 0;
    int seconds = 300;
    int selftestMs = 0;
    int role = 0;
    int udpPort = 0;
    bool clientTest = false;
    for (int i = 1; i < argc; ++i) {
        if (strcmp(argv[i], "--map") == 0 && i + 1 < argc) mapName = argv[++i];
        else if (strcmp(argv[i], "--seconds") == 0 && i + 1 < argc) seconds = atoi(argv[++i]);
        else if (strcmp(argv[i], "--parent-pid") == 0 && i + 1 < argc) parentPid = (DWORD)strtoul(argv[++i], nullptr, 10);
        else if (strcmp(argv[i], "--role") == 0 && i + 1 < argc) role = atoi(argv[++i]);
        else if (strcmp(argv[i], "--udp-port") == 0 && i + 1 < argc) udpPort = atoi(argv[++i]);
        else if (strcmp(argv[i], "--selftest-ms") == 0 && i + 1 < argc) selftestMs = atoi(argv[++i]);
        else if (strcmp(argv[i], "--client-test") == 0) clientTest = true;
    }
    if (!mapName || !*mapName) {
        std::fprintf(stderr, "usage: RetroToolNdsWifiService --map <Local\\name> [--role N] [--seconds N] [--parent-pid PID] [--selftest-ms N]\n");
        return 2;
    }
    if (clientTest) return RunServiceClientTest(mapName);
    if (role > 0) {
        // Diagnostic only: let the two services write separate Wi-Fi/MP budget
        // timelines. Nothing is opened unless the caller provides this dir.
        char dir[768] = {};
        if (GetEnvironmentVariableA("RETROTOOL_WIFI_SERVICE_BUDGET_DIR", dir, sizeof(dir)) > 0) {
            char path[1024];
            std::snprintf(path, sizeof(path), "%s\\svc%d.budget.log", dir, role);
            _putenv_s("RETROTOOL_MP_BUDGET_LOG", path);
            std::snprintf(path, sizeof(path), "%s\\svc%d.reply.log", dir, role);
            _putenv_s("RETROTOOL_MP_REPLY_LOG", path);
        }
        if (GetEnvironmentVariableA("RETROTOOL_WIFI_SERVICE_EXCH_DIR", dir, sizeof(dir)) > 0) {
            char path[1024];
            std::snprintf(path, sizeof(path), "%s\\svc%d.exch.log", dir, role);
            _putenv_s("RETROTOOL_MP_EXCH_DUMP", path);
        }
    }

    HANDLE hMap = CreateFileMappingA(INVALID_HANDLE_VALUE, nullptr, PAGE_READWRITE, 0, kSharedSize, mapName);
    if (!hMap) {
        std::fprintf(stderr, "[rtws] CreateFileMapping failed: %lu\n", GetLastError());
        return 3;
    }
    if (GetLastError() == ERROR_ALREADY_EXISTS) {
        std::fprintf(stderr, "[rtws] mapping already exists: %s\n", mapName);
        CloseHandle(hMap);
        return 4;
    }
    Shared* s = (Shared*)MapViewOfFile(hMap, FILE_MAP_ALL_ACCESS, 0, 0, kSharedSize);
    if (!s) {
        std::fprintf(stderr, "[rtws] MapViewOfFile failed: %lu\n", GetLastError());
        CloseHandle(hMap);
        return 5;
    }

    LARGE_INTEGER freq;
    QueryPerformanceFrequency(&freq);
    store64(&s->qpc_freq, (uint64_t)freq.QuadPart);
    s->service_pid = GetCurrentProcessId();
    s->role = (uint32_t)role;
    s->struct_size = sizeof(Shared);
    s->version = kVersion;
    s->epoch_qpc = QpcNow();
    s->start_cycles = 0;
    s->connected = 0;
    store64(WifiNextDeadlinePtr(s), UINT64_MAX);
    __atomic_store_n(&s->magic, kMagic, __ATOMIC_RELEASE);
    RetroWifiHwSetIrqMailbox(WifiIrqSeqPtr(s));
    if (udpPort > 0) RetroWifiNetInit(role, udpPort);

    const uint64_t t0 = QpcNow();
    const double freqD = (double)freq.QuadPart;
    RetroWifiHwInit();
    const uint64_t hwEpoch = t0;
    g_hwEpochQpc = t0;
    g_hwQpcFreq = (uint64_t)freq.QuadPart;
    store64(WifiNextDeadlinePtr(s), RetroWifiHwNextDeadline());
    std::printf("[rtws] started pid=%lu role=%d map=%s freq=%llu\n", GetCurrentProcessId(), role, mapName,
                (unsigned long long)freq.QuadPart);
    std::fflush(stdout);

    uint32_t lastSeq = 0;
    uint64_t loops = 0;
    uint64_t lastParentCheck = 0;
    if (selftestMs > 0) {
        // Local clock self-test: no core needed. Connect ourselves to start the clock.
        store64(&s->start_cycles, 1000000);
        store32(&s->connected, 0);
        store64(&s->epoch_qpc, QpcNow());
        store32(&s->connect_seq, 1);
        lastSeq = 0;
    }
    for (;;) {
        const uint64_t now = QpcNow();
        const uint32_t seq = load32(&s->connect_seq);
        if (seq != lastSeq && seq != 0) {
            store32(&s->connected, 0);
            store64(&s->epoch_qpc, now);
            const uint64_t start = load64(&s->start_cycles);
            store64(&s->virtual_cycles, start);
            store64(&s->virtual_us, 0);
            store64(&s->ticks_emitted, 0);
            add64(&s->connect_count, 1);
            store32(&s->ack_seq, seq);
            store32(&s->connected, 1);
            lastSeq = seq;
        } else if (load32(&s->connected)) {
            const uint64_t vc = VirtualCyclesAt(s, now);
            const uint64_t start = load64(&s->start_cycles);
            const uint64_t el = vc >= start ? vc - start : 0;
            store64(&s->virtual_cycles, vc);
            store64(&s->virtual_us, el * 1000000ull / kArm7ClockHz);
            store64(&s->ticks_emitted, el * 1000000ull / (kArm7ClockHz * kTickUs));
        }
        // M1 lockstep: the QPC loop only paces the frontend; it never advances
        // device state. Device time moves solely in ServiceProcessRpc.
        store64(&s->service_loops, ++loops);
        ServiceProcessRpc(s);
        RetroWifiNetMaintenance();
        if (RetroWifiHwStallActive()) {
            RetroWifiNetStallPoll(1);
            const bool gotReplies = RetroWifiNetHasPendingRealReply();
            if (gotReplies || RetroWifiHwStallExpired()) {
                if (!gotReplies) RetroWifiHwNoteStallTimeout();
                RetroWifiHwResumeStallAt(load64(&s->cpu_sys_cycles));
                RetroWifiNetStallPoll(0);
                store64(WifiNextDeadlinePtr(s), RetroWifiHwNextDeadline());
            }
        }

        if (load32(&s->stop_requested)) break;
        if (selftestMs > 0) {
            if ((now - t0) * 1000ull / (uint64_t)freq.QuadPart >= (uint64_t)selftestMs) break;
        } else if ((now - t0) >= (uint64_t)seconds * (uint64_t)freq.QuadPart) {
            break;
        }
        if (parentPid && (loops & 0x3ff) == 0 && now > lastParentCheck) {
            lastParentCheck = now;
            if (!ProcessAlive(parentPid)) break;
        }
        // Stay hot so a connect request is acknowledged in microseconds, not
        // after an OS time-slice sleep. One pinned core per service is the cost
        // of a cycle-accurate hardware clock for this prototype.
        YieldProcessor();
    }

    // Goodbye to the peer service before this process closes its socket.
    RetroWifiNetNotifyLeaving();
    const uint64_t end = QpcNow();
    const double wallMs = (double)(end - t0) * 1000.0 / freqD;
    const uint64_t start = load64(&s->start_cycles);
    const uint64_t vc = load64(&s->virtual_cycles);
    const double virtMs = vc >= start ? (double)(vc - start) * 1000.0 / (double)kArm7ClockHz : 0.0;
    std::printf("[rtws] stop pid=%lu role=%d loops=%llu connects=%llu wall_ms=%.3f virtual_ms=%.3f ratio=%.6f ticks=%llu cpu_wait_calls=%llu cpu_wait_ms=%.3f cpu_max_lag_ms=%.3f cpu_sys_cycles=%llu cpu_hb=%llu last_anchor_age_ms=%.3f\n",
                GetCurrentProcessId(), role, (unsigned long long)loops,
                (unsigned long long)load64(&s->connect_count), wallMs, virtMs,
                wallMs > 0 ? virtMs / wallMs : 0.0, (unsigned long long)load64(&s->ticks_emitted),
                (unsigned long long)load64(&s->cpu_wait_calls),
                (double)load64(&s->cpu_wait_us) / 1000.0,
                (double)load64(&s->cpu_max_lag_us) / 1000.0,
                (unsigned long long)load64(&s->cpu_sys_cycles),
                (unsigned long long)load64(&s->cpu_heartbeat),
                (double)(end - load64(&s->epoch_qpc)) * 1000.0 / freqD);
    unsigned long long hwSched = 0, hwCancel = 0, hwUst = 0, hwIrq = 0, hwProcessed = 0;
    RetroWifiHwStats(&hwSched, &hwCancel, &hwUst, &hwIrq, &hwProcessed);
    std::printf("[rtws] hw_stats role=%d rpc=%llu processed=%llu scheduled=%llu cancels=%llu ustimer=%llu irq=%llu\n",
                role, (unsigned long long)g_serviceWifiProcessed, hwProcessed, hwSched, hwCancel, hwUst, hwIrq);
    std::printf("[rtws] rpc_ops read16=%llu write16=%llu poweron=%llu poweroff=%llu stats=%llu\n",
                (unsigned long long)g_rpcOpCounts[kWifiOpRead16],
                (unsigned long long)g_rpcOpCounts[kWifiOpWrite16],
                (unsigned long long)g_rpcOpCounts[kWifiOpWifiPowerOn],
                (unsigned long long)g_rpcOpCounts[kWifiOpWifiPowerOff],
                (unsigned long long)g_rpcOpCounts[kWifiOpGetHwStats]);
    std::printf("[rtws] lockstep mmio_read=%llu mmio_write=%llu advance=%llu getdeadline=%llu overdue_mmio=%llu\n",
                (unsigned long long)g_rpcOpCounts[kWifiOpMmioRead16At],
                (unsigned long long)g_rpcOpCounts[kWifiOpMmioWrite16At],
                (unsigned long long)g_rpcOpCounts[kWifiOpAdvanceTo],
                (unsigned long long)g_rpcOpCounts[kWifiOpGetNextDeadline],
                RetroWifiHwOverdueMmio());
    std::printf("[rtws] begin_frame=%llu\n", (unsigned long long)g_rpcOpCounts[kWifiOpBeginFrame]);
    std::printf("[rtws] peer_gone=%d\n", RetroWifiNetPeerGone());
    std::printf("[rtws] rpc_rejected read16=%llu write16=%llu read32=%llu write32=%llu other=%llu\n",
                (unsigned long long)g_rpcRejected[kWifiOpRead16],
                (unsigned long long)g_rpcRejected[kWifiOpWrite16],
                (unsigned long long)g_rpcRejected[kWifiOpRead32],
                (unsigned long long)g_rpcRejected[kWifiOpWrite32],
                (unsigned long long)g_rpcRejectedOther);
    unsigned long long stallCount = 0, stallTimeouts = 0, stallResumed = 0;
    RetroWifiHwStallStats(&stallCount, &stallTimeouts, &stallResumed);
    unsigned long long stallPolls = 0, stallWakeRows = 0;
    RetroWifiNetStallPollStats(&stallPolls, &stallWakeRows);
    std::printf("[rtws] stall_reply count=%llu resumed=%llu timeouts=%llu polls=%llu wake_rows=%llu\n",
                stallCount, stallResumed, stallTimeouts, stallPolls, stallWakeRows);
    int stallRetryOn = 0;
    unsigned long long stallRetrySends = 0;
    RetroWifiNetStallRetryStats(&stallRetryOn, &stallRetrySends);
    std::printf("[rtws] stall_retry_ms=%d sends=%llu\n", stallRetryOn, stallRetrySends);
    int readySigOn = 0;
    unsigned long long readySigSent = 0, readySigReplayed = 0;
    RetroWifiNetReadySignalStats(&readySigOn, &readySigSent, &readySigReplayed);
    std::printf("[rtws] ready_signal on=%d sent=%llu replayed=%llu\n",
                readySigOn, readySigSent, readySigReplayed);
    int preReadyOn = 0;
    unsigned long long preHeld = 0, preReleased = 0, preDropped = 0;
    unsigned long long preKeepalive = 0, preNotReady = 0, preExpired = 0;
    RetroWifiNetPreReadyStats(&preReadyOn, &preHeld, &preReleased, &preDropped,
                              &preKeepalive, &preNotReady, &preExpired);
    std::printf("[rtws] pre_ready_gate on=%d held=%llu released=%llu dropped=%llu ready_tx=%llu notready_tx=%llu expired=%llu\n",
                preReadyOn, preHeld, preReleased, preDropped, preKeepalive, preNotReady, preExpired);
    RetroWifiNetDumpExchLog();
    RetroWifiHwPrintStallMmio();
    unsigned long long diagAckTotal = 0, diagAckOk = 0, diagAckFail = 0;
    unsigned long long diagRetry = 0, diagCmdTimeout = 0, diagIrq12 = 0;
    RetroToolWifiMpDiag(&diagAckTotal, &diagAckOk, &diagAckFail,
                        &diagRetry, &diagCmdTimeout, &diagIrq12);
    std::printf("[rtws] mp_diag ack_total=%llu ack_ok=%llu ack_fail=%llu retry=%llu cmd_timeout=%llu irq12=%llu\n",
                diagAckTotal, diagAckOk, diagAckFail, diagRetry, diagCmdTimeout, diagIrq12);
    unsigned long long crxTotal = 0, crxReady = 0, crxAidZero = 0, crxMaskNoAid = 0;
    RetroToolWifiCmdRxDiag(&crxTotal, &crxReady, &crxAidZero, &crxMaskNoAid);
    std::printf("[rtws] cmd_rx_diag total=%llu ready=%llu aid_zero=%llu mask_no_aid=%llu\n",
                crxTotal, crxReady, crxAidZero, crxMaskNoAid);
    unsigned long long netSent = 0, netRecv = 0, netRecvBytes = 0;
    RetroWifiNetStats(&netSent, &netRecv, &netRecvBytes);
    std::printf("[rtws] net_stats sent=%llu recv=%llu recv_bytes=%llu\n", netSent, netRecv, netRecvBytes);
    unsigned long long mpOther = 0, mpCmd = 0, mpReplyReal = 0, mpReplyBlank = 0,
                       mpClaim = 0, mpOldReply = 0, mpBlankSignal = 0;
    RetroWifiNetMpStats(&mpOther, &mpCmd, &mpReplyReal, &mpReplyBlank, &mpClaim, &mpOldReply, &mpBlankSignal);
    std::printf("[rtws] mp_stats other=%llu cmd_ack=%llu reply_real=%llu reply_blank=%llu claimed=%llu old_reply=%llu blank_signal=%llu\n",
                mpOther, mpCmd, mpReplyReal, mpReplyBlank, mpClaim, mpOldReply, mpBlankSignal);
    int delayMs = 0;
    unsigned long long delayedPackets = 0, pendingPackets = 0;
    RetroWifiNetDelayStats(&delayMs, &delayedPackets, &pendingPackets);
    std::printf("[rtws] net_delay one_way_ms=%d delayed_packets=%llu pending_at_stop=%llu\n",
                delayMs, delayedPackets, pendingPackets);
    int rcvBuf = 0, sndBuf = 0;
    RetroWifiNetSocketStats(&rcvBuf, &sndBuf);
    std::printf("[rtws] net_socket rcvbuf=%d sndbuf=%d\n", rcvBuf, sndBuf);
    int readyGate = 0;
    unsigned long long heldReplaced = 0, heldDelivered = 0;
    RetroWifiNetGateStats(&readyGate, &heldReplaced, &heldDelivered);
    std::printf("[rtws] ready_gate on=%d held_replaced=%llu held_delivered=%llu\n",
                readyGate, heldReplaced, heldDelivered);
    std::printf("[rtws] blank_suppressed=%llu\n", RetroWifiNetBlankSuppressed());
    std::printf("[rtws] ready_rises=%llu\n", RetroWifiNetReadyRises());
    unsigned long long txGuardCount = 0; int txGuardSlot = 0; unsigned txGuardCom = 0, txGuardBusy = 0;
    RetroToolWifiTxGuardStats(&txGuardCount, &txGuardSlot, &txGuardCom, &txGuardBusy);
    std::printf("[rtws] tx_guard count=%llu last_slot=%d last_com=%u last_txbusy=%04X\n",
                txGuardCount, txGuardSlot, txGuardCom, txGuardBusy);
    int busyOn = 0; unsigned long long busySent = 0, readySent = 0, replayed = 0;
    RetroWifiNetBusyStats(&busyOn, &busySent, &readySent, &replayed);
    std::printf("[rtws] busy_protocol on=%d busy_sent=%llu ready_sent=%llu cmd_replayed=%llu\n",
                busyOn, busySent, readySent, replayed);
    int exOn = 0; unsigned exPending = 0; unsigned long long exAssigned = 0, exMatched = 0, exStale = 0, exReplay = 0;
    RetroWifiNetExchangeStats(&exOn, &exPending, &exAssigned, &exMatched, &exStale, &exReplay);
    std::printf("[rtws] exchange_id on=%d pending=%u assigned=%llu matched=%llu stale=%llu replayed=%llu\n",
                exOn, exPending, exAssigned, exMatched, exStale, exReplay);
    unsigned long long replyIdZero = 0, replyIdNonzero = 0;
    RetroWifiNetClientReplyIdStats(&replyIdZero, &replyIdNonzero);
    std::printf("[rtws] client_reply_id zero=%llu nonzero=%llu\n", replyIdZero, replyIdNonzero);
    RetroWifiNetDumpBlockDiag();
    std::fflush(stdout);
    UnmapViewOfFile(s);
    CloseHandle(hMap);
    return 0;
}
