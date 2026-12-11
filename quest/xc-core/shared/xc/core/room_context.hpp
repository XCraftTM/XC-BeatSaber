#pragma once

#include <cstdint>
#include <functional>
#include <mutex>
#include <string>
#include <vector>

#include "xc/core/api.hpp"

namespace xc::core {

struct XC_CORE_API RoomContextState {
    bool inRoom = false;
    std::string roomCode;
    std::string voiceToken;
    std::string serverUrl;
};

/// Decoupled bridge between XC.Multiplayer and XC.Voice (matches PC IXcRoomContext).
/// Modules never reference each other directly; Multiplayer writes here and Voice listens.
class XC_CORE_API RoomContext {
public:
    using Listener = std::function<void(const RoomContextState&)>;

    RoomContextState snapshot() const noexcept;

    void setRoom(std::string roomCode, std::string voiceToken, std::string serverUrl) noexcept;
    void clearRoom() noexcept;

    uint64_t addListener(Listener listener) noexcept;
    void removeListener(uint64_t handle) noexcept;

private:
    void notifyListeners(const RoomContextState& snap) noexcept;

    mutable std::mutex mutex_;
    RoomContextState state_;
    uint64_t nextHandle_ = 1;
    std::vector<std::pair<uint64_t, Listener>> listeners_;
};

}  // namespace xc::core
