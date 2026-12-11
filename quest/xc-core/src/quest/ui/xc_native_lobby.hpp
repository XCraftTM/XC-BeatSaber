#pragma once

#include <functional>
#include <string>

#include "GlobalNamespace/GameplaySetupViewController.hpp"
#include "GlobalNamespace/LobbySetupViewController.hpp"
#include "GlobalNamespace/PlatformLeaderboardViewController.hpp"
#include "HMUI/TitleViewController.hpp"
#include "HMUI/ViewController.hpp"

#include "xc/multiplayer/multiplayer_session.hpp"

namespace xc::quest::ui {

/// Manages Beat Saber's native LobbySetupViewController (Center),
/// GameplaySetupViewController -> MultiplayerSettingsPanelController (Left),
/// floating PC SongCard, TitleViewController quick buttons, and bottom
/// Lobby/Global tab switcher on the Right screen — ZERO game hooks!
class NativeLobbyUi {
public:
    static NativeLobbyUi& instance() noexcept;

    /// Attaches overlays once to Beat Saber's native menu ViewControllers.
    void attach(GlobalNamespace::LobbySetupViewController* lobbySetup,
                GlobalNamespace::GameplaySetupViewController* gameplaySetup,
                GlobalNamespace::PlatformLeaderboardViewController* leaderboard,
                HMUI::TitleViewController* titleBar,
                std::function<void()> onOpenModSettings,
                std::function<void(bool showLeaderboard)> onSelectRightTab,
                std::function<void()> onCodeVisibilityChanged) noexcept;

    /// Enables or disables all XC overlays on native views (cleanly restores vanilla Beat Saber!).
    void setActive(bool active, HMUI::ViewController* activeRightScreen = nullptr) noexcept;

    /// Re-parents the bottom Lobby/Global switcher onto the currently shown Right ViewController.
    void setRightTabHost(HMUI::ViewController* rightScreen, bool isLeaderboard) noexcept;

    /// Forces full rewrite of native LobbySetupViewController on next refresh().
    void invalidate() noexcept;

    /// Syncs room snapshot into native LobbySetup, SongCard, Left Multiplayer tab, Title icons, and Right tab bar.
    void refresh(const xc::multiplayer::RoomSnapshot& snap) noexcept;

    /// Whether the room code is shown in the title bar (streamer-safe toggle like PC).
    bool isCodeVisible() const noexcept;

    /// Resets all SafePtrUnity handles on BSML::Events::onGameDidRestart.
    void resetHandles() noexcept;

private:
    NativeLobbyUi() = default;

    void attachLeftMultiplayerTab() noexcept;
    void attachSongCardAndControls() noexcept;
    void attachTitleQuickButtons() noexcept;
    void attachRightTabBar() noexcept;

    void refreshLobbySetup(const xc::multiplayer::RoomSnapshot& snap) noexcept;
    void refreshLeftMultiplayerTab(const xc::multiplayer::RoomSnapshot& snap) noexcept;
    void refreshSongCard(const xc::multiplayer::RoomSnapshot& snap) noexcept;
    void refreshStatusAndTitleIcons(const xc::multiplayer::RoomSnapshot& snap) noexcept;
    void refreshRightTabBar(const xc::multiplayer::RoomSnapshot& snap) noexcept;
    void syncLeaderboardStatsFooter() noexcept;
};

}  // namespace xc::quest::ui
