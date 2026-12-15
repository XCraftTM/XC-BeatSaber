#pragma once

#include <cstdint>
#include <optional>
#include <string>
#include <vector>

#include "xc/core/config.hpp"
#include "xc/protocol/models.hpp"

namespace xc::multiplayer {

/// Spectator camera position relative to the watched player's platform.
enum class SpectateViewMode : uint8_t {
    FromRight = 0,
    FromLeft = 1,
    Behind = 2,
    Pov = 3,
};

/// Where the floating live ranking panel sits during a round, relative to the player's platform.
enum class LiveRankingPosition : uint8_t {
    FarLeft = 0,
    Left = 1,
    Right = 2,
    FarRight = 3,
    Top = 4,
    TopLeft = 5,
    TopRight = 6,
    BottomLeft = 7,
    BottomRight = 8,
    BelowCombo = 9,
    BelowMultiplier = 10,
    Floor = 11,
    FloorLeft = 12,
    FloorRight = 13,
    Off = 14,
};

/// Pose of the live ranking panel: centre in metres (platform space), rotation in degrees, scale & alignment.
struct LiveRankingPose {
    float xM = 0.0f;
    float yM = 0.0f;
    float zM = 0.0f;
    float pitchDeg = 0.0f;
    float yawDeg = 0.0f;
    float scale = 1.0f;
    bool centered = false;
};

struct MultiplayerConfig;

/// Config name of a position, as the PC config writes it ("FarLeft", "Left", "Floor", ...).
const char* liveRankingPositionName(LiveRankingPosition position) noexcept;

/// Case-insensitive and ignoring spaces ("Far right" == "FarRight", "Hidden" == "Off"); unknown names give FarLeft.
LiveRankingPosition parseLiveRankingPosition(const std::string& name) noexcept;

/// True when position places the panel on the floor.
bool isFloorLiveRankingPosition(LiveRankingPosition position) noexcept;

/// True when text should be horizontally centered (Top / Floor presets).
bool isCenteredLiveRankingPosition(LiveRankingPosition position) noexcept;

/// Base panel pose for a preset (before relative offsets); matches LiveRankingPlacement.cs on PC.
LiveRankingPose liveRankingPose(LiveRankingPosition position) noexcept;

/// Final resolved pose after applying relative X/Y/Z, tilt, floor-Y clamp, and scale from config.
LiveRankingPose resolveLiveRankingPose(const MultiplayerConfig& config) noexcept;

/// Persisted XC Multiplayer settings (mirrors PC XC.Multiplayer.Config.MultiplayerConfig).
/// Stored at ModData/com.beatgames.beatsaber/Configs/XC.Multiplayer.json.
struct MultiplayerConfig {
    static constexpr const char* kFileName = "XC.Multiplayer.json";

    /// REST base URL of the XC server; the UDP host is derived from it.
    std::string serverUrl = xc::core::kDefaultServerUrl;

    /// Live score update rate sent to the server (Hz).
    int scoreSendRateHz = 4;

    /// Lead buffer (seconds) when joining a running round mid-song.
    float jumpInLoadBufferSec = 1.5f;

    /// Delay (seconds) applied to remote players' replays/avatars/lanes so note events arrive in time.
    float replayDelaySec = 0.35f;

    /// Volume of the round's song in the lobby (0..1; 0 disables it).
    float lobbyMusicVolume = 0.8f;

    /// Head/hand pose transmission rate (Hz).
    int poseSendRateHz = 30;

    /// Render remote players as avatars.
    bool showAvatars = true;

    /// Pulse remote players' lanes on note hits.
    bool showOtherPlayersNotes = true;

    /// Main menu "Online" button opens XC Multiplayer instead of vanilla multiplayer.
    bool replaceOnlineButton = true;
    bool compactMenus = false;

    /// Spectator camera position while watching a round (Right, Left, Back, POV).
    SpectateViewMode spectateView = SpectateViewMode::FromRight;

    /// Hide all multiplayer avatars while spectating a round.
    bool hideSpectateAvatars = false;

    /// Where the live ranking panel floats during a round (15 presets including Floor & Off).
    LiveRankingPosition liveRankingPosition = LiveRankingPosition::FarLeft;

    /// Relative horizontal offset (left/right, metres, -2.5..+2.5) from the chosen preset.
    float liveRankingOffsetX = 0.0f;

    /// Relative vertical offset (down/up, metres, -2.0..+2.0) from the chosen preset.
    float liveRankingOffsetY = 0.0f;

    /// Relative depth offset (closer/further, metres, -2.0..+3.0) — also slides Floor presets forward/back.
    float liveRankingOffsetZ = 0.0f;

    /// Relative pitch tilt offset in degrees (-45..+45) added to the preset's base pitch.
    float liveRankingTiltDeg = 0.0f;

    /// Uniform scale multiplier for the live scoreboard (0.50..1.60; 1.0 = default).
    float liveRankingScale = 1.0f;

    /// Personal in-level remote player placement (Front default, Lanes, or Gallery) — 1:1 parity with PC.
    xc::protocol::PlayerLayout arenaLayout = xc::protocol::PlayerLayout::Front;

    /// Last Quick Play difficulty filter bitmask (Easy=1 .. Expert+=16, 0=all).
    uint8_t quickPlayDifficulties = 0;

    /// Host's last custom-room settings (left MULTIPLAYER tab), re-applied whenever the player
    /// creates a custom room or becomes host of one. IsPublic and MaxPlayers are never overwritten.
    std::optional<xc::protocol::RoomSettings> roomDefaults;

    /// Host's last blocked mod list (#5), re-applied alongside roomDefaults when creating/becoming host.
    std::optional<std::vector<std::string>> roomForbiddenMods;

    /// Clamps numeric fields and validates serverUrl into safe runtime bounds.
    void sanitize() noexcept;
};

/// Returns true when any persisted host setting (excluding isPublic/maxPlayers) differs between a and b.
bool hasRememberedRoomSettingsChanged(const xc::protocol::RoomSettings& a,
                                      const xc::protocol::RoomSettings& b) noexcept;

/// Copies and clamps settings for disk storage (always keeping isPublic false).
xc::protocol::RoomSettings sanitizeRoomDefaultsForStorage(const xc::protocol::RoomSettings& settings) noexcept;

/// Trims, drops empty/too-long entries, case-insensitively deduplicates, and caps blocked mod IDs.
std::vector<std::string> normalizeForbiddenModIds(const std::vector<std::string>& mods);

/// Merges saved defaults onto current room settings while preserving isPublic and maxPlayers.
/// Returns std::nullopt when the room already matches the saved defaults.
std::optional<xc::protocol::RoomSettings> mergeRoomDefaultsForRoom(
    const xc::protocol::RoomSettings& current,
    const std::optional<xc::protocol::RoomSettings>& saved) noexcept;

/// Returns normalized blocked mod IDs to send when saved is set and differs from current.
std::optional<std::vector<std::string>> buildRulesToApplyForRoom(
    const std::vector<std::string>& current,
    const std::optional<std::vector<std::string>>& saved);

/// Loads MultiplayerConfig from disk. Missing or corrupt JSON safely falls back to defaults.
MultiplayerConfig loadMultiplayerConfig(const std::string& filePath) noexcept;

/// Atomically writes MultiplayerConfig to disk (.tmp + rename). Returns true on success.
bool saveMultiplayerConfig(const std::string& filePath, const MultiplayerConfig& config) noexcept;

}  // namespace xc::multiplayer
