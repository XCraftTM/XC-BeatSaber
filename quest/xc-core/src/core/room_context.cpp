#include "xc/core/room_context.hpp"

#include <algorithm>

namespace xc::core {

RoomContextState RoomContext::snapshot() const noexcept {
    try {
        std::lock_guard<std::mutex> lock(mutex_);
        return state_;
    } catch (...) {
        return {};
    }
}

void RoomContext::setRoom(std::string roomCode, std::string voiceToken, std::string serverUrl) noexcept {
    RoomContextState snap;
    try {
        std::lock_guard<std::mutex> lock(mutex_);
        state_.inRoom = !roomCode.empty();
        state_.roomCode = std::move(roomCode);
        state_.voiceToken = std::move(voiceToken);
        state_.serverUrl = std::move(serverUrl);
        snap = state_;
    } catch (...) {
        return;
    }
    notifyListeners(snap);
}

void RoomContext::clearRoom() noexcept {
    RoomContextState snap;
    try {
        std::lock_guard<std::mutex> lock(mutex_);
        if (!state_.inRoom && state_.roomCode.empty() && state_.voiceToken.empty()) {
            return;
        }
        state_ = {};
        snap = state_;
    } catch (...) {
        return;
    }
    notifyListeners(snap);
}

uint64_t RoomContext::addListener(Listener listener) noexcept {
    if (!listener) {
        return 0;
    }
    try {
        std::lock_guard<std::mutex> lock(mutex_);
        uint64_t handle = nextHandle_++;
        listeners_.emplace_back(handle, std::move(listener));
        return handle;
    } catch (...) {
        return 0;
    }
}

void RoomContext::removeListener(uint64_t handle) noexcept {
    if (handle == 0) {
        return;
    }
    try {
        std::lock_guard<std::mutex> lock(mutex_);
        listeners_.erase(
            std::remove_if(listeners_.begin(), listeners_.end(),
                           [handle](const auto& pair) { return pair.first == handle; }),
            listeners_.end());
    } catch (...) {
    }
}

void RoomContext::notifyListeners(const RoomContextState& snap) noexcept {
    std::vector<Listener> copy;
    try {
        std::lock_guard<std::mutex> lock(mutex_);
        copy.reserve(listeners_.size());
        for (const auto& [_, fn] : listeners_) {
            if (fn) copy.push_back(fn);
        }
    } catch (...) {
        return;
    }
    for (const auto& fn : copy) {
        try {
            fn(snap);
        } catch (...) {
        }
    }
}

}  // namespace xc::core
