#pragma once

#include <functional>
#include <optional>
#include <string>
#include <vector>

#include "GlobalNamespace/BeatmapLevel.hpp"
#include "UnityEngine/Sprite.hpp"
#include "xc/multiplayer/multiplayer_config.hpp"
#include "xc/multiplayer/multiplayer_session.hpp"
#include "xc/multiplayer/rest_client.hpp"

namespace xc::quest {

struct BeatSaverPreview {
    std::string hash;
    std::string songName;
    std::string songSubName;
    std::string songAuthor;
    std::string mapper;
    std::string downloadUrl;
    std::string coverUrl;
    float bpm = 0.0f;
    int durationSec = 0;
    std::vector<xc::multiplayer::BeatSaverDiffStats> diffs;
    UnityEngine::Sprite* coverSprite = nullptr;  // Main-thread only; valid while cached
};

struct DisconnectNotice {
    std::string title;
    std::string message;
};

/// Quest 1.40.8 Unity/SongCore bridge for XC.Multiplayer.
/// Owns MultiplayerSession, SongCore level lookup & BeatSaver/MapShare streaming downloads,
/// synchronized gameplay hooks (song start hold + non-pausing multiplayer pause menu),
/// 3D intro countdown, and live floating scoreboard.
/// UI is rendered by XC::Quest::UI BSML FlowCoordinator & ViewControllers.
class MultiplayerBridge {
public:
    static MultiplayerBridge& instance() noexcept;

    /// Installs the 4 minimal gameplay-only hooks (inactive outside XC multiplayer rounds).
    void installGameplayHooks() noexcept;

    /// Registers XC.Multiplayer with xc::core::Runtime (spawns ZERO threads!).
    void registerModule(const std::string& configDir) noexcept;

    /// Text for the Qounters++ "XC Live Ranking" counter (see QountersIntegration). Asking
    /// for it during a round hides the floating panel: the counter shows the ranking instead.
    std::string qountersLiveRankingText(bool preview) noexcept;

    /// Called once AFTER Beat Saber finishes booting (inside Unity main loop).
    void startAfterBoot(std::string userId, std::string userName) noexcept;

    /// Updates player identity once Oculus/Beat Saber UserInfo resolves.
    void setLocalUser(const std::string& userId, const std::string& userName) noexcept;

    /// Called once per frame on the Unity main thread. Never throws.
    void tickMainThread() noexcept;

    /// Called by GameSongController.StartSong hook when the song is held for synced start.
    void onSongHeldOnMainThread() noexcept;

    /// Clears all Unity SafePtrUnity handles (called on BSML::Events::onGameDidRestart).
    void onGameDidRestart() noexcept;
    void notifyMenuReady() noexcept;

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

    bool shouldShowResults() const noexcept;
    void clearPendingResults() noexcept;
    std::optional<xc::protocol::LevelRef> lastPlayedLevel() const noexcept;

    bool hasPendingDisconnectNotice() const noexcept;
    std::optional<DisconnectNotice> consumePendingDisconnectNotice() noexcept;

    void createRoom() noexcept;
    void quickPlay(xc::protocol::DifficultyMask difficulties = xc::protocol::DifficultyMask::All) noexcept;
    void joinRoom(const std::string& code) noexcept;
    void leaveRoom() noexcept;
    void toggleReady() noexcept;
    void startRound(bool force) noexcept;
    void cancelStart() noexcept;
    void stopRound() noexcept;
    void rerollCode() noexcept;
    void kickPlayer(int32_t playerId) noexcept;
    void banPlayer(int32_t playerId) noexcept;
    void transferHost(int32_t playerId) noexcept;
    void updateRoomSettings(const xc::protocol::RoomSettings& s) noexcept;
    void updateRules(const std::vector<std::string>& forbiddenMods) noexcept;
    void selectLevel(const xc::protocol::LevelSelection& sel) noexcept;
    void suggest(const xc::protocol::Suggestion& suggestion) noexcept;
    void setPlayerOptions(const xc::protocol::PlayerOptions& opts) noexcept;

    void joinRunningRound() noexcept;
    void startSpectating() noexcept;
    void cycleSpectateTarget(int delta) noexcept;
    void cycleSpectateView() noexcept;
    void setSpectateView(xc::multiplayer::SpectateViewMode mode) noexcept;
    void toggleHideSpectateAvatars() noexcept;
    void setHideSpectateAvatars(bool hide) noexcept;
    bool spectateRigPose(float& outPosX, float& outPosY, float& outPosZ, float& outYawDeg) const noexcept;
    bool isSpectating() const noexcept;
    bool isInGameplay() const noexcept;
    std::string spectateTargetName() const noexcept;

    std::vector<xc::protocol::Difficulty> availableDifficulties(
        const std::string& levelId, const std::string& characteristic) const noexcept;
    std::vector<std::string> requiredCapabilities(
        const std::string& levelId, const std::string& characteristic, xc::protocol::Difficulty diff) const noexcept;
    std::vector<std::string> missingCapabilities(const std::vector<std::string>& required) const noexcept;
    std::vector<std::string> installedModIds() const noexcept;

    /// Persisted modifiers remembered across songs, rounds, and rooms (initialized from PlayerData).
    xc::protocol::ModifierFlags rememberedModifiers() const noexcept;
    xc::protocol::SongSpeed rememberedSongSpeed() const noexcept;
    void setRememberedModifiers(xc::protocol::ModifierFlags flags, xc::protocol::SongSpeed speed) noexcept;

    void fetchPublicRoomsAsync(
        std::function<void(std::vector<xc::multiplayer::PublicRoomInfo>, std::string)> cb) noexcept;

    GlobalNamespace::BeatmapLevel* findLevel(const std::string& levelId) const noexcept;

    /// Returns cached BeatSaver preview metadata + cover sprite for an unowned custom map (main-thread only).
    std::optional<BeatSaverPreview> cachedPreview(const std::string& levelId) const noexcept;
    /// Requests a lightweight BeatSaver preview fetch for a custom levelId (no-op if cached or non-custom).
    void requestBeatSaverPreviewForLevel(const std::string& levelId) noexcept;

    // Dev test harness triggers (only called when explicit local XC_TestCmd.txt is present).
    std::string harnessSelectSong(int index, bool withNoFail) noexcept;
    std::string harnessSelectMissingSong() noexcept;
    std::string harnessSelectCustomLevel(const std::string& levelId,
                                         int diff,
                                         const std::string& songName,
                                         const std::string& songAuthor) noexcept;
    std::string harnessPause() noexcept;
    std::string harnessResume() noexcept;
    std::string harnessQuitLevel() noexcept;
    std::string harnessJoinRound() noexcept;
    std::string harnessSpectate() noexcept;
    std::string harnessCycleSpectate(int delta) noexcept;
    std::string harnessSetSpectateView(const std::string& mode) noexcept;
    std::string harnessSetHideSpectateAvatars(const std::string& arg) noexcept;
    /// Dev harness: sets the "Live ranking" position by config name and moves a visible panel.
    std::string harnessSetLiveRanking(const std::string& name) noexcept;
    /// Test harness: state of the Qounters++ integration; `template` returns the counter
    /// group its template adds (for the given anchor), `preview` the sample ranking.
    std::string harnessQounters(const std::string& mode, int anchor) noexcept;
    std::string harnessSetRules(const std::string& csv) noexcept;
    std::string harnessStateSummary() const noexcept;
    /// Dev harness: reports the VR pointer / event system state of the spectator controls and
    /// ray-tests every spectator button from the main camera. Modes: `click` sends a pointer click to
    /// the button at `clickIndex` (order of the row) and reports view/target before and after;
    /// `process` runs one input frame by hand; `reset` clears the pointer data so that a later
    /// probe shows whether the game's own input frames run.
    std::string harnessSpectateProbe(const std::string& mode, int clickIndex) noexcept;
    /// Dev harness: starts one avatar instantiation (`start`) or reports all probes (`status`).
    std::string harnessAvatarProbe(bool start) noexcept;

    void setUiChangedCallback(std::function<void()> cb) noexcept;

private:
    MultiplayerBridge() = default;

    void notifyUiChanged() noexcept;
    void onRoomStateChanged() noexcept;
    void onLoadLevel(const void* loadPacketPtr) noexcept;
    void onLevelStart(int64_t localStartMonoMs) noexcept;
    void onResults() noexcept;

    void ensureMapAvailability() noexcept;
    void requestBeatSaverPreview(std::string hash) noexcept;
    void startDownloadForSelection(std::string selKey, std::string levelId, std::string hash, bool sharedOnly = false) noexcept;
    void cancelActiveDownload() noexcept;

    void launchSynchronizedLevel(float joinOffsetSec = 0.0f, bool spectating = false, int32_t spectateTargetId = 0) noexcept;
    void preloadCountdownAssets() noexcept;
    void showWaitingBanner() noexcept;
    void hideWaitingBanner() noexcept;
    void startIntroCountdown(float remainingSec) noexcept;
    void tickIntroCountdown(int64_t nowMs) noexcept;
    void createLiveScoreboard() noexcept;
    void createSpectatorControls() noexcept;
    void refreshSpectatorControls() noexcept;
    void ensureSpectatorRigAttached() noexcept;
    void applySpectatorRigView() noexcept;
    void ensureSpectatorPointersEnabled() noexcept;
    void tickGameplay() noexcept;
    void tickLobbyMusic() noexcept;
    void stopLobbyMusic() noexcept;
    void tickAvatarSystem() noexcept;
    void tickLobbyAvatarsAndPoses() noexcept;
    void cleanupLobbyAvatars() noexcept;
    void handleMapUploadRequest(std::string hash, std::string token) noexcept;
    void cleanupGameplayObjects() noexcept;
    void updateLiveLeaderboardHud() noexcept;
    void updateRemoteAvatars(bool inLevel) noexcept;
};

}  // namespace xc::quest
