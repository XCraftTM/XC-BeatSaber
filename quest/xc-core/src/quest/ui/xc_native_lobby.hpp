#pragma once

#include <functional>
#include <string>

#include "GlobalNamespace/GameplaySetupViewController.hpp"
#include "GlobalNamespace/LobbySetupViewController.hpp"
#include "GlobalNamespace/PlatformLeaderboardViewController.hpp"
#include "GlobalNamespace/ServerPlayerListViewController.hpp"
#include "HMUI/TitleViewController.hpp"
#include "HMUI/ViewController.hpp"

#include "xc/multiplayer/multiplayer_session.hpp"

namespace xc::quest::ui {

/// Manages Beat Saber's native LobbySetupViewController (Center),
/// GameplaySetupViewController -> MultiplayerSettingsPanelController (Left),
/// ServerPlayerListViewController (Right, 1:1 with PC), floating PC SongCard,
/// TitleViewController quick buttons, and bottom Lobby/Global tab switcher.
class NativeLobbyUi {
public:
    static NativeLobbyUi& instance() noexcept;

    /// Installs the 2 minimal ServerPlayerListViewController DidActivate/DidDeactivate hooks
    /// (100% pass-through outside XC lobby, exact 1:1 port of PC ServerPlayerListPatch.cs).
    void installHooks() noexcept;

    /// Enables/disables the DidActivate/DidDeactivate guard around native ServerPlayerListViewController.
    /// Must be enabled BEFORE presenting ServerPlayerListViewController and disabled AFTER deactivating it.
    void setPlayerListGuard(bool active) noexcept;

    /// Attaches overlays once to Beat Saber's native menu ViewControllers.
    void attach(GlobalNamespace::LobbySetupViewController* lobbySetup,
                GlobalNamespace::GameplaySetupViewController* gameplaySetup,
                GlobalNamespace::ServerPlayerListViewController* playerList,
                GlobalNamespace::PlatformLeaderboardViewController* leaderboard,
                HMUI::TitleViewController* titleBar,
                std::function<void()> onOpenModSettings,
                std::function<void(bool showLeaderboard)> onSelectRightTab,
                std::function<void()> onCodeVisibilityChanged) noexcept;

    /// Enables or disables all XC overlays on native views (cleanly restores vanilla Beat Saber!).
    void setActive(bool active, HMUI::ViewController* activeRightScreen = nullptr) noexcept;

    /// Re-parents the bottom Lobby/Global switcher onto the currently shown Right ViewController.
    void setRightTabHost(HMUI::ViewController* rightScreen, bool isLeaderboard) noexcept;

    /// Forces full rewrite of native LobbySetupViewController & ServerPlayerList on next refresh().
    void invalidate() noexcept;

    /// Hides the Host Player Info modal immediately if visible (non-animated by default).
    void hideHostModal(bool animated = false) noexcept;

    /// Syncs room snapshot into native LobbySetup, ServerPlayerList, SongCard, Left Multiplayer tab, Title icons, and Right tab bar.
    void refresh(const xc::multiplayer::RoomSnapshot& snap) noexcept;

    /// Whether the room code is shown in the title bar (streamer-safe toggle like PC).
    bool isCodeVisible() const noexcept;

    /// Resets all SafePtrUnity handles on BSML::Events::onGameDidRestart.
    void resetHandles() noexcept;

private:
    NativeLobbyUi() = default;

    void attachLeftMultiplayerTab() noexcept;
    void attachSongCardAndControls() noexcept;
    void attachDifficultyPicker() noexcept;
    void attachTitleQuickButtons() noexcept;
    void attachRightTabBar() noexcept;
    void subscribePlayerTableEvents(bool on) noexcept;

    void refreshLobbySetup(const xc::multiplayer::RoomSnapshot& snap) noexcept;
    void applyFallbackLevelBarIfMissing(const xc::multiplayer::RoomSnapshot& snap) noexcept;
    void refreshPlayerList(const xc::multiplayer::RoomSnapshot& snap) noexcept;
    void refreshLeftMultiplayerTab(const xc::multiplayer::RoomSnapshot& snap) noexcept;
    void refreshSongCard(const xc::multiplayer::RoomSnapshot& snap) noexcept;
    void refreshDifficultyPicker(const xc::multiplayer::RoomSnapshot& snap) noexcept;
    void placeDifficultyPicker() noexcept;
    void refreshStatusAndTitleIcons(const xc::multiplayer::RoomSnapshot& snap) noexcept;
    void refreshRightTabBar(const xc::multiplayer::RoomSnapshot& snap) noexcept;
    void syncLeaderboardStatsFooter() noexcept;
};

}  // namespace xc::quest::ui
