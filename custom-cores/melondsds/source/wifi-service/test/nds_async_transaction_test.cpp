// Unit test for the latency-tolerant NDS MP transaction primitives.
// Deterministic virtual time, no game/core/socket dependency.
#include "nds_async_transaction.h"

#include <algorithm>
#include <cstdint>
#include <cstdio>
#include <deque>
#include <string>
#include <vector>

using namespace retrotool::nds_async;

namespace {
int checks = 0;
int fails = 0;
void Check(const std::string& name, bool ok) {
    ++checks;
    if (!ok) {
        ++fails;
        std::printf("[asynctx] FAIL %s\n", name.c_str());
    }
}

struct Rng {
    uint32_t s = 0x13579BDFu;
    uint32_t Next() {
        s ^= s << 13;
        s ^= s >> 17;
        s ^= s << 5;
        return s;
    }
};

Payload MakePayload(uint32_t id, size_t n = 42) {
    Payload p(n);
    for (size_t i = 0; i < n; ++i) p[i] = (uint8_t)((id * 131u + i * 17u + 0x5Au) & 0xFFu);
    return p;
}

Payload MakeReply(uint32_t id, const Payload& cmd) {
    Payload p(42);
    uint32_t h = id * 2654435761u;
    for (uint8_t b : cmd) h = (h ^ b) * 16777619u;
    for (size_t i = 0; i < p.size(); ++i) p[i] = (uint8_t)((h >> ((i & 3u) * 8u)) + i);
    return p;
}

struct Flight {
    uint64_t due_us = 0;
    bool to_client = true;
    TransactionPacket p;
};

struct SimResult {
    uint64_t completed = 0;
    uint64_t max_latency_us = 0;
    uint64_t min_latency_us = UINT64_MAX;
    uint64_t retries = 0;
    uint64_t duplicate_commands = 0;
    uint64_t new_commands = 0;
    uint64_t lost_cmds = 0;
    uint64_t lost_replies = 0;
};

SimResult RunSimulation(uint64_t one_way_us, int loss_pct, uint64_t rto_us, uint32_t count) {
    HostAsyncTransactions host(HostConfig{rto_us, 0, 1});
    ClientReplyCache client(MakeReply, 256);
    std::deque<Flight> flights;
    Rng rng;
    SimResult r{};
    uint64_t now = 0;

    auto transmit = [&](const TransactionPacket& p, bool to_client) {
        if ((int)((rng.Next() >> 16) % 100u) < loss_pct) {
            if (to_client) ++r.lost_cmds; else ++r.lost_replies;
            return;
        }
        flights.push_back(Flight{now + one_way_us, to_client, p});
    };

    Check("initial_idle", host.state() == HostAsyncTransactions::State::Idle);
    for (uint32_t i = 0; i < count; ++i) {
        Check("enqueue_next", host.EnqueueCommand(MakePayload(i + 1)));
        uint64_t steps = 0;
        while (host.state() != HostAsyncTransactions::State::Completed) {
            Check("step_budget", ++steps < 2000000);
            if (steps >= 2000000) return r;
            // Host-side retry clock. Retries never change state to failure.
            std::vector<TransactionPacket> out;
            host.Tick(now, out);
            for (auto& p : out) transmit(p, true);
            // Deliver every packet whose arrival time is now due, including
            // late duplicate replies from an earlier transaction.
            bool any = true;
            while (any) {
                any = false;
                for (size_t j = 0; j < flights.size();) {
                    if (flights[j].due_us <= now) {
                        Flight f = flights[j];
                        flights.erase(flights.begin() + (std::ptrdiff_t)j);
                        if (f.to_client) {
                            std::vector<TransactionPacket> rout;
                            auto disp = client.OnCommand(f.p, rout);
                            Check("client_result_new_or_dup",
                                  disp == ClientReplyCache::Disposition::NewCommand ||
                                  disp == ClientReplyCache::Disposition::DuplicateCommand ||
                                  disp == ClientReplyCache::Disposition::StaleCommand);
                            for (auto& p : rout) transmit(p, false);
                        } else {
                            const bool match = host.state() == HostAsyncTransactions::State::WaitingReply &&
                                               f.p.id == host.active_id();
                            const bool accepted = host.AcceptReply(f.p, now);
                            Check("reply_accept_only_if_matching", accepted == match);
                        }
                        any = true;
                    } else {
                        ++j;
                    }
                }
            }
            if (host.state() == HostAsyncTransactions::State::Completed) break;
            // Advance virtual time to the next transport due time, or by 1 ms
            // so host retransmission timers are evaluated.
            uint64_t nxt = now + 1000;
            for (const auto& f : flights) nxt = std::min(nxt, f.due_us);
            now = std::max(now + 1, nxt);
        }
        const uint32_t want_id = i + 1;
        TransactionId rid = 0;
        Payload rp;
        const uint64_t lat = host.completed_at_us() - host.started_us();
        r.min_latency_us = std::min(r.min_latency_us, lat);
        r.max_latency_us = std::max(r.max_latency_us, lat);
        Check("take_completed_result", host.TakeResult(rid, rp));
        Check("result_id_matches", rid == want_id);
        Check("result_payload_is_real_reply", rp == MakeReply(want_id, MakePayload(want_id)));
    }
    r.completed = host.completed_total();
    r.duplicate_commands = client.duplicate_commands();
    r.new_commands = client.new_commands();
    return r;
}
} // namespace

int main() {
    // 1) 30 ms one-way, 5% independent loss on both directions, deterministic.
    //    Retry every 70 ms (larger than one RTT); no guest-visible failure.
    const auto sim = RunSimulation(30000, 5, 70000, 400);
    Check("lossy_completed_all_400", sim.completed == 400);
    Check("lossy_real_new_commands_all_400", sim.new_commands == 400);
    Check("lossy_some_retry_or_duplicates", sim.lost_cmds + sim.lost_replies > 0);
    std::printf("[asynctx] 30ms+5%%: completed=%llu new_cmds=%llu dup_cmds=%llu lost_cmd=%llu lost_reply=%llu max_latency_us=%llu\n",
                (unsigned long long)sim.completed, (unsigned long long)sim.new_commands,
                (unsigned long long)sim.duplicate_commands, (unsigned long long)sim.lost_cmds,
                (unsigned long long)sim.lost_replies, (unsigned long long)sim.max_latency_us);

    // 2) 0ms lossless must not retransmit or duplicate.
    HostAsyncTransactions h(HostConfig{70000, 0, 1});
    TransactionId rid = 0; Payload rp;
    Check("enqueue_one", h.EnqueueCommand(MakePayload(1)));
    std::vector<TransactionPacket> out;
    h.Tick(1000, out);
    Check("first_cmd_sent_once", out.size() == 1 && out[0].kind == PacketKind::Command && out[0].id == 1);
    out.clear();
    h.Tick(1001, out);
    Check("tick_before_rto_no_retry", out.empty());
    Check("wrong_id_reply_ignored", !h.AcceptReply(TransactionPacket{PacketKind::Reply, 2, MakePayload(2)}, 1010));
    Check("wrong_kind_cmd_ignored", !h.AcceptReply(TransactionPacket{PacketKind::Command, 1, MakeReply(1, MakePayload(1))}, 1010));
    Check("still_waiting_after_wrong_reply", h.state() == HostAsyncTransactions::State::WaitingReply);
    Check("matching_reply_completes", h.AcceptReply(TransactionPacket{PacketKind::Reply, 1, MakeReply(1, MakePayload(1))}, 1020));
    Check("state_completed", h.state() == HostAsyncTransactions::State::Completed);
    Check("take_result", h.TakeResult(rid, rp) && rid == 1 && rp == MakeReply(1, MakePayload(1)));
    Check("duplicate_after_complete_ignored", !h.AcceptReply(TransactionPacket{PacketKind::Reply, 1, rp}, 1030));

    // 3) Tick after RTO resends identical bytes/id and never fails.
    out.clear();
    Check("enqueue_two", h.EnqueueCommand(MakePayload(2)));
    h.Tick(2000, out);
    Check("send_first", out.size() == 1 && out[0].id == 2);
    const Payload first = out[0].payload;
    out.clear(); h.Tick(2001, out); Check("no_early_retry", out.empty());
    out.clear(); h.Tick(2000 + 70000, out);
    Check("retry_same_id_payload", out.size() == 1 && out[0].id == 2 && out[0].payload == first);
    Check("retry_not_failure", h.state() == HostAsyncTransactions::State::WaitingReply && h.attempts() == 2);
    // Explicit abort only.
    h.Abort();
    Check("abort_returns_idle", h.state() == HostAsyncTransactions::State::Idle && h.aborted_total() == 1);

    // 4) Client reply cache: duplicate command uses cached identical reply; a
    //    stale id below max_seen never manufactures a new reply.
    int factory_calls = 0;
    ClientReplyCache c([&](TransactionId id, const Payload& cmd) { ++factory_calls; return MakeReply(id, cmd); }, 4);
    std::vector<TransactionPacket> co;
    auto d1 = c.OnCommand(TransactionPacket{PacketKind::Command, 10, MakePayload(10)}, co);
    Check("cache_new", d1 == ClientReplyCache::Disposition::NewCommand && co.size() == 1 && factory_calls == 1);
    const Payload first_reply = co[0].payload;
    co.clear();
    auto d2 = c.OnCommand(TransactionPacket{PacketKind::Command, 10, MakePayload(10)}, co);
    Check("cache_dup_same_reply", d2 == ClientReplyCache::Disposition::DuplicateCommand &&
                                  co.size() == 1 && co[0].payload == first_reply && factory_calls == 1);
    co.clear();
    auto d3 = c.OnCommand(TransactionPacket{PacketKind::Command, 9, MakePayload(9)}, co);
    Check("cache_stale_not_replied", d3 == ClientReplyCache::Disposition::StaleCommand && co.empty() && factory_calls == 1);
    co.clear();
    auto d4 = c.OnCommand(TransactionPacket{PacketKind::Command, 0, MakePayload(0)}, co);
    Check("cache_bad_id", d4 == ClientReplyCache::Disposition::BadCommand && co.empty());

    // 4b) Async transaction wire codec: exact bytes, malformed input rejected.
    {
        Payload cmd = MakePayload(55, 37);
        Payload wire = EncodeTransactionPacket(TransactionPacket{PacketKind::Command, 55, cmd});
        TransactionPacket decoded;
        Check("wire_header_size", wire.size() == kAsyncTransactionWireHeader + cmd.size());
        Check("wire_decode_ok", DecodeTransactionPacket(wire.data(), wire.size(), decoded));
        Check("wire_roundtrip_fields", decoded.kind == PacketKind::Command && decoded.id == 55 &&
                                       decoded.payload == cmd);
        std::vector<uint8_t> bad = wire;
        bad[0] ^= 0x20;
        Check("wire_bad_magic_rejected", !DecodeTransactionPacket(bad.data(), bad.size(), decoded));
        bad = wire; bad[4] = 2;
        Check("wire_bad_version_rejected", !DecodeTransactionPacket(bad.data(), bad.size(), decoded));
        Check("wire_truncated_rejected", !DecodeTransactionPacket(wire.data(), wire.size() - 1, decoded));
        bad = wire; bad[12] = (uint8_t)((bad[12] + 1) & 0xFF);
        Check("wire_bad_length_rejected", !DecodeTransactionPacket(bad.data(), bad.size(), decoded));
        bad = wire; bad[5] = 9;
        Check("wire_bad_kind_rejected", !DecodeTransactionPacket(bad.data(), bad.size(), decoded));
        bad = wire; bad[8] = bad[9] = bad[10] = bad[11] = 0;
        Check("wire_zero_id_rejected", !DecodeTransactionPacket(bad.data(), bad.size(), decoded));

        // 4c) Lossless bridge to the melonDS MP packet byte layout: exact
        //     timestamp/aid/type/payload and RTAT transport round trip.
        LegacyMpPacketBytes legacy;
        const uint8_t tsBytes[8] = {0x11,0x22,0x33,0x44,0x55,0x66,0x77,0x88};
        std::memcpy(legacy.timestamp_be, tsBytes, 8);
        legacy.aid = 1;
        legacy.type = 1; // Reply
        legacy.payload = MakePayload(56, 42);
        const Payload legacyBytes = SerializeLegacyMpPacket(legacy);
        Check("legacy_serialized_len", legacyBytes.size() == 52);
        LegacyMpPacketBytes parsedLegacy;
        Check("legacy_parse", ParseLegacyMpPacket(legacyBytes.data(), legacyBytes.size(), parsedLegacy));
        Check("legacy_roundtrip",
              std::memcmp(parsedLegacy.timestamp_be, tsBytes, 8) == 0 &&
              parsedLegacy.aid == 1 && parsedLegacy.type == 1 &&
              parsedLegacy.payload == legacy.payload);
        TransactionPacket wrapped;
        Check("legacy_wrap_reply",
              WrapLegacyMpInTransaction(legacyBytes.data(), legacyBytes.size(), 77, wrapped) &&
              wrapped.kind == PacketKind::Reply && wrapped.id == 77 && wrapped.payload == legacyBytes);
        Payload wiredLegacy = EncodeTransactionPacket(wrapped);
        TransactionPacket unwiredLegacy;
        LegacyMpPacketBytes restoredLegacy;
        Check("legacy_rtat_roundtrip",
              DecodeTransactionPacket(wiredLegacy.data(), wiredLegacy.size(), unwiredLegacy) &&
              UnwrapLegacyMpFromTransaction(unwiredLegacy, restoredLegacy) &&
              SerializeLegacyMpPacket(restoredLegacy) == legacyBytes);
        Check("legacy_wrap_rejects_truncated_header",
              !WrapLegacyMpInTransaction(legacyBytes.data(), 9, 78, wrapped));
        LegacyMpPacketBytes otherLegacy = legacy; otherLegacy.type = 0;
        const Payload otherBytes = SerializeLegacyMpPacket(otherLegacy);
        Check("legacy_wrap_rejects_other_type",
              !WrapLegacyMpInTransaction(otherBytes.data(), otherBytes.size(), 79, wrapped));
    }

    // 5) Guest async mailbox: a transaction may span several 16.7 ms frames.
    //    Guest frames continue; polling pending never fails or invents a reply.
    GuestAsyncMailbox mailbox(HostConfig{70000, 0, 2});
    std::vector<TransactionPacket> mout;
    const uint64_t frame_us = 16667;
    Check("mailbox_submit_1", mailbox.SubmitGuestCommand(MakePayload(101)));
    Check("mailbox_submit_2_while_pending", mailbox.SubmitGuestCommand(MakePayload(102)));
    uint64_t t = 0;
    mailbox.TickDevice(t, mout);
    Check("mailbox_first_send", mout.size() == 1 && mout[0].id == 1);
    TransactionId mid = 0;
    Payload mp;
    Check("guest_pending_frame0", !mailbox.PollGuest(mid, mp));
    // guest frame loop runs normally for frames 1..3 while peer reply is
    // still in transit; no hidden frame-budget/timeout path exists here.
    for (int f = 1; f <= 3; ++f) {
        t += frame_us;
        Check("guest_frame_progress_pending", mailbox.guest_has_pending_work());
        Check("guest_poll_pending", !mailbox.PollGuest(mid, mp));
        mout.clear();
        mailbox.TickDevice(t, mout);
    }
    // A real reply generated from the request arrives after two network legs;
    // deliver it at the current frame time and let the guest poll next frame.
    const Payload real101 = MakeReply(1, MakePayload(101));
    Check("mailbox_real_reply_completes", mailbox.DeliverReply(TransactionPacket{PacketKind::Reply, 1, real101}, t));
    t += frame_us;
    Check("guest_poll_done_1", mailbox.PollGuest(mid, mp) && mid == 1 && mp == real101);
    Check("guest_poll_pending_2", !mailbox.PollGuest(mid, mp));
    mout.clear();
    mailbox.TickDevice(t, mout);
    Check("mailbox_starts_second_after_take", mout.size() == 1 && mout[0].id == 2);
    Check("wrong_reply_does_not_complete_second",
          !mailbox.DeliverReply(TransactionPacket{PacketKind::Reply, 1, real101}, t));
    Check("mailbox_second_still_pending", !mailbox.PollGuest(mid, mp));
    Check("mailbox_second_real_reply",
          mailbox.DeliverReply(TransactionPacket{PacketKind::Reply, 2, MakeReply(2, MakePayload(102))}, t));
    Check("guest_poll_done_2", mailbox.PollGuest(mid, mp) && mid == 2 && mp == MakeReply(2, MakePayload(102)));
    Check("mailbox_idle", !mailbox.guest_has_pending_work());
    // Explicit teardown only: pending guest work is not cancelled by time.
    Check("mailbox_submit_teardown", mailbox.SubmitGuestCommand(MakePayload(103)));
    mout.clear(); mailbox.TickDevice(t, mout);
    mailbox.PeerGoneTeardown();
    Check("mailbox_abort_only_peer_gone", !mailbox.guest_has_pending_work() && !mailbox.PollGuest(mid, mp));

    std::printf("[asynctx] checks=%d fails=%d %s\n", checks, fails, fails ? "FAIL" : "PASS");
    return fails ? 1 : 0;
}
