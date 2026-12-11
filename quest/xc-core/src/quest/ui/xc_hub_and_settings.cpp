#include "quest/ui/xc_views.hpp"

#include <algorithm>
#include <array>
#include <chrono>
#include <cmath>
#include <exception>
#include <functional>
#include <iomanip>
#include <sstream>
#include <string>
#include <string_view>

#include "HMUI/FlowCoordinator.hpp"
#include "HMUI/ViewController.hpp"
#include "TMPro/TextMeshProUGUI.hpp"
#include "UnityEngine/UI/Button.hpp"
#include "beatsaber-hook/shared/utils/typedefs-wrappers.hpp"
#include "bsml/shared/BSML-Lite.hpp"
#include "bsml/shared/Helpers/creation.hpp"
#include "bsml/shared/Helpers/getters.hpp"

#include "quest/multiplayer_bridge.hpp"
#include "quest/ui/bsml_helpers.hpp"
#include "quest/voice_bridge.hpp"
#include "xc/core/runtime.hpp"

DEFINE_TYPE(XCQuestUI, XcModuleListViewController);
DEFINE_TYPE(XCQuestUI, XcVoiceSettingsViewController);
DEFINE_TYPE(XCQuestUI, XcMpSettingsViewController);
DEFINE_TYPE(XCQuestUI, XcMainFlowCoordinator);

namespace xc::quest::ui {
namespace {

SafePtrUnity<XCQuestUI::XcMainFlowCoordinator> gFlow;
SafePtrUnity<XCQuestUI::XcModuleListViewController> gHubVc;
SafePtrUnity<XCQuestUI::XcVoiceSettingsViewController> gVoiceSettingsVc;
SafePtrUnity<XCQuestUI::XcMpSettingsViewController> gMpSettingsVc;
SafePtrUnity<XCQuestUI::XcMpHomeViewController> gMpHomeVc;
SafePtrUnity<XCQuestUI::XcServerBrowserViewController> gServerBrowserVc;
SafePtrUnity<XCQuestUI::XcRoomSettingsViewController> gRoomSettingsVc;
SafePtrUnity<XCQuestUI::XcLobbyCenterViewController> gLobbyCenterVc;
SafePtrUnity<XCQuestUI::XcPlayerListViewController> gPlayerListVc;
SafePtrUnity<XCQuestUI::XcSongPickerViewController> gSongPickerVc;

XcPage gCurrentPage = XcPage::Hub;
bool gFlowActive = false;
std::chrono::steady_clock::time_point gLastPeriodicRefresh{};

std::function<void()> gRetryIdentityCb;
std::function<void(std::function<void(std::string)>)> gRestProbeCb;
std::function<void(std::function<void(std::string)>)> gEnetProbeCb;

// --- Hub ViewController cached widgets ---
SafePtrUnity<TMPro::TextMeshProUGUI> gHubMpStatus;
SafePtrUnity<TMPro::TextMeshProUGUI> gHubVoiceStatus;
SafePtrUnity<TMPro::TextMeshProUGUI> gHubFooter;
SafePtrUnity<UnityEngine::UI::Button> gHubMpToggleBtn;
SafePtrUnity<UnityEngine::UI::Button> gHubVoiceToggleBtn;
SafePtrUnity<UnityEngine::UI::Button> gHubMpOpenBtn;

// --- Voice Settings cached widgets ---
SafePtrUnity<TMPro::TextMeshProUGUI> gVoiceStatusLine;
SafePtrUnity<TMPro::TextMeshProUGUI> gVoiceActivationHint;
SafePtrUnity<TMPro::TextMeshProUGUI> gVoicePeersLine;
SafePtrUnity<UnityEngine::GameObject> gVoicePeersObj;
SafePtrUnity<UnityEngine::UI::Button> gVoiceMuteBtn;
SafePtrUnity<UnityEngine::GameObject> gVoicePermBtnObj;
SafePtrUnity<BSML::ToggleSetting> gVoiceMuteToggle;
bool gVoiceUpdatingUi = false;

// --- MP Settings cached widgets ---
SafePtrUnity<TMPro::TextMeshProUGUI> gMpSettingsRestText;
SafePtrUnity<TMPro::TextMeshProUGUI> gMpSettingsEnetText;
std::string gLastRestProbe = "REST /status: idle";
std::string gLastEnetProbe = "ENet UDP: idle";

// --- BSML XML Templates (exact PC XC card styling) ---

constexpr std::string_view kModuleListBsml = R"xml(
<vertical child-control-height='true' child-expand-height='false' child-align='UpperCenter'
          vertical-fit='PreferredSize' pref-width='122' spacing='2.2' pad='2'>

  <vertical bg='round-rect-panel' background-color='#000000B0' pad-left='4' pad-right='4' pad-top='1.5' pad-bottom='1.5'
            spacing='0.3' pref-width='120' child-control-height='true' child-expand-height='false'>
    <text text='XC Modules' font-size='4.8' color='#00E5FF' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
    <text text='Crossplay Multiplayer &amp; Voice Chat for Beat Saber Quest 1.40.8' font-size='2.8' color='#CCCCCC' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
  </vertical>

  <!-- Multiplayer Module Card (PC ModuleListView.bsml 4-column parity) -->
  <horizontal bg='round-rect-panel' background-color='#000000AA' pad-left='4' pad-right='4' pad-top='1.5' pad-bottom='1.5'
              spacing='2.5' pref-width='120' pref-height='20' child-control-width='true' child-expand-width='false' child-align='MiddleLeft'>
    <vertical pref-width='56' pref-height='17' child-control-width='true' child-expand-width='true'
              child-control-height='true' child-expand-height='false' child-align='MiddleLeft' spacing='0.2'>
      <text text='Multiplayer' font-size='4.4' pref-width='56' pref-height='5.5' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />
      <text text='Crossplay ENet multiplayer (PC + Quest)' font-size='2.8' color='#CCCCCC' pref-width='56' pref-height='4.5' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />
      <text tags='hub-mp-status' text='Ready' font-size='2.8' color='#7CE8FF' pref-width='56' pref-height='4.5' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />
    </vertical>
    <action-button tags='hub-mp-open' text='Open' pref-width='22' pref-height='8.5' hover-hint='Open XC Multiplayer' />
    <icon-button tags='hub-mp-gear' icon='#SettingsIcon' pref-width='9' pref-height='8.5' hover-hint='XC Server &amp; Multiplayer settings' />
    <button tags='hub-mp-toggle' text='ON' pref-width='16' pref-height='8.5' hover-hint='Enable or disable Multiplayer module' />
  </horizontal>

  <!-- Voice Chat Module Card -->
  <horizontal bg='round-rect-panel' background-color='#000000AA' pad-left='4' pad-right='4' pad-top='1.5' pad-bottom='1.5'
              spacing='2.5' pref-width='120' pref-height='20' child-control-width='true' child-expand-width='false' child-align='MiddleLeft'>
    <vertical pref-width='56' pref-height='17' child-control-width='true' child-expand-width='true'
              child-control-height='true' child-expand-height='false' child-align='MiddleLeft' spacing='0.2'>
      <text text='Voice Chat' font-size='4.4' pref-width='56' pref-height='5.5' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />
      <text text='Standalone Opus voice chat (Lobby Code &amp; Multiplayer)' font-size='2.8' color='#CCCCCC' pref-width='56' pref-height='4.5' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />
      <text tags='hub-voice-status' text='Idle' font-size='2.8' color='#7CE8FF' pref-width='56' pref-height='4.5' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />
    </vertical>
    <button tags='hub-voice-open' text='Settings' pref-width='22' pref-height='8.5' hover-hint='Open Voice Chat settings' />
    <icon-button tags='hub-voice-gear' icon='#SettingsIcon' pref-width='9' pref-height='8.5' hover-hint='Voice Chat settings' />
    <button tags='hub-voice-toggle' text='ON' pref-width='16' pref-height='8.5' hover-hint='Enable or disable Voice Chat module' />
  </horizontal>

  <text tags='hub-footer' text='XC v0.1.0' font-size='2.8' color='#9AA5AD' align='Center' pref-width='116' word-wrapping='false' overflow-mode='Ellipsis' />
</vertical>
)xml";

constexpr std::string_view kVoiceSettingsBsml = R"xml(
<vertical child-control-height='true' child-expand-height='false' child-align='UpperCenter'
          spacing='1.4' pad='1.5' pref-width='112'>
  <!-- Live connection, peer status & activation summary (PC VoiceSettingsView.bsml parity) -->
  <vertical bg='round-rect-panel' background-color='#000000B0' pad-left='4' pad-right='4' pad-top='1.5' pad-bottom='1.5'
            spacing='0.4' pref-width='106' vertical-fit='PreferredSize'
            child-control-width='true' child-expand-width='true' child-control-height='true' child-expand-height='false'>
    <text text='Voice Chat settings' font-size='4.2' color='#00E5FF' align='Center' pref-width='98' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='voice-status' text='Status...' font-size='3.1' align='Center' pref-width='98' rich-text='true' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='voice-hint' text='Activation...' font-size='2.6' align='Center' pref-width='98' color='#95A5A6' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='voice-peers' text='' font-size='2.8' align='Center' pref-width='98' color='#CCCCCC' rich-text='true' word-wrapping='false' overflow-mode='Ellipsis' />
  </vertical>

  <!-- Native BSML scrollable settings container -->
  <horizontal bg='round-rect-panel' background-color='#00000088' pad='1' pref-width='106' pref-height='48' child-align='MiddleCenter'>
    <scrollable-settings-container pref-width='104' pref-height='46'>
      <vertical tags='voice-settings-host' child-control-width='true' child-expand-width='true'
                child-control-height='true' child-expand-height='false' spacing='0.6' pad-left='2' pad-right='2' pref-width='94' />
    </scrollable-settings-container>
  </horizontal>

  <!-- Quick action bar -->
  <horizontal spacing='2' child-expand-width='false' child-align='MiddleCenter' pref-height='8'>
    <button tags='voice-btn-mute' text='Mute Mic' pref-width='25' pref-height='7.5' />
    <action-button tags='voice-btn-perm' text='Grant Mic' pref-width='25' pref-height='7.5' />
    <button tags='voice-btn-reconnect' text='Reconnect' pref-width='24' pref-height='7.5' />
    <button tags='voice-btn-reset-hud' text='Reset HUD' pref-width='24' pref-height='7.5' />
  </horizontal>
</vertical>
)xml";

constexpr std::string_view kMpSettingsBsml = R"xml(
<vertical child-control-height='true' child-expand-height='false' child-align='UpperCenter'
          spacing='1.5' pad='2' pref-width='96'>
  <vertical bg='round-rect-panel' background-color='#000000A8' pad-left='3.5' pad-right='3.5' pad-top='1.8' pad-bottom='1.8'
            spacing='0.3' pref-width='92' child-control-height='true' child-expand-height='false'>
    <text text='XC Settings' font-size='4.4' color='#00E5FF' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
    <text text='Server URL syncs across Core, Multiplayer &amp; Voice' font-size='2.6' color='#CCCCCC' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
  </vertical>

  <horizontal bg='round-rect-panel' background-color='#00000088' pad='1' pref-width='92' pref-height='42' child-align='MiddleCenter'>
    <scrollable-settings-container pref-width='90' pref-height='40'>
      <vertical tags='mpset-host' child-control-width='true' child-expand-width='true'
                child-control-height='true' child-expand-height='false' spacing='0.6' pad-left='1.5' pad-right='1.5' pref-width='82' />
    </scrollable-settings-container>
  </horizontal>

  <vertical bg='round-rect-panel' background-color='#00000088' pad-left='3' pad-right='3' pad-top='1.2' pad-bottom='1.2'
            spacing='0.5' pref-width='92' child-control-height='true' child-expand-height='false'>
    <text tags='mpset-rest-status' text='REST /status: idle' font-size='2.6' color='#CCCCCC' align='Center' pref-width='86' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='mpset-enet-status' text='ENet UDP: idle' font-size='2.6' color='#CCCCCC' align='Center' pref-width='86' word-wrapping='false' overflow-mode='Ellipsis' />
    <horizontal spacing='2' child-expand-width='false' child-align='MiddleCenter' pref-height='7.5'>
      <button tags='mpset-btn-rest' text='Test REST' pref-width='28' pref-height='7' />
      <button tags='mpset-btn-enet' text='Test ENet' pref-width='28' pref-height='7' />
    </horizontal>
  </vertical>
</vertical>
)xml";

std::string buildVoiceActivationHint(const xc::voice::VoiceConfig& cfg) {
    if (cfg.activationMode == xc::voice::VoiceActivationMode::VoiceActivity) {
        int gate = static_cast<int>(std::round(cfg.vadThreshold * 100.0f));
        return "Voice Activity · Noise gate " + std::to_string(gate) + "%";
    }
    if (cfg.activationMode == xc::voice::VoiceActivationMode::Hold) {
        return "Push-to-Talk: Hold " + std::string(xc::voice::toString(cfg.keybind)) +
               " (" + std::string(xc::voice::toString(cfg.keybindController)) + ")";
    }
    return "Toggle Mute: Press " + std::string(xc::voice::toString(cfg.keybind)) +
           " (" + std::string(xc::voice::toString(cfg.keybindController)) + ")";
}

void ensureViewControllersCreated() noexcept {
    try {
        if (!gHubVc.isAlive()) gHubVc = BSML::Helpers::CreateViewController<XCQuestUI::XcModuleListViewController*>();
        if (!gVoiceSettingsVc.isAlive()) gVoiceSettingsVc = BSML::Helpers::CreateViewController<XCQuestUI::XcVoiceSettingsViewController*>();
        if (!gMpSettingsVc.isAlive()) gMpSettingsVc = BSML::Helpers::CreateViewController<XCQuestUI::XcMpSettingsViewController*>();
        if (!gMpHomeVc.isAlive()) gMpHomeVc = BSML::Helpers::CreateViewController<XCQuestUI::XcMpHomeViewController*>();
        if (!gServerBrowserVc.isAlive()) gServerBrowserVc = BSML::Helpers::CreateViewController<XCQuestUI::XcServerBrowserViewController*>();
        if (!gRoomSettingsVc.isAlive()) gRoomSettingsVc = BSML::Helpers::CreateViewController<XCQuestUI::XcRoomSettingsViewController*>();
        if (!gLobbyCenterVc.isAlive()) gLobbyCenterVc = BSML::Helpers::CreateViewController<XCQuestUI::XcLobbyCenterViewController*>();
        if (!gPlayerListVc.isAlive()) gPlayerListVc = BSML::Helpers::CreateViewController<XCQuestUI::XcPlayerListViewController*>();
        if (!gSongPickerVc.isAlive()) gSongPickerVc = BSML::Helpers::CreateViewController<XCQuestUI::XcSongPickerViewController*>();
    } catch (const std::exception& e) {
        UiLog.error("ensureViewControllersCreated exception: {}", e.what());
    } catch (...) {
    }
}

void applyPageLayout(XCQuestUI::XcMainFlowCoordinator* flow, XcPage page, bool initial) noexcept {
    if (!flow) return;
    ensureViewControllersCreated();
    gCurrentPage = page;

    HMUI::ViewController* center = nullptr;
    HMUI::ViewController* left = nullptr;
    HMUI::ViewController* right = nullptr;
    const char* title = "XC";

    switch (page) {
        case XcPage::Hub:
            title = "XC";
            center = gHubVc.ptr();
            break;
        case XcPage::VoiceSettings:
            title = "XC VOICE";
            center = gVoiceSettingsVc.ptr();
            break;
        case XcPage::MpSettings:
            title = "XC SETTINGS";
            center = gMpSettingsVc.ptr();
            break;
        case XcPage::MpHome:
            title = "XC MULTIPLAYER";
            center = gMpHomeVc.ptr();
            left = gMpSettingsVc.ptr();
            right = gServerBrowserVc.ptr();
            break;
        case XcPage::MpLobby:
            title = "XC LOBBY";
            center = gLobbyCenterVc.ptr();
            left = gRoomSettingsVc.ptr();
            right = gPlayerListVc.ptr();
            break;
        case XcPage::SongPicker:
            title = "SELECT SONG";
            center = gSongPickerVc.ptr();
            break;
    }

    if (!center) return;

    auto anim = initial ? HMUI::ViewController_AnimationType::None : HMUI::ViewController_AnimationType::In;
    flow->SetTitle(title, anim);
    flow->set_showBackButton(true);

    if (initial) {
        flow->ProvideInitialViewControllers(center, left, right, nullptr, nullptr);
    } else {
        flow->SetLeftScreenViewController(left, HMUI::ViewController_AnimationType::Out);
        flow->SetRightScreenViewController(right, HMUI::ViewController_AnimationType::Out);
        auto currentTop = flow->get_topViewController();
        if (currentTop.ptr() != center) {
            flow->ReplaceTopViewController(center, nullptr, HMUI::ViewController_AnimationType::In,
                                           HMUI::ViewController_AnimationDirection::Horizontal);
        }
    }
}

}  // namespace

void applyServerUrlEverywhere(const std::string& url) noexcept {
    try {
        if (url.empty()) return;
        xc::core::Runtime::instance().updateServerUrl(url);
        VoiceBridge::instance().updateServerUrl(url);
        MultiplayerBridge::instance().updateServerUrl(url);
        refreshActiveViews();
    } catch (...) {
    }
}

void setRetryIdentityCallback(std::function<void()> cb) noexcept {
    gRetryIdentityCb = std::move(cb);
}

void setProbesCallbacks(std::function<void(std::function<void(std::string)>)> restProbe,
                        std::function<void(std::function<void(std::string)>)> enetProbe) noexcept {
    gRestProbeCb = std::move(restProbe);
    gEnetProbeCb = std::move(enetProbe);
}

void navigateTo(XcPage page) noexcept {
    try {
        if (!gFlow.isAlive() || !gFlowActive) return;
        applyPageLayout(gFlow.ptr(), page, false);
        refreshActiveViews();
    } catch (const std::exception& e) {
        UiLog.error("navigateTo exception: {}", e.what());
    } catch (...) {
    }
}

void refreshActiveViews() noexcept {
    try {
        if (!gFlow.isAlive() || !gFlowActive) return;

        // Auto-transition MpHome <-> MpLobby when room membership changes!
        auto snap = MultiplayerBridge::instance().roomSnapshot();
        if (gCurrentPage == XcPage::MpHome && snap.inRoom) {
            applyPageLayout(gFlow.ptr(), XcPage::MpLobby, false);
        } else if ((gCurrentPage == XcPage::MpLobby || gCurrentPage == XcPage::SongPicker) && !snap.inRoom) {
            applyPageLayout(gFlow.ptr(), XcPage::MpHome, false);
        }

        if (gHubVc.isAlive() && gHubVc->get_isActiveAndEnabled()) gHubVc->RefreshContent();
        if (gVoiceSettingsVc.isAlive() && gVoiceSettingsVc->get_isActiveAndEnabled()) gVoiceSettingsVc->RefreshStatus();
        if (gMpSettingsVc.isAlive() && gMpSettingsVc->get_isActiveAndEnabled()) gMpSettingsVc->RefreshStatus();
        if (gMpHomeVc.isAlive() && gMpHomeVc->get_isActiveAndEnabled()) gMpHomeVc->RefreshContent();
        if (gRoomSettingsVc.isAlive() && gRoomSettingsVc->get_isActiveAndEnabled()) gRoomSettingsVc->RefreshContent();
        if (gLobbyCenterVc.isAlive() && gLobbyCenterVc->get_isActiveAndEnabled()) gLobbyCenterVc->RefreshContent();
        if (gPlayerListVc.isAlive() && gPlayerListVc->get_isActiveAndEnabled()) gPlayerListVc->RefreshContent();
    } catch (const std::exception& e) {
        UiLog.error("refreshActiveViews exception: {}", e.what());
    } catch (...) {
    }
}

void tickUiMainThread() noexcept {
    if (!gFlowActive || !gFlow.isAlive()) return;
    auto now = std::chrono::steady_clock::now();
    if (now - gLastPeriodicRefresh < std::chrono::milliseconds(350)) return;
    gLastPeriodicRefresh = now;
    refreshActiveViews();
}

void resetMultiplayerViewsHandles() noexcept;

void resetAllUiHandles() noexcept {
    resetMultiplayerViewsHandles();
    gFlowActive = false;
    gCurrentPage = XcPage::Hub;
    gFlow = nullptr;
    gHubVc = nullptr;
    gVoiceSettingsVc = nullptr;
    gMpSettingsVc = nullptr;
    gMpHomeVc = nullptr;
    gServerBrowserVc = nullptr;
    gRoomSettingsVc = nullptr;
    gLobbyCenterVc = nullptr;
    gPlayerListVc = nullptr;
    gSongPickerVc = nullptr;

    gHubMpStatus = nullptr;
    gHubVoiceStatus = nullptr;
    gHubFooter = nullptr;
    gHubMpToggleBtn = nullptr;
    gHubVoiceToggleBtn = nullptr;
    gHubMpOpenBtn = nullptr;

    gVoiceStatusLine = nullptr;
    gVoiceActivationHint = nullptr;
    gVoicePeersLine = nullptr;
    gVoicePeersObj = nullptr;
    gVoiceMuteBtn = nullptr;
    gVoicePermBtnObj = nullptr;
    gVoiceMuteToggle = nullptr;

    gMpSettingsRestText = nullptr;
    gMpSettingsEnetText = nullptr;
}

}  // namespace xc::quest::ui

// ============================================================================
// XcMainFlowCoordinator
// ============================================================================

void XCQuestUI::XcMainFlowCoordinator::DidActivate(bool firstActivation,
                                                   bool /*addedToHierarchy*/,
                                                   bool /*screenSystemEnabling*/) {
    try {
        using namespace xc::quest::ui;
        gFlow = this;
        gFlowActive = true;

        if (gRetryIdentityCb) {
            gRetryIdentityCb();
        }

        xc::quest::MultiplayerBridge::instance().setUiChangedCallback([]() {
            xc::quest::ui::refreshActiveViews();
        });

        auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
        XcPage startPage = snap.inRoom ? XcPage::MpLobby : XcPage::Hub;
        if (firstActivation) {
            applyPageLayout(this, startPage, true);
        } else {
            applyPageLayout(this, startPage, false);
        }
        refreshActiveViews();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcMainFlowCoordinator::DidActivate exception: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcMainFlowCoordinator::DidDeactivate(bool /*removedFromHierarchy*/,
                                                     bool /*screenSystemDisabling*/) {
    xc::quest::ui::gFlowActive = false;
}

void XCQuestUI::XcMainFlowCoordinator::BackButtonWasPressed(HMUI::ViewController* /*topViewController*/) {
    try {
        using namespace xc::quest::ui;
        switch (gCurrentPage) {
            case XcPage::SongPicker:
                navigateTo(XcPage::MpLobby);
                return;
            case XcPage::MpLobby:
                xc::quest::MultiplayerBridge::instance().leaveRoom();
                navigateTo(XcPage::MpHome);
                return;
            case XcPage::MpHome:
            case XcPage::VoiceSettings:
            case XcPage::MpSettings:
                navigateTo(XcPage::Hub);
                return;
            case XcPage::Hub:
            default:
                break;
        }

        if (this->_parentFlowCoordinator) {
            this->_parentFlowCoordinator->DismissFlowCoordinator(
                this, HMUI::ViewController_AnimationDirection::Horizontal, nullptr, false);
        } else if (auto* mainFlow = BSML::Helpers::GetMainFlowCoordinator()) {
            mainFlow->DismissFlowCoordinator(
                this, HMUI::ViewController_AnimationDirection::Horizontal, nullptr, false);
        }
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("BackButtonWasPressed exception: {}", e.what());
    } catch (...) {
    }
}

// ============================================================================
// XcModuleListViewController (PC ModuleListView.bsml 1:1 parity)
// ============================================================================

void XCQuestUI::XcModuleListViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation) {
            auto parser = parseBsml(kModuleListBsml, this->get_transform());
            gHubMpStatus = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "hub-mp-status");
            gHubVoiceStatus = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "hub-voice-status");
            gHubFooter = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "hub-footer");

            gHubMpOpenBtn = bindButton(parser, "hub-mp-open", []() {
                auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                navigateTo(snap.inRoom ? XcPage::MpLobby : XcPage::MpHome);
            });
            bindButton(parser, "hub-mp-gear", []() {
                navigateTo(XcPage::MpSettings);
            });
            gHubMpToggleBtn = bindButton(parser, "hub-mp-toggle", []() {
                bool next = !xc::quest::MultiplayerBridge::instance().isEnabled();
                xc::core::Runtime::instance().setModuleEnabled("XC.Multiplayer", next);
                refreshActiveViews();
            });

            bindButton(parser, "hub-voice-open", []() {
                navigateTo(XcPage::VoiceSettings);
            });
            bindButton(parser, "hub-voice-gear", []() {
                navigateTo(XcPage::VoiceSettings);
            });
            gHubVoiceToggleBtn = bindButton(parser, "hub-voice-toggle", []() {
                bool next = !xc::quest::VoiceBridge::instance().isEnabled();
                xc::core::Runtime::instance().setModuleEnabled("XC.Voice", next);
                refreshActiveViews();
            });
        }
        RefreshContent();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcModuleListViewController::DidActivate exception: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcModuleListViewController::DidDeactivate(bool, bool) {}

void XCQuestUI::XcModuleListViewController::RefreshContent() {
    try {
        using namespace xc::quest::ui;
        bool mpOn = xc::quest::MultiplayerBridge::instance().isEnabled();
        bool voiceOn = xc::quest::VoiceBridge::instance().isEnabled();

        if (gHubMpStatus.isAlive()) {
            gHubMpStatus->set_text(xc::quest::MultiplayerBridge::instance().statusSummary());
        }
        if (gHubVoiceStatus.isAlive()) {
            gHubVoiceStatus->set_text(xc::quest::VoiceBridge::instance().statusSummary());
        }
        if (gHubMpToggleBtn.isAlive()) {
            setButtonText(gHubMpToggleBtn.ptr(), mpOn ? "<color=#55FF99>ON</color>" : "<color=#FF7777>OFF</color>");
        }
        if (gHubMpOpenBtn.isAlive()) {
            gHubMpOpenBtn->set_interactable(mpOn);
        }
        if (gHubVoiceToggleBtn.isAlive()) {
            setButtonText(gHubVoiceToggleBtn.ptr(), voiceOn ? "<color=#55FF99>ON</color>" : "<color=#FF7777>OFF</color>");
        }
        if (gHubFooter.isAlive()) {
            auto coreCfg = xc::core::Runtime::instance().configSnapshot();
            std::string user = xc::quest::MultiplayerBridge::instance().localUserName();
            gHubFooter->set_text("XC v" VERSION " (Quest 1.40.8)  ·  Player: " + user + "  ·  " + coreCfg.serverUrl);
        }
    } catch (...) {
    }
}

// ============================================================================
// XcVoiceSettingsViewController (PC VoiceSettingsView.bsml 1:1 parity)
// ============================================================================

void XCQuestUI::XcVoiceSettingsViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation) {
            auto parser = parseBsml(kVoiceSettingsBsml, this->get_transform());
            gVoiceStatusLine = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "voice-status");
            gVoiceActivationHint = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "voice-hint");
            gVoicePeersLine = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "voice-peers");
            gVoicePeersObj = findTagged(parser, "voice-peers");

            gVoiceMuteBtn = bindButton(parser, "voice-btn-mute", []() {
                xc::quest::VoiceBridge::instance().toggleMute();
                refreshActiveViews();
            });
            auto* permBtn = bindButton(parser, "voice-btn-perm", []() {
                xc::quest::VoiceBridge::instance().requestMicPermission();
                refreshActiveViews();
            });
            gVoicePermBtnObj = permBtn ? permBtn->get_gameObject() : nullptr;

            bindButton(parser, "voice-btn-reconnect", []() {
                xc::quest::VoiceBridge::instance().reconnect();
                refreshActiveViews();
            });
            bindButton(parser, "voice-btn-reset-hud", []() {
                auto cfg = xc::quest::VoiceBridge::instance().configSnapshot();
                cfg.hudOpacity = 0.70f;
                cfg.hudOffsetCamX = 0.68f;
                cfg.hudOffsetCamY = 0.30f;
                cfg.hudOffsetCamZ = 0.50f;
                xc::quest::VoiceBridge::instance().saveConfig(cfg);
                refreshActiveViews();
            });

            auto* hostObj = findTagged(parser, "voice-settings-host");
            if (hostObj) {
                auto parent = hostObj->get_transform();
                auto cfg = xc::quest::VoiceBridge::instance().configSnapshot();
                auto snap = xc::quest::VoiceBridge::instance().statusSnapshot();

                gVoiceMuteToggle = BSML::Lite::CreateToggle(parent, "Mute microphone", snap.isMuted, [](bool muted) {
                    if (gVoiceUpdatingUi) return;
                    xc::quest::VoiceBridge::instance().setMuted(muted);
                    refreshActiveViews();
                });

                static std::array<std::string_view, 3> kActivationOpts{"VoiceActivity", "Hold", "Toggle"};
                BSML::Lite::CreateDropdown(parent, "Activation mode", xc::voice::toString(cfg.activationMode), kActivationOpts,
                    [](StringW val) {
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        if (xc::voice::parseVoiceActivationMode(static_cast<std::string>(val), c.activationMode)) {
                            xc::quest::VoiceBridge::instance().saveConfig(c);
                            refreshActiveViews();
                        }
                    });

                static std::array<std::string_view, 4> kKeybindOpts{"PrimaryButton", "SecondaryButton", "Trigger", "StickPress"};
                BSML::Lite::CreateDropdown(parent, "Activation button", xc::voice::toString(cfg.keybind), kKeybindOpts,
                    [](StringW val) {
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        if (xc::voice::parseVoiceKeybind(static_cast<std::string>(val), c.keybind)) {
                            xc::quest::VoiceBridge::instance().saveConfig(c);
                            refreshActiveViews();
                        }
                    });

                static std::array<std::string_view, 3> kCtrlOpts{"Either", "Left", "Right"};
                BSML::Lite::CreateDropdown(parent, "Activation controller", xc::voice::toString(cfg.keybindController), kCtrlOpts,
                    [](StringW val) {
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        if (xc::voice::parseVoiceKeybindController(static_cast<std::string>(val), c.keybindController)) {
                            xc::quest::VoiceBridge::instance().saveConfig(c);
                            refreshActiveViews();
                        }
                    });

                static std::array<std::string_view, 3> kVoiceModes{"LobbyCode", "MultiplayerOnly", "AutoSwitch"};
                BSML::Lite::CreateDropdown(parent, "Voice mode", xc::voice::toString(cfg.mode), kVoiceModes,
                    [](StringW val) {
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        if (xc::voice::parseVoiceMode(static_cast<std::string>(val), c.mode)) {
                            xc::quest::VoiceBridge::instance().saveConfig(c);
                            refreshActiveViews();
                        }
                    });

                BSML::Lite::CreateStringSetting(parent, "Lobby code", cfg.channelCode, [](StringW val) {
                    auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                    c.channelCode = static_cast<std::string>(val);
                    xc::quest::VoiceBridge::instance().saveConfig(c);
                    refreshActiveViews();
                });

                // Split Protocol / Host / Port (exact PC UX!)
                auto parts = splitServerUrl(cfg.serverUrl);
                static std::array<std::string_view, 2> kProtoOpts{"https", "http"};
                BSML::Lite::CreateDropdown(parent, "Protocol", parts.protocol, kProtoOpts, [](StringW val) {
                    auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                    auto p = splitServerUrl(c.serverUrl);
                    p.protocol = static_cast<std::string>(val);
                    applyServerUrlEverywhere(combineServerUrl(p));
                });
                BSML::Lite::CreateStringSetting(parent, "Server host", parts.host, [](StringW val) {
                    auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                    auto p = splitServerUrl(c.serverUrl);
                    p.host = static_cast<std::string>(val);
                    applyServerUrlEverywhere(combineServerUrl(p));
                });
                BSML::Lite::CreateStringSetting(parent, "Port (blank = default)", parts.port, [](StringW val) {
                    auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                    auto p = splitServerUrl(c.serverUrl);
                    p.port = static_cast<std::string>(val);
                    applyServerUrlEverywhere(combineServerUrl(p));
                });

                auto* volSlider = BSML::Lite::CreateSliderSetting(
                    parent, "Master volume", 5.0f, std::round(cfg.masterVolume * 100.0f), 0.0f, 200.0f, 0.25f,
                    [](float v) {
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.masterVolume = v / 100.0f;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });
                if (volSlider) {
                    volSlider->isInt = true;
                    volSlider->formatter = [](float v) -> StringW { return std::to_string(static_cast<int>(std::round(v))) + "%"; };
                }

                auto* gainSlider = BSML::Lite::CreateSliderSetting(
                    parent, "Mic gain", 10.0f, std::round(cfg.micGain * 100.0f), 20.0f, 300.0f, 0.25f,
                    [](float v) {
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.micGain = v / 100.0f;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });
                if (gainSlider) {
                    gainSlider->isInt = true;
                    gainSlider->formatter = [](float v) -> StringW { return std::to_string(static_cast<int>(std::round(v))) + "%"; };
                }

                auto* vadSlider = BSML::Lite::CreateSliderSetting(
                    parent, "Noise gate", 2.0f, std::round(cfg.vadThreshold * 100.0f), 0.0f, 100.0f, 0.25f,
                    [](float v) {
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.vadThreshold = v / 100.0f;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                        refreshActiveViews();
                    });
                if (vadSlider) {
                    vadSlider->isInt = true;
                    vadSlider->formatter = [](float v) -> StringW { return std::to_string(static_cast<int>(std::round(v))) + "%"; };
                }

                BSML::Lite::CreateToggle(parent, "Start muted", cfg.startMuted, [](bool v) {
                    auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                    c.startMuted = v;
                    xc::quest::VoiceBridge::instance().saveConfig(c);
                });

                BSML::Lite::CreateToggle(parent, "HUD indicator", cfg.showHudIndicator, [](bool v) {
                    auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                    c.showHudIndicator = v;
                    xc::quest::VoiceBridge::instance().saveConfig(c);
                });

                auto* opSlider = BSML::Lite::CreateSliderSetting(
                    parent, "HUD opacity", 5.0f, std::round(cfg.hudOpacity * 100.0f), 10.0f, 100.0f, 0.25f,
                    [](float v) {
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.hudOpacity = v / 100.0f;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });
                if (opSlider) {
                    opSlider->isInt = true;
                    opSlider->formatter = [](float v) -> StringW { return std::to_string(static_cast<int>(std::round(v))) + "%"; };
                }

                BSML::Lite::CreateSliderSetting(
                    parent, "HUD offset X", 0.02f, cfg.hudOffsetCamX, 0.0f, 1.0f, 0.25f,
                    [](float v) {
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.hudOffsetCamX = v;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });
                BSML::Lite::CreateSliderSetting(
                    parent, "HUD offset Y", 0.02f, cfg.hudOffsetCamY, 0.0f, 1.0f, 0.25f,
                    [](float v) {
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.hudOffsetCamY = v;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });
                BSML::Lite::CreateSliderSetting(
                    parent, "HUD offset Z", 0.05f, cfg.hudOffsetCamZ, 0.30f, 1.20f, 0.25f,
                    [](float v) {
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.hudOffsetCamZ = v;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });
            }
        }
        RefreshStatus();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcVoiceSettingsViewController::DidActivate exception: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcVoiceSettingsViewController::DidDeactivate(bool, bool) {}

void XCQuestUI::XcVoiceSettingsViewController::RefreshStatus() {
    try {
        using namespace xc::quest::ui;
        auto cfg = xc::quest::VoiceBridge::instance().configSnapshot();
        auto snap = xc::quest::VoiceBridge::instance().statusSnapshot();

        if (gVoiceStatusLine.isAlive()) {
            std::string s = xc::quest::VoiceBridge::instance().statusSummary();
            if (snap.micPermissionDenied) {
                gVoiceStatusLine->set_text("<color=#FFAA44>" + s + "</color>");
            } else if (snap.inChannel) {
                gVoiceStatusLine->set_text("<color=#55FF99>" + s + "</color>");
            } else {
                gVoiceStatusLine->set_text("<color=#CCCCCC>" + s + "</color>");
            }
        }
        if (gVoiceActivationHint.isAlive()) {
            gVoiceActivationHint->set_text(buildVoiceActivationHint(cfg));
        }
        if (gVoicePeersLine.isAlive() && gVoicePeersObj.isAlive()) {
            if (snap.peers.empty()) {
                setActive(gVoicePeersObj.ptr(), false);
            } else {
                setActive(gVoicePeersObj.ptr(), true);
                std::string p = "Peers: ";
                for (std::size_t i = 0; i < snap.peers.size(); ++i) {
                    if (i > 0) p += ", ";
                    if (snap.peers[i].isSpeaking) p += "<color=#55FF99>";
                    p += snap.peers[i].displayName;
                    if (snap.peers[i].isMuted) p += " [Muted]";
                    if (snap.peers[i].isSpeaking) p += "</color>";
                }
                gVoicePeersLine->set_text(p);
            }
        }
        if (gVoiceMuteBtn.isAlive()) {
            setButtonText(gVoiceMuteBtn.ptr(), snap.isMuted ? "Unmute Mic" : "Mute Mic");
        }
        if (gVoicePermBtnObj.isAlive()) {
            bool needPerm = snap.micPermissionDenied || !xc::quest::VoiceBridge::instance().hasMicPermission();
            setActive(gVoicePermBtnObj.ptr(), needPerm);
        }
        if (gVoiceMuteToggle.isAlive()) {
            gVoiceUpdatingUi = true;
            gVoiceMuteToggle->set_Value(snap.isMuted);
            gVoiceUpdatingUi = false;
        }
    } catch (...) {
    }
}

// ============================================================================
// XcMpSettingsViewController (PC MultiplayerSettingsView.bsml parity)
// ============================================================================

void XCQuestUI::XcMpSettingsViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation) {
            auto parser = parseBsml(kMpSettingsBsml, this->get_transform());
            gMpSettingsRestText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "mpset-rest-status");
            gMpSettingsEnetText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "mpset-enet-status");

            bindButton(parser, "mpset-btn-rest", []() {
                gLastRestProbe = "REST /status: checking...";
                refreshActiveViews();
                if (gRestProbeCb) {
                    gRestProbeCb([](std::string msg) {
                        gLastRestProbe = std::move(msg);
                        refreshActiveViews();
                    });
                }
            });
            bindButton(parser, "mpset-btn-enet", []() {
                gLastEnetProbe = "ENet UDP: connecting...";
                refreshActiveViews();
                if (gEnetProbeCb) {
                    gEnetProbeCb([](std::string msg) {
                        gLastEnetProbe = std::move(msg);
                        refreshActiveViews();
                    });
                }
            });

            auto* hostObj = findTagged(parser, "mpset-host");
            if (hostObj) {
                auto parent = hostObj->get_transform();
                auto coreCfg = xc::core::Runtime::instance().configSnapshot();
                auto mpCfg = xc::quest::MultiplayerBridge::instance().configSnapshot();
                auto parts = splitServerUrl(coreCfg.serverUrl);

                BSML::Lite::CreateToggle(parent, "Show players (Avatars)", mpCfg.showAvatars, [](bool v) {
                    auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                    c.showAvatars = v;
                    xc::quest::MultiplayerBridge::instance().saveConfig(c);
                });

                static std::array<std::string_view, 2> kProtoOpts{"https", "http"};
                BSML::Lite::CreateDropdown(parent, "Protocol", parts.protocol, kProtoOpts, [](StringW val) {
                    auto p = splitServerUrl(xc::core::Runtime::instance().configSnapshot().serverUrl);
                    p.protocol = static_cast<std::string>(val);
                    applyServerUrlEverywhere(combineServerUrl(p));
                });

                BSML::Lite::CreateStringSetting(parent, "Server host", parts.host, [](StringW val) {
                    auto p = splitServerUrl(xc::core::Runtime::instance().configSnapshot().serverUrl);
                    p.host = static_cast<std::string>(val);
                    applyServerUrlEverywhere(combineServerUrl(p));
                });

                BSML::Lite::CreateStringSetting(parent, "Port (blank = default)", parts.port, [](StringW val) {
                    auto p = splitServerUrl(xc::core::Runtime::instance().configSnapshot().serverUrl);
                    p.port = static_cast<std::string>(val);
                    applyServerUrlEverywhere(combineServerUrl(p));
                });
            }
        }
        RefreshStatus();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcMpSettingsViewController::DidActivate exception: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcMpSettingsViewController::RefreshStatus() {
    try {
        using namespace xc::quest::ui;
        if (gMpSettingsRestText.isAlive()) {
            gMpSettingsRestText->set_text(gLastRestProbe);
        }
        if (gMpSettingsEnetText.isAlive()) {
            gMpSettingsEnetText->set_text(gLastEnetProbe);
        }
    } catch (...) {
    }
}
