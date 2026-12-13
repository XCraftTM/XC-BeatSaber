#include "quest/ui/xc_views.hpp"

#include <algorithm>
#include <array>
#include <chrono>
#include <cmath>
#include <exception>
#include <functional>
#include <iomanip>
#include <optional>
#include <sstream>
#include <string>
#include <string_view>

#include "GlobalNamespace/BeatmapCharacteristicSO.hpp"
#include "GlobalNamespace/BeatmapDifficulty.hpp"
#include "GlobalNamespace/BeatmapDifficultyDropdown.hpp"
#include "GlobalNamespace/BeatmapDifficultyMask.hpp"
#include "GlobalNamespace/BeatmapKey.hpp"
#include "GlobalNamespace/BeatmapLevel.hpp"
#include "GlobalNamespace/BeatmapLevelPack.hpp"
#include "GlobalNamespace/GameServerBrowserViewController.hpp"
#include "GlobalNamespace/GameServerLobbyFlowCoordinator.hpp"
#include "GlobalNamespace/GameplaySetupViewController.hpp"
#include "GlobalNamespace/JoinQuickPlayViewController.hpp"
#include "GlobalNamespace/LevelSearchViewController.hpp"
#include "GlobalNamespace/LevelSelectionFlowCoordinator.hpp"
#include "GlobalNamespace/LevelSelectionNavigationController.hpp"
#include "GlobalNamespace/LobbySetupViewController.hpp"
#include "GlobalNamespace/MainFlowCoordinator.hpp"
#include "GlobalNamespace/MultiplayerModeSelectionFlowCoordinator.hpp"
#include "GlobalNamespace/MultiplayerModeSelectionViewController.hpp"
#include "GlobalNamespace/MultiplayerModeSettings.hpp"
#include "GlobalNamespace/MultiplayerResultsViewController.hpp"
#include "GlobalNamespace/PlatformLeaderboardViewController.hpp"
#include "GlobalNamespace/PlayerDataModel.hpp"
#include "GlobalNamespace/PlayerSettingsPanelController.hpp"
#include "GlobalNamespace/QuickPlaySetupData.hpp"
#include "GlobalNamespace/QuickPlaySongPacksDropdown.hpp"
#include "GlobalNamespace/SearchFilterParamsViewController.hpp"
#include "GlobalNamespace/SelectLevelCategoryViewController.hpp"
#include "GlobalNamespace/SelectModifiersViewController.hpp"
#include "GlobalNamespace/ServerCodeEntryViewController.hpp"
#include "GlobalNamespace/ServerPlayerListViewController.hpp"
#include "GlobalNamespace/SimpleDialogPromptViewController.hpp"
#include "GlobalNamespace/SoloFreePlayFlowCoordinator.hpp"
#include "HMUI/FlowCoordinator.hpp"
#include "HMUI/Screen.hpp"
#include "HMUI/ScreenModeController.hpp"
#include "HMUI/ScreenSystem.hpp"
#include "HMUI/ScrollView.hpp"
#include "HMUI/SimpleTextDropdown.hpp"
#include "HMUI/TitleViewController.hpp"
#include "HMUI/ViewController.hpp"
#include "System/Action.hpp"
#include "System/Action_1.hpp"
#include "System/Action_2.hpp"
#include "System/Collections/Generic/IEnumerable_1.hpp"
#include "System/Collections/Generic/IEnumerator_1.hpp"
#include "System/Nullable_1.hpp"
#include "TMPro/TextMeshProUGUI.hpp"
#include "UnityEngine/Resources.hpp"
#include "UnityEngine/SceneManagement/Scene.hpp"
#include "UnityEngine/UI/Button.hpp"
#include "UnityEngine/UI/LayoutRebuilder.hpp"
#include "UnityEngine/UI/RectMask2D.hpp"
#include "UnityEngine/UI/Toggle.hpp"
#include "quest/bs_compat.hpp"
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
DEFINE_TYPE(XCQuestUI, XcConnectingViewController);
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
SafePtrUnity<XCQuestUI::XcConnectingViewController> gConnectingVc;

// --- Connecting ViewController cached widgets & state ---
SafePtrUnity<TMPro::TextMeshProUGUI> gConnectingTitleText;
SafePtrUnity<TMPro::TextMeshProUGUI> gConnectingMessageText;
SafePtrUnity<UnityEngine::GameObject> gConnectingSpinnerObj;
XcPage gConnectingReturnPage = XcPage::MpHome;
std::string gConnectingActionLabel = "Connecting";

// --- Prominent Kick / Ban / Timeout / Disconnect Notice Modal (on MpHome) ---
SafePtrUnity<BSML::ModalView> gDisconnectModal;
SafePtrUnity<HMUI::ViewController> gDisconnectModalParentVc;
SafePtrUnity<TMPro::TextMeshProUGUI> gDisconnectModalTitle;
SafePtrUnity<TMPro::TextMeshProUGUI> gDisconnectModalBody;
bool gDisconnectModalVisible = false;

// --- Native Beat Saber 1.40.8 ViewControllers (resolved from scene, zero hooks!) ---
SafePtrUnity<GlobalNamespace::MultiplayerModeSelectionViewController> gNativeModeSelect;
SafePtrUnity<GlobalNamespace::JoinQuickPlayViewController> gNativeQuickPlay;
SafePtrUnity<GlobalNamespace::ServerCodeEntryViewController> gNativeCodeEntry;
SafePtrUnity<GlobalNamespace::SelectModifiersViewController> gNativeModifiers;
SafePtrUnity<GlobalNamespace::PlatformLeaderboardViewController> gNativeLeaderboard;
SafePtrUnity<GlobalNamespace::LobbySetupViewController> gNativeLobbySetup;
SafePtrUnity<GlobalNamespace::GameplaySetupViewController> gNativeGameplaySetup;
SafePtrUnity<GlobalNamespace::ServerPlayerListViewController> gNativePlayerList;
SafePtrUnity<GlobalNamespace::MultiplayerResultsViewController> gNativeResults;
SafePtrUnity<GlobalNamespace::GameServerBrowserViewController> gNativeBrowser;
SafePtrUnity<GlobalNamespace::SimpleDialogPromptViewController> gNativeDialog;

// Keep exact delegate handles so we unsubscribe cleanly on DidDeactivate!
SafePtr<System::Action_2<UnityW<GlobalNamespace::MultiplayerModeSelectionViewController>,
                         GlobalNamespace::MultiplayerModeSelectionViewController_MenuButton>> gModeSelectDelegate;
SafePtr<System::Action_1<bool>> gQuickPlayDelegate;
SafePtr<System::Action_2<bool, StringW>> gCodeEntryDelegate;
SafePtr<System::Action> gLobbySelectBeatmapDel;
SafePtr<System::Action> gLobbySelectModsDel;
SafePtr<System::Action> gLobbyClearBeatmapDel;
SafePtr<System::Action> gLobbyClearModsDel;
SafePtr<System::Action> gLobbyStartReadyDel;
SafePtr<System::Action> gLobbyCancelUnreadyDel;
SafePtr<System::Action_1<int32_t>> gLeaveDialogDelegate;
SafePtr<System::Action> gLeaveDialogDismissDel;
SafePtr<System::Action> gSongSelectDismissDel;
bool gNativeEventsSubscribed = false;
bool gQuickPlayXcOverridesApplied = false;
bool gLeaveDialogOpen = false;
bool gSongSelectHasPreselection = false;
bool gEnteredViaOnlineButton = false;
std::string gLastRoomCode;
bool gModeSelectEndPointSaved = false;
std::string gSavedEndPointText;
bool gSavedEndPointActive = false;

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
SafePtrUnity<TMPro::TextMeshProUGUI> gVoiceDetailLine;
SafePtrUnity<HMUI::TextSegmentedControl> gVoiceTabBar;
SafePtrUnity<UnityEngine::GameObject> gVoiceTabContent;
SafePtrUnity<UnityEngine::GameObject> gVoiceTabGeneral;
SafePtrUnity<UnityEngine::GameObject> gVoiceTabAudio;
SafePtrUnity<UnityEngine::GameObject> gVoiceTabHud;
SafePtrUnity<UnityEngine::GameObject> gVoiceTabServer;
int gVoiceActiveTab = 0;
bool gVoiceTabSyncing = false;
SafePtrUnity<BSML::ToggleSetting> gVoiceMuteToggle;
SafePtrUnity<UnityEngine::GameObject> gVoicePermBtnObj;
SafePtrUnity<BSML::ToggleSetting> gVoiceCleanupToggle;
SafePtrUnity<BSML::DropdownListSetting> gVoiceActivationDd;
SafePtrUnity<BSML::DropdownListSetting> gVoiceKeybindDd;
SafePtrUnity<BSML::DropdownListSetting> gVoiceControllerDd;
SafePtrUnity<BSML::DropdownListSetting> gVoiceModeDd;
SafePtrUnity<HMUI::InputFieldView> gVoiceCodeInput;
SafePtrUnity<BSML::DropdownListSetting> gVoiceProtoDd;
SafePtrUnity<HMUI::InputFieldView> gVoiceHostInput;
SafePtrUnity<HMUI::InputFieldView> gVoicePortInput;
SafePtrUnity<BSML::SliderSetting> gVoiceMasterVolSlider;
SafePtrUnity<BSML::SliderSetting> gVoiceMicGainSlider;
SafePtrUnity<BSML::SliderSetting> gVoiceVadSlider;
SafePtrUnity<BSML::ToggleSetting> gVoiceStartMutedToggle;
SafePtrUnity<BSML::ToggleSetting> gVoiceShowHudToggle;
SafePtrUnity<BSML::SliderSetting> gVoiceHudOpacitySlider;
SafePtrUnity<BSML::SliderSetting> gVoiceHudXSlider;
SafePtrUnity<BSML::SliderSetting> gVoiceHudYSlider;
SafePtrUnity<BSML::SliderSetting> gVoiceHudZSlider;
bool gVoiceUpdatingUi = false;

// --- Shared XC settings page metrics (UI units, same values as the PC BSML views) ---
constexpr float kSettingsPageWidth = 100.0f;
constexpr float kSettingsTabBarHeight = 8.0f;
constexpr float kSettingsRowWidth = 92.0f;
constexpr float kSettingsRowHeight = 7.0f;

// --- MP Settings cached widgets ---
SafePtrUnity<UnityEngine::GameObject> gMpSettingsHeading;
SafePtrUnity<TMPro::TextMeshProUGUI> gMpSettingsRestText;
SafePtrUnity<TMPro::TextMeshProUGUI> gMpSettingsEnetText;
SafePtrUnity<HMUI::TextSegmentedControl> gMpTabBar;
SafePtrUnity<UnityEngine::GameObject> gMpTabContent;
SafePtrUnity<UnityEngine::GameObject> gMpTabGeneral;
SafePtrUnity<UnityEngine::GameObject> gMpTabGameplay;
SafePtrUnity<UnityEngine::GameObject> gMpTabServer;
int gMpActiveTab = 0;
bool gMpTabSyncing = false;
SafePtrUnity<BSML::ToggleSetting> gMpCompactToggle;
SafePtrUnity<BSML::ToggleSetting> gMpOnlineBtnToggle;
SafePtrUnity<BSML::ToggleSetting> gMpShowAvatarsToggle;
SafePtrUnity<BSML::ToggleSetting> gMpShowNotesToggle;
SafePtrUnity<BSML::SliderSetting> gMpLobbyMusicSlider;
SafePtrUnity<BSML::DropdownListSetting> gMpLiveRankingDd;
SafePtrUnity<BSML::DropdownListSetting> gMpSpectateViewDd;
SafePtrUnity<BSML::ToggleSetting> gMpHideSpecAvatarsToggle;
SafePtrUnity<BSML::DropdownListSetting> gMpProtoDd;
SafePtrUnity<HMUI::InputFieldView> gMpHostInput;
SafePtrUnity<HMUI::InputFieldView> gMpPortInput;
bool gMpSettingsUpdatingUi = false;
std::string gLastRestProbe = "REST /status: idle";
std::string gLastEnetProbe = "ENet UDP: idle";

constexpr float kVoiceVadScale = 1000.0f;

std::string escapeTmpRichText(const std::string& raw) {
    std::string out;
    out.reserve(raw.size());
    for (char c : raw) {
        if (c == '<') {
            out += "\xE2\x80\x8B<";
        } else {
            out.push_back(c);
        }
    }
    return out;
}

void addWidgetHoverHint(UnityEngine::Component* widget, const char* text) noexcept {
    try {
        if (!widget || !text || !*text) return;
        if (auto* go = safePtr(widget->get_gameObject())) {
            BSML::Lite::AddHoverHint(go, text);
        }
    } catch (...) {
    }
}

void ensureScrollRectMask(UnityEngine::Transform* scrollBox) noexcept {
    try {
        if (!scrollBox) return;
        auto* sv = scrollBox->GetComponentInChildren<HMUI::ScrollView*>(true);
        applyCalmScrollTuning(sv);
    } catch (...) {
    }
}

void setDropdownValueSafe(BSML::DropdownListSetting* dd, const std::string& label) noexcept {
    try {
        if (!dd || !dd->values) return;
        int n = dd->values.size();
        for (int i = 0; i < n; ++i) {
            auto* obj = dd->values[i];
            if (!obj) continue;
            if (static_cast<std::string>(obj->ToString()) == label) {
                if (dd->index != i) {
                    dd->index = i;
                    if (dd->dropdown) {
                        dd->dropdown->SelectCellWithIdx(i);
                    }
                    dd->UpdateState();
                }
                break;
            }
        }
    } catch (...) {
    }
}

void setSliderValueSafe(BSML::SliderSetting* sl, float value) noexcept {
    try {
        if (!sl) return;
        sl->lastValue = value;
        sl->set_Value(value);
        if (sl->slider) {
            sl->slider->Refresh();
        }
    } catch (...) {
    }
}

void setInputTextSafe(HMUI::InputFieldView* input, const std::string& value) noexcept {
    try {
        if (!input) return;
        auto cur = input->get_text();
        if (!cur || static_cast<std::string>(cur) != value) {
            input->SetText(value);
        }
    } catch (...) {
    }
}

// --- Human-readable Voice Settings labels (1:1 PC VoiceSettingsViewController.cs) ---
constexpr std::array<std::string_view, 3> kVoiceActivationLabels{
    "Voice activity", "Hold (Push to talk)", "Toggle (Mute / Unmute)"};
constexpr std::array<std::string_view, 4> kVoiceKeybindLabels{
    "Primary (A / X)", "Secondary (B / Y)", "Trigger", "Stick press"};
constexpr std::array<std::string_view, 3> kVoiceControllerLabels{
    "Either controller", "Left controller", "Right controller"};
constexpr std::array<std::string_view, 3> kVoiceModeLabels{
    "Lobby code", "Multiplayer only", "Auto switch"};

std::string_view voiceActivationLabel(xc::voice::VoiceActivationMode mode) noexcept {
    switch (mode) {
        case xc::voice::VoiceActivationMode::Hold: return kVoiceActivationLabels[1];
        case xc::voice::VoiceActivationMode::Toggle: return kVoiceActivationLabels[2];
        case xc::voice::VoiceActivationMode::VoiceActivity:
        default: return kVoiceActivationLabels[0];
    }
}

bool parseVoiceActivationLabel(std::string_view label, xc::voice::VoiceActivationMode& out) noexcept {
    if (label == kVoiceActivationLabels[0]) { out = xc::voice::VoiceActivationMode::VoiceActivity; return true; }
    if (label == kVoiceActivationLabels[1]) { out = xc::voice::VoiceActivationMode::Hold; return true; }
    if (label == kVoiceActivationLabels[2]) { out = xc::voice::VoiceActivationMode::Toggle; return true; }
    return xc::voice::parseVoiceActivationMode(label, out);
}

std::string_view voiceKeybindLabel(xc::voice::VoiceKeybind keybind) noexcept {
    switch (keybind) {
        case xc::voice::VoiceKeybind::SecondaryButton: return kVoiceKeybindLabels[1];
        case xc::voice::VoiceKeybind::Trigger: return kVoiceKeybindLabels[2];
        case xc::voice::VoiceKeybind::StickPress: return kVoiceKeybindLabels[3];
        case xc::voice::VoiceKeybind::PrimaryButton:
        default: return kVoiceKeybindLabels[0];
    }
}

bool parseVoiceKeybindLabel(std::string_view label, xc::voice::VoiceKeybind& out) noexcept {
    if (label == kVoiceKeybindLabels[0]) { out = xc::voice::VoiceKeybind::PrimaryButton; return true; }
    if (label == kVoiceKeybindLabels[1]) { out = xc::voice::VoiceKeybind::SecondaryButton; return true; }
    if (label == kVoiceKeybindLabels[2]) { out = xc::voice::VoiceKeybind::Trigger; return true; }
    if (label == kVoiceKeybindLabels[3]) { out = xc::voice::VoiceKeybind::StickPress; return true; }
    return xc::voice::parseVoiceKeybind(label, out);
}

std::string_view voiceControllerLabel(xc::voice::VoiceKeybindController ctrl) noexcept {
    switch (ctrl) {
        case xc::voice::VoiceKeybindController::Left: return kVoiceControllerLabels[1];
        case xc::voice::VoiceKeybindController::Right: return kVoiceControllerLabels[2];
        case xc::voice::VoiceKeybindController::Either:
        default: return kVoiceControllerLabels[0];
    }
}

bool parseVoiceControllerLabel(std::string_view label, xc::voice::VoiceKeybindController& out) noexcept {
    if (label == kVoiceControllerLabels[0]) { out = xc::voice::VoiceKeybindController::Either; return true; }
    if (label == kVoiceControllerLabels[1]) { out = xc::voice::VoiceKeybindController::Left; return true; }
    if (label == kVoiceControllerLabels[2]) { out = xc::voice::VoiceKeybindController::Right; return true; }
    return xc::voice::parseVoiceKeybindController(label, out);
}

std::string_view voiceModeLabel(xc::voice::VoiceMode mode) noexcept {
    switch (mode) {
        case xc::voice::VoiceMode::MultiplayerOnly: return kVoiceModeLabels[1];
        case xc::voice::VoiceMode::AutoSwitch: return kVoiceModeLabels[2];
        case xc::voice::VoiceMode::LobbyCode:
        default: return kVoiceModeLabels[0];
    }
}

bool parseVoiceModeLabel(std::string_view label, xc::voice::VoiceMode& out) noexcept {
    if (label == kVoiceModeLabels[0]) { out = xc::voice::VoiceMode::LobbyCode; return true; }
    if (label == kVoiceModeLabels[1]) { out = xc::voice::VoiceMode::MultiplayerOnly; return true; }
    if (label == kVoiceModeLabels[2]) { out = xc::voice::VoiceMode::AutoSwitch; return true; }
    return xc::voice::parseVoiceMode(label, out);
}

constexpr std::array<std::string_view, 4> kSpectateViewLabels{"Right", "Left", "Back", "POV"};

std::string_view spectateViewLabel(xc::multiplayer::SpectateViewMode mode) noexcept {
    switch (mode) {
        case xc::multiplayer::SpectateViewMode::FromLeft: return kSpectateViewLabels[1];
        case xc::multiplayer::SpectateViewMode::Behind: return kSpectateViewLabels[2];
        case xc::multiplayer::SpectateViewMode::Pov: return kSpectateViewLabels[3];
        case xc::multiplayer::SpectateViewMode::FromRight:
        default: return kSpectateViewLabels[0];
    }
}

// Same labels and order as LiveRankingLabels in MultiplayerSettingsViewController.cs.
constexpr std::array<std::string_view, 5> kLiveRankingLabels{"Far left", "Left", "Right", "Far right", "Top"};
constexpr std::array<xc::multiplayer::LiveRankingPosition, 5> kLiveRankingValues{
    xc::multiplayer::LiveRankingPosition::FarLeft,
    xc::multiplayer::LiveRankingPosition::Left,
    xc::multiplayer::LiveRankingPosition::Right,
    xc::multiplayer::LiveRankingPosition::FarRight,
    xc::multiplayer::LiveRankingPosition::Top,
};

std::string_view liveRankingLabel(xc::multiplayer::LiveRankingPosition position) noexcept {
    for (size_t i = 0; i < kLiveRankingValues.size(); ++i) {
        if (kLiveRankingValues[i] == position) return kLiveRankingLabels[i];
    }
    return kLiveRankingLabels[0];
}

xc::multiplayer::LiveRankingPosition liveRankingFromLabel(std::string_view label) noexcept {
    for (size_t i = 0; i < kLiveRankingLabels.size(); ++i) {
        if (kLiveRankingLabels[i] == label) return kLiveRankingValues[i];
    }
    return kLiveRankingValues[0];
}

bool isConnectingState(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    return !snap.inRoom &&
           (snap.connectionState == xc::multiplayer::ConnectionState::Connecting ||
            snap.connectionState == xc::multiplayer::ConnectionState::Handshaking);
}

void syncRoomCodeVisibilityOnRoomChange(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    if (snap.inRoom) {
        if (snap.roomCode != gLastRoomCode) {
            gLastRoomCode = snap.roomCode;
            resetNativeLobbyCodeVisibility();
        }
    } else if (!gLastRoomCode.empty()) {
        gLastRoomCode.clear();
        resetNativeLobbyCodeVisibility();
    }
}

void applyVoiceActiveTab() noexcept {
    try {
        if (gVoiceTabGeneral.isAlive()) gVoiceTabGeneral->SetActive(gVoiceActiveTab == 0);
        if (gVoiceTabAudio.isAlive()) gVoiceTabAudio->SetActive(gVoiceActiveTab == 1);
        if (gVoiceTabHud.isAlive()) gVoiceTabHud->SetActive(gVoiceActiveTab == 2);
        if (gVoiceTabServer.isAlive()) gVoiceTabServer->SetActive(gVoiceActiveTab == 3);
        if (gVoiceTabContent.isAlive()) {
            if (auto* rt = gVoiceTabContent->GetComponent<UnityEngine::RectTransform*>()) {
                // The panel hugs the rows of the active tab: rebuild it now, then let Unity re-run the page layout.
                UnityEngine::UI::LayoutRebuilder::ForceRebuildLayoutImmediate(rt);
                UnityEngine::UI::LayoutRebuilder::MarkLayoutForRebuild(rt);
            }
        }
    } catch (...) {
    }
}

void applyMpActiveTab() noexcept {
    try {
        if (gMpTabGeneral.isAlive()) gMpTabGeneral->SetActive(gMpActiveTab == 0);
        if (gMpTabGameplay.isAlive()) gMpTabGameplay->SetActive(gMpActiveTab == 1);
        if (gMpTabServer.isAlive()) gMpTabServer->SetActive(gMpActiveTab == 2);
        if (gMpTabContent.isAlive()) {
            if (auto* rt = gMpTabContent->GetComponent<UnityEngine::RectTransform*>()) {
                // The panel hugs the rows of the active tab: rebuild it now, then let Unity re-run the page layout.
                UnityEngine::UI::LayoutRebuilder::ForceRebuildLayoutImmediate(rt);
                UnityEngine::UI::LayoutRebuilder::MarkLayoutForRebuild(rt);
            }
        }
    } catch (...) {
    }
}

void refreshVoiceVisibility(const xc::voice::VoiceConfig& cfg) {
    auto show = [](auto& widget, bool visible) {
        if (!widget.isAlive()) return;
        auto row = widget->get_transform();
        if (gVoiceTabGeneral.isAlive()) {
            auto* listContent = gVoiceTabGeneral->get_transform().ptr();
            while (row && row->get_parent() && row->get_parent().ptr() != listContent) {
                row = row->get_parent();
            }
        }
        if (row) {
            if (auto go = row->get_gameObject()) go->SetActive(visible);
        }
    };
    bool binding = cfg.activationMode != xc::voice::VoiceActivationMode::VoiceActivity;
    show(gVoiceKeybindDd, binding);
    show(gVoiceControllerDd, binding);
    show(gVoiceCodeInput, cfg.mode != xc::voice::VoiceMode::MultiplayerOnly);
    applyVoiceActiveTab();
}

void syncVoiceSettingsWidgets() noexcept {
    try {
        auto cfg = xc::quest::VoiceBridge::instance().configSnapshot();
        auto snap = xc::quest::VoiceBridge::instance().statusSnapshot();
        auto parts = splitServerUrl(cfg.serverUrl);

        gVoiceUpdatingUi = true;
        refreshVoiceVisibility(cfg);
        if (gVoiceMuteToggle.isAlive()) gVoiceMuteToggle->set_Value(snap.isMuted);
        if (gVoiceCleanupToggle.isAlive()) gVoiceCleanupToggle->set_Value(cfg.voiceCleanup);
        if (gVoiceActivationDd.isAlive()) setDropdownValueSafe(gVoiceActivationDd.ptr(), std::string(voiceActivationLabel(cfg.activationMode)));
        if (gVoiceKeybindDd.isAlive()) setDropdownValueSafe(gVoiceKeybindDd.ptr(), std::string(voiceKeybindLabel(cfg.keybind)));
        if (gVoiceControllerDd.isAlive()) setDropdownValueSafe(gVoiceControllerDd.ptr(), std::string(voiceControllerLabel(cfg.keybindController)));
        if (gVoiceModeDd.isAlive()) setDropdownValueSafe(gVoiceModeDd.ptr(), std::string(voiceModeLabel(cfg.mode)));
        if (gVoiceCodeInput.isAlive()) setInputTextSafe(gVoiceCodeInput.ptr(), cfg.channelCode);
        if (gVoiceProtoDd.isAlive()) setDropdownValueSafe(gVoiceProtoDd.ptr(), parts.protocol);
        if (gVoiceHostInput.isAlive()) setInputTextSafe(gVoiceHostInput.ptr(), parts.host);
        if (gVoicePortInput.isAlive()) setInputTextSafe(gVoicePortInput.ptr(), parts.port);
        if (gVoiceMasterVolSlider.isAlive()) setSliderValueSafe(gVoiceMasterVolSlider.ptr(), std::round(cfg.masterVolume * 100.0f));
        if (gVoiceMicGainSlider.isAlive()) setSliderValueSafe(gVoiceMicGainSlider.ptr(), std::round(cfg.micGain * 100.0f));
        if (gVoiceVadSlider.isAlive()) setSliderValueSafe(gVoiceVadSlider.ptr(), std::round(cfg.vadThreshold * kVoiceVadScale));
        if (gVoiceStartMutedToggle.isAlive()) gVoiceStartMutedToggle->set_Value(cfg.startMuted);
        if (gVoiceShowHudToggle.isAlive()) gVoiceShowHudToggle->set_Value(cfg.showHudIndicator);
        if (gVoiceHudOpacitySlider.isAlive()) setSliderValueSafe(gVoiceHudOpacitySlider.ptr(), std::round(cfg.hudOpacity * 100.0f));
        if (gVoiceHudXSlider.isAlive()) setSliderValueSafe(gVoiceHudXSlider.ptr(), cfg.hudOffsetCamX);
        if (gVoiceHudYSlider.isAlive()) setSliderValueSafe(gVoiceHudYSlider.ptr(), cfg.hudOffsetCamY);
        if (gVoiceHudZSlider.isAlive()) setSliderValueSafe(gVoiceHudZSlider.ptr(), cfg.hudOffsetCamZ);
        gVoiceUpdatingUi = false;
    } catch (...) {
        gVoiceUpdatingUi = false;
    }
}

// Shrink the curved menu rig and bring it closer and lower toward the player (1:1 PC XcLobbyFlowCoordinator).
constexpr float kCompactScaleFactor = 0.70f;
constexpr float kCompactDownOffset = 0.22f;
constexpr float kCompactCloserOffset = 0.95f;
SafePtrUnity<UnityEngine::Transform> gCompactRoot;
UnityEngine::Vector3 gMenuScale{};
UnityEngine::Vector3 gMenuPosition{};

void restoreMenuLayout() {
    if (gCompactRoot.isAlive()) {
        gCompactRoot->set_localScale(gMenuScale);
        gCompactRoot->set_localPosition(gMenuPosition);
    }
    gCompactRoot = nullptr;
}

void updateMenuLayout(XCQuestUI::XcMainFlowCoordinator* flow, XcPage page, bool enabled) {
    if (!enabled || page == XcPage::Hub || page == XcPage::VoiceSettings ||
        (page == XcPage::MpSettings && gMpSettingsReturnPage == XcPage::Hub)) {
        restoreMenuLayout();
        return;
    }
    if (!flow || gCompactRoot.isAlive()) return;
    auto* system = safePtr(flow->_screenSystem);
    if (!system) return;
    auto* main = safePtr(system->get_mainScreen());
    if (!main) return;
    auto* center = safePtr(main->get_transform());
    auto* root = safePtr(system->get_transform());
    if (!center || !root) return;
    for (auto* parent = center; parent; parent = safePtr(parent->get_parent())) {
        if (parent->GetComponent<HMUI::ScreenModeController*>()) {
            root = parent;
            break;
        }
    }
    if (!center->IsChildOf(root)) return;
    gMenuPosition = root->get_localPosition();
    gMenuScale = root->get_localScale();
    gCompactRoot = root;
    const auto target = center->get_position();
    root->set_localScale(UnityEngine::Vector3(gMenuScale.x * kCompactScaleFactor,
                                              gMenuScale.y * kCompactScaleFactor,
                                              gMenuScale.z * kCompactScaleFactor));
    const auto after = center->get_position();
    const auto pos = root->get_position();
    root->set_position(UnityEngine::Vector3(pos.x + target.x - after.x,
                                            pos.y + target.y - after.y - kCompactDownOffset,
                                            pos.z + target.z - after.z - kCompactCloserOffset));
}

void syncMpSettingsWidgets() noexcept {
    try {
        auto coreCfg = xc::core::Runtime::instance().configSnapshot();
        auto mpCfg = xc::quest::MultiplayerBridge::instance().configSnapshot();
        auto parts = splitServerUrl(coreCfg.serverUrl);

        gMpSettingsUpdatingUi = true;
        if (gMpCompactToggle.isAlive()) gMpCompactToggle->set_Value(mpCfg.compactMenus);
        if (gMpOnlineBtnToggle.isAlive()) gMpOnlineBtnToggle->set_Value(mpCfg.replaceOnlineButton);
        if (gMpShowAvatarsToggle.isAlive()) gMpShowAvatarsToggle->set_Value(mpCfg.showAvatars);
        if (gMpShowNotesToggle.isAlive()) gMpShowNotesToggle->set_Value(mpCfg.showOtherPlayersNotes);
        if (gMpLobbyMusicSlider.isAlive()) setSliderValueSafe(gMpLobbyMusicSlider.ptr(), std::round(mpCfg.lobbyMusicVolume * 100.0f));
        if (gMpLiveRankingDd.isAlive()) setDropdownValueSafe(gMpLiveRankingDd.ptr(), std::string(liveRankingLabel(mpCfg.liveRankingPosition)));
        if (gMpSpectateViewDd.isAlive()) setDropdownValueSafe(gMpSpectateViewDd.ptr(), std::string(spectateViewLabel(mpCfg.spectateView)));
        if (gMpHideSpecAvatarsToggle.isAlive()) gMpHideSpecAvatarsToggle->set_Value(mpCfg.hideSpectateAvatars);
        if (gMpProtoDd.isAlive()) setDropdownValueSafe(gMpProtoDd.ptr(), parts.protocol);
        if (gMpHostInput.isAlive()) setInputTextSafe(gMpHostInput.ptr(), parts.host);
        if (gMpPortInput.isAlive()) setInputTextSafe(gMpPortInput.ptr(), parts.port);
        gMpSettingsUpdatingUi = false;
    } catch (...) {
        gMpSettingsUpdatingUi = false;
    }
}

// ============================================================================
// BSML XML Templates (1:1 PC XC visual layout + translucent glass panels)
// ============================================================================

// 1:1 PC ModuleListView.bsml: the page fills the screen and stacks from the top edge, right below the title bar,
// so the list starts in the same place however many modules are shown.
constexpr std::string_view kModuleListBsml = R"xml(
<vertical child-control-height='true' child-expand-height='false' child-align='UpperCenter' child-control-width='true' child-expand-width='false'
          vertical-fit='Unconstrained' spacing='2' pad-top='2'>

  <!-- Multiplayer Module Row -->
  <horizontal bg='round-rect-panel' background-color='#000000' background-alpha='0.56'
              pad-left='4' pad-right='4' pad-top='2' pad-bottom='2'
              spacing='3' pref-width='120' pref-height='20' flexible-height='0'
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
              pad-left='4' pad-right='4' pad-top='2' pad-bottom='2'
              spacing='3' pref-width='120' pref-height='20' flexible-height='0'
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

  <text tags='hub-footer' text='XC' font-size='2.8' color='#9AA5AD' align='Center' pref-width='116' word-wrapping='false' overflow-mode='Ellipsis' />
</vertical>
)xml";

// XC settings page layout (1:1 PC VoiceSettingsView.bsml / MultiplayerSettingsView.bsml): the page fills the screen
// and stacks from the top edge, right below Beat Saber's title bar: status strip (voice only), tab bar, then one
// panel that hugs the rows of the active tab. Nothing is centred vertically, so tabs with fewer rows never move the
// header and nothing can reach the title bar.
constexpr std::string_view kVoiceSettingsBsml = R"xml(
<vertical child-control-height='true' child-expand-height='false' child-align='UpperCenter'
          child-control-width='true' child-expand-width='false'
          vertical-fit='Unconstrained' spacing='2' pad-top='2'>
  <!-- Status strip: always two lines (connection, then peers or the activation hint) so its height never changes -->
  <vertical bg='round-rect-panel' background-color='#000000' background-alpha='0.64'
            pad-left='4' pad-right='4' pad-top='1' pad-bottom='1'
            spacing='0' pref-width='100' flexible-height='0'
            child-control-width='true' child-expand-width='true' child-control-height='true' child-expand-height='false'>
    <text tags='voice-status' text='Status...' font-size='3.6' align='Center' pref-width='92' pref-height='5' rich-text='true' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='voice-detail' text='' font-size='2.8' align='Center' pref-width='92' pref-height='4' color='#A7B4BC' rich-text='true' word-wrapping='false' overflow-mode='Ellipsis' />
  </vertical>

  <vertical spacing='1' flexible-height='0' child-align='UpperCenter'
            child-control-height='true' child-expand-height='false'
            child-control-width='true' child-expand-width='false'>
    <horizontal tags='voice-tab-bar' pref-width='100' pref-height='8' flexible-height='0' child-align='MiddleCenter' />

    <!-- Settings panel: hugs the rows of the active tab -->
    <vertical tags='voice-tab-content' bg='round-rect-panel' background-color='#000000' background-alpha='0.52'
              pad-left='4' pad-right='4' pad-top='2' pad-bottom='2'
              pref-width='100' flexible-height='0'
              child-control-width='true' child-expand-width='true'
              child-control-height='true' child-expand-height='false' child-align='UpperCenter'>
      <vertical tags='voice-tab-general' spacing='0.5' child-control-width='true' child-expand-width='true'
                child-control-height='true' child-expand-height='false' />
      <vertical tags='voice-tab-audio' spacing='0.5' child-control-width='true' child-expand-width='true'
                child-control-height='true' child-expand-height='false' />
      <vertical tags='voice-tab-hud' spacing='0.5' child-control-width='true' child-expand-width='true'
                child-control-height='true' child-expand-height='false' />
      <vertical tags='voice-tab-server' spacing='0.5' child-control-width='true' child-expand-width='true'
                child-control-height='true' child-expand-height='false' />
    </vertical>
  </vertical>
</vertical>
)xml";

// Same page layout as kVoiceSettingsBsml. The heading is only shown on side screens, which have no title bar.
constexpr std::string_view kMpSettingsBsml = R"xml(
<vertical child-control-height='true' child-expand-height='false' child-align='UpperCenter'
          child-control-width='true' child-expand-width='false'
          vertical-fit='Unconstrained' spacing='2' pad-top='2'>
  <vertical tags='mpset-heading' bg='round-rect-panel' background-color='#000000' background-alpha='0.64'
            pad-left='4' pad-right='4' pad-top='1' pad-bottom='1'
            pref-width='100' flexible-height='0' child-control-height='true' child-expand-height='false'>
    <text text='XC settings' font-size='4.0' color='#00E5FF' align='Center' pref-height='5' word-wrapping='false' overflow-mode='Ellipsis' />
  </vertical>

  <vertical spacing='1' flexible-height='0' child-align='UpperCenter'
            child-control-height='true' child-expand-height='false'
            child-control-width='true' child-expand-width='false'>
    <horizontal tags='mpset-tab-bar' pref-width='100' pref-height='8' flexible-height='0' child-align='MiddleCenter' />

    <!-- Settings panel: hugs the rows of the active tab -->
    <vertical tags='mpset-tab-content' bg='round-rect-panel' background-color='#000000' background-alpha='0.52'
              pad-left='4' pad-right='4' pad-top='2' pad-bottom='2'
              pref-width='100' flexible-height='0'
              child-control-width='true' child-expand-width='true'
              child-control-height='true' child-expand-height='false' child-align='UpperCenter'>
      <vertical tags='mpset-tab-general' spacing='0.5' child-control-width='true' child-expand-width='true'
                child-control-height='true' child-expand-height='false' />
      <vertical tags='mpset-tab-gameplay' spacing='0.5' child-control-width='true' child-expand-width='true'
                child-control-height='true' child-expand-height='false' />
      <vertical tags='mpset-tab-server' spacing='0.5' child-control-width='true' child-expand-width='true'
                child-control-height='true' child-expand-height='false'>
        <vertical tags='mpset-tab-server-fields' spacing='0.5' child-control-width='true' child-expand-width='true'
                  child-control-height='true' child-expand-height='false' />
        <!-- Action first, its result right below -->
        <horizontal spacing='3' child-expand-width='false' child-align='MiddleCenter' pref-height='9'>
          <button tags='mpset-btn-rest' text='Test REST' pref-width='34' pref-height='7' />
          <button tags='mpset-btn-enet' text='Test ENet' pref-width='34' pref-height='7' />
        </horizontal>
        <text tags='mpset-rest-status' text='REST /status: idle' font-size='2.8' color='#A7B4BC' align='Center' pref-width='92' pref-height='4' word-wrapping='false' overflow-mode='Ellipsis' />
        <text tags='mpset-enet-status' text='ENet UDP: idle' font-size='2.8' color='#A7B4BC' align='Center' pref-width='92' pref-height='4' word-wrapping='false' overflow-mode='Ellipsis' />
      </vertical>
    </vertical>
  </vertical>
</vertical>
)xml";

constexpr std::string_view kConnectingBsml = R"xml(
<vertical child-control-height='true' child-expand-height='false' child-align='MiddleCenter' child-control-width='true' child-expand-width='false'
          vertical-fit='PreferredSize' pad='4'>
  <vertical bg='round-rect-panel' background-color='#000000' background-alpha='0.68'
            pad='5' spacing='2.5' pref-width='92'
            child-control-height='true' child-expand-height='false' child-align='MiddleCenter'>
    <text tags='conn-title' text='&lt;b&gt;Connecting&lt;/b&gt;' font-size='6' color='#00E5FF' align='Center'
          rich-text='true' word-wrapping='false' overflow-mode='Ellipsis' pref-width='82' />
    <loading-indicator tags='conn-spinner' preserve-aspect='true' pref-width='11' pref-height='11' />
    <text tags='conn-msg' text='Connecting...' font-size='3.8' color='#EEEEEE' align='Center'
          rich-text='true' word-wrapping='true' overflow-mode='Ellipsis' pref-width='82' />
    <button tags='conn-btn-cancel' text='Cancel' pref-width='36' pref-height='8.5' />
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
        } else if (notice->title == "Kicked by Host" || notice->title == "Connection Failed") {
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
            if (!gNativeDialog.isAlive()) {
                gNativeDialog = safePtr(mainFlow->_simpleDialogPromptViewController);
            }
            if (auto* mpFlow = safePtr(mainFlow->_multiplayerModeSelectionFlowCoordinator)) {
                if (!gNativeModeSelect.isAlive()) {
                    gNativeModeSelect = safePtr(mpFlow->_multiplayerModeSelectionViewController);
                }
                if (!gNativeQuickPlay.isAlive()) {
                    gNativeQuickPlay = safePtr(mpFlow->_joinQuickPlayViewController);
                }
                if (!gNativeCodeEntry.isAlive()) {
                    gNativeCodeEntry = safePtr(mpFlow->_serverCodeEntryViewController);
                }
                if (!gNativeDialog.isAlive()) {
                    gNativeDialog = safePtr(mpFlow->_simpleDialogPromptViewController);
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
        if (!gNativeQuickPlay.isAlive()) gNativeQuickPlay = findSceneObject<GlobalNamespace::JoinQuickPlayViewController>();
        if (!gNativeCodeEntry.isAlive()) gNativeCodeEntry = findSceneObject<GlobalNamespace::ServerCodeEntryViewController>();
        if (!gNativeModifiers.isAlive()) gNativeModifiers = findSceneObject<GlobalNamespace::SelectModifiersViewController>();
        if (!gNativeLeaderboard.isAlive()) gNativeLeaderboard = findSceneObject<GlobalNamespace::PlatformLeaderboardViewController>();
        if (!gNativeLobbySetup.isAlive()) gNativeLobbySetup = findSceneObject<GlobalNamespace::LobbySetupViewController>();
        if (!gNativeGameplaySetup.isAlive()) gNativeGameplaySetup = findSceneObject<GlobalNamespace::GameplaySetupViewController>();
        if (!gNativePlayerList.isAlive()) gNativePlayerList = findSceneObject<GlobalNamespace::ServerPlayerListViewController>();
        if (!gNativeResults.isAlive()) gNativeResults = findSceneObject<GlobalNamespace::MultiplayerResultsViewController>();
        if (!gNativeBrowser.isAlive()) gNativeBrowser = findSceneObject<GlobalNamespace::GameServerBrowserViewController>();
        if (!gNativeDialog.isAlive()) gNativeDialog = findSceneObject<GlobalNamespace::SimpleDialogPromptViewController>();
    } catch (const std::exception& e) {
        UiLog.warn("resolveNativeViews exception: {}", e.what());
    } catch (...) {
    }
}

void setQuickPlayXcOverrides(bool active) noexcept {
    try {
        if (!gNativeQuickPlay.isAlive()) {
            gQuickPlayXcOverridesApplied = false;
            return;
        }
        if (!active && !gQuickPlayXcOverridesApplied) return;
        auto* qp = gNativeQuickPlay.ptr();
        if (auto* dd = safePtr(qp->_beatmapDifficultyDropdown)) {
            dd->set_includeAllDifficulties(active);
        }
        if (auto* packs = safePtr(qp->_songPacksDropdown)) {
            if (auto* go = safePtr(packs->get_gameObject())) {
                go->SetActive(!active);
            }
        }
        if (auto* tog = safePtr(qp->_levelSelectionToggle)) {
            if (auto* tr = safePtr(tog->get_transform())) {
                if (auto* par = safePtr(tr->get_parent())) {
                    if (auto* pgo = safePtr(par->get_gameObject())) {
                        pgo->SetActive(!active);
                    }
                }
            }
        }
        gQuickPlayXcOverridesApplied = active;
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
        if (auto* ep = safePtr(ms->_customServerEndPointText)) {
            if (forXc) {
                if (!gModeSelectEndPointSaved) {
                    auto orig = ep->get_text();
                    gSavedEndPointText = orig ? static_cast<std::string>(orig) : "";
                    gSavedEndPointActive = ep->get_gameObject()->get_activeSelf();
                    gModeSelectEndPointSaved = true;
                }
                auto cfg = xc::core::Runtime::instance().configSnapshot();
                std::string user = MultiplayerBridge::instance().localUserName();
                ep->get_gameObject()->SetActive(true);
                ep->set_text("XC Server: " + cfg.serverUrl + "  ·  " + user);
            } else if (gModeSelectEndPointSaved) {
                ep->set_text(gSavedEndPointText);
                ep->get_gameObject()->SetActive(gSavedEndPointActive);
                gModeSelectEndPointSaved = false;
            }
        }
    } catch (...) {
    }
}

void handleResultsBackToLobby() noexcept {
    if (!gFlowActive || gCurrentPage != XcPage::MpResults) return;
    MultiplayerBridge::instance().clearPendingResults();
    navigateTo(XcPage::MpLobby);
}

void handleResultsBackToMenu() noexcept {
    if (!gFlowActive || gCurrentPage != XcPage::MpResults) return;
    const bool returnToMainMenu = gEnteredViaOnlineButton;
    MultiplayerBridge::instance().clearPendingResults();
    MultiplayerBridge::instance().leaveRoom();
    if (returnToMainMenu) {
        dismissXcFlowToMainMenu();
    } else if (gCurrentPage != XcPage::MpHome) {
        navigateTo(XcPage::MpHome);
    }
}

void dismissLeaveDialog(bool immediately, std::function<void()> onDone) noexcept {
    try {
        if (!gLeaveDialogOpen) {
            if (onDone) onDone();
            return;
        }
        if (!gFlow.isAlive() || !gNativeDialog.isAlive() ||
            safePtr(gFlow->get_topViewController()) != static_cast<HMUI::ViewController*>(gNativeDialog.ptr())) {
            gLeaveDialogOpen = false;
            gLeaveDialogDelegate = nullptr;
            gLeaveDialogDismissDel = nullptr;
            if (onDone) onDone();
            return;
        }
        auto cb = std::move(onDone);
        auto* finishedDel = custom_types::MakeDelegate<System::Action*>(
            std::function<void()>([cb = std::move(cb)]() {
                try {
                    gLeaveDialogOpen = false;
                    gLeaveDialogDelegate = nullptr;
                    gLeaveDialogDismissDel = nullptr;
                    if (cb) {
                        cb();
                    } else {
                        refreshActiveViews();
                    }
                } catch (...) {
                }
            }));
        gLeaveDialogDismissDel = finishedDel;
        gFlow->DismissViewController(gNativeDialog.ptr(),
                                     HMUI::ViewController_AnimationDirection::Horizontal,
                                     finishedDel, immediately);
    } catch (...) {
        gLeaveDialogOpen = false;
        gLeaveDialogDelegate = nullptr;
        gLeaveDialogDismissDel = nullptr;
    }
}

void showLeaveRoomConfirmDialog() noexcept {
    try {
        if (!gFlow.isAlive() || !gFlowActive || gFlow->get_isInTransition()) return;
        resolveNativeViews();
        if (!gNativeDialog.isAlive()) {
            // Fallback when native dialog is unavailable so user is never trapped.
            MultiplayerBridge::instance().leaveRoom();
            if (gCurrentPage != XcPage::MpHome) {
                navigateTo(XcPage::MpHome);
            }
            return;
        }
        if (gLeaveDialogOpen) return;

        NativeLobbyUi::instance().hideHostModal(false);
        gLeaveDialogOpen = true;
        auto* del = custom_types::MakeDelegate<System::Action_1<int32_t>*>(
            std::function<void(int32_t)>([](int32_t button) {
                dismissLeaveDialog(false, [button]() {
                    if (button == 0) {
                        MultiplayerBridge::instance().leaveRoom();
                        if (gFlowActive && gCurrentPage != XcPage::MpHome) {
                            navigateTo(XcPage::MpHome);
                        }
                    } else {
                        refreshActiveViews();
                    }
                });
            }));
        gLeaveDialogDelegate = del;
        gNativeDialog->Init("Leave room", "Leave the current room?", "Leave", "Stay", del);
        gFlow->PresentViewController(gNativeDialog.ptr(), nullptr,
                                     HMUI::ViewController_AnimationDirection::Horizontal, false);
    } catch (const std::exception& e) {
        UiLog.error("showLeaveRoomConfirmDialog exception: {}", e.what());
        gLeaveDialogOpen = false;
    } catch (...) {
        gLeaveDialogOpen = false;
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
                                    if (!busyConn) {
                                        gConnectingActionLabel = "Creating room";
                                        gConnectingReturnPage = XcPage::MpHome;
                                        MultiplayerBridge::instance().createRoom();
                                        if (isConnectingState(MultiplayerBridge::instance().roomSnapshot())) {
                                            navigateTo(XcPage::MpConnecting);
                                        } else {
                                            refreshActiveViews();
                                        }
                                    }
                                } else if (btn == MB::JoinWithCode) {
                                    navigateTo(XcPage::MpCodeEntry);
                                } else if (btn == MB::QuickPlay) {
                                    if (!busyConn) {
                                        if (gNativeQuickPlay.isAlive()) {
                                            navigateTo(XcPage::MpQuickPlay);
                                        } else {
                                            gConnectingActionLabel = "Joining Quick Play";
                                            gConnectingReturnPage = XcPage::MpHome;
                                            MultiplayerBridge::instance().quickPlay(xc::protocol::DifficultyMask::All);
                                            if (isConnectingState(MultiplayerBridge::instance().roomSnapshot())) {
                                                navigateTo(XcPage::MpConnecting);
                                            } else {
                                                refreshActiveViews();
                                            }
                                        }
                                    }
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

            if (gNativeQuickPlay.isAlive()) {
                auto* del = custom_types::MakeDelegate<System::Action_1<bool>*>(
                    std::function<void(bool)>([](bool join) {
                        try {
                            if (!gFlowActive || gCurrentPage != XcPage::MpQuickPlay) return;
                            uint8_t maskByte = static_cast<uint8_t>(GlobalNamespace::BeatmapDifficultyMask::All);
                            if (gNativeQuickPlay.isAlive()) {
                                if (auto* ms = gNativeQuickPlay->get_multiplayerModeSettings()) {
                                    maskByte = static_cast<uint8_t>(ms->quickPlayBeatmapDifficulty);
                                } else if (auto* dd = safePtr(gNativeQuickPlay->_beatmapDifficultyDropdown)) {
                                    maskByte = static_cast<uint8_t>(dd->GetSelectedBeatmapDifficultyMask());
                                }
                            }
                            setQuickPlayXcOverrides(false);
                            if (join) {
                                auto cfg = MultiplayerBridge::instance().configSnapshot();
                                cfg.quickPlayDifficulties = maskByte;
                                MultiplayerBridge::instance().saveConfig(cfg);
                                const auto protoMask = maskByte == 0
                                                           ? xc::protocol::DifficultyMask::All
                                                           : static_cast<xc::protocol::DifficultyMask>(maskByte);
                                gConnectingActionLabel = "Joining Quick Play";
                                gConnectingReturnPage = XcPage::MpHome;
                                MultiplayerBridge::instance().quickPlay(protoMask);
                                if (isConnectingState(MultiplayerBridge::instance().roomSnapshot())) {
                                    navigateTo(XcPage::MpConnecting);
                                } else {
                                    navigateTo(XcPage::MpHome);
                                }
                            } else {
                                navigateTo(XcPage::MpHome);
                            }
                        } catch (const std::exception& e) {
                            UiLog.error("QuickPlay callback exception: {}", e.what());
                        } catch (...) {
                        }
                    }));
                gQuickPlayDelegate = del;
                gNativeQuickPlay->add_didFinishEvent(del);
            }

            if (gNativeCodeEntry.isAlive()) {
                auto* del = custom_types::MakeDelegate<System::Action_2<bool, StringW>*>(
                    std::function<void(bool, StringW)>([](bool join, StringW code) {
                        try {
                            std::string c = code ? static_cast<std::string>(code) : "";
                            if (join && !c.empty()) {
                                gConnectingActionLabel = "Joining room";
                                gConnectingReturnPage = XcPage::MpHome;
                                MultiplayerBridge::instance().joinRoom(c);
                                if (isConnectingState(MultiplayerBridge::instance().roomSnapshot())) {
                                    navigateTo(XcPage::MpConnecting);
                                } else {
                                    navigateTo(XcPage::MpHome);
                                }
                            } else {
                                navigateTo(XcPage::MpHome);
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
                    []() { handleResultsBackToLobby(); },
                    []() { handleResultsBackToMenu(); });
            }
            gNativeEventsSubscribed = true;
        } else {
            NativeResultsPresenter::instance().subscribe(
                gNativeResults.isAlive() ? gNativeResults.ptr() : nullptr, false);
            NativeServerBrowser::instance().setXcActive(nullptr, false);
            if (gNativeModeSelect.isAlive() && gModeSelectDelegate.isHandleValid() && gModeSelectDelegate.ptr()) {
                gNativeModeSelect->remove_didFinishEvent(gModeSelectDelegate.ptr());
            }
            if (gNativeQuickPlay.isAlive() && gQuickPlayDelegate.isHandleValid() && gQuickPlayDelegate.ptr()) {
                gNativeQuickPlay->remove_didFinishEvent(gQuickPlayDelegate.ptr());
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
            setQuickPlayXcOverrides(false);
            NativeLobbyUi::instance().setActive(false);
            configureModeSelectionForXc(false);
            gModeSelectDelegate = nullptr;
            gQuickPlayDelegate = nullptr;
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
        int sliderVal = static_cast<int>(std::round(cfg.vadThreshold * kVoiceVadScale));
        if (sliderVal <= 0) {
            return "Voice activity · Noise gate: Always on";
        }
        std::ostringstream oss;
        oss << "Voice activity · Noise gate: " << std::fixed << std::setprecision(1)
            << (static_cast<float>(sliderVal) / 10.0f) << " %";
        return oss.str();
    }
    const char* verb = cfg.activationMode == xc::voice::VoiceActivationMode::Hold ? "Hold" : "Press";
    const char* action = cfg.activationMode == xc::voice::VoiceActivationMode::Hold ? "to speak" : "to mute / unmute";
    return std::string(verb) + " " + std::string(voiceKeybindLabel(cfg.keybind)) +
           " (" + std::string(voiceControllerLabel(cfg.keybindController)) + ") " + action;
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
        if (!gConnectingVc.isAlive()) gConnectingVc = BSML::Helpers::CreateViewController<XCQuestUI::XcConnectingViewController*>();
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

        StringW resolvedId = (localLvl && localLvl->levelID) ? localLvl->levelID : StringW(lvl.levelId);
        GlobalNamespace::BeatmapDifficulty bd = static_cast<GlobalNamespace::BeatmapDifficulty>(static_cast<int>(lvl.difficulty));
        GlobalNamespace::BeatmapKey key = makeBeatmapKey(resolvedId, lvl.characteristic, bd);
        if (!key.IsValid()) return;
        gNativeLeaderboard->SetData(byref(key));
        gLastLeaderboardKey = keySig;
    } catch (...) {
    }
}

std::string buildLobbyTitle(const xc::multiplayer::RoomSnapshot& snap) {
    if (!snap.inRoom) return "<color=#00E5FF>XC</color> Multiplayer";
    const char* status = snap.kind == xc::protocol::RoomKind::QuickPlay
                             ? "Quick Play"
                             : (snap.settings.isPublic ? "Public" : "Private");
    std::string codePart;
    if (snap.kind != xc::protocol::RoomKind::QuickPlay && NativeLobbyUi::instance().isCodeVisible()) {
        codePart = " · " + snap.roomCode;
    }
    return "<color=#00E5FF>XC</color> Multiplayer" + codePart + " · " + status;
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
        syncRoomCodeVisibilityOnRoomChange(snap);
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
            case XcPage::MpQuickPlay:
                title = "Quick Play";
                center = gNativeQuickPlay.isAlive()
                             ? static_cast<HMUI::ViewController*>(gNativeQuickPlay.ptr())
                             : (gNativeModeSelect.isAlive()
                                    ? static_cast<HMUI::ViewController*>(gNativeModeSelect.ptr())
                                    : nullptr);
                left = nullptr;
                right = nullptr;
                break;
            case XcPage::MpConnecting:
                title = "<color=#00E5FF>XC</color> Multiplayer";
                center = gConnectingVc.isAlive() ? static_cast<HMUI::ViewController*>(gConnectingVc.ptr()) : nullptr;
                left = nullptr;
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
                title = buildLobbyTitle(snap);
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
            if (gLeaveDialogOpen) {
                if (gNativeDialog.isAlive() &&
                    safePtr(flow->get_topViewController()) == static_cast<HMUI::ViewController*>(gNativeDialog.ptr())) {
                    if (!flow->get_isInTransition()) {
                        dismissLeaveDialog(true, nullptr);
                    }
                    gPendingPage = page;
                    return;
                }
                gLeaveDialogOpen = false;
            }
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
        if (page != XcPage::MpQuickPlay) {
            setQuickPlayXcOverrides(false);
        }

        if (page == XcPage::MpHome) {
            configureModeSelectionForXc(true);
        } else if (page == XcPage::MpQuickPlay && gNativeQuickPlay.isAlive()) {
            setQuickPlayXcOverrides(true);
            auto mpCfg = MultiplayerBridge::instance().configSnapshot();
            const uint8_t savedMask = mpCfg.quickPlayDifficulties;
            auto* setupData = GlobalNamespace::QuickPlaySetupData::New_ctor();
            auto* modeSettings = GlobalNamespace::MultiplayerModeSettings::New_ctor();
            if (modeSettings) {
                modeSettings->quickPlayBeatmapDifficulty =
                    savedMask == 0
                        ? GlobalNamespace::BeatmapDifficultyMask::All
                        : GlobalNamespace::BeatmapDifficultyMask(savedMask);
                modeSettings->quickPlaySongPackMaskSerializedName = "";
                modeSettings->quickPlayEnableLevelSelection = true;
            }
            gNativeQuickPlay->Setup(setupData, modeSettings);
            auto selectAllIfWanted = [savedMask]() {
                try {
                    if (savedMask != 0 &&
                        savedMask != static_cast<uint8_t>(GlobalNamespace::BeatmapDifficultyMask::All)) {
                        return;
                    }
                    if (!gNativeQuickPlay.isAlive() || gCurrentPage != XcPage::MpQuickPlay) return;
                    if (auto* dd = safePtr(gNativeQuickPlay->_beatmapDifficultyDropdown)) {
                        if (dd->get_includeAllDifficulties()) {
                            if (auto* stdDd = safePtr(dd->_simpleTextDropdown)) {
                                stdDd->SelectCellWithIdx(0);
                            }
                        }
                    }
                } catch (...) {
                }
            };
            selectAllIfWanted();
            BSML::MainThreadScheduler::Schedule(selectAllIfWanted);
        } else if (page == XcPage::MpBrowser && useNativeBrowser) {
            NativeServerBrowser::instance().setXcActive(gNativeBrowser.ptr(), true);
        } else if (page == XcPage::MpResults && useNativeResults) {
            NativeResultsPresenter::instance().subscribe(
                gNativeResults.ptr(), true,
                []() { handleResultsBackToLobby(); },
                []() { handleResultsBackToMenu(); });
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
        updateMenuLayout(flow, page, MultiplayerBridge::instance().configSnapshot().compactMenus);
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
        if (isDisconnectNoticeHostPage(page) && MultiplayerBridge::instance().hasPendingDisconnectNotice()) {
            BSML::MainThreadScheduler::Schedule([]() {
                maybeShowDisconnectNoticeModal();
            });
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

        auto snap = MultiplayerBridge::instance().roomSnapshot();
        if (!snap.inRoom) return;
        if (snap.phase != xc::protocol::RoomPhase::Lobby || snap.startStage != xc::protocol::StartStage::None) return;

        if (snap.isHost()) {
            // Only update host/solo remembered modifiers when the host edits room modifiers!
            MultiplayerBridge::instance().setRememberedModifiers(flags, speed);
            if (snap.selection.has_value()) {
                auto updated = *snap.selection;
                updated.modifiers = flags;
                updated.songSpeed = speed;
                MultiplayerBridge::instance().selectLevel(updated);
            }
        } else if (snap.settings.perPlayerModifiers && snap.selection.has_value()) {
            xc::protocol::PlayerOptions opts;
            if (auto it = snap.playerOptions.find(snap.localPlayerId); it != snap.playerOptions.end()) {
                opts = it->second;
            }
            opts.hasModifiers = true;
            opts.modifiers = flags;
            MultiplayerBridge::instance().setPlayerOptions(opts);
        } else {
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
            gLastLeaderboardKey.clear();
            gSongSelectHasPreselection = false;
            // Synchronously clear right screen before dismissing so leaderboard never lingers over Lobby!
            gSongSelectFlow->SetRightScreenViewController(nullptr, HMUI::ViewController_AnimationType::None);
            auto* finishedDel = custom_types::MakeDelegate<System::Action*>(
                std::function<void()>([]() {
                    try {
                        gSongSelectDismissDel = nullptr;
                        if (!gFlow.isAlive() || !gFlowActive || gCurrentPage != XcPage::MpLobby) {
                            refreshActiveViews();
                            return;
                        }
                        auto snap = MultiplayerBridge::instance().roomSnapshot();
                        if (gLobbyShowingLeaderboard && gNativeLeaderboard.isAlive() && snap.selection.has_value()) {
                            gLastLeaderboardKey.clear();
                            updateLeaderboardForSelection(snap);
                            gFlow->SetRightScreenViewController(gNativeLeaderboard.ptr(), HMUI::ViewController_AnimationType::None);
                            NativeLobbyUi::instance().setRightTabHost(gNativeLeaderboard.ptr(), true);
                        } else {
                            gLobbyShowingLeaderboard = false;
                            if (gNativeLeaderboard.isAlive() && gNativeLeaderboard->get_gameObject()->get_activeSelf()) {
                                gNativeLeaderboard->get_gameObject()->SetActive(false);
                            }
                            auto* playersVc = activeLobbyPlayersView();
                            NativeLobbyUi::instance().setPlayerListGuard(true);
                            gFlow->SetRightScreenViewController(playersVc, HMUI::ViewController_AnimationType::None);
                            NativeLobbyUi::instance().setRightTabHost(playersVc, false);
                        }
                        NativeLobbyUi::instance().invalidate();
                        refreshActiveViews();
                    } catch (...) {
                    }
                }));
            gSongSelectDismissDel = finishedDel;
            gFlow->DismissFlowCoordinator(gSongSelectFlow.ptr(),
                                          HMUI::ViewController_AnimationDirection::Horizontal,
                                          finishedDel, false);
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

void presentXcFlow() noexcept {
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
        UiLog.error("presentXcFlow exception: {}", e.what());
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
        syncVoiceSettingsWidgets();
        syncMpSettingsWidgets();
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
    gEnteredViaOnlineButton = false;
    presentXcFlow();
}

void openXcFlowToPage(XcPage page, bool fromOnlineButton) noexcept {
    try {
        gEnteredViaOnlineButton = fromOnlineButton;
        if (gFlow.isAlive() && gFlowActive) {
            navigateTo(page);
            return;
        }
        gRequestedInitialPage = page;
        presentXcFlow();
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

        // Synchronously clear right screen before presenting child FlowCoordinator so
        // ServerPlayerListViewController (and Lobby|Global tab bar) never lingers behind BeatLeader!
        if (gCurrentPage == XcPage::MpLobby) {
            auto* playersVc = activeLobbyPlayersView();
            if (playersVc) {
                NativeLobbyUi::instance().setRightTabHost(playersVc, false);
            }
            gFlow->SetRightScreenViewController(nullptr, HMUI::ViewController_AnimationType::None);
            if (gNativePlayerList.isAlive() && gNativePlayerList->get_gameObject()->get_activeSelf()) {
                gNativePlayerList->get_gameObject()->SetActive(false);
            }
            if (gPlayerListVc.isAlive() && gPlayerListVc->get_gameObject()->get_activeSelf()) {
                gPlayerListVc->get_gameObject()->SetActive(false);
            }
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
                key = makeBeatmapKey(
                    preselected->levelID,
                    snap.selection->level.characteristic,
                    static_cast<GlobalNamespace::BeatmapDifficulty>(static_cast<int>(snap.selection->level.difficulty)));
            }
        }

        gSongSelectHasPreselection = (preselected != nullptr && key.IsValid());
        if (gSongSelectHasPreselection && gNativeLeaderboard.isAlive()) {
            gNativeLeaderboard->SetData(byref(key));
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

bool selectSettingsTab(int index) noexcept {
    try {
        if (index < 0) return false;
        if (gCurrentPage == XcPage::VoiceSettings && gVoiceTabBar.isAlive() && index <= 3) {
            gVoiceActiveTab = index;
            gVoiceTabSyncing = true;
            gVoiceTabBar->SelectCellWithNumber(index);
            gVoiceTabSyncing = false;
            applyVoiceActiveTab();
            return true;
        }
        if ((gCurrentPage == XcPage::MpSettings || gCurrentPage == XcPage::MpHome) && gMpTabBar.isAlive() && index <= 2) {
            gMpActiveTab = index;
            gMpTabSyncing = true;
            gMpTabBar->SelectCellWithNumber(index);
            gMpTabSyncing = false;
            applyMpActiveTab();
            return true;
        }
    } catch (...) {
        gVoiceTabSyncing = false;
        gMpTabSyncing = false;
    }
    return false;
}

bool isShowingLobbyLeaderboard() noexcept {
    return gLobbyShowingLeaderboard;
}

void refreshActiveViews() noexcept {
    try {
        maybeDismissSongSelectorOnDisconnect();
        if (!gFlow.isAlive() || !gFlowActive) return;

        auto snap = MultiplayerBridge::instance().roomSnapshot();
        syncRoomCodeVisibilityOnRoomChange(snap);
        const bool showResults = MultiplayerBridge::instance().shouldShowResults();
        const bool connecting = isConnectingState(snap);
        const bool onPreRoomPage =
            gCurrentPage == XcPage::MpHome ||
            gCurrentPage == XcPage::MpQuickPlay ||
            gCurrentPage == XcPage::MpCodeEntry ||
            gCurrentPage == XcPage::MpBrowser;
        const bool onRoomPage =
            gCurrentPage == XcPage::MpLobby ||
            gCurrentPage == XcPage::MpModifiers ||
            gCurrentPage == XcPage::MpResults ||
            (gCurrentPage == XcPage::MpSettings && gMpSettingsReturnPage == XcPage::MpLobby);

        if (onPreRoomPage && snap.inRoom) {
            gLobbyShowingLeaderboard = false;
            applyPageLayout(gFlow.ptr(), showResults ? XcPage::MpResults : XcPage::MpLobby, false);
        } else if (onPreRoomPage && connecting) {
            gConnectingReturnPage = (gCurrentPage == XcPage::MpBrowser) ? XcPage::MpBrowser : XcPage::MpHome;
            if (gConnectingActionLabel.empty()) gConnectingActionLabel = "Connecting";
            applyPageLayout(gFlow.ptr(), XcPage::MpConnecting, false);
        } else if (gCurrentPage == XcPage::MpConnecting && snap.inRoom) {
            gLobbyShowingLeaderboard = false;
            applyPageLayout(gFlow.ptr(), showResults ? XcPage::MpResults : XcPage::MpLobby, false);
        } else if (gCurrentPage == XcPage::MpConnecting && !connecting) {
            XcPage back = isDisconnectNoticeHostPage(gConnectingReturnPage) ? gConnectingReturnPage : XcPage::MpHome;
            applyPageLayout(gFlow.ptr(), back, false);
        } else if (onRoomPage && !snap.inRoom) {
            MultiplayerBridge::instance().clearPendingResults();
            gLobbyShowingLeaderboard = false;
            if (gCurrentPage == XcPage::MpSettings && gMpSettingsReturnPage == XcPage::MpLobby) {
                gMpSettingsReturnPage = XcPage::Hub;
            }
            applyPageLayout(gFlow.ptr(), connecting ? XcPage::MpConnecting : XcPage::MpHome, false);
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
        if (gConnectingVc.isAlive() && gConnectingVc->get_isActiveAndEnabled()) gConnectingVc->RefreshContent();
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
            syncRoomCodeVisibilityOnRoomChange(snap);
            const bool showResults = MultiplayerBridge::instance().shouldShowResults();
            const bool connecting = isConnectingState(snap);
            if (target == XcPage::MpResults) {
                if (!snap.inRoom) {
                    MultiplayerBridge::instance().clearPendingResults();
                    target = connecting ? XcPage::MpConnecting : XcPage::MpHome;
                } else if (!showResults) {
                    target = XcPage::MpLobby;
                }
            } else if (target == XcPage::MpLobby || target == XcPage::MpModifiers) {
                if (!snap.inRoom) {
                    MultiplayerBridge::instance().clearPendingResults();
                    target = connecting ? XcPage::MpConnecting : XcPage::MpHome;
                } else if (showResults) {
                    target = XcPage::MpResults;
                }
            } else if (target == XcPage::MpConnecting) {
                if (snap.inRoom) {
                    target = showResults ? XcPage::MpResults : XcPage::MpLobby;
                } else if (!connecting) {
                    target = isDisconnectNoticeHostPage(gConnectingReturnPage) ? gConnectingReturnPage : XcPage::MpHome;
                }
            } else if (target == XcPage::MpHome || target == XcPage::MpQuickPlay ||
                       target == XcPage::MpBrowser || target == XcPage::MpCodeEntry) {
                if (snap.inRoom) {
                    target = showResults ? XcPage::MpResults : XcPage::MpLobby;
                } else if (connecting) {
                    target = XcPage::MpConnecting;
                }
            } else if (target == XcPage::MpSettings && gMpSettingsReturnPage == XcPage::MpLobby) {
                if (!snap.inRoom) {
                    MultiplayerBridge::instance().clearPendingResults();
                    gMpSettingsReturnPage = XcPage::Hub;
                    target = connecting ? XcPage::MpConnecting : XcPage::MpHome;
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
    if (isDisconnectNoticeHostPage(gCurrentPage) &&
        !gDisconnectModalVisible &&
        MultiplayerBridge::instance().hasPendingDisconnectNotice()) {
        maybeShowDisconnectNoticeModal();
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
    VoiceBridge::instance().setHudPreviewActive(false);
    subscribeNativeDelegates(false);
    NativeLobbyUi::instance().resetHandles();
    NativeResultsPresenter::instance().resetHandles();
    NativeServerBrowser::instance().resetHandles();
    resetMultiplayerViewsHandles();
    gFlowActive = false;
    gLobbyShowingLeaderboard = false;
    gLastLeaderboardKey.clear();
    restoreMenuLayout();
    gCurrentPage = XcPage::Hub;
    gMpSettingsReturnPage = XcPage::Hub;
    gConnectingReturnPage = XcPage::MpHome;
    gConnectingActionLabel = "Connecting";
    gRequestedInitialPage.reset();
    gPendingPage.reset();
    gQuickPlayXcOverridesApplied = false;
    gLeaveDialogOpen = false;
    gLeaveDialogDelegate = nullptr;
    gLeaveDialogDismissDel = nullptr;
    gSongSelectDismissDel = nullptr;
    gSongSelectHasPreselection = false;
    gEnteredViaOnlineButton = false;
    gLastRoomCode.clear();
    gModeSelectEndPointSaved = false;
    gSavedEndPointText.clear();
    gSavedEndPointActive = false;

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
    gConnectingVc = nullptr;
    gConnectingTitleText = nullptr;
    gConnectingMessageText = nullptr;
    gConnectingSpinnerObj = nullptr;
    gDisconnectModal = nullptr;
    gDisconnectModalParentVc = nullptr;
    gDisconnectModalTitle = nullptr;
    gDisconnectModalBody = nullptr;
    gDisconnectModalVisible = false;

    gNativeModeSelect = nullptr;
    gNativeQuickPlay = nullptr;
    gNativeCodeEntry = nullptr;
    gNativeModifiers = nullptr;
    gNativeLeaderboard = nullptr;
    gNativeLobbySetup = nullptr;
    gNativeGameplaySetup = nullptr;
    gNativePlayerList = nullptr;
    gNativeResults = nullptr;
    gNativeBrowser = nullptr;
    gNativeDialog = nullptr;

    gHubMpStatus = nullptr;
    gHubVoiceStatus = nullptr;
    gHubFooter = nullptr;
    gHubMpOpenBtn = nullptr;
    gHubMpToggle = nullptr;
    gHubVoiceToggle = nullptr;

    gVoiceStatusLine = nullptr;
    gVoiceDetailLine = nullptr;
    gVoiceTabBar = nullptr;
    gVoiceTabContent = nullptr;
    gVoiceTabGeneral = nullptr;
    gVoiceTabAudio = nullptr;
    gVoiceTabHud = nullptr;
    gVoiceTabServer = nullptr;
    gVoiceActiveTab = 0;
    gVoiceTabSyncing = false;
    gVoiceMuteToggle = nullptr;
    gVoicePermBtnObj = nullptr;
    gVoiceCleanupToggle = nullptr;
    gVoiceActivationDd = nullptr;
    gVoiceKeybindDd = nullptr;
    gVoiceControllerDd = nullptr;
    gVoiceModeDd = nullptr;
    gVoiceCodeInput = nullptr;
    gVoiceProtoDd = nullptr;
    gVoiceHostInput = nullptr;
    gVoicePortInput = nullptr;
    gVoiceMasterVolSlider = nullptr;
    gVoiceMicGainSlider = nullptr;
    gVoiceVadSlider = nullptr;
    gVoiceStartMutedToggle = nullptr;
    gVoiceShowHudToggle = nullptr;
    gVoiceHudOpacitySlider = nullptr;
    gVoiceHudXSlider = nullptr;
    gVoiceHudYSlider = nullptr;
    gVoiceHudZSlider = nullptr;

    gMpSettingsRestText = nullptr;
    gMpSettingsEnetText = nullptr;
    gMpTabBar = nullptr;
    gMpTabContent = nullptr;
    gMpSettingsHeading = nullptr;
    gMpTabGeneral = nullptr;
    gMpTabGameplay = nullptr;
    gMpTabServer = nullptr;
    gMpActiveTab = 0;
    gMpTabSyncing = false;
    gMpOnlineBtnToggle = nullptr;
    gMpCompactToggle = nullptr;
    gMpShowAvatarsToggle = nullptr;
    gMpShowNotesToggle = nullptr;
    gMpLobbyMusicSlider = nullptr;
    gMpLiveRankingDd = nullptr;
    gMpSpectateViewDd = nullptr;
    gMpHideSpecAvatarsToggle = nullptr;
    gMpProtoDd = nullptr;
    gMpHostInput = nullptr;
    gMpPortInput = nullptr;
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

UnityW<HMUI::ViewController> XCQuestUI::XcLevelSelectionFlowCoordinator::get_initialRightScreenViewController() {
    try {
        using namespace xc::quest::ui;
        resolveNativeViews();
        auto key = this->get_selectedBeatmapKey();
        if (gSongSelectHasPreselection && key.IsValid() && gNativeLeaderboard.isAlive()) {
            return gNativeLeaderboard.ptr();
        }
    } catch (...) {
    }
    return nullptr;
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

#ifdef XC_BS_1_45_3
void XCQuestUI::XcLevelSelectionFlowCoordinator::SelectionDidChange(GlobalNamespace::BeatmapLevelPack* /*pack*/,
                                                                    ByRef<GlobalNamespace::BeatmapKey const> beatmapKey) {
#else
void XCQuestUI::XcLevelSelectionFlowCoordinator::SelectionDidChange(GlobalNamespace::BeatmapLevelPack* /*pack*/,
                                                                    ByRef<GlobalNamespace::BeatmapKey> beatmapKey) {
#endif
    try {
        using namespace xc::quest::ui;
        auto keyCopy = *beatmapKey;
        if (!keyCopy.IsValid() || !gNativeLeaderboard.isAlive()) {
            this->SetRightScreenViewController(nullptr, HMUI::ViewController_AnimationType::Out);
            return;
        }
        gNativeLeaderboard->SetData(byref(keyCopy));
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
            sel.level.characteristic = beatmapKeyCharacteristicName(key);
            sel.level.difficulty = static_cast<xc::protocol::Difficulty>(static_cast<int>(key.difficulty));
            sel.songName = level->songName ? static_cast<std::string>(level->songName) : sel.level.levelId;
            sel.songAuthor = level->songAuthorName ? static_cast<std::string>(level->songAuthorName) : "";
            if (level->allMappers && level->allMappers.size() > 0) {
                std::string mappers;
                for (int i = 0; i < static_cast<int>(level->allMappers.size()); ++i) {
                    if (!level->allMappers[i]) continue;
                    std::string m = static_cast<std::string>(level->allMappers[i]);
                    if (m.empty()) continue;
                    if (!mappers.empty()) mappers += ", ";
                    mappers += m;
                }
                sel.mapper = std::move(mappers);
            }
            sel.requiredCapabilities = xc::quest::MultiplayerBridge::instance().requiredCapabilities(
                sel.level.levelId, sel.level.characteristic, sel.level.difficulty);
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
        syncRoomCodeVisibilityOnRoomChange(snap);
        const bool hasNotice = xc::quest::MultiplayerBridge::instance().hasPendingDisconnectNotice();
        XcPage startPage = snap.inRoom
                               ? (xc::quest::MultiplayerBridge::instance().shouldShowResults() ? XcPage::MpResults
                                                                                               : XcPage::MpLobby)
                               : (isConnectingState(snap) ? XcPage::MpConnecting
                                                          : (hasNotice ? XcPage::MpHome : XcPage::Hub));
        if (gRequestedInitialPage.has_value()) {
            if (!snap.inRoom && !isConnectingState(snap) && !hasNotice) {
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
                                                     bool screenSystemDisabling) {
    try {
        if (removedFromHierarchy || screenSystemDisabling) xc::quest::ui::restoreMenuLayout();
        xc::quest::ui::gFlowActive = false;
        xc::quest::ui::gPendingPage.reset();
        xc::quest::ui::hideDisconnectNoticeModal(false);
        xc::quest::ui::NativeLobbyUi::instance().hideHostModal(false);
        xc::quest::ui::setQuickPlayXcOverrides(false);
        if (removedFromHierarchy) {
            xc::quest::ui::UiLog.info("XcMainFlowCoordinator::DidDeactivate(removed=true)");
            xc::quest::ui::gEnteredViaOnlineButton = false;
            xc::quest::ui::gLeaveDialogOpen = false;
            xc::quest::ui::gLeaveDialogDelegate = nullptr;
            xc::quest::ui::gLeaveDialogDismissDel = nullptr;
            xc::quest::ui::gSongSelectDismissDel = nullptr;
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

void XCQuestUI::XcMainFlowCoordinator::BackButtonWasPressed(HMUI::ViewController* topViewController) {
    try {
        using namespace xc::quest::ui;
        hideDisconnectNoticeModal(false);
        NativeLobbyUi::instance().hideHostModal(false);

        if (gLeaveDialogOpen && gNativeDialog.isAlive() &&
            topViewController == static_cast<HMUI::ViewController*>(gNativeDialog.ptr())) {
            dismissLeaveDialog(false, nullptr);
            return;
        }

        switch (gCurrentPage) {
            case XcPage::MpModifiers:
                commitNativeModifiers();
                navigateTo(XcPage::MpLobby);
                return;
            case XcPage::MpResults:
                xc::quest::MultiplayerBridge::instance().clearPendingResults();
                navigateTo(XcPage::MpLobby);
                return;
            case XcPage::MpQuickPlay:
                setQuickPlayXcOverrides(false);
                navigateTo(XcPage::MpHome);
                return;
            case XcPage::MpConnecting: {
                xc::quest::MultiplayerBridge::instance().leaveRoom();
                XcPage back = isDisconnectNoticeHostPage(gConnectingReturnPage) ? gConnectingReturnPage : XcPage::MpHome;
                navigateTo(back);
                return;
            }
            case XcPage::MpCodeEntry:
            case XcPage::MpBrowser:
                navigateTo(XcPage::MpHome);
                return;
            case XcPage::MpLobby: {
                auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                if (snap.startStage == xc::protocol::StartStage::Countdown) {
                    return;  // Match starting in seconds; match vanilla/PC behavior
                }
                showLeaveRoomConfirmDialog();
                return;
            }
            case XcPage::MpSettings:
                navigateTo(gMpSettingsReturnPage);
                return;
            case XcPage::MpHome:
                if (gEnteredViaOnlineButton) {
                    break;  // Entered via Main Menu "Online" -> dismiss straight back to Main Menu
                }
                navigateTo(XcPage::Hub);
                return;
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
#ifdef XC_BS_1_45_3
            gHubFooter->set_text("XC v" VERSION " (Quest 1.45.3)  ·  Player: " + user + "  ·  " + coreCfg.serverUrl);
#else
            gHubFooter->set_text("XC v" VERSION " (Quest 1.40.8)  ·  Player: " + user + "  ·  " + coreCfg.serverUrl);
#endif
        }
    } catch (...) {
        xc::quest::ui::gHubSyncing = false;
    }
}

// ============================================================================
// XcConnectingViewController (Connecting / Handshaking Spinner + Cancel)
// ============================================================================

void XCQuestUI::XcConnectingViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation) {
            auto parser = parseBsml(kConnectingBsml, this->get_transform(), nullptr, 0.68f);
            gConnectingTitleText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "conn-title");
            gConnectingMessageText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "conn-msg");
            gConnectingSpinnerObj = findTagged(parser, "conn-spinner");
            bindButton(parser, "conn-btn-cancel", []() {
                xc::quest::MultiplayerBridge::instance().leaveRoom();
                XcPage back = isDisconnectNoticeHostPage(gConnectingReturnPage) ? gConnectingReturnPage : XcPage::MpHome;
                navigateTo(back);
            });
        }
        RefreshContent();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcConnectingViewController::DidActivate exception: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcConnectingViewController::RefreshContent() {
    try {
        using namespace xc::quest::ui;
        auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
        auto cfg = xc::quest::MultiplayerBridge::instance().configSnapshot();
        std::string notice = xc::quest::MultiplayerBridge::instance().lastNotice();

        std::string title = gConnectingActionLabel.empty() ? "Connecting" : gConnectingActionLabel;
        if (snap.connectionState == xc::multiplayer::ConnectionState::Handshaking) {
            title = "Joining room";
        }
        if (gConnectingTitleText.isAlive()) {
            gConnectingTitleText->set_text("<b>" + escapeTmpRichText(title) + "</b>");
        }
        if (gConnectingMessageText.isAlive()) {
            std::string msg = !notice.empty()
                                  ? notice
                                  : ("Connecting to " + cfg.serverUrl + " ...");
            gConnectingMessageText->set_text(escapeTmpRichText(msg));
        }
        if (gConnectingSpinnerObj.isAlive()) {
            setActive(gConnectingSpinnerObj.ptr(), true);
        }
    } catch (...) {
    }
}

// ============================================================================
// XcVoiceSettingsViewController (1:1 PC VoiceSettingsView.bsml, ZERO overlap!)
// ============================================================================

void XCQuestUI::XcVoiceSettingsViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        xc::quest::VoiceBridge::instance().setHudPreviewActive(true);
        if (firstActivation) {
            auto parser = parseBsml(kVoiceSettingsBsml, this->get_transform(), nullptr, 0.56f);
            gVoiceStatusLine = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "voice-status");
            gVoiceDetailLine = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "voice-detail");
            gVoiceTabContent = findTagged(parser, "voice-tab-content");
            gVoiceTabGeneral = findTagged(parser, "voice-tab-general");
            gVoiceTabAudio = findTagged(parser, "voice-tab-audio");
            gVoiceTabHud = findTagged(parser, "voice-tab-hud");
            gVoiceTabServer = findTagged(parser, "voice-tab-server");

            if (auto* tabBar = findTagged(parser, "voice-tab-bar")) {
                static std::array<std::string_view, 4> kVoiceTabs{"General", "Audio", "HUD", "Server"};
                gVoiceTabBar = createStyledTabBar(
                    tabBar->get_transform().ptr(), std::span<std::string_view>(kVoiceTabs),
                    kSettingsPageWidth, kSettingsTabBarHeight, gVoiceActiveTab,
                    [](int idx) {
                        if (gVoiceTabSyncing || idx < 0 || idx > 3 || gVoiceActiveTab == idx) return;
                        gVoiceActiveTab = idx;
                        applyVoiceActiveTab();
                    });
            }

            auto cfg = xc::quest::VoiceBridge::instance().configSnapshot();
            auto snap = xc::quest::VoiceBridge::instance().statusSnapshot();
            constexpr float kRowH = kSettingsRowHeight;
            constexpr float kRowW = kSettingsRowWidth;

            // --- Tab 0: General ---
            if (auto* tabGeneral = gVoiceTabGeneral.isAlive() ? gVoiceTabGeneral->get_transform().ptr() : nullptr) {
                gVoiceMuteToggle = BSML::Lite::CreateToggle(tabGeneral, "Mute microphone", snap.isMuted, [](bool v) {
                    if (gVoiceUpdatingUi) return;
                    auto cur = xc::quest::VoiceBridge::instance().statusSnapshot();
                    if (cur.isMuted != v) {
                        xc::quest::VoiceBridge::instance().toggleMute();
                        refreshActiveViews();
                    }
                });
                fixSettingRow(gVoiceMuteToggle.ptr(), tabGeneral, kRowH, kRowW);
                addWidgetHoverHint(gVoiceMuteToggle.ptr(), "Mute or unmute your microphone right away");

                static std::array<std::string_view, 3> kVoiceModes = kVoiceModeLabels;
                gVoiceModeDd = BSML::Lite::CreateDropdown(
                    tabGeneral, "Voice mode", voiceModeLabel(cfg.mode), kVoiceModes,
                    [](StringW val) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        if (parseVoiceModeLabel(static_cast<std::string>(val), c.mode)) {
                            xc::quest::VoiceBridge::instance().saveConfig(c);
                            refreshActiveViews();
                        }
                    });
                fixSettingRow(gVoiceModeDd.ptr(), tabGeneral, kRowH, kRowW);
                addWidgetHoverHint(gVoiceModeDd.ptr(),
                                   "Lobby code = always connect on startup; Multiplayer only = connect inside XC rooms; Auto switch = switch to MP room and back");

                gVoiceCodeInput = createLabeledStringSetting(tabGeneral, "Lobby code", "4-32 characters", cfg.channelCode, kRowH, kRowW, [](StringW val) {
                    if (gVoiceUpdatingUi) return;
                    auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                    c.channelCode = static_cast<std::string>(val);
                    xc::quest::VoiceBridge::instance().saveConfig(c);
                    refreshActiveViews();
                });
                fixSettingRow(gVoiceCodeInput.ptr(), tabGeneral, kRowH, kRowW);
                addWidgetHoverHint(gVoiceCodeInput.ptr(),
                                   "Shared code (4-32 chars) for your persistent voice channel; hashed locally before sending");

                static std::array<std::string_view, 3> kActivationOpts = kVoiceActivationLabels;
                gVoiceActivationDd = BSML::Lite::CreateDropdown(
                    tabGeneral, "Activation mode", voiceActivationLabel(cfg.activationMode), kActivationOpts,
                    [](StringW val) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        if (parseVoiceActivationLabel(static_cast<std::string>(val), c.activationMode)) {
                            xc::quest::VoiceBridge::instance().saveConfig(c);
                            refreshActiveViews();
                        }
                    });
                fixSettingRow(gVoiceActivationDd.ptr(), tabGeneral, kRowH, kRowW);
                addWidgetHoverHint(gVoiceActivationDd.ptr(),
                                   "Voice activity = noise gate; Hold (PTT) = hold button to speak; Toggle = press button to mute/unmute");

                static std::array<std::string_view, 4> kKeybindOpts = kVoiceKeybindLabels;
                gVoiceKeybindDd = BSML::Lite::CreateDropdown(
                    tabGeneral, "Activation button", voiceKeybindLabel(cfg.keybind), kKeybindOpts,
                    [](StringW val) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        if (parseVoiceKeybindLabel(static_cast<std::string>(val), c.keybind)) {
                            xc::quest::VoiceBridge::instance().saveConfig(c);
                            refreshActiveViews();
                        }
                    });
                fixSettingRow(gVoiceKeybindDd.ptr(), tabGeneral, kRowH, kRowW);
                addWidgetHoverHint(gVoiceKeybindDd.ptr(), "VR controller button for Push-to-Talk or Toggle");

                static std::array<std::string_view, 3> kCtrlOpts = kVoiceControllerLabels;
                gVoiceControllerDd = BSML::Lite::CreateDropdown(
                    tabGeneral, "Activation controller", voiceControllerLabel(cfg.keybindController), kCtrlOpts,
                    [](StringW val) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        if (parseVoiceControllerLabel(static_cast<std::string>(val), c.keybindController)) {
                            xc::quest::VoiceBridge::instance().saveConfig(c);
                            refreshActiveViews();
                        }
                    });
                fixSettingRow(gVoiceControllerDd.ptr(), tabGeneral, kRowH, kRowW);
                addWidgetHoverHint(gVoiceControllerDd.ptr(), "Which VR controller triggers Push-to-Talk or Toggle");

                auto* permBtn = BSML::Lite::CreateUIButton(tabGeneral, "Grant Mic", UnityEngine::Vector2(0.0f, 0.0f), UnityEngine::Vector2(46.0f, 6.8f), []() {
                    xc::quest::VoiceBridge::instance().requestMicPermission();
                    refreshActiveViews();
                });
                fixSettingRow(permBtn, tabGeneral, 6.8f, 46.0f);
                addWidgetHoverHint(permBtn, "Request Quest microphone permission");
                gVoicePermBtnObj = permBtn ? permBtn->get_gameObject() : nullptr;
            }

            // --- Tab 1: Audio ---
            if (auto* tabAudio = gVoiceTabAudio.isAlive() ? gVoiceTabAudio->get_transform().ptr() : nullptr) {
                auto* volSlider = BSML::Lite::CreateSliderSetting(
                    tabAudio, "Master volume", 5.0f, std::round(cfg.masterVolume * 100.0f), 0.0f, 200.0f, 0.25f,
                    [](float v) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.masterVolume = v / 100.0f;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });
                if (volSlider) {
                    volSlider->isInt = true;
                    volSlider->formatter = [](float v) -> StringW {
                        int iv = static_cast<int>(std::round(v));
                        return iv <= 0 ? "Off" : (std::to_string(iv) + " %");
                    };
                }
                gVoiceMasterVolSlider = volSlider;
                fixSettingRow(volSlider, tabAudio, kRowH, kRowW);
                addWidgetHoverHint(volSlider, "Overall playback volume of other voice peers");

                gVoiceCleanupToggle = BSML::Lite::CreateToggle(tabAudio, "Noise and echo reduction", cfg.voiceCleanup, [](bool v) {
                    if (gVoiceUpdatingUi) return;
                    auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                    c.voiceCleanup = v;
                    xc::quest::VoiceBridge::instance().saveConfig(c);
                });
                fixSettingRow(gVoiceCleanupToggle.ptr(), tabAudio, kRowH, kRowW);
                addWidgetHoverHint(gVoiceCleanupToggle.ptr(), "Reduce background noise and other callers leaking into your microphone");

                auto* gainSlider = BSML::Lite::CreateSliderSetting(
                    tabAudio, "Mic gain", 10.0f, std::round(cfg.micGain * 100.0f), 20.0f, 300.0f, 0.25f,
                    [](float v) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.micGain = v / 100.0f;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });
                if (gainSlider) {
                    gainSlider->isInt = true;
                    gainSlider->formatter = [](float v) -> StringW {
                        return std::to_string(static_cast<int>(std::round(v))) + " %";
                    };
                }
                gVoiceMicGainSlider = gainSlider;
                fixSettingRow(gainSlider, tabAudio, kRowH, kRowW);
                addWidgetHoverHint(gainSlider, "Microphone boost applied before voice activity detection");

                auto* vadSlider = BSML::Lite::CreateSliderSetting(
                    tabAudio, "Noise gate", 2.0f, std::round(cfg.vadThreshold * kVoiceVadScale), 0.0f, 100.0f, 0.25f,
                    [](float v) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.vadThreshold = v / kVoiceVadScale;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                        refreshActiveViews();
                    });
                if (vadSlider) {
                    vadSlider->isInt = true;
                    vadSlider->formatter = [](float v) -> StringW {
                        int iv = static_cast<int>(std::round(v));
                        if (iv <= 0) return "Always on";
                        std::ostringstream oss;
                        oss << std::fixed << std::setprecision(1) << (static_cast<float>(iv) / 10.0f) << " %";
                        return oss.str();
                    };
                }
                gVoiceVadSlider = vadSlider;
                fixSettingRow(vadSlider, tabAudio, kRowH, kRowW);
                addWidgetHoverHint(vadSlider, "Voice activation threshold (0 = always transmit, 20 = default noise gate)");

                gVoiceStartMutedToggle = BSML::Lite::CreateToggle(tabAudio, "Start muted", cfg.startMuted, [](bool v) {
                    if (gVoiceUpdatingUi) return;
                    auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                    c.startMuted = v;
                    xc::quest::VoiceBridge::instance().saveConfig(c);
                });
                fixSettingRow(gVoiceStartMutedToggle.ptr(), tabAudio, kRowH, kRowW);
                addWidgetHoverHint(gVoiceStartMutedToggle.ptr(), "Start Beat Saber with your microphone muted");
            }

            // --- Tab 2: HUD ---
            if (auto* tabHud = gVoiceTabHud.isAlive() ? gVoiceTabHud->get_transform().ptr() : nullptr) {
                gVoiceShowHudToggle = BSML::Lite::CreateToggle(tabHud, "HUD indicator", cfg.showHudIndicator, [](bool v) {
                    if (gVoiceUpdatingUi) return;
                    auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                    c.showHudIndicator = v;
                    xc::quest::VoiceBridge::instance().saveConfig(c);
                });
                fixSettingRow(gVoiceShowHudToggle.ptr(), tabHud, kRowH, kRowW);
                addWidgetHoverHint(gVoiceShowHudToggle.ptr(),
                                   "Show the head-locked microphone icon in your field of view (menu and gameplay)");

                auto* opSlider = BSML::Lite::CreateSliderSetting(
                    tabHud, "HUD opacity", 5.0f, std::round(cfg.hudOpacity * 100.0f), 10.0f, 100.0f, 0.25f,
                    [](float v) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.hudOpacity = v / 100.0f;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });
                if (opSlider) {
                    opSlider->isInt = true;
                    opSlider->formatter = [](float v) -> StringW {
                        int iv = static_cast<int>(std::round(v));
                        return iv <= 0 ? "Off" : (std::to_string(iv) + " %");
                    };
                }
                gVoiceHudOpacitySlider = opSlider;
                fixSettingRow(opSlider, tabHud, kRowH, kRowW);
                addWidgetHoverHint(opSlider, "Maximum opacity of the microphone HUD icon");

                gVoiceHudXSlider = BSML::Lite::CreateSliderSetting(
                    tabHud, "HUD offset X", 0.02f, cfg.hudOffsetCamX, 0.0f, 1.0f, 0.25f,
                    [](float v) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.hudOffsetCamX = v;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });
                fixSettingRow(gVoiceHudXSlider.ptr(), tabHud, kRowH, kRowW);
                addWidgetHoverHint(gVoiceHudXSlider.ptr(), "Horizontal visor position (0.00 left to 1.00 right, default 0.68)");

                gVoiceHudYSlider = BSML::Lite::CreateSliderSetting(
                    tabHud, "HUD offset Y", 0.02f, cfg.hudOffsetCamY, 0.0f, 1.0f, 0.25f,
                    [](float v) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.hudOffsetCamY = v;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });
                fixSettingRow(gVoiceHudYSlider.ptr(), tabHud, kRowH, kRowW);
                addWidgetHoverHint(gVoiceHudYSlider.ptr(), "Vertical visor position (0.00 bottom to 1.00 top, default 0.30)");

                gVoiceHudZSlider = BSML::Lite::CreateSliderSetting(
                    tabHud, "HUD offset Z", 0.05f, cfg.hudOffsetCamZ, 0.30f, 1.20f, 0.25f,
                    [](float v) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.hudOffsetCamZ = v;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });
                fixSettingRow(gVoiceHudZSlider.ptr(), tabHud, kRowH, kRowW);
                addWidgetHoverHint(gVoiceHudZSlider.ptr(), "Distance in front of your eyes in meters (default 0.50)");

                auto* resetBtn = BSML::Lite::CreateUIButton(tabHud, "Reset HUD position", UnityEngine::Vector2(0.0f, 0.0f), UnityEngine::Vector2(46.0f, 7.0f), []() {
                    auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                    c.hudOpacity = xc::voice::VoiceConfig::kDefaultHudOpacity;
                    c.hudOffsetCamX = xc::voice::VoiceConfig::kDefaultHudOffsetCamX;
                    c.hudOffsetCamY = xc::voice::VoiceConfig::kDefaultHudOffsetCamY;
                    c.hudOffsetCamZ = xc::voice::VoiceConfig::kDefaultHudOffsetCamZ;
                    xc::quest::VoiceBridge::instance().saveConfig(c);
                    syncVoiceSettingsWidgets();
                    refreshActiveViews();
                });
                fixSettingRow(resetBtn, tabHud, 7.0f, 46.0f);
                addWidgetHoverHint(resetBtn, "Reset HUD opacity and visor offsets back to defaults");
            }

            // --- Tab 3: Server ---
            if (auto* tabServer = gVoiceTabServer.isAlive() ? gVoiceTabServer->get_transform().ptr() : nullptr) {
                auto parts = splitServerUrl(cfg.serverUrl);
                static std::array<std::string_view, 2> kProtoOpts{"https", "http"};
                gVoiceProtoDd = BSML::Lite::CreateDropdown(tabServer, "Protocol", parts.protocol, kProtoOpts, [](StringW val) {
                    if (gVoiceUpdatingUi) return;
                    auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                    auto p = splitServerUrl(c.serverUrl);
                    p.protocol = static_cast<std::string>(val);
                    applyServerUrlEverywhere(combineServerUrl(p));
                });
                fixSettingRow(gVoiceProtoDd.ptr(), tabServer, kRowH, kRowW);
                addWidgetHoverHint(gVoiceProtoDd.ptr(), "HTTP or HTTPS for the XC server connection");

                gVoiceHostInput = createLabeledStringSetting(tabServer, "Server host", "domain or IP", parts.host, kRowH, kRowW, [](StringW val) {
                    if (gVoiceUpdatingUi) return;
                    auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                    auto p = splitServerUrl(c.serverUrl);
                    p.host = static_cast<std::string>(val);
                    applyServerUrlEverywhere(combineServerUrl(p));
                });
                fixSettingRow(gVoiceHostInput.ptr(), tabServer, kRowH, kRowW);
                addWidgetHoverHint(gVoiceHostInput.ptr(), "XC server domain or IP (e.g. xcbsmp.xcrafttm.dev)");

                gVoicePortInput = createLabeledStringSetting(tabServer, "Port", "default", parts.port, kRowH, kRowW, [](StringW val) {
                    if (gVoiceUpdatingUi) return;
                    auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                    auto p = splitServerUrl(c.serverUrl);
                    p.port = static_cast<std::string>(val);
                    applyServerUrlEverywhere(combineServerUrl(p));
                });
                fixSettingRow(gVoicePortInput.ptr(), tabServer, kRowH, kRowW);
                addWidgetHoverHint(gVoicePortInput.ptr(), "XC server port (e.g. 5180; leave empty for default 80 / 443)");

                auto* reconnectBtn = BSML::Lite::CreateUIButton(tabServer, "Reconnect", UnityEngine::Vector2(0.0f, 0.0f), UnityEngine::Vector2(46.0f, 7.0f), []() {
                    xc::quest::VoiceBridge::instance().reconnect();
                    refreshActiveViews();
                });
                fixSettingRow(reconnectBtn, tabServer, 7.0f, 46.0f);
                addWidgetHoverHint(reconnectBtn, "Reconnect to the voice server");
            }
        } else if (gVoiceTabBar.isAlive()) {
            gVoiceTabSyncing = true;
            gVoiceTabBar->SelectCellWithNumber(gVoiceActiveTab);
            gVoiceTabSyncing = false;
        }
        syncVoiceSettingsWidgets();
        RefreshStatus();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcVoiceSettingsViewController::DidActivate exception: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcVoiceSettingsViewController::DidDeactivate(bool, bool) {
    xc::quest::VoiceBridge::instance().setHudPreviewActive(false);
}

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
        if (gVoiceDetailLine.isAlive()) {
            // One fixed line: who is in the channel, or (alone / offline) how the microphone is activated.
            if (!snap.inChannel || snap.peers.empty()) {
                gVoiceDetailLine->set_text(buildVoiceActivationHint(cfg));
            } else {
                std::string p = "In channel: ";
                for (std::size_t i = 0; i < snap.peers.size(); ++i) {
                    if (i > 0) p += ", ";
                    if (snap.peers[i].isSpeaking) p += "<color=#55FF99>";
                    p += escapeTmpRichText(snap.peers[i].displayName);
                    if (snap.peers[i].isMuted) p += " [Muted]";
                    if (snap.peers[i].isSpeaking) p += "</color>";
                }
                gVoiceDetailLine->set_text(p);
            }
        }
        if (gVoiceMuteToggle.isAlive()) {
            gVoiceUpdatingUi = true;
            gVoiceMuteToggle->set_Value(snap.isMuted);
            gVoiceUpdatingUi = false;
        }
        if (gVoicePermBtnObj.isAlive()) {
            bool needPerm = snap.micPermissionDenied || !xc::quest::VoiceBridge::instance().hasMicPermission();
            setActive(gVoicePermBtnObj.ptr(), needPerm);
        }
        refreshVoiceVisibility(cfg);
    } catch (...) {
        xc::quest::ui::gVoiceUpdatingUi = false;
    }
}

// ============================================================================
// XcMpSettingsViewController (1:1 PC MultiplayerSettingsView.bsml, tabbed!)
// ============================================================================

void XCQuestUI::XcMpSettingsViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation) {
            auto parser = parseBsml(kMpSettingsBsml, this->get_transform(), nullptr, 0.56f);
            gMpSettingsHeading = findTagged(parser, "mpset-heading");
            gMpSettingsRestText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "mpset-rest-status");
            gMpSettingsEnetText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "mpset-enet-status");
            gMpTabContent = findTagged(parser, "mpset-tab-content");
            gMpTabGeneral = findTagged(parser, "mpset-tab-general");
            gMpTabGameplay = findTagged(parser, "mpset-tab-gameplay");
            gMpTabServer = findTagged(parser, "mpset-tab-server");

            if (auto* tabBar = findTagged(parser, "mpset-tab-bar")) {
                static std::array<std::string_view, 3> kMpTabs{"General", "Gameplay", "Server"};
                gMpTabBar = createStyledTabBar(
                    tabBar->get_transform().ptr(), std::span<std::string_view>(kMpTabs),
                    kSettingsPageWidth, kSettingsTabBarHeight, gMpActiveTab,
                    [](int idx) {
                        if (gMpTabSyncing || idx < 0 || idx > 2 || gMpActiveTab == idx) return;
                        gMpActiveTab = idx;
                        applyMpActiveTab();
                    });
            }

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

            auto coreCfg = xc::core::Runtime::instance().configSnapshot();
            auto mpCfg = xc::quest::MultiplayerBridge::instance().configSnapshot();
            auto parts = splitServerUrl(coreCfg.serverUrl);
            constexpr float kRowH = kSettingsRowHeight;
            constexpr float kRowW = kSettingsRowWidth;

            // --- Tab 0: General ---
            if (auto* tabGeneral = gMpTabGeneral.isAlive() ? gMpTabGeneral->get_transform().ptr() : nullptr) {
                gMpCompactToggle = BSML::Lite::CreateToggle(tabGeneral, "Compact menus", mpCfg.compactMenus, [](bool v) {
                    if (gMpSettingsUpdatingUi) return;
                    auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                    c.compactMenus = v;
                    xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    if (gFlow.isAlive()) updateMenuLayout(gFlow.ptr(), gCurrentPage, v);
                });
                fixSettingRow(gMpCompactToggle.ptr(), tabGeneral, kRowH, kRowW);
                addWidgetHoverHint(gMpCompactToggle.ptr(), "Make multiplayer menus smaller, closer and lower");

                gMpOnlineBtnToggle = BSML::Lite::CreateToggle(tabGeneral, "Online button", mpCfg.replaceOnlineButton, [](bool v) {
                    if (gMpSettingsUpdatingUi) return;
                    auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                    c.replaceOnlineButton = v;
                    xc::quest::MultiplayerBridge::instance().saveConfig(c);
                });
                fixSettingRow(gMpOnlineBtnToggle.ptr(), tabGeneral, kRowH, kRowW);
                addWidgetHoverHint(gMpOnlineBtnToggle.ptr(), "The main menu \"Online\" button opens XC Multiplayer");

                auto* musicSlider = BSML::Lite::CreateSliderSetting(
                    tabGeneral, "Lobby music", 10.0f, std::round(mpCfg.lobbyMusicVolume * 100.0f), 0.0f, 100.0f, 0.25f,
                    [](float v) {
                        if (gMpSettingsUpdatingUi) return;
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        c.lobbyMusicVolume = std::clamp(v / 100.0f, 0.0f, 1.0f);
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    });
                if (musicSlider) {
                    musicSlider->isInt = true;
                    musicSlider->formatter = [](float v) -> StringW {
                        int iv = static_cast<int>(std::round(v));
                        return iv <= 0 ? "Off" : (std::to_string(iv) + " %");
                    };
                }
                gMpLobbyMusicSlider = musicSlider;
                fixSettingRow(musicSlider, tabGeneral, kRowH, kRowW);
                addWidgetHoverHint(musicSlider, "Volume of the running song while you wait in the lobby (0 = off)");
            }

            // --- Tab 1: Gameplay ---
            if (auto* tabGameplay = gMpTabGameplay.isAlive() ? gMpTabGameplay->get_transform().ptr() : nullptr) {
                gMpShowAvatarsToggle = BSML::Lite::CreateToggle(tabGameplay, "Show players", mpCfg.showAvatars, [](bool v) {
                    if (gMpSettingsUpdatingUi) return;
                    auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                    c.showAvatars = v;
                    xc::quest::MultiplayerBridge::instance().saveConfig(c);
                });
                fixSettingRow(gMpShowAvatarsToggle.ptr(), tabGameplay, kRowH, kRowW);
                addWidgetHoverHint(gMpShowAvatarsToggle.ptr(), "Show the other players as avatars in lobby and level");

                gMpShowNotesToggle = BSML::Lite::CreateToggle(tabGameplay, "Others' notes", mpCfg.showOtherPlayersNotes, [](bool v) {
                    if (gMpSettingsUpdatingUi) return;
                    auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                    c.showOtherPlayersNotes = v;
                    xc::quest::MultiplayerBridge::instance().saveConfig(c);
                });
                fixSettingRow(gMpShowNotesToggle.ptr(), tabGameplay, kRowH, kRowW);
                addWidgetHoverHint(gMpShowNotesToggle.ptr(),
                                   "Lanes of the other players light up in note colours on their hits and red on misses");

                static std::array<std::string_view, 5> kLiveRankingOpts = kLiveRankingLabels;
                gMpLiveRankingDd = BSML::Lite::CreateDropdown(
                    tabGameplay, "Live ranking", liveRankingLabel(mpCfg.liveRankingPosition), kLiveRankingOpts,
                    [](StringW val) {
                        if (gMpSettingsUpdatingUi) return;
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        c.liveRankingPosition = liveRankingFromLabel(static_cast<std::string>(val));
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    });
                fixSettingRow(gMpLiveRankingDd.ptr(), tabGameplay, kRowH, kRowW);
                addWidgetHoverHint(gMpLiveRankingDd.ptr(), "Where the live ranking floats during a round");

                static std::array<std::string_view, 4> kSpecViewOpts = kSpectateViewLabels;
                gMpSpectateViewDd = BSML::Lite::CreateDropdown(
                    tabGameplay, "Spectate view", spectateViewLabel(mpCfg.spectateView), kSpecViewOpts,
                    [](StringW val) {
                        if (gMpSettingsUpdatingUi) return;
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
                    });
                fixSettingRow(gMpSpectateViewDd.ptr(), tabGameplay, kRowH, kRowW);
                addWidgetHoverHint(gMpSpectateViewDd.ptr(),
                                   "Spectator position relative to the watched player (Right, Left, Back, POV)");

                gMpHideSpecAvatarsToggle = BSML::Lite::CreateToggle(tabGameplay, "Hide spectate avatars", mpCfg.hideSpectateAvatars, [](bool v) {
                    if (gMpSettingsUpdatingUi) return;
                    auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                    c.hideSpectateAvatars = v;
                    xc::quest::MultiplayerBridge::instance().saveConfig(c);
                });
                fixSettingRow(gMpHideSpecAvatarsToggle.ptr(), tabGameplay, kRowH, kRowW);
                addWidgetHoverHint(gMpHideSpecAvatarsToggle.ptr(), "Hide multiplayer avatars while spectating a round");
            }

            // --- Tab 2: Server (Protocol/Host/Port above REST & ENet probes) ---
            auto* serverFieldsGo = findTagged(parser, "mpset-tab-server-fields");
            if (auto* tabServer = serverFieldsGo ? serverFieldsGo->get_transform().ptr()
                                                 : (gMpTabServer.isAlive() ? gMpTabServer->get_transform().ptr() : nullptr)) {
                static std::array<std::string_view, 2> kProtoOpts{"https", "http"};
                gMpProtoDd = BSML::Lite::CreateDropdown(tabServer, "Protocol", parts.protocol, kProtoOpts, [](StringW val) {
                    if (gMpSettingsUpdatingUi) return;
                    auto p = splitServerUrl(xc::core::Runtime::instance().configSnapshot().serverUrl);
                    p.protocol = static_cast<std::string>(val);
                    applyServerUrlEverywhere(combineServerUrl(p));
                });
                fixSettingRow(gMpProtoDd.ptr(), tabServer, kRowH, kRowW);
                addWidgetHoverHint(gMpProtoDd.ptr(), "HTTP or HTTPS for the XC server connection");

                gMpHostInput = createLabeledStringSetting(tabServer, "Server host", "domain or IP", parts.host, kRowH, kRowW, [](StringW val) {
                    if (gMpSettingsUpdatingUi) return;
                    auto p = splitServerUrl(xc::core::Runtime::instance().configSnapshot().serverUrl);
                    p.host = static_cast<std::string>(val);
                    applyServerUrlEverywhere(combineServerUrl(p));
                });
                fixSettingRow(gMpHostInput.ptr(), tabServer, kRowH, kRowW);
                addWidgetHoverHint(gMpHostInput.ptr(), "XC server domain or IP (e.g. xcbsmp.xcrafttm.dev)");

                gMpPortInput = createLabeledStringSetting(tabServer, "Port", "default", parts.port, kRowH, kRowW, [](StringW val) {
                    if (gMpSettingsUpdatingUi) return;
                    auto p = splitServerUrl(xc::core::Runtime::instance().configSnapshot().serverUrl);
                    p.port = static_cast<std::string>(val);
                    applyServerUrlEverywhere(combineServerUrl(p));
                });
                fixSettingRow(gMpPortInput.ptr(), tabServer, kRowH, kRowW);
                addWidgetHoverHint(gMpPortInput.ptr(), "XC server port (e.g. 5180; leave empty for default 80 / 443)");
            }
        } else if (gMpTabBar.isAlive()) {
            gMpTabSyncing = true;
            gMpTabBar->SelectCellWithNumber(gMpActiveTab);
            gMpTabSyncing = false;
        }
        // The main screen already names the page in Beat Saber's title bar; side screens have no title bar.
        if (gMpSettingsHeading.isAlive()) {
            gMpSettingsHeading->SetActive(gCurrentPage != XcPage::MpSettings);
        }
        applyMpActiveTab();
        syncMpSettingsWidgets();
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
