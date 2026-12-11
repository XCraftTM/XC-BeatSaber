#pragma once

#include <cstddef>
#include <cstdint>
#include <span>
#include <vector>

struct OpusEncoder;
struct OpusDecoder;

namespace xc::voice {

/// Shared Opus audio format constants matching PC Concentus & XC.Protocol.
inline constexpr int kSampleRate = 48000;
inline constexpr int kChannels = 1;
inline constexpr int kFrameDurationMs = 20;
inline constexpr int kFrameSamples = kSampleRate * kFrameDurationMs / 1000;  // 960 samples
inline constexpr int kBitrate = 24000;
inline constexpr int kExpectedPacketLossPercent = 5;
inline constexpr int kEncoderComplexity = 5;
inline constexpr std::size_t kMaxEncodedFrameBytes = 512;

/// RAII wrapper around libopus OpusEncoder (48 kHz mono, 20 ms, 24 kbps VBR VOIP, in-band FEC).
class OpusEncoderWrapper {
public:
    OpusEncoderWrapper() noexcept;
    ~OpusEncoderWrapper() noexcept;

    OpusEncoderWrapper(const OpusEncoderWrapper&) = delete;
    OpusEncoderWrapper& operator=(const OpusEncoderWrapper&) = delete;

    OpusEncoderWrapper(OpusEncoderWrapper&& other) noexcept;
    OpusEncoderWrapper& operator=(OpusEncoderWrapper&& other) noexcept;

    [[nodiscard]] bool isValid() const noexcept { return encoder_ != nullptr; }

    /// Resets internal encoder state.
    void reset() noexcept;

    /// Encodes `sampleCount` mono float samples (must be `kFrameSamples`) into `outData`.
    /// Returns encoded byte count (> 0) on success, or <= 0 on error.
    [[nodiscard]] int encode(const float* pcmSamples,
                             int sampleCount,
                             uint8_t* outData,
                             std::size_t outCapacity) noexcept;

    /// Convenience helper encoding one 960-sample frame into `outFrame` (resized to exact encoded size).
    [[nodiscard]] bool encodeFrame(std::span<const float> pcmFrame, std::vector<uint8_t>& outFrame) noexcept;

private:
    ::OpusEncoder* encoder_ = nullptr;
};

/// RAII wrapper around libopus OpusDecoder (48 kHz mono, supports FEC and PLC).
class OpusDecoderWrapper {
public:
    OpusDecoderWrapper() noexcept;
    ~OpusDecoderWrapper() noexcept;

    OpusDecoderWrapper(const OpusDecoderWrapper&) = delete;
    OpusDecoderWrapper& operator=(const OpusDecoderWrapper&) = delete;

    OpusDecoderWrapper(OpusDecoderWrapper&& other) noexcept;
    OpusDecoderWrapper& operator=(OpusDecoderWrapper&& other) noexcept;

    [[nodiscard]] bool isValid() const noexcept { return decoder_ != nullptr; }

    /// Resets internal decoder state (e.g., after a long silence gap).
    void reset() noexcept;

    /// Decodes an Opus packet into `outPcm` (capacity at least `maxSamples`).
    /// Returns decoded sample count (> 0) on success, or <= 0 on error.
    [[nodiscard]] int decode(std::span<const uint8_t> opusFrame,
                             float* outPcm,
                             int maxSamples = kFrameSamples,
                             bool decodeFec = false) noexcept;

    /// Generates one Packet Loss Concealment (PLC) frame of `frameSamples` mono floats.
    /// Returns generated sample count (> 0) on success, or <= 0 on error.
    [[nodiscard]] int decodePlc(float* outPcm, int frameSamples = kFrameSamples) noexcept;

private:
    ::OpusDecoder* decoder_ = nullptr;
};

}  // namespace xc::voice
