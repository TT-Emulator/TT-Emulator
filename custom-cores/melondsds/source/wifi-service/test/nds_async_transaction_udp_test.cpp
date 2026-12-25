// Real loopback-UDP integration test for the async transaction path.
// Both directions use 30 ms scheduled one-way delay and independent 5% loss.
#include "nds_async_transaction.h"

#include <winsock2.h>
#include <ws2tcpip.h>

#include <chrono>
#include <cstdint>
#include <cstdio>
#include <thread>
#include <vector>

using namespace retrotool::nds_async;

namespace {
int checks = 0;
int fails = 0;
void Check(const char* name, bool ok) {
    ++checks;
    if (!ok) { ++fails; std::printf("[asynctx-udp] FAIL %s\n", name); }
}

uint32_t g_rng = 0x2468ACE1u;
uint32_t Rand() { g_rng ^= g_rng << 13; g_rng ^= g_rng >> 17; g_rng ^= g_rng << 5; return g_rng; }

Payload MakeCmd(uint32_t id) {
    Payload p(40);
    for (size_t i = 0; i < p.size(); ++i) p[i] = (uint8_t)((id * 73u + i * 19u + 0x33u) & 0xFFu);
    return p;
}
Payload MakeReply(uint32_t id, const Payload& cmd) {
    Payload p(42);
    uint32_t h = id * 2246822519u;
    for (uint8_t b : cmd) h = (h ^ b) * 3266489917u;
    for (size_t i = 0; i < p.size(); ++i) p[i] = (uint8_t)((h >> ((i & 3u) * 8u)) + i * 7u);
    return p;
}

struct Flight {
    uint64_t due_ms;
    bool to_client;
    std::vector<uint8_t> data;
};

uint64_t NowMs() {
    return (uint64_t)std::chrono::duration_cast<std::chrono::milliseconds>(
        std::chrono::steady_clock::now().time_since_epoch()).count();
}
} // namespace

int main() {
    WSADATA wsa;
    if (WSAStartup(MAKEWORD(2, 2), &wsa) != 0) { std::printf("WSAStartup failed\n"); return 2; }
    SOCKET host = socket(AF_INET, SOCK_DGRAM, IPPROTO_UDP);
    SOCKET client = socket(AF_INET, SOCK_DGRAM, IPPROTO_UDP);
    if (host == INVALID_SOCKET || client == INVALID_SOCKET) { std::printf("socket failed\n"); return 3; }
    sockaddr_in ha = {}, ca = {};
    ha.sin_family = ca.sin_family = AF_INET;
    ha.sin_addr.s_addr = ca.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
    ha.sin_port = 0; ca.sin_port = 0;
    if (bind(host, (sockaddr*)&ha, sizeof(ha)) != 0 || bind(client, (sockaddr*)&ca, sizeof(ca)) != 0) {
        std::printf("bind failed %d\n", WSAGetLastError()); return 4;
    }
    int hlen = sizeof(ha), clen = sizeof(ca);
    getsockname(host, (sockaddr*)&ha, &hlen);
    getsockname(client, (sockaddr*)&ca, &clen);
    u_long nb = 1;
    ioctlsocket(host, FIONBIO, &nb); ioctlsocket(client, FIONBIO, &nb);

    // This test's clock is milliseconds, so an RTO of 70 units = 70 ms.
    HostConfig cfg{70, 0, 1};
    GuestAsyncMailbox mailbox(cfg);
    ClientReplyCache replies(MakeReply, 256);
    std::vector<Flight> flights;
    uint64_t lostCmd = 0, lostReply = 0, completed = 0;
    const int N = 200;
    const int lossPct = 5;
    const uint64_t oneWayMs = 30;
    const uint64_t t0 = NowMs();
    bool safe = true;

    auto queueDatagram = [&](bool toClient, const TransactionPacket& p) {
        if ((int)((Rand() >> 16) % 100u) < lossPct) {
            if (toClient) ++lostCmd; else ++lostReply;
            return;
        }
        flights.push_back(Flight{NowMs() + oneWayMs, toClient, EncodeTransactionPacket(p)});
    };
    auto sendDue = [&]() {
        const uint64_t now = NowMs();
        for (size_t i = 0; i < flights.size();) {
            if (flights[i].due_ms <= now) {
                Flight f = std::move(flights[i]);
                flights.erase(flights.begin() + (std::ptrdiff_t)i);
                const sockaddr_in& dst = f.to_client ? ca : ha;
                SOCKET s = f.to_client ? host : client;
                sendto(s, (const char*)f.data.data(), (int)f.data.size(), 0, (const sockaddr*)&dst, sizeof(dst));
            } else ++i;
        }
    };
    auto drainSocket = [&](bool fromClient, std::vector<TransactionPacket>& out) {
        SOCKET s = fromClient ? client : host;
        uint8_t buf[4096];
        for (;;) {
            sockaddr_in from; int fl = sizeof(from);
            int n = recvfrom(s, (char*)buf, sizeof(buf), 0, (sockaddr*)&from, &fl);
            if (n == SOCKET_ERROR) break;
            TransactionPacket p;
            if (DecodeTransactionPacket(buf, (size_t)n, p)) out.push_back(std::move(p));
        }
    };

    for (int i = 0; i < N; ++i) {
        const uint32_t wantId = (uint32_t)i + 1;
        Check("submit_cmd", mailbox.SubmitGuestCommand(MakeCmd(wantId)));
        bool done = false;
        const uint64_t guardStart = NowMs();
        while (!done) {
            if (NowMs() - guardStart > 15000) { safe = false; break; }
            std::vector<TransactionPacket> out;
            mailbox.TickDevice(NowMs(), out);
            for (auto& p : out) queueDatagram(true, p);
            sendDue();

            std::vector<TransactionPacket> clientIn, hostIn;
            drainSocket(true, clientIn);
            for (auto& p : clientIn) {
                Check("udp_client_gets_command", p.kind == PacketKind::Command);
                std::vector<TransactionPacket> ro;
                auto d = replies.OnCommand(p, ro);
                Check("udp_client_result_new_or_dup",
                      d == ClientReplyCache::Disposition::NewCommand ||
                      d == ClientReplyCache::Disposition::DuplicateCommand);
                for (auto& r : ro) queueDatagram(false, r);
            }
            drainSocket(false, hostIn);
            for (auto& p : hostIn) {
                Check("udp_host_gets_reply", p.kind == PacketKind::Reply);
                mailbox.DeliverReply(p, NowMs());
            }
            sendDue();

            TransactionId gotId = 0;
            Payload got;
            if (mailbox.PollGuest(gotId, got)) {
                Check("udp_completion_id", gotId == wantId);
                Check("udp_completion_real_bytes", got == MakeReply(wantId, MakeCmd(wantId)));
                ++completed;
                done = true;
            } else {
                std::this_thread::sleep_for(std::chrono::milliseconds(1));
            }
        }
        if (!safe) break;
    }
    const uint64_t elapsed = NowMs() - t0;
    Check("udp_completed_all", completed == (uint64_t)N);
    Check("udp_client_new_commands_all_once", replies.new_commands() == (uint64_t)N);
    Check("udp_some_loss_injected", lostCmd + lostReply > 0);
    std::printf("[asynctx-udp] completed=%llu new_cmds=%llu dup_cmds=%llu lost_cmd=%llu lost_reply=%llu elapsed_ms=%llu\n",
                (unsigned long long)completed, (unsigned long long)replies.new_commands(),
                (unsigned long long)replies.duplicate_commands(), (unsigned long long)lostCmd,
                (unsigned long long)lostReply, (unsigned long long)elapsed);
    std::printf("[asynctx-udp] checks=%d fails=%d %s\n", checks, fails, fails ? "FAIL" : "PASS");
    closesocket(host); closesocket(client);
    WSACleanup();
    return fails ? 1 : 0;
}
