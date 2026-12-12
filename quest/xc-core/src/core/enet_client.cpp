#include "xc/core/enet_client.hpp"

#include <chrono>
#include <cstring>

#include "enet.h"

namespace xc::core {
namespace {

std::mutex& enetInitMutex() {
    static std::mutex m;
    return m;
}

int& enetRefCount() {
    static int count = 0;
    return count;
}

bool acquireEnet() noexcept {
    std::lock_guard<std::mutex> lock(enetInitMutex());
    if (enetRefCount() == 0) {
        if (enet_initialize() != 0) {
            return false;
        }
    }
    ++enetRefCount();
    return true;
}

void releaseEnet() noexcept {
    std::lock_guard<std::mutex> lock(enetInitMutex());
    if (enetRefCount() > 0) {
        --enetRefCount();
        if (enetRefCount() == 0) {
            enet_deinitialize();
        }
    }
}

}  // namespace

EnetClient::EnetClient() noexcept = default;

EnetClient::~EnetClient() noexcept {
    disconnect();
}

bool EnetClient::connect(std::string host, uint16_t port, uint32_t connectMagic) noexcept {
    disconnect();
    if (host.empty() || port == 0) {
        return false;
    }
    try {
        stopRequested_.store(false, std::memory_order_release);
        connected_.store(false, std::memory_order_release);
        rttMs_.store(0, std::memory_order_relaxed);
        running_.store(true, std::memory_order_release);
        worker_ = std::thread(&EnetClient::workerLoop, this, std::move(host), port, connectMagic);
        return true;
    } catch (...) {
        running_.store(false, std::memory_order_release);
        return false;
    }
}

void EnetClient::disconnect() noexcept {
    stopRequested_.store(true, std::memory_order_release);
    if (worker_.joinable()) {
        try {
            worker_.join();
        } catch (...) {
        }
    }
    running_.store(false, std::memory_order_release);
    connected_.store(false, std::memory_order_release);
    rttMs_.store(0, std::memory_order_relaxed);
    try {
        std::lock_guard<std::mutex> lock(inMutex_);
        inQueue_.clear();
    } catch (...) {
    }
    try {
        std::lock_guard<std::mutex> lock(outMutex_);
        outQueue_.clear();
    } catch (...) {
    }
}

bool EnetClient::send(uint8_t channel, std::vector<uint8_t> payload, bool reliable, bool unsequenced) noexcept {
    if (!connected_.load(std::memory_order_acquire) || channel >= kChannelCount) {
        return false;
    }
    try {
        std::lock_guard<std::mutex> lock(outMutex_);
        if (outQueue_.size() >= kMaxOutgoingQueue) {
            if (!reliable) {
                return false;  // Drop excess unreliable/voice packets instead of growing RAM.
            }
            outQueue_.pop_front();
        }
        outQueue_.push_back(OutgoingPacket{channel, reliable, unsequenced, std::move(payload)});
        return true;
    } catch (...) {
        return false;
    }
}

void EnetClient::drainEvents(std::vector<EnetEvent>& out) noexcept {
    try {
        std::lock_guard<std::mutex> lock(inMutex_);
        while (!inQueue_.empty()) {
            out.push_back(std::move(inQueue_.front()));
            inQueue_.pop_front();
        }
    } catch (...) {
    }
}

void EnetClient::pushEvent(EnetEvent ev) noexcept {
    try {
        std::lock_guard<std::mutex> lock(inMutex_);
        if (inQueue_.size() >= kMaxIncomingQueue) {
            inQueue_.pop_front();
        }
        inQueue_.push_back(std::move(ev));
    } catch (...) {
    }
}

void EnetClient::workerLoop(std::string host, uint16_t port, uint32_t connectMagic) noexcept {
    if (!acquireEnet()) {
        pushEvent(EnetEvent{EnetEventType::Error, 0, 0, {}, "enet_initialize failed"});
        running_.store(false, std::memory_order_release);
        return;
    }

    ENetHost* client = enet_host_create(nullptr, 1, kChannelCount, 0, 0, 0);
    if (!client) {
        pushEvent(EnetEvent{EnetEventType::Error, 0, 0, {}, "enet_host_create failed"});
        releaseEnet();
        running_.store(false, std::memory_order_release);
        return;
    }

    ENetAddress address{};
    address.port = port;
    if (enet_address_set_hostname(&address, host.c_str()) != 0) {
        pushEvent(EnetEvent{EnetEventType::Error, 0, 0, {}, "DNS resolution failed for " + host});
        enet_host_destroy(client);
        releaseEnet();
        running_.store(false, std::memory_order_release);
        return;
    }

    ENetPeer* peer = enet_host_connect(client, &address, kChannelCount, connectMagic);
    if (!peer) {
        pushEvent(EnetEvent{EnetEventType::Error, 0, 0, {}, "enet_host_connect failed"});
        enet_host_destroy(client);
        releaseEnet();
        running_.store(false, std::memory_order_release);
        return;
    }
    // Match PC & Server ENet peer timeout (3s min / 10s max instead of 30s default).
    enet_peer_timeout(peer, 32, 3000, 10000);

    while (!stopRequested_.load(std::memory_order_acquire)) {
        // Flush queued outgoing packets.
        if (connected_.load(std::memory_order_acquire)) {
            std::deque<OutgoingPacket> batch;
            {
                std::lock_guard<std::mutex> lock(outMutex_);
                batch.swap(outQueue_);
            }
            for (const auto& pkt : batch) {
                uint32_t flags = pkt.reliable
                    ? ENET_PACKET_FLAG_RELIABLE
                    : (pkt.unsequenced ? ENET_PACKET_FLAG_UNSEQUENCED : ENET_PACKET_FLAG_NONE);
                ENetPacket* ep = enet_packet_create(pkt.payload.data(), pkt.payload.size(), flags);
                if (ep) {
                    if (enet_peer_send(peer, pkt.channel, ep) != 0) {
                        enet_packet_destroy(ep);
                    }
                }
            }
        }

        ENetEvent event{};
        int res = enet_host_service(client, &event, 5);
        if (res < 0) {
            pushEvent(EnetEvent{EnetEventType::Error, 0, 0, {}, "enet_host_service error"});
            break;
        }
        while (res > 0) {
            switch (event.type) {
                case ENET_EVENT_TYPE_CONNECT:
                    if (event.peer) {
                        enet_peer_timeout(event.peer, 32, 3000, 10000);
                    }
                    connected_.store(true, std::memory_order_release);
                    rttMs_.store(event.peer ? event.peer->roundTripTime : 0, std::memory_order_relaxed);
                    pushEvent(EnetEvent{EnetEventType::Connected, 0, event.data, {}, {}});
                    break;

                case ENET_EVENT_TYPE_RECEIVE:
                    if (event.packet) {
                        std::vector<uint8_t> bytes(event.packet->data, event.packet->data + event.packet->dataLength);
                        enet_packet_destroy(event.packet);
                        if (event.peer) {
                            rttMs_.store(event.peer->roundTripTime, std::memory_order_relaxed);
                        }
                        pushEvent(EnetEvent{EnetEventType::PacketReceived, event.channelID, 0, std::move(bytes), {}});
                    }
                    break;

                case ENET_EVENT_TYPE_DISCONNECT:
                    connected_.store(false, std::memory_order_release);
                    pushEvent(EnetEvent{EnetEventType::Disconnected, 0, event.data, {}, {}});
                    stopRequested_.store(true, std::memory_order_release);
                    break;

                case ENET_EVENT_TYPE_DISCONNECT_TIMEOUT:
                    connected_.store(false, std::memory_order_release);
                    pushEvent(EnetEvent{EnetEventType::Disconnected, 0, event.data, {}, "Connection timed out"});
                    stopRequested_.store(true, std::memory_order_release);
                    break;

                default:
                    break;
            }
            if (stopRequested_.load(std::memory_order_acquire)) {
                break;
            }
            res = enet_host_check_events(client, &event);
        }
    }

    if (connected_.load(std::memory_order_acquire)) {
        enet_peer_disconnect_now(peer, 0);
        enet_host_flush(client);
    } else {
        enet_peer_reset(peer);
    }

    connected_.store(false, std::memory_order_release);
    enet_host_destroy(client);
    releaseEnet();
    running_.store(false, std::memory_order_release);
}

}  // namespace xc::core
