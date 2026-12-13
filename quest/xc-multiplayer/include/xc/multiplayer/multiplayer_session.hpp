#pragma once

#include <atomic>
#include <cstdint>
#include <deque>
#include <functional>
#include <memory>
#include <mutex>
#include <optional>
#include <string>
#include <thread>
#include <unordered_map>
#include <vector>

#include "xc/core/enet_client.hpp"
#include "xc/core/room_context.hpp"
#include "xc/multiplayer/http_transport.hpp"
#include "xc/multiplayer/multiplayer_config.hpp"
#include "xc/multiplayer/rest_client.hpp"
#include "xc/protocol/clock_sync.hpp"
#include "xc/protocol/models.hpp"
#include "xc/protocol/packets.hpp"
#include "xc/protocol/serializer.hpp"

namespace xc::multiplayer {

/// Mod version sent in HelloPacket when the host mod did not provide its build version.
inline constexpr const char* kUnknownModVersion = "0.0.0";

/// Local player identity sent during Hello / ClientMods handshake.
struct PlayerIdentity {
    std::string userId;
    std::string userName = "Player";
    xc::protocol::Platform platform = xc::protocol::Platform::Oculus;
    std::string modVersion = kUnknownModVersion;
    std::vector<std::string> installedModIds;
};

/// Connection & room lifecycle state of MultiplayerSession.
enum class ConnectionState : uint8_t {
    Disconnected = 0,
    Connecting = 1,
    Handshaking = 2,
    Connected = 3,
    InRoom = 4,
};

/// Immutable snapshot of current multiplayer connection and room state.
struct RoomSnapshot {
    ConnectionState connectionState = ConnectionState::Disconnected;
    bool inRoom = false;
    std::string roomCode;
    std::string hostKey;
    std::string serverVersion;
    int32_t localPlayerId = 0;
    int32_t hostPlayerId = 0;
    int32_t pickerPlayerId = 0;
    xc::protocol::RoomPhase phase = xc::protocol::RoomPhase::Lobby;
    xc::protocol::RoomKind kind = xc::protocol::RoomKind::Custom;
    xc::protocol::DifficultyMask difficulties = xc::protocol::DifficultyMask::All;
    xc::protocol::StartStage startStage = xc::protocol::StartStage::None;
    int64_t countdownEndServerMs = 0;
    int64_t roundStartTimeServerMs = 0;
    xc::protocol::RoomSettings settings;
    // A repeat selection resets the server's map status even when every field matches.
    uint64_t selectionRevision = 0;
    void selectMap(const xc::protocol::LevelSelection& level);
    std::string selectionKey() const;
    bool shouldDownloadNow() const noexcept;
    // Older servers omit LevelStart on mid-round room entry. Only actual scoring proves play.
    bool awaitingRoster = false;
    void receiveScore(const xc::protocol::PlayerScorePacket& score);
    bool admitsLocalPlayer(const xc::protocol::LevelStartPacket& start) const noexcept;
    std::optional<xc::protocol::LevelSelection> selection;
    std::vector<xc::protocol::RoomPlayer> players;
    std::vector<std::string> forbiddenModIds;
    std::vector<int32_t> ruleViolatorIds;
    std::vector<int32_t> currentParticipants;
    std::optional<xc::protocol::ResultsPacket> lastResults;
    std::string voiceToken;
    int64_t rttMs = 0;
    int64_t clockOffsetMs = 0;
    bool clockSynced = false;
    std::string lastDisconnectTitle;
    std::string lastError;

    // Per-player live metadata maintained by the session.
    std::unordered_map<int32_t, xc::protocol::ScoreSnapshot> liveScores;
    std::unordered_map<int32_t, uint16_t> playerPingsMs;
    std::unordered_map<int32_t, uint8_t> downloadPercent;
    std::unordered_map<int32_t, xc::protocol::Suggestion> suggestions;
    std::unordered_map<int32_t, xc::protocol::PlayerOptions> playerOptions;
    std::unordered_map<int32_t, xc::protocol::AvatarLook> avatarLooks;

    bool isHost() const noexcept { return inRoom && localPlayerId != 0 && hostPlayerId == localPlayerId; }
    bool canPick() const noexcept { return isHost() || (inRoom && localPlayerId != 0 && pickerPlayerId == localPlayerId); }

    const xc::protocol::RoomPlayer* findPlayer(int32_t playerId) const noexcept {
        for (const auto& p : players) {
            if (p.info.playerId == playerId) {
                return &p;
            }
        }
        return nullptr;
    }

    const xc::protocol::RoomPlayer* localPlayer() const noexcept {
        return findPlayer(localPlayerId);
    }

    bool violatesRules(int32_t playerId) const noexcept {
        for (int32_t id : ruleViolatorIds) {
            if (id == playerId) {
                return true;
            }
        }
        return false;
    }
};

/// Plain C++ callbacks delivered synchronously during tick() on the caller's thread.
struct SessionCallbacks {
    std::function<void(const RoomSnapshot&)> onRoomStateChanged;
    std::function<void(const xc::protocol::LoadLevelPacket&)> onLoadLevel;
    std::function<void(const xc::protocol::LevelStartPacket&, int64_t localStartMonoMs)> onLevelStart;
    std::function<void(const xc::protocol::PlayerScorePacket&)> onPlayerScore;
    std::function<void(const xc::protocol::PlayerPosePacket&)> onPlayerPose;
    std::function<void(const xc::protocol::PlayerNoteEventsPacket&)> onPlayerNoteEvents;
    std::function<void(const xc::protocol::ResultsPacket&)> onResults;
    std::function<void(const xc::protocol::MapShareStatusPacket&)> onMapShareStatus;
    std::function<void(const xc::protocol::UploadMapSharePacket&)> onUploadMapShare;
    std::function<void()> onLoadRejected;
    std::function<void(const MultiplayerConfig&)> onConfigChanged;
    std::function<void(const std::string&)> onError;
};

/// Pure-C++20 multiplayer session state machine (mirrors PC MultiplayerSession.cs).
/// Zero Unity/IL2CPP dependencies. Call tick() regularly on the owning thread (Unity main thread
/// or test loop); all callbacks fire synchronously inside tick().
class MultiplayerSession {
public:
    static constexpr int kInitialPingCount = 8;
    static constexpr int64_t kInitialPingIntervalMs = 100;
    static constexpr int64_t kSteadyPingIntervalMs = 2000;
    static constexpr int64_t kHealthCheckTimeoutMs = 20000;

    explicit MultiplayerSession(MultiplayerConfig config = {},
                                std::shared_ptr<IHttpTransport> httpTransport = nullptr,
                                xc::core::RoomContext* roomContext = nullptr) noexcept;
    ~MultiplayerSession() noexcept;

    MultiplayerSession(const MultiplayerSession&) = delete;
    MultiplayerSession& operator=(const MultiplayerSession&) = delete;

    // --- Configuration & Identity ---

    void setIdentity(PlayerIdentity identity) noexcept;
    const PlayerIdentity& identity() const noexcept { return identity_; }

    void setConfig(MultiplayerConfig config) noexcept;
    const MultiplayerConfig& config() const noexcept { return config_; }

    void setCallbacks(SessionCallbacks callbacks) noexcept;
    void setRoomContext(xc::core::RoomContext* roomContext) noexcept;

    RestClient& restClient() noexcept { return restClient_; }
    const RestClient& restClient() const noexcept { return restClient_; }

    // --- State Accessors ---

    /// Thread-safe copy of the latest room & connection snapshot.
    RoomSnapshot snapshot() const noexcept;

    /// Monotonic local clock in milliseconds (std::chrono::steady_clock).
    static int64_t nowMonoMs() noexcept;

    /// Estimated current server time in milliseconds.
    int64_t serverTimeMs() const noexcept;

    /// Converts a server timestamp (ms) into local monotonic time (ms).
    int64_t toLocalMonoMs(int64_t serverTimeMsValue) const noexcept;

    // --- Connection Lifecycle ---

    /// Creates a new custom room via POST /rooms and connects over ENet as host.
    bool createRoom() noexcept;

    /// Resolves server UDP port via GET /status and joins an existing room by code.
    bool joinRoom(const std::string& code) noexcept;

    /// Joins or creates a Quick Play room via POST /quickplay?difficulties=<mask>.
    bool quickPlay(xc::protocol::DifficultyMask diffMask) noexcept;

    /// Leaves the current room (if any) and disconnects from the server.
    void leaveRoom() noexcept;

    /// Drains pending REST completions & ENet events, sends periodic Ping clock-sync packets,
    /// and dispatches callbacks synchronously on the caller's thread.
    void tick() noexcept;

    // --- Lobby & Room Actions ---

    bool setReady(bool ready) noexcept;
    bool setMapAvailability(xc::protocol::MapAvailability availability) noexcept;
    bool selectLevel(const xc::protocol::LevelSelection& selection) noexcept;
    bool updateSettings(const xc::protocol::RoomSettings& settings) noexcept;
    bool updateRules(const std::vector<std::string>& forbiddenMods) noexcept;
    bool suggest(const xc::protocol::Suggestion& suggestion) noexcept;
    bool setPlayerOptions(const xc::protocol::PlayerOptions& options) noexcept;
    bool setAvatarLook(const xc::protocol::AvatarLook& look) noexcept;
    bool startRound(bool force) noexcept;
    bool cancelStart() noexcept;
    bool stopRound() noexcept;
    bool kickPlayer(int32_t playerId) noexcept;
    bool banPlayer(int32_t playerId) noexcept;
    bool transferHost(int32_t playerId) noexcept;
    bool rerollCode() noexcept;

    // --- Gameplay & MapShare Actions ---

    bool sendLevelLoaded(bool ok) noexcept;
    bool sendScore(const xc::protocol::ScoreSnapshot& score) noexcept;
    bool sendPose(const xc::protocol::PlayerPose& pose) noexcept;
    bool sendNoteEvents(const std::vector<xc::protocol::NoteEvent>& events) noexcept;
    bool sendLevelFinished(const xc::protocol::PlayerResult& result) noexcept;
    bool sendMapProgress(uint8_t percent) noexcept;
    bool requestMapShare(const std::string& hash) noexcept;
    bool joinRunningRound() noexcept;

private:
    struct PendingRestResult {
        uint64_t attemptId = 0;
        bool ok = false;
        std::string error;
        std::string serverUrl;
        uint16_t udpPort = 0;
        std::string roomCode;
        std::string hostKey;
    };

    struct WorkerSlot {
        std::thread thread;
        std::shared_ptr<std::atomic<bool>> finished;
    };

    void launchRestWork(uint64_t attemptId, std::function<PendingRestResult()> work) noexcept;
    void reapFinishedWorkers() noexcept;
    void handleRestCompletion(const PendingRestResult& res) noexcept;
    void connectAndJoin(const std::string& serverUrl,
                        uint16_t udpPort,
                        const std::string& roomCode,
                        const std::string& hostKey) noexcept;
    void disconnectInternal(bool sendLeave) noexcept;

    void handleEnetEvent(const xc::core::EnetEvent& ev) noexcept;
    void handleDecodedPacket(const xc::protocol::Packet& packet) noexcept;
    void handleWelcome(const xc::protocol::WelcomePacket& pkt) noexcept;
    void handleErrorPacket(const xc::protocol::ErrorPacket& pkt) noexcept;
    void handlePong(const xc::protocol::PongPacket& pkt) noexcept;
    void handleRoomState(const xc::protocol::RoomStatePacket& pkt) noexcept;
    void handleLoadLevel(const xc::protocol::LoadLevelPacket& pkt) noexcept;
    void handleLevelStart(const xc::protocol::LevelStartPacket& pkt) noexcept;
    void handleResults(const xc::protocol::ResultsPacket& pkt) noexcept;

    void sendPingIfDue(int64_t nowMs) noexcept;
    void sendHello() noexcept;
    void sendClientMods() noexcept;

    template <typename TPacket>
    bool sendPacket(const TPacket& packet) noexcept;

    void publishSnapshot() noexcept;
    void notifyRoomChanged() noexcept;
    void notifyConfigChanged() noexcept;
    void notifyError(const std::string& message) noexcept;
    void syncRoomContext() noexcept;
    void clearRoomContext() noexcept;
    void sortPlayersLocked() noexcept;
    bool sendRoomSettingsPacket(const xc::protocol::RoomSettings& settings) noexcept;
    bool sendRoomRulesPacket(const std::vector<std::string>& normalizedMods) noexcept;
    void tryApplyPendingHostDefaults() noexcept;

    MultiplayerConfig config_;
    PlayerIdentity identity_;
    RestClient restClient_;
    SessionCallbacks callbacks_;
    xc::core::RoomContext* roomContext_ = nullptr;

    xc::core::EnetClient enetClient_;
    xc::protocol::PacketSerializer serializer_;
    xc::protocol::ClockSyncEstimator clockSync_;

    // Authoritative state mutated only on the tick() thread; mirrored under snapshotMutex_.
    RoomSnapshot state_;
    mutable std::mutex snapshotMutex_;
    RoomSnapshot publishedSnapshot_;

    std::string activeServerUrl_;
    std::string pendingJoinCode_;
    std::string pendingJoinHostKey_;
    std::optional<xc::protocol::ErrorPacket> pendingFatalError_;
    xc::protocol::MapAvailability localMapAvailability_ = xc::protocol::MapAvailability::Unknown;
    int lastMapProgressSent_ = -1;
    int64_t lastMapProgressMonoMs_ = 0;
    std::optional<xc::protocol::AvatarLook> localAvatarLook_;
    bool resultSentForCurrentRound_ = false;
    bool pendingHostDefaultsApply_ = false;

    int pingsSent_ = 0;
    int64_t nextPingMonoMs_ = 0;
    int64_t lastServerPacketMonoMs_ = 0;
    int64_t fallbackClockOffsetMs_ = 0;
    bool hasFallbackClockOffset_ = false;

    std::atomic<uint64_t> connectAttemptId_{0};
    std::atomic<bool> shuttingDown_{false};

    std::mutex restMutex_;
    std::deque<PendingRestResult> pendingRestResults_;
    std::vector<WorkerSlot> workers_;
};

}  // namespace xc::multiplayer
