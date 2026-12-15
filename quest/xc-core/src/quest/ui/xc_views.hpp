#pragma once

#include <functional>
#include <string>

#include "GlobalNamespace/BeatmapKey.hpp"
#include "GlobalNamespace/BeatmapLevel.hpp"
#include "GlobalNamespace/BeatmapLevelPack.hpp"
#include "GlobalNamespace/LevelSelectionFlowCoordinator.hpp"
#include "HMUI/FlowCoordinator.hpp"
#include "HMUI/ViewController.hpp"
#include "custom-types/shared/macros.hpp"
#include "quest/bs_compat.hpp"

// Custom-types classes live in namespace XCQuestUI for clean IL2CPP reflection.

/// Native Beat Saber + SongCore song browser (1:1 port of PC XcLevelSelectionFlowCoordinator.cs).
/// Shows ALL custom songs, OST, playlists, search, BetterSongSearch, album covers, audio previews,
/// difficulty pills, and Beat Saber's native right-screen Leaderboard (BeatLeader / ScoreSaber)!
DECLARE_CLASS_CODEGEN(XCQuestUI, XcLevelSelectionFlowCoordinator, GlobalNamespace::LevelSelectionFlowCoordinator) {
    DECLARE_OVERRIDE_METHOD_MATCH(bool, get_showBackButtonForMainViewController,
                                  &GlobalNamespace::LevelSelectionFlowCoordinator::get_showBackButtonForMainViewController);
    DECLARE_OVERRIDE_METHOD_MATCH(bool, get_hidePracticeButton,
                                  &GlobalNamespace::LevelSelectionFlowCoordinator::get_hidePracticeButton);
    DECLARE_OVERRIDE_METHOD_MATCH(bool, get_enableCustomLevels,
                                  &GlobalNamespace::LevelSelectionFlowCoordinator::get_enableCustomLevels);
    DECLARE_OVERRIDE_METHOD_MATCH(StringW, get_actionButtonText,
                                  &GlobalNamespace::LevelSelectionFlowCoordinator::get_actionButtonText);
    DECLARE_OVERRIDE_METHOD_MATCH(StringW, get_mainTitle,
                                  &GlobalNamespace::LevelSelectionFlowCoordinator::get_mainTitle);
    DECLARE_OVERRIDE_METHOD_MATCH(UnityW<HMUI::ViewController>, get_initialRightScreenViewController,
                                  &GlobalNamespace::LevelSelectionFlowCoordinator::get_initialRightScreenViewController);
    DECLARE_OVERRIDE_METHOD_MATCH(void, LevelSelectionFlowCoordinatorDidActivate,
                                  &GlobalNamespace::LevelSelectionFlowCoordinator::LevelSelectionFlowCoordinatorDidActivate,
                                  bool firstActivation, bool addedToHierarchy);
    DECLARE_OVERRIDE_METHOD_MATCH(void, LevelSelectionFlowCoordinatorTopViewControllerWillChange,
                                  &GlobalNamespace::LevelSelectionFlowCoordinator::LevelSelectionFlowCoordinatorTopViewControllerWillChange,
                                  HMUI::ViewController* oldViewController,
                                  HMUI::ViewController* newViewController,
                                  HMUI::ViewController_AnimationType animationType);
#ifdef XC_BS_1_45_3
    DECLARE_OVERRIDE_METHOD_MATCH(void, SelectionDidChange,
                                  &GlobalNamespace::LevelSelectionFlowCoordinator::SelectionDidChange,
                                  GlobalNamespace::BeatmapLevelPack* pack,
                                  ByRef<GlobalNamespace::BeatmapKey const> beatmapKey);
#else
    DECLARE_OVERRIDE_METHOD_MATCH(void, SelectionDidChange,
                                  &GlobalNamespace::LevelSelectionFlowCoordinator::SelectionDidChange,
                                  GlobalNamespace::BeatmapLevelPack* pack,
                                  ByRef<GlobalNamespace::BeatmapKey> beatmapKey);
#endif
    DECLARE_OVERRIDE_METHOD_MATCH(void, ActionButtonWasPressed,
                                  &GlobalNamespace::LevelSelectionFlowCoordinator::ActionButtonWasPressed);
    DECLARE_OVERRIDE_METHOD_MATCH(void, BackButtonWasPressed,
                                  &GlobalNamespace::LevelSelectionFlowCoordinator::BackButtonWasPressed,
                                  HMUI::ViewController* topViewController);
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcModuleListViewController, HMUI::ViewController) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::ViewController::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidDeactivate, &HMUI::ViewController::DidDeactivate,
                                  bool removedFromHierarchy, bool screenSystemDisabling);
    DECLARE_INSTANCE_METHOD(void, RefreshContent);
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcVoiceSettingsViewController, HMUI::ViewController) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::ViewController::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidDeactivate, &HMUI::ViewController::DidDeactivate,
                                  bool removedFromHierarchy, bool screenSystemDisabling);
    DECLARE_INSTANCE_METHOD(void, RefreshStatus);
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcMpSettingsViewController, HMUI::ViewController) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::ViewController::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidDeactivate, &HMUI::ViewController::DidDeactivate,
                                  bool removedFromHierarchy, bool screenSystemDisabling);
    DECLARE_INSTANCE_METHOD(void, RefreshStatus);
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcModeSelectionViewController, HMUI::ViewController) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::ViewController::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidDeactivate, &HMUI::ViewController::DidDeactivate,
                                  bool removedFromHierarchy, bool screenSystemDisabling);
    DECLARE_INSTANCE_METHOD(void, RefreshContent);
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcServerBrowserViewController, HMUI::ViewController) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::ViewController::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidDeactivate, &HMUI::ViewController::DidDeactivate,
                                  bool removedFromHierarchy, bool screenSystemDisabling);
    DECLARE_INSTANCE_METHOD(void, RefreshRooms);
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcRoomSettingsViewController, HMUI::ViewController) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::ViewController::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_INSTANCE_METHOD(void, RefreshContent);
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcLobbyCenterViewController, HMUI::ViewController) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::ViewController::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidDeactivate, &HMUI::ViewController::DidDeactivate,
                                  bool removedFromHierarchy, bool screenSystemDisabling);
    DECLARE_INSTANCE_METHOD(void, RefreshContent);
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcPlayerListViewController, HMUI::ViewController) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::ViewController::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidDeactivate, &HMUI::ViewController::DidDeactivate,
                                  bool removedFromHierarchy, bool screenSystemDisabling);
    DECLARE_INSTANCE_METHOD(void, RefreshContent);
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcResultsViewController, HMUI::ViewController) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::ViewController::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_INSTANCE_METHOD(void, RefreshContent);
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcConnectingViewController, HMUI::ViewController) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::ViewController::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_INSTANCE_METHOD(void, RefreshContent);
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcBlankViewController, HMUI::ViewController) {
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcScoreboardPreviewViewController, HMUI::ViewController) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::ViewController::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidDeactivate, &HMUI::ViewController::DidDeactivate,
                                  bool removedFromHierarchy, bool screenSystemDisabling);
};

DECLARE_CLASS_CODEGEN(XCQuestUI, XcMainFlowCoordinator, HMUI::FlowCoordinator) {
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidActivate, &HMUI::FlowCoordinator::DidActivate,
                                  bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling);
    DECLARE_OVERRIDE_METHOD_MATCH(void, DidDeactivate, &HMUI::FlowCoordinator::DidDeactivate,
                                  bool removedFromHierarchy, bool screenSystemDisabling);
    DECLARE_OVERRIDE_METHOD_MATCH(void, BackButtonWasPressed, &HMUI::FlowCoordinator::BackButtonWasPressed,
                                  HMUI::ViewController* topViewController);
};

namespace xc::quest::ui {

enum class XcPage {
    Hub,
    VoiceSettings,
    MpSettings,
    MpHome,       // Native MultiplayerModeSelectionViewController + Left XC Settings
    MpQuickPlay,  // Native JoinQuickPlayViewController (difficulty picker)
    MpConnecting, // Connecting / Loading spinner with Cancel button
    MpCodeEntry,  // Native ServerCodeEntryViewController
    MpBrowser,    // Native GameServerBrowserViewController (with BSML fallback)
    MpLobby,      // Native 3-screen Active Lobby (Left GameplaySetup/RoomSettings, Center LobbySetup, Right Players/Leaderboard)
    MpModifiers,       // Native SelectModifiersViewController
    MpResults,         // Native MultiplayerResultsViewController (with BSML fallback)
    ScoreboardPreview, // Real Solo Environment + HUD guides + dockable Scoreboard editor
};

/// Navigation & lifecycle hooks (main-thread only).
void openXcFlowFromMainMenu() noexcept;
void openXcFlowToPage(XcPage page, bool fromOnlineButton = false) noexcept;
void dismissXcFlowToMainMenu() noexcept;
void navigateTo(XcPage page) noexcept;
/// Dev harness: selects a tab on the visible XC settings page (Voice or Multiplayer). Returns false if none is shown.
bool selectSettingsTab(int index) noexcept;
XcPage currentPage() noexcept;
void openNativeSongSelector() noexcept;
void openBetterSongSearchOrSelector() noexcept;
void openXcSettingsFromLobby() noexcept;
void showLobbyLeaveConfirmModal() noexcept;
void toggleLobbyRightLeaderboard() noexcept;
bool isShowingLobbyLeaderboard() noexcept;
void resetNativeLobbyCodeVisibility() noexcept;
void refreshActiveViews() noexcept;
void tickUiMainThread() noexcept;
void tickServerBrowserAutoRefresh() noexcept;
void resetAllUiHandles() noexcept;

/// Shared server-URL update helper (syncs Core, Voice, Multiplayer configs).
void applyServerUrlEverywhere(const std::string& url) noexcept;

/// Triggered from Main/Hub to re-attempt resolving real Quest username if still fallback.
void setRetryIdentityCallback(std::function<void()> cb) noexcept;

/// Triggered from MpSettings test buttons.
void setProbesCallbacks(std::function<void(std::function<void(std::string)>)> restProbe,
                        std::function<void(std::function<void(std::string)>)> enetProbe) noexcept;

}  // namespace xc::quest::ui
