#pragma once

#include <cstddef>
#include <cstdint>
#include <deque>

#include "xc/protocol/result.hpp"

namespace xc::protocol {

class ClockSyncEstimator {
public:
    static constexpr size_t kDefaultWindowSize = 16;
    static constexpr size_t kMinSamplesForSync = 5;

    explicit ClockSyncEstimator(size_t windowSize = kDefaultWindowSize) noexcept;

    [[nodiscard]] static Result<ClockSyncEstimator> Create(size_t windowSize);

    [[nodiscard]] size_t SampleCount() const noexcept { return samples_.size(); }
    [[nodiscard]] bool IsSynchronized() const noexcept { return samples_.size() >= kMinSamplesForSync; }
    [[nodiscard]] int64_t OffsetMs() const noexcept { return offsetMs_; }
    [[nodiscard]] int64_t RoundTripMs() const noexcept { return roundTripMs_; }
    [[nodiscard]] int64_t SpreadMs() const noexcept { return spreadMs_; }

    bool AddSample(int64_t clientSendMs, int64_t serverTimeMs, int64_t clientReceiveMs);

    [[nodiscard]] int64_t ToServerTimeMs(int64_t localTimeMs) const noexcept { return localTimeMs + offsetMs_; }
    [[nodiscard]] int64_t ToLocalTimeMs(int64_t serverTimeMs) const noexcept { return serverTimeMs - offsetMs_; }

    void Reset() noexcept;

private:
    struct ClockSample {
        int64_t offsetMs = 0;
        int64_t roundTripMs = 0;
    };

    void Recalculate();

    size_t windowSize_ = kDefaultWindowSize;
    std::deque<ClockSample> samples_;
    int64_t offsetMs_ = 0;
    int64_t roundTripMs_ = 0;
    int64_t spreadMs_ = 0;
};

}  // namespace xc::protocol
