#pragma once

#include <atomic>
#include <chrono>
#include <cstdint>
#include <functional>
#include <memory>
#include <mutex>
#include <string>
#include <vector>

#include "xc/core/enet_client.hpp"

namespace xc::quest {

/// Reachability state of an XC server transport endpoint (matches PC XC.UI.Components.XcEndpointHealth).
enum class EndpointHealth : uint8_t {
    Checking = 0,
    Online = 1,
    Offline = 2,
};

struct ServerHealthSnapshot {
    std::string serverUrl;
    EndpointHealth restState = EndpointHealth::Checking;
    int restMs = -1;
    std::string restDetail = "Checking REST...";
    EndpointHealth enetState = EndpointHealth::Checking;
    int enetMs = -1;
    std::string enetDetail = "Checking ENet...";
    uint16_t udpPort = 7650;
};

/// Reference-counted automatic server health monitor for Quest (1:1 parity with PC XcServerHealthService).
/// Probes REST (`GET /status`) and ENet (UDP handshake) automatically every 12 seconds ONLY while
/// at least one UI screen with an XcServerHealthStrip is visible (`addConsumer()` > 0).
class ServerHealthMonitor {
public:
    static constexpr double kAutoProbeIntervalSec = 12.0;

    static ServerHealthMonitor& instance() noexcept;

    /// Call on DidActivate of any screen showing XcServerHealthStrip.
    void addConsumer() noexcept;
    /// Call on DidDeactivate of any screen showing XcServerHealthStrip.
    void removeConsumer() noexcept;

    /// Updates the target server URL. If changed and consumers are active, probes immediately.
    void setTargetUrl(const std::string& url) noexcept;

    /// Forces an immediate REST + ENet probe (optionally overriding target URL).
    void probeNow(const std::string& overrideUrl = "") noexcept;

    /// Thread-safe snapshot of latest REST & ENet health.
    ServerHealthSnapshot snapshot() const noexcept;

    /// Subscribes a main-thread listener notified whenever the snapshot updates. Returns token id.
    uint64_t addListener(std::function<void(const ServerHealthSnapshot&)> cb) noexcept;
    void removeListener(uint64_t id) noexcept;

    /// Drives the 12s auto-probe timer and polls active ENet probe non-blockingly (call from tickUiMainThread).
    void tickMainThread() noexcept;

    /// Clears listeners and active probes cleanly on game restart.
    void reset() noexcept;

private:
    ServerHealthMonitor() = default;

    void startRestProbeLocked(const std::string& url) noexcept;
    void startEnetProbe(const std::string& host, uint16_t port, uint64_t generation) noexcept;
    void pollEnetProbe() noexcept;
    void notifyListeners() noexcept;

    mutable std::mutex mutex_;
    ServerHealthSnapshot snap_;
    int consumers_ = 0;
    uint64_t generation_ = 0;
    std::atomic<bool> restInFlight_{false};
    std::chrono::steady_clock::time_point lastProbeStart_{};
    bool hasProbed_ = false;

    // Main-thread-only ENet probe state
    std::unique_ptr<xc::core::EnetClient> enetClient_;
    std::chrono::steady_clock::time_point enetStart_{};
    uint64_t enetGeneration_ = 0;
    uint16_t enetPort_ = 7650;
    bool enetSentHello_ = false;

    uint64_t nextListenerId_ = 1;
    std::vector<std::pair<uint64_t, std::function<void(const ServerHealthSnapshot&)>>> listeners_;
};

}  // namespace xc::quest
