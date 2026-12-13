#pragma once

#include <functional>
#include <string>

namespace xc::quest {

/// Optional integration with the Qounters++ mod: the live ranking of a round as a counter
/// that the player places in the Qounters++ editor (docs/features/qounters-live-ranking.md).
///
/// The code that talks to Qounters++ lives in libxc-qounters.so, which is embedded in
/// libxc-core.so and only unpacked and loaded when a verified Qounters++ is installed.
/// Without it, or on a game version without a bridge, every function here does nothing.
class QountersIntegration {
public:
    /// Returns the ranking text; `preview` asks for a sample ranking (Qounters++ settings).
    /// Called on the Unity main thread whenever Qounters++ refreshes a counter.
    using RankingTextProvider = std::function<std::string(bool preview)>;

    static QountersIntegration& instance() noexcept;

    /// Looks for Qounters++ and registers the live ranking with it. Call once from
    /// late_load, on the main thread; never throws and never fails the mod.
    void attach(RankingTextProvider provider) noexcept;

    /// True once the live ranking is registered with Qounters++.
    bool attached() const noexcept;

    /// Makes Qounters++ read the ranking again. Main thread only.
    void notifyLiveRankingChanged() noexcept;

    /// Why the integration is on or off, for the log and the test harness.
    std::string status() const noexcept;

    /// The counter group of the "XC Live Ranking" template as Qounters++ config JSON, or an
    /// empty string when not attached. `anchor` is a Qounters++ anchor index.
    std::string templateGroupJson(int anchor) const noexcept;

private:
    QountersIntegration() = default;
};

}  // namespace xc::quest
