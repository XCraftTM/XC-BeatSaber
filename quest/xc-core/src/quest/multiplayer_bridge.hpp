#pragma once

#include <functional>
#include <string>
#include <vector>

#include "GlobalNamespace/BeatmapLevel.hpp"
#include "xc/multiplayer/multiplayer_config.hpp"
#include "xc/multiplayer/multiplayer_session.hpp"
#include "xc/multiplayer/rest_client.hpp"

namespace xc::quest {

/// Quest 1.40.8 Unity/SongCore bridge for XC.Multiplayer (zero game hooks!).
/// Owns MultiplayerSession, SongCore level lookup & BeatSaver/MapShare streaming downloads,
/// and synchronized Solo gameplay via MenuTransitionsHelper.
/// UI is rendered by XC::Quest::UI BSML FlowCoordinator & ViewControllers.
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

    /// Short live status text for XC Hub.
    std::string statusSummary() const noexcept;

    // --- UI Data & Action API ---
    xc::multiplayer::RoomSnapshot roomSnapshot() const noexcept;
    xc::multiplayer::MultiplayerConfig configSnapshot() const noexcept;
    void saveConfig(const xc::multiplayer::MultiplayerConfig& cfg) noexcept;
    void updateServerUrl(const std::string& serverUrl) noexcept;

    std::string localUserName() const noexcept;
    std::string localUserId() const noexcept;
    bool isEnabled() const noexcept;
    std::string lastNotice() const noexcept;
    void clearNotice() noexcept;

    void createRoom() noexcept;
    void quickPlay() noexcept;
    void joinRoom(const std::string& code) noexcept;
    void leaveRoom() noexcept;
    void toggleReady() noexcept;
    void startRound(bool force) noexcept;
    void cancelStart() noexcept;
    void stopRound() noexcept;
    void rerollCode() noexcept;
    void kickPlayer(int32_t playerId) noexcept;
    void transferHost(int32_t playerId) noexcept;
    void updateRoomSettings(const xc::protocol::RoomSettings& s) noexcept;
    void selectLevel(const xc::protocol::LevelSelection& sel) noexcept;

    void fetchPublicRoomsAsync(
        std::function<void(std::vector<xc::multiplayer::PublicRoomInfo>, std::string)> cb) noexcept;

    GlobalNamespace::BeatmapLevel* findLevel(const std::string& levelId) const noexcept;

    void setUiChangedCallback(std::function<void()> cb) noexcept;

private:
    MultiplayerBridge() = default;

    void notifyUiChanged() noexcept;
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
};

}  // namespace xc::quest
