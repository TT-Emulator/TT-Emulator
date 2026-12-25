// L2 transport-level differential test (no game / no Wifi register setup).
// Exercises the service's real MpState + RTNL send/poll/delay path directly.
#include <winsock2.h>
#include <ws2tcpip.h>
#include <windows.h>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <vector>
#include "net/mp.hpp"

using namespace MelonDsDs;
extern "C" int RetroWifiNetTestReady(void);
extern "C" void RetroWifiNetTestFlush(void);
extern "C" int RetroWifiNetTestSendRaw(unsigned type, unsigned aid, const unsigned char* data,
                                        int len, unsigned long long ts, unsigned exchange);
extern "C" int RetroWifiNetTestPollAndTake(unsigned char* outData, int cap, unsigned long long* outTs,
                                           unsigned* outAid, unsigned* outType, unsigned* outExchange);
extern "C" int RetroWifiNetTestHasPendingRealReply(void);
extern "C" void RetroWifiNetTestInjectRaw(const unsigned char* buf, int len, unsigned sender);
extern "C" int RetroWifiNetTestTakeReplyFor(unsigned aid, unsigned char* outData, int cap, unsigned long long* outTs,
                                            unsigned* outAid, unsigned* outExchange, int* blankCount);
extern "C" bool RetroWifiNetInit(int role, int portBase);
extern "C" void RetroToolWifiSetReadyObserver(void (*)(int, unsigned, unsigned)) {}

static int fails = 0, checks = 0;
static void check(const char* name, bool ok) {
    ++checks;
    if (!ok) { ++fails; std::printf("[mp-transport] FAIL %s\n", name); }
}
static uint16_t rd16(const uint8_t* p) { return (uint16_t)(p[0] | (p[1] << 8)); }
static void wr16(uint8_t* p, uint16_t v) { p[0] = (uint8_t)v; p[1] = (uint8_t)(v >> 8); }

int main(int argc, char** argv) {
    const bool delayMode = (argc > 1 && std::strcmp(argv[1], "delay") == 0);
    if (delayMode) _putenv_s("RETROTOOL_NDSLINK_DELAY_MS", "5");
    _putenv_s("RETROTOOL_WIFI_SERVICE_HW", "0");
    WSADATA wsa;
    if (WSAStartup(MAKEWORD(2, 2), &wsa) != 0) return 2;
    const int portBase = delayMode ? 58100 : 58000;
    SOCKET mock = socket(AF_INET, SOCK_DGRAM, IPPROTO_UDP);
    sockaddr_in me = {};
    me.sin_family = AF_INET;
    me.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
    me.sin_port = htons((u_short)(portBase + 1));
    if (bind(mock, (sockaddr*)&me, sizeof(me)) != 0) { std::printf("mock bind failed %d\n", WSAGetLastError()); return 3; }
    u_long nb = 1;
    ioctlsocket(mock, FIONBIO, &nb);
    sockaddr_in toSvc = me;
    toSvc.sin_port = htons((u_short)portBase);

    if (!RetroWifiNetInit(1, portBase) || !RetroWifiNetTestReady()) {
        std::printf("[mp-transport] init failed\n"); return 4;
    }

    unsigned char data[64];
    for (int i = 0; i < 64; ++i) data[i] = (unsigned char)(0xA0 + i);
    const uint64_t ts = 123456789ull;
    const uint8_t aid = 3;
    const uint32_t ex = 77;
    Packet expected(data, 32, ts, aid, Packet::Type::Cmd);
    expected.SetExchange(ex);
    std::vector<uint8_t> ebuf = expected.ToBuf();

    check("send_cmd", RetroWifiNetTestSendRaw((unsigned)Packet::Type::Cmd, aid, data, 32, ts, ex) == 1);
    if (!delayMode) {
        uint8_t frame[1024];
        sockaddr_in from; int fl = sizeof(from);
        int n = recvfrom(mock, (char*)frame, sizeof(frame), 0, (sockaddr*)&from, &fl);
        check("udp_frame_received", n > 16);
        if (n > 16) {
            check("magic_rtnl", frame[0] == 'R' && frame[1] == 'T' && frame[2] == 'N' && frame[3] == 'L');
            check("version_1", rd16(frame + 14) == 1);
            check("sender_0", rd16(frame + 8) == 0);
            check("dest_broadcast", rd16(frame + 10) == 0xFFFF);
            int len = rd16(frame + 12);
            check("rtnl_len_matches_packet", len == (int)ebuf.size() && n == 16 + len);
            check("payload_exact_match", n >= 16 + (int)ebuf.size() &&
                  std::memcmp(frame + 16, ebuf.data(), ebuf.size()) == 0);
            // Feed the same wire frame back to the service poll path.
            sendto(mock, (const char*)frame, n, 0, (sockaddr*)&toSvc, sizeof(toSvc));
            Sleep(5);
            uint8_t out[128]; unsigned long long ots = 0; unsigned oaid = 0, otype = 99, oex = 0;
            int rn = RetroWifiNetTestPollAndTake(out, sizeof(out), &ots, &oaid, &otype, &oex);
            check("poll_take_len", rn == 32);
            check("poll_take_bytes", rn == 32 && std::memcmp(out, data, 32) == 0);
            check("poll_take_meta_ts_aid_type", ots == ts && oaid == aid && otype == (unsigned)Packet::Type::Cmd);
            check("poll_take_exchange_v1_zero", oex == 0);

            // Bad token must be ignored.
            std::vector<uint8_t> bad(frame, frame + n);
            bad[4] ^= 0x5A;
            sendto(mock, (const char*)bad.data(), n, 0, (sockaddr*)&toSvc, sizeof(toSvc));
            Sleep(5);
            check("bad_token_ignored", RetroWifiNetTestPollAndTake(out, sizeof(out), &ots, &oaid, &otype, &oex) == 0);
            // Wrong destination must be ignored.
            bad.assign(frame, frame + n);
            wr16(bad.data() + 10, 5);
            sendto(mock, (const char*)bad.data(), n, 0, (sockaddr*)&toSvc, sizeof(toSvc));
            Sleep(5);
            check("bad_dest_ignored", RetroWifiNetTestPollAndTake(out, sizeof(out), &ots, &oaid, &otype, &oex) == 0);
            // Two valid frames must come out in FIFO order.
            sendto(mock, (const char*)frame, n, 0, (sockaddr*)&toSvc, sizeof(toSvc));
            sendto(mock, (const char*)frame, n, 0, (sockaddr*)&toSvc, sizeof(toSvc));
            Sleep(5);
            uint8_t a[64], b[64];
            int r1 = RetroWifiNetTestPollAndTake(a, sizeof(a), &ots, &oaid, &otype, &oex);
            int r2 = RetroWifiNetTestPollAndTake(b, sizeof(b), &ots, &oaid, &otype, &oex);
            check("fifo_two_packets", r1 == 32 && r2 == 32 && std::memcmp(a, b, 32) == 0);

            // Reply FIFO is separate from generic Cmd queue.
            uint8_t rdata[16];
            for (int i = 0; i < 16; ++i) rdata[i] = (uint8_t)(0x50 + i);
            check("send_reply_aid1", RetroWifiNetTestSendRaw((unsigned)Packet::Type::Reply, 1, rdata, 16, ts + 1, 0) == 1);
            int fn = recvfrom(mock, (char*)frame, sizeof(frame), 0, nullptr, nullptr);
            check("reply_udp_frame", fn > 16 && rd16(frame + 12) > 16);
            Packet rpkt(rdata, 16, ts + 1, 1, Packet::Type::Reply);
            std::vector<uint8_t> rbuf = rpkt.ToBuf();
            RetroWifiNetTestInjectRaw(rbuf.data(), (int)rbuf.size(), 1);
            check("pending_real_reply_true", RetroWifiNetTestHasPendingRealReply() == 1);
            check("next_packet_skips_reply", RetroWifiNetTestPollAndTake(a, sizeof(a), &ots, &oaid, &otype, &oex) == 0);
            int blank = 99;
            int rr = RetroWifiNetTestTakeReplyFor(1, b, sizeof(b), &ots, &oaid, &oex, &blank);
            check("take_reply_aid1_len_bytes", rr == 16 && std::memcmp(b, rdata, 16) == 0);
            check("take_reply_aid1_meta", ots == ts + 1 && oaid == 1);
            check("pending_real_reply_cleared", RetroWifiNetTestHasPendingRealReply() == 0);
            // Aid 0 blank replies are discarded and counted, never return as real.
            check("send_blank_reply", RetroWifiNetTestSendRaw((unsigned)Packet::Type::Reply, 0, rdata, 16, ts + 2, 0) == 1);
            fn = recvfrom(mock, (char*)frame, sizeof(frame), 0, nullptr, nullptr);
            Packet bpkt(rdata, 16, ts + 2, 0, Packet::Type::Reply);
            std::vector<uint8_t> bbuf = bpkt.ToBuf();
            RetroWifiNetTestInjectRaw(bbuf.data(), (int)bbuf.size(), 1);
            check("blank_reply_not_real", RetroWifiNetTestHasPendingRealReply() == 0);
            blank = 0;
            rr = RetroWifiNetTestTakeReplyFor(1, b, sizeof(b), &ots, &oaid, &oex, &blank);
            check("blank_reply_discarded_counted", rr == 0 && blank == 1);
        }
    } else {
        // Delay injection: nothing must arrive before the 5ms due time; a poll
        // flush after sleeping past it must release the queued datagram.
        RetroWifiNetTestFlush();
        uint8_t frame[1024];
        int n0 = recvfrom(mock, (char*)frame, sizeof(frame), 0, nullptr, nullptr);
        check("delay_not_immediate", n0 == SOCKET_ERROR && WSAGetLastError() == WSAEWOULDBLOCK);
        Sleep(8);
        RetroWifiNetTestFlush();
        int n = recvfrom(mock, (char*)frame, sizeof(frame), 0, nullptr, nullptr);
        check("delay_released_after_due", n > 16);
        check("delay_payload_exact", n >= 16 + (int)ebuf.size() &&
              std::memcmp(frame + 16, ebuf.data(), ebuf.size()) == 0);
    }

    std::printf("[mp-transport] %s checks=%d fails=%d result=%s\n",
                delayMode ? "delay" : "normal", checks, fails, fails == 0 ? "PASS" : "FAIL");
    return fails == 0 ? 0 : 1;
}
