#pragma once

#include <cstdint>
#include <string>

#include "xc/core/config.hpp"

namespace xc::multiplayer {

/// Spectator camera position relative to the watched player's platform.
enum class SpectateViewMode : uint8_t {
    FromRight = 0,
    FromLeft = 1,
    Behind = 2,
    Pov = 3,
};

/// Persisted XC Multiplayer settings (mirrors PC XC.Multiplayer.Config.MultiplayerConfig).
/// Stored at ModData/com.beatgames.beatsaber/Configs/XC.Multiplayer.json.
struct MultiplayerConfig {
    static constexpr const char* kFileName = "XC.Multiplayer.json";

    /// REST base URL of the XC server; the UDP host is derived from it.
    std::string serverUrl = xc::core::kDefaultServerUrl;

    /// Live score update rate sent to the server (Hz).
    int scoreSendRateHz = 4;

    /// Lead buffer (seconds) when joining a running round mid-song.
    float jumpInLoadBufferSec = 6.0f;

    /// Delay (seconds) applied to remote players' replays/avatars/lanes so note events arrive in time.
    float replayDelaySec = 0.75f;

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

    /// Spectator camera position while watching a round (Right, Left, Back, POV).
    SpectateViewMode spectateView = SpectateViewMode::FromRight;

    /// Hide all multiplayer avatars while spectating a round.
    bool hideSpectateAvatars = false;

    /// Last Quick Play difficulty filter bitmask (Easy=1 .. Expert+=16, 0=all).
    uint8_t quickPlayDifficulties = 0;

    /// Clamps numeric fields and validates serverUrl into safe runtime bounds.
    void sanitize() noexcept;
};

/// Loads MultiplayerConfig from disk. Missing or corrupt JSON safely falls back to defaults.
MultiplayerConfig loadMultiplayerConfig(const std::string& filePath) noexcept;

/// Atomically writes MultiplayerConfig to disk (.tmp + rename). Returns true on success.
bool saveMultiplayerConfig(const std::string& filePath, const MultiplayerConfig& config) noexcept;

}  // namespace xc::multiplayer
