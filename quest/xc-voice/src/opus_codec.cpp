#include "xc/voice/opus_codec.hpp"

#include <opus.h>

#include <algorithm>
#include <utility>

namespace xc::voice {

OpusEncoderWrapper::OpusEncoderWrapper() noexcept {
    int err = OPUS_OK;
    encoder_ = opus_encoder_create(kSampleRate, kChannels, OPUS_APPLICATION_VOIP, &err);
    if (!encoder_ || err != OPUS_OK) {
        if (encoder_) {
            opus_encoder_destroy(encoder_);
            encoder_ = nullptr;
        }
        return;
    }

    (void)opus_encoder_ctl(encoder_, OPUS_SET_BITRATE(kBitrate));
    (void)opus_encoder_ctl(encoder_, OPUS_SET_VBR(1));
    (void)opus_encoder_ctl(encoder_, OPUS_SET_INBAND_FEC(1));
    (void)opus_encoder_ctl(encoder_, OPUS_SET_PACKET_LOSS_PERC(kExpectedPacketLossPercent));
    (void)opus_encoder_ctl(encoder_, OPUS_SET_SIGNAL(OPUS_SIGNAL_VOICE));
    (void)opus_encoder_ctl(encoder_, OPUS_SET_COMPLEXITY(kEncoderComplexity));
}

OpusEncoderWrapper::~OpusEncoderWrapper() noexcept {
    if (encoder_) {
        opus_encoder_destroy(encoder_);
        encoder_ = nullptr;
    }
}

OpusEncoderWrapper::OpusEncoderWrapper(OpusEncoderWrapper&& other) noexcept
    : encoder_(std::exchange(other.encoder_, nullptr)) {}

OpusEncoderWrapper& OpusEncoderWrapper::operator=(OpusEncoderWrapper&& other) noexcept {
    if (this != &other) {
        if (encoder_) {
            opus_encoder_destroy(encoder_);
        }
        encoder_ = std::exchange(other.encoder_, nullptr);
    }
    return *this;
}

void OpusEncoderWrapper::reset() noexcept {
    if (encoder_) {
        (void)opus_encoder_ctl(encoder_, OPUS_RESET_STATE);
    }
}

int OpusEncoderWrapper::encode(const float* pcmSamples,
                               int sampleCount,
                               uint8_t* outData,
                               std::size_t outCapacity) noexcept {
    if (!encoder_ || !pcmSamples || !outData || sampleCount <= 0 || outCapacity == 0) {
        return -1;
    }
    const opus_int32 maxBytes = static_cast<opus_int32>(std::min<std::size_t>(outCapacity, kMaxEncodedFrameBytes));
    const opus_int32 encoded = opus_encode_float(
        encoder_,
        pcmSamples,
        sampleCount,
        outData,
        maxBytes);
    return static_cast<int>(encoded);
}

bool OpusEncoderWrapper::encodeFrame(std::span<const float> pcmFrame, std::vector<uint8_t>& outFrame) noexcept {
    if (!encoder_ || pcmFrame.size() < static_cast<std::size_t>(kFrameSamples)) {
        return false;
    }
    try {
        outFrame.resize(kMaxEncodedFrameBytes);
        const int encoded = encode(pcmFrame.data(), kFrameSamples, outFrame.data(), outFrame.size());
        if (encoded <= 0 || static_cast<std::size_t>(encoded) > kMaxEncodedFrameBytes) {
            outFrame.clear();
            return false;
        }
        outFrame.resize(static_cast<std::size_t>(encoded));
        return true;
    } catch (...) {
        outFrame.clear();
        return false;
    }
}

OpusDecoderWrapper::OpusDecoderWrapper() noexcept {
    int err = OPUS_OK;
    decoder_ = opus_decoder_create(kSampleRate, kChannels, &err);
    if (!decoder_ || err != OPUS_OK) {
        if (decoder_) {
            opus_decoder_destroy(decoder_);
            decoder_ = nullptr;
        }
    }
}

OpusDecoderWrapper::~OpusDecoderWrapper() noexcept {
    if (decoder_) {
        opus_decoder_destroy(decoder_);
        decoder_ = nullptr;
    }
}

OpusDecoderWrapper::OpusDecoderWrapper(OpusDecoderWrapper&& other) noexcept
    : decoder_(std::exchange(other.decoder_, nullptr)) {}

OpusDecoderWrapper& OpusDecoderWrapper::operator=(OpusDecoderWrapper&& other) noexcept {
    if (this != &other) {
        if (decoder_) {
            opus_decoder_destroy(decoder_);
        }
        decoder_ = std::exchange(other.decoder_, nullptr);
    }
    return *this;
}

void OpusDecoderWrapper::reset() noexcept {
    if (decoder_) {
        (void)opus_decoder_ctl(decoder_, OPUS_RESET_STATE);
    }
}

int OpusDecoderWrapper::decode(std::span<const uint8_t> opusFrame,
                               float* outPcm,
                               int maxSamples,
                               bool decodeFec) noexcept {
    if (!decoder_ || opusFrame.empty() || !outPcm || maxSamples <= 0) {
        return -1;
    }
    return opus_decode_float(
        decoder_,
        opusFrame.data(),
        static_cast<opus_int32>(opusFrame.size()),
        outPcm,
        maxSamples,
        decodeFec ? 1 : 0);
}

int OpusDecoderWrapper::decodePlc(float* outPcm, int frameSamples) noexcept {
    if (!decoder_ || !outPcm || frameSamples <= 0) {
        return -1;
    }
    return opus_decode_float(decoder_, nullptr, 0, outPcm, frameSamples, 0);
}

}  // namespace xc::voice
