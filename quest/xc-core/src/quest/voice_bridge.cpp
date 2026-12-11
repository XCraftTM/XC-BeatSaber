#include "quest/voice_bridge.hpp"

#include <algorithm>
#include <cmath>
#include <exception>
#include <memory>
#include <string>

#include "GlobalNamespace/OVRInput.hpp"
#include "TMPro/TextAlignmentOptions.hpp"
#include "TMPro/TextMeshPro.hpp"
#include "UnityEngine/Android/Permission.hpp"
#include "UnityEngine/Camera.hpp"
#include "UnityEngine/Color.hpp"
#include "UnityEngine/GameObject.hpp"
#include "UnityEngine/Object.hpp"
#include "UnityEngine/Quaternion.hpp"
#include "UnityEngine/Transform.hpp"
#include "UnityEngine/Vector3.hpp"
#include "beatsaber-hook/shared/utils/typedefs-wrappers.hpp"
#include "paper2_scotland2/shared/logger.hpp"

#include "xc/core/module.hpp"
#include "xc/core/runtime.hpp"

namespace xc::quest {
namespace {

constexpr auto VLog = Paper::ConstLoggerContext("XC.Voice");

std::unique_ptr<xc::voice::VoiceSession> gSession;
std::string gConfigPath;
bool gBooted = false;
bool gModuleEnabled = false;
bool gPrevTogglePressed = false;

// Main-thread-only Unity references (ALWAYS check isAlive(), reset onGameDidRestart!).
SafePtrUnity<UnityEngine::GameObject> gHudRoot;
SafePtrUnity<TMPro::TextMeshPro> gHudText;
SafePtrUnity<UnityEngine::Camera> gHudCamera;

class QuestVoiceModule final : public xc::core::IXcModule {
public:
    std::string id() const override { return "XC.Voice"; }
    std::string displayName() const override { return "Voice Chat"; }
    std::string version() const override { return VERSION; }
    std::string description() const override { return "Standalone Opus voice chat (Lobby Code / Multiplayer)"; }

    std::string statusText() const override {
        return VoiceBridge::instance().statusSummary();
    }

    void onEnable() override {
        gModuleEnabled = true;
        if (gBooted && gSession && !gSession->isRunning()) {
            gSession->start();
            VLog.info("XC.Voice enabled & started");
        }
    }

    void onDisable() override {
        gModuleEnabled = false;
        if (gSession && gSession->isRunning()) {
            gSession->stop();
            VLog.info("XC.Voice disabled & stopped");
        }
    }
};

bool isQuestButtonDown(xc::voice::VoiceKeybind keybind, xc::voice::VoiceKeybindController ctrl) noexcept {
    using GlobalNamespace::OVRInput;
    using GlobalNamespace::OVRInput_Button;
    using GlobalNamespace::OVRInput_Controller;

    OVRInput_Button btn = OVRInput_Button::One;
    switch (keybind) {
        case xc::voice::VoiceKeybind::PrimaryButton:
            btn = OVRInput_Button::One;
            break;
        case xc::voice::VoiceKeybind::SecondaryButton:
            btn = OVRInput_Button::Two;
            break;
        case xc::voice::VoiceKeybind::Trigger:
            btn = OVRInput_Button::PrimaryIndexTrigger;
            break;
        case xc::voice::VoiceKeybind::StickPress:
            btn = OVRInput_Button::PrimaryThumbstick;
            break;
        case xc::voice::VoiceKeybind::KeyboardV:
        default:
            return false;
    }

    try {
        switch (ctrl) {
            case xc::voice::VoiceKeybindController::Left:
                return OVRInput::Get(btn, OVRInput_Controller::LTouch);
            case xc::voice::VoiceKeybindController::Right:
                return OVRInput::Get(btn, OVRInput_Controller::RTouch);
            case xc::voice::VoiceKeybindController::Either:
            default:
                return OVRInput::Get(btn, OVRInput_Controller::LTouch) ||
                       OVRInput::Get(btn, OVRInput_Controller::RTouch);
        }
    } catch (...) {
        return false;
    }
}

void saveCurrentConfig(const xc::voice::VoiceConfig& cfg) noexcept {
    if (!gConfigPath.empty()) {
        (void)xc::voice::saveVoiceConfig(gConfigPath, cfg);
    }
    if (gSession) {
        gSession->updateConfig(cfg);
    }
}

}  // namespace

VoiceBridge& VoiceBridge::instance() noexcept {
    static VoiceBridge inst;
    return inst;
}

void VoiceBridge::registerModule(const std::string& configDir) noexcept {
    try {
        Paper::Logger::RegisterFileContextId(VLog.tag);
        gConfigPath = configDir.empty()
            ? "/sdcard/ModData/com.beatgames.beatsaber/Configs/XC.Voice.json"
            : (configDir + "/XC.Voice.json");

        auto cfg = xc::voice::loadVoiceConfig(gConfigPath);
        (void)xc::voice::saveVoiceConfig(gConfigPath, cfg);

        gSession = std::make_unique<xc::voice::VoiceSession>(&xc::core::Runtime::instance().roomContext());
        gSession->updateConfig(cfg);

        auto mod = std::make_shared<QuestVoiceModule>();
        xc::core::Runtime::instance().registerModule(mod);
        VLog.info("XC.Voice module registered (mode={}, config={})", xc::voice::toString(cfg.mode), gConfigPath);
    } catch (const std::exception& e) {
        VLog.error("Failed registering XC.Voice module: {}", e.what());
    } catch (...) {
        VLog.error("Unknown error registering XC.Voice module");
    }
}

void VoiceBridge::startAfterBoot(std::string userId, std::string userName) noexcept {
    try {
        gBooted = true;
        if (!gSession) {
            return;
        }
        gSession->setLocalUser(std::move(userId), std::move(userName), xc::protocol::Platform::Oculus);
        if (gModuleEnabled && !gSession->isRunning()) {
            gSession->start();
            VLog.info("XC.Voice worker started safely post-boot");
        }
    } catch (const std::exception& e) {
        VLog.error("XC.Voice startAfterBoot exception: {}", e.what());
    } catch (...) {
        VLog.error("XC.Voice startAfterBoot unknown exception");
    }
}

void VoiceBridge::setLocalUser(const std::string& userId, const std::string& userName) noexcept {
    try {
        if (gSession) {
            gSession->setLocalUser(userId, userName, xc::protocol::Platform::Oculus);
        }
    } catch (...) {
    }
}

void VoiceBridge::updateServerUrl(const std::string& serverUrl) noexcept {
    try {
        if (!gSession || serverUrl.empty()) return;
        auto cfg = gSession->configSnapshot();
        if (cfg.serverUrl == serverUrl) return;
        cfg.serverUrl = serverUrl;
        saveCurrentConfig(cfg);
    } catch (...) {
    }
}

xc::voice::VoiceConfig VoiceBridge::configSnapshot() const noexcept {
    if (!gSession) return xc::voice::VoiceConfig{};
    return gSession->configSnapshot();
}

xc::voice::VoiceStatusSnapshot VoiceBridge::statusSnapshot() const noexcept {
    if (!gSession) return xc::voice::VoiceStatusSnapshot{};
    return gSession->statusSnapshot();
}

void VoiceBridge::saveConfig(const xc::voice::VoiceConfig& cfg) noexcept {
    saveCurrentConfig(cfg);
}

void VoiceBridge::setMuted(bool muted) noexcept {
    if (gSession) gSession->setMuted(muted);
}

void VoiceBridge::toggleMute() noexcept {
    if (gSession) gSession->toggleMute();
}

void VoiceBridge::reconnect() noexcept {
    if (gSession && gModuleEnabled) {
        gSession->stop();
        gSession->start();
    }
}

bool VoiceBridge::hasMicPermission() const noexcept {
    try {
        return UnityEngine::Android::Permission::HasUserAuthorizedPermission("android.permission.RECORD_AUDIO");
    } catch (...) {
        return false;
    }
}

bool VoiceBridge::isEnabled() const noexcept {
    return gModuleEnabled;
}

void VoiceBridge::tickMainThread() noexcept {
    try {
        if (!gSession || !gModuleEnabled) {
            destroyVisorHud();
            return;
        }
        pollControllerInput();
        updateVisorHud();
    } catch (const std::exception& e) {
        VLog.error("XC.Voice tickMainThread exception: {}", e.what());
    } catch (...) {
    }
}

void VoiceBridge::onGameDidRestart() noexcept {
    try {
        gHudRoot = nullptr;
        gHudText = nullptr;
        gHudCamera = nullptr;
    } catch (...) {
    }
}

void VoiceBridge::pollControllerInput() noexcept {
    if (!gSession) return;
    auto cfg = gSession->configSnapshot();
    bool pressed = isQuestButtonDown(cfg.keybind, cfg.keybindController);

    if (cfg.activationMode == xc::voice::VoiceActivationMode::Hold) {
        gSession->setPttHeld(pressed);
    } else if (cfg.activationMode == xc::voice::VoiceActivationMode::Toggle) {
        if (pressed && !gPrevTogglePressed) {
            gSession->toggleMute();
        }
        gSession->setPttHeld(false);
    } else {
        gSession->setPttHeld(false);
    }
    gPrevTogglePressed = pressed;
}

void VoiceBridge::destroyVisorHud() noexcept {
    try {
        if (gHudRoot.isAlive()) {
            UnityEngine::Object::Destroy(gHudRoot.ptr());
        }
        gHudRoot = nullptr;
        gHudText = nullptr;
        gHudCamera = nullptr;
    } catch (...) {
    }
}

void VoiceBridge::updateVisorHud() noexcept {
    if (!gSession) return;
    auto cfg = gSession->configSnapshot();
    auto snap = gSession->statusSnapshot();

    if (!cfg.showHudIndicator || !snap.inChannel) {
        destroyVisorHud();
        return;
    }

    auto cam = UnityEngine::Camera::get_main();
    if (!cam) {
        return;
    }

    if (!gHudRoot.isAlive() || !gHudText.isAlive() || !gHudCamera.isAlive() || gHudCamera.ptr() != cam.ptr()) {
        destroyVisorHud();
        try {
            auto* root = UnityEngine::GameObject::New_ctor("XC_VoiceVisorHud");
            if (!root) return;
            root->get_transform()->SetParent(cam->get_transform(), false);

            auto* text = root->AddComponent<TMPro::TextMeshPro*>();
            if (!text) {
                UnityEngine::Object::Destroy(root);
                return;
            }
            text->set_alignment(TMPro::TextAlignmentOptions::Center);
            text->set_fontSize(0.28f);
            text->set_enableWordWrapping(false);

            gHudRoot = root;
            gHudText = text;
            gHudCamera = cam.ptr();
        } catch (...) {
            destroyVisorHud();
            return;
        }
    }

    if (!gHudRoot.isAlive() || !gHudText.isAlive()) {
        return;
    }

    // Map viewport offsets [0..1] to camera-local coordinates at distance Z.
    float z = std::clamp(cfg.hudOffsetCamZ, 0.30f, 1.20f);
    float x = (cfg.hudOffsetCamX - 0.5f) * 0.75f * z;
    float y = (cfg.hudOffsetCamY - 0.5f) * 0.55f * z;

    gHudRoot->get_transform()->set_localPosition(UnityEngine::Vector3(x, y, z));
    gHudRoot->get_transform()->set_localRotation(UnityEngine::Quaternion::get_identity());
    float scale = snap.isTransmitting ? 1.18f : 1.0f;
    gHudRoot->get_transform()->set_localScale(UnityEngine::Vector3(scale, scale, scale));

    std::string label;
    UnityEngine::Color color(0.75f, 0.85f, 0.90f, cfg.hudOpacity);
    if (snap.micPermissionDenied) {
        label = "[NO MIC PERM]";
        color = UnityEngine::Color(1.0f, 0.55f, 0.20f, cfg.hudOpacity);
    } else if (snap.isMuted) {
        label = "[MIC OFF]";
        color = UnityEngine::Color(0.95f, 0.25f, 0.25f, cfg.hudOpacity);
    } else if (snap.isTransmitting) {
        label = "[MIC LIVE]";
        color = UnityEngine::Color(0.25f, 1.0f, 0.60f, std::min(1.0f, cfg.hudOpacity + 0.30f));
    } else {
        label = "[MIC]";
        color = UnityEngine::Color(0.30f, 0.85f, 0.65f, cfg.hudOpacity * 0.75f);
    }

    for (const auto& peer : snap.peers) {
        if (peer.isSpeaking && peer.peerId != snap.localPeerId) {
            label += "\n" + peer.displayName;
        }
    }

    gHudText->set_text(label);
    gHudText->set_color(color);
}

void VoiceBridge::requestMicPermission() noexcept {
    try {
        constexpr const char* kMicPerm = "android.permission.RECORD_AUDIO";
        if (!UnityEngine::Android::Permission::HasUserAuthorizedPermission(kMicPerm)) {
            VLog.info("Requesting Android RECORD_AUDIO permission");
            UnityEngine::Android::Permission::RequestUserPermission(kMicPerm, nullptr);
        } else {
            VLog.info("Android RECORD_AUDIO already granted; restarting voice session");
            if (gSession && gModuleEnabled) {
                gSession->stop();
                gSession->start();
            }
        }
    } catch (const std::exception& e) {
        VLog.error("requestMicPermission exception: {}", e.what());
    } catch (...) {
    }
}

std::string VoiceBridge::statusSummary() const noexcept {
    if (!gSession) return "Not initialized";
    if (!gModuleEnabled) return "Disabled";
    auto snap = gSession->statusSnapshot();
    if (snap.micPermissionDenied) return "Mic permission needed (tap Grant Mic)";
    if (snap.inChannel) {
        std::string s = "Connected · " + snap.channelLabel + " · " +
                        std::to_string(snap.peers.size()) + " user(s) · " +
                        std::to_string(snap.rttMs) + " ms";
        if (snap.isMuted) s += " · MUTED";
        else if (snap.isTransmitting) s += " · TALKING";
        return s;
    }
    if (!snap.lastError.empty()) return "Voice: " + snap.lastError;
    return snap.connected ? "Connected (joining channel...)" : "Idle (Lobby Code or MP room)";
}

}  // namespace xc::quest
