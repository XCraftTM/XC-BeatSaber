#pragma once

#include <cstdint>
#include <string>
#include <string_view>
#include <unordered_map>

#include "xc/core/config.hpp"

namespace xc::voice {

/// Determines when and which voice channel XC.Voice connects to.
enum class VoiceMode : uint8_t {
    LobbyCode = 0,
    MultiplayerOnly = 1,
    AutoSwitch = 2,
};

/// How outgoing microphone transmission is activated.
enum class VoiceActivationMode : uint8_t {
    VoiceActivity = 0,
    Hold = 1,
    Toggle = 2,
};

/// VR controller or keyboard button used for Hold (PTT) or Toggle activation.
enum class VoiceKeybind : uint8_t {
    PrimaryButton = 0,
    SecondaryButton = 1,
    Trigger = 2,
    StickPress = 3,
    KeyboardV = 4,
};

/// Which VR controller triggers the voice activation button.
enum class VoiceKeybindController : uint8_t {
    Either = 0,
    Left = 1,
    Right = 2,
};

/// Persisted XC.Voice settings (JSON at ModData/com.beatgames.beatsaber/Configs/XC.Voice.json).
/// Field names and defaults match PC `src/XC.Voice/Config/VoiceConfig.cs`.
struct VoiceConfig {
    static constexpr const char* kFileName = "XC.Voice.json";
    static constexpr float kMinMasterVolume = 0.0f;
    static constexpr float kMaxMasterVolume = 2.0f;
    static constexpr float kMinMicGain = 0.2f;
    static constexpr float kMaxMicGain = 3.0f;
    static constexpr float kMinVadThreshold = 0.0f;
    static constexpr float kMaxVadThreshold = 0.1f;
    static constexpr float kDefaultHudOpacity = 0.75f;
    static constexpr float kDefaultHudOffsetCamX = 0.68f;
    static constexpr float kDefaultHudOffsetCamY = 0.30f;
    static constexpr float kDefaultHudOffsetCamZ = 0.50f;
    static constexpr float kMinHudOffsetCamZ = 0.30f;
    static constexpr float kMaxHudOffsetCamZ = 1.20f;

    VoiceMode mode = VoiceMode::LobbyCode;
    std::string channelCode;
    std::string serverUrl = xc::core::kDefaultServerUrl;
    std::string inputDevice;
    float masterVolume = 1.0f;
    float micGain = 1.0f;
    float vadThreshold = 0.02f;
    bool voiceCleanup = true;
    bool startMuted = false;
    bool showHudIndicator = true;
    float hudOpacity = kDefaultHudOpacity;
    float hudOffsetCamX = kDefaultHudOffsetCamX;
    float hudOffsetCamY = kDefaultHudOffsetCamY;
    float hudOffsetCamZ = kDefaultHudOffsetCamZ;
    VoiceActivationMode activationMode = VoiceActivationMode::VoiceActivity;
    VoiceKeybind keybind = VoiceKeybind::PrimaryButton;
    VoiceKeybindController keybindController = VoiceKeybindController::Either;
    std::unordered_map<std::string, float> perUserVolume;

    /// Clamps numeric ranges, strips NaN/Inf, trims/truncates channel code, and normalizes serverUrl.
    void clamp() noexcept;
};

[[nodiscard]] const char* toString(VoiceMode mode) noexcept;
[[nodiscard]] const char* toString(VoiceActivationMode mode) noexcept;
[[nodiscard]] const char* toString(VoiceKeybind keybind) noexcept;
[[nodiscard]] const char* toString(VoiceKeybindController controller) noexcept;

[[nodiscard]] bool parseVoiceMode(std::string_view text, VoiceMode& out) noexcept;
[[nodiscard]] bool parseVoiceActivationMode(std::string_view text, VoiceActivationMode& out) noexcept;
[[nodiscard]] bool parseVoiceKeybind(std::string_view text, VoiceKeybind& out) noexcept;
[[nodiscard]] bool parseVoiceKeybindController(std::string_view text, VoiceKeybindController& out) noexcept;

/// Loads VoiceConfig from disk. Missing or malformed JSON safely falls back to clamped defaults.
[[nodiscard]] VoiceConfig loadVoiceConfig(const std::string& filePath) noexcept;

/// Atomically writes VoiceConfig to disk (writes `.tmp` then renames). Returns true on success.
[[nodiscard]] bool saveVoiceConfig(const std::string& filePath, const VoiceConfig& config) noexcept;

}  // namespace xc::voice
