#include "quest/voice_bridge.hpp"

#include <algorithm>
#include <chrono>
#include <cmath>
#include <exception>
#include <memory>
#include <string>

#include "GlobalNamespace/OVRInput.hpp"
#include "HMUI/CurvedCanvasSettings.hpp"
#include "UnityEngine/Android/Permission.hpp"
#include "UnityEngine/Camera.hpp"
#include "UnityEngine/Canvas.hpp"
#include "UnityEngine/CanvasGroup.hpp"
#include "UnityEngine/CanvasRenderer.hpp"
#include "UnityEngine/Color.hpp"
#include "UnityEngine/GameObject.hpp"
#include "UnityEngine/ImageConversion.hpp"
#include "UnityEngine/Material.hpp"
#include "UnityEngine/Object.hpp"
#include "UnityEngine/Quaternion.hpp"
#include "UnityEngine/Rect.hpp"
#include "UnityEngine/RectTransform.hpp"
#include "UnityEngine/RenderMode.hpp"
#include "UnityEngine/Sprite.hpp"
#include "UnityEngine/Texture2D.hpp"
#include "UnityEngine/TextureFormat.hpp"
#include "UnityEngine/TextureWrapMode.hpp"
#include "UnityEngine/Time.hpp"
#include "UnityEngine/Transform.hpp"
#include "UnityEngine/UI/CanvasScaler.hpp"
#include "UnityEngine/UI/Image.hpp"
#include "UnityEngine/Vector2.hpp"
#include "UnityEngine/Vector3.hpp"
#include "quest/bs_compat.hpp"
#include "bsml/shared/Helpers/getters.hpp"
#include "paper2_scotland2/shared/logger.hpp"

#include "quest/voice_mic_icons.hpp"
#include "xc/core/module.hpp"
#include "xc/core/runtime.hpp"

namespace xc::quest {
namespace {

constexpr auto VLog = Paper::ConstLoggerContext("XC.Voice");

std::unique_ptr<xc::voice::VoiceSession> gSession;
std::string gConfigPath;
bool gBooted = false;
std::string gLocalUserId;
std::string gLocalUserName;
bool gModuleEnabled = false;

/// How long voice waits for the platform user after boot before it connects under the fallback name.
/// (main.cpp retries the lookup for about 10 s.)
constexpr int64_t kIdentityWaitMs = 15000;
/// True once the identity to connect with is final: the platform user, or the fallback after the wait.
/// The server only learns id and name in Hello / JoinChannel, so connecting earlier would show
/// everybody the fallback name first.
bool gIdentityReady = false;
int64_t gIdentityDeadlineMs = 0;

int64_t steadyNowMs() noexcept {
    return std::chrono::duration_cast<std::chrono::milliseconds>(
               std::chrono::steady_clock::now().time_since_epoch()).count();
}

/// Starts the voice session once the game booted, the module is on and the identity is final.
void startSessionIfAllowed(const char* reason) noexcept {
    try {
        if (!gSession || !gBooted || !gModuleEnabled || !gIdentityReady || gSession->isRunning()) return;
        gSession->start();
        VLog.info("XC.Voice started ({})", reason);
    } catch (const std::exception& e) {
        VLog.error("XC.Voice start exception: {}", e.what());
    } catch (...) {
    }
}

/// Reconnects a running or stopped session; does nothing while startSessionIfAllowed would not start it.
void restartSessionIfAllowed(const char* reason) noexcept {
    try {
        if (!gSession || !gBooted || !gModuleEnabled || !gIdentityReady) return;
        gSession->stop();
        gSession->start();
        VLog.info("XC.Voice restarted ({})", reason);
    } catch (const std::exception& e) {
        VLog.error("XC.Voice restart exception: {}", e.what());
    } catch (...) {
    }
}
bool gPrevTogglePressed = false;
bool gPttHeld = false;
bool gHudPreviewActive = false;

// Main-thread-only Unity references (ALWAYS check isAlive(), reset onGameDidRestart!).
// Exact 1:1 port of PC VoiceHudIndicator.cs (WorldSpace Canvas + Material Design MicOn/MicOff icons).
SafePtrUnity<UnityEngine::GameObject> gHudRoot;
SafePtrUnity<UnityEngine::CanvasGroup> gHudCanvasGroup;
SafePtrUnity<UnityEngine::UI::Image> gHudIconImage;
SafePtrUnity<UnityEngine::Camera> gHudCamera;
SafePtrUnity<UnityEngine::Sprite> gMicOnSprite;
SafePtrUnity<UnityEngine::Sprite> gMicOffSprite;
float gCurrentHudScale = 0.0005f;
bool gLastHudMutedSprite = true;

UnityEngine::Sprite* loadEmbeddedSprite(const uint8_t* pngData, std::size_t pngLen, const char* name) noexcept {
    try {
        auto* tex = UnityEngine::Texture2D::New_ctor(2, 2, UnityEngine::TextureFormat::RGBA32, false);
        if (!tex) return nullptr;
        ArrayW<uint8_t> bytes(static_cast<il2cpp_array_size_t>(pngLen));
        std::copy(pngData, pngData + pngLen, bytes.begin());
#ifdef XC_BS_1_45_3
        if (!UnityEngine::ImageConversion::LoadImage(tex, bytes)) {
#else
        if (!UnityEngine::ImageConversion::LoadImage(tex, bytes, false)) {
#endif
            UnityEngine::Object::Destroy(tex);
            return nullptr;
        }
        tex->set_wrapMode(UnityEngine::TextureWrapMode::Clamp);
        auto sprite = UnityEngine::Sprite::Create(
            tex,
            UnityEngine::Rect(0.0f, 0.0f, static_cast<float>(tex->get_width()), static_cast<float>(tex->get_height())),
            UnityEngine::Vector2(0.5f, 0.5f),
            100.0f);
        if (sprite) {
            sprite->set_name(name);
            return sprite.ptr();
        }
        UnityEngine::Object::Destroy(tex);
        return nullptr;
    } catch (const std::exception& e) {
        VLog.warn("loadEmbeddedSprite({}) exception: {}", name, e.what());
        return nullptr;
    } catch (...) {
        return nullptr;
    }
}

void ensureMicSpritesLoaded() noexcept {
    if (!gMicOnSprite.isAlive()) {
        gMicOnSprite = loadEmbeddedSprite(kMicOnPng, sizeof(kMicOnPng), "XC_MicOn");
    }
    if (!gMicOffSprite.isAlive()) {
        gMicOffSprite = loadEmbeddedSprite(kMicOffPng, sizeof(kMicOffPng), "XC_MicOff");
    }
}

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
        startSessionIfAllowed("module enabled");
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
        auto coreCfg = xc::core::Runtime::instance().configSnapshot();
        if (coreCfg.syncVoiceServer && !coreCfg.serverUrl.empty()) {
            cfg.serverUrl = coreCfg.serverUrl;
        }
        (void)xc::voice::saveVoiceConfig(gConfigPath, cfg);

        gSession = std::make_unique<xc::voice::VoiceSession>(&xc::core::Runtime::instance().roomContext());
        gSession->setModVersion(VERSION);
        gSession->updateConfig(cfg);

        xc::core::Runtime::instance().addServerConfigListener([](const std::string& newUrl, bool syncVoice) {
            if (syncVoice && !newUrl.empty()) {
                VoiceBridge::instance().updateServerUrl(newUrl);
            }
        });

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
        // Not connecting yet: the platform user arrives a moment later through setLocalUser. Only if
        // that never happens does tickMainThread connect with this fallback identity.
        gLocalUserId = userId;
        gLocalUserName = userName;
        gSession->setLocalUser(std::move(userId), std::move(userName), xc::protocol::Platform::Oculus);
        gIdentityDeadlineMs = steadyNowMs() + kIdentityWaitMs;
        VLog.info("XC.Voice ready post-boot; waiting for the platform user before connecting");
    } catch (const std::exception& e) {
        VLog.error("XC.Voice startAfterBoot exception: {}", e.what());
    } catch (...) {
        VLog.error("XC.Voice startAfterBoot unknown exception");
    }
}

void VoiceBridge::setLocalUser(const std::string& userId, const std::string& userName) noexcept {
    try {
        if (!gSession) return;
        const bool changed = userId != gLocalUserId || userName != gLocalUserName;
        gLocalUserId = userId;
        gLocalUserName = userName;
        gSession->setLocalUser(userId, userName, xc::protocol::Platform::Oculus);
        gIdentityReady = true;
        if (changed && gSession->isRunning()) {
            // Only after the wait ran out and voice connected under the fallback identity.
            restartSessionIfAllowed("platform user resolved late");
        } else {
            startSessionIfAllowed("platform user resolved");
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
    restartSessionIfAllowed("reconnect requested");
}

bool VoiceBridge::isVoiceConnected() const noexcept {
    if (!gSession || !gModuleEnabled) return false;
    auto snap = gSession->statusSnapshot();
    return snap.connected || snap.inChannel;
}

float VoiceBridge::getUserVolume(const std::string& userId) const noexcept {
    if (!gSession || userId.empty()) return 1.0f;
    auto cfg = gSession->configSnapshot();
    auto it = cfg.perUserVolume.find(userId);
    return it != cfg.perUserVolume.end() ? std::clamp(it->second, 0.0f, 2.0f) : 1.0f;
}

void VoiceBridge::setUserVolume(const std::string& userId, float volume) noexcept {
    if (!gSession || userId.empty()) return;
    auto cfg = gSession->configSnapshot();
    cfg.perUserVolume[userId] = std::clamp(volume, 0.0f, 2.0f);
    saveCurrentConfig(cfg);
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

void VoiceBridge::setHudPreviewActive(bool active) noexcept {
    gHudPreviewActive = active;
}

void VoiceBridge::tickMainThread() noexcept {
    try {
        if (gBooted && !gIdentityReady && steadyNowMs() >= gIdentityDeadlineMs) {
            gIdentityReady = true;
            VLog.warn("Platform user still unknown after {} s; connecting as '{}'", kIdentityWaitMs / 1000, gLocalUserName);
            startSessionIfAllowed("fallback identity");
        }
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
        gHudCanvasGroup = nullptr;
        gHudIconImage = nullptr;
        gHudCamera = nullptr;
        gMicOnSprite = nullptr;
        gMicOffSprite = nullptr;
        gPttHeld = false;
        gPrevTogglePressed = false;
        gHudPreviewActive = false;
    } catch (...) {
    }
}

void VoiceBridge::pollControllerInput() noexcept {
    if (!gSession) return;
    auto snap = gSession->statusSnapshot();
    // Match PC VoiceInputController.cs:32 — do not poll or toggle mute unless connected in a channel.
    if (!snap.inChannel) {
        gPttHeld = false;
        gPrevTogglePressed = false;
        gSession->setPttHeld(false);
        return;
    }

    auto cfg = gSession->configSnapshot();
    if (cfg.activationMode == xc::voice::VoiceActivationMode::VoiceActivity) {
        gPttHeld = false;
        gPrevTogglePressed = false;
        gSession->setPttHeld(false);
        return;
    }

    bool pressed = isQuestButtonDown(cfg.keybind, cfg.keybindController);

    if (cfg.activationMode == xc::voice::VoiceActivationMode::Hold) {
        gPttHeld = pressed;
        gSession->setPttHeld(pressed);
    } else if (cfg.activationMode == xc::voice::VoiceActivationMode::Toggle) {
        gPttHeld = false;
        if (pressed && !gPrevTogglePressed) {
            gSession->toggleMute();
        }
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
        gHudCanvasGroup = nullptr;
        gHudIconImage = nullptr;
        gHudCamera = nullptr;
    } catch (...) {
    }
}

void VoiceBridge::updateVisorHud() noexcept {
    if (!gSession) return;
    auto cfg = gSession->configSnapshot();
    auto snap = gSession->statusSnapshot();

    constexpr float kBaseWorldScale = 0.0005f;
    constexpr float kSpeakingScaleMult = 1.22f;
    constexpr float kTransitionSpeed = 12.0f;
    const float dt = std::clamp(UnityEngine::Time::get_unscaledDeltaTime(), 0.0f, 0.1f);
    const float step = std::clamp(dt * kTransitionSpeed, 0.0f, 1.0f);

    auto updateHudTransform = [](const xc::voice::VoiceConfig& c) noexcept -> bool {
        try {
            if (!gHudRoot.isAlive()) return false;
            auto cam = UnityEngine::Camera::get_main();
            if (!cam) return false;
            gHudCamera = cam.ptr();
            const float vx = std::clamp(c.hudOffsetCamX, 0.05f, 0.95f);
            const float vy = std::clamp(c.hudOffsetCamY, 0.05f, 0.95f);
            const float vz = std::clamp(c.hudOffsetCamZ, 0.25f, 2.0f);
            auto worldPos = cam->ViewportToWorldPoint(UnityEngine::Vector3(vx, vy, vz));
            auto camRot = cam->get_transform()->get_rotation();
            auto baseTilt = UnityEngine::Quaternion::Euler(12.0f, 15.0f, 0.0f);
            auto hudTr = gHudRoot->get_transform();
            hudTr->set_position(worldPos);
            hudTr->set_rotation(UnityEngine::Quaternion::op_Multiply(camRot, baseTilt));
            return true;
        } catch (...) {
            return false;
        }
    };

    const bool shouldShow = cfg.showHudIndicator && (snap.inChannel || gHudPreviewActive);
    if (!shouldShow) {
        if (gHudRoot.isAlive() && gHudCanvasGroup.isAlive()) {
            float a = gHudCanvasGroup->get_alpha();
            if (a <= 0.001f) {
                destroyVisorHud();
            } else {
                // Keep head-locked transform updated during fade-out so HUD never freezes mid-air!
                updateHudTransform(cfg);
                gHudCanvasGroup->set_alpha(a + (0.0f - a) * step);
            }
        } else {
            destroyVisorHud();
        }
        return;
    }

    auto cam = UnityEngine::Camera::get_main();
    if (!cam) {
        return;
    }

    ensureMicSpritesLoaded();

    if (!gHudRoot.isAlive() || !gHudCanvasGroup.isAlive() || !gHudIconImage.isAlive()) {
        destroyVisorHud();
        try {
            auto* root = UnityEngine::GameObject::New_ctor("XC.Voice.HelmetHud");
            if (!root) return;
            root->set_layer(5);  // UI

            auto* canvas = root->AddComponent<UnityEngine::Canvas*>();
            if (!canvas) {
                UnityEngine::Object::Destroy(root);
                return;
            }
            canvas->set_renderMode(UnityEngine::RenderMode::WorldSpace);
            canvas->set_scaleFactor(1.0f);
            canvas->set_referencePixelsPerUnit(1.0f);
            canvas->set_planeDistance(100.0f);
            canvas->set_overrideSorting(true);
            canvas->set_sortingOrder(50);

            root->AddComponent<UnityEngine::CanvasRenderer*>();
            root->AddComponent<UnityEngine::UI::CanvasScaler*>();
            root->AddComponent<HMUI::CurvedCanvasSettings*>();

            auto* cg = root->AddComponent<UnityEngine::CanvasGroup*>();
            if (cg) {
                cg->set_alpha(0.0f);
                cg->set_blocksRaycasts(false);
                cg->set_interactable(false);
            }

            auto* iconObj = UnityEngine::GameObject::New_ctor("MicIcon");
            iconObj->set_layer(5);
            iconObj->get_transform()->SetParent(root->get_transform(), false);
            iconObj->AddComponent<UnityEngine::CanvasRenderer*>();
            auto* iconRect = iconObj->AddComponent<UnityEngine::RectTransform*>();
            if (iconRect) {
                iconRect->set_sizeDelta(UnityEngine::Vector2(100.0f, 100.0f));
                iconRect->set_anchoredPosition(UnityEngine::Vector2(0.0f, 0.0f));
            }

            auto* img = iconObj->AddComponent<UnityEngine::UI::Image*>();
            if (img) {
                img->set_raycastTarget(false);
                if (auto* noGlow = BSML::Helpers::GetUINoGlowMat()) {
                    img->set_material(noGlow);
                }
                if (gMicOffSprite.isAlive()) {
                    img->set_sprite(gMicOffSprite.ptr());
                } else if (gMicOnSprite.isAlive()) {
                    img->set_sprite(gMicOnSprite.ptr());
                }
                img->set_color(UnityEngine::Color(231.0f / 255.0f, 76.0f / 255.0f, 60.0f / 255.0f, 1.0f));
            }

            gCurrentHudScale = kBaseWorldScale;
            root->get_transform()->set_localScale(UnityEngine::Vector3(gCurrentHudScale, gCurrentHudScale, gCurrentHudScale));

            gHudRoot = root;
            gHudCanvasGroup = cg;
            gHudIconImage = img;
            gHudCamera = cam.ptr();
            gLastHudMutedSprite = true;
            VLog.info("Created PC-parity Voice Helmet HUD (micOn={}, micOff={})",
                      gMicOnSprite.isAlive(), gMicOffSprite.isAlive());
        } catch (const std::exception& e) {
            VLog.error("Failed creating Voice Helmet HUD: {}", e.what());
            destroyVisorHud();
            return;
        } catch (...) {
            destroyVisorHud();
            return;
        }
    }

    if (!gHudRoot.isAlive() || !gHudCanvasGroup.isAlive() || !gHudIconImage.isAlive()) {
        return;
    }

    if (!updateHudTransform(cfg)) {
        return;
    }
    auto hudTr = gHudRoot->get_transform();

    // Exact PC color, opacity, and speaking scale transitions (plus live preview mode when not in a channel).
    const float maxOpacity = std::clamp(cfg.hudOpacity, 0.05f, 1.0f);
    float targetOpacity = maxOpacity * 0.62f;
    UnityEngine::Color targetColor(39.0f / 255.0f, 174.0f / 255.0f, 96.0f / 255.0f, 1.0f);  // Soft green idle
    float targetScale = kBaseWorldScale;
    bool wantMutedSprite = false;

    if (!snap.inChannel && gHudPreviewActive) {
        // Preview mode: show active mic sprite directly at configured hudOpacity for live slider feedback.
        targetOpacity = maxOpacity;
        targetColor = UnityEngine::Color(39.0f / 255.0f, 174.0f / 255.0f, 96.0f / 255.0f, 1.0f);
        targetScale = kBaseWorldScale;
        wantMutedSprite = false;
    } else {
        const bool effectivelyMuted =
            snap.micPermissionDenied || snap.isMuted ||
            (cfg.activationMode == xc::voice::VoiceActivationMode::Hold && !gPttHeld);

        if (effectivelyMuted) {
            targetOpacity = maxOpacity * 0.45f;
            targetColor = UnityEngine::Color(231.0f / 255.0f, 76.0f / 255.0f, 60.0f / 255.0f, 1.0f);  // Red muted
            targetScale = kBaseWorldScale;
            wantMutedSprite = true;
        } else if (snap.isTransmitting) {
            targetOpacity = std::min(1.0f, maxOpacity * 1.3f);
            targetColor = UnityEngine::Color(92.0f / 255.0f, 1.0f, 157.0f / 255.0f, 1.0f);  // Vivid bright green speaking
            targetScale = kBaseWorldScale * kSpeakingScaleMult;
            wantMutedSprite = false;
        }
    }

    float curAlpha = gHudCanvasGroup->get_alpha();
    gHudCanvasGroup->set_alpha(curAlpha + (targetOpacity - curAlpha) * step);

    auto curCol = gHudIconImage->get_color();
    gHudIconImage->set_color(UnityEngine::Color(
        curCol.r + (targetColor.r - curCol.r) * step,
        curCol.g + (targetColor.g - curCol.g) * step,
        curCol.b + (targetColor.b - curCol.b) * step,
        1.0f));

    gCurrentHudScale += (targetScale - gCurrentHudScale) * step;
    hudTr->set_localScale(UnityEngine::Vector3(gCurrentHudScale, gCurrentHudScale, gCurrentHudScale));

    if (wantMutedSprite != gLastHudMutedSprite) {
        gLastHudMutedSprite = wantMutedSprite;
        auto* spr = wantMutedSprite
            ? (gMicOffSprite.isAlive() ? gMicOffSprite.ptr() : gMicOnSprite.ptr())
            : (gMicOnSprite.isAlive() ? gMicOnSprite.ptr() : gMicOffSprite.ptr());
        if (spr) {
            gHudIconImage->set_sprite(spr);
        }
    }
}

void VoiceBridge::requestMicPermission() noexcept {
    try {
        constexpr const char* kMicPerm = "android.permission.RECORD_AUDIO";
        if (!UnityEngine::Android::Permission::HasUserAuthorizedPermission(kMicPerm)) {
            VLog.info("Requesting Android RECORD_AUDIO permission");
            UnityEngine::Android::Permission::RequestUserPermission(kMicPerm, nullptr);
        } else {
            VLog.info("Android RECORD_AUDIO already granted; restarting voice session");
            restartSessionIfAllowed("microphone permission granted");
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
        std::string s = "Connected - " + snap.channelLabel + " - " +
                        std::to_string(snap.peers.size()) + " user(s) - " +
                        std::to_string(snap.rttMs) + " ms";
        if (snap.isMuted) s += " - MUTED";
        else if (snap.isTransmitting) s += " - TALKING";
        return s;
    }
    if (!snap.lastError.empty()) return "Voice: " + snap.lastError;
    return snap.connected ? "Connected (joining channel...)" : "Idle (Lobby Code or MP room)";
}

}  // namespace xc::quest
