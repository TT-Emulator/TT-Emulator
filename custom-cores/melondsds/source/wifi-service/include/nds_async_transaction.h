#pragma once
// RetroTool NDS asynchronous MP transaction primitives (stage 0, header-only).
//
// Goal: keep the guest Wi-Fi protocol's real payload and ordering rules, but
// move RTT/retry/duplicate handling out of guest frame/VCOUNT budgets.
//
// Invariants:
//   * A host transaction is completed only by a matching real peer reply.
//   * Tick()/timeouts only retransmit; they never fail a guest transaction.
//   * Only an explicit Abort()/peer-gone ends a waiting transaction.
//   * Retransmissions keep the same transaction id and command bytes.
//   * The client computes each reply once and reuses it for duplicate commands.
//   * Stale/unknown replies never complete a transaction.

#include <cstddef>
#include <cstdint>
#include <deque>
#include <functional>
#include <cstring>
#include <unordered_map>
#include <utility>
#include <vector>

namespace retrotool::nds_async {

using TransactionId = uint32_t;
using Payload = std::vector<uint8_t>;

enum class PacketKind : uint8_t { Command = 1, Reply = 2 };

struct TransactionPacket {
    PacketKind kind = PacketKind::Command;
    TransactionId id = 0;
    Payload payload;
};

// Compact integration wire format (separate from the legacy RTNL v1/v3:
// this is the explicit async-transaction path used only when its feature flag
// is enabled on both services).
//   0..3 "RTAT"; 4 version=1; 5 kind; 6..7 reserved=0;
//   8..11 transaction id (LE); 12..15 payload length (LE); 16.. payload.
constexpr uint8_t kAsyncTransactionWireVersion = 1;
constexpr size_t kAsyncTransactionWireHeader = 16;

inline Payload EncodeTransactionPacket(const TransactionPacket& packet) {
    Payload out(kAsyncTransactionWireHeader + packet.payload.size());
    out[0] = 'R'; out[1] = 'T'; out[2] = 'A'; out[3] = 'T';
    out[4] = kAsyncTransactionWireVersion;
    out[5] = static_cast<uint8_t>(packet.kind);
    out[6] = 0; out[7] = 0;
    const uint32_t id = packet.id;
    const uint32_t len = static_cast<uint32_t>(packet.payload.size());
    out[8] = (uint8_t)(id & 0xFF); out[9] = (uint8_t)((id >> 8) & 0xFF);
    out[10] = (uint8_t)((id >> 16) & 0xFF); out[11] = (uint8_t)((id >> 24) & 0xFF);
    out[12] = (uint8_t)(len & 0xFF); out[13] = (uint8_t)((len >> 8) & 0xFF);
    out[14] = (uint8_t)((len >> 16) & 0xFF); out[15] = (uint8_t)((len >> 24) & 0xFF);
    if (!packet.payload.empty())
        std::memcpy(out.data() + kAsyncTransactionWireHeader, packet.payload.data(), packet.payload.size());
    return out;
}

inline bool DecodeTransactionPacket(const uint8_t* data, size_t size, TransactionPacket& out) {
    if (!data || size < kAsyncTransactionWireHeader) return false;
    if (data[0] != 'R' || data[1] != 'T' || data[2] != 'A' || data[3] != 'T') return false;
    if (data[4] != kAsyncTransactionWireVersion || data[6] != 0 || data[7] != 0) return false;
    if (data[5] != (uint8_t)PacketKind::Command && data[5] != (uint8_t)PacketKind::Reply) return false;
    const uint32_t id = (uint32_t)data[8] | ((uint32_t)data[9] << 8) |
                        ((uint32_t)data[10] << 16) | ((uint32_t)data[11] << 24);
    const uint32_t len = (uint32_t)data[12] | ((uint32_t)data[13] << 8) |
                         ((uint32_t)data[14] << 16) | ((uint32_t)data[15] << 24);
    if (id == 0 || size != kAsyncTransactionWireHeader + (size_t)len) return false;
    out.kind = (PacketKind)data[5];
    out.id = id;
    out.payload.assign(data + kAsyncTransactionWireHeader, data + size);
    return true;
}

// Bridge to the existing melonDS MP packet bytes. The legacy packet layout is
// [timestamp bytes 8][aid 1][type 1: 0 other,1 reply,2 cmd][payload...].
// The timestamp bytes are kept verbatim: the existing MpState parse/serialize
// code owns their endianness. This lets a future service integration carry the
// exact legacy MP frame through an RTAT transaction without losing metadata.
struct LegacyMpPacketBytes {
    uint8_t timestamp_be[8] = {};
    uint8_t aid = 0;
    uint8_t type = 0;  // 0=Other, 1=Reply, 2=Cmd
    Payload payload;
};

inline bool ParseLegacyMpPacket(const uint8_t* data, size_t size, LegacyMpPacketBytes& out) {
    if (!data || size < 10) return false;
    if (data[9] > 2) return false;
    std::memcpy(out.timestamp_be, data, 8);
    out.aid = data[8];
    out.type = data[9];
    out.payload.assign(data + 10, data + size);
    return true;
}

inline Payload SerializeLegacyMpPacket(const LegacyMpPacketBytes& packet) {
    if (packet.type > 2) return {};
    Payload out(10 + packet.payload.size());
    std::memcpy(out.data(), packet.timestamp_be, 8);
    out[8] = packet.aid;
    out[9] = packet.type;
    if (!packet.payload.empty())
        std::memcpy(out.data() + 10, packet.payload.data(), packet.payload.size());
    return out;
}

// Wrap a legacy CMD/Reply payload into the RTAT transaction kind. Other/ACK
// legacy frames are not transaction commands and must not use this bridge.
inline bool WrapLegacyMpInTransaction(const uint8_t* data, size_t size, TransactionId id,
                                      TransactionPacket& out) {
    LegacyMpPacketBytes legacy;
    if (id == 0 || !ParseLegacyMpPacket(data, size, legacy)) return false;
    if (legacy.type == 2) out.kind = PacketKind::Command;
    else if (legacy.type == 1) out.kind = PacketKind::Reply;
    else return false;
    out.id = id;
    out.payload.assign(data, data + size);
    return true;
}

inline bool UnwrapLegacyMpFromTransaction(const TransactionPacket& packet, LegacyMpPacketBytes& out) {
    if (packet.kind != PacketKind::Command && packet.kind != PacketKind::Reply) return false;
    if (!ParseLegacyMpPacket(packet.payload.data(), packet.payload.size(), out)) return false;
    return (packet.kind == PacketKind::Command && out.type == 2) ||
           (packet.kind == PacketKind::Reply && out.type == 1);
}

struct HostConfig {
    // A retransmission interval larger than one RTT. It is chosen by the
    // transport, never by guest-visible frame budgets.
    uint64_t retry_interval_us = 70000;
    // 0 means retry until a matching reply or explicit Abort(). This is the
    // latency-tolerant default: guest transactions never "time out".
    uint64_t max_retry_interval_us = 0;
    size_t max_queued = 2;
};

class HostAsyncTransactions {
public:
    enum class State : uint8_t { Idle, WaitingReply, Completed };

    explicit HostAsyncTransactions(HostConfig config = {}) : cfg_(config) {
        if (cfg_.retry_interval_us == 0) cfg_.retry_interval_us = 70000;
        if (cfg_.max_queued == 0) cfg_.max_queued = 1;
    }

    // Queue one guest protocol command. Returns false only when the bounded
    // queue is full. The caller keeps guest-visible completion asynchronous.
    bool EnqueueCommand(Payload command) {
        if (queue_.size() >= cfg_.max_queued) return false;
        queue_.push_back(std::move(command));
        return true;
    }

    // Advance only the transport-side retry state machine. Never fails a
    // transaction. Outgoing packets must be handed to the real transport.
    void Tick(uint64_t now_us, std::vector<TransactionPacket>& out) {
        if (state_ == State::Idle && !queue_.empty()) {
            active_payload_ = std::move(queue_.front());
            queue_.pop_front();
            active_id_ = ++next_id_;
            if (active_id_ == 0) active_id_ = ++next_id_; // id 0 is reserved
            state_ = State::WaitingReply;
            next_retry_us_ = now_us;
            attempts_ = 0;
            started_us_ = now_us;
        }
        if (state_ != State::WaitingReply) return;
        if (now_us < next_retry_us_) return;
        out.push_back(TransactionPacket{PacketKind::Command, active_id_, active_payload_});
        ++attempts_;
        uint64_t interval = cfg_.retry_interval_us;
        if (cfg_.max_retry_interval_us > interval && attempts_ > 1) {
            const uint64_t shift = (attempts_ - 1 > 16) ? 16 : attempts_ - 1;
            const uint64_t factor = 1ull << shift;
            if (interval <= cfg_.max_retry_interval_us / factor) {
                interval *= factor;
            } else {
                interval = cfg_.max_retry_interval_us;
            }
        }
        next_retry_us_ = now_us + interval;
    }

    // Accept only a reply matching the currently waiting real transaction.
    // Duplicate/stale/wrong-id replies are ignored without side effects.
    bool AcceptReply(const TransactionPacket& packet, uint64_t now_us) {
        if (packet.kind != PacketKind::Reply || state_ != State::WaitingReply ||
            packet.id != active_id_) {
            ++ignored_replies_;
            return false;
        }
        state_ = State::Completed;
        completed_at_us_ = now_us;
        result_id_ = packet.id;
        result_payload_ = packet.payload;
        ++completed_total_;
        return true;
    }

    // The guest/device integration layer consumes the real completed result
    // and only then starts the next transaction.
    bool TakeResult(TransactionId& out_id, Payload& out_payload) {
        if (state_ != State::Completed) return false;
        out_id = result_id_;
        out_payload = std::move(result_payload_);
        result_payload_.clear();
        result_id_ = 0;
        state_ = State::Idle;
        return true;
    }

    // Explicit cancellation (peer gone/teardown only, never a timeout).
    void Abort(bool clear_queue = true) {
        if (state_ == State::WaitingReply || state_ == State::Completed) ++aborted_total_;
        state_ = State::Idle;
        active_payload_.clear();
        active_id_ = 0;
        result_id_ = 0;
        result_payload_.clear();
        attempts_ = 0;
        if (clear_queue) queue_.clear();
    }

    State state() const { return state_; }
    size_t queued() const { return queue_.size(); }
    TransactionId active_id() const { return active_id_; }
    uint64_t attempts() const { return attempts_; }
    uint64_t completed_total() const { return completed_total_; }
    uint64_t ignored_replies() const { return ignored_replies_; }
    uint64_t aborted_total() const { return aborted_total_; }
    uint64_t started_us() const { return started_us_; }
    uint64_t completed_at_us() const { return completed_at_us_; }

private:
    HostConfig cfg_{};
    State state_ = State::Idle;
    std::deque<Payload> queue_;
    Payload active_payload_;
    Payload result_payload_;
    TransactionId next_id_ = 0;
    TransactionId active_id_ = 0;
    TransactionId result_id_ = 0;
    uint64_t next_retry_us_ = 0;
    uint64_t attempts_ = 0;
    uint64_t started_us_ = 0;
    uint64_t completed_at_us_ = 0;
    uint64_t completed_total_ = 0;
    uint64_t ignored_replies_ = 0;
    uint64_t aborted_total_ = 0;
};

// Device-side mailbox for the async Wi-Fi transaction integration.
// The guest/device submits or polls without running the retry clock in guest
// time; PollGuest never reports a time-based failure. A completed result is
// available only after a matching real peer reply was accepted.
class GuestAsyncMailbox {
public:
    explicit GuestAsyncMailbox(HostConfig config = {}) : tx_(config) {}

    bool SubmitGuestCommand(Payload command) { return tx_.EnqueueCommand(std::move(command)); }

    // Called by the service/device virtual-time tick. Only emits transport
    // retries (same transaction id/payload); it does not retire guest work.
    void TickDevice(uint64_t now_us, std::vector<TransactionPacket>& out) { tx_.Tick(now_us, out); }

    // Called when the transport really received a reply packet.
    bool DeliverReply(const TransactionPacket& packet, uint64_t now_us) {
        return tx_.AcceptReply(packet, now_us);
    }

    // Non-blocking guest poll. Pending returns false; a matching real reply
    // moves the mailbox to a consumable completed result. Never timeouts.
    bool PollGuest(TransactionId& out_id, Payload& out_payload) {
        return tx_.TakeResult(out_id, out_payload);
    }

    bool guest_has_pending_work() const {
        return tx_.state() != HostAsyncTransactions::State::Idle || tx_.queued() != 0;
    }

    void PeerGoneTeardown() { tx_.Abort(); }
    // The guest reported backpressure (AID0 blank reply) and will submit the
    // next command again. Retire the current transaction without discarding
    // already queued next commands.
    void CancelCurrentKeepQueue() { tx_.Abort(false); }
    // Guest issued a new CMD while the previous transaction was still in
    // flight: like a hardware TX-slot restart, drop the obsolete transaction
    // and queue state, and let the new command take over.
    void CancelAllForNewCommand() { tx_.Abort(true); }

    const HostAsyncTransactions& transaction() const { return tx_; }

private:
    HostAsyncTransactions tx_;
};

// Client-side real-reply generation/deduplication. The reply factory is called
// exactly once per newly observed command id; retried commands get identical
// cached real reply bytes and never recompute application state.
class ClientReplyCache {
public:
    using ReplyFactory = std::function<Payload(TransactionId, const Payload&)>;

    enum class Disposition : uint8_t {
        NewCommand,
        DuplicateCommand,
        StaleCommand,
        BadCommand,
        CacheFull,
    };

    explicit ClientReplyCache(ReplyFactory factory, size_t max_entries = 128)
        : factory_(std::move(factory)), max_entries_(max_entries ? max_entries : 1) {}

    Disposition OnCommand(const TransactionPacket& packet, std::vector<TransactionPacket>& out) {
        if (packet.kind != PacketKind::Command || packet.id == 0) {
            ++bad_commands_;
            return Disposition::BadCommand;
        }
        auto it = cache_.find(packet.id);
        if (it != cache_.end()) {
            out.push_back(TransactionPacket{PacketKind::Reply, packet.id, it->second});
            ++duplicate_commands_;
            return Disposition::DuplicateCommand;
        }
        if (have_max_ && packet.id < max_seen_id_) {
            ++stale_commands_;
            return Disposition::StaleCommand;
        }
        while (cache_.size() >= max_entries_ && !order_.empty()) {
            const TransactionId oldest = order_.front();
            order_.pop_front();
            if (cache_.erase(oldest)) ++evicted_;
        }
        if (cache_.size() >= max_entries_) {
            ++cache_full_drops_;
            return Disposition::CacheFull;
        }
        Payload reply = factory_(packet.id, packet.payload);
        cache_.emplace(packet.id, reply);
        order_.push_back(packet.id);
        if (!have_max_ || packet.id > max_seen_id_) {
            max_seen_id_ = packet.id;
            have_max_ = true;
        }
        out.push_back(TransactionPacket{PacketKind::Reply, packet.id, std::move(reply)});
        ++new_commands_;
        return Disposition::NewCommand;
    }

    size_t size() const { return cache_.size(); }
    uint64_t new_commands() const { return new_commands_; }
    uint64_t duplicate_commands() const { return duplicate_commands_; }
    uint64_t stale_commands() const { return stale_commands_; }
    uint64_t bad_commands() const { return bad_commands_; }
    uint64_t cache_full_drops() const { return cache_full_drops_; }
    uint64_t evicted() const { return evicted_; }

private:
    ReplyFactory factory_;
    size_t max_entries_;
    size_t dummy_ = 0;
    std::unordered_map<TransactionId, Payload> cache_;
    std::deque<TransactionId> order_;
    bool have_max_ = false;
    TransactionId max_seen_id_ = 0;
    uint64_t new_commands_ = 0;
    uint64_t duplicate_commands_ = 0;
    uint64_t stale_commands_ = 0;
    uint64_t bad_commands_ = 0;
    uint64_t cache_full_drops_ = 0;
    uint64_t evicted_ = 0;
};

} // namespace retrotool::nds_async
