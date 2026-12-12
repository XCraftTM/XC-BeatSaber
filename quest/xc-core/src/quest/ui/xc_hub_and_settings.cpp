#include "quest/ui/xc_views.hpp"

#include <algorithm>
#include <array>
#include <chrono>
#include <cmath>
#include <exception>
#include <functional>
#include <optional>
#include <sstream>
#include <string>
#include <string_view>

#include "GlobalNamespace/BeatmapCharacteristicSO.hpp"
#include "GlobalNamespace/BeatmapDifficulty.hpp"
#include "GlobalNamespace/BeatmapKey.hpp"
#include "GlobalNamespace/BeatmapLevel.hpp"
#include "GlobalNamespace/BeatmapLevelPack.hpp"
#include "GlobalNamespace/GameServerBrowserViewController.hpp"
#include "GlobalNamespace/GameServerLobbyFlowCoordinator.hpp"
#include "GlobalNamespace/GameplaySetupViewController.hpp"
#include "GlobalNamespace/LevelSearchViewController.hpp"
#include "GlobalNamespace/LevelSelectionFlowCoordinator.hpp"
#include "GlobalNamespace/LevelSelectionNavigationController.hpp"
#include "GlobalNamespace/LobbySetupViewController.hpp"
#include "GlobalNamespace/MainFlowCoordinator.hpp"
#include "GlobalNamespace/MultiplayerModeSelectionFlowCoordinator.hpp"
#include "GlobalNamespace/MultiplayerModeSelectionViewController.hpp"
#include "GlobalNamespace/MultiplayerResultsViewController.hpp"
#include "GlobalNamespace/PlatformLeaderboardViewController.hpp"
#include "GlobalNamespace/PlayerDataModel.hpp"
#include "GlobalNamespace/PlayerSettingsPanelController.hpp"
#include "GlobalNamespace/SearchFilterParamsViewController.hpp"
#include "GlobalNamespace/SelectLevelCategoryViewController.hpp"
#include "GlobalNamespace/SelectModifiersViewController.hpp"
#include "GlobalNamespace/ServerCodeEntryViewController.hpp"
#include "GlobalNamespace/ServerPlayerListViewController.hpp"
#include "GlobalNamespace/SoloFreePlayFlowCoordinator.hpp"
#include "HMUI/FlowCoordinator.hpp"
#include "HMUI/Screen.hpp"
#include "HMUI/ScreenSystem.hpp"
#include "HMUI/TitleViewController.hpp"
#include "HMUI/ViewController.hpp"
#include "System/Action.hpp"
#include "System/Action_2.hpp"
#include "System/Collections/Generic/IEnumerable_1.hpp"
#include "System/Collections/Generic/IEnumerator_1.hpp"
#include "System/Nullable_1.hpp"
#include "TMPro/TextMeshProUGUI.hpp"
#include "UnityEngine/Resources.hpp"
#include "UnityEngine/SceneManagement/Scene.hpp"
#include "UnityEngine/UI/Button.hpp"
#include "beatsaber-hook/shared/utils/typedefs-wrappers.hpp"
#include "bsml/shared/BSML-Lite.hpp"
#include "bsml/shared/BSML/Components/ModalView.hpp"
#include "bsml/shared/BSML/MainThreadScheduler.hpp"
#include "bsml/shared/Helpers/creation.hpp"
#include "bsml/shared/Helpers/getters.hpp"
#include "custom-types/shared/delegate.hpp"
#include "songcore/shared/SongCore.hpp"
#include "songcore/shared/SongLoader/RuntimeSongLoader.hpp"

#include "quest/multiplayer_bridge.hpp"
#include "quest/ui/bsml_helpers.hpp"
#include "quest/ui/xc_native_browser.hpp"
#include "quest/ui/xc_native_lobby.hpp"
#include "quest/ui/xc_native_results.hpp"
#include "quest/voice_bridge.hpp"
#include "xc/core/runtime.hpp"

DEFINE_TYPE(XCQuestUI, XcLevelSelectionFlowCoordinator);
DEFINE_TYPE(XCQuestUI, XcModuleListViewController);
DEFINE_TYPE(XCQuestUI, XcVoiceSettingsViewController);
DEFINE_TYPE(XCQuestUI, XcMpSettingsViewController);
DEFINE_TYPE(XCQuestUI, XcMainFlowCoordinator);

namespace xc::quest::ui {

void resetMultiplayerViewsHandles() noexcept;

namespace {

// --- Custom ViewControllers & FlowCoordinators (main-thread only!) ---
SafePtrUnity<XCQuestUI::XcMainFlowCoordinator> gFlow;
SafePtrUnity<XCQuestUI::XcLevelSelectionFlowCoordinator> gSongSelectFlow;
SafePtrUnity<XCQuestUI::XcModuleListViewController> gHubVc;
SafePtrUnity<XCQuestUI::XcVoiceSettingsViewController> gVoiceSettingsVc;
SafePtrUnity<XCQuestUI::XcMpSettingsViewController> gMpSettingsVc;
SafePtrUnity<XCQuestUI::XcServerBrowserViewController> gServerBrowserVc;
SafePtrUnity<XCQuestUI::XcRoomSettingsViewController> gRoomSettingsVc;
SafePtrUnity<XCQuestUI::XcLobbyCenterViewController> gLobbyCenterVc;
SafePtrUnity<XCQuestUI::XcPlayerListViewController> gPlayerListVc;
SafePtrUnity<XCQuestUI::XcResultsViewController> gResultsVc;

// --- Prominent Kick / Ban / Timeout / Disconnect Notice Modal (on MpHome) ---
SafePtrUnity<BSML::ModalView> gDisconnectModal;
SafePtrUnity<HMUI::ViewController> gDisconnectModalParentVc;
SafePtrUnity<TMPro::TextMeshProUGUI> gDisconnectModalTitle;
SafePtrUnity<TMPro::TextMeshProUGUI> gDisconnectModalBody;
bool gDisconnectModalVisible = false;

// --- Native Beat Saber 1.40.8 ViewControllers (resolved from scene, zero hooks!) ---
SafePtrUnity<GlobalNamespace::MultiplayerModeSelectionViewController> gNativeModeSelect;
SafePtrUnity<GlobalNamespace::ServerCodeEntryViewController> gNativeCodeEntry;
SafePtrUnity<GlobalNamespace::SelectModifiersViewController> gNativeModifiers;
SafePtrUnity<GlobalNamespace::PlatformLeaderboardViewController> gNativeLeaderboard;
SafePtrUnity<GlobalNamespace::LobbySetupViewController> gNativeLobbySetup;
SafePtrUnity<GlobalNamespace::GameplaySetupViewController> gNativeGameplaySetup;
SafePtrUnity<GlobalNamespace::ServerPlayerListViewController> gNativePlayerList;
SafePtrUnity<GlobalNamespace::MultiplayerResultsViewController> gNativeResults;
SafePtrUnity<GlobalNamespace::GameServerBrowserViewController> gNativeBrowser;

// Keep exact delegate handles so we unsubscribe cleanly on DidDeactivate!
SafePtr<System::Action_2<UnityW<GlobalNamespace::MultiplayerModeSelectionViewController>,
                         GlobalNamespace::MultiplayerModeSelectionViewController_MenuButton>> gModeSelectDelegate;
SafePtr<System::Action_2<bool, StringW>> gCodeEntryDelegate;
SafePtr<System::Action> gLobbySelectBeatmapDel;
SafePtr<System::Action> gLobbySelectModsDel;
SafePtr<System::Action> gLobbyClearBeatmapDel;
SafePtr<System::Action> gLobbyClearModsDel;
SafePtr<System::Action> gLobbyStartReadyDel;
SafePtr<System::Action> gLobbyCancelUnreadyDel;
bool gNativeEventsSubscribed = false;

XcPage gCurrentPage = XcPage::Hub;
XcPage gMpSettingsReturnPage = XcPage::Hub;
std::optional<XcPage> gRequestedInitialPage;
std::optional<XcPage> gPendingPage;
bool gFlowActive = false;
bool gLobbyShowingLeaderboard = false;
std::string gLastLeaderboardKey;
std::chrono::steady_clock::time_point gLastPeriodicRefresh{};

std::function<void()> gRetryIdentityCb;
std::function<void(std::function<void(std::string)>)> gRestProbeCb;
std::function<void(std::function<void(std::string)>)> gEnetProbeCb;

// --- Hub ViewController cached widgets ---
SafePtrUnity<TMPro::TextMeshProUGUI> gHubMpStatus;
SafePtrUnity<TMPro::TextMeshProUGUI> gHubVoiceStatus;
SafePtrUnity<TMPro::TextMeshProUGUI> gHubFooter;
SafePtrUnity<UnityEngine::UI::Button> gHubMpOpenBtn;
SafePtrUnity<BSML::ToggleSetting> gHubMpToggle;
SafePtrUnity<BSML::ToggleSetting> gHubVoiceToggle;
bool gHubSyncing = false;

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

// ============================================================================
// BSML XML Templates (1:1 PC XC visual layout + translucent glass panels)
// ============================================================================

// Exact 1:1 PC ModuleListView.bsml (NO extra top header box, native toggles, no duplicate Settings btn!)
constexpr std::string_view kModuleListBsml = R"xml(
<vertical child-control-height='true' child-expand-height='false' child-align='UpperCenter'
          vertical-fit='PreferredSize' pref-width='122' spacing='2.4' pad='2'>

  <!-- Multiplayer Module Row -->
  <horizontal bg='round-rect-panel' background-color='#000000' background-alpha='0.56'
              pad-left='4' pad-right='4' pad-top='1.5' pad-bottom='1.5'
              spacing='3' pref-width='120' pref-height='20'
              child-control-width='true' child-expand-width='false' child-align='MiddleLeft'>
    <vertical pref-width='52' pref-height='17' child-control-width='true' child-expand-width='true'
              child-control-height='true' child-expand-height='false' child-align='MiddleLeft' spacing='0.2'>
      <text text='Multiplayer' font-size='4.4' pref-width='52' pref-height='5.8' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />
      <text text='Crossplay ENet multiplayer (PC &amp; Quest)' font-size='2.8' color='#CCCCCC' pref-width='52' pref-height='4.5' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />
      <text tags='hub-mp-status' text='Ready' font-size='2.8' color='#7CE8FF' pref-width='52' pref-height='4.5' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />
    </vertical>
    <action-button tags='hub-mp-open' text='Open' pref-width='22' pref-height='8.5' hover-hint='Open XC Multiplayer' />
    <icon-button tags='hub-mp-gear' icon='#SettingsIcon' pref-width='9' pref-height='8.5' hover-hint='XC Multiplayer &amp; Server settings' />
    <horizontal tags='hub-mp-toggle-slot' pref-width='20' pref-height='8.5' child-align='MiddleCenter' />
  </horizontal>

  <!-- Voice Chat Module Row (exact PC layout: empty 22-unit spacer, gear icon, toggle switch) -->
  <horizontal bg='round-rect-panel' background-color='#000000' background-alpha='0.56'
              pad-left='4' pad-right='4' pad-top='1.5' pad-bottom='1.5'
              spacing='3' pref-width='120' pref-height='20'
              child-control-width='true' child-expand-width='false' child-align='MiddleLeft'>
    <vertical pref-width='52' pref-height='17' child-control-width='true' child-expand-width='true'
              child-control-height='true' child-expand-height='false' child-align='MiddleLeft' spacing='0.2'>
      <text text='Voice Chat' font-size='4.4' pref-width='52' pref-height='5.8' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />
      <text text='Standalone Opus voice chat (Lobby Code &amp; Multiplayer)' font-size='2.8' color='#CCCCCC' pref-width='52' pref-height='4.5' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />
      <text tags='hub-voice-status' text='Idle' font-size='2.8' color='#7CE8FF' pref-width='52' pref-height='4.5' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />
    </vertical>
    <horizontal pref-width='22' pref-height='8.5' />
    <icon-button tags='hub-voice-gear' icon='#SettingsIcon' pref-width='9' pref-height='8.5' hover-hint='Voice Chat settings' />
    <horizontal tags='hub-voice-toggle-slot' pref-width='20' pref-height='8.5' child-align='MiddleCenter' />
  </horizontal>

  <text tags='hub-footer' text='XC v0.1.0' font-size='2.8' color='#9AA5AD' align='Center' pref-width='116' word-wrapping='false' overflow-mode='Ellipsis' />
</vertical>
)xml";

// Exact 1:1 PC VoiceSettingsView.bsml (translucent glass cards + properly bounded scroll panel!)
constexpr std::string_view kVoiceSettingsBsml = R"xml(
<vertical child-control-height='true' child-expand-height='false' child-align='UpperCenter'
          spacing='1.5' pad='1.5' pref-width='112'>
  <vertical bg='round-rect-panel' background-color='#000000' background-alpha='0.58'
            pad-left='4' pad-right='4' pad-top='1.5' pad-bottom='1.5'
            spacing='0.4' pref-width='106' vertical-fit='PreferredSize'
            child-control-width='true' child-expand-width='true' child-control-height='true' child-expand-height='false'>
    <text text='Voice Chat settings' font-size='4.2' color='#00E5FF' align='Center' pref-width='98' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='voice-status' text='Status...' font-size='3.1' align='Center' pref-width='98' rich-text='true' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='voice-hint' text='Activation...' font-size='2.6' align='Center' pref-width='98' color='#95A5A6' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='voice-peers' text='' font-size='2.8' align='Center' pref-width='98' color='#CCCCCC' rich-text='true' word-wrapping='false' overflow-mode='Ellipsis' />
  </vertical>

  <!-- Bounded scroll panel (ScrollView attached directly via createBoundedScrollContent -> ZERO overlap!) -->
  <vertical tags='voice-scroll-box' bg='round-rect-panel' background-color='#000000' background-alpha='0.52'
            pref-width='106' pref-height='48' />

  <horizontal spacing='2' child-expand-width='false' child-align='MiddleCenter' pref-height='8'>
    <button tags='voice-btn-mute' text='Mute Mic' pref-width='25' pref-height='7.5' />
    <action-button tags='voice-btn-perm' text='Grant Mic' pref-width='25' pref-height='7.5' />
    <button tags='voice-btn-reconnect' text='Reconnect' pref-width='24' pref-height='7.5' />
    <button tags='voice-btn-reset-hud' text='Reset HUD' pref-width='24' pref-height='7.5' />
  </horizontal>
</vertical>
)xml";

// Exact 1:1 PC MultiplayerSettingsView.bsml (translucent glass cards + properly bounded scroll panel!)
constexpr std::string_view kMpSettingsBsml = R"xml(
<vertical child-control-height='true' child-expand-height='false' child-align='UpperCenter'
          spacing='1.5' pad='2' pref-width='96'>
  <vertical bg='round-rect-panel' background-color='#000000' background-alpha='0.58'
            pad-left='3.5' pad-right='3.5' pad-top='1.6' pad-bottom='1.6'
            spacing='0.3' pref-width='92' child-control-height='true' child-expand-height='false'>
    <text text='XC Settings' font-size='4.4' color='#00E5FF' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
    <text text='Server URL syncs across Core, Multiplayer &amp; Voice' font-size='2.6' color='#CCCCCC' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
  </vertical>

  <vertical tags='mpset-scroll-box' bg='round-rect-panel' background-color='#000000' background-alpha='0.52'
            pref-width='92' pref-height='38' />

  <vertical bg='round-rect-panel' background-color='#000000' background-alpha='0.52'
            pad-left='3' pad-right='3' pad-top='1.2' pad-bottom='1.2'
            spacing='0.5' pref-width='92' child-control-height='true' child-expand-height='false'>
    <text tags='mpset-rest-status' text='REST /status: idle' font-size='2.5' color='#CCCCCC' align='Center' pref-width='86' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='mpset-enet-status' text='ENet UDP: idle' font-size='2.5' color='#CCCCCC' align='Center' pref-width='86' word-wrapping='false' overflow-mode='Ellipsis' />
    <horizontal spacing='2' child-expand-width='false' child-align='MiddleCenter' pref-height='7.5'>
      <button tags='mpset-btn-rest' text='Test REST' pref-width='28' pref-height='7' />
      <button tags='mpset-btn-enet' text='Test ENet' pref-width='28' pref-height='7' />
    </horizontal>
  </vertical>
</vertical>
)xml";

constexpr std::string_view kDisconnectNoticeModalBsml = R"xml(
<vertical bg='round-rect-panel' background-color='#000000' background-alpha='0.94'
          pad-left='5' pad-right='5' pad-top='3' pad-bottom='3'
          spacing='2.2' pref-width='86' pref-height='44'
          child-control-height='true' child-expand-height='false' child-align='MiddleCenter'>
  <text tags='dn-title' text='Disconnected' font-size='5.0' color='#FF7755' align='Center' pref-width='76'
        rich-text='true' word-wrapping='false' overflow-mode='Ellipsis' />
  <text tags='dn-body' text='' font-size='3.3' color='#EEEEEE' align='Center' pref-width='76' pref-height='16'
        rich-text='true' word-wrapping='true' overflow-mode='Ellipsis' />
  <horizontal child-expand-width='false' child-align='MiddleCenter' pref-height='9'>
    <action-button tags='dn-btn-ok' text='OK' pref-width='28' pref-height='8.2' font-size='3.6' />
  </horizontal>
</vertical>
)xml";

bool isDisconnectNoticeHostPage(XcPage page) noexcept {
    return page == XcPage::MpHome || page == XcPage::MpBrowser || page == XcPage::MpCodeEntry;
}

void hideDisconnectNoticeModal(bool animated = true) noexcept {
    try {
        gDisconnectModalVisible = false;
        if (gDisconnectModal.isAlive()) {
            auto* hmModal = static_cast<HMUI::ModalView*>(gDisconnectModal.ptr());
            if (hmModal && hmModal->_isShown) {
                hmModal->Hide(animated, nullptr);
            }
        }
    } catch (...) {
    }
}

void maybeShowDisconnectNoticeModal() noexcept {
    try {
        if (!gFlow.isAlive() || !gFlowActive || !isDisconnectNoticeHostPage(gCurrentPage)) return;
        if (gFlow->get_isInTransition() || gPendingPage.has_value()) return;
        if (gDisconnectModalVisible) return;
        if (!MultiplayerBridge::instance().hasPendingDisconnectNotice()) return;

        HMUI::ViewController* hostVc = nullptr;
        if (gCurrentPage == XcPage::MpHome) {
            hostVc = gNativeModeSelect.isAlive()
                         ? static_cast<HMUI::ViewController*>(gNativeModeSelect.ptr())
                         : (gServerBrowserVc.isAlive()
                                ? static_cast<HMUI::ViewController*>(gServerBrowserVc.ptr())
                                : nullptr);
        } else if (gCurrentPage == XcPage::MpBrowser) {
            hostVc = gNativeBrowser.isAlive()
                         ? static_cast<HMUI::ViewController*>(gNativeBrowser.ptr())
                         : (gServerBrowserVc.isAlive()
                                ? static_cast<HMUI::ViewController*>(gServerBrowserVc.ptr())
                                : nullptr);
        } else if (gCurrentPage == XcPage::MpCodeEntry) {
            hostVc = gNativeCodeEntry.isAlive()
                         ? static_cast<HMUI::ViewController*>(gNativeCodeEntry.ptr())
                         : nullptr;
        }
        if (!hostVc || !hostVc->get_isActiveAndEnabled() || hostVc->get_isInTransition() ||
            safePtr(hostVc->get_screen()) == nullptr) {
            return;  // Wait until center ViewController is fully active and attached to a Screen!
        }

        if (!gDisconnectModal.isAlive() || gDisconnectModalParentVc.ptr() != hostVc) {
            if (gDisconnectModal.isAlive()) {
                hideDisconnectNoticeModal(false);
                UnityEngine::Object::Destroy(gDisconnectModal->get_gameObject());
                gDisconnectModal = nullptr;
            }
            auto* modal = BSML::Lite::CreateModal(
                hostVc->get_transform(),
                UnityEngine::Vector2(0.0f, 0.0f),
                UnityEngine::Vector2(86.0f, 44.0f),
                []() { gDisconnectModalVisible = false; },
                true);
            if (!modal) return;
            modal->moveToCenter = true;
            auto parser = parseBsml(kDisconnectNoticeModalBsml, modal->get_transform(), nullptr, 0.92f);
            gDisconnectModalTitle = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "dn-title");
            gDisconnectModalBody = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "dn-body");
            bindButton(parser, "dn-btn-ok", []() {
                hideDisconnectNoticeModal(true);
            });
            gDisconnectModal = modal;
            gDisconnectModalParentVc = hostVc;
        }

        auto* hmModal = static_cast<HMUI::ModalView*>(gDisconnectModal.ptr());
        if (!hmModal || hmModal->_isShown) return;

        auto notice = MultiplayerBridge::instance().consumePendingDisconnectNotice();
        if (!notice.has_value()) return;

        std::string titleColor = "#FFAA44";
        if (notice->title == "Banned by Host") {
            titleColor = "#FF5A5A";
        } else if (notice->title == "Kicked by Host") {
            titleColor = "#FF7755";
        } else if (notice->title == "Connection Timed Out") {
            titleColor = "#FFD54F";
        }
        if (gDisconnectModalTitle.isAlive()) {
            gDisconnectModalTitle->set_text("<color=" + titleColor + "><b>" + notice->title + "</b></color>");
        }
        if (gDisconnectModalBody.isAlive()) {
            gDisconnectModalBody->set_text(notice->message);
        }
        gDisconnectModalVisible = true;
        hmModal->Show(true, true, nullptr);
    } catch (const std::exception& e) {
        UiLog.error("maybeShowDisconnectNoticeModal exception: {}", e.what());
    } catch (...) {
    }
}

// ============================================================================
// Native Beat Saber 1.40.8 View Resolution Helpers (1:1 PC VanillaViews.cs!)
// ============================================================================

template <typename T>
T* findSceneObject() noexcept {
    try {
        if (auto* container = BSML::Helpers::GetDiContainer()) {
            if (auto* resolved = container->TryResolve<T*>()) {
                return resolved;
            }
        }
        auto all = UnityEngine::Resources::FindObjectsOfTypeAll<T*>();
        if (all) {
            T* fallback = nullptr;
            for (int i = 0; i < all.size(); ++i) {
                auto* obj = all[i];
                if (!obj) continue;
                if (!fallback) fallback = obj;
                if constexpr (std::is_base_of_v<UnityEngine::Component, T>) {
                    auto* go = safePtr(obj->get_gameObject());
                    if (go && go->get_scene().IsValid()) {
                        return obj;
                    }
                } else {
                    return obj;
                }
            }
            return fallback;
        }
    } catch (...) {
    }
    return nullptr;
}

void resolveNativeViews() noexcept {
    try {
        auto* mainFlow = BSML::Helpers::GetMainFlowCoordinator();
        if (mainFlow) {
            if (auto* mpFlow = safePtr(mainFlow->_multiplayerModeSelectionFlowCoordinator)) {
                if (!gNativeModeSelect.isAlive()) {
                    gNativeModeSelect = safePtr(mpFlow->_multiplayerModeSelectionViewController);
                }
                if (!gNativeCodeEntry.isAlive()) {
                    gNativeCodeEntry = safePtr(mpFlow->_serverCodeEntryViewController);
                }
                if (auto* lobbyFlow = safePtr(mpFlow->_gameServerLobbyFlowCoordinator)) {
                    if (!gNativeLobbySetup.isAlive()) {
                        gNativeLobbySetup = safePtr(lobbyFlow->_lobbySetupViewController);
                    }
                    if (!gNativeGameplaySetup.isAlive()) {
                        gNativeGameplaySetup = safePtr(lobbyFlow->_gameplaySetupViewController);
                    }
                    if (!gNativePlayerList.isAlive()) {
                        gNativePlayerList = safePtr(lobbyFlow->_serverPlayerListViewController);
                    }
                    if (!gNativeResults.isAlive()) {
                        gNativeResults = safePtr(lobbyFlow->_multiplayerResultsViewController);
                    }
                }
            }
        }
        if (!gNativeModeSelect.isAlive()) gNativeModeSelect = findSceneObject<GlobalNamespace::MultiplayerModeSelectionViewController>();
        if (!gNativeCodeEntry.isAlive()) gNativeCodeEntry = findSceneObject<GlobalNamespace::ServerCodeEntryViewController>();
        if (!gNativeModifiers.isAlive()) gNativeModifiers = findSceneObject<GlobalNamespace::SelectModifiersViewController>();
        if (!gNativeLeaderboard.isAlive()) gNativeLeaderboard = findSceneObject<GlobalNamespace::PlatformLeaderboardViewController>();
        if (!gNativeLobbySetup.isAlive()) gNativeLobbySetup = findSceneObject<GlobalNamespace::LobbySetupViewController>();
        if (!gNativeGameplaySetup.isAlive()) gNativeGameplaySetup = findSceneObject<GlobalNamespace::GameplaySetupViewController>();
        if (!gNativePlayerList.isAlive()) gNativePlayerList = findSceneObject<GlobalNamespace::ServerPlayerListViewController>();
        if (!gNativeResults.isAlive()) gNativeResults = findSceneObject<GlobalNamespace::MultiplayerResultsViewController>();
        if (!gNativeBrowser.isAlive()) gNativeBrowser = findSceneObject<GlobalNamespace::GameServerBrowserViewController>();
    } catch (const std::exception& e) {
        UiLog.warn("resolveNativeViews exception: {}", e.what());
    } catch (...) {
    }
}

void configureModeSelectionForXc(bool forXc) noexcept {
    try {
        if (!gNativeModeSelect.isAlive()) return;
        auto* ms = gNativeModeSelect.ptr();
        if (ms->_gameBrowserButton) {
            ms->_gameBrowserButton->get_gameObject()->SetActive(true);
            ms->_gameBrowserButton->set_interactable(true);
        }
        if (ms->_createServerButton) {
            ms->_createServerButton->get_gameObject()->SetActive(true);
            ms->_createServerButton->set_interactable(true);
        }
        if (ms->_joinWithCodeButton) {
            ms->_joinWithCodeButton->get_gameObject()->SetActive(true);
            ms->_joinWithCodeButton->set_interactable(true);
        }
        if (ms->_quickPlayButton) {
            ms->_quickPlayButton->get_gameObject()->SetActive(true);
            ms->_quickPlayButton->set_interactable(true);
        }
        if (ms->_maintenanceMessageText) {
            ms->_maintenanceMessageText->get_gameObject()->SetActive(!forXc);
        }
        if (ms->_customServerEndPointText && forXc) {
            auto cfg = xc::core::Runtime::instance().configSnapshot();
            std::string user = MultiplayerBridge::instance().localUserName();
            ms->_customServerEndPointText->get_gameObject()->SetActive(true);
            ms->_customServerEndPointText->set_text("XC Server: " + cfg.serverUrl + "  ·  " + user);
        }
    } catch (...) {
    }
}

void subscribeNativeDelegates(bool on) noexcept {
    try {
        if (on && gNativeEventsSubscribed) return;
        if (!on && !gNativeEventsSubscribed) return;

        if (on) {
            resolveNativeViews();
            if (gNativeModeSelect.isAlive()) {
                auto* del = custom_types::MakeDelegate<
                    System::Action_2<UnityW<GlobalNamespace::MultiplayerModeSelectionViewController>,
                                     GlobalNamespace::MultiplayerModeSelectionViewController_MenuButton>*>(
                    std::function<void(UnityW<GlobalNamespace::MultiplayerModeSelectionViewController>,
                                       GlobalNamespace::MultiplayerModeSelectionViewController_MenuButton)>(
                        [](UnityW<GlobalNamespace::MultiplayerModeSelectionViewController>,
                           GlobalNamespace::MultiplayerModeSelectionViewController_MenuButton btn) {
                            using MB = GlobalNamespace::MultiplayerModeSelectionViewController_MenuButton;
                            try {
                                auto curSnap = MultiplayerBridge::instance().roomSnapshot();
                                const bool busyConn =
                                    curSnap.inRoom ||
                                    curSnap.connectionState == xc::multiplayer::ConnectionState::Connecting ||
                                    curSnap.connectionState == xc::multiplayer::ConnectionState::Handshaking;
                                if (btn == MB::CreateServer) {
                                    if (!busyConn) MultiplayerBridge::instance().createRoom();
                                } else if (btn == MB::JoinWithCode) {
                                    navigateTo(XcPage::MpCodeEntry);
                                } else if (btn == MB::QuickPlay) {
                                    if (!busyConn) MultiplayerBridge::instance().quickPlay();
                                } else if (btn == MB::GameBrowser) {
                                    navigateTo(XcPage::MpBrowser);
                                }
                            } catch (const std::exception& e) {
                                UiLog.error("ModeSelection callback exception: {}", e.what());
                            } catch (...) {
                            }
                        }));
                gModeSelectDelegate = del;
                gNativeModeSelect->add_didFinishEvent(del);
            }

            if (gNativeCodeEntry.isAlive()) {
                auto* del = custom_types::MakeDelegate<System::Action_2<bool, StringW>*>(
                    std::function<void(bool, StringW)>([](bool join, StringW code) {
                        try {
                            std::string c = code ? static_cast<std::string>(code) : "";
                            navigateTo(XcPage::MpHome);
                            if (join && !c.empty()) {
                                MultiplayerBridge::instance().joinRoom(c);
                            }
                        } catch (...) {
                        }
                    }));
                gCodeEntryDelegate = del;
                gNativeCodeEntry->add_didFinishEvent(del);
            }

            if (gNativeLobbySetup.isAlive()) {
                auto* beatmapDel = custom_types::MakeDelegate<System::Action*>(
                    std::function<void()>([]() {
                        auto snap = MultiplayerBridge::instance().roomSnapshot();
                        if (snap.inRoom && snap.phase == xc::protocol::RoomPhase::Lobby &&
                            snap.startStage == xc::protocol::StartStage::None) {
                            openNativeSongSelector();
                        }
                    }));
                auto* modsDel = custom_types::MakeDelegate<System::Action*>(
                    std::function<void()>([]() {
                        auto snap = MultiplayerBridge::instance().roomSnapshot();
                        if (snap.inRoom && snap.phase == xc::protocol::RoomPhase::Lobby &&
                            snap.startStage == xc::protocol::StartStage::None) {
                            navigateTo(XcPage::MpModifiers);
                        }
                    }));
                auto* clearBeatmapDel = custom_types::MakeDelegate<System::Action*>(
                    std::function<void()>([]() {
                        auto snap = MultiplayerBridge::instance().roomSnapshot();
                        if (!snap.inRoom || snap.isHost() ||
                            snap.phase != xc::protocol::RoomPhase::Lobby ||
                            snap.startStage != xc::protocol::StartStage::None) {
                            return;
                        }
                        xc::protocol::Suggestion sug;
                        if (auto it = snap.suggestions.find(snap.localPlayerId); it != snap.suggestions.end()) {
                            sug = it->second;
                        }
                        sug.level.reset();
                        MultiplayerBridge::instance().suggest(sug);
                    }));
                auto* clearModsDel = custom_types::MakeDelegate<System::Action*>(
                    std::function<void()>([]() {
                        auto snap = MultiplayerBridge::instance().roomSnapshot();
                        if (!snap.inRoom || snap.isHost() ||
                            snap.phase != xc::protocol::RoomPhase::Lobby ||
                            snap.startStage != xc::protocol::StartStage::None) {
                            return;
                        }
                        if (snap.settings.perPlayerModifiers) {
                            xc::protocol::PlayerOptions opts;
                            if (auto it = snap.playerOptions.find(snap.localPlayerId); it != snap.playerOptions.end()) {
                                opts = it->second;
                            }
                            opts.hasModifiers = false;
                            opts.modifiers = xc::protocol::ModifierFlags::None;
                            MultiplayerBridge::instance().setPlayerOptions(opts);
                        } else {
                            xc::protocol::Suggestion sug;
                            if (auto it = snap.suggestions.find(snap.localPlayerId); it != snap.suggestions.end()) {
                                sug = it->second;
                            }
                            sug.hasModifiers = false;
                            sug.modifiers = xc::protocol::ModifierFlags::None;
                            sug.songSpeed = xc::protocol::SongSpeed::Normal;
                            MultiplayerBridge::instance().suggest(sug);
                        }
                    }));
                auto* startReadyDel = custom_types::MakeDelegate<System::Action*>(
                    std::function<void()>([]() {
                        auto snap = MultiplayerBridge::instance().roomSnapshot();
                        if (!snap.inRoom) return;
                        if (snap.isHost()) {
                            MultiplayerBridge::instance().startRound(true);
                        } else {
                            if (!snap.localPlayer() || !snap.localPlayer()->isReady) {
                                MultiplayerBridge::instance().toggleReady();
                            }
                        }
                    }));
                auto* cancelUnreadyDel = custom_types::MakeDelegate<System::Action*>(
                    std::function<void()>([]() {
                        auto snap = MultiplayerBridge::instance().roomSnapshot();
                        if (!snap.inRoom) return;
                        if (snap.isHost() &&
                            (snap.phase == xc::protocol::RoomPhase::Playing || snap.phase == xc::protocol::RoomPhase::Loading)) {
                            MultiplayerBridge::instance().stopRound();
                        } else if (snap.isHost() && snap.startStage != xc::protocol::StartStage::None) {
                            MultiplayerBridge::instance().cancelStart();
                        } else if (snap.localPlayer() && snap.localPlayer()->isReady) {
                            MultiplayerBridge::instance().toggleReady();
                        }
                    }));
                gLobbySelectBeatmapDel = beatmapDel;
                gLobbySelectModsDel = modsDel;
                gLobbyClearBeatmapDel = clearBeatmapDel;
                gLobbyClearModsDel = clearModsDel;
                gLobbyStartReadyDel = startReadyDel;
                gLobbyCancelUnreadyDel = cancelUnreadyDel;
                gNativeLobbySetup->add_selectBeatmapEvent(beatmapDel);
                gNativeLobbySetup->add_selectModifiersEvent(modsDel);
                gNativeLobbySetup->add_clearSuggestedBeatmapEvent(clearBeatmapDel);
                gNativeLobbySetup->add_clearSuggestedModifiersEvent(clearModsDel);
                gNativeLobbySetup->add_startGameOrReadyEvent(startReadyDel);
                gNativeLobbySetup->add_cancelGameOrUnreadyEvent(cancelUnreadyDel);
            }
            if (gNativeResults.isAlive()) {
                NativeResultsPresenter::instance().subscribe(
                    gNativeResults.ptr(), true,
                    []() {
                        if (!gFlowActive || gCurrentPage != XcPage::MpResults) return;
                        MultiplayerBridge::instance().clearPendingResults();
                        navigateTo(XcPage::MpLobby);
                    },
                    []() {
                        if (!gFlowActive || gCurrentPage != XcPage::MpResults) return;
                        MultiplayerBridge::instance().clearPendingResults();
                        MultiplayerBridge::instance().leaveRoom();
                        if (gCurrentPage != XcPage::MpHome) {
                            navigateTo(XcPage::MpHome);
                        }
                    });
            }
            gNativeEventsSubscribed = true;
        } else {
            NativeResultsPresenter::instance().subscribe(
                gNativeResults.isAlive() ? gNativeResults.ptr() : nullptr, false);
            NativeServerBrowser::instance().setXcActive(nullptr, false);
            if (gNativeModeSelect.isAlive() && gModeSelectDelegate.isHandleValid() && gModeSelectDelegate.ptr()) {
                gNativeModeSelect->remove_didFinishEvent(gModeSelectDelegate.ptr());
            }
            if (gNativeCodeEntry.isAlive() && gCodeEntryDelegate.isHandleValid() && gCodeEntryDelegate.ptr()) {
                gNativeCodeEntry->remove_didFinishEvent(gCodeEntryDelegate.ptr());
            }
            if (gNativeLobbySetup.isAlive()) {
                if (gLobbySelectBeatmapDel.isHandleValid() && gLobbySelectBeatmapDel.ptr())
                    gNativeLobbySetup->remove_selectBeatmapEvent(gLobbySelectBeatmapDel.ptr());
                if (gLobbySelectModsDel.isHandleValid() && gLobbySelectModsDel.ptr())
                    gNativeLobbySetup->remove_selectModifiersEvent(gLobbySelectModsDel.ptr());
                if (gLobbyClearBeatmapDel.isHandleValid() && gLobbyClearBeatmapDel.ptr())
                    gNativeLobbySetup->remove_clearSuggestedBeatmapEvent(gLobbyClearBeatmapDel.ptr());
                if (gLobbyClearModsDel.isHandleValid() && gLobbyClearModsDel.ptr())
                    gNativeLobbySetup->remove_clearSuggestedModifiersEvent(gLobbyClearModsDel.ptr());
                if (gLobbyStartReadyDel.isHandleValid() && gLobbyStartReadyDel.ptr())
                    gNativeLobbySetup->remove_startGameOrReadyEvent(gLobbyStartReadyDel.ptr());
                if (gLobbyCancelUnreadyDel.isHandleValid() && gLobbyCancelUnreadyDel.ptr())
                    gNativeLobbySetup->remove_cancelGameOrUnreadyEvent(gLobbyCancelUnreadyDel.ptr());
            }
            NativeLobbyUi::instance().setActive(false);
            configureModeSelectionForXc(false);
            gModeSelectDelegate = nullptr;
            gCodeEntryDelegate = nullptr;
            gLobbySelectBeatmapDel = nullptr;
            gLobbySelectModsDel = nullptr;
            gLobbyClearBeatmapDel = nullptr;
            gLobbyClearModsDel = nullptr;
            gLobbyStartReadyDel = nullptr;
            gLobbyCancelUnreadyDel = nullptr;
            gNativeEventsSubscribed = false;
        }
    } catch (const std::exception& e) {
        UiLog.warn("subscribeNativeDelegates exception: {}", e.what());
    } catch (...) {
    }
}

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
        resolveNativeViews();
        if (!gHubVc.isAlive()) gHubVc = BSML::Helpers::CreateViewController<XCQuestUI::XcModuleListViewController*>();
        if (!gVoiceSettingsVc.isAlive()) gVoiceSettingsVc = BSML::Helpers::CreateViewController<XCQuestUI::XcVoiceSettingsViewController*>();
        if (!gMpSettingsVc.isAlive()) gMpSettingsVc = BSML::Helpers::CreateViewController<XCQuestUI::XcMpSettingsViewController*>();
        if (!gServerBrowserVc.isAlive()) gServerBrowserVc = BSML::Helpers::CreateViewController<XCQuestUI::XcServerBrowserViewController*>();
        if (!gRoomSettingsVc.isAlive()) gRoomSettingsVc = BSML::Helpers::CreateViewController<XCQuestUI::XcRoomSettingsViewController*>();
        if (!gLobbyCenterVc.isAlive()) gLobbyCenterVc = BSML::Helpers::CreateViewController<XCQuestUI::XcLobbyCenterViewController*>();
        if (!gPlayerListVc.isAlive()) gPlayerListVc = BSML::Helpers::CreateViewController<XCQuestUI::XcPlayerListViewController*>();
        if (!gResultsVc.isAlive()) gResultsVc = BSML::Helpers::CreateViewController<XCQuestUI::XcResultsViewController*>();
    } catch (const std::exception& e) {
        UiLog.error("ensureViewControllersCreated exception: {}", e.what());
    } catch (...) {
    }
}

void ensureSongSelectionFlowCreated() noexcept {
    try {
        if (gSongSelectFlow.isAlive()) return;
        auto* flow = BSML::Helpers::CreateFlowCoordinator<XCQuestUI::XcLevelSelectionFlowCoordinator*>();
        if (!flow) return;

        // 1. Inject Zenject fields on LevelSelectionFlowCoordinator.
        if (auto* container = BSML::Helpers::GetDiContainer()) {
            try {
                container->Inject(flow);
            } catch (const std::exception& e) {
                UiLog.warn("DiContainer::Inject on XcLevelSelectionFlowCoordinator: {}", e.what());
            } catch (...) {
            }
        }

        // 2. Defensive fallback from Beat Saber's already-injected SoloFreePlayFlowCoordinator!
        auto* mainFlow = BSML::Helpers::GetMainFlowCoordinator();
        if (mainFlow && mainFlow->_soloFreePlayFlowCoordinator) {
            auto* solo = mainFlow->_soloFreePlayFlowCoordinator.ptr();
            if (!flow->playerDataModel && solo->playerDataModel) {
                flow->playerDataModel = solo->playerDataModel;
            }
            if (!flow->levelSelectionNavigationController && solo->levelSelectionNavigationController) {
                flow->levelSelectionNavigationController = solo->levelSelectionNavigationController;
            }
            if (!flow->_searchFilterParamsViewController && solo->_searchFilterParamsViewController) {
                flow->_searchFilterParamsViewController = solo->_searchFilterParamsViewController;
            }
            if (!flow->_levelSearchViewController && solo->_levelSearchViewController) {
                flow->_levelSearchViewController = solo->_levelSearchViewController;
            }
        }

        UiLog.info("XcLevelSelectionFlowCoordinator initialized (nav={}, pdm={}, search={})",
                   flow->levelSelectionNavigationController != nullptr,
                   flow->playerDataModel != nullptr,
                   flow->_levelSearchViewController != nullptr);
        gSongSelectFlow = flow;
    } catch (const std::exception& e) {
        UiLog.error("ensureSongSelectionFlowCreated exception: {}", e.what());
    } catch (...) {
    }
}

void updateLeaderboardForSelection(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    try {
        if (!gNativeLeaderboard.isAlive() || !snap.selection.has_value()) return;
        const auto& lvl = snap.selection->level;
        auto* localLvl = MultiplayerBridge::instance().findLevel(lvl.levelId);
        std::string keySig = lvl.levelId + "|" + lvl.characteristic + "|" +
                             std::to_string(static_cast<int>(lvl.difficulty)) + "|" +
                             (localLvl != nullptr ? "1" : "0");
        if (keySig == gLastLeaderboardKey) return;

        auto* charSO = findBeatmapCharacteristic(lvl.characteristic);
        if (!charSO) return;

        StringW resolvedId = (localLvl && localLvl->levelID) ? localLvl->levelID : StringW(lvl.levelId);
        GlobalNamespace::BeatmapDifficulty bd = static_cast<GlobalNamespace::BeatmapDifficulty>(static_cast<int>(lvl.difficulty));
        GlobalNamespace::BeatmapKey key(charSO, bd, resolvedId);
        gNativeLeaderboard->SetData(byref(key));
        gLastLeaderboardKey = keySig;
    } catch (...) {
    }
}

std::string buildLobbyTitle(const xc::multiplayer::RoomSnapshot& snap) {
    if (!snap.inRoom) return "<color=#00E5FF>XC</color> Multiplayer";
    const char* phase = snap.phase == xc::protocol::RoomPhase::Playing ? "Playing"
                        : (snap.phase == xc::protocol::RoomPhase::Loading ? "Loading" : "Lobby");
    std::string codePart;
    if (snap.kind != xc::protocol::RoomKind::QuickPlay && NativeLobbyUi::instance().isCodeVisible()) {
        codePart = " · " + snap.roomCode;
    }
    return "<color=#00E5FF>XC</color> Multiplayer" + codePart + " · " + phase;
}

HMUI::ViewController* activeLobbyPlayersView() noexcept {
    if (gNativePlayerList.isAlive()) {
        return gNativePlayerList.ptr();
    }
    return gPlayerListVc.isAlive() ? static_cast<HMUI::ViewController*>(gPlayerListVc.ptr()) : nullptr;
}

void setRightScreenTab(bool showLeaderboard) noexcept {
    try {
        if (!gFlow.isAlive() || !gFlowActive || gCurrentPage != XcPage::MpLobby) return;
        NativeLobbyUi::instance().hideHostModal(false);
        auto snap = MultiplayerBridge::instance().roomSnapshot();
        if (showLeaderboard && gNativeLeaderboard.isAlive() && snap.selection.has_value()) {
            gLobbyShowingLeaderboard = true;
            gLastLeaderboardKey.clear();
            updateLeaderboardForSelection(snap);
            gFlow->SetRightScreenViewController(gNativeLeaderboard.ptr(), HMUI::ViewController_AnimationType::None);
            NativeLobbyUi::instance().setRightTabHost(gNativeLeaderboard.ptr(), true);
        } else {
            gLobbyShowingLeaderboard = false;
            auto* playersVc = activeLobbyPlayersView();
            NativeLobbyUi::instance().setPlayerListGuard(true);
            gFlow->SetRightScreenViewController(playersVc, HMUI::ViewController_AnimationType::None);
            NativeLobbyUi::instance().setRightTabHost(playersVc, false);
        }
        refreshActiveViews();
    } catch (...) {
    }
}

void ensureNativeLobbyAttached(XCQuestUI::XcMainFlowCoordinator* flow) noexcept {
    try {
        if (!flow || !gNativeLobbySetup.isAlive() || !gNativeGameplaySetup.isAlive()) return;
        HMUI::TitleViewController* titleVc = nullptr;
        if (auto* ss = safePtr(flow->_screenSystem)) {
            titleVc = safePtr(ss->get_titleViewController());
        }
        NativeLobbyUi::instance().attach(
            gNativeLobbySetup.ptr(),
            gNativeGameplaySetup.ptr(),
            gNativePlayerList.isAlive() ? gNativePlayerList.ptr() : nullptr,
            gNativeLeaderboard.isAlive() ? gNativeLeaderboard.ptr() : nullptr,
            titleVc,
            []() {
                gMpSettingsReturnPage = XcPage::MpLobby;
                navigateTo(XcPage::MpSettings);
            },
            [](bool showBoard) {
                setRightScreenTab(showBoard);
            },
            []() {
                refreshActiveViews();
            });
    } catch (...) {
    }
}

void applyPageLayout(XCQuestUI::XcMainFlowCoordinator* flow, XcPage page, bool initial) noexcept {
    try {
        if (!flow) return;
        ensureViewControllersCreated();

        HMUI::ViewController* center = nullptr;
        HMUI::ViewController* left = nullptr;
        HMUI::ViewController* right = nullptr;
        std::string title = "XC";

        auto snap = MultiplayerBridge::instance().roomSnapshot();
        const bool useNativeLobby = gNativeLobbySetup.isAlive() && gNativeGameplaySetup.isAlive();
        bool wantLobbyLeaderboard = false;
        bool useNativeResults = false;
        bool useNativeBrowser = false;

        switch (page) {
            case XcPage::Hub:
                title = "XC";
                center = gHubVc.isAlive() ? gHubVc.ptr() : nullptr;
                break;
            case XcPage::VoiceSettings:
                title = "XC VOICE";
                center = gVoiceSettingsVc.isAlive() ? gVoiceSettingsVc.ptr() : nullptr;
                break;
            case XcPage::MpSettings:
                title = "<color=#00E5FF>XC</color> SETTINGS";
                center = gMpSettingsVc.isAlive() ? gMpSettingsVc.ptr() : nullptr;
                break;
            case XcPage::MpHome:
                title = "<color=#00E5FF>XC</color> Multiplayer";
                center = gNativeModeSelect.isAlive() ? static_cast<HMUI::ViewController*>(gNativeModeSelect.ptr())
                                                     : (gServerBrowserVc.isAlive() ? static_cast<HMUI::ViewController*>(gServerBrowserVc.ptr()) : nullptr);
                left = gMpSettingsVc.isAlive() ? gMpSettingsVc.ptr() : nullptr;
                right = nullptr;
                break;
            case XcPage::MpCodeEntry:
                title = "Join with code";
                center = gNativeCodeEntry.isAlive() ? static_cast<HMUI::ViewController*>(gNativeCodeEntry.ptr())
                                                    : (gNativeModeSelect.isAlive() ? static_cast<HMUI::ViewController*>(gNativeModeSelect.ptr()) : nullptr);
                break;
            case XcPage::MpBrowser:
                title = "Server Browser";
                if (gNativeBrowser.isAlive()) {
                    useNativeBrowser = true;
                    center = gNativeBrowser.ptr();
                } else {
                    center = gServerBrowserVc.isAlive() ? gServerBrowserVc.ptr() : nullptr;
                }
                left = nullptr;
                right = nullptr;
                break;
            case XcPage::MpLobby:
                title = buildLobbyTitle(snap);
                if (useNativeLobby) {
                    center = gNativeLobbySetup.ptr();
                    left = gNativeGameplaySetup.ptr();
                } else {
                    center = gLobbyCenterVc.isAlive() ? gLobbyCenterVc.ptr() : nullptr;
                    left = gRoomSettingsVc.isAlive() ? gRoomSettingsVc.ptr() : nullptr;
                }
                if (gLobbyShowingLeaderboard && gNativeLeaderboard.isAlive() && snap.selection.has_value()) {
                    wantLobbyLeaderboard = true;
                    right = gNativeLeaderboard.ptr();
                } else {
                    right = activeLobbyPlayersView();
                }
                break;
            case XcPage::MpModifiers:
                title = "Modifiers";
                if (gNativeModifiers.isAlive()) {
                    center = gNativeModifiers.ptr();
                } else {
                    center = useNativeLobby ? static_cast<HMUI::ViewController*>(gNativeLobbySetup.ptr())
                                            : (gLobbyCenterVc.isAlive() ? static_cast<HMUI::ViewController*>(gLobbyCenterVc.ptr()) : nullptr);
                }
                break;
            case XcPage::MpResults:
                title = snap.roomCode.empty()
                            ? "<color=#00E5FF>XC</color> Multiplayer"
                            : ("<color=#00E5FF>XC</color> Multiplayer · " + snap.roomCode);
                if (gNativeResults.isAlive() && snap.lastResults.has_value() && !snap.lastResults->results.empty()) {
                    useNativeResults = true;
                    center = gNativeResults.ptr();
                } else {
                    center = gResultsVc.isAlive() ? gResultsVc.ptr() : nullptr;
                }
                left = nullptr;
                right = nullptr;
                break;
        }

        if (!center) return;

        HMUI::ViewController* currentTop = nullptr;
        if (!initial) {
            currentTop = safePtr(flow->get_topViewController());
            const bool busy = flow->get_isInTransition() ||
                              (currentTop && (currentTop->get_isInTransition() ||
                                              !currentTop->get_gameObject()->get_activeInHierarchy()));
            if (busy || currentTop == nullptr) {
                // Defer without mutating gCurrentPage until the active transition finishes!
                gPendingPage = page;
                return;
            }
        }

        // Only mutate gCurrentPage & commit side effects AFTER both !center and !busy checks succeed!
        const XcPage prevPage = gCurrentPage;
        if (prevPage != page || !isDisconnectNoticeHostPage(page)) {
            hideDisconnectNoticeModal(false);
        }
        if (page != XcPage::MpLobby) {
            NativeLobbyUi::instance().hideHostModal(false);
        }
        if (page != XcPage::MpBrowser) {
            NativeServerBrowser::instance().setXcActive(nullptr, false);
        }

        if (page == XcPage::MpHome) {
            configureModeSelectionForXc(true);
        } else if (page == XcPage::MpBrowser && useNativeBrowser) {
            NativeServerBrowser::instance().setXcActive(gNativeBrowser.ptr(), true);
        } else if (page == XcPage::MpResults && useNativeResults) {
            NativeResultsPresenter::instance().subscribe(
                gNativeResults.ptr(), true,
                []() {
                    if (!gFlowActive || gCurrentPage != XcPage::MpResults) return;
                    MultiplayerBridge::instance().clearPendingResults();
                    navigateTo(XcPage::MpLobby);
                },
                []() {
                    if (!gFlowActive || gCurrentPage != XcPage::MpResults) return;
                    MultiplayerBridge::instance().clearPendingResults();
                    MultiplayerBridge::instance().leaveRoom();
                    if (gCurrentPage != XcPage::MpHome) {
                        navigateTo(XcPage::MpHome);
                    }
                });
            if (!NativeResultsPresenter::instance().prepare(gNativeResults.ptr(), snap)) {
                useNativeResults = false;
                center = gResultsVc.isAlive() ? gResultsVc.ptr() : nullptr;
                if (!center) return;
            }
        } else if (page == XcPage::MpLobby) {
            if (useNativeLobby) {
                NativeLobbyUi::instance().setPlayerListGuard(true);
                ensureNativeLobbyAttached(flow);
                gNativeGameplaySetup->Setup(
                    false, false, true, true,
                    GlobalNamespace::PlayerSettingsPanelController_PlayerSettingsPanelLayout::Multiplayer);
            }
            if (wantLobbyLeaderboard) {
                updateLeaderboardForSelection(snap);
            } else {
                gLobbyShowingLeaderboard = false;
            }
        } else if (page == XcPage::MpModifiers && gNativeModifiers.isAlive()) {
            auto flags = xc::protocol::ModifierFlags::None;
            auto speed = xc::protocol::SongSpeed::Normal;
            if (snap.isHost()) {
                flags = snap.selection.has_value()
                            ? snap.selection->modifiers
                            : MultiplayerBridge::instance().rememberedModifiers();
                speed = snap.selection.has_value()
                            ? snap.selection->songSpeed
                            : MultiplayerBridge::instance().rememberedSongSpeed();
            } else if (snap.settings.perPlayerModifiers) {
                if (auto oit = snap.playerOptions.find(snap.localPlayerId);
                    oit != snap.playerOptions.end() && oit->second.hasModifiers) {
                    flags = oit->second.modifiers;
                }
                if (snap.selection.has_value()) speed = snap.selection->songSpeed;
            } else if (auto sit = snap.suggestions.find(snap.localPlayerId);
                       sit != snap.suggestions.end() && sit->second.hasModifiers) {
                flags = sit->second.modifiers;
                speed = sit->second.songSpeed;
            }
            gNativeModifiers->Setup(toGameModifiers(flags, speed));
        }

        gCurrentPage = page;
        gPendingPage.reset();

        flow->SetTitle(title, HMUI::ViewController_AnimationType::None);
        flow->set_showBackButton(true);

        if (initial) {
            // Inside DidActivate(addedToHierarchy=true): PresentFlowCoordinator immediately applies
            // _providedMainViewController / _providedLeftScreenViewController / _providedRightScreenViewController.
            flow->ProvideInitialViewControllers(center, left, right, nullptr, nullptr);
            UiLog.info("applyPageLayout(initial) page={} center={} left={} right={} -> providedL={} providedR={}",
                       static_cast<int>(page),
                       static_cast<void*>(center),
                       static_cast<void*>(left),
                       static_cast<void*>(right),
                       static_cast<void*>(safePtr(flow->_providedLeftScreenViewController)),
                       static_cast<void*>(safePtr(flow->_providedRightScreenViewController)));
            // Guarantee _provided* fields match exact desired side screens (never stale from prior session).
            flow->_providedMainViewController = center;
            flow->_providedLeftScreenViewController = left;
            flow->_providedRightScreenViewController = right;
            flow->_providedBottomScreenViewController = nullptr;
            flow->_providedTopScreenViewController = nullptr;
        } else {
            flow->SetLeftScreenViewController(left, HMUI::ViewController_AnimationType::None);
            flow->SetRightScreenViewController(right, HMUI::ViewController_AnimationType::None);
            if (currentTop != center) {
                flow->ReplaceTopViewController(center, nullptr, HMUI::ViewController_AnimationType::None,
                                               HMUI::ViewController_AnimationDirection::Horizontal);
            }
        }

        if (page == XcPage::MpLobby && useNativeLobby) {
            NativeLobbyUi::instance().invalidate();
            NativeLobbyUi::instance().setActive(true, right);
            NativeLobbyUi::instance().setRightTabHost(right, gLobbyShowingLeaderboard);
            NativeLobbyUi::instance().refresh(snap);
        } else {
            // Release DidDeactivate guard AFTER SetRightScreenViewController has deactivated ServerPlayerListViewController!
            NativeLobbyUi::instance().setActive(false);
            NativeLobbyUi::instance().setPlayerListGuard(false);
        }

        if (page == XcPage::MpBrowser && useNativeBrowser) {
            if (initial) {
                BSML::MainThreadScheduler::Schedule([]() {
                    if (gFlowActive && gCurrentPage == XcPage::MpBrowser &&
                        NativeServerBrowser::instance().isActive()) {
                        NativeServerBrowser::instance().prepareAndReload();
                    }
                });
            } else {
                NativeServerBrowser::instance().prepareAndReload();
            }
        }
    } catch (const std::exception& e) {
        UiLog.error("applyPageLayout exception: {}", e.what());
    } catch (...) {
        UiLog.error("applyPageLayout unknown exception");
    }
}

void commitNativeModifiers() noexcept {
    try {
        if (!gNativeModifiers.isAlive()) return;
        auto* gm = gNativeModifiers->get_gameplayModifiers();
        if (!gm) return;
        auto [flags, speed] = fromGameModifiers(gm);
        MultiplayerBridge::instance().setRememberedModifiers(flags, speed);

        auto snap = MultiplayerBridge::instance().roomSnapshot();
        if (!snap.inRoom) return;
        if (snap.phase != xc::protocol::RoomPhase::Lobby || snap.startStage != xc::protocol::StartStage::None) return;

        if (snap.isHost() && snap.selection.has_value()) {
            auto updated = *snap.selection;
            updated.modifiers = flags;
            updated.songSpeed = speed;
            MultiplayerBridge::instance().selectLevel(updated);
        } else if (!snap.isHost() && snap.settings.perPlayerModifiers && snap.selection.has_value()) {
            xc::protocol::PlayerOptions opts;
            if (auto it = snap.playerOptions.find(snap.localPlayerId); it != snap.playerOptions.end()) {
                opts = it->second;
            }
            opts.hasModifiers = true;
            opts.modifiers = flags;
            MultiplayerBridge::instance().setPlayerOptions(opts);
        } else if (!snap.isHost()) {
            xc::protocol::Suggestion sug;
            if (auto it = snap.suggestions.find(snap.localPlayerId); it != snap.suggestions.end()) {
                sug = it->second;
            }
            sug.hasModifiers = true;
            sug.modifiers = flags;
            sug.songSpeed = speed;
            MultiplayerBridge::instance().suggest(sug);
        }
    } catch (const std::exception& e) {
        UiLog.error("commitNativeModifiers exception: {}", e.what());
    } catch (...) {
    }
}

void dismissSongSelector() noexcept {
    try {
        if (gFlow.isAlive() && gSongSelectFlow.isAlive() &&
            safePtr(gFlow->get_childFlowCoordinator()) ==
                static_cast<HMUI::FlowCoordinator*>(gSongSelectFlow.ptr())) {
            gFlow->DismissFlowCoordinator(gSongSelectFlow.ptr(),
                                          HMUI::ViewController_AnimationDirection::Horizontal,
                                          nullptr, false);
            NativeLobbyUi::instance().invalidate();
            refreshActiveViews();
        }
    } catch (const std::exception& e) {
        UiLog.error("dismissSongSelector exception: {}", e.what());
    } catch (...) {
    }
}

void maybeDismissSongSelectorOnDisconnect() noexcept {
    try {
        if (!gFlow.isAlive() || !gSongSelectFlow.isAlive()) return;
        if (safePtr(gFlow->get_childFlowCoordinator()) !=
            static_cast<HMUI::FlowCoordinator*>(gSongSelectFlow.ptr())) {
            return;
        }
        auto snap = MultiplayerBridge::instance().roomSnapshot();
        if (snap.inRoom) return;
        if (gFlow->get_isInTransition() || gSongSelectFlow->get_isInTransition()) return;
        UiLog.info("Disconnected while song selector open -> dismissing XcLevelSelectionFlowCoordinator");
        dismissSongSelector();
    } catch (...) {
    }
}

}  // namespace

void applyServerUrlEverywhere(const std::string& url) noexcept {
    try {
        if (url.empty()) return;
        xc::core::Runtime::instance().updateServerUrl(url);
        VoiceBridge::instance().updateServerUrl(url);
        MultiplayerBridge::instance().updateServerUrl(url);
        if (gCurrentPage == XcPage::MpHome) {
            configureModeSelectionForXc(true);
        }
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

void openXcFlowFromMainMenu() noexcept {
    try {
        if (gFlow.isAlive() && gFlowActive) {
            return;
        }
        auto* mainFlow = BSML::Helpers::GetMainFlowCoordinator();
        if (!mainFlow) return;
        if (mainFlow->get_isInTransition()) return;
        if (!gFlow.isAlive()) {
            gFlow = BSML::Helpers::CreateFlowCoordinator<XCQuestUI::XcMainFlowCoordinator*>();
        }
        if (gFlow.isAlive()) {
            mainFlow->PresentFlowCoordinator(
                gFlow.ptr(), nullptr,
                HMUI::ViewController_AnimationDirection::Horizontal, false, false);
        }
    } catch (const std::exception& e) {
        UiLog.error("openXcFlowFromMainMenu exception: {}", e.what());
    } catch (...) {
    }
}

void openXcFlowToPage(XcPage page) noexcept {
    try {
        if (gFlow.isAlive() && gFlowActive) {
            navigateTo(page);
            return;
        }
        gRequestedInitialPage = page;
        openXcFlowFromMainMenu();
    } catch (...) {
    }
}

void dismissXcFlowToMainMenu() noexcept {
    try {
        if (!gFlow.isAlive() || !gFlowActive) return;
        if (gFlow->get_isInTransition()) return;
        if (auto* mainFlow = BSML::Helpers::GetMainFlowCoordinator()) {
            if (mainFlow->get_isInTransition()) return;
            mainFlow->DismissFlowCoordinator(
                gFlow.ptr(), HMUI::ViewController_AnimationDirection::Horizontal, nullptr, false);
        }
    } catch (const std::exception& e) {
        UiLog.error("dismissXcFlowToMainMenu exception: {}", e.what());
    } catch (...) {
    }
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

XcPage currentPage() noexcept {
    return gCurrentPage;
}

void openNativeSongSelector() noexcept {
    try {
        if (!gFlow.isAlive() || !gFlowActive) return;
        NativeLobbyUi::instance().hideHostModal(false);
        ensureSongSelectionFlowCreated();
        if (!gSongSelectFlow.isAlive() || !gSongSelectFlow->levelSelectionNavigationController) {
            UiLog.error("Cannot open native SongCore browser: LevelSelectionNavigationController missing");
            return;
        }

        // Preselect currently chosen song (if any) exactly like PC XcLevelSelectionFlowCoordinator.Open()!
        auto snap = MultiplayerBridge::instance().roomSnapshot();
        GlobalNamespace::BeatmapLevel* preselected = nullptr;
        GlobalNamespace::BeatmapLevelPack* pack = nullptr;
        GlobalNamespace::BeatmapKey key{};
        if (snap.selection.has_value()) {
            preselected = MultiplayerBridge::instance().findLevel(snap.selection->level.levelId);
            if (preselected) {
                if (snap.selection->level.levelId.rfind("custom_level_", 0) == 0) {
                    if (auto* loader = SongCore::SongLoader::RuntimeSongLoader::get_instance()) {
                        pack = loader->get_CustomLevelPack();
                    }
                }
                auto* charSO = findBeatmapCharacteristic(snap.selection->level.characteristic);
                if (charSO) {
                    key = GlobalNamespace::BeatmapKey(
                        charSO,
                        static_cast<GlobalNamespace::BeatmapDifficulty>(static_cast<int>(snap.selection->level.difficulty)),
                        preselected->levelID);
                }
            }
        }

        System::Nullable_1<GlobalNamespace::SelectLevelCategoryViewController_LevelCategory> cat;
        cat.hasValue = true;
        cat.value = GlobalNamespace::SelectLevelCategoryViewController_LevelCategory::All;
        auto* state = GlobalNamespace::LevelSelectionFlowCoordinator_State::New_ctor(
            cat, pack, byref(key), preselected);
        gSongSelectFlow->Setup(state);

        gFlow->PresentFlowCoordinator(gSongSelectFlow.ptr(), nullptr,
                                      HMUI::ViewController_AnimationDirection::Horizontal, false, false);
    } catch (const std::exception& e) {
        UiLog.error("openNativeSongSelector exception: {}", e.what());
    } catch (...) {
    }
}

void toggleLobbyRightLeaderboard() noexcept {
    setRightScreenTab(!gLobbyShowingLeaderboard);
}

bool isShowingLobbyLeaderboard() noexcept {
    return gLobbyShowingLeaderboard;
}

void refreshActiveViews() noexcept {
    try {
        maybeDismissSongSelectorOnDisconnect();
        if (!gFlow.isAlive() || !gFlowActive) return;

        auto snap = MultiplayerBridge::instance().roomSnapshot();
        const bool showResults = MultiplayerBridge::instance().shouldShowResults();
        const bool onRoomPage =
            gCurrentPage == XcPage::MpLobby ||
            gCurrentPage == XcPage::MpModifiers ||
            gCurrentPage == XcPage::MpResults ||
            (gCurrentPage == XcPage::MpSettings && gMpSettingsReturnPage == XcPage::MpLobby);

        if ((gCurrentPage == XcPage::MpHome || gCurrentPage == XcPage::MpCodeEntry || gCurrentPage == XcPage::MpBrowser) &&
            snap.inRoom) {
            gLobbyShowingLeaderboard = false;
            applyPageLayout(gFlow.ptr(), showResults ? XcPage::MpResults : XcPage::MpLobby, false);
        } else if (onRoomPage && !snap.inRoom) {
            MultiplayerBridge::instance().clearPendingResults();
            gLobbyShowingLeaderboard = false;
            if (gCurrentPage == XcPage::MpSettings && gMpSettingsReturnPage == XcPage::MpLobby) {
                gMpSettingsReturnPage = XcPage::Hub;
            }
            applyPageLayout(gFlow.ptr(), XcPage::MpHome, false);
        } else if ((gCurrentPage == XcPage::MpLobby || gCurrentPage == XcPage::MpModifiers ||
                    gCurrentPage == XcPage::MpSettings) &&
                   snap.inRoom && showResults) {
            applyPageLayout(gFlow.ptr(), XcPage::MpResults, false);
        } else if (gCurrentPage == XcPage::MpResults && snap.inRoom && !showResults) {
            applyPageLayout(gFlow.ptr(), XcPage::MpLobby, false);
        }

        if (gCurrentPage == XcPage::MpLobby) {
            gFlow->SetTitle(buildLobbyTitle(snap), HMUI::ViewController_AnimationType::None);
            NativeLobbyUi::instance().refresh(snap);
            if (gLobbyShowingLeaderboard) {
                updateLeaderboardForSelection(snap);
            }
        } else if (isDisconnectNoticeHostPage(gCurrentPage)) {
            maybeShowDisconnectNoticeModal();
        }

        if (gHubVc.isAlive() && gHubVc->get_isActiveAndEnabled()) gHubVc->RefreshContent();
        if (gVoiceSettingsVc.isAlive() && gVoiceSettingsVc->get_isActiveAndEnabled()) gVoiceSettingsVc->RefreshStatus();
        if (gMpSettingsVc.isAlive() && gMpSettingsVc->get_isActiveAndEnabled()) gMpSettingsVc->RefreshStatus();
        if (gRoomSettingsVc.isAlive() && gRoomSettingsVc->get_isActiveAndEnabled()) gRoomSettingsVc->RefreshContent();
        if (gLobbyCenterVc.isAlive() && gLobbyCenterVc->get_isActiveAndEnabled()) gLobbyCenterVc->RefreshContent();
        if (gPlayerListVc.isAlive() && gPlayerListVc->get_isActiveAndEnabled()) gPlayerListVc->RefreshContent();
        if (gResultsVc.isAlive() && gResultsVc->get_isActiveAndEnabled()) gResultsVc->RefreshContent();
    } catch (const std::exception& e) {
        UiLog.error("refreshActiveViews exception: {}", e.what());
    } catch (...) {
    }
}

void tickUiMainThread() noexcept {
    maybeDismissSongSelectorOnDisconnect();
    if (!gFlowActive || !gFlow.isAlive()) return;
    if (gPendingPage.has_value() && !gFlow->get_isInTransition()) {
        auto target = *gPendingPage;
        auto* top = safePtr(gFlow->get_topViewController());
        if (top && !top->get_isInTransition() && top->get_gameObject()->get_activeInHierarchy()) {
            // Re-validate queued page against live room & results state before applying!
            auto snap = MultiplayerBridge::instance().roomSnapshot();
            const bool showResults = MultiplayerBridge::instance().shouldShowResults();
            if (target == XcPage::MpResults) {
                if (!snap.inRoom) {
                    MultiplayerBridge::instance().clearPendingResults();
                    target = XcPage::MpHome;
                } else if (!showResults) {
                    target = XcPage::MpLobby;
                }
            } else if (target == XcPage::MpLobby || target == XcPage::MpModifiers) {
                if (!snap.inRoom) {
                    MultiplayerBridge::instance().clearPendingResults();
                    target = XcPage::MpHome;
                } else if (showResults) {
                    target = XcPage::MpResults;
                }
            } else if (target == XcPage::MpHome || target == XcPage::MpBrowser || target == XcPage::MpCodeEntry) {
                if (snap.inRoom) {
                    target = showResults ? XcPage::MpResults : XcPage::MpLobby;
                }
            } else if (target == XcPage::MpSettings && gMpSettingsReturnPage == XcPage::MpLobby) {
                if (!snap.inRoom) {
                    MultiplayerBridge::instance().clearPendingResults();
                    gMpSettingsReturnPage = XcPage::Hub;
                    target = XcPage::MpHome;
                } else if (showResults) {
                    target = XcPage::MpResults;
                }
            }
            gPendingPage.reset();
            applyPageLayout(gFlow.ptr(), target, false);
            refreshActiveViews();
            return;
        }
    }
    if (gCurrentPage == XcPage::MpBrowser) {
        if (NativeServerBrowser::instance().isActive()) {
            NativeServerBrowser::instance().tickAutoRefresh();
        } else {
            tickServerBrowserAutoRefresh();
        }
    }
    auto now = std::chrono::steady_clock::now();
    if (now - gLastPeriodicRefresh < std::chrono::milliseconds(350)) return;
    gLastPeriodicRefresh = now;
    refreshActiveViews();
}

void resetAllUiHandles() noexcept {
    subscribeNativeDelegates(false);
    NativeLobbyUi::instance().resetHandles();
    NativeResultsPresenter::instance().resetHandles();
    NativeServerBrowser::instance().resetHandles();
    resetMultiplayerViewsHandles();
    gFlowActive = false;
    gLobbyShowingLeaderboard = false;
    gLastLeaderboardKey.clear();
    gCurrentPage = XcPage::Hub;
    gMpSettingsReturnPage = XcPage::Hub;
    gRequestedInitialPage.reset();
    gPendingPage.reset();

    gFlow = nullptr;
    gSongSelectFlow = nullptr;
    gHubVc = nullptr;
    gVoiceSettingsVc = nullptr;
    gMpSettingsVc = nullptr;
    gServerBrowserVc = nullptr;
    gRoomSettingsVc = nullptr;
    gLobbyCenterVc = nullptr;
    gPlayerListVc = nullptr;
    gResultsVc = nullptr;
    gDisconnectModal = nullptr;
    gDisconnectModalParentVc = nullptr;
    gDisconnectModalTitle = nullptr;
    gDisconnectModalBody = nullptr;
    gDisconnectModalVisible = false;

    gNativeModeSelect = nullptr;
    gNativeCodeEntry = nullptr;
    gNativeModifiers = nullptr;
    gNativeLeaderboard = nullptr;
    gNativeLobbySetup = nullptr;
    gNativeGameplaySetup = nullptr;
    gNativePlayerList = nullptr;
    gNativeResults = nullptr;
    gNativeBrowser = nullptr;

    gHubMpStatus = nullptr;
    gHubVoiceStatus = nullptr;
    gHubFooter = nullptr;
    gHubMpOpenBtn = nullptr;
    gHubMpToggle = nullptr;
    gHubVoiceToggle = nullptr;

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
// XcLevelSelectionFlowCoordinator (1:1 port of PC XcLevelSelectionFlowCoordinator.cs!)
// ============================================================================

bool XCQuestUI::XcLevelSelectionFlowCoordinator::get_showBackButtonForMainViewController() {
    return true;
}

bool XCQuestUI::XcLevelSelectionFlowCoordinator::get_hidePracticeButton() {
    return true;
}

bool XCQuestUI::XcLevelSelectionFlowCoordinator::get_enableCustomLevels() {
    return true;
}

StringW XCQuestUI::XcLevelSelectionFlowCoordinator::get_actionButtonText() {
    return "SELECT";
}

StringW XCQuestUI::XcLevelSelectionFlowCoordinator::get_mainTitle() {
    return "Select Song";
}

void XCQuestUI::XcLevelSelectionFlowCoordinator::LevelSelectionFlowCoordinatorDidActivate(bool /*firstActivation*/,
                                                                                          bool /*addedToHierarchy*/) {
    try {
        using namespace xc::quest::ui;
        resolveNativeViews();
        auto key = this->get_selectedBeatmapKey();
        auto* topVc = safePtr(this->get_topViewController());
        if (topVc && this->IsMainViewController(topVc) && key.IsValid() && gNativeLeaderboard.isAlive()) {
            gNativeLeaderboard->SetData(byref(key));
            this->SetRightScreenViewController(gNativeLeaderboard.ptr(), HMUI::ViewController_AnimationType::None);
        }
    } catch (...) {
    }
}

void XCQuestUI::XcLevelSelectionFlowCoordinator::LevelSelectionFlowCoordinatorTopViewControllerWillChange(
    HMUI::ViewController* oldViewController,
    HMUI::ViewController* newViewController,
    HMUI::ViewController_AnimationType animationType) {
    try {
        using namespace xc::quest::ui;
        if (this->IsMainViewController(newViewController)) {
            this->set_showBackButton(true);
            this->SetLeftScreenViewController(nullptr, animationType);
            auto key = this->get_selectedBeatmapKey();
            if (key.IsValid() && gNativeLeaderboard.isAlive()) {
                gNativeLeaderboard->SetData(byref(key));
                this->SetRightScreenViewController(gNativeLeaderboard.ptr(), animationType);
            } else {
                this->SetRightScreenViewController(nullptr, animationType);
            }
            this->SetBottomScreenViewController(nullptr, animationType);
            this->SetTitle(this->get_mainTitle(), animationType);
            return;
        }
        GlobalNamespace::LevelSelectionFlowCoordinator::LevelSelectionFlowCoordinatorTopViewControllerWillChange(
            oldViewController, newViewController, animationType);
    } catch (...) {
    }
}

void XCQuestUI::XcLevelSelectionFlowCoordinator::SelectionDidChange(GlobalNamespace::BeatmapLevelPack* /*pack*/,
                                                                    ByRef<GlobalNamespace::BeatmapKey> beatmapKey) {
    try {
        using namespace xc::quest::ui;
        if (!beatmapKey->IsValid() || !gNativeLeaderboard.isAlive()) {
            this->SetRightScreenViewController(nullptr, HMUI::ViewController_AnimationType::Out);
            return;
        }
        gNativeLeaderboard->SetData(beatmapKey);
        this->SetRightScreenViewController(gNativeLeaderboard.ptr(), HMUI::ViewController_AnimationType::In);
    } catch (...) {
    }
}

void XCQuestUI::XcLevelSelectionFlowCoordinator::ActionButtonWasPressed() {
    try {
        using namespace xc::quest::ui;
        auto key = this->get_selectedBeatmapKey();
        auto* level = this->get_selectedBeatmapLevel();
        if (key.IsValid() && level) {
            auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
            xc::protocol::LevelSelection sel;
            sel.level.levelId = key.levelId ? static_cast<std::string>(key.levelId) : "";
            sel.level.characteristic = (key.beatmapCharacteristic && key.beatmapCharacteristic->serializedName)
                                           ? static_cast<std::string>(key.beatmapCharacteristic->serializedName)
                                           : "Standard";
            sel.level.difficulty = static_cast<xc::protocol::Difficulty>(static_cast<int>(key.difficulty));
            sel.songName = level->songName ? static_cast<std::string>(level->songName) : sel.level.levelId;
            sel.songAuthor = level->songAuthorName ? static_cast<std::string>(level->songAuthorName) : "";
            if (level->allMappers && level->allMappers.size() > 0 && level->allMappers[0]) {
                sel.mapper = static_cast<std::string>(level->allMappers[0]);
            }
            if (snap.selection.has_value()) {
                sel.modifiers = snap.selection->modifiers;
                sel.songSpeed = snap.selection->songSpeed;
            } else {
                sel.modifiers = xc::quest::MultiplayerBridge::instance().rememberedModifiers();
                sel.songSpeed = xc::quest::MultiplayerBridge::instance().rememberedSongSpeed();
            }
            UiLog.info("Native SongCore level chosen: {} [{} / {}] (canPick={})",
                       sel.songName, sel.level.characteristic, static_cast<int>(sel.level.difficulty),
                       snap.canPick());
            if (snap.canPick()) {
                xc::quest::MultiplayerBridge::instance().selectLevel(sel);
            } else if (snap.inRoom) {
                xc::protocol::Suggestion sug;
                if (auto it = snap.suggestions.find(snap.localPlayerId); it != snap.suggestions.end()) {
                    sug = it->second;
                }
                sug.level = sel;
                xc::quest::MultiplayerBridge::instance().suggest(sug);
            }
        }
        dismissSongSelector();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcLevelSelectionFlowCoordinator::ActionButtonWasPressed exception: {}", e.what());
        xc::quest::ui::dismissSongSelector();
    } catch (...) {
        xc::quest::ui::dismissSongSelector();
    }
}

void XCQuestUI::XcLevelSelectionFlowCoordinator::BackButtonWasPressed(HMUI::ViewController* topViewController) {
    try {
        if (this->get_isInRootViewController()) {
            xc::quest::ui::dismissSongSelector();
            return;
        }
        GlobalNamespace::LevelSelectionFlowCoordinator::BackButtonWasPressed(topViewController);
    } catch (...) {
        xc::quest::ui::dismissSongSelector();
    }
}

// ============================================================================
// XcMainFlowCoordinator
// ============================================================================

void XCQuestUI::XcMainFlowCoordinator::DidActivate(bool firstActivation,
                                                   bool addedToHierarchy,
                                                   bool /*screenSystemEnabling*/) {
    try {
        using namespace xc::quest::ui;
        xc::quest::MultiplayerBridge::instance().notifyMenuReady();
        gFlow = this;
        gFlowActive = true;
        UiLog.info("XcMainFlowCoordinator::DidActivate(first={}, added={}) prevProvidedL={} prevProvidedR={}",
                   firstActivation, addedToHierarchy,
                   static_cast<void*>(safePtr(this->_providedLeftScreenViewController)),
                   static_cast<void*>(safePtr(this->_providedRightScreenViewController)));

        if (addedToHierarchy) {
            subscribeNativeDelegates(true);
        }
        if (gRetryIdentityCb) {
            gRetryIdentityCb();
        }

        xc::quest::MultiplayerBridge::instance().setUiChangedCallback([]() {
            xc::quest::ui::refreshActiveViews();
        });

        auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
        const bool hasNotice = xc::quest::MultiplayerBridge::instance().hasPendingDisconnectNotice();
        XcPage startPage = snap.inRoom
                               ? (xc::quest::MultiplayerBridge::instance().shouldShowResults() ? XcPage::MpResults
                                                                                               : XcPage::MpLobby)
                               : (hasNotice ? XcPage::MpHome : XcPage::Hub);
        if (gRequestedInitialPage.has_value()) {
            if (!snap.inRoom && !hasNotice) {
                startPage = *gRequestedInitialPage;
            }
            gRequestedInitialPage.reset();
        }
        // CRITICAL: HMUI::FlowCoordinator::PresentFlowCoordinator ALWAYS presents
        // _providedMainViewController / _providedLeftScreenViewController / _providedRightScreenViewController
        // immediately AFTER DidActivate returns whenever addedToHierarchy == true!
        // Always call ProvideInitialViewControllers on addedToHierarchy (not just firstActivation)
        // and NEVER call refreshActiveViews() synchronously inside DidActivate (defer to next frame).
        applyPageLayout(this, startPage, firstActivation || addedToHierarchy);
        BSML::MainThreadScheduler::Schedule([]() {
            xc::quest::ui::refreshActiveViews();
        });
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcMainFlowCoordinator::DidActivate exception: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcMainFlowCoordinator::DidDeactivate(bool removedFromHierarchy,
                                                     bool /*screenSystemDisabling*/) {
    try {
        xc::quest::ui::gFlowActive = false;
        xc::quest::ui::gPendingPage.reset();
        xc::quest::ui::hideDisconnectNoticeModal(false);
        xc::quest::ui::NativeLobbyUi::instance().hideHostModal(false);
        if (removedFromHierarchy) {
            xc::quest::ui::UiLog.info("XcMainFlowCoordinator::DidDeactivate(removed=true)");
            this->_providedLeftScreenViewController = nullptr;
            this->_providedRightScreenViewController = nullptr;
            this->_providedBottomScreenViewController = nullptr;
            this->_providedTopScreenViewController = nullptr;
            xc::quest::ui::NativeLobbyUi::instance().setActive(false);
            xc::quest::ui::configureModeSelectionForXc(false);
            xc::quest::ui::subscribeNativeDelegates(false);
            // Release ServerPlayerListViewController DidDeactivate guard AFTER MainFlowCoordinator
            // finishes swapping rightScreen back out on the same frame!
            BSML::MainThreadScheduler::Schedule([]() {
                if (!xc::quest::ui::gFlowActive) {
                    xc::quest::ui::NativeLobbyUi::instance().setPlayerListGuard(false);
                }
            });
        }
    } catch (...) {
    }
}

void XCQuestUI::XcMainFlowCoordinator::BackButtonWasPressed(HMUI::ViewController* /*topViewController*/) {
    try {
        using namespace xc::quest::ui;
        hideDisconnectNoticeModal(false);
        NativeLobbyUi::instance().hideHostModal(false);
        switch (gCurrentPage) {
            case XcPage::MpModifiers:
                commitNativeModifiers();
                navigateTo(XcPage::MpLobby);
                return;
            case XcPage::MpResults:
                xc::quest::MultiplayerBridge::instance().clearPendingResults();
                navigateTo(XcPage::MpLobby);
                return;
            case XcPage::MpCodeEntry:
            case XcPage::MpBrowser:
                navigateTo(XcPage::MpHome);
                return;
            case XcPage::MpLobby: {
                auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                if (snap.startStage == xc::protocol::StartStage::Countdown) {
                    return;  // Match starting in seconds; match vanilla/PC behavior
                }
                xc::quest::MultiplayerBridge::instance().leaveRoom();
                if (gCurrentPage != XcPage::MpHome) {
                    navigateTo(XcPage::MpHome);
                }
                return;
            }
            case XcPage::MpSettings:
                navigateTo(gMpSettingsReturnPage);
                return;
            case XcPage::MpHome:
            case XcPage::VoiceSettings:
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
// XcModuleListViewController (Exact 1:1 PC ModuleListView.bsml!)
// ============================================================================

void XCQuestUI::XcModuleListViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation) {
            auto parser = parseBsml(kModuleListBsml, this->get_transform(), nullptr, 0.56f);
            gHubMpStatus = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "hub-mp-status");
            gHubVoiceStatus = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "hub-voice-status");
            gHubFooter = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "hub-footer");

            gHubMpOpenBtn = bindButton(parser, "hub-mp-open", []() {
                auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                navigateTo(snap.inRoom ? XcPage::MpLobby : XcPage::MpHome);
            });
            bindButton(parser, "hub-mp-gear", []() {
                gMpSettingsReturnPage = XcPage::Hub;
                navigateTo(XcPage::MpSettings);
            });
            bindButton(parser, "hub-voice-gear", []() {
                navigateTo(XcPage::VoiceSettings);
            });

            // Native Beat Saber toggle switches (matching PC ModuleListView.bsml!)
            if (auto* mpSlot = findTagged(parser, "hub-mp-toggle-slot")) {
                gHubMpToggle = BSML::Lite::CreateToggle(
                    mpSlot->get_transform(), "", xc::quest::MultiplayerBridge::instance().isEnabled(),
                    [](bool en) {
                        if (gHubSyncing) return;
                        xc::core::Runtime::instance().setModuleEnabled("XC.Multiplayer", en);
                        refreshActiveViews();
                    });
                fixSettingRow(gHubMpToggle.ptr(), mpSlot->get_transform().ptr(), 8.0f, 18.0f);
            }
            if (auto* vSlot = findTagged(parser, "hub-voice-toggle-slot")) {
                gHubVoiceToggle = BSML::Lite::CreateToggle(
                    vSlot->get_transform(), "", xc::quest::VoiceBridge::instance().isEnabled(),
                    [](bool en) {
                        if (gHubSyncing) return;
                        xc::core::Runtime::instance().setModuleEnabled("XC.Voice", en);
                        refreshActiveViews();
                    });
                fixSettingRow(gHubVoiceToggle.ptr(), vSlot->get_transform().ptr(), 8.0f, 18.0f);
            }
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
        if (gHubMpOpenBtn.isAlive()) {
            gHubMpOpenBtn->set_interactable(mpOn);
        }
        gHubSyncing = true;
        if (gHubMpToggle.isAlive()) gHubMpToggle->set_Value(mpOn);
        if (gHubVoiceToggle.isAlive()) gHubVoiceToggle->set_Value(voiceOn);
        gHubSyncing = false;

        if (gHubFooter.isAlive()) {
            auto coreCfg = xc::core::Runtime::instance().configSnapshot();
            std::string user = xc::quest::MultiplayerBridge::instance().localUserName();
            gHubFooter->set_text("XC v" VERSION " (Quest 1.40.8)  ·  Player: " + user + "  ·  " + coreCfg.serverUrl);
        }
    } catch (...) {
        xc::quest::ui::gHubSyncing = false;
    }
}

// ============================================================================
// XcVoiceSettingsViewController (1:1 PC VoiceSettingsView.bsml, ZERO overlap!)
// ============================================================================

void XCQuestUI::XcVoiceSettingsViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation) {
            auto parser = parseBsml(kVoiceSettingsBsml, this->get_transform(), nullptr, 0.56f);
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

            if (auto* scrollBox = findTagged(parser, "voice-scroll-box")) {
                auto* content = createBoundedScrollContent(scrollBox->get_transform().ptr(), 92.0f, 1.4f);
                if (content) {
                    auto cfg = xc::quest::VoiceBridge::instance().configSnapshot();
                    auto snap = xc::quest::VoiceBridge::instance().statusSnapshot();
                    constexpr float kRowH = 7.6f;
                    constexpr float kRowW = 90.0f;

                    gVoiceMuteToggle = BSML::Lite::CreateToggle(content, "Mute microphone", snap.isMuted, [](bool muted) {
                        if (gVoiceUpdatingUi) return;
                        xc::quest::VoiceBridge::instance().setMuted(muted);
                        refreshActiveViews();
                    });
                    fixSettingRow(gVoiceMuteToggle.ptr(), content, kRowH, kRowW);

                    static std::array<std::string_view, 3> kActivationOpts{"VoiceActivity", "Hold", "Toggle"};
                    fixSettingRow(BSML::Lite::CreateDropdown(content, "Activation mode", xc::voice::toString(cfg.activationMode), kActivationOpts,
                        [](StringW val) {
                            auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                            if (xc::voice::parseVoiceActivationMode(static_cast<std::string>(val), c.activationMode)) {
                                xc::quest::VoiceBridge::instance().saveConfig(c);
                                refreshActiveViews();
                            }
                        }), content, kRowH, kRowW);

                    static std::array<std::string_view, 4> kKeybindOpts{"PrimaryButton", "SecondaryButton", "Trigger", "StickPress"};
                    fixSettingRow(BSML::Lite::CreateDropdown(content, "Activation button", xc::voice::toString(cfg.keybind), kKeybindOpts,
                        [](StringW val) {
                            auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                            if (xc::voice::parseVoiceKeybind(static_cast<std::string>(val), c.keybind)) {
                                xc::quest::VoiceBridge::instance().saveConfig(c);
                                refreshActiveViews();
                            }
                        }), content, kRowH, kRowW);

                    static std::array<std::string_view, 3> kCtrlOpts{"Either", "Left", "Right"};
                    fixSettingRow(BSML::Lite::CreateDropdown(content, "Activation controller", xc::voice::toString(cfg.keybindController), kCtrlOpts,
                        [](StringW val) {
                            auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                            if (xc::voice::parseVoiceKeybindController(static_cast<std::string>(val), c.keybindController)) {
                                xc::quest::VoiceBridge::instance().saveConfig(c);
                                refreshActiveViews();
                            }
                        }), content, kRowH, kRowW);

                    static std::array<std::string_view, 3> kVoiceModes{"LobbyCode", "MultiplayerOnly", "AutoSwitch"};
                    fixSettingRow(BSML::Lite::CreateDropdown(content, "Voice mode", xc::voice::toString(cfg.mode), kVoiceModes,
                        [](StringW val) {
                            auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                            if (xc::voice::parseVoiceMode(static_cast<std::string>(val), c.mode)) {
                                xc::quest::VoiceBridge::instance().saveConfig(c);
                                refreshActiveViews();
                            }
                        }), content, kRowH, kRowW);

                    fixSettingRow(BSML::Lite::CreateStringSetting(content, "Lobby code", cfg.channelCode, [](StringW val) {
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.channelCode = static_cast<std::string>(val);
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                        refreshActiveViews();
                    }), content, kRowH, kRowW);

                    auto parts = splitServerUrl(cfg.serverUrl);
                    static std::array<std::string_view, 2> kProtoOpts{"https", "http"};
                    fixSettingRow(BSML::Lite::CreateDropdown(content, "Protocol", parts.protocol, kProtoOpts, [](StringW val) {
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        auto p = splitServerUrl(c.serverUrl);
                        p.protocol = static_cast<std::string>(val);
                        applyServerUrlEverywhere(combineServerUrl(p));
                    }), content, kRowH, kRowW);

                    fixSettingRow(BSML::Lite::CreateStringSetting(content, "Server host", parts.host, [](StringW val) {
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        auto p = splitServerUrl(c.serverUrl);
                        p.host = static_cast<std::string>(val);
                        applyServerUrlEverywhere(combineServerUrl(p));
                    }), content, kRowH, kRowW);

                    fixSettingRow(BSML::Lite::CreateStringSetting(content, "Port (blank = default)", parts.port, [](StringW val) {
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        auto p = splitServerUrl(c.serverUrl);
                        p.port = static_cast<std::string>(val);
                        applyServerUrlEverywhere(combineServerUrl(p));
                    }), content, kRowH, kRowW);

                    auto* volSlider = BSML::Lite::CreateSliderSetting(
                        content, "Master volume", 5.0f, std::round(cfg.masterVolume * 100.0f), 0.0f, 200.0f, 0.25f,
                        [](float v) {
                            auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                            c.masterVolume = v / 100.0f;
                            xc::quest::VoiceBridge::instance().saveConfig(c);
                        });
                    if (volSlider) {
                        volSlider->isInt = true;
                        volSlider->formatter = [](float v) -> StringW { return std::to_string(static_cast<int>(std::round(v))) + "%"; };
                    }
                    fixSettingRow(volSlider, content, kRowH, kRowW);

                    auto* gainSlider = BSML::Lite::CreateSliderSetting(
                        content, "Mic gain", 10.0f, std::round(cfg.micGain * 100.0f), 20.0f, 300.0f, 0.25f,
                        [](float v) {
                            auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                            c.micGain = v / 100.0f;
                            xc::quest::VoiceBridge::instance().saveConfig(c);
                        });
                    if (gainSlider) {
                        gainSlider->isInt = true;
                        gainSlider->formatter = [](float v) -> StringW { return std::to_string(static_cast<int>(std::round(v))) + "%"; };
                    }
                    fixSettingRow(gainSlider, content, kRowH, kRowW);

                    auto* vadSlider = BSML::Lite::CreateSliderSetting(
                        content, "Noise gate", 2.0f, std::round(cfg.vadThreshold * 100.0f), 0.0f, 100.0f, 0.25f,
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
                    fixSettingRow(vadSlider, content, kRowH, kRowW);

                    fixSettingRow(BSML::Lite::CreateToggle(content, "Start muted", cfg.startMuted, [](bool v) {
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.startMuted = v;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    }), content, kRowH, kRowW);

                    fixSettingRow(BSML::Lite::CreateToggle(content, "HUD indicator", cfg.showHudIndicator, [](bool v) {
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.showHudIndicator = v;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    }), content, kRowH, kRowW);

                    auto* opSlider = BSML::Lite::CreateSliderSetting(
                        content, "HUD opacity", 5.0f, std::round(cfg.hudOpacity * 100.0f), 10.0f, 100.0f, 0.25f,
                        [](float v) {
                            auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                            c.hudOpacity = v / 100.0f;
                            xc::quest::VoiceBridge::instance().saveConfig(c);
                        });
                    if (opSlider) {
                        opSlider->isInt = true;
                        opSlider->formatter = [](float v) -> StringW { return std::to_string(static_cast<int>(std::round(v))) + "%"; };
                    }
                    fixSettingRow(opSlider, content, kRowH, kRowW);

                    fixSettingRow(BSML::Lite::CreateSliderSetting(
                        content, "HUD offset X", 0.02f, cfg.hudOffsetCamX, 0.0f, 1.0f, 0.25f,
                        [](float v) {
                            auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                            c.hudOffsetCamX = v;
                            xc::quest::VoiceBridge::instance().saveConfig(c);
                        }), content, kRowH, kRowW);

                    fixSettingRow(BSML::Lite::CreateSliderSetting(
                        content, "HUD offset Y", 0.02f, cfg.hudOffsetCamY, 0.0f, 1.0f, 0.25f,
                        [](float v) {
                            auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                            c.hudOffsetCamY = v;
                            xc::quest::VoiceBridge::instance().saveConfig(c);
                        }), content, kRowH, kRowW);

                    fixSettingRow(BSML::Lite::CreateSliderSetting(
                        content, "HUD offset Z", 0.05f, cfg.hudOffsetCamZ, 0.30f, 1.20f, 0.25f,
                        [](float v) {
                            auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                            c.hudOffsetCamZ = v;
                            xc::quest::VoiceBridge::instance().saveConfig(c);
                        }), content, kRowH, kRowW);
                }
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
// XcMpSettingsViewController (1:1 PC MultiplayerSettingsView.bsml, ZERO overlap!)
// ============================================================================

void XCQuestUI::XcMpSettingsViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation) {
            auto parser = parseBsml(kMpSettingsBsml, this->get_transform(), nullptr, 0.56f);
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

            if (auto* scrollBox = findTagged(parser, "mpset-scroll-box")) {
                auto* content = createBoundedScrollContent(scrollBox->get_transform().ptr(), 82.0f, 1.4f);
                if (content) {
                    auto coreCfg = xc::core::Runtime::instance().configSnapshot();
                    auto mpCfg = xc::quest::MultiplayerBridge::instance().configSnapshot();
                    auto parts = splitServerUrl(coreCfg.serverUrl);
                    constexpr float kRowH = 7.6f;
                    constexpr float kRowW = 80.0f;

                    fixSettingRow(BSML::Lite::CreateToggle(content, "Online button", mpCfg.replaceOnlineButton, [](bool v) {
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        c.replaceOnlineButton = v;
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    }), content, kRowH, kRowW);

                    fixSettingRow(BSML::Lite::CreateToggle(content, "Show players", mpCfg.showAvatars, [](bool v) {
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        c.showAvatars = v;
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    }), content, kRowH, kRowW);

                    fixSettingRow(BSML::Lite::CreateToggle(content, "Others' notes", mpCfg.showOtherPlayersNotes, [](bool v) {
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        c.showOtherPlayersNotes = v;
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    }), content, kRowH, kRowW);

                    auto* musicSlider = BSML::Lite::CreateSliderSetting(
                        content, "Lobby music", 10.0f, std::round(mpCfg.lobbyMusicVolume * 100.0f), 0.0f, 100.0f, 0.25f,
                        [](float v) {
                            auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                            c.lobbyMusicVolume = std::clamp(v / 100.0f, 0.0f, 1.0f);
                            xc::quest::MultiplayerBridge::instance().saveConfig(c);
                        });
                    if (musicSlider) {
                        musicSlider->isInt = true;
                        musicSlider->formatter = [](float v) -> StringW {
                            return std::to_string(static_cast<int>(std::round(v))) + "%";
                        };
                    }
                    fixSettingRow(musicSlider, content, kRowH, kRowW);

                    static std::array<std::string_view, 4> kSpecViewOpts{"Right", "Left", "Back", "POV"};
                    const std::string_view curSpecView =
                        mpCfg.spectateView == xc::multiplayer::SpectateViewMode::FromLeft
                            ? kSpecViewOpts[1]
                            : mpCfg.spectateView == xc::multiplayer::SpectateViewMode::Behind
                                ? kSpecViewOpts[2]
                                : mpCfg.spectateView == xc::multiplayer::SpectateViewMode::Pov
                                    ? kSpecViewOpts[3]
                                    : kSpecViewOpts[0];
                    fixSettingRow(BSML::Lite::CreateDropdown(content, "Spectate view", curSpecView, kSpecViewOpts, [](StringW val) {
                        std::string s = static_cast<std::string>(val);
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        if (s == "Left") {
                            c.spectateView = xc::multiplayer::SpectateViewMode::FromLeft;
                        } else if (s == "Back") {
                            c.spectateView = xc::multiplayer::SpectateViewMode::Behind;
                        } else if (s == "POV") {
                            c.spectateView = xc::multiplayer::SpectateViewMode::Pov;
                        } else {
                            c.spectateView = xc::multiplayer::SpectateViewMode::FromRight;
                        }
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    }), content, kRowH, kRowW);

                    fixSettingRow(BSML::Lite::CreateToggle(content, "Hide spectate avatars", mpCfg.hideSpectateAvatars, [](bool v) {
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        c.hideSpectateAvatars = v;
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    }), content, kRowH, kRowW);

                    static std::array<std::string_view, 2> kProtoOpts{"https", "http"};
                    fixSettingRow(BSML::Lite::CreateDropdown(content, "Protocol", parts.protocol, kProtoOpts, [](StringW val) {
                        auto p = splitServerUrl(xc::core::Runtime::instance().configSnapshot().serverUrl);
                        p.protocol = static_cast<std::string>(val);
                        applyServerUrlEverywhere(combineServerUrl(p));
                    }), content, kRowH, kRowW);

                    fixSettingRow(BSML::Lite::CreateStringSetting(content, "Server host", parts.host, [](StringW val) {
                        auto p = splitServerUrl(xc::core::Runtime::instance().configSnapshot().serverUrl);
                        p.host = static_cast<std::string>(val);
                        applyServerUrlEverywhere(combineServerUrl(p));
                    }), content, kRowH, kRowW);

                    fixSettingRow(BSML::Lite::CreateStringSetting(content, "Port (blank = default)", parts.port, [](StringW val) {
                        auto p = splitServerUrl(xc::core::Runtime::instance().configSnapshot().serverUrl);
                        p.port = static_cast<std::string>(val);
                        applyServerUrlEverywhere(combineServerUrl(p));
                    }), content, kRowH, kRowW);
                }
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
