#pragma once

#include <array>
#include <atomic>
#include <cstddef>
#include <cstring>

namespace xc::voice {

/// Lock-free Single-Producer Single-Consumer (SPSC) ring buffer for float PCM samples.
/// Real-time audio callback safe: zero heap allocations, zero mutexes, zero exceptions.
template <std::size_t CapacityPow2>
class FloatRingBuffer {
public:
    static_assert(CapacityPow2 >= 2 && (CapacityPow2 & (CapacityPow2 - 1)) == 0,
                  "FloatRingBuffer capacity must be a power of two >= 2");

    static constexpr std::size_t kCapacity = CapacityPow2;
    static constexpr std::size_t kMask = CapacityPow2 - 1;

    FloatRingBuffer() noexcept = default;

    FloatRingBuffer(const FloatRingBuffer&) = delete;
    FloatRingBuffer& operator=(const FloatRingBuffer&) = delete;

    /// Producer-side: appends up to `count` samples. Returns the number of samples actually written.
    std::size_t push(const float* src, std::size_t count) noexcept {
        if (!src || count == 0) {
            return 0;
        }

        const std::size_t tail = tail_.load(std::memory_order_relaxed);
        const std::size_t head = head_.load(std::memory_order_acquire);
        const std::size_t used = tail - head;
        const std::size_t free = (used >= kCapacity) ? 0 : (kCapacity - used);
        const std::size_t toWrite = (count < free) ? count : free;
        if (toWrite == 0) {
            return 0;
        }

        const std::size_t startIdx = tail & kMask;
        const std::size_t firstPart = (toWrite <= kCapacity - startIdx) ? toWrite : (kCapacity - startIdx);
        std::memcpy(buffer_.data() + startIdx, src, firstPart * sizeof(float));

        const std::size_t secondPart = toWrite - firstPart;
        if (secondPart > 0) {
            std::memcpy(buffer_.data(), src + firstPart, secondPart * sizeof(float));
        }

        tail_.store(tail + toWrite, std::memory_order_release);
        return toWrite;
    }

    /// Consumer-side: reads up to `count` samples into `dst`. Returns the number of samples actually read.
    std::size_t pop(float* dst, std::size_t count) noexcept {
        if (!dst || count == 0) {
            return 0;
        }

        const std::size_t head = head_.load(std::memory_order_relaxed);
        const std::size_t tail = tail_.load(std::memory_order_acquire);
        const std::size_t avail = tail - head;
        const std::size_t toRead = (count < avail) ? count : avail;
        if (toRead == 0) {
            return 0;
        }

        const std::size_t startIdx = head & kMask;
        const std::size_t firstPart = (toRead <= kCapacity - startIdx) ? toRead : (kCapacity - startIdx);
        std::memcpy(dst, buffer_.data() + startIdx, firstPart * sizeof(float));

        const std::size_t secondPart = toRead - firstPart;
        if (secondPart > 0) {
            std::memcpy(dst + firstPart, buffer_.data(), secondPart * sizeof(float));
        }

        head_.store(head + toRead, std::memory_order_release);
        return toRead;
    }

    /// Consumer-side: discards up to `count` oldest samples. Returns the number discarded.
    std::size_t skip(std::size_t count) noexcept {
        if (count == 0) {
            return 0;
        }
        const std::size_t head = head_.load(std::memory_order_relaxed);
        const std::size_t tail = tail_.load(std::memory_order_acquire);
        const std::size_t avail = tail - head;
        const std::size_t toSkip = (count < avail) ? count : avail;
        if (toSkip > 0) {
            head_.store(head + toSkip, std::memory_order_release);
        }
        return toSkip;
    }

    /// Consumer-side safe clear: drops all currently buffered samples.
    void clear() noexcept {
        const std::size_t tail = tail_.load(std::memory_order_acquire);
        head_.store(tail, std::memory_order_release);
    }

    /// Resets indices to zero. Only call when both producer and consumer are stopped.
    void reset() noexcept {
        head_.store(0, std::memory_order_relaxed);
        tail_.store(0, std::memory_order_relaxed);
    }

    /// Approximate number of readable samples.
    [[nodiscard]] std::size_t size() const noexcept {
        const std::size_t tail = tail_.load(std::memory_order_acquire);
        const std::size_t head = head_.load(std::memory_order_acquire);
        return tail - head;
    }

    /// Approximate number of writable sample slots.
    [[nodiscard]] std::size_t freeSpace() const noexcept {
        const std::size_t used = size();
        return (used >= kCapacity) ? 0 : (kCapacity - used);
    }

    [[nodiscard]] constexpr std::size_t capacity() const noexcept { return kCapacity; }
    [[nodiscard]] bool empty() const noexcept { return size() == 0; }
    [[nodiscard]] bool full() const noexcept { return size() >= kCapacity; }

private:
    alignas(64) std::atomic<std::size_t> head_{0};
    alignas(64) std::atomic<std::size_t> tail_{0};
    alignas(64) std::array<float, kCapacity> buffer_{};
};

}  // namespace xc::voice
