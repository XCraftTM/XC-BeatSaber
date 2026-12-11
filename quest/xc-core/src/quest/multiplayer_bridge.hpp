#pragma once

#include <string>

#include "HMUI/ViewController.hpp"

namespace xc::quest {

/// Quest 1.40.8 Unity/BSML/SongCore bridge for XC.Multiplayer (zero game hooks!).
/// Owns MultiplayerSession, SongCore level lookup & BeatSaver/MapShare streaming downloads,
/// BSML Home/Lobby/SongPicker UI, and synchronized Solo gameplay via MenuTransitionsHelper.
class MultiplayerBridge {
public:
    static MultiplayerBridge& instance() noexcept;

    /// Registers XC.Multiplayer with xc::core::Runtime (spawns ZERO threads!).
    void registerModule(const std::string& configDir) noexcept;

    /// Called once AFTER Beat Saber finishes booting (inside Unity main loop).
    void startAfterBoot(std::string userId, std::string userName) noexcept;

    /// Updates player identity once Oculus/Beat Saber UserInfo resolves.
    void setLocalUser(const std::string& userId, const std::string& userName) noexcept;

    /// Called once per frame on the Unity main thread. Never throws.
    void tickMainThread() noexcept;

    /// Clears all Unity SafePtrUnity handles (called on BSML::Events::onGameDidRestart).
    void onGameDidRestart() noexcept;

    /// Populates the main XC Multiplayer ViewController (Home / Server Browser / Active Lobby).
    void onMultiplayerViewActivated(HMUI::ViewController* self, bool firstActivation) noexcept;

    /// Short live status text for XC Hub.
    std::string statusSummary() const noexcept;

private:
    MultiplayerBridge() = default;

    void onRoomStateChanged() noexcept;
    void onLoadLevel(const void* loadPacketPtr) noexcept;
    void onLevelStart(int64_t localStartMonoMs) noexcept;
    void onResults() noexcept;

    void ensureMapAvailability() noexcept;
    void startDownloadForSelection(std::string levelId, std::string hash) noexcept;
    void cancelActiveDownload() noexcept;

    void launchSynchronizedLevel() noexcept;
    void tickGameplay() noexcept;
    void cleanupGameplayObjects() noexcept;
    void updateCountdownDisplay(int64_t remainingMs) noexcept;
    void updateLiveLeaderboardHud() noexcept;
    void updateRemoteAvatars() noexcept;

    void rebuildMultiplayerUi() noexcept;
    void refreshDynamicLabels() noexcept;
    void openSongPickerModal() noexcept;
    void openPublicRoomsModal() noexcept;
    void openRoomSettingsModal() noexcept;
};

}  // namespace xc::quest
