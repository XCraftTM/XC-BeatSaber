#include "xc/protocol/clock_sync.hpp"

#include <algorithm>
#include <vector>

namespace xc::protocol {

ClockSyncEstimator::ClockSyncEstimator(size_t windowSize) noexcept
    : windowSize_(std::max(windowSize, kMinSamplesForSync)) {}

Result<ClockSyncEstimator> ClockSyncEstimator::Create(size_t windowSize) {
    if (windowSize < kMinSamplesForSync) {
        return Result<ClockSyncEstimator>::Error(
            "Window size must be at least " + std::to_string(kMinSamplesForSync) + ".");
    }
    return Result<ClockSyncEstimator>::Ok(ClockSyncEstimator(windowSize));
}

bool ClockSyncEstimator::AddSample(
    int64_t clientSendMs,
    int64_t serverTimeMs,
    int64_t clientReceiveMs) {
    const int64_t roundTripMs = clientReceiveMs - clientSendMs;
    if (roundTripMs < 0) {
        return false;
    }

    const int64_t offsetMs = serverTimeMs - (clientSendMs + roundTripMs / 2);
    samples_.push_back(ClockSample{offsetMs, roundTripMs});
    while (samples_.size() > windowSize_) {
        samples_.pop_front();
    }

    Recalculate();
    return true;
}

void ClockSyncEstimator::Reset() noexcept {
    samples_.clear();
    offsetMs_ = 0;
    roundTripMs_ = 0;
    spreadMs_ = 0;
}

void ClockSyncEstimator::Recalculate() {
    // Keep at least one sample, otherwise the fastest half of the window.
    const size_t keep = std::max<size_t>(1, (samples_.size() + 1) / 2);

    std::vector<ClockSample> sorted(samples_.begin(), samples_.end());
    std::stable_sort(sorted.begin(), sorted.end(), [](const ClockSample& a, const ClockSample& b) {
        return a.roundTripMs < b.roundTripMs;
    });
    sorted.resize(keep);

    std::vector<int64_t> offsets;
    offsets.reserve(sorted.size());
    for (const ClockSample& sample : sorted) {
        offsets.push_back(sample.offsetMs);
    }
    std::sort(offsets.begin(), offsets.end());

    offsetMs_ = offsets[offsets.size() / 2];
    roundTripMs_ = sorted[sorted.size() / 2].roundTripMs;
    spreadMs_ = offsets.back() - offsets.front();
}

}  // namespace xc::protocol
