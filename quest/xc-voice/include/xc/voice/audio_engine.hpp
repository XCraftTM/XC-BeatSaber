#pragma once

#include <atomic>
#include <cstddef>
#include <cstdint>
#include <memory>
#include <mutex>

#include "xc/voice/ring_buffer.hpp"

#ifdef __ANDROID__
#include <aaudio/AAudio.h>
#endif

namespace xc::voice {

/// Lock-free SPSC ring buffer capacity (power of 2, ~341 ms at 48 kHz mono).
inline constexpr std::size_t kAudioRingBufferCapacity = 16384;
using AudioRingBuffer = FloatRingBuffer<kAudioRingBufferCapacity>;

/// Abstract full-duplex 48 kHz mono float audio engine.
/// Real-time callbacks MUST remain lock-free, allocation-free, log-free, and noexcept.
class IAudioEngine {
public:
    virtual ~IAudioEngine() noexcept = default;

    /// Opens and starts audio streams.
    /// Missing mic permission MUST NOT fail playback: sets capturePermissionError() = true and keeps playback running.
    virtual bool start() noexcept = 0;

    /// Stops and closes all audio streams cleanly before returning.
    virtual void stop() noexcept = 0;

    [[nodiscard]] virtual bool isRunning() const noexcept = 0;
    [[nodiscard]] virtual bool isCapturing() const noexcept = 0;
    [[nodiscard]] virtual bool isPlaying() const noexcept = 0;
    [[nodiscard]] virtual bool capturePermissionError() const noexcept = 0;

    /// True if the audio backend detected a device disconnect / error and needs restart on the worker thread.
    [[nodiscard]] virtual bool needsRestart() const noexcept { return false; }

    /// Worker thread (consumer): reads captured mono 48 kHz samples from the input ring buffer.
    virtual std::size_t readCapturedSamples(float* dst, std::size_t count) noexcept = 0;
    [[nodiscard]] virtual std::size_t availableCapturedSamples() const noexcept = 0;

    /// Worker thread (producer): writes mixed mono 48 kHz playback samples to the output ring buffer.
    virtual std::size_t writePlaybackSamples(const float* src, std::size_t count) noexcept = 0;
    [[nodiscard]] virtual std::size_t availablePlaybackSpace() const noexcept = 0;

    /// Drops buffered capture and playback samples.
    virtual void clearBuffers() noexcept = 0;
};

#ifdef __ANDROID__

/// Native Android API 29+ AAudio low-latency full-duplex engine.
/// Real-time callbacks (`onInputData`, `onOutputData`, `onStreamError`) perform ZERO heap allocations,
/// ZERO mutex locks, ZERO logging, and ZERO exceptions.
class AAudioEngine final : public IAudioEngine {
public:
    AAudioEngine() noexcept;
    ~AAudioEngine() noexcept override;

    AAudioEngine(const AAudioEngine&) = delete;
    AAudioEngine& operator=(const AAudioEngine&) = delete;

    bool start() noexcept override;
    void stop() noexcept override;

    [[nodiscard]] bool isRunning() const noexcept override { return running_.load(std::memory_order_acquire); }
    [[nodiscard]] bool isCapturing() const noexcept override { return capturing_.load(std::memory_order_acquire); }
    [[nodiscard]] bool isPlaying() const noexcept override { return playing_.load(std::memory_order_acquire); }
    [[nodiscard]] bool capturePermissionError() const noexcept override {
        return capturePermissionError_.load(std::memory_order_acquire);
    }
    [[nodiscard]] bool needsRestart() const noexcept override {
        return restartRequested_.load(std::memory_order_acquire);
    }

    std::size_t readCapturedSamples(float* dst, std::size_t count) noexcept override;
    [[nodiscard]] std::size_t availableCapturedSamples() const noexcept override;

    std::size_t writePlaybackSamples(const float* src, std::size_t count) noexcept override;
    [[nodiscard]] std::size_t availablePlaybackSpace() const noexcept override;

    void clearBuffers() noexcept override;

private:
    static aaudio_data_callback_result_t onInputData(AAudioStream* stream,
                                                     void* userData,
                                                     void* audioData,
                                                     int32_t numFrames) noexcept;
    static aaudio_data_callback_result_t onOutputData(AAudioStream* stream,
                                                      void* userData,
                                                      void* audioData,
                                                      int32_t numFrames) noexcept;
    static void onStreamError(AAudioStream* stream, void* userData, aaudio_result_t error) noexcept;

    bool openAndStartOutputStreamLocked() noexcept;
    bool openAndStartInputStreamLocked() noexcept;
    void closeStreamsLocked() noexcept;

    // Ring buffers declared before stream pointers so they strictly outlive any stream teardown.
    AudioRingBuffer inputRing_;
    AudioRingBuffer outputRing_;

    mutable std::mutex lifecycleMutex_;
    AAudioStream* inputStream_ = nullptr;
    AAudioStream* outputStream_ = nullptr;

    std::atomic<int32_t> inputChannelCount_{1};
    std::atomic<int32_t> outputChannelCount_{1};
    std::atomic<bool> running_{false};
    std::atomic<bool> capturing_{false};
    std::atomic<bool> playing_{false};
    std::atomic<bool> capturePermissionError_{false};
    std::atomic<bool> restartRequested_{false};
};

#else

/// Non-Android stub/mock audio engine for native Linux unit & E2E testing.
/// Supports direct PCM injection into the capture ring buffer and reading mixed output PCM.
class StubAudioEngine final : public IAudioEngine {
public:
    StubAudioEngine() noexcept = default;
    ~StubAudioEngine() noexcept override;

    StubAudioEngine(const StubAudioEngine&) = delete;
    StubAudioEngine& operator=(const StubAudioEngine&) = delete;

    bool start() noexcept override;
    void stop() noexcept override;

    [[nodiscard]] bool isRunning() const noexcept override { return running_.load(std::memory_order_acquire); }
    [[nodiscard]] bool isCapturing() const noexcept override { return capturing_.load(std::memory_order_acquire); }
    [[nodiscard]] bool isPlaying() const noexcept override { return playing_.load(std::memory_order_acquire); }
    [[nodiscard]] bool capturePermissionError() const noexcept override {
        return capturePermissionError_.load(std::memory_order_acquire);
    }
    [[nodiscard]] bool needsRestart() const noexcept override {
        return restartRequested_.load(std::memory_order_acquire);
    }

    std::size_t readCapturedSamples(float* dst, std::size_t count) noexcept override;
    [[nodiscard]] std::size_t availableCapturedSamples() const noexcept override;

    std::size_t writePlaybackSamples(const float* src, std::size_t count) noexcept override;
    [[nodiscard]] std::size_t availablePlaybackSpace() const noexcept override;

    void clearBuffers() noexcept override;

    // --- Test / Mock helpers ---
    std::size_t injectCapturedSamples(const float* src, std::size_t count) noexcept;
    std::size_t readPlaybackSamples(float* dst, std::size_t count) noexcept;
    [[nodiscard]] std::size_t availablePlaybackSamples() const noexcept;

    void setSimulatePermissionDenied(bool denied) noexcept {
        simulatePermissionDenied_.store(denied, std::memory_order_release);
    }
    void setLoopback(bool enabled) noexcept { loopback_.store(enabled, std::memory_order_release); }
    void triggerSimulatedDisconnect() noexcept { restartRequested_.store(true, std::memory_order_release); }

private:
    AudioRingBuffer inputRing_;
    AudioRingBuffer outputRing_;

    std::atomic<bool> running_{false};
    std::atomic<bool> capturing_{false};
    std::atomic<bool> playing_{false};
    std::atomic<bool> capturePermissionError_{false};
    std::atomic<bool> simulatePermissionDenied_{false};
    std::atomic<bool> loopback_{false};
    std::atomic<bool> restartRequested_{false};
};

using MockAudioEngine = StubAudioEngine;

#endif

/// Creates the platform default audio engine (`AAudioEngine` on Android, `StubAudioEngine` elsewhere).
[[nodiscard]] std::unique_ptr<IAudioEngine> createPlatformAudioEngine() noexcept;

}  // namespace xc::voice
