#pragma once

#include <string>

#include "HMUI/ViewController.hpp"

namespace xc::quest {

/// Quest 1.40.8 Unity/BSML bridge for XC.Voice (strictly voice-only, zero game hooks).
/// Owns VoiceSession, OVRInput PTT/Toggle polling, RECORD_AUDIO permission request,
/// camera-locked Visor Mic HUD, and BSML Voice Settings UI.
class VoiceBridge {
public:
    static VoiceBridge& instance() noexcept;

    /// Registers the XC.Voice module with xc::core::Runtime (spawns ZERO threads!).
    void registerModule(const std::string& configDir) noexcept;

    /// Called once AFTER Beat Saber finishes booting (inside Unity main loop).
    void startAfterBoot(std::string userId, std::string userName) noexcept;

    /// Called once per frame on the Unity main thread. Never throws.
    void tickMainThread() noexcept;

    /// Clears all Unity SafePtrUnity handles (called on BSML::Events::onGameDidRestart).
    void onGameDidRestart() noexcept;

    /// Populates a BSML ViewController with full XC.Voice settings & live status.
    void onSettingsViewActivated(HMUI::ViewController* self, bool firstActivation) noexcept;

    /// Short live status text for XC Hub.
    std::string statusSummary() const noexcept;

    /// Updates local user identity once Oculus/Beat Saber UserInfo resolves.
    void setLocalUser(const std::string& userId, const std::string& userName) noexcept;

private:
    VoiceBridge() = default;

    void pollControllerInput() noexcept;
    void updateVisorHud() noexcept;
    void destroyVisorHud() noexcept;
    void refreshSettingsUi() noexcept;
    void requestMicPermission() noexcept;
};

}  // namespace xc::quest
