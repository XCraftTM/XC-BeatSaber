#pragma once

#include <algorithm>
#include <array>
#include <cmath>

namespace xc::voice {

// +6 dB at unity volume, with headroom for simultaneous callers.
inline float playbackBoost(int active) noexcept {
    return 2.f / std::sqrt(static_cast<float>(std::max(1, active)));
}

inline float softClip(float x) noexcept {
    // Unity gain within [-0.8, 0.8] with C1-continuous tanh saturation bounded strictly in (-1, 1).
    if (x > 0.8f) {
        return 0.8f + 0.2f * std::tanh((x - 0.8f) * 5.0f);
    }
    if (x < -0.8f) {
        return -0.8f + 0.2f * std::tanh((x + 0.8f) * 5.0f);
    }
    return x;
}

// Mirrors PC VoiceCleanup. All work stays on the voice worker, outside AAudio callbacks.
class VoiceCleanup {
    static constexpr int Frame = 960;
    static constexpr int Capacity = 16 * Frame;
    std::array<float, Capacity + Frame> _samples{};
    std::array<float, Frame> _low{}, _high{};
    std::array<float, 3> _floor{0.001f, 0.001f, 0.001f};
    std::array<float, 3> _gain{1.f, 1.f, 1.f};
    float _dc = 0, _bass = 0, _speech = 0;
    int _next = 0, _count = 0;

public:
    void reset() noexcept {
        _next = _count = 0;
        _dc = _bass = _speech = 0;
        _floor.fill(0.001f);
        _gain.fill(1.f);
    }

    void addPlayback(const float* samples, float gain = 1.f) noexcept {
        for (int i = 0; i < Frame; i++) {
            _samples[_next + i] = samples[i] * gain;
        }

        // Mirror the first frame so even a window crossing the wrap is contiguous.
        if (_next == 0) {
            std::copy_n(_samples.data(), Frame, _samples.data() + Capacity);
        }

        _next = (_next + Frame) % Capacity;
        _count = std::min(Capacity, _count + Frame);
    }

private:
    // Search for a delayed, scaled copy of the playback signal.
    void suppress(float* mic) noexcept {
        if (_count < Frame) return;
        float best = 0.0f;
        int offset = 0;
        // Speech is band limited. Search at 8 kHz, then refine at full sample rate.
        for (int lag = 0; lag <= _count - Frame; lag += 6) {
            int start = (_next + Capacity - Frame - lag) % Capacity;
            float cross = 0.0f;
            float energy = 0.0f;
            for (int i = 0; i < Frame; i += 12) {
                float sample = _samples[start + i];
                cross += mic[i] * sample;
                energy += sample * sample;
            }

            float score = cross * cross / (energy + 0.00001f);
            if (score > best) {
                best = score;
                offset = lag;
            }
        }

        best = 0.0f;
        float scale = 0.0f;
        int match = 0;
        float power = 0.0f;
        for (int i = 0; i < Frame; i++) power += mic[i] * mic[i];
        for (int lag = std::max(0, offset - 5); lag <= std::min(_count - Frame, offset + 5); lag++) {
            int start = (_next + Capacity - Frame - lag) % Capacity;
            float cross = 0.0f;
            float energy = 0.0f;
            for (int i = 0; i < Frame; i++) {
                float sample = _samples[start + i];
                cross += mic[i] * sample;
                energy += sample * sample;
            }

            float score = cross * cross / ((energy + 0.0001f) * (power + 0.0001f));
            if (score > best) {
                best = score;
                match = start;
                scale = std::max(-1.5f, std::min(1.5f, cross / (energy + 0.0001f)));
            }
        }

        // Squared normalized correlation. Preserve double-talk at low confidence.
        if (best < 0.36f) return;
        float residual = best > 0.85f ? 0.3f : 1.0f;
        for (int i = 0; i < Frame; i++) mic[i] = (mic[i] - scale * _samples[match + i]) * residual;
    }

public:
    void process(float* mic, bool recentPlayback) noexcept {
        if (recentPlayback) suppress(mic);
        for (int i = 0; i < Frame; i++) {
            // One-pole crossovers at approximately 90, 350 and 4000 Hz.
            _dc += 0.0117f * (mic[i] - _dc);
            float clean = mic[i] - _dc;
            _bass += 0.0448f * (clean - _bass);
            _speech += 0.408f * (clean - _speech);
            _low[i] = _bass;
            mic[i] = _speech - _bass;
            _high[i] = clean - _speech;
        }

        reduce(_low.data(), 0);
        reduce(mic, 1);
        reduce(_high.data(), 2);
        for (int i = 0; i < Frame; i++) mic[i] += _low[i] + _high[i];
    }

private:
    void reduce(float* band, int index) noexcept {
        float sum = 0.0f;
        for (int i = 0; i < Frame; i++) sum += band[i] * band[i];
        float rms = std::sqrt(sum / Frame);
        // Follow quiet frames quickly. Bound upward tracking so continuous speech survives.
        float floor = _floor[index];
        floor += (rms < floor ? 0.18f : 0.025f) * (std::min(0.012f, rms) - floor);
        _floor[index] = std::max(0.0003f, floor);
        float target = std::max(0.12f, std::min(1.0f, (rms / _floor[index] - 1.15f) * 0.65f));
        float gain = _gain[index];
        float end = gain + (target > gain ? 1.0f : 0.35f) * (target - gain);
        float step = (end - gain) / Frame;
        for (int i = 0; i < Frame; i++) {
            gain += step;
            band[i] *= gain;
        }
        _gain[index] = end;
    }
};

}  // namespace xc::voice
