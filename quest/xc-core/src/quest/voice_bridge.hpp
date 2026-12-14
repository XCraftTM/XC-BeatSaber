#pragma once

#include <string>

#include "xc/voice/voice_config.hpp"
#include "xc/voice/voice_session.hpp"

namespace xc::quest {

/// Quest 1.40.8 Unity bridge for XC.Voice (strictly voice-only, zero game hooks).
/// Owns VoiceSession, OVRInput PTT/Toggle polling, RECORD_AUDIO permission request,
/// and camera-locked Visor Mic HUD. UI is rendered by XC::Quest::UI BSML ViewControllers.
class VoiceBridge {
public:
    static VoiceBridge& instance() noexcept;

    /// Registers the XC.Voice module with xc::core::Runtime (spawns ZERO threads!).
    void registerModule(const std::string& configDir) noexcept;

    /// Called once AFTER Beat Saber finishes booting (inside Unity main loop). Does not connect yet:
    /// voice connects from setLocalUser(), or with this fallback identity if that takes too long.
    void startAfterBoot(std::string userId, std::string userName) noexcept;

    /// Called once per frame on the Unity main thread. Never throws.
    void tickMainThread() noexcept;

    /// Clears all Unity SafePtrUnity handles (called on BSML::Events::onGameDidRestart).
    void onGameDidRestart() noexcept;

    /// Short live status text for XC Hub.
    std::string statusSummary() const noexcept;

    /// Sets the resolved platform identity and connects (or reconnects, if voice already runs as the fallback).
    void setLocalUser(const std::string& userId, const std::string& userName) noexcept;

    /// Synchronizes serverUrl across Voice config and running VoiceSession.
    void updateServerUrl(const std::string& serverUrl) noexcept;

    // --- UI Data & Action API ---
    xc::voice::VoiceConfig configSnapshot() const noexcept;
    xc::voice::VoiceStatusSnapshot statusSnapshot() const noexcept;
    void saveConfig(const xc::voice::VoiceConfig& cfg) noexcept;
    void setMuted(bool muted) noexcept;
    void toggleMute() noexcept;
    void reconnect() noexcept;
    void requestMicPermission() noexcept;
    bool hasMicPermission() const noexcept;
    bool isEnabled() const noexcept;
    bool isVoiceConnected() const noexcept;
    float getUserVolume(const std::string& userId) const noexcept;
    void setUserVolume(const std::string& userId, float volume) noexcept;
    void setHudPreviewActive(bool active) noexcept;

private:
    VoiceBridge() = default;

    void pollControllerInput() noexcept;
    void updateVisorHud() noexcept;
    void destroyVisorHud() noexcept;
};

}  // namespace xc::quest
