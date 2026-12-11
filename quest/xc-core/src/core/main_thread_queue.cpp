#include "xc/core/main_thread_queue.hpp"

#include <exception>
#include <vector>

namespace xc::core {

bool MainThreadQueue::enqueue(std::function<void()> fn) noexcept {
    if (!fn) {
        return false;
    }
    try {
        std::lock_guard<std::mutex> lock(mutex_);
        if (queue_.size() >= kMaxPendingItems) {
            queue_.pop_front();
        }
        queue_.push_back(std::move(fn));
        return true;
    } catch (...) {
        return false;
    }
}

std::size_t MainThreadQueue::drain(std::size_t maxPerFrame, const ErrorHandler& onError) noexcept {
    std::vector<std::function<void()>> batch;
    try {
        std::lock_guard<std::mutex> lock(mutex_);
        if (queue_.empty()) {
            return 0;
        }
        std::size_t count = (maxPerFrame == 0 || maxPerFrame > queue_.size()) ? queue_.size() : maxPerFrame;
        batch.reserve(count);
        for (std::size_t i = 0; i < count; ++i) {
            batch.push_back(std::move(queue_.front()));
            queue_.pop_front();
        }
    } catch (...) {
        return 0;
    }

    std::size_t executed = 0;
    for (auto& fn : batch) {
        try {
            if (fn) {
                fn();
                ++executed;
            }
        } catch (const std::exception& e) {
            if (onError) {
                try { onError(e.what()); } catch (...) {}
            }
        } catch (...) {
            if (onError) {
                try { onError("Unknown C++ exception in MainThreadQueue task"); } catch (...) {}
            }
        }
    }
    return executed;
}

void MainThreadQueue::clear() noexcept {
    try {
        std::lock_guard<std::mutex> lock(mutex_);
        queue_.clear();
    } catch (...) {
    }
}

std::size_t MainThreadQueue::size() const noexcept {
    try {
        std::lock_guard<std::mutex> lock(mutex_);
        return queue_.size();
    } catch (...) {
        return 0;
    }
}

}  // namespace xc::core
