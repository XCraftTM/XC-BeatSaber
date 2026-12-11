#pragma once

#include <cstddef>
#include <deque>
#include <functional>
#include <mutex>

#include "xc/core/api.hpp"

namespace xc::core {

/// Thread-safe bounded queue for marshalling work from pure-C++ background threads
/// (ENet, HTTP, audio) onto the Unity main thread. Never throws.
class XC_CORE_API MainThreadQueue {
public:
    static constexpr std::size_t kMaxPendingItems = 2048;

    using ErrorHandler = std::function<void(const char* what)>;

    /// Enqueues a task for main-thread execution. Drops oldest if full to bound RAM.
    bool enqueue(std::function<void()> fn) noexcept;

    /// Executes up to maxPerFrame queued tasks on the calling (Unity main) thread.
    /// Catches all C++ exceptions so nothing unwinds across IL2CPP.
    std::size_t drain(std::size_t maxPerFrame = 64, const ErrorHandler& onError = nullptr) noexcept;

    /// Discards all pending tasks (e.g. on shutdown).
    void clear() noexcept;

    std::size_t size() const noexcept;

private:
    mutable std::mutex mutex_;
    std::deque<std::function<void()>> queue_;
};

}  // namespace xc::core
