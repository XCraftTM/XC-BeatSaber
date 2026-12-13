#pragma once

#include <cstddef>
#include <cstdint>
#include <optional>
#include <string>
#include <variant>
#include <vector>

#include "xc/protocol/models.hpp"
#include "xc/protocol/protocol_info.hpp"
#include "xc/protocol/reader.hpp"
#include "xc/protocol/result.hpp"
#include "xc/protocol/voice_channel_key.hpp"
#include "xc/protocol/writer.hpp"

namespace xc::protocol {

enum class DeliveryChannel : uint8_t {
    ReliableOrdered = 0,
    ReliableUnordered = 1,
    Sequenced = 2,
    Voice = 3,
};

enum class PacketId : uint16_t {
    Hello = 1,
    Welcome = 2,
    Error = 3,
    Ping = 4,
    Pong = 5,
    ClientMods = 6,
    SetAvatarLook = 7,

    JoinRoom = 20,
    RoomState = 21,
    PlayerJoined = 22,
    PlayerLeft = 23,
    LeaveRoom = 24,
    SetPlayerState = 25,
    PlayerStateChanged = 26,
    SelectLevel = 27,
    RoomSettings = 28,
    KickPlayer = 29,
    TransferHost = 30,
    HostChanged = 31,
    RoomRules = 32,
    Suggest = 33,
    PlayerSuggestion = 34,
    PlayerAvatarLook = 35,
    RerollCode = 36,
    RoomCodeChanged = 37,
    RoomCountdown = 38,
    PlayerPings = 39,
    PickerChanged = 40,
    SetPlayerOptions = 41,
    PlayerOptions = 42,
    MapProgress = 43,
    PlayerMapProgress = 44,
    RequestMapShare = 45,
    MapShareStatus = 46,
    UploadMapShare = 47,
    CancelStart = 48,
    BanPlayer = 49,

    StartRequest = 60,
    LoadLevel = 61,
    LevelLoaded = 62,
    LevelStart = 63,
    ScoreUpdate = 64,
    PlayerScore = 65,
    LevelFinished = 66,
    Results = 67,
    JoinRound = 68,
    PoseUpdate = 69,
    PlayerPose = 70,
    NoteEvents = 71,
    PlayerNoteEvents = 72,
    StopRound = 73,

    JoinVoiceChannel = 90,
    LeaveVoiceChannel = 91,
    VoiceChannelState = 92,
    VoicePeerJoined = 93,
    VoicePeerLeft = 94,
    VoiceMuteState = 95,
    VoiceAudio = 96,
};

// ---------------- Connection (1-19) ----------------

struct HelloPacket {
    static constexpr PacketId kId = PacketId::Hello;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxModVersionLength = 32;
    static constexpr size_t kMaxCapabilities = 16;
    static constexpr size_t kMaxCapabilityLength = 64;
    static constexpr size_t kPlayerInfoStrings =
        2 + ProtocolInfo::kMaxUserIdLength * 3 + 2 + ProtocolInfo::kMaxPlayerNameLength * 3;
    static constexpr size_t kMaxPayloadSizeBytes =
        2 + (2 + kMaxModVersionLength * 3) + kPlayerInfoStrings + 1 + 2 +
        kMaxCapabilities * (2 + kMaxCapabilityLength * 3);

    uint16_t protocolVersion = 0;
    std::string modVersion;
    std::string userId;
    std::string userName;
    Platform platform = Platform::Unknown;
    std::vector<std::string> capabilities;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct WelcomePacket {
    static constexpr PacketId kId = PacketId::Welcome;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxServerVersionLength = 32;
    static constexpr size_t kMaxPayloadSizeBytes = 4 + 2 + kMaxServerVersionLength * 3 + 8;

    int32_t playerId = 0;
    std::string serverVersion;
    int64_t serverTimeMs = 0;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct ErrorPacket {
    static constexpr PacketId kId = PacketId::Error;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxMessageLength = 256;
    static constexpr size_t kMaxPayloadSizeBytes = 2 + 2 + kMaxMessageLength * 3 + 1;

    ErrorCode code = ErrorCode::Unknown;
    std::string message;
    bool isFatal = false;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct PingPacket {
    static constexpr PacketId kId = PacketId::Ping;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableUnordered;
    static constexpr size_t kMaxPayloadSizeBytes = 8;

    int64_t clientTimeMs = 0;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct PongPacket {
    static constexpr PacketId kId = PacketId::Pong;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableUnordered;
    static constexpr size_t kMaxPayloadSizeBytes = 8 + 8;

    int64_t clientTimeMs = 0;
    int64_t serverTimeMs = 0;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct ClientModsPacket {
    static constexpr PacketId kId = PacketId::ClientMods;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxMods = 200;
    static constexpr size_t kMaxPayloadSizeBytes = 2 + kMaxMods * (2 + ProtocolInfo::kMaxModIdLength * 3);

    std::vector<std::string> modIds;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct SetAvatarLookPacket {
    static constexpr PacketId kId = PacketId::SetAvatarLook;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = AvatarLook::kMaxSizeBytes;

    AvatarLook look;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

// ---------------- Lobby (20-59) ----------------

struct JoinRoomPacket {
    static constexpr PacketId kId = PacketId::JoinRoom;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxHostKeyLength = 64;
    static constexpr size_t kMaxPayloadSizeBytes =
        2 + ProtocolInfo::kRoomCodeLength * 3 + 2 + kMaxHostKeyLength * 3;

    std::string roomCode;
    std::string hostKey;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct RoomStatePacket {
    static constexpr PacketId kId = PacketId::RoomState;
    static constexpr uint8_t kVersion = 6;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxVoiceTokenLength = 48;
    static constexpr size_t kMaxPayloadSizeBytes =
        2 + ProtocolInfo::kRoomCodeLength * 3 + 1 + 4 + RoomSettings::kSizeBytes + 1 +
        LevelSelection::kMaxSizeBytes + 2 + ProtocolInfo::kMaxPlayersPerRoom * RoomPlayer::kMaxSizeBytes + 8 +
        RoomSettings::kExtrasSizeBytes + 1 + 1 + 1 + 8 + RoomSettings::kExtras2SizeBytes + 4 +
        2 + ProtocolInfo::kMaxForbiddenMods * (2 + ProtocolInfo::kMaxModIdLength * 3) +
        2 + ProtocolInfo::kMaxPlayersPerRoom * 4 +
        2 + kMaxVoiceTokenLength * 3 +
        LevelSelection::kMaxRequiredCapabilitiesBytes;

    std::string roomCode;
    RoomPhase phase = RoomPhase::Lobby;
    int32_t hostPlayerId = 0;
    RoomSettings settings;
    std::optional<LevelSelection> selection;
    std::vector<RoomPlayer> players;
    int64_t roundStartTimeServerMs = 0;
    std::vector<std::string> forbiddenModIds;
    std::vector<int32_t> ruleViolatorIds;
    RoomKind kind = RoomKind::Custom;
    DifficultyMask difficulties = DifficultyMask::All;
    StartStage startStage = StartStage::None;
    int64_t countdownEndServerMs = 0;
    int32_t pickerPlayerId = 0;
    std::string voiceToken;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct PlayerJoinedPacket {
    static constexpr PacketId kId = PacketId::PlayerJoined;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = RoomPlayer::kMaxSizeBytes;

    RoomPlayer player;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct PlayerLeftPacket {
    static constexpr PacketId kId = PacketId::PlayerLeft;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 4 + 1;

    int32_t playerId = 0;
    PlayerLeftReason reason = PlayerLeftReason::Left;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct LeaveRoomPacket {
    static constexpr PacketId kId = PacketId::LeaveRoom;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 0;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct SetPlayerStatePacket {
    static constexpr PacketId kId = PacketId::SetPlayerState;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 1 + 1;

    bool isReady = false;
    MapAvailability mapAvailability = MapAvailability::Unknown;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct PlayerStateChangedPacket {
    static constexpr PacketId kId = PacketId::PlayerStateChanged;
    static constexpr uint8_t kVersion = 2;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 4 + 1 + 1 + 1;

    int32_t playerId = 0;
    bool isReady = false;
    MapAvailability mapAvailability = MapAvailability::Unknown;
    bool violatesRules = false;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct SelectLevelPacket {
    static constexpr PacketId kId = PacketId::SelectLevel;
    static constexpr uint8_t kVersion = 2;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes =
        LevelSelection::kMaxSizeBytes + LevelSelection::kMaxRequiredCapabilitiesBytes;

    LevelSelection selection;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct RoomSettingsPacket {
    static constexpr PacketId kId = PacketId::RoomSettings;
    static constexpr uint8_t kVersion = 3;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes =
        RoomSettings::kSizeBytes + RoomSettings::kExtrasSizeBytes + RoomSettings::kExtras2SizeBytes;

    RoomSettings settings;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct KickPlayerPacket {
    static constexpr PacketId kId = PacketId::KickPlayer;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 4;

    int32_t playerId = 0;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct TransferHostPacket {
    static constexpr PacketId kId = PacketId::TransferHost;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 4;

    int32_t playerId = 0;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct HostChangedPacket {
    static constexpr PacketId kId = PacketId::HostChanged;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 4;

    int32_t hostPlayerId = 0;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct RoomRulesPacket {
    static constexpr PacketId kId = PacketId::RoomRules;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes =
        2 + ProtocolInfo::kMaxForbiddenMods * (2 + ProtocolInfo::kMaxModIdLength * 3);

    std::vector<std::string> forbiddenModIds;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct SuggestPacket {
    static constexpr PacketId kId = PacketId::Suggest;
    static constexpr uint8_t kVersion = 2;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = Suggestion::kMaxSizeBytes + LevelSelection::kMaxRequiredCapabilitiesBytes;

    Suggestion suggestion;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct PlayerSuggestionPacket {
    static constexpr PacketId kId = PacketId::PlayerSuggestion;
    static constexpr uint8_t kVersion = 2;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 4 + Suggestion::kMaxSizeBytes + LevelSelection::kMaxRequiredCapabilitiesBytes;

    int32_t playerId = 0;
    Suggestion suggestion;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct PlayerAvatarLookPacket {
    static constexpr PacketId kId = PacketId::PlayerAvatarLook;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 4 + AvatarLook::kMaxSizeBytes;

    int32_t playerId = 0;
    AvatarLook look;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct RerollCodePacket {
    static constexpr PacketId kId = PacketId::RerollCode;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 0;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct RoomCodeChangedPacket {
    static constexpr PacketId kId = PacketId::RoomCodeChanged;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 2 + ProtocolInfo::kRoomCodeLength * 3;

    std::string roomCode;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct RoomCountdownPacket {
    static constexpr PacketId kId = PacketId::RoomCountdown;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 1 + 8;

    StartStage stage = StartStage::None;
    int64_t endServerMs = 0;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct PlayerPingEntry {
    int32_t playerId = 0;
    uint16_t roundTripMs = 0;
};

struct PlayerPingsPacket {
    static constexpr PacketId kId = PacketId::PlayerPings;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 2 + ProtocolInfo::kMaxPlayersPerRoom * (4 + 2);

    std::vector<PlayerPingEntry> pings;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct PickerChangedPacket {
    static constexpr PacketId kId = PacketId::PickerChanged;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 4;

    int32_t playerId = 0;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct SetPlayerOptionsPacket {
    static constexpr PacketId kId = PacketId::SetPlayerOptions;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = PlayerOptions::kSizeBytes;

    PlayerOptions options;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct PlayerOptionsPacket {
    static constexpr PacketId kId = PacketId::PlayerOptions;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 4 + PlayerOptions::kSizeBytes;

    int32_t playerId = 0;
    PlayerOptions options;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct MapProgressPacket {
    static constexpr PacketId kId = PacketId::MapProgress;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::Sequenced;
    static constexpr size_t kMaxPayloadSizeBytes = 1;

    uint8_t percent = 0;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct PlayerMapProgressPacket {
    static constexpr PacketId kId = PacketId::PlayerMapProgress;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::Sequenced;
    static constexpr size_t kMaxPayloadSizeBytes = 4 + 1;

    int32_t playerId = 0;
    uint8_t percent = 0;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct RequestMapSharePacket {
    static constexpr PacketId kId = PacketId::RequestMapShare;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxHashLength = 64;
    static constexpr size_t kMaxTokenLength = 64;
    static constexpr size_t kMaxPayloadSizeBytes = 2 + kMaxHashLength * 3;

    std::string hash;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct MapShareStatusPacket {
    static constexpr PacketId kId = PacketId::MapShareStatus;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 2 + RequestMapSharePacket::kMaxHashLength * 3 + 1;

    std::string hash;
    bool available = false;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct UploadMapSharePacket {
    static constexpr PacketId kId = PacketId::UploadMapShare;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxHashLength = 64;
    static constexpr size_t kMaxTokenLength = 64;
    static constexpr size_t kMaxPayloadSizeBytes = 2 + kMaxHashLength * 3 + 2 + kMaxTokenLength * 3;

    std::string hash;
    std::string token;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct CancelStartPacket {
    static constexpr PacketId kId = PacketId::CancelStart;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 0;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct BanPlayerPacket {
    static constexpr PacketId kId = PacketId::BanPlayer;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 4;

    int32_t playerId = 0;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

// ---------------- Gameplay (60-89) ----------------

struct StartRequestPacket {
    static constexpr PacketId kId = PacketId::StartRequest;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 1;

    bool force = false;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct LoadLevelPacket {
    static constexpr PacketId kId = PacketId::LoadLevel;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes =
        LevelSelection::kMaxSizeBytes + 2 + ProtocolInfo::kMaxPlayersPerRoom * 4 + 8 + 1;

    LevelSelection selection;
    std::vector<int32_t> participantIds;
    int64_t loadDeadlineServerMs = 0;
    bool allowScoreSubmission = false;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct LevelLoadedPacket {
    static constexpr PacketId kId = PacketId::LevelLoaded;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 1;

    bool success = false;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct LevelStartPacket {
    static constexpr PacketId kId = PacketId::LevelStart;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 8 + 2 + ProtocolInfo::kMaxPlayersPerRoom * 4;

    int64_t startTimeServerMs = 0;
    std::vector<int32_t> participantIds;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct ScoreUpdatePacket {
    static constexpr PacketId kId = PacketId::ScoreUpdate;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::Sequenced;
    static constexpr size_t kMaxPayloadSizeBytes = ScoreSnapshot::kSizeBytes;

    ScoreSnapshot score;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct PlayerScorePacket {
    static constexpr PacketId kId = PacketId::PlayerScore;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::Sequenced;
    static constexpr size_t kMaxPayloadSizeBytes = 4 + ScoreSnapshot::kSizeBytes;

    int32_t playerId = 0;
    ScoreSnapshot score;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct LevelFinishedPacket {
    static constexpr PacketId kId = PacketId::LevelFinished;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = PlayerResult::kMaxSizeBytes;

    PlayerResult result;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct ResultsPacket {
    static constexpr PacketId kId = PacketId::Results;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 2 + ProtocolInfo::kMaxPlayersPerRoom * PlayerResult::kMaxSizeBytes;

    std::vector<PlayerResult> results;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct JoinRoundPacket {
    static constexpr PacketId kId = PacketId::JoinRound;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 0;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct PoseUpdatePacket {
    static constexpr PacketId kId = PacketId::PoseUpdate;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::Sequenced;
    static constexpr size_t kMaxPayloadSizeBytes = PlayerPose::kSizeBytes;

    PlayerPose pose;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct PlayerPosePacket {
    static constexpr PacketId kId = PacketId::PlayerPose;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::Sequenced;
    static constexpr size_t kMaxPayloadSizeBytes = 4 + PlayerPose::kSizeBytes;

    int32_t playerId = 0;
    PlayerPose pose;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct NoteEventsPacket {
    static constexpr PacketId kId = PacketId::NoteEvents;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxEvents = 64;
    static constexpr size_t kMaxPayloadSizeBytes = 2 + kMaxEvents * NoteEvent::kSizeBytes;

    std::vector<NoteEvent> events;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct PlayerNoteEventsPacket {
    static constexpr PacketId kId = PacketId::PlayerNoteEvents;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 4 + NoteEventsPacket::kMaxPayloadSizeBytes;

    int32_t playerId = 0;
    std::vector<NoteEvent> events;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct StopRoundPacket {
    static constexpr PacketId kId = PacketId::StopRound;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 0;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

// ---------------- Voice (90-99) ----------------

struct JoinVoiceChannelPacket {
    static constexpr PacketId kId = PacketId::JoinVoiceChannel;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes =
        2 + VoiceChannelKey::kKeyLengthBytes + 2 + ProtocolInfo::kMaxPlayerNameLength * 3 + 1;

    std::vector<uint8_t> channelKey = std::vector<uint8_t>(VoiceChannelKey::kKeyLengthBytes, 0);
    std::string displayName;
    bool isMuted = false;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct LeaveVoiceChannelPacket {
    static constexpr PacketId kId = PacketId::LeaveVoiceChannel;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 0;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct VoiceChannelStatePacket {
    static constexpr PacketId kId = PacketId::VoiceChannelState;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPeersPerChannel = 32;
    static constexpr size_t kMaxPayloadSizeBytes = 2 + kMaxPeersPerChannel * VoicePeer::kMaxSizeBytes;

    std::vector<VoicePeer> peers;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct VoicePeerJoinedPacket {
    static constexpr PacketId kId = PacketId::VoicePeerJoined;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = VoicePeer::kMaxSizeBytes;

    VoicePeer peer;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct VoicePeerLeftPacket {
    static constexpr PacketId kId = PacketId::VoicePeerLeft;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 4;

    int32_t peerId = 0;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct VoiceMuteStatePacket {
    static constexpr PacketId kId = PacketId::VoiceMuteState;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::ReliableOrdered;
    static constexpr size_t kMaxPayloadSizeBytes = 5;

    int32_t peerId = 0;
    bool isMuted = false;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

struct VoiceAudioPacket {
    static constexpr PacketId kId = PacketId::VoiceAudio;
    static constexpr uint8_t kVersion = 1;
    static constexpr DeliveryChannel kChannel = DeliveryChannel::Voice;
    static constexpr size_t kMaxOpusFrameBytes = 512;
    static constexpr size_t kMaxPayloadSizeBytes = 4 + 2 + 2 + kMaxOpusFrameBytes;

    int32_t senderId = 0;
    uint16_t sequence = 0;
    std::vector<uint8_t> opusFrame;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status Read(XcReader& reader, uint8_t version);
};

using Packet = std::variant<
    HelloPacket,
    WelcomePacket,
    ErrorPacket,
    PingPacket,
    PongPacket,
    ClientModsPacket,
    SetAvatarLookPacket,
    JoinRoomPacket,
    RoomStatePacket,
    PlayerJoinedPacket,
    PlayerLeftPacket,
    LeaveRoomPacket,
    SetPlayerStatePacket,
    PlayerStateChangedPacket,
    SelectLevelPacket,
    RoomSettingsPacket,
    KickPlayerPacket,
    TransferHostPacket,
    HostChangedPacket,
    RoomRulesPacket,
    SuggestPacket,
    PlayerSuggestionPacket,
    PlayerAvatarLookPacket,
    RerollCodePacket,
    RoomCodeChangedPacket,
    RoomCountdownPacket,
    PlayerPingsPacket,
    PickerChangedPacket,
    SetPlayerOptionsPacket,
    PlayerOptionsPacket,
    MapProgressPacket,
    PlayerMapProgressPacket,
    RequestMapSharePacket,
    MapShareStatusPacket,
    UploadMapSharePacket,
    CancelStartPacket,
    BanPlayerPacket,
    StartRequestPacket,
    LoadLevelPacket,
    LevelLoadedPacket,
    LevelStartPacket,
    ScoreUpdatePacket,
    PlayerScorePacket,
    LevelFinishedPacket,
    ResultsPacket,
    JoinRoundPacket,
    PoseUpdatePacket,
    PlayerPosePacket,
    NoteEventsPacket,
    PlayerNoteEventsPacket,
    StopRoundPacket,
    JoinVoiceChannelPacket,
    LeaveVoiceChannelPacket,
    VoiceChannelStatePacket,
    VoicePeerJoinedPacket,
    VoicePeerLeftPacket,
    VoiceMuteStatePacket,
    VoiceAudioPacket>;

[[nodiscard]] inline PacketId GetPacketId(const Packet& packet) noexcept {
    return std::visit([](const auto& p) noexcept { return std::decay_t<decltype(p)>::kId; }, packet);
}

[[nodiscard]] inline uint8_t GetPacketVersion(const Packet& packet) noexcept {
    return std::visit([](const auto& p) noexcept { return std::decay_t<decltype(p)>::kVersion; }, packet);
}

[[nodiscard]] inline DeliveryChannel GetPacketChannel(const Packet& packet) noexcept {
    return std::visit([](const auto& p) noexcept { return std::decay_t<decltype(p)>::kChannel; }, packet);
}

[[nodiscard]] inline size_t GetPacketMaxPayloadSizeBytes(const Packet& packet) noexcept {
    return std::visit(
        [](const auto& p) noexcept { return std::decay_t<decltype(p)>::kMaxPayloadSizeBytes; },
        packet);
}

}  // namespace xc::protocol
