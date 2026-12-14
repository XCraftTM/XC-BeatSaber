#include "quest/server_health.hpp"

#include <chrono>
#include <cstdlib>
#include <thread>
#include <variant>

#include "quest/web_utils_http.hpp"
#include "xc/core/config.hpp"
#include "xc/core/runtime.hpp"
#include "xc/protocol/serializer.hpp"

namespace xc::quest {
namespace {

uint16_t extractUdpPort(const std::string& body) noexcept {
    auto pos = body.find("\"udpPort\"");
    if (pos == std::string::npos) pos = body.find("\"UdpPort\"");
    if (pos == std::string::npos) return 7650;
    pos = body.find(':', pos);
    if (pos == std::string::npos) return 7650;
    ++pos;
    while (pos < body.size() && (body[pos] == ' ' || body[pos] == '\t')) ++pos;
    unsigned long val = std::strtoul(body.c_str() + pos, nullptr, 10);
    if (val > 0 && val <= 65535) return static_cast<uint16_t>(val);
    return 7650;
}

std::string normalizeBaseUrl(std::string url) {
    while (!url.empty() && url.back() == '/') url.pop_back();
    if (url.empty()) url = xc::core::kDefaultServerUrl;
    return url;
}

}  // namespace

ServerHealthMonitor& ServerHealthMonitor::instance() noexcept {
    static ServerHealthMonitor inst;
    return inst;
}

void ServerHealthMonitor::addConsumer() noexcept {
    bool shouldProbe = false;
    {
        std::lock_guard<std::mutex> lock(mutex_);
        ++consumers_;
        if (snap_.serverUrl.empty()) {
            snap_.serverUrl = normalizeBaseUrl(xc::core::Runtime::instance().configSnapshot().serverUrl);
        }
        auto now = std::chrono::steady_clock::now();
        double elapsed = hasProbed_
                             ? std::chrono::duration<double>(now - lastProbeStart_).count()
                             : kAutoProbeIntervalSec + 1.0;
        if (elapsed >= kAutoProbeIntervalSec) {
            shouldProbe = true;
        }
    }
    if (shouldProbe) {
        probeNow();
    }
}

void ServerHealthMonitor::removeConsumer() noexcept {
    std::lock_guard<std::mutex> lock(mutex_);
    if (consumers_ > 0) --consumers_;
    if (consumers_ == 0 && enetClient_) {
        try {
            enetClient_->disconnect();
        } catch (...) {
        }
        enetClient_.reset();
    }
}

void ServerHealthMonitor::setTargetUrl(const std::string& url) noexcept {
    std::string norm = normalizeBaseUrl(url);
    bool shouldProbe = false;
    {
        std::lock_guard<std::mutex> lock(mutex_);
        if (snap_.serverUrl == norm) return;
        snap_.serverUrl = norm;
        snap_.restState = EndpointHealth::Checking;
        snap_.restMs = -1;
        snap_.restDetail = "Checking REST...";
        snap_.enetState = EndpointHealth::Checking;
        snap_.enetMs = -1;
        snap_.enetDetail = "Checking ENet...";
        ++generation_;
        hasProbed_ = false;
        shouldProbe = (consumers_ > 0);
    }
    notifyListeners();
    if (shouldProbe) {
        probeNow(norm);
    }
}

void ServerHealthMonitor::probeNow(const std::string& overrideUrl) noexcept {
    std::string url;
    {
        std::lock_guard<std::mutex> lock(mutex_);
        if (!overrideUrl.empty()) {
            snap_.serverUrl = normalizeBaseUrl(overrideUrl);
        } else if (snap_.serverUrl.empty()) {
            snap_.serverUrl = normalizeBaseUrl(xc::core::Runtime::instance().configSnapshot().serverUrl);
        }
        url = snap_.serverUrl;
        lastProbeStart_ = std::chrono::steady_clock::now();
        hasProbed_ = true;
        startRestProbeLocked(url);
    }
}

ServerHealthSnapshot ServerHealthMonitor::snapshot() const noexcept {
    std::lock_guard<std::mutex> lock(mutex_);
    return snap_;
}

uint64_t ServerHealthMonitor::addListener(std::function<void(const ServerHealthSnapshot&)> cb) noexcept {
    if (!cb) return 0;
    std::lock_guard<std::mutex> lock(mutex_);
    uint64_t id = nextListenerId_++;
    listeners_.emplace_back(id, std::move(cb));
    return id;
}

void ServerHealthMonitor::removeListener(uint64_t id) noexcept {
    if (id == 0) return;
    std::lock_guard<std::mutex> lock(mutex_);
    for (auto it = listeners_.begin(); it != listeners_.end(); ++it) {
        if (it->first == id) {
            listeners_.erase(it);
            break;
        }
    }
}

void ServerHealthMonitor::startRestProbeLocked(const std::string& url) noexcept {
    if (restInFlight_.exchange(true)) {
        return;
    }
    uint64_t gen = generation_;
    std::thread([this, url, gen]() {
        auto t0 = std::chrono::steady_clock::now();
        EndpointHealth restState = EndpointHealth::Offline;
        int restMs = -1;
        std::string restDetail = "Unreachable";
        uint16_t udpPort = 7650;

        try {
            auto http = createWebUtilsHttpTransport();
            if (http) {
                auto resp = http->getText(url + "/status", 6);
                auto t1 = std::chrono::steady_clock::now();
                int ms = static_cast<int>(
                    std::chrono::duration_cast<std::chrono::milliseconds>(t1 - t0).count());
                if (resp.statusCode >= 200 && resp.statusCode < 300) {
                    restState = EndpointHealth::Online;
                    restMs = ms < 1 ? 1 : ms;
                    udpPort = extractUdpPort(resp.body);
                    restDetail = "Online (" + std::to_string(restMs) + " ms)";
                } else if (resp.statusCode > 0) {
                    restDetail = "HTTP " + std::to_string(resp.statusCode);
                } else if (!resp.error.empty()) {
                    restDetail = resp.error;
                }
            } else {
                restDetail = "HTTP client unavailable";
            }
        } catch (const std::exception& e) {
            restDetail = e.what();
        } catch (...) {
            restDetail = "Request failed";
        }

        restInFlight_.store(false);

        xc::core::Runtime::instance().postToMainThread([this, url, gen, restState, restMs, restDetail, udpPort]() {
            std::string host;
            bool runEnet = false;
            {
                std::lock_guard<std::mutex> lock(mutex_);
                if (gen != generation_) return;
                snap_.restState = restState;
                snap_.restMs = restMs;
                snap_.restDetail = restDetail;
                snap_.udpPort = udpPort;

                xc::core::ParsedServerUrl parsed;
                if (xc::core::parseServerUrl(url, parsed) && !parsed.host.empty()) {
                    host = parsed.host;
                    runEnet = (consumers_ > 0);
                } else {
                    snap_.enetState = EndpointHealth::Offline;
                    snap_.enetMs = -1;
                    snap_.enetDetail = "Invalid server host";
                }
            }
            notifyListeners();
            if (runEnet) {
                startEnetProbe(host, udpPort, gen);
            }
        });
    }).detach();
}

void ServerHealthMonitor::startEnetProbe(const std::string& host, uint16_t port, uint64_t gen) noexcept {
    try {
        if (enetClient_) {
            enetClient_->disconnect();
            enetClient_.reset();
        }
        auto client = std::make_unique<xc::core::EnetClient>();
        if (!client->connect(host, port)) {
            {
                std::lock_guard<std::mutex> lock(mutex_);
                if (gen != generation_) return;
                snap_.enetState = EndpointHealth::Offline;
                snap_.enetMs = -1;
                snap_.enetDetail = "Could not open UDP socket";
            }
            notifyListeners();
            return;
        }
        enetClient_ = std::move(client);
        enetStart_ = std::chrono::steady_clock::now();
        enetGeneration_ = gen;
        enetPort_ = port;
        enetSentHello_ = false;
    } catch (...) {
        std::lock_guard<std::mutex> lock(mutex_);
        if (gen == generation_) {
            snap_.enetState = EndpointHealth::Offline;
            snap_.enetMs = -1;
            snap_.enetDetail = "ENet probe error";
        }
        notifyListeners();
    }
}

void ServerHealthMonitor::pollEnetProbe() noexcept {
    if (!enetClient_) return;

    try {
        std::vector<xc::core::EnetEvent> events;
        enetClient_->drainEvents(events);
        bool done = false;
        EndpointHealth state = EndpointHealth::Offline;
        int ms = -1;
        std::string detail;

        for (const auto& ev : events) {
            if (ev.type == xc::core::EnetEventType::Connected && !enetSentHello_) {
                xc::protocol::PacketSerializer serializer;
                xc::protocol::HelloPacket hello;
                hello.protocolVersion = xc::protocol::ProtocolInfo::kProtocolVersion;
                hello.modVersion = VERSION;
                hello.userId = "xc-health-probe";
                hello.userName = "HealthProbe";
                hello.platform = xc::protocol::Platform::Oculus;
                auto encoded = serializer.Encode(hello);
                if (encoded.ok) {
                    enetClient_->send(0, std::move(encoded.value), true, false);
                    enetSentHello_ = true;
                } else {
                    auto now = std::chrono::steady_clock::now();
                    ms = static_cast<int>(
                        std::chrono::duration_cast<std::chrono::milliseconds>(now - enetStart_).count());
                    state = EndpointHealth::Online;
                    detail = "UDP " + std::to_string(enetPort_) + " OK (" + std::to_string(ms < 1 ? 1 : ms) + " ms)";
                    done = true;
                    break;
                }
            } else if (ev.type == xc::core::EnetEventType::PacketReceived) {
                xc::protocol::PacketSerializer serializer;
                auto decoded = serializer.Decode(ev.payload);
                if (decoded.ok) {
                    if (std::holds_alternative<xc::protocol::WelcomePacket>(decoded.value)) {
                        int rtt = static_cast<int>(enetClient_->roundTripTimeMs());
                        if (rtt <= 0) {
                            auto now = std::chrono::steady_clock::now();
                            rtt = static_cast<int>(
                                std::chrono::duration_cast<std::chrono::milliseconds>(now - enetStart_).count());
                        }
                        ms = rtt < 1 ? 1 : rtt;
                        state = EndpointHealth::Online;
                        detail = "UDP " + std::to_string(enetPort_) + " OK (" + std::to_string(ms) + " ms)";
                        done = true;
                        break;
                    } else if (const auto* err = std::get_if<xc::protocol::ErrorPacket>(&decoded.value)) {
                        state = EndpointHealth::Offline;
                        detail = err->message.empty() ? "Protocol/Server error" : err->message;
                        done = true;
                        break;
                    }
                }
            } else if (ev.type == xc::core::EnetEventType::Disconnected ||
                       ev.type == xc::core::EnetEventType::Error) {
                state = EndpointHealth::Offline;
                detail = ev.message.empty() ? ("UDP " + std::to_string(enetPort_) + " unreachable") : ev.message;
                done = true;
                break;
            }
        }

        if (!done) {
            auto elapsed = std::chrono::duration<double>(
                               std::chrono::steady_clock::now() - enetStart_)
                               .count();
            if (elapsed >= 4.0) {
                state = EndpointHealth::Offline;
                detail = "UDP " + std::to_string(enetPort_) + " timed out";
                done = true;
            }
        }

        if (done) {
            enetClient_->disconnect();
            enetClient_.reset();
            bool shouldNotify = false;
            {
                std::lock_guard<std::mutex> lock(mutex_);
                if (enetGeneration_ == generation_) {
                    snap_.enetState = state;
                    snap_.enetMs = ms;
                    snap_.enetDetail = detail;
                    shouldNotify = true;
                }
            }
            if (shouldNotify) {
                notifyListeners();
            }
        }
    } catch (...) {
        enetClient_.reset();
    }
}

void ServerHealthMonitor::tickMainThread() noexcept {
    pollEnetProbe();

    bool shouldAutoProbe = false;
    {
        std::lock_guard<std::mutex> lock(mutex_);
        if (consumers_ > 0) {
            auto now = std::chrono::steady_clock::now();
            double elapsed = hasProbed_
                                 ? std::chrono::duration<double>(now - lastProbeStart_).count()
                                 : kAutoProbeIntervalSec + 1.0;
            if (elapsed >= kAutoProbeIntervalSec && !restInFlight_.load() && !enetClient_) {
                shouldAutoProbe = true;
            }
        }
    }
    if (shouldAutoProbe) {
        probeNow();
    }
}

void ServerHealthMonitor::notifyListeners() noexcept {
    ServerHealthSnapshot snap;
    std::vector<std::function<void(const ServerHealthSnapshot&)>> cbs;
    {
        std::lock_guard<std::mutex> lock(mutex_);
        snap = snap_;
        cbs.reserve(listeners_.size());
        for (const auto& [id, fn] : listeners_) {
            if (fn) cbs.push_back(fn);
        }
    }
    for (const auto& fn : cbs) {
        try {
            fn(snap);
        } catch (...) {
        }
    }
}

void ServerHealthMonitor::reset() noexcept {
    if (enetClient_) {
        try {
            enetClient_->disconnect();
        } catch (...) {
        }
        enetClient_.reset();
    }
    std::lock_guard<std::mutex> lock(mutex_);
    consumers_ = 0;
    listeners_.clear();
    ++generation_;
    hasProbed_ = false;
}

}  // namespace xc::quest
