#ifndef __ANDROID__

#include "xc/voice/audio_engine.hpp"

namespace xc::voice {

StubAudioEngine::~StubAudioEngine() noexcept {
    stop();
}

bool StubAudioEngine::start() noexcept {
    inputRing_.reset();
    outputRing_.reset();
    restartRequested_.store(false, std::memory_order_release);

    const bool permDenied = simulatePermissionDenied_.load(std::memory_order_acquire);
    capturePermissionError_.store(permDenied, std::memory_order_release);
    capturing_.store(!permDenied, std::memory_order_release);
    playing_.store(true, std::memory_order_release);
    running_.store(true, std::memory_order_release);
    return true;
}

void StubAudioEngine::stop() noexcept {
    running_.store(false, std::memory_order_release);
    capturing_.store(false, std::memory_order_release);
    playing_.store(false, std::memory_order_release);
    restartRequested_.store(false, std::memory_order_release);
    inputRing_.reset();
    outputRing_.reset();
}

std::size_t StubAudioEngine::readCapturedSamples(float* dst, std::size_t count) noexcept {
    if (!capturing_.load(std::memory_order_acquire)) {
        return 0;
    }
    return inputRing_.pop(dst, count);
}

std::size_t StubAudioEngine::availableCapturedSamples() const noexcept {
    if (!capturing_.load(std::memory_order_acquire)) {
        return 0;
    }
    return inputRing_.size();
}

std::size_t StubAudioEngine::writePlaybackSamples(const float* src, std::size_t count) noexcept {
    if (!playing_.load(std::memory_order_acquire)) {
        return 0;
    }
    if (loopback_.load(std::memory_order_acquire) && capturing_.load(std::memory_order_acquire)) {
        (void)inputRing_.push(src, count);
    }
    return outputRing_.push(src, count);
}

std::size_t StubAudioEngine::availablePlaybackSpace() const noexcept {
    return outputRing_.freeSpace();
}

void StubAudioEngine::clearBuffers() noexcept {
    inputRing_.clear();
    outputRing_.clear();
}

std::size_t StubAudioEngine::injectCapturedSamples(const float* src, std::size_t count) noexcept {
    return inputRing_.push(src, count);
}

std::size_t StubAudioEngine::readPlaybackSamples(float* dst, std::size_t count) noexcept {
    return outputRing_.pop(dst, count);
}

std::size_t StubAudioEngine::availablePlaybackSamples() const noexcept {
    return outputRing_.size();
}

std::unique_ptr<IAudioEngine> createPlatformAudioEngine() noexcept {
    try {
        return std::make_unique<StubAudioEngine>();
    } catch (...) {
        return nullptr;
    }
}

}  // namespace xc::voice

#endif  // !__ANDROID__
