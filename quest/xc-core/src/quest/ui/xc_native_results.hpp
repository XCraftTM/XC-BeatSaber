#pragma once

#include <functional>

#include "GlobalNamespace/MultiplayerResultsViewController.hpp"

#include "xc/multiplayer/multiplayer_session.hpp"

namespace xc::quest::ui {

/// Drives Beat Saber 1.40.8's native MultiplayerResultsViewController (1:1 parity with PC ResultsDataBuilder.cs).
class NativeResultsPresenter {
public:
    static NativeResultsPresenter& instance() noexcept;

    /// Populates native MultiplayerResultsViewController with the latest XC results and played BeatmapKey.
    /// Returns true if native Init() succeeded and the view is ready to present; false to fall back to BSML results.
    bool prepare(GlobalNamespace::MultiplayerResultsViewController* view,
                 const xc::multiplayer::RoomSnapshot& snap) noexcept;

    /// Subscribes (once, guarded) or unsubscribes backToLobbyPressedEvent & backToMenuPressedEvent.
    void subscribe(GlobalNamespace::MultiplayerResultsViewController* view,
                   bool on,
                   std::function<void()> onBackToLobby = nullptr,
                   std::function<void()> onBackToMenu = nullptr) noexcept;

    /// Releases cached GC/Unity handles on soft restart (BSML::Events::onGameDidRestart).
    void resetHandles() noexcept;

private:
    NativeResultsPresenter() = default;
};

}  // namespace xc::quest::ui
