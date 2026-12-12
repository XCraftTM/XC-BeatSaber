#pragma once

#include <array>
#include <cstddef>
#include <cstdint>
#include <optional>
#include <string>
#include <string_view>
#include <vector>

#include "xc/protocol/protocol_info.hpp"
#include "xc/protocol/reader.hpp"
#include "xc/protocol/result.hpp"
#include "xc/protocol/writer.hpp"

namespace xc::protocol {

enum class Difficulty : uint8_t {
    Easy = 0,
    Normal = 1,
    Hard = 2,
    Expert = 3,
    ExpertPlus = 4,
};

enum class DifficultyMask : uint8_t {
    None = 0,
    Easy = 1 << 0,
    Normal = 1 << 1,
    Hard = 1 << 2,
    Expert = 1 << 3,
    ExpertPlus = 1 << 4,
    All = Easy | Normal | Hard | Expert | ExpertPlus,
};

constexpr DifficultyMask operator|(DifficultyMask a, DifficultyMask b) noexcept {
    return static_cast<DifficultyMask>(static_cast<uint8_t>(a) | static_cast<uint8_t>(b));
}

constexpr DifficultyMask operator&(DifficultyMask a, DifficultyMask b) noexcept {
    return static_cast<DifficultyMask>(static_cast<uint8_t>(a) & static_cast<uint8_t>(b));
}

constexpr bool DifficultyMaskContains(DifficultyMask mask, Difficulty difficulty) noexcept {
    return (static_cast<uint8_t>(mask) & (1u << static_cast<uint8_t>(difficulty))) != 0;
}

enum class ErrorCode : uint16_t {
    Unknown = 0,
    IncompatibleProtocol = 1,
    HandshakeRequired = 2,
    InvalidPacket = 3,
    RateLimited = 4,
    ServerFull = 5,
    RoomNotFound = 10,
    RoomFull = 11,
    NotHost = 12,
    NotInRoom = 13,
    AlreadyInRoom = 14,
    InvalidState = 15,
    MapNotReady = 16,
    NotAllReady = 17,
    PlayerNotFound = 18,
    Kicked = 19,
    NoLevelSelected = 20,
    RoundCancelled = 21,
    ForbiddenMods = 22,
    Replaced = 23,
    Banned = 24,
    Timeout = 25,
};

enum class LevelEndReason : uint8_t {
    Cleared = 0,
    Failed = 1,
    Quit = 2,
    DidNotFinish = 3,
};

enum class MapAvailability : uint8_t {
    Unknown = 0,
    Downloading = 1,
    Ready = 2,
    Unavailable = 3,
    MissingMods = 4,
    NeedsDownload = 5,
};

enum class ModifierFlags : uint32_t {
    None = 0,
    NoFail = 1u << 0,
    InstaFail = 1u << 1,
    BatteryEnergy = 1u << 2,
    NoBombs = 1u << 3,
    NoWalls = 1u << 4,
    NoArrows = 1u << 5,
    GhostNotes = 1u << 6,
    DisappearingArrows = 1u << 7,
    SmallNotes = 1u << 8,
    ProMode = 1u << 9,
    StrictAngles = 1u << 10,
    ZenMode = 1u << 11,
};

constexpr ModifierFlags operator|(ModifierFlags a, ModifierFlags b) noexcept {
    return static_cast<ModifierFlags>(static_cast<uint32_t>(a) | static_cast<uint32_t>(b));
}

constexpr ModifierFlags operator&(ModifierFlags a, ModifierFlags b) noexcept {
    return static_cast<ModifierFlags>(static_cast<uint32_t>(a) & static_cast<uint32_t>(b));
}

enum class NoteResult : uint8_t {
    GoodCut = 0,
    BadCut = 1,
    Miss = 2,
    BombHit = 3,
};

enum class Platform : uint8_t {
    Unknown = 0,
    Steam = 1,
    Oculus = 2,
};

enum class PlayerLayout : uint8_t {
    Lanes = 0,
    Gallery = 1,
    Front = 2,
};

enum class PlayerLeftReason : uint8_t {
    Left = 0,
    Kicked = 1,
    Disconnected = 2,
    Banned = 3,
};

enum class RoomKind : uint8_t {
    Custom = 0,
    QuickPlay = 1,
};

enum class RoomPhase : uint8_t {
    Lobby = 0,
    Loading = 1,
    Playing = 2,
};

enum class SongPickMode : uint8_t {
    HostPicks = 0,
    Vote = 1,
    RoundRobin = 2,
    RandomPlayer = 3,
};

enum class SongSpeed : uint8_t {
    Normal = 0,
    Faster = 1,
    Slower = 2,
    SuperFast = 3,
};

enum class StartStage : uint8_t {
    None = 0,
    WaitingForMaps = 1,
    Countdown = 2,
};

template <>
struct EnumValidator<Difficulty> {
    static constexpr bool IsValid(uint8_t v) noexcept { return v <= static_cast<uint8_t>(Difficulty::ExpertPlus); }
};

template <>
struct EnumValidator<LevelEndReason> {
    static constexpr bool IsValid(uint8_t v) noexcept { return v <= static_cast<uint8_t>(LevelEndReason::DidNotFinish); }
};

template <>
struct EnumValidator<MapAvailability> {
    static constexpr bool IsValid(uint8_t v) noexcept { return v <= static_cast<uint8_t>(MapAvailability::NeedsDownload); }
};

template <>
struct EnumValidator<NoteResult> {
    static constexpr bool IsValid(uint8_t v) noexcept { return v <= static_cast<uint8_t>(NoteResult::BombHit); }
};

template <>
struct EnumValidator<Platform> {
    static constexpr bool IsValid(uint8_t v) noexcept { return v <= static_cast<uint8_t>(Platform::Oculus); }
};

template <>
struct EnumValidator<PlayerLayout> {
    static constexpr bool IsValid(uint8_t v) noexcept { return v <= static_cast<uint8_t>(PlayerLayout::Front); }
};

template <>
struct EnumValidator<PlayerLeftReason> {
    static constexpr bool IsValid(uint8_t v) noexcept { return v <= static_cast<uint8_t>(PlayerLeftReason::Banned); }
};

template <>
struct EnumValidator<RoomKind> {
    static constexpr bool IsValid(uint8_t v) noexcept { return v <= static_cast<uint8_t>(RoomKind::QuickPlay); }
};

template <>
struct EnumValidator<RoomPhase> {
    static constexpr bool IsValid(uint8_t v) noexcept { return v <= static_cast<uint8_t>(RoomPhase::Playing); }
};

template <>
struct EnumValidator<SongPickMode> {
    static constexpr bool IsValid(uint8_t v) noexcept { return v <= static_cast<uint8_t>(SongPickMode::RandomPlayer); }
};

template <>
struct EnumValidator<SongSpeed> {
    static constexpr bool IsValid(uint8_t v) noexcept { return v <= static_cast<uint8_t>(SongSpeed::SuperFast); }
};

template <>
struct EnumValidator<StartStage> {
    static constexpr bool IsValid(uint8_t v) noexcept { return v <= static_cast<uint8_t>(StartStage::Countdown); }
};

struct AvatarLookEntry {
    uint32_t typeHash = 0;
    std::vector<uint8_t> data;
};

struct AvatarLook {
    static constexpr size_t kMaxEntries = 4;
    static constexpr size_t kMaxEntryBytes = 1024;
    static constexpr size_t kMaxSizeBytes = 2 + kMaxEntries * (4 + 2 + kMaxEntryBytes);

    std::vector<AvatarLookEntry> entries;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] static Result<AvatarLook> Read(XcReader& reader);
};

struct LevelRef {
    static constexpr size_t kMaxLevelIdLength = 128;
    static constexpr size_t kMaxCharacteristicLength = 32;
    static constexpr size_t kMaxSizeBytes = 2 + kMaxLevelIdLength * 3 + 2 + kMaxCharacteristicLength * 3 + 1;
    static constexpr std::string_view kCustomLevelPrefix = "custom_level_";
    static constexpr size_t kCustomHashLength = 40;

    std::string levelId;
    std::string characteristic = "Standard";
    Difficulty difficulty = Difficulty::Easy;

    [[nodiscard]] std::optional<std::string> CustomLevelHash() const;
    [[nodiscard]] static bool IsValidCustomHash(std::string_view hash) noexcept;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] static Result<LevelRef> Read(XcReader& reader);
};

struct LevelSelection {
    static constexpr size_t kMaxDisplayTextLength = 96;
    static constexpr size_t kMaxRequiredCapabilities = 16;
    static constexpr size_t kMaxCapabilityLength = 64;
    static constexpr size_t kMaxSizeBytes = LevelRef::kMaxSizeBytes + 3 * (2 + kMaxDisplayTextLength * 3) + 4 + 1;
    static constexpr size_t kMaxRequiredCapabilitiesBytes =
        2 + kMaxRequiredCapabilities * (2 + kMaxCapabilityLength * 3);

    LevelRef level;
    std::string songName;
    std::string songAuthor;
    std::string mapper;
    ModifierFlags modifiers = ModifierFlags::None;
    SongSpeed songSpeed = SongSpeed::Normal;
    std::vector<std::string> requiredCapabilities;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status WriteRequirements(XcWriter& writer) const;
    [[nodiscard]] static Result<LevelSelection> Read(XcReader& reader);
    [[nodiscard]] Status ReadRequirements(XcReader& reader);
};

struct NoteEvent {
    static constexpr size_t kSizeBytes = 4 + 1 + 1 + 1 + 1 + 2;

    float noteTimeSec = 0.0f;
    uint8_t lineIndex = 0;
    uint8_t lineLayer = 0;
    uint8_t color = 0;
    NoteResult result = NoteResult::GoodCut;
    uint16_t score = 0;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] static Result<NoteEvent> Read(XcReader& reader);
};

struct PlayerInfo {
    static constexpr size_t kMaxSizeBytes =
        4 + 2 + ProtocolInfo::kMaxUserIdLength * 3 + 2 + ProtocolInfo::kMaxPlayerNameLength * 3 + 1;

    int32_t playerId = 0;
    std::string userId;
    std::string name;
    Platform platform = Platform::Unknown;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] static Result<PlayerInfo> Read(XcReader& reader);
};

struct PlayerOptions {
    static constexpr size_t kSizeBytes = 1 + 1 + 1 + 4;

    bool hasDifficulty = false;
    Difficulty difficulty = Difficulty::Easy;
    bool hasModifiers = false;
    ModifierFlags modifiers = ModifierFlags::None;

    [[nodiscard]] bool IsEmpty() const noexcept { return !hasDifficulty && !hasModifiers; }

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] static Result<PlayerOptions> Read(XcReader& reader);
};

struct PlayerPose {
    static constexpr size_t kSizeBytes = 3 * 7 * 4;
    static constexpr float kMaxPositionMetres = 50.0f;

    static constexpr std::array<float, 7> Identity() noexcept {
        return {0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 1.0f};
    }

    std::array<float, 7> head = Identity();
    std::array<float, 7> leftHand = Identity();
    std::array<float, 7> rightHand = Identity();

    [[nodiscard]] bool IsValid() const noexcept;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] static Result<PlayerPose> Read(XcReader& reader);
};

struct ScoreSnapshot {
    static constexpr uint16_t kMaxAccuracyBasisPoints = 10000;
    static constexpr size_t kSizeBytes = 4 + 2 + 4 + 4 + 4 + 1;

    int32_t score = 0;
    uint16_t accuracyBasisPoints = 0;
    int32_t combo = 0;
    int32_t misses = 0;
    int32_t songTimeMs = 0;
    uint8_t energyPercent = 0;

    [[nodiscard]] bool IsValid() const noexcept {
        return score >= 0 && combo >= 0 && misses >= 0 && songTimeMs >= 0 &&
               accuracyBasisPoints <= kMaxAccuracyBasisPoints && energyPercent <= 100;
    }

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] static Result<ScoreSnapshot> Read(XcReader& reader);
};

struct PlayerResult {
    static constexpr size_t kMaxSizeBytes = 4 + 2 + ProtocolInfo::kMaxPlayerNameLength * 3 + 1 + 4 + 2 + 4 + 4;

    int32_t playerId = 0;
    std::string playerName;
    LevelEndReason endReason = LevelEndReason::Cleared;
    int32_t score = 0;
    uint16_t accuracyBasisPoints = 0;
    int32_t misses = 0;
    int32_t maxCombo = 0;

    [[nodiscard]] bool IsValid() const noexcept {
        return score >= 0 && misses >= 0 && maxCombo >= 0 &&
               accuracyBasisPoints <= ScoreSnapshot::kMaxAccuracyBasisPoints;
    }

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] static Result<PlayerResult> Read(XcReader& reader);
};

struct RoomPlayer {
    static constexpr size_t kMaxSizeBytes = PlayerInfo::kMaxSizeBytes + 2;

    PlayerInfo info;
    bool isReady = false;
    MapAvailability mapAvailability = MapAvailability::Unknown;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] static Result<RoomPlayer> Read(XcReader& reader);
};

struct RoomSettings {
    static constexpr uint16_t kMinResultsTimeoutSec = 0;
    static constexpr uint16_t kMaxResultsTimeoutSec = 120;
    static constexpr uint16_t kDefaultResultsTimeoutSec = 10;
    static constexpr uint8_t kMinMaxPlayers = 2;
    static constexpr size_t kSizeBytes = 1 + 2 + 1;
    static constexpr size_t kExtrasSizeBytes = 1 + 1;
    static constexpr size_t kExtras2SizeBytes = 1 + 1 + 1 + 1 + 1;
    static constexpr uint8_t kDefaultCountdownSec = 5;
    static constexpr uint8_t kMaxCountdownSec = 30;

    uint8_t maxPlayers = static_cast<uint8_t>(ProtocolInfo::kMaxPlayersPerRoom);
    uint16_t resultsTimeoutSec = kDefaultResultsTimeoutSec;
    bool allowScoreSubmission = false;
    bool isPublic = false;
    PlayerLayout layout = PlayerLayout::Lanes;
    uint8_t countdownSec = kDefaultCountdownSec;
    bool skipResults = false;
    SongPickMode songSelection = SongPickMode::HostPicks;
    bool perPlayerDifficulty = false;
    bool perPlayerModifiers = false;

    [[nodiscard]] RoomSettings Clamped(int serverMaxPlayers) const noexcept;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] Status WriteExtras(XcWriter& writer) const;
    [[nodiscard]] Status WriteExtras2(XcWriter& writer) const;

    [[nodiscard]] static Result<RoomSettings> Read(XcReader& reader);
    [[nodiscard]] Status ReadExtras(XcReader& reader);
    [[nodiscard]] Status ReadExtras2(XcReader& reader);
};

struct Suggestion {
    static constexpr size_t kMaxSizeBytes = 1 + LevelSelection::kMaxSizeBytes + 1 + 4 + 1;

    std::optional<LevelSelection> level;
    bool hasModifiers = false;
    ModifierFlags modifiers = ModifierFlags::None;
    SongSpeed songSpeed = SongSpeed::Normal;

    [[nodiscard]] bool IsEmpty() const noexcept { return !level.has_value() && !hasModifiers; }

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] static Result<Suggestion> Read(XcReader& reader);
};

struct VoicePeer {
    static constexpr size_t kMaxSizeBytes = 4 + 2 + ProtocolInfo::kMaxPlayerNameLength * 3 + 1;

    int32_t peerId = 0;
    std::string displayName;
    bool isMuted = false;

    [[nodiscard]] Status Write(XcWriter& writer) const;
    [[nodiscard]] static Result<VoicePeer> Read(XcReader& reader);
};

}  // namespace xc::protocol
