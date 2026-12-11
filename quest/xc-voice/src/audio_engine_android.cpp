#ifdef __ANDROID__

#include "xc/voice/audio_engine.hpp"

#include <android/log.h>

#include <algorithm>
#include <array>
#include <cstring>

#include "xc/voice/opus_codec.hpp"

namespace xc::voice {
namespace {

constexpr const char* kLogTag = "XCVoice";

}  // namespace

AAudioEngine::AAudioEngine() noexcept = default;

AAudioEngine::~AAudioEngine() noexcept {
    stop();
}

bool AAudioEngine::start() noexcept {
    try {
        std::lock_guard<std::mutex> lock(lifecycleMutex_);
        closeStreamsLocked();

        inputRing_.reset();
        outputRing_.reset();
        capturePermissionError_.store(false, std::memory_order_release);
        restartRequested_.store(false, std::memory_order_release);

        const bool outputOk = openAndStartOutputStreamLocked();
        if (!outputOk) {
            closeStreamsLocked();
            return false;
        }

        // Open capture stream; missing RECORD_AUDIO permission must NOT fail playback!
        const bool inputOk = openAndStartInputStreamLocked();
        if (!inputOk) {
            capturePermissionError_.store(true, std::memory_order_release);
            capturing_.store(false, std::memory_order_release);
            __android_log_print(
                ANDROID_LOG_WARN,
                kLogTag,
                "AAudio input stream unavailable (mic permission missing or device busy); playback remains active.");
        }

        running_.store(true, std::memory_order_release);
        return true;
    } catch (...) {
        return false;
    }
}

void AAudioEngine::stop() noexcept {
    try {
        std::lock_guard<std::mutex> lock(lifecycleMutex_);
        closeStreamsLocked();
        inputRing_.reset();
        outputRing_.reset();
        restartRequested_.store(false, std::memory_order_release);
    } catch (...) {
    }
}

std::size_t AAudioEngine::readCapturedSamples(float* dst, std::size_t count) noexcept {
    return inputRing_.pop(dst, count);
}

std::size_t AAudioEngine::availableCapturedSamples() const noexcept {
    return inputRing_.size();
}

std::size_t AAudioEngine::writePlaybackSamples(const float* src, std::size_t count) noexcept {
    return outputRing_.push(src, count);
}

std::size_t AAudioEngine::availablePlaybackSpace() const noexcept {
    return outputRing_.freeSpace();
}

void AAudioEngine::clearBuffers() noexcept {
    inputRing_.clear();
    // Output ring consumer is the AAudio callback; only reset when stopped.
    if (!running_.load(std::memory_order_acquire)) {
        outputRing_.reset();
    }
}

bool AAudioEngine::openAndStartOutputStreamLocked() noexcept {
    AAudioStreamBuilder* builder = nullptr;
    aaudio_result_t res = AAudio_createStreamBuilder(&builder);
    if (res != AAUDIO_OK || !builder) {
        __android_log_print(ANDROID_LOG_ERROR, kLogTag, "AAudio_createStreamBuilder(out) failed: %d", res);
        return false;
    }

    AAudioStreamBuilder_setDirection(builder, AAUDIO_DIRECTION_OUTPUT);
    AAudioStreamBuilder_setSampleRate(builder, kSampleRate);
    AAudioStreamBuilder_setChannelCount(builder, kChannels);
    AAudioStreamBuilder_setFormat(builder, AAUDIO_FORMAT_PCM_FLOAT);
    AAudioStreamBuilder_setPerformanceMode(builder, AAUDIO_PERFORMANCE_MODE_LOW_LATENCY);
    AAudioStreamBuilder_setSharingMode(builder, AAUDIO_SHARING_MODE_SHARED);
    AAudioStreamBuilder_setUsage(builder, AAUDIO_USAGE_VOICE_COMMUNICATION);
    AAudioStreamBuilder_setContentType(builder, AAUDIO_CONTENT_TYPE_SPEECH);
    AAudioStreamBuilder_setDataCallback(builder, &AAudioEngine::onOutputData, this);
    AAudioStreamBuilder_setErrorCallback(builder, &AAudioEngine::onStreamError, this);

    AAudioStream* stream = nullptr;
    res = AAudioStreamBuilder_openStream(builder, &stream);
    AAudioStreamBuilder_delete(builder);

    if (res != AAUDIO_OK || !stream) {
        __android_log_print(ANDROID_LOG_ERROR, kLogTag, "AAudio openStream(out) failed: %d", res);
        return false;
    }

    const int32_t channels = std::max<int32_t>(1, AAudioStream_getChannelCount(stream));
    outputChannelCount_.store(channels, std::memory_order_release);

    res = AAudioStream_requestStart(stream);
    if (res != AAUDIO_OK) {
        __android_log_print(ANDROID_LOG_ERROR, kLogTag, "AAudio requestStart(out) failed: %d", res);
        AAudioStream_close(stream);
        return false;
    }

    outputStream_ = stream;
    playing_.store(true, std::memory_order_release);
    return true;
}

bool AAudioEngine::openAndStartInputStreamLocked() noexcept {
    AAudioStreamBuilder* builder = nullptr;
    aaudio_result_t res = AAudio_createStreamBuilder(&builder);
    if (res != AAUDIO_OK || !builder) {
        return false;
    }

    AAudioStreamBuilder_setDirection(builder, AAUDIO_DIRECTION_INPUT);
    AAudioStreamBuilder_setSampleRate(builder, kSampleRate);
    AAudioStreamBuilder_setChannelCount(builder, kChannels);
    AAudioStreamBuilder_setFormat(builder, AAUDIO_FORMAT_PCM_FLOAT);
    AAudioStreamBuilder_setPerformanceMode(builder, AAUDIO_PERFORMANCE_MODE_LOW_LATENCY);
    AAudioStreamBuilder_setSharingMode(builder, AAUDIO_SHARING_MODE_SHARED);
    AAudioStreamBuilder_setInputPreset(builder, AAUDIO_INPUT_PRESET_VOICE_COMMUNICATION);
    AAudioStreamBuilder_setDataCallback(builder, &AAudioEngine::onInputData, this);
    AAudioStreamBuilder_setErrorCallback(builder, &AAudioEngine::onStreamError, this);

    AAudioStream* stream = nullptr;
    res = AAudioStreamBuilder_openStream(builder, &stream);
    AAudioStreamBuilder_delete(builder);

    if (res != AAUDIO_OK || !stream) {
        return false;
    }

    const int32_t channels = std::max<int32_t>(1, AAudioStream_getChannelCount(stream));
    inputChannelCount_.store(channels, std::memory_order_release);

    res = AAudioStream_requestStart(stream);
    if (res != AAUDIO_OK) {
        AAudioStream_close(stream);
        return false;
    }

    inputStream_ = stream;
    capturing_.store(true, std::memory_order_release);
    return true;
}

void AAudioEngine::closeStreamsLocked() noexcept {
    running_.store(false, std::memory_order_release);
    capturing_.store(false, std::memory_order_release);
    playing_.store(false, std::memory_order_release);

    if (inputStream_) {
        AAudioStream_requestStop(inputStream_);
        AAudioStream_close(inputStream_);
        inputStream_ = nullptr;
    }
    if (outputStream_) {
        AAudioStream_requestStop(outputStream_);
        AAudioStream_close(outputStream_);
        outputStream_ = nullptr;
    }
}

// REAL-TIME AUDIO CALLBACK: ZERO heap allocations, ZERO mutex locks, ZERO logging, ZERO exceptions!
aaudio_data_callback_result_t AAudioEngine::onInputData(AAudioStream* /*stream*/,
                                                        void* userData,
                                                        void* audioData,
                                                        int32_t numFrames) noexcept {
    if (!userData || !audioData || numFrames <= 0) {
        return AAUDIO_CALLBACK_RESULT_CONTINUE;
    }

    auto* self = static_cast<AAudioEngine*>(userData);
    const auto* src = static_cast<const float*>(audioData);
    const int32_t channels = self->inputChannelCount_.load(std::memory_order_relaxed);
    const std::size_t frameCount = static_cast<std::size_t>(numFrames);

    if (channels <= 1) {
        (void)self->inputRing_.push(src, frameCount);
    } else {
        // Stack-only downmix chunk (zero heap allocation).
        std::array<float, 256> monoChunk{};
        const float invChannels = 1.0f / static_cast<float>(channels);
        std::size_t processed = 0;
        while (processed < frameCount) {
            const std::size_t batch = std::min<std::size_t>(monoChunk.size(), frameCount - processed);
            for (std::size_t i = 0; i < batch; ++i) {
                float sum = 0.0f;
                const std::size_t base = (processed + i) * static_cast<std::size_t>(channels);
                for (int32_t ch = 0; ch < channels; ++ch) {
                    sum += src[base + static_cast<std::size_t>(ch)];
                }
                monoChunk[i] = sum * invChannels;
            }
            (void)self->inputRing_.push(monoChunk.data(), batch);
            processed += batch;
        }
    }

    return AAUDIO_CALLBACK_RESULT_CONTINUE;
}

// REAL-TIME AUDIO CALLBACK: ZERO heap allocations, ZERO mutex locks, ZERO logging, ZERO exceptions!
aaudio_data_callback_result_t AAudioEngine::onOutputData(AAudioStream* /*stream*/,
                                                         void* userData,
                                                         void* audioData,
                                                         int32_t numFrames) noexcept {
    if (!userData || !audioData || numFrames <= 0) {
        return AAUDIO_CALLBACK_RESULT_CONTINUE;
    }

    auto* self = static_cast<AAudioEngine*>(userData);
    auto* dst = static_cast<float*>(audioData);
    const int32_t channels = self->outputChannelCount_.load(std::memory_order_relaxed);
    const std::size_t frameCount = static_cast<std::size_t>(numFrames);

    if (channels <= 1) {
        const std::size_t got = self->outputRing_.pop(dst, frameCount);
        if (got < frameCount) {
            std::memset(dst + got, 0, (frameCount - got) * sizeof(float));
        }
    } else {
        // Stack-only mono-to-multichannel fanout (zero heap allocation).
        std::array<float, 256> monoChunk{};
        std::size_t processed = 0;
        while (processed < frameCount) {
            const std::size_t batch = std::min<std::size_t>(monoChunk.size(), frameCount - processed);
            const std::size_t got = self->outputRing_.pop(monoChunk.data(), batch);
            if (got < batch) {
                std::memset(monoChunk.data() + got, 0, (batch - got) * sizeof(float));
            }
            for (std::size_t i = 0; i < batch; ++i) {
                const float sample = monoChunk[i];
                const std::size_t base = (processed + i) * static_cast<std::size_t>(channels);
                for (int32_t ch = 0; ch < channels; ++ch) {
                    dst[base + static_cast<std::size_t>(ch)] = sample;
                }
            }
            processed += batch;
        }
    }

    return AAUDIO_CALLBACK_RESULT_CONTINUE;
}

// REAL-TIME ERROR CALLBACK: ZERO locks, ZERO logging, ZERO stream closing!
// Signals worker thread atomically to reopen streams cleanly off the audio thread.
void AAudioEngine::onStreamError(AAudioStream* /*stream*/, void* userData, aaudio_result_t /*error*/) noexcept {
    if (!userData) {
        return;
    }
    auto* self = static_cast<AAudioEngine*>(userData);
    self->restartRequested_.store(true, std::memory_order_release);
}

std::unique_ptr<IAudioEngine> createPlatformAudioEngine() noexcept {
    try {
        return std::make_unique<AAudioEngine>();
    } catch (...) {
        return nullptr;
    }
}

}  // namespace xc::voice

#endif  // __ANDROID__
