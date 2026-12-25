/*
    Copyright 2023 Jesse Talavera-Greenberg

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

#include "libretro.hpp"

// NOT UNUSED; GPU.h doesn't #include OpenGL, so I do it here.
// This must come before <GPU.h>!
#include "PlatformOGLPrivate.h"

#include <chrono>
#include <cstddef>
#include <cstdarg>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <ctime>
#include <memory>
#include <span>

#include <compat/strl.h>
#include <file/file_path.h>
#include <libretro.h>
#include <retro_assert.h>
#include <retro_miscellaneous.h>

#undef isnan
#include <fmt/format.h>

#include "config/config.hpp"
#include "core/core.hpp"
#include "environment.hpp"
#include "exceptions.hpp"
#include "info.hpp"
#include "retro/task_queue.hpp"
#include "sram.hpp"
#include "tracy.hpp"
#include "version.hpp"
#include "retrotool_wifi_service.h"

using namespace melonDS;
using std::make_optional;
using std::optional;
using std::nullopt;
using std::span;
using std::string;
using std::string_view;
using std::unique_ptr;
using std::make_unique;
using retro::task::TaskSpec;

namespace MelonDsDs {
    // Aligned with CoreState to prevent undefined behavior
    alignas(CoreState) static std::array<std::byte, sizeof(CoreState)> CoreStateBuffer;
    CoreState& Core = *reinterpret_cast<CoreState*>(CoreStateBuffer.data());
}

PUBLIC_SYMBOL void retro_init(void) {
#ifdef HAVE_TRACY
    tracy::StartupProfiler();
#endif
    TracySetProgramName(MELONDSDS_VERSION);
    ZoneScopedN(TracyFunction);
    retro::env::init();
    retro::debug("retro_init");
    retro::info("{} {}", MELONDSDS_NAME, MELONDSDS_VERSION);
    retro_assert(!MelonDsDs::Core.IsInitialized());

    retro::task::init(false, nullptr);

    memset(MelonDsDs::CoreStateBuffer.data(), 0, MelonDsDs::CoreStateBuffer.size());
    new(&MelonDsDs::CoreStateBuffer) MelonDsDs::CoreState(); // placement-new the CoreState
    retro_assert(MelonDsDs::Core.IsInitialized());
}

PUBLIC_SYMBOL bool retro_load_game(const struct retro_game_info *info) {
    ZoneScopedN(TracyFunction);
    if (info) {
        ZoneText(info->path, strlen(info->path));
        retro::debug("retro_load_game(\"{}\", {})", info->path ? info->path : "", info->size);
    }
    else {
        retro::debug("retro_load_game(<no content>)");
    }

    std::span<const retro_game_info> content = info ? std::span(info, 1) : std::span<const retro_game_info>();

    return MelonDsDs::Core.LoadGame(MelonDsDs::MELONDSDS_GAME_TYPE_NDS, content);
}

PUBLIC_SYMBOL void retro_get_system_av_info(struct retro_system_av_info *info) {
    ZoneScopedN(TracyFunction);
    retro::debug(TracyFunction);

    retro_assert(info != nullptr);

    *info = MelonDsDs::Core.GetSystemAvInfo();

    retro::debug("retro_get_system_av_info finished");
}

PUBLIC_SYMBOL void retro_set_controller_port_device(unsigned port, unsigned device) {
    MelonDsDs::Core.GetInputState().SetControllerPortDevice(port, device);
}

PUBLIC_SYMBOL [[gnu::hot]] void retro_run(void) {
    {
        ZoneScopedN(TracyFunction);
        MelonDsDs::Core.Run();
    }
    FrameMark;
}

extern "C" void RetroToolWifiMpDiag(unsigned long long*, unsigned long long*, unsigned long long*,
                                    unsigned long long*, unsigned long long*, unsigned long long*);
extern "C" void RetroToolWifiCmdRxDiag(unsigned long long*, unsigned long long*,
                                       unsigned long long*, unsigned long long*);

PUBLIC_SYMBOL void retro_unload_game(void) {
    ZoneScopedN(TracyFunction);
    using MelonDsDs::Core;
    retro::debug("retro_unload_game()");
    // No need to flush SRAM to the buffer, Platform::WriteNDSSave has been doing that for us this whole time
    // No need to flush the homebrew save data either, the CartHomebrew destructor does that

    // The cleanup handlers for each task will flush data to disk if needed
    retro::task::reset();
    retro::task::wait();
    retro::task::deinit();

    Core.UnloadGame();

    // RetroTool diagnostic-only: when RETROTOOL_WIFI_DIAG is set, dump the
    // same in-process WiFi counters the service prints at shutdown. This does
    // not change emulation behaviour or the default path.
    if (const char* diag = std::getenv("RETROTOOL_WIFI_DIAG"); diag != nullptr && *diag != '\0' && *diag != '0') {
        unsigned long long ackTotal = 0, ackOk = 0, ackFail = 0, retry = 0, timeout = 0, irq12 = 0;
        RetroToolWifiMpDiag(&ackTotal, &ackOk, &ackFail, &retry, &timeout, &irq12);
        unsigned long long rxTotal = 0, rxReady = 0, rxAidZero = 0, rxMaskNoAid = 0;
        RetroToolWifiCmdRxDiag(&rxTotal, &rxReady, &rxAidZero, &rxMaskNoAid);
        std::fprintf(stderr,
                     "[ttdiag] mp_diag ack_total=%llu ack_ok=%llu ack_fail=%llu retry=%llu cmd_timeout=%llu irq12=%llu\n"
                     "[ttdiag] cmd_rx_diag total=%llu ready=%llu aid_zero=%llu mask_no_aid=%llu\n",
                     ackTotal, ackOk, ackFail, retry, timeout, irq12,
                     rxTotal, rxReady, rxAidZero, rxMaskNoAid);
        std::fflush(stderr);
    }
}

PUBLIC_SYMBOL unsigned retro_get_region(void) {
    return RETRO_REGION_NTSC;
}

PUBLIC_SYMBOL bool retro_load_game_special(unsigned type, const struct retro_game_info *info, size_t num) {
    ZoneScopedN(TracyFunction);
    retro::debug("retro_load_game_special({}, {}, {})", MelonDsDs::get_game_type_name(type), fmt::ptr(info), num);

    return MelonDsDs::Core.LoadGame(type, std::span(info, num));
}

// We deinitialize all these variables just in case the frontend doesn't unload the dynamic library.
// It might be keeping the library around for debugging purposes,
// or it might just be buggy.
PUBLIC_SYMBOL void retro_deinit(void) {
    RetroToolWifiServiceShutdown();
    { // Scoped so that we can capture one last scope before shutting down the profiler
        ZoneScopedN(TracyFunction);
        retro::debug("retro_deinit()");
        retro::task::deinit();
        MelonDsDs::Core.~CoreState(); // placement delete
        memset(MelonDsDs::CoreStateBuffer.data(), 0, MelonDsDs::CoreStateBuffer.size());
        retro_assert(!MelonDsDs::Core.IsInitialized());
        retro::env::deinit();
    }

#ifdef HAVE_TRACY
    tracy::ShutdownProfiler();
#endif
}

PUBLIC_SYMBOL unsigned retro_api_version(void) {
    return RETRO_API_VERSION;
}

PUBLIC_SYMBOL void retro_get_system_info(struct retro_system_info *info) {
    info->library_name = MELONDSDS_NAME;
    info->block_extract = false;
    info->library_version = MELONDSDS_VERSION;
    info->need_fullpath = false;
    info->valid_extensions = "nds|ids|dsi";
}

PUBLIC_SYMBOL void retro_reset(void) {
    ZoneScopedN(TracyFunction);
    retro::debug("retro_reset()\n");

    try {
        MelonDsDs::Core.Reset();
    }
    catch (const MelonDsDs::opengl_exception& e) {
        retro::error("{}", e.what());
        retro::set_error_message(e.user_message());
        retro::shutdown();
        // TODO: Instead of shutting down, fall back to the software renderer
    }
    catch (const MelonDsDs::emulator_exception& e) {
        retro::error("{}", e.what());
        retro::set_error_message(e.user_message());
        retro::shutdown();
    }
    catch (const std::exception& e) {
        retro::set_error_message(e.what());
        retro::shutdown();
    }
    catch (...) {
        retro::set_error_message("An unknown error has occurred.");
        retro::shutdown();
    }
}

PUBLIC_SYMBOL void retro_cheat_reset(void) {
    ZoneScopedN(TracyFunction);

    MelonDsDs::Core.CheatReset();
}

PUBLIC_SYMBOL void retro_cheat_set(unsigned index, bool enabled, const char *code) {
    // Cheat codes are small programs, so we can't exactly turn them off (that would be undoing them)
    ZoneScopedN(TracyFunction);

    MelonDsDs::Core.CheatSet(index, enabled, code);
}

static const char *memory_type_name(unsigned type)
{
    switch (type) {
        case RETRO_MEMORY_SAVE_RAM:
            return "RETRO_MEMORY_SAVE_RAM";
        case RETRO_MEMORY_RTC:
            return "RETRO_MEMORY_RTC";
        case RETRO_MEMORY_SYSTEM_RAM:
            return "RETRO_MEMORY_SYSTEM_RAM";
        case RETRO_MEMORY_VIDEO_RAM:
            return "RETRO_MEMORY_VIDEO_RAM";
        case MelonDsDs::MELONDSDS_MEMORY_GBA_SAVE_RAM:
            return "MELONDSDS_MEMORY_GBA_SAVE_RAM";
        default:
            return "<unknown>";
    }
}

PUBLIC_SYMBOL size_t retro_serialize_size(void) {
    ZoneScopedN(TracyFunction);

    return MelonDsDs::Core.SerializeSize();
}

PUBLIC_SYMBOL bool retro_serialize(void *data, size_t size) {
    ZoneScopedN(TracyFunction);

    return MelonDsDs::Core.Serialize(std::span(static_cast<std::byte*>(data), size));
}

PUBLIC_SYMBOL bool retro_unserialize(const void *data, size_t size) {
    ZoneScopedN(TracyFunction);
    retro::debug("retro_unserialize({}, {})", data, size);

    return MelonDsDs::Core.Unserialize(std::span(static_cast<const std::byte*>(data), size));
}

PUBLIC_SYMBOL void *retro_get_memory_data(unsigned type) {
    ZoneScopedN(TracyFunction);
    retro::debug("retro_get_memory_data({})\n", memory_type_name(type));

    return MelonDsDs::Core.GetMemoryData(type);
}

PUBLIC_SYMBOL size_t retro_get_memory_size(unsigned type) {
    ZoneScopedN(TracyFunction);

    return MelonDsDs::Core.GetMemorySize(type);
}

extern "C" void MelonDsDs::HardwareContextReset() noexcept {
    try {
        Core.ResetRenderState();
    }
    catch (const opengl_exception& e) {
        // RenderStateWrapper::ContextReset catches these itself
        // and arranges a fallback to software rendering on the next frame,
        // so this only runs if one escapes from somewhere else.
        retro::error("{}", e.what());
        retro::set_error_message(e.user_message());
        retro::shutdown();
    }
    catch (const emulator_exception& e) {
        retro::error("{}", e.what());
        retro::set_error_message(e.user_message());
        retro::shutdown();
    }
    catch (const std::exception& e) {
        retro::set_error_message(e.what());
        retro::shutdown();
    }
    catch (...) {
        retro::set_error_message("OpenGL context initialization failed with an unknown error. Please report this issue.");
        retro::shutdown();
    }
}

extern "C" void MelonDsDs::HardwareContextDestroyed() noexcept {
    Core.DestroyRenderState();
}

extern "C" bool MelonDsDs::UpdateOptionVisibility() noexcept {
    return Core.UpdateOptionVisibility();
}

int Platform::Net_SendPacket(u8* data, int len, void*) {
    ZoneScopedN(TracyFunction);

    return MelonDsDs::Core.LanSendPacket(std::span((std::byte*)data, len));
}

int Platform::Net_RecvPacket(u8* data, void*) {
    ZoneScopedN(TracyFunction);

    return MelonDsDs::Core.LanRecvPacket(data);
}

void Platform::WriteNDSSave(const u8 *savedata, u32 savelen, u32 writeoffset, u32 writelen, void*) {
    ZoneScopedN(TracyFunction);

    MelonDsDs::Core.WriteNdsSave(span((const std::byte*)savedata, savelen), writeoffset, writelen);
}

void Platform::WriteGBASave(const u8 *savedata, u32 savelen, u32 writeoffset, u32 writelen, void*) {
    ZoneScopedN(TracyFunction);

    MelonDsDs::Core.WriteGbaSave(span((const std::byte*)savedata, savelen), writeoffset, writelen);
}

void Platform::WriteFirmware(const Firmware& firmware, u32 writeoffset, u32 writelen, void*) {
    ZoneScopedN(TracyFunction);

    MelonDsDs::Core.WriteFirmware(firmware, writeoffset, writelen);
}

extern "C" void MelonDsDs::MpStarted(uint16_t client_id, retro_netpacket_send_t send_fn, retro_netpacket_poll_receive_t poll_receive_fn) noexcept {
    MelonDsDs::Core.MpStarted(send_fn, poll_receive_fn);
}

extern "C" void MelonDsDs::MpReceived(const void* buf, size_t len, uint16_t client_id) noexcept {
    MelonDsDs::Core.MpPacketReceived(buf, len, client_id);
}

extern "C" void MelonDsDs::MpStopped() noexcept {
    MelonDsDs::Core.MpStopped();
}

int DeconstructPacket(u8 *data, u64 *timestamp, const std::optional<MelonDsDs::Packet> &o_p) {
    if (!o_p.has_value()) {
        return 0;
    }
    memcpy(data, o_p->Data(), o_p->Length());
    *timestamp = o_p->Timestamp();
    return o_p->Length();
}

int Platform::MP_SendPacket(u8* data, int len, u64 timestamp, void*) {
    return MelonDsDs::Core.MpSendPacket(MelonDsDs::Packet(data, len, timestamp, 0, MelonDsDs::Packet::Type::Other)) ? len : 0;
}

int Platform::MP_RecvPacket(u8* data, u64* timestamp, void*) {
    std::optional<MelonDsDs::Packet> o_p = MelonDsDs::Core.MpNextPacket();
    return DeconstructPacket(data, timestamp, o_p);
}

int Platform::MP_SendCmd(u8* data, int len, u64 timestamp, void*) {
    return MelonDsDs::Core.MpSendPacket(MelonDsDs::Packet(data, len, timestamp, 0, MelonDsDs::Packet::Type::Cmd)) ? len : 0;
}

int Platform::MP_SendAck(u8* data, int len, u64 timestamp, void*) {
    return MelonDsDs::Core.MpSendPacket(MelonDsDs::Packet(data, len, timestamp, 0, MelonDsDs::Packet::Type::Cmd)) ? len : 0;
}

static bool TtVtReplyEnabled();

int Platform::MP_RecvHostPacketEx(u8* data, u64* timestamp, u32* exchange, void* userdata) {
    if (exchange) *exchange = 0;
    return MP_RecvHostPacket(data, timestamp, userdata);
}

int Platform::MP_RecvHostPacket(u8* data, u64 * timestamp, void*) {
    if (TtVtReplyEnabled()) {
        // RetroTool (TT, ttver10): the client must not block in wall-clock
        // NextPacketBlock either. In virtual-time mode WAITHOST is driven by
        // USTimer's NextSync deadline; checking the transport here only drains
        // what has already arrived (same non-blocking path as the host reply).
        // All in-range host frames matter (small Type::Other frames such as
        // 120-byte host packets were required during the lobby handshake; an
        // earlier type-only filter regressed join). Only guard the real bug:
        // DeconstructPacket copies into RXBuffer[2048], and a 3531-byte Other
        // packet overflowed it by 1483 bytes in 3.62 §7 (the client then went
        // silent). Drop only oversized packets here.
        static int droppedLogs = 0;
        for (;;) {
            std::optional<MelonDsDs::Packet> o_p = MelonDsDs::Core.MpNextPacket();
            if (!o_p.has_value()) return 0;
            if (o_p->Length() > 2048) {
                if (droppedLogs < 8) {
                    std::fprintf(stderr, "[rtws] VT_DROP_HOST_OVERSIZE len=%llu aid=%u type=%u\n",
                                 (unsigned long long)o_p->Length(), (unsigned)o_p->Aid(),
                                 (unsigned)o_p->PacketType());
                    ++droppedLogs;
                }
                continue;
            }
            return DeconstructPacket(data, timestamp, o_p);
        }
    }
    std::optional<MelonDsDs::Packet> o_p = MelonDsDs::Core.MpNextPacketBlock();
    return DeconstructPacket(data, timestamp, o_p);
}

// RetroTool (TT, ttver4 experiment): how old a Reply may be (in the same units as
// USTimestamp; ~1 unit = 1µs) and still be accepted by the host. Upstream hardcodes 32.
// Read once from the environment so we can A/B without rebuilding.
static u64 TtReplyMaxAge() {
    static const u64 value = []() -> u64 {
        const char* env = std::getenv("RETROTOOL_MP_REPLY_MAX_AGE");
        if (env != nullptr && *env != '\0') {
            char* end = nullptr;
            const unsigned long long parsed = std::strtoull(env, &end, 10);
            if (end != env) return (u64)parsed;
        }
        return 32;
    }();
    return value;
}

// RetroTool (TT, ttver4 experiment): a blank Reply has Aid 0 and no payload.
// With a single client in aidmask it can only be that client saying "not ready".
// Returning at once lets the host finish the retry (send ACK / next CMD) without
// idling for the rest of NextPacketBlock's timeout. Multi-client masks keep the
// upstream behavior because a blank Reply does not identify its sender.
static bool TtBlankReturnEnabled() {
    static const bool value = []() -> bool {
        const char* env = std::getenv("RETROTOOL_MP_BLANK_RETURN");
        return env != nullptr && std::strcmp(env, "1") == 0;
    }();
    return value;
}

// RetroTool (TT, ttver4 reply trace): read-only instrumentation for the host's
// Reply queue. It records what MP_RecvReplies accepted, which packets it dropped
// (old timestamp / wrong type), and what the blank AID 0 replies actually contain.
// Enabled only when RETROTOOL_MP_REPLY_LOG names an output file.
namespace {
FILE* g_ttReplyFile = nullptr;
bool g_ttReplyTried = false;
int g_ttReplyPending = 0;
unsigned long long g_ttReplySeq = 0;

double TtReplyNowMs() {
    return std::chrono::duration<double, std::milli>(
        std::chrono::steady_clock::now().time_since_epoch()).count();
}

void TtReplyLog(const char* fmt, ...) {
    if (!g_ttReplyTried) {
        g_ttReplyTried = true;
        const char* path = std::getenv("RETROTOOL_MP_REPLY_LOG");
        if (path != nullptr && *path != '\0') {
            g_ttReplyFile = std::fopen(path, "wb");
            if (g_ttReplyFile != nullptr)
                std::setvbuf(g_ttReplyFile, nullptr, _IOFBF, 1 << 18);
        }
    }
    if (g_ttReplyFile == nullptr) return;
    va_list ap;
    va_start(ap, fmt);
    std::vfprintf(g_ttReplyFile, fmt, ap);
    va_end(ap);
    std::fputc('\n', g_ttReplyFile);
    if (++g_ttReplyPending >= 32) {
        std::fflush(g_ttReplyFile);
        g_ttReplyPending = 0;
    }
}
}

// RetroTool (TT, ttver5 experiment): the hardware reply window for the host's
// in-flight CMD exchange, published by Wifi.cpp just before calling
// MP_RecvReplies. 0 = no exchange in flight.
namespace melonDS { extern unsigned int TtMpReplyWaitUs; }

// RetroTool (TT, ttver6): virtual-time reply wait (handover 3.56 §4.2).
// ON by default in ttver6. RETROTOOL_MP_VT_REPLY=0 restores ttver5d: host
// MP_RecvReplies() blocks the emulation thread with a wall-clock cap and the
// Wi-Fi hardware auto-retry stays disabled.
static bool TtVtReplyEnabled() {
    static const bool value = []() -> bool {
        const char* env = std::getenv("RETROTOOL_MP_VT_REPLY");
        if (env != nullptr && *env != '\0') return env[0] != '0';
        return true;
    }();
    return value;
}

// ttver6: context of the CMD exchange that is currently open (set by
// MP_RecvReplies, used by MP_TryClaimReply for the reply age check).
static u64 g_ttExchTs = 0;
static u16 g_ttExchMask = 0;
// RetroTool (TT, ttver10): a blank AID0 Reply means the client is alive but not
// ready. ttver6 discarded it and immediately retried; expose it so Wifi.cpp can
// end the exchange as a failure and let the game pace its next CMD instead of
// retrying the same exchange hundreds of times per second.
static bool g_ttVtBlankSeen = false;

//  unset (default, ttver5) -> adaptive wall-clock cap, starts at 2000 us and
//                grows +1000 us per "no packet at all" timeout, up to 8000 us;
//                back to 2000 us after a successful fast reply. A received-but-
//                blank reply (AID0) does not grow it. See 3.57.
// -1          -> use the hardware window from Wifi.cpp (10+W_CMD_REPLYTIME per
//                client + 112 us; MKDS 1 client = 568 us) - too tight for the
//                emulator's wall-clock scheduling (see 3.57)
//  0          -> legacy behaviour (tuned 6-8 ms adaptive wall-clock timeout)
// >0          -> explicit cap in microseconds
static long s_ttAdaptiveCapUs = 2000;

static long TtReplyWaitBudgetUs() {
    static const long value = []() -> long {
        const char* env = std::getenv("RETROTOOL_MP_REPLY_WAIT_US");
        if (env != nullptr && *env != '\0') {
            char* end = nullptr;
            const long parsed = std::strtol(env, &end, 10);
            if (end != env && parsed >= -2 && parsed <= 200000) return parsed;
        }
        return -2;
    }();
    return value;
}

// RetroTool (TT, ttver6): drain the netpacket transport into the reply queue
// without blocking. Called from Wifi.cpp's virtual-time reply window (phase 2).
void Platform::MP_PollNetpacket(void*) {
    if (!MelonDsDs::Core.MpActive()) return;
    MelonDsDs::Core.MpPollNetpacket();
}

// RetroTool (TT, ttver6): take the queued Reply for one client bit (1<<aid).
// Returns true when a Reply was available and copies its payload into the slot
// the Wi-Fi state machine expects: packets[(aid-1)*1024]. Never waits.
// Same age rule as ttver5d's MP_RecvReplies: a reply older than
// RETROTOOL_MP_REPLY_MAX_AGE (default 32) microseconds before the CMD's
// timestamp is dropped.
bool Platform::MP_TryClaimReply(u8* packets, u16 clientbit, void*) {
    if (!MelonDsDs::Core.MpActive()) return false;
    int nclient = 0;
    for (int i = 1; i < 16; i++) {
        if (clientbit & (1u << i)) { nclient = i; break; }
    }
    if (nclient == 0) return false;
    const u64 ageMax = TtReplyMaxAge();
    const u64 minTs = (g_ttExchTs >= ageMax) ? (g_ttExchTs - ageMax) : 0;
    int nBlank = 0;
    for (;;) {
        std::optional<MelonDsDs::Packet> o_p =
            MelonDsDs::Core.MpTakeReplyFor((uint8_t)nclient, &nBlank);
        if (!o_p.has_value()) break;
        MelonDsDs::Packet p = std::move(o_p).value();
        const u64 pts = p.Timestamp();
        if (pts < minTs) {
            TtReplyLog("VT_OLD ms=%.3f ts=%llu p_ts=%llu min_ts=%llu aid=%u len=%llu",
                       TtReplyNowMs(), (unsigned long long)g_ttExchTs, (unsigned long long)pts,
                       (unsigned long long)minTs, (unsigned)p.Aid(),
                       (unsigned long long)p.Length());
            continue;
        }
        memcpy(&packets[(nclient - 1) * 1024], p.Data(), std::min(p.Length(), (uint64_t)1024));
        TtReplyLog("VT_CLAIM ms=%.3f ts=%llu p_ts=%llu aid=%u len=%llu blanks=%d",
                   TtReplyNowMs(), (unsigned long long)g_ttExchTs, (unsigned long long)pts,
                   (unsigned)p.Aid(), (unsigned long long)p.Length(), nBlank);
        return true;
    }
    if (nBlank > 0)
    {
        g_ttVtBlankSeen = true;
        TtReplyLog("VT_BLANK ms=%.3f ts=%llu blanks=%d", TtReplyNowMs(),
                   (unsigned long long)g_ttExchTs, nBlank);
    }
    return false;
}

bool Platform::MP_TakeBlankSignal(void*) {
    bool seen = g_ttVtBlankSeen;
    g_ttVtBlankSeen = false;
    return seen;
}

int Platform::MP_SendReplyEx(u8* data, int len, u64 timestamp, u16 aid, u32, void* userdata) {
    return MP_SendReply(data, len, timestamp, aid, userdata);
}
u32 Platform::MP_GetLastSentExchange(void*) { return 0; }
void Platform::MP_SetExpectedExchange(u32, void*) {}

int Platform::MP_SendReply(u8 *data, int len, u64 timestamp, u16 aid, void*) {
    // aid is always less than 16,
    // otherwise sending a 16-bit wide aidmask in RecvReplies wouldn't make sense,
    // and neither would this line[1] from melonDS itself.
    // A blog post from melonDS[2] from 2017 also confirms that
    // "each client is given an ID from 1 to 15"
    // [1] https://github.com/melonDS-emu/melonDS/blob/817b409ec893fb0b2b745ee18feced08706419de/src/net/LAN.cpp#L1074
    // [2] https://melonds.kuribo64.net/comments.php?id=25
    retro_assert(aid < 16);
    TtReplyLog("SEND ms=%.3f aid=%u len=%d ts=%llu",
               TtReplyNowMs(), (unsigned)aid, len, (unsigned long long)timestamp);
    return MelonDsDs::Core.MpSendPacket(MelonDsDs::Packet(data, len, timestamp, aid, MelonDsDs::Packet::Type::Reply)) ? len : 0;
}

u16 Platform::MP_RecvReplies(u8* packets, u64 timestamp, u16 aidmask, void*) {
    if(!MelonDsDs::Core.MpActive()) {
        return 0;
    }
    if (TtVtReplyEnabled()) {
        // RetroTool (TT, ttver6): virtual-time reply wait. Do NOT block here.
        // Remember the exchange, drain only what has ALREADY arrived, and let
        // Wifi.cpp's phase 2 (virtual time) claim the rest via MP_TryClaimReply.
        const double ttVtStart = TtReplyNowMs();
        g_ttExchTs = timestamp;
        g_ttExchMask = aidmask;
        g_ttVtBlankSeen = false;
        const unsigned long long seq = ++g_ttReplySeq;
        MelonDsDs::Core.MpPollNetpacket();
        u16 ret = 0;
        int nClaimed = 0;
        for (int nc = 1; nc < 16; nc++) {
            const u16 bit = (u16)(1u << nc);
            if (!(aidmask & bit)) continue;
            if (MP_TryClaimReply(packets, bit, nullptr)) { ret |= bit; nClaimed++; }
        }
        TtReplyLog("VT_BEGIN ms=%.3f seq=%llu dur=%.3f call_ts=%llu mask=%u ret=%u claimed=%d",
                   TtReplyNowMs(), seq, TtReplyNowMs() - ttVtStart,
                   (unsigned long long)timestamp, (unsigned)aidmask,
                   (unsigned)ret, nClaimed);
        return ret;
    }
    const unsigned long long seq = ++g_ttReplySeq;
    const double ttStart = TtReplyNowMs();
    const u64 ageMax = TtReplyMaxAge();
    u16 ret = 0;
    int loops = 0;
    int nPackets = 0, nAccepted = 0, nOld = 0, nNonReply = 0, nDuplicate = 0;
    int nAid0 = 0, nAid0Data = 0, maxAid0Len = 0, nNull = 0, nEarly = 0;
    // Age of replies rejected by the timestamp check, in microseconds (same
    // nominal scale as USTimestamp): [0,64) [64,128) [128,256) [256,1024) >=1024.
    int oldBins[5] = {0, 0, 0, 0, 0};
    const long ttBudget = TtReplyWaitBudgetUs();
    long ttWaitUs;
    if (ttBudget == -2) ttWaitUs = s_ttAdaptiveCapUs;
    else if (ttBudget < 0) ttWaitUs = (long)melonDS::TtMpReplyWaitUs;
    else ttWaitUs = ttBudget;
    const auto ttRecvStart = std::chrono::steady_clock::now();
    while((ret & aidmask) != aidmask) {
        long ttRemainUs = -1;
        if (ttWaitUs > 0) {
            const long long elapsedUs = std::chrono::duration_cast<std::chrono::microseconds>(
                std::chrono::steady_clock::now() - ttRecvStart).count();
            const long long remainUs = (long long)ttWaitUs - elapsedUs;
            if (remainUs <= 0) {
                nNull++;
                break;
            }
            ttRemainUs = (long)(remainUs > 200000 ? 200000 : remainUs);
        }
        std::optional<MelonDsDs::Packet> o_p = MelonDsDs::Core.MpNextPacketBlock(ttRemainUs);
        if(!o_p.has_value()) {
            nNull++;
            break;
        }
        MelonDsDs::Packet p = std::move(o_p).value();
        nPackets++;
        const u64 pts = p.Timestamp();
        const u64 age = (pts <= timestamp) ? (timestamp - pts) : 0;
        if(p.Timestamp() < (timestamp - ageMax)) {
            nOld++;
            if(age < 64) oldBins[0]++;
            else if(age < 128) oldBins[1]++;
            else if(age < 256) oldBins[2]++;
            else if(age < 1024) oldBins[3]++;
            else oldBins[4]++;
            TtReplyLog("OLD ms=%.3f seq=%llu call_ts=%llu p_ts=%llu age=%llu age_max=%llu aid=%u type=%u len=%llu",
                       TtReplyNowMs(), seq, (unsigned long long)timestamp,
                       (unsigned long long)pts, (unsigned long long)age,
                       (unsigned long long)ageMax, (unsigned)p.Aid(),
                       (unsigned)p.PacketType(), (unsigned long long)p.Length());
            continue;
        }
        if(p.PacketType() != MelonDsDs::Packet::Type::Reply) {
            nNonReply++;
            TtReplyLog("DROP_TYPE ms=%.3f seq=%llu call_ts=%llu p_ts=%llu age=%llu aid=%u type=%u len=%llu",
                       TtReplyNowMs(), seq, (unsigned long long)timestamp,
                       (unsigned long long)pts, (unsigned long long)age,
                       (unsigned)p.Aid(), (unsigned)p.PacketType(),
                       (unsigned long long)p.Length());
            continue;
        }
        nAccepted++;
        if(ret & (1u << p.Aid())) nDuplicate++;
        if(p.Aid() == 0) {
            nAid0++;
            if(p.Length() > 0) nAid0Data++;
            if((int)p.Length() > maxAid0Len) maxAid0Len = (int)p.Length();
            TtReplyLog("AID0 ms=%.3f seq=%llu call_ts=%llu p_ts=%llu age=%llu len=%llu",
                       TtReplyNowMs(), seq, (unsigned long long)timestamp,
                       (unsigned long long)pts, (unsigned long long)age,
                       (unsigned long long)p.Length());
        }
        ret |= 1<<p.Aid();
        // Aid 0 is the blank Reply; it has no slot in packets[(aid-1)*1024].
        // Upstream calls memcpy with size 0 and a before-buffer pointer here.
        if(p.Aid() != 0)
            memcpy(&packets[(p.Aid()-1)*1024], p.Data(), std::min(p.Length(), (uint64_t)1024));
        loops++;
        if(p.Aid() == 0 && TtBlankReturnEnabled() && aidmask != 0 && (aidmask & (aidmask - 1)) == 0) {
            nEarly = 1;
            break;
        }
    }
    const double ttElapsedMs = TtReplyNowMs() - ttStart;
    if (ttBudget == -2) {
        if (nPackets == 0) {
            if (s_ttAdaptiveCapUs < 8000) s_ttAdaptiveCapUs += 1000;
        } else if ((ret & aidmask) == aidmask && ttElapsedMs < 1.0) {
            s_ttAdaptiveCapUs = 2000;
        }
    }
    TtReplyLog("REPLY ms=%.3f seq=%llu start_ms=%.3f dur=%.3f call_ts=%llu mask=%u age_max=%llu ret=%u packets=%d accepted=%d old=%d nonreply=%d duplicate=%d aid0=%d aid0_data=%d aid0_maxlen=%d nextnull=%d early=%d old_bins=%d,%d,%d,%d,%d loops=%d cap_us=%ld",
               TtReplyNowMs(), seq, ttStart, TtReplyNowMs() - ttStart,
               (unsigned long long)timestamp, (unsigned)aidmask,
               (unsigned long long)ageMax, (unsigned)ret, nPackets, nAccepted,
               nOld, nNonReply, nDuplicate, nAid0, nAid0Data, maxAid0Len,
               nNull, nEarly, oldBins[0], oldBins[1], oldBins[2], oldBins[3], oldBins[4], loops,
               ttWaitUs);
    return ret;
}
