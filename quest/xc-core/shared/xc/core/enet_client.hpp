#pragma once

#include <atomic>
#include <cstdint>
#include <deque>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

#include "xc/core/api.hpp"

namespace xc::core {

enum class EnetEventType : uint8_t {
    Connected = 0,
    Disconnected = 1,
    PacketReceived = 2,
    Error = 3,
};

struct XC_CORE_API EnetEvent {
    EnetEventType type = EnetEventType::Error;
    uint8_t channel = 0;
    uint32_t data = 0;
    std::vector<uint8_t> payload;
    std::string message;
};

/// Pure-C++ ENet UDP client running on its own background thread.
/// Never touches Unity or IL2CPP; consumers poll drainEvents() on the main thread.
class XC_CORE_API EnetClient {
public:
    static constexpr uint32_t kDefaultMagic = 0x58435031u;  // "XCP1"
    static constexpr uint8_t kChannelCount = 4;
    static constexpr std::size_t kMaxIncomingQueue = 1024;
    static constexpr std::size_t kMaxOutgoingQueue = 512;

    EnetClient() noexcept;
    ~EnetClient() noexcept;

    EnetClient(const EnetClient&) = delete;
    EnetClient& operator=(const EnetClient&) = delete;

    /// Starts (or restarts) a connection to host:port with the XC connect magic.
    bool connect(std::string host, uint16_t port, uint32_t connectMagic = kDefaultMagic) noexcept;

    /// Gracefully disconnects and stops the background worker thread.
    void disconnect() noexcept;

    /// Enqueues a packet to send on the ENet thread. Returns false if disconnected or queue full.
    bool send(uint8_t channel, std::vector<uint8_t> payload, bool reliable, bool unsequenced = false) noexcept;

    /// Moves all pending received/lifecycle events into `out` (non-blocking).
    void drainEvents(std::vector<EnetEvent>& out) noexcept;

    bool isConnected() const noexcept { return connected_.load(std::memory_order_acquire); }
    bool isRunning() const noexcept { return running_.load(std::memory_order_acquire); }
    uint32_t roundTripTimeMs() const noexcept { return rttMs_.load(std::memory_order_relaxed); }

private:
    struct OutgoingPacket {
        uint8_t channel = 0;
        bool reliable = true;
        bool unsequenced = false;
        std::vector<uint8_t> payload;
    };

    void workerLoop(std::string host, uint16_t port, uint32_t connectMagic) noexcept;
    void pushEvent(EnetEvent ev) noexcept;

    std::atomic<bool> stopRequested_{false};
    std::atomic<bool> running_{false};
    std::atomic<bool> connected_{false};
    std::atomic<uint32_t> rttMs_{0};

    std::thread worker_;

    mutable std::mutex inMutex_;
    std::deque<EnetEvent> inQueue_;

    mutable std::mutex outMutex_;
    std::deque<OutgoingPacket> outQueue_;
};

}  // namespace xc::core
