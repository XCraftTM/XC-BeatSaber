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
#include "GlobalNamespace/FadeInOutController.hpp"
#include "GlobalNamespace/GameScenesManager.hpp"
#include "GlobalNamespace/GameServerBrowserViewController.hpp"
#include "GlobalNamespace/GameServerLobbyFlowCoordinator.hpp"
#include "GlobalNamespace/GameplaySetupViewController.hpp"
#include "GlobalNamespace/JoinQuickPlayViewController.hpp"
#include "GlobalNamespace/LevelSearchViewController.hpp"
#include "GlobalNamespace/LevelSelectionFlowCoordinator.hpp"
#include "GlobalNamespace/LevelSelectionNavigationController.hpp"
#include "GlobalNamespace/LobbySetupViewController.hpp"
#include "GlobalNamespace/MainFlowCoordinator.hpp"
#include "GlobalNamespace/MenuEnvironmentManager.hpp"
#include "GlobalNamespace/MenuShockwave.hpp"
#include "GlobalNamespace/MenuTransitionsHelper.hpp"
#include "GlobalNamespace/MultiplayerModeSelectionFlowCoordinator.hpp"
#include "GlobalNamespace/MultiplayerModeSelectionViewController.hpp"
#include "GlobalNamespace/MultiplayerModeSettings.hpp"
#include "GlobalNamespace/MultiplayerResultsViewController.hpp"
#include "GlobalNamespace/PlatformLeaderboardViewController.hpp"
#include "GlobalNamespace/PlayerData.hpp"
#include "GlobalNamespace/PlayerDataModel.hpp"
#include "GlobalNamespace/PlayerSettingsPanelController.hpp"
#include "GlobalNamespace/PlayerSpecificSettings.hpp"
#include "GlobalNamespace/QuickPlaySetupData.hpp"
#include "GlobalNamespace/QuickPlaySongPacksDropdown.hpp"
#include "GlobalNamespace/SearchFilterParamsViewController.hpp"
#include "GlobalNamespace/SelectLevelCategoryViewController.hpp"
#include "GlobalNamespace/SelectModifiersViewController.hpp"
#include "GlobalNamespace/ServerCodeEntryViewController.hpp"
#include "GlobalNamespace/ServerPlayerListViewController.hpp"
#include "GlobalNamespace/SimpleDialogPromptViewController.hpp"
#include "GlobalNamespace/SoloFreePlayFlowCoordinator.hpp"
#include "GlobalNamespace/SongPreviewPlayer.hpp"
#ifdef XC_BS_1_45_3
#include "GlobalNamespace/GameplayAdditionalInformation.hpp"
#include "GlobalNamespace/PlaymodeOptions.hpp"
#include "GlobalNamespace/TutorialScenesTransitionSetupData.hpp"
#else
#include "GlobalNamespace/TutorialScenesTransitionSetupDataSO.hpp"
#endif
#include "HMUI/CurvedCanvasSettings.hpp"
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
#include "System/Collections/Generic/HashSet_1.hpp"
#include "System/Collections/Generic/IEnumerable_1.hpp"
#include "System/Collections/Generic/IEnumerator_1.hpp"
#include "System/Nullable_1.hpp"
#include "TMPro/TextMeshProUGUI.hpp"
#include "UnityEngine/Canvas.hpp"
#include "UnityEngine/CanvasGroup.hpp"
#include "UnityEngine/CanvasRenderer.hpp"
#include "UnityEngine/Resources.hpp"
#include "UnityEngine/SceneManagement/Scene.hpp"
#include "UnityEngine/UI/Button.hpp"
#include "UnityEngine/UI/CanvasScaler.hpp"
#include "UnityEngine/UI/LayoutRebuilder.hpp"
#include "UnityEngine/UI/RectMask2D.hpp"
#include "UnityEngine/UI/Toggle.hpp"
#include "VRUIControls/VRInputModule.hpp"
#include "Zenject/DiContainer.hpp"
#include "quest/bs_compat.hpp"
#include "bsml/shared/BSML-Lite.hpp"
#include "bsml/shared/BSML/Components/ModalView.hpp"
#include "bsml/shared/BSML/FloatingScreen/FloatingScreen.hpp"
#include "bsml/shared/BSML/MainThreadScheduler.hpp"
#include "bsml/shared/Helpers/creation.hpp"
#include "bsml/shared/Helpers/getters.hpp"
#include "custom-types/shared/delegate.hpp"
#include "songcore/shared/SongCore.hpp"
#include "songcore/shared/SongLoader/RuntimeSongLoader.hpp"

#include "quest/multiplayer_bridge.hpp"
#include "quest/server_health.hpp"
#include "quest/ui/bsml_helpers.hpp"
#include "quest/ui/xc_native_browser.hpp"
#include "quest/ui/xc_native_lobby.hpp"
#include "quest/ui/xc_native_results.hpp"
#include "quest/ui/xc_ui_kit.hpp"
#include "quest/voice_bridge.hpp"
#include "xc/core/runtime.hpp"

DEFINE_TYPE(XCQuestUI, XcLevelSelectionFlowCoordinator);
DEFINE_TYPE(XCQuestUI, XcModuleListViewController);
DEFINE_TYPE(XCQuestUI, XcVoiceSettingsViewController);
DEFINE_TYPE(XCQuestUI, XcMpSettingsViewController);
DEFINE_TYPE(XCQuestUI, XcModeSelectionViewController);
DEFINE_TYPE(XCQuestUI, XcConnectingViewController);
DEFINE_TYPE(XCQuestUI, XcBlankViewController);
DEFINE_TYPE(XCQuestUI, XcScoreboardPreviewViewController);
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
SafePtrUnity<XCQuestUI::XcModeSelectionViewController> gModeSelectionVc;
SafePtrUnity<XCQuestUI::XcServerBrowserViewController> gServerBrowserVc;
SafePtrUnity<XCQuestUI::XcRoomSettingsViewController> gRoomSettingsVc;
SafePtrUnity<XCQuestUI::XcLobbyCenterViewController> gLobbyCenterVc;
SafePtrUnity<XCQuestUI::XcPlayerListViewController> gPlayerListVc;
SafePtrUnity<XCQuestUI::XcResultsViewController> gResultsVc;
SafePtrUnity<XCQuestUI::XcConnectingViewController> gConnectingVc;
SafePtrUnity<XCQuestUI::XcBlankViewController> gBlankVc;
SafePtrUnity<XCQuestUI::XcScoreboardPreviewViewController> gScoreboardPreviewVc;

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

// --- Mode Selection (XC.UI) cached widgets ---
SafePtrUnity<UnityEngine::RectTransform> gModeSelectRoot;
std::shared_ptr<XcServerHealthStripHandle> gModeSelectHealth;
enum class PendingModeModal { None, QuickPlay, JoinCode };
PendingModeModal gPendingModeModal = PendingModeModal::None;
bool gLastSoloModsInit = false;
xc::protocol::ModifierFlags gLastSoloModFlags = xc::protocol::ModifierFlags::None;
xc::protocol::SongSpeed gLastSoloModSpeed = xc::protocol::SongSpeed::Normal;

// --- Hub ViewController (XC.UI) cached widgets ---
SafePtrUnity<UnityEngine::RectTransform> gHubRoot;
SafePtrUnity<HMUI::CurvedTextMeshPro> gHubMpStatus;
SafePtrUnity<HMUI::CurvedTextMeshPro> gHubVoiceStatus;
SafePtrUnity<HMUI::CurvedTextMeshPro> gHubFooter;
std::shared_ptr<XcButtonHandle> gHubMpOpenBtn;
std::shared_ptr<XcToggleHandle> gHubMpToggle;
std::shared_ptr<XcToggleHandle> gHubVoiceToggle;
std::shared_ptr<XcChoiceHandle> gHubThemeChoice;
std::shared_ptr<XcBadgeHandle> gHubCountBadge;
std::shared_ptr<XcServerHealthStripHandle> gHubHealth;
bool gHubSyncing = false;

// --- Connecting ViewController (XC.UI) cached widgets ---
SafePtrUnity<UnityEngine::RectTransform> gConnectingRoot;

// --- Voice Settings (XC.UI) cached widgets ---
SafePtrUnity<UnityEngine::RectTransform> gVoiceRoot;
SafePtrUnity<HMUI::CurvedTextMeshPro> gVoiceStatusLine;
SafePtrUnity<HMUI::CurvedTextMeshPro> gVoiceDetailLine;
std::shared_ptr<XcServerHealthStripHandle> gVoiceHealth;
std::shared_ptr<XcButtonHandle> gVoiceQuickMuteBtn;
std::shared_ptr<XcButtonHandle> gVoicePermBtn;
std::shared_ptr<XcSegmentedTabsHandle> gVoiceTabBar;
std::array<std::shared_ptr<XcScrollAreaHandle>, 4> gVoiceTabScrolls;
int gVoiceActiveTab = 0;
bool gVoiceTabSyncing = false;
std::shared_ptr<XcChoiceHandle> gVoiceModeChoice;
std::shared_ptr<XcTextInputHandle> gVoiceCodeInput;
std::shared_ptr<XcChoiceHandle> gVoiceActivationChoice;
std::shared_ptr<XcChoiceHandle> gVoiceControllerChoice;
std::shared_ptr<XcChoiceHandle> gVoiceKeybindChoice;
std::shared_ptr<XcToggleHandle> gVoiceStartMutedToggle;
std::shared_ptr<XcToggleHandle> gVoiceCleanupToggle;
std::shared_ptr<XcSliderHandle> gVoiceMasterVolSlider;
std::shared_ptr<XcSliderHandle> gVoiceMicGainSlider;
std::shared_ptr<XcSliderHandle> gVoiceVadSlider;
std::shared_ptr<XcToggleHandle> gVoiceShowHudToggle;
std::shared_ptr<XcSliderHandle> gVoiceHudOpacitySlider;
std::shared_ptr<XcSliderHandle> gVoiceHudXSlider;
std::shared_ptr<XcSliderHandle> gVoiceHudYSlider;
std::shared_ptr<XcSliderHandle> gVoiceHudZSlider;
std::shared_ptr<XcToggleHandle> gVoiceSyncServerToggle;
std::shared_ptr<XcChoiceHandle> gVoiceProtoChoice;
std::shared_ptr<XcTextInputHandle> gVoiceHostInput;
std::shared_ptr<XcTextInputHandle> gVoicePortInput;
SafePtrUnity<HMUI::CurvedTextMeshPro> gVoiceSyncHintText;
bool gVoiceUpdatingUi = false;

// --- MP Settings (XC.UI) cached widgets ---
SafePtrUnity<UnityEngine::RectTransform> gMpSettingsRoot;
XcScreenSide gMpSettingsBuiltSide = XcScreenSide::Center;
SafePtrUnity<HMUI::CurvedTextMeshPro> gMpSettingsRestText;
SafePtrUnity<HMUI::CurvedTextMeshPro> gMpSettingsEnetText;
SafePtrUnity<HMUI::CurvedTextMeshPro> gMpVoiceSyncInfoText;
std::shared_ptr<XcServerHealthStripHandle> gMpHealth;
std::shared_ptr<XcSegmentedTabsHandle> gMpTabBar;
std::array<std::shared_ptr<XcScrollAreaHandle>, 4> gMpTabScrolls;
int gMpActiveTab = 0;
bool gMpTabSyncing = false;
bool gMpSettingsActive = false;
bool gMpShowScoreboardPreview = false;
SafePtrUnity<UnityEngine::GameObject> gMpScoreboardPreviewRoot;
SafePtrUnity<HMUI::CurvedTextMeshPro> gMpScoreboardPreviewText;
std::shared_ptr<XcButtonHandle> gMpSoloPreviewBtn;

// --- Solo Environment Scoreboard Preview state (1:1 PC XcScoreboardPreviewFlowCoordinator) ---
XcPage gScoreboardPreviewReturnPage = XcPage::MpHome;
int gScoreboardPreviewDock = 0;  // 0 = Left, 1 = Bottom, 2 = Right
bool gScoreboardShowHudGuides = true;
bool gSoloPreviewActive = false;
bool gSoloPreviewTransitioned = false;
bool gSoloPreviewExiting = false;
bool gSoloPreviewDisabledShockwave = false;
bool gSoloPreviewDisabledVrInput = false;
std::array<SafePtrUnity<UnityEngine::GameObject>, 3> gSoloHudGuideRoots;
SafePtrUnity<UnityEngine::RectTransform> gScoreboardEditorRoot;
std::shared_ptr<XcSegmentedTabsHandle> gScoreboardDockTabs;
std::shared_ptr<XcChoiceHandle> gScoreboardPresetChoice;
std::shared_ptr<XcSliderHandle> gScoreboardOffsetXSlider;
std::shared_ptr<XcSliderHandle> gScoreboardOffsetYSlider;
std::shared_ptr<XcSliderHandle> gScoreboardOffsetZSlider;
std::shared_ptr<XcSliderHandle> gScoreboardTiltSlider;
std::shared_ptr<XcSliderHandle> gScoreboardScaleSlider;
std::shared_ptr<XcToggleHandle> gScoreboardHudGuidesToggle;
bool gScoreboardEditorUpdatingUi = false;
SafePtr<System::Action_1<Zenject::DiContainer*>> gSoloPushFinishDel;
SafePtr<System::Action_1<Zenject::DiContainer*>> gSoloPopFinishDel;
std::shared_ptr<XcToggleHandle> gMpCompactToggle;
std::shared_ptr<XcToggleHandle> gMpOnlineBtnToggle;
std::shared_ptr<XcToggleHandle> gMpShowAvatarsToggle;
std::shared_ptr<XcToggleHandle> gMpShowNotesToggle;
std::shared_ptr<XcSliderHandle> gMpLobbyMusicSlider;
std::shared_ptr<XcChoiceHandle> gMpArenaChoice;
std::shared_ptr<XcChoiceHandle> gMpLiveRankingChoice;
std::shared_ptr<XcSliderHandle> gMpScoreOffsetXSlider;
std::shared_ptr<XcSliderHandle> gMpScoreOffsetYSlider;
std::shared_ptr<XcSliderHandle> gMpScoreOffsetZSlider;
std::shared_ptr<XcSliderHandle> gMpScoreTiltSlider;
std::shared_ptr<XcSliderHandle> gMpScoreScaleSlider;
std::shared_ptr<XcToggleHandle> gMpScorePreviewToggle;
std::shared_ptr<XcChoiceHandle> gMpSpectateViewChoice;
std::shared_ptr<XcToggleHandle> gMpHideSpecAvatarsToggle;
std::shared_ptr<XcSliderHandle> gMpReplayDelaySlider;
std::shared_ptr<XcSliderHandle> gMpJumpInBufferSlider;
std::shared_ptr<XcChoiceHandle> gMpProtoChoice;
std::shared_ptr<XcTextInputHandle> gMpHostInput;
std::shared_ptr<XcTextInputHandle> gMpPortInput;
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

// Same labels and order as LiveRankingPlacement.PresetLabels on PC.
constexpr std::array<std::string_view, 15> kLiveRankingLabels{
    "Far left", "Left", "Right", "Far right", "Top",
    "Top left", "Top right", "Bottom left", "Bottom right",
    "Below combo", "Below multiplier",
    "Floor", "Floor left", "Floor right", "Hidden"};
constexpr std::array<xc::multiplayer::LiveRankingPosition, 15> kLiveRankingValues{
    xc::multiplayer::LiveRankingPosition::FarLeft,
    xc::multiplayer::LiveRankingPosition::Left,
    xc::multiplayer::LiveRankingPosition::Right,
    xc::multiplayer::LiveRankingPosition::FarRight,
    xc::multiplayer::LiveRankingPosition::Top,
    xc::multiplayer::LiveRankingPosition::TopLeft,
    xc::multiplayer::LiveRankingPosition::TopRight,
    xc::multiplayer::LiveRankingPosition::BottomLeft,
    xc::multiplayer::LiveRankingPosition::BottomRight,
    xc::multiplayer::LiveRankingPosition::BelowCombo,
    xc::multiplayer::LiveRankingPosition::BelowMultiplier,
    xc::multiplayer::LiveRankingPosition::Floor,
    xc::multiplayer::LiveRankingPosition::FloorLeft,
    xc::multiplayer::LiveRankingPosition::FloorRight,
    xc::multiplayer::LiveRankingPosition::Off,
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
        for (int i = 0; i < 4; ++i) {
            if (gVoiceTabScrolls[static_cast<size_t>(i)] && gVoiceTabScrolls[static_cast<size_t>(i)]->go.isAlive()) {
                bool on = (i == gVoiceActiveTab);
                gVoiceTabScrolls[static_cast<size_t>(i)]->go->SetActive(on);
                if (on) gVoiceTabScrolls[static_cast<size_t>(i)]->refreshLayout();
            }
        }
    } catch (...) {
    }
}

UnityEngine::GameObject* createOccludedWorldCanvas(const char* objName,
                                                   UnityEngine::Vector2 size,
                                                   UnityEngine::Vector3 pos,
                                                   UnityEngine::Quaternion rot) noexcept {
    auto* go = UnityEngine::GameObject::New_ctor(StringW(objName));
    if (!go) return nullptr;
    go->set_layer(5);  // UI
    auto* rt = go->AddComponent<UnityEngine::RectTransform*>();
    rt->set_sizeDelta(size);
    rt->set_localPosition(pos);
    rt->set_localRotation(rot);
    rt->set_localScale(UnityEngine::Vector3(0.02f, 0.02f, 0.02f));

    if (auto* canvas = go->AddComponent<UnityEngine::Canvas*>()) {
        canvas->set_renderMode(UnityEngine::RenderMode::WorldSpace);
        canvas->set_scaleFactor(1.0f);
        canvas->set_referencePixelsPerUnit(10.0f);
        canvas->set_overrideSorting(true);
        canvas->set_sortingOrder(-500);
    }
    go->AddComponent<UnityEngine::CanvasRenderer*>();
    if (auto* scaler = go->AddComponent<UnityEngine::UI::CanvasScaler*>()) {
        scaler->set_referencePixelsPerUnit(10.0f);
        scaler->set_dynamicPixelsPerUnit(3.44f);
    }
    if (auto* curved = go->AddComponent<HMUI::CurvedCanvasSettings*>()) {
        curved->SetRadius(0.0f);
    }
    if (auto* group = go->AddComponent<UnityEngine::CanvasGroup*>()) {
        group->set_blocksRaycasts(false);
        group->set_interactable(false);
    }
    return go;
}

void destroySoloHudGuides() noexcept {
    try {
        for (auto& g : gSoloHudGuideRoots) {
            if (g.isAlive()) {
                UnityEngine::Object::Destroy(g.ptr());
            }
            g = nullptr;
        }
    } catch (...) {
    }
}

void rebuildSoloHudGuides() noexcept {
    destroySoloHudGuides();
    if (!gSoloPreviewActive || !gScoreboardShowHudGuides || gSoloPreviewExiting) return;
    try {
        struct GuideSpec {
            const char* name;
            UnityEngine::Vector3 pos;
            UnityEngine::Vector3 euler;
            UnityEngine::Vector2 size;
            const char* text;
        };
        const std::array<GuideSpec, 3> specs = {{
            {"XC_HudGuide_Combo", {-2.45f, 1.80f, 4.10f}, {0.0f, -22.0f, 0.0f}, {36.0f, 20.0f},
             "<color=#7E94A888><size=75%>COMBO</size>\n<b>42</b></color>"},
            {"XC_HudGuide_Multiplier", {2.45f, 1.80f, 4.10f}, {0.0f, 22.0f, 0.0f}, {44.0f, 22.0f},
             "<color=#7E94A888><size=75%>MULTIPLIER / SCORE</size>\n<b>8x</b>  482,910</color>"},
            {"XC_HudGuide_Energy", {0.00f, 0.30f, 4.10f}, {12.0f, 0.0f, 0.0f}, {68.0f, 10.0f},
             "<color=#7E94A877><size=70%>----------  ENERGY  ----------</size></color>"},
        }};
        for (size_t i = 0; i < specs.size(); ++i) {
            const auto& s = specs[i];
            auto* root = createOccludedWorldCanvas(s.name, s.size, s.pos, UnityEngine::Quaternion::Euler(s.euler));
            if (!root) continue;
            auto* txt = BSML::Lite::CreateText(
                root->get_transform(), s.text, TMPro::FontStyles::Normal, 4.4f,
                UnityEngine::Vector2(0.0f, 0.0f), s.size);
            if (txt) {
                txt->set_alignment(TMPro::TextAlignmentOptions::Center);
                txt->set_enableWordWrapping(false);
                txt->set_raycastTarget(false);
            }
            gSoloHudGuideRoots[i] = root;
        }
    } catch (...) {
    }
}

void destroyMpScoreboardPreview() noexcept {
    try {
        if (gMpScoreboardPreviewRoot.isAlive()) {
            UnityEngine::Object::Destroy(gMpScoreboardPreviewRoot.ptr());
        }
    } catch (...) {
    }
    gMpScoreboardPreviewRoot = nullptr;
    gMpScoreboardPreviewText = nullptr;
}

void updateMpScoreboardPreview() noexcept {
    try {
        auto mpCfg = xc::quest::MultiplayerBridge::instance().configSnapshot();
        const bool shouldShow =
            ((gSoloPreviewActive && !gSoloPreviewExiting) ||
             (gMpSettingsActive && gMpActiveTab == 2 && gMpShowScoreboardPreview)) &&
            mpCfg.liveRankingPosition != xc::multiplayer::LiveRankingPosition::Off;
        if (!shouldShow) {
            destroyMpScoreboardPreview();
            return;
        }
        const auto pose = xc::multiplayer::resolveLiveRankingPose(mpCfg);
        if (!gMpScoreboardPreviewRoot.isAlive()) {
            auto* root = createOccludedWorldCanvas(
                "XC_LiveScoreboardPreview",
                UnityEngine::Vector2(58.0f, 46.0f),
                UnityEngine::Vector3(pose.xM, pose.yM, pose.zM),
                UnityEngine::Quaternion::Euler(pose.pitchDeg, pose.yawDeg, 0.0f));
            if (!root) return;
            auto* txt = BSML::Lite::CreateText(
                root->get_transform(),
                "<color=#00E5FF>XC</color> Live <color=#8892A6>(Preview)</color>\n"
                "1. <color=#00E5FF>You</color>  482910  96.4%  142x\n"
                "2. Player2  461200  94.1%  98x\n"
                "3. Player3  438540  91.8%  64x",
                TMPro::FontStyles::Normal,
                3.8f,
                UnityEngine::Vector2(0.0f, 0.0f),
                UnityEngine::Vector2(58.0f, 46.0f));
            if (txt) {
                txt->set_enableWordWrapping(false);
                txt->set_overflowMode(TMPro::TextOverflowModes::Ellipsis);
                txt->set_raycastTarget(false);
                gMpScoreboardPreviewText = txt;
            }
            gMpScoreboardPreviewRoot = root;
        }
        if (gMpScoreboardPreviewRoot.isAlive()) {
            auto tf = gMpScoreboardPreviewRoot->get_transform();
            tf->set_localPosition(UnityEngine::Vector3(pose.xM, pose.yM, pose.zM));
            tf->set_localRotation(UnityEngine::Quaternion::Euler(pose.pitchDeg, pose.yawDeg, 0.0f));
            const float s = 0.02f * pose.scale;
            tf->set_localScale(UnityEngine::Vector3(s, s, s));
        }
        if (gMpScoreboardPreviewText.isAlive()) {
            gMpScoreboardPreviewText->set_alignment(pose.centered ? TMPro::TextAlignmentOptions::Top
                                                                  : TMPro::TextAlignmentOptions::TopLeft);
        }
    } catch (...) {
    }
}

void syncScoreboardEditorWidgets() noexcept {
    try {
        auto mpCfg = xc::quest::MultiplayerBridge::instance().configSnapshot();
        gScoreboardEditorUpdatingUi = true;
        if (gScoreboardDockTabs) gScoreboardDockTabs->select(gScoreboardPreviewDock, false);
        if (gScoreboardPresetChoice) gScoreboardPresetChoice->setIndex(static_cast<int>(mpCfg.liveRankingPosition), false);
        if (gScoreboardOffsetXSlider) gScoreboardOffsetXSlider->setValue(mpCfg.liveRankingOffsetX, false);
        if (gScoreboardOffsetYSlider) gScoreboardOffsetYSlider->setValue(mpCfg.liveRankingOffsetY, false);
        if (gScoreboardOffsetZSlider) gScoreboardOffsetZSlider->setValue(mpCfg.liveRankingOffsetZ, false);
        if (gScoreboardTiltSlider) gScoreboardTiltSlider->setValue(mpCfg.liveRankingTiltDeg, false);
        if (gScoreboardScaleSlider) gScoreboardScaleSlider->setValue(mpCfg.liveRankingScale, false);
        if (gScoreboardHudGuidesToggle) gScoreboardHudGuidesToggle->setValue(gScoreboardShowHudGuides, false);
        gScoreboardEditorUpdatingUi = false;
    } catch (...) {
        gScoreboardEditorUpdatingUi = false;
    }
}

void applyScoreboardEditorDock(int dock) noexcept {
    gScoreboardPreviewDock = std::clamp(dock, 0, 2);
    if (!gFlow.isAlive() || !gScoreboardPreviewVc.isAlive() || gCurrentPage != XcPage::ScoreboardPreview) return;
    if (gFlow->get_isInTransition()) return;
    auto* vc = static_cast<HMUI::ViewController*>(gScoreboardPreviewVc.ptr());
    gFlow->SetLeftScreenViewController(gScoreboardPreviewDock == 0 ? vc : nullptr, HMUI::ViewController_AnimationType::None);
    gFlow->SetBottomScreenViewController(gScoreboardPreviewDock == 1 ? vc : nullptr, HMUI::ViewController_AnimationType::None);
    gFlow->SetRightScreenViewController(gScoreboardPreviewDock == 2 ? vc : nullptr, HMUI::ViewController_AnimationType::None);
}

void disableNonImportantTutorialChildren(UnityEngine::Transform* root, UnityEngine::Transform* current) noexcept {
    if (!root || !current) return;
    int count = current->get_childCount();
    for (int i = 0; i < count; ++i) {
        auto* child = safePtr(current->GetChild(i));
        if (!child) continue;
        std::string name = static_cast<std::string>(child->get_name());
        if (name == "EventSystem" || name == "ControllerLeft" || name == "ControllerRight") {
            auto* cursor = child;
            while (cursor && cursor != root) {
                cursor->get_gameObject()->SetActive(true);
                cursor = safePtr(cursor->get_parent());
            }
        } else {
            child->get_gameObject()->SetActive(false);
            disableNonImportantTutorialChildren(root, child);
        }
    }
}

void enterSoloScoreboardPreview() noexcept;
void exitSoloScoreboardPreview(bool navigateBack = true) noexcept;

void applyMpActiveTab() noexcept {
    try {
        for (int i = 0; i < 4; ++i) {
            if (gMpTabScrolls[static_cast<size_t>(i)] && gMpTabScrolls[static_cast<size_t>(i)]->go.isAlive()) {
                bool on = (i == gMpActiveTab);
                gMpTabScrolls[static_cast<size_t>(i)]->go->SetActive(on);
                if (on) gMpTabScrolls[static_cast<size_t>(i)]->refreshLayout();
            }
        }
        updateMpScoreboardPreview();
    } catch (...) {
    }
}

void syncVoiceSettingsWidgets() noexcept {
    try {
        auto coreCfg = xc::core::Runtime::instance().configSnapshot();
        auto cfg = xc::quest::VoiceBridge::instance().configSnapshot();
        auto parts = splitServerUrl(coreCfg.syncVoiceServer ? coreCfg.serverUrl : cfg.serverUrl);

        gVoiceUpdatingUi = true;
        if (gVoiceModeChoice) gVoiceModeChoice->setIndex(static_cast<int>(cfg.mode), false);
        if (gVoiceCodeInput) {
            gVoiceCodeInput->setValue(cfg.channelCode);
            gVoiceCodeInput->setInteractable(cfg.mode != xc::voice::VoiceMode::MultiplayerOnly);
        }
        if (gVoiceActivationChoice) gVoiceActivationChoice->setIndex(static_cast<int>(cfg.activationMode), false);
        bool useBind = (cfg.activationMode != xc::voice::VoiceActivationMode::VoiceActivity);
        if (gVoiceControllerChoice) {
            gVoiceControllerChoice->setIndex(static_cast<int>(cfg.keybindController), false);
            gVoiceControllerChoice->setInteractable(useBind);
        }
        if (gVoiceKeybindChoice) {
            int kbIdx = 0;
            if (cfg.keybind == xc::voice::VoiceKeybind::SecondaryButton) kbIdx = 1;
            else if (cfg.keybind == xc::voice::VoiceKeybind::Trigger) kbIdx = 2;
            else if (cfg.keybind == xc::voice::VoiceKeybind::StickPress) kbIdx = 3;
            gVoiceKeybindChoice->setIndex(kbIdx, false);
            gVoiceKeybindChoice->setInteractable(useBind);
        }
        if (gVoiceStartMutedToggle) gVoiceStartMutedToggle->setValue(cfg.startMuted, false);
        if (gVoiceCleanupToggle) gVoiceCleanupToggle->setValue(cfg.voiceCleanup, false);
        if (gVoiceMasterVolSlider) gVoiceMasterVolSlider->setValue(cfg.masterVolume, false);
        if (gVoiceMicGainSlider) gVoiceMicGainSlider->setValue(cfg.micGain, false);
        if (gVoiceVadSlider) gVoiceVadSlider->setValue(cfg.vadThreshold * 100.0f, false);
        if (gVoiceShowHudToggle) gVoiceShowHudToggle->setValue(cfg.showHudIndicator, false);
        if (gVoiceHudOpacitySlider) gVoiceHudOpacitySlider->setValue(cfg.hudOpacity, false);
        if (gVoiceHudXSlider) gVoiceHudXSlider->setValue(cfg.hudOffsetCamX, false);
        if (gVoiceHudYSlider) gVoiceHudYSlider->setValue(cfg.hudOffsetCamY, false);
        if (gVoiceHudZSlider) gVoiceHudZSlider->setValue(cfg.hudOffsetCamZ, false);

        if (gVoiceSyncServerToggle) gVoiceSyncServerToggle->setValue(coreCfg.syncVoiceServer, false);
        bool customServer = !coreCfg.syncVoiceServer;
        if (gVoiceProtoChoice) {
            gVoiceProtoChoice->setIndex(parts.protocol == "http" ? 1 : 0, false);
            gVoiceProtoChoice->setInteractable(customServer);
        }
        if (gVoiceHostInput) {
            gVoiceHostInput->setValue(parts.host);
            gVoiceHostInput->setInteractable(customServer);
        }
        if (gVoicePortInput) {
            gVoicePortInput->setValue(parts.port);
            gVoicePortInput->setInteractable(customServer);
        }
        if (gVoiceSyncHintText.isAlive()) {
            gVoiceSyncHintText->set_text(StringW(coreCfg.syncVoiceServer
                                                     ? "Synced with Multiplayer server (" + coreCfg.serverUrl + ")"
                                                     : "Using custom Voice server (" + cfg.serverUrl + ")"));
        }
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
        page == XcPage::ScoreboardPreview ||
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
        if (gMpCompactToggle) gMpCompactToggle->setValue(mpCfg.compactMenus, false);
        if (gMpOnlineBtnToggle) gMpOnlineBtnToggle->setValue(mpCfg.replaceOnlineButton, false);
        if (gMpShowAvatarsToggle) gMpShowAvatarsToggle->setValue(mpCfg.showAvatars, false);
        if (gMpShowNotesToggle) gMpShowNotesToggle->setValue(mpCfg.showOtherPlayersNotes, false);
        if (gMpLobbyMusicSlider) gMpLobbyMusicSlider->setValue(mpCfg.lobbyMusicVolume, false);
        if (gMpArenaChoice) {
            int arenaIdx = mpCfg.arenaLayout == xc::protocol::PlayerLayout::Lanes ? 1
                           : (mpCfg.arenaLayout == xc::protocol::PlayerLayout::Gallery ? 2 : 0);
            gMpArenaChoice->setIndex(arenaIdx, false);
        }
        if (gMpLiveRankingChoice) gMpLiveRankingChoice->setIndex(static_cast<int>(mpCfg.liveRankingPosition), false);
        if (gMpScoreOffsetXSlider) gMpScoreOffsetXSlider->setValue(mpCfg.liveRankingOffsetX, false);
        if (gMpScoreOffsetYSlider) gMpScoreOffsetYSlider->setValue(mpCfg.liveRankingOffsetY, false);
        if (gMpScoreOffsetZSlider) gMpScoreOffsetZSlider->setValue(mpCfg.liveRankingOffsetZ, false);
        if (gMpScoreTiltSlider) gMpScoreTiltSlider->setValue(mpCfg.liveRankingTiltDeg, false);
        if (gMpScoreScaleSlider) gMpScoreScaleSlider->setValue(mpCfg.liveRankingScale, false);
        if (gMpScorePreviewToggle) gMpScorePreviewToggle->setValue(gMpShowScoreboardPreview, false);
        if (gMpSoloPreviewBtn) {
            const bool inRoom = xc::quest::MultiplayerBridge::instance().roomSnapshot().inRoom;
            gMpSoloPreviewBtn->setInteractable(!inRoom);
            gMpSoloPreviewBtn->setText(inRoom ? "Leave Room" : "Open Preview");
        }
        if (gMpSpectateViewChoice) gMpSpectateViewChoice->setIndex(static_cast<int>(mpCfg.spectateView), false);
        if (gMpHideSpecAvatarsToggle) gMpHideSpecAvatarsToggle->setValue(mpCfg.hideSpectateAvatars, false);
        if (gMpReplayDelaySlider) gMpReplayDelaySlider->setValue(mpCfg.replayDelaySec, false);
        if (gMpJumpInBufferSlider) gMpJumpInBufferSlider->setValue(mpCfg.jumpInLoadBufferSec, false);
        if (gMpProtoChoice) gMpProtoChoice->setIndex(parts.protocol == "http" ? 1 : 0, false);
        if (gMpHostInput) gMpHostInput->setValue(parts.host);
        if (gMpPortInput) gMpPortInput->setValue(parts.port);
        if (gMpVoiceSyncInfoText.isAlive()) {
            gMpVoiceSyncInfoText->set_text(StringW(coreCfg.syncVoiceServer
                                                       ? "Voice Chat shares this server automatically."
                                                       : "Voice Chat is using its own custom server."));
        }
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
        if (!gModeSelectionVc.isAlive()) gModeSelectionVc = BSML::Helpers::CreateViewController<XCQuestUI::XcModeSelectionViewController*>();
        if (!gServerBrowserVc.isAlive()) gServerBrowserVc = BSML::Helpers::CreateViewController<XCQuestUI::XcServerBrowserViewController*>();
        if (!gRoomSettingsVc.isAlive()) gRoomSettingsVc = BSML::Helpers::CreateViewController<XCQuestUI::XcRoomSettingsViewController*>();
        if (!gLobbyCenterVc.isAlive()) gLobbyCenterVc = BSML::Helpers::CreateViewController<XCQuestUI::XcLobbyCenterViewController*>();
        if (!gPlayerListVc.isAlive()) gPlayerListVc = BSML::Helpers::CreateViewController<XCQuestUI::XcPlayerListViewController*>();
        if (!gResultsVc.isAlive()) gResultsVc = BSML::Helpers::CreateViewController<XCQuestUI::XcResultsViewController*>();
        if (!gConnectingVc.isAlive()) gConnectingVc = BSML::Helpers::CreateViewController<XCQuestUI::XcConnectingViewController*>();
        if (!gBlankVc.isAlive()) gBlankVc = BSML::Helpers::CreateViewController<XCQuestUI::XcBlankViewController*>();
        if (!gScoreboardPreviewVc.isAlive()) gScoreboardPreviewVc = BSML::Helpers::CreateViewController<XCQuestUI::XcScoreboardPreviewViewController*>();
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
        HMUI::ViewController* bottom = nullptr;
        std::string title = "XC";

        auto snap = MultiplayerBridge::instance().roomSnapshot();
        syncRoomCodeVisibilityOnRoomChange(snap);
        const bool useNativeLobby = false;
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
                center = gModeSelectionVc.isAlive() ? static_cast<HMUI::ViewController*>(gModeSelectionVc.ptr())
                                                    : (gServerBrowserVc.isAlive() ? static_cast<HMUI::ViewController*>(gServerBrowserVc.ptr()) : nullptr);
                left = gMpSettingsVc.isAlive() ? gMpSettingsVc.ptr() : nullptr;
                right = nullptr;
                break;
            case XcPage::MpQuickPlay:
                title = "<color=#00E5FF>XC</color> Multiplayer";
                gPendingModeModal = PendingModeModal::QuickPlay;
                center = gModeSelectionVc.isAlive() ? static_cast<HMUI::ViewController*>(gModeSelectionVc.ptr()) : nullptr;
                left = gMpSettingsVc.isAlive() ? gMpSettingsVc.ptr() : nullptr;
                right = nullptr;
                break;
            case XcPage::MpConnecting:
                title = "<color=#00E5FF>XC</color> Multiplayer";
                center = gConnectingVc.isAlive() ? static_cast<HMUI::ViewController*>(gConnectingVc.ptr()) : nullptr;
                left = nullptr;
                right = nullptr;
                break;
            case XcPage::MpCodeEntry:
                title = "<color=#00E5FF>XC</color> Multiplayer";
                gPendingModeModal = PendingModeModal::JoinCode;
                center = gModeSelectionVc.isAlive() ? static_cast<HMUI::ViewController*>(gModeSelectionVc.ptr()) : nullptr;
                left = gMpSettingsVc.isAlive() ? gMpSettingsVc.ptr() : nullptr;
                break;
            case XcPage::MpBrowser:
                title = "Server Browser";
                center = gServerBrowserVc.isAlive() ? gServerBrowserVc.ptr() : nullptr;
                left = nullptr;
                right = nullptr;
                break;
            case XcPage::MpLobby:
                title = buildLobbyTitle(snap);
                center = gLobbyCenterVc.isAlive() ? gLobbyCenterVc.ptr() : nullptr;
                left = gNativeGameplaySetup.isAlive()
                           ? static_cast<HMUI::ViewController*>(gNativeGameplaySetup.ptr())
                           : nullptr;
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
            case XcPage::ScoreboardPreview: {
                title = "Scoreboard Placement";
                center = gBlankVc.isAlive() ? gBlankVc.ptr() : nullptr;
                auto* ed = gScoreboardPreviewVc.isAlive() ? static_cast<HMUI::ViewController*>(gScoreboardPreviewVc.ptr()) : nullptr;
                left = (gScoreboardPreviewDock == 0) ? ed : nullptr;
                bottom = (gScoreboardPreviewDock == 1) ? ed : nullptr;
                right = (gScoreboardPreviewDock == 2) ? ed : nullptr;
                break;
            }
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
            if (gNativeGameplaySetup.isAlive()) {
                // Mount Beat Saber's native Solo Left Screen (Modifiers, Environments, Colors, Player Options) — 1:1 PC parity!
                gNativeGameplaySetup->Setup(
                    true, true, true, false,
                    GlobalNamespace::PlayerSettingsPanelController_PlayerSettingsPanelLayout::Singleplayer);
                if (auto* gm = gNativeGameplaySetup->get_gameplayModifiers()) {
                    auto [fl, sp] = fromGameModifiers(gm);
                    gLastSoloModFlags = fl;
                    gLastSoloModSpeed = sp;
                    gLastSoloModsInit = true;
                }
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
            flow->ProvideInitialViewControllers(center, left, right, bottom, nullptr);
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
            flow->_providedBottomScreenViewController = bottom;
            flow->_providedTopScreenViewController = nullptr;
        } else {
            // Detach any side screen that holds the incoming center VC first, then replace the center
            // screen BEFORE assigning side screens so a VC (e.g. gMpSettingsVc moving from Center -> Left)
            // is NEVER reparented to a side screen while still active as currentTop!
            auto* curLeft = safePtr(flow->_leftScreenViewController);
            auto* curRight = safePtr(flow->_rightScreenViewController);
            auto* curBottom = safePtr(flow->_bottomScreenViewController);
            if (curLeft == center) {
                flow->SetLeftScreenViewController(nullptr, HMUI::ViewController_AnimationType::None);
            }
            if (curRight == center) {
                flow->SetRightScreenViewController(nullptr, HMUI::ViewController_AnimationType::None);
            }
            if (curBottom == center) {
                flow->SetBottomScreenViewController(nullptr, HMUI::ViewController_AnimationType::None);
            }
            if (currentTop != center) {
                flow->ReplaceTopViewController(center, nullptr, HMUI::ViewController_AnimationType::None,
                                               HMUI::ViewController_AnimationDirection::Horizontal);
            }
            flow->SetLeftScreenViewController(left, HMUI::ViewController_AnimationType::None);
            flow->SetRightScreenViewController(right, HMUI::ViewController_AnimationType::None);
            flow->SetBottomScreenViewController(bottom, HMUI::ViewController_AnimationType::None);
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

template <typename T>
T* findFirstOfType() noexcept {
    try {
        auto all = UnityEngine::Resources::FindObjectsOfTypeAll<T*>();
        if (!all) return nullptr;
        for (int i = 0; i < all.size(); ++i) {
            if (auto* item = all[i]; item && item->m_CachedPtr.m_value) return item;
        }
    } catch (...) {
    }
    return nullptr;
}

void enterSoloScoreboardPreview() noexcept {
    try {
        if (gSoloPreviewActive || gSoloPreviewExiting || !gFlow.isAlive() || !gFlowActive) return;
        if (MultiplayerBridge::instance().roomSnapshot().inRoom) return;

        gScoreboardPreviewReturnPage = gCurrentPage;
        gScoreboardPreviewDock = 0;
        gSoloPreviewActive = true;
        gSoloPreviewExiting = false;

        navigateTo(XcPage::ScoreboardPreview);
        updateMpScoreboardPreview();
        rebuildSoloHudGuides();

        auto* gsm = findFirstOfType<GlobalNamespace::GameScenesManager>();
#ifdef XC_BS_1_45_3
        auto* mainFlow = BSML::Helpers::GetMainFlowCoordinator();
        auto* mth = mainFlow ? mainFlow->_menuTransitionsHelper : nullptr;
#else
        auto* mth = findFirstOfType<GlobalNamespace::MenuTransitionsHelper>();
#endif
        auto* mem = findFirstOfType<GlobalNamespace::MenuEnvironmentManager>();
        auto* pdm = findFirstOfType<GlobalNamespace::PlayerDataModel>();
        if (!gsm || !mth || !mem || !pdm || !pdm->playerData || !pdm->playerData->playerSpecificSettings) {
            UiLog.warn("Solo stage preview scene objects missing; continuing in menu space");
            return;
        }
        auto* persistent = gsm->_neverUnloadScenes;
#ifdef XC_BS_1_45_3
        auto* tutorialSetup = mth->_tutorialScenesTransitionSetupData;
#else
        auto* tutorialSetup = safePtr(mth->_tutorialScenesTransitionSetupData);
#endif
        if (!persistent || !tutorialSetup) {
            UiLog.warn("Solo stage preview tutorial setup missing; continuing in menu space");
            return;
        }

        persistent->Add(StringW("MenuCore"));
#ifdef XC_BS_1_45_3
        auto* addInfo = GlobalNamespace::GameplayAdditionalInformation::New_ctor(
            StringW(""), false, false, GlobalNamespace::PlaymodeOptions::Default, StringW(""), false, StringW(""), false);
        tutorialSetup->Init(pdm->playerData->playerSpecificSettings, addInfo);
#else
        tutorialSetup->Init(pdm->playerData->playerSpecificSettings);
#endif
        gSoloPreviewTransitioned = true;
        mem->ShowEnvironmentType(GlobalNamespace::MenuEnvironmentManager_MenuEnvironmentType::None);

        gSoloPushFinishDel = custom_types::MakeDelegate<System::Action_1<Zenject::DiContainer*>*>(
            std::function<void(Zenject::DiContainer*)>([](Zenject::DiContainer*) {
                try {
                    gSoloPushFinishDel = nullptr;
                    if (gSoloPreviewExiting) return;
                    if (auto* memNow = findFirstOfType<GlobalNamespace::MenuEnvironmentManager>()) {
                        if (auto* tf = safePtr(memNow->get_transform())) {
                            if (auto* root = safePtr(tf->get_root())) {
                                root->get_gameObject()->SetActive(true);
                            }
                        }
                    }
                    if (auto* shock = findFirstOfType<GlobalNamespace::MenuShockwave>()) {
                        if (shock->get_gameObject()->get_activeSelf()) {
                            shock->get_gameObject()->SetActive(false);
                            gSoloPreviewDisabledShockwave = true;
                        }
                    }
                    if (auto* spp = findFirstOfType<GlobalNamespace::SongPreviewPlayer>()) {
                        spp->CrossfadeToDefault();
                    }
                    if (auto* tutGo = safePtr(UnityEngine::GameObject::Find("TutorialGameplay"))) {
                        if (auto* tutTf = safePtr(tutGo->get_transform())) {
                            disableNonImportantTutorialChildren(tutTf, tutTf);
                        }
                    }
                    if (auto* vrIn = findFirstOfType<VRUIControls::VRInputModule>()) {
                        if (vrIn->get_gameObject()->get_activeSelf()) {
                            vrIn->get_gameObject()->SetActive(false);
                            gSoloPreviewDisabledVrInput = true;
                        }
                    }
                    updateMpScoreboardPreview();
                    rebuildSoloHudGuides();
                    UiLog.info("Entered Solo stage preview environment for live scoreboard placement.");
                } catch (const std::exception& e) {
                    UiLog.warn("Solo stage preview push callback failed: {}", e.what());
                } catch (...) {
                }
            }));

        gsm->PushScenes(tutorialSetup, 0.25f, nullptr, gSoloPushFinishDel.ptr());
    } catch (const std::exception& e) {
        UiLog.warn("enterSoloScoreboardPreview failed: {}", e.what());
        gSoloPreviewTransitioned = false;
    } catch (...) {
        gSoloPreviewTransitioned = false;
    }
}

void exitSoloScoreboardPreview(bool navigateBack) noexcept {
    try {
        if (!gSoloPreviewActive && !gSoloPreviewTransitioned) return;
        if (gSoloPreviewExiting) return;
        gSoloPreviewExiting = true;
        gSoloPreviewActive = false;

        destroyMpScoreboardPreview();
        destroySoloHudGuides();

        if (gSoloPreviewDisabledVrInput) {
            if (auto* vrIn = findFirstOfType<VRUIControls::VRInputModule>()) {
                vrIn->get_gameObject()->SetActive(true);
            }
            gSoloPreviewDisabledVrInput = false;
        }
        if (gSoloPreviewDisabledShockwave) {
            if (auto* shock = findFirstOfType<GlobalNamespace::MenuShockwave>()) {
                shock->get_gameObject()->SetActive(true);
            }
            gSoloPreviewDisabledShockwave = false;
        }

        const XcPage returnPage = gScoreboardPreviewReturnPage;
        if (!gSoloPreviewTransitioned) {
            gSoloPreviewExiting = false;
            if (navigateBack && gFlow.isAlive() && gFlowActive) {
                navigateTo(returnPage);
                syncMpSettingsWidgets();
            }
            return;
        }

        gSoloPreviewTransitioned = false;
        auto* gsm = findFirstOfType<GlobalNamespace::GameScenesManager>();
        if (!gsm) {
            if (auto* mem = findFirstOfType<GlobalNamespace::MenuEnvironmentManager>()) {
                mem->ShowEnvironmentType(GlobalNamespace::MenuEnvironmentManager_MenuEnvironmentType::Default);
            }
            gSoloPreviewExiting = false;
            if (navigateBack && gFlow.isAlive() && gFlowActive) {
                navigateTo(returnPage);
                syncMpSettingsWidgets();
            }
            return;
        }

        gSoloPopFinishDel = custom_types::MakeDelegate<System::Action_1<Zenject::DiContainer*>*>(
            std::function<void(Zenject::DiContainer*)>([navigateBack, returnPage](Zenject::DiContainer*) {
                try {
                    gSoloPopFinishDel = nullptr;
                    if (auto* gsmNow = findFirstOfType<GlobalNamespace::GameScenesManager>()) {
                        if (auto* persistent = gsmNow->_neverUnloadScenes) {
                            persistent->Remove(StringW("MenuCore"));
                        }
                    }
                    if (auto* mem = findFirstOfType<GlobalNamespace::MenuEnvironmentManager>()) {
                        mem->ShowEnvironmentType(GlobalNamespace::MenuEnvironmentManager_MenuEnvironmentType::Default);
                    }
                    if (auto* fade = findFirstOfType<GlobalNamespace::FadeInOutController>()) {
                        fade->FadeIn();
                    }
                    if (auto* spp = findFirstOfType<GlobalNamespace::SongPreviewPlayer>()) {
                        spp->CrossfadeToDefault();
                    }
                } catch (...) {
                }
                gSoloPreviewExiting = false;
                if (navigateBack && gFlow.isAlive() && gFlowActive) {
                    navigateTo(returnPage);
                    syncMpSettingsWidgets();
                }
            }));

        gsm->PopScenes(0.25f, nullptr, gSoloPopFinishDel.ptr());
    } catch (...) {
        gSoloPreviewExiting = false;
        gSoloPreviewTransitioned = false;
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
        // Never call BSML::Helpers::GetMainFlowCoordinator() during initial boot/splash;
        // Quest-BSML crashes inside GetMainFlowCoordinator if GetDiContainer() is not ready yet.
        auto* mainFlow = UnityEngine::Object::FindObjectOfType<GlobalNamespace::MainFlowCoordinator*>();
        if (!mainFlow || !BSML::Helpers::GetDiContainer()) {
            UiLog.warn("presentXcFlow skipped: MainFlowCoordinator / DiContainer not ready yet");
            return;
        }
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
        ServerHealthMonitor::instance().setTargetUrl(url);
        if (xc::core::Runtime::instance().configSnapshot().syncVoiceServer) {
            VoiceBridge::instance().updateServerUrl(url);
        }
        MultiplayerBridge::instance().updateServerUrl(url);
        syncVoiceSettingsWidgets();
        syncMpSettingsWidgets();
        refreshActiveViews();
    } catch (...) {
    }
}

void openXcSettingsFromLobby() noexcept {
    gMpSettingsReturnPage = XcPage::MpLobby;
    navigateTo(XcPage::MpSettings);
}

void openBetterSongSearchOrSelector() noexcept {
    // Open native SongCore selector (which includes SongCore search & BetterSongSearch when installed).
    openNativeSongSelector();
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
        if (gCurrentPage == XcPage::VoiceSettings && gVoiceTabBar && index <= 3) {
            gVoiceActiveTab = index;
            gVoiceTabBar->select(index, false);
            applyVoiceActiveTab();
            return true;
        }
        if ((gCurrentPage == XcPage::MpSettings || gCurrentPage == XcPage::MpHome) && gMpTabBar && index <= 3) {
            gMpActiveTab = index;
            gMpTabBar->select(index, false);
            applyMpActiveTab();
            return true;
        }
    } catch (...) {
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
    tickXcUiKitMainThread();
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
        tickServerBrowserAutoRefresh();
    }
    // Live-sync native Solo Left Screen modifiers into XC Multiplayer (1:1 PC parity)
    if (gCurrentPage == XcPage::MpLobby && gNativeGameplaySetup.isAlive()) {
        try {
            if (auto* gm = gNativeGameplaySetup->get_gameplayModifiers()) {
                auto [flags, speed] = fromGameModifiers(gm);
                if (!gLastSoloModsInit || flags != gLastSoloModFlags || speed != gLastSoloModSpeed) {
                    gLastSoloModsInit = true;
                    gLastSoloModFlags = flags;
                    gLastSoloModSpeed = speed;
                    auto snap = MultiplayerBridge::instance().roomSnapshot();
                    if (snap.inRoom && snap.phase == xc::protocol::RoomPhase::Lobby &&
                        snap.startStage == xc::protocol::StartStage::None) {
                        if (snap.isHost()) {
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
                    }
                }
            }
        } catch (...) {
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
    gModeSelectionVc = nullptr;
    gServerBrowserVc = nullptr;
    gRoomSettingsVc = nullptr;
    gLobbyCenterVc = nullptr;
    gPlayerListVc = nullptr;
    gResultsVc = nullptr;
    gConnectingVc = nullptr;
    gConnectingRoot = nullptr;
    gConnectingTitleText = nullptr;
    gConnectingMessageText = nullptr;
    gConnectingSpinnerObj = nullptr;
    gDisconnectModal = nullptr;
    gDisconnectModalParentVc = nullptr;
    gDisconnectModalTitle = nullptr;
    gDisconnectModalBody = nullptr;
    gDisconnectModalVisible = false;

    gModeSelectRoot = nullptr;
    if (gModeSelectHealth) gModeSelectHealth->unbindLive();
    gModeSelectHealth.reset();
    gPendingModeModal = PendingModeModal::None;
    gLastSoloModsInit = false;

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

    gHubRoot = nullptr;
    gHubMpStatus = nullptr;
    gHubVoiceStatus = nullptr;
    gHubFooter = nullptr;
    gHubMpOpenBtn.reset();
    gHubMpToggle.reset();
    gHubVoiceToggle.reset();
    gHubThemeChoice.reset();
    gHubCountBadge.reset();
    if (gHubHealth) gHubHealth->unbindLive();
    gHubHealth.reset();

    gVoiceRoot = nullptr;
    gVoiceStatusLine = nullptr;
    gVoiceDetailLine = nullptr;
    if (gVoiceHealth) gVoiceHealth->unbindLive();
    gVoiceHealth.reset();
    gVoiceQuickMuteBtn.reset();
    gVoicePermBtn.reset();
    gVoiceTabBar.reset();
    for (auto& s : gVoiceTabScrolls) s.reset();
    gVoiceActiveTab = 0;
    gVoiceTabSyncing = false;
    gVoiceModeChoice.reset();
    gVoiceCodeInput.reset();
    gVoiceActivationChoice.reset();
    gVoiceControllerChoice.reset();
    gVoiceKeybindChoice.reset();
    gVoiceStartMutedToggle.reset();
    gVoiceCleanupToggle.reset();
    gVoiceMasterVolSlider.reset();
    gVoiceMicGainSlider.reset();
    gVoiceVadSlider.reset();
    gVoiceShowHudToggle.reset();
    gVoiceHudOpacitySlider.reset();
    gVoiceHudXSlider.reset();
    gVoiceHudYSlider.reset();
    gVoiceHudZSlider.reset();
    gVoiceSyncServerToggle.reset();
    gVoiceProtoChoice.reset();
    gVoiceHostInput.reset();
    gVoicePortInput.reset();
    gVoiceSyncHintText = nullptr;

    gMpSettingsRoot = nullptr;
    gMpSettingsRestText = nullptr;
    gMpSettingsEnetText = nullptr;
    gMpVoiceSyncInfoText = nullptr;
    if (gMpHealth) gMpHealth->unbindLive();
    gMpHealth.reset();
    gMpTabBar.reset();
    gMpSoloPreviewBtn.reset();
    destroyMpScoreboardPreview();
    destroySoloHudGuides();
    gSoloPreviewActive = false;
    gSoloPreviewTransitioned = false;
    gSoloPreviewExiting = false;
    gSoloPreviewDisabledShockwave = false;
    gSoloPreviewDisabledVrInput = false;
    gSoloPushFinishDel = nullptr;
    gSoloPopFinishDel = nullptr;
    gBlankVc = nullptr;
    gScoreboardPreviewVc = nullptr;
    gScoreboardEditorRoot = nullptr;
    gScoreboardDockTabs.reset();
    gScoreboardPresetChoice.reset();
    gScoreboardOffsetXSlider.reset();
    gScoreboardOffsetYSlider.reset();
    gScoreboardOffsetZSlider.reset();
    gScoreboardTiltSlider.reset();
    gScoreboardScaleSlider.reset();
    gScoreboardHudGuidesToggle.reset();
    gMpSettingsActive = false;
    for (auto& s : gMpTabScrolls) s.reset();
    gMpActiveTab = 0;
    gMpTabSyncing = false;
    gMpCompactToggle.reset();
    gMpOnlineBtnToggle.reset();
    gMpShowAvatarsToggle.reset();
    gMpShowNotesToggle.reset();
    gMpLobbyMusicSlider.reset();
    gMpArenaChoice.reset();
    gMpLiveRankingChoice.reset();
    gMpScoreOffsetXSlider.reset();
    gMpScoreOffsetYSlider.reset();
    gMpScoreOffsetZSlider.reset();
    gMpScoreTiltSlider.reset();
    gMpScoreScaleSlider.reset();
    gMpScorePreviewToggle.reset();
    gMpSpectateViewChoice.reset();
    gMpHideSpecAvatarsToggle.reset();
    gMpReplayDelaySlider.reset();
    gMpJumpInBufferSlider.reset();
    gMpProtoChoice.reset();
    gMpHostInput.reset();
    gMpPortInput.reset();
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
            xc::quest::ui::exitSoloScoreboardPreview(false);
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
                showLobbyLeaveConfirmModal();
                return;
            }
            case XcPage::MpSettings:
                navigateTo(gMpSettingsReturnPage);
                return;
            case XcPage::ScoreboardPreview:
                exitSoloScoreboardPreview(true);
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
// XcModuleListViewController (Glassy XC.UI Hub - 1:1 PC Parity)
// ============================================================================

void XCQuestUI::XcModuleListViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        xc::quest::ServerHealthMonitor::instance().addConsumer();

        if (firstActivation || !gHubRoot.isAlive()) {
            gHubRoot = createViewRoot(this, XcScreenSide::Center, 3.0f, 1.8f, 1.8f);

            // 1. Top Header Bar (1:1 PC ModuleListViewController: Sliders + XC Modules + Active Badge + Theme)
            auto* hdrRow = createHStack(gHubRoot.ptr(), "XcHubHeader", 1.8f, 1, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(hdrRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 6.8f, 6.8f, 0.0f);

            createIcon(hdrRow, XcIconId::Sliders, 4.0f, [](const XcPalette& p) { return p.accentSecondary; });
            createText(hdrRow, "XC Modules", XcTextStyle::Title, TMPro::TextAlignmentOptions::MidlineLeft,
                       [](const XcPalette& p) { return p.textPrimary; }, false, true);
            gHubCountBadge = createBadge(hdrRow, "2 / 2 ACTIVE", XcBadgeVariant::Success, true);
            createSpacer(hdrRow, 1.0f, 0.0f);
            createText(hdrRow, "Theme", XcTextStyle::Caption, TMPro::TextAlignmentOptions::MidlineRight,
                       [](const XcPalette& p) { return p.textMuted; }, false, false);

            std::vector<std::string> themeNames;
            const auto& presets = XcTheme::presets();
            int curThemeIdx = 0;
            std::string savedTheme = xc::core::Runtime::instance().configSnapshot().uiTheme;
            for (int i = 0; i < static_cast<int>(presets.size()); ++i) {
                themeNames.push_back(presets[static_cast<size_t>(i)].name);
                if (presets[static_cast<size_t>(i)].id == savedTheme) curThemeIdx = i;
            }
            gHubThemeChoice = createChoice(hdrRow, themeNames, curThemeIdx, [](int idx) {
                const auto& ps = XcTheme::presets();
                if (idx >= 0 && idx < static_cast<int>(ps.size())) {
                    xc::core::Runtime::instance().setUiTheme(ps[static_cast<size_t>(idx)].id);
                }
            });
            setLayoutSize(gHubThemeChoice->go.ptr(), 38.0f, 38.0f, 0.0f, 5.8f, 5.8f, 0.0f);

            // Module Card 1: XC Multiplayer (matches PC ModuleCard layout)
            auto mpCard = createCard(gHubRoot.ptr(), XcCardVariant::Surface, XcRadius::Md, 3, 2, 0.0f, "HubMpCard");
            setLayoutSize(mpCard.go.ptr(), 0.0f, -1.0f, 1.0f, 15.6f, 15.6f, 0.0f);
            auto* mpRow = createHStack(mpCard.rect.ptr(), "MpRow", 2.2f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(mpRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 11.6f, 11.6f, 0.0f);

            createIcon(mpRow, XcIconId::Crown, 4.6f, [](const XcPalette& p) { return p.accentSecondary; });
            auto* mpInfo = createVStack(mpRow, "MpInfo", 0.4f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, true, false);
            setLayoutSize(mpInfo->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 11.6f, 11.6f, 0.0f);
            auto* mpTitleRow = createHStack(mpInfo, "MpTitleRow", 1.4f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(mpTitleRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 6.2f, 6.2f, 0.0f);
            createText(mpTitleRow, "Multiplayer", XcTextStyle::Subtitle, TMPro::TextAlignmentOptions::MidlineLeft,
                       [](const XcPalette& p) { return p.textPrimary; }, false, true);
            createBadge(mpTitleRow, "v" VERSION, XcBadgeVariant::Neutral, false);
            gHubMpStatus = createText(mpTitleRow, "Ready", XcTextStyle::Caption, TMPro::TextAlignmentOptions::MidlineLeft,
                                      [](const XcPalette& p) { return p.accentSecondary; }, false, false);
            if (gHubMpStatus.isAlive()) setLayoutSize(gHubMpStatus->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 0.0f);
            createText(mpInfo, "Crossplay ENet multiplayer between PC and Meta Quest", XcTextStyle::Caption,
                       TMPro::TextAlignmentOptions::MidlineLeft, [](const XcPalette& p) { return p.textSecondary; }, false, false);

            gHubMpOpenBtn = createButton(mpRow, "Open", XcButtonVariant::Primary, XcButtonSize::Md, XcIconId::Play, []() {
                auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                navigateTo(snap.inRoom ? XcPage::MpLobby : XcPage::MpHome);
            });
            setLayoutSize(gHubMpOpenBtn->go.ptr(), 20.0f, 20.0f, 0.0f, 7.4f, 7.4f, 0.0f);

            auto mpGearBtn = createButton(mpRow, "", XcButtonVariant::Secondary, XcButtonSize::Md, XcIconId::Gear, []() {
                gMpSettingsReturnPage = XcPage::Hub;
                navigateTo(XcPage::MpSettings);
            });
            mpGearBtn->setTooltip("XC Multiplayer & Server settings");
            setLayoutSize(mpGearBtn->go.ptr(), 7.4f, 7.4f, 0.0f, 7.4f, 7.4f, 0.0f);

            gHubMpToggle = createToggle(mpRow, xc::quest::MultiplayerBridge::instance().isEnabled(), [](bool en) {
                if (gHubSyncing) return;
                xc::core::Runtime::instance().setModuleEnabled("XC.Multiplayer", en);
                refreshActiveViews();
            });

            // Module Card 2: XC Voice Chat
            auto vCard = createCard(gHubRoot.ptr(), XcCardVariant::Surface, XcRadius::Md, 3, 2, 0.0f, "HubVoiceCard");
            setLayoutSize(vCard.go.ptr(), 0.0f, -1.0f, 1.0f, 15.6f, 15.6f, 0.0f);
            auto* vRow = createHStack(vCard.rect.ptr(), "VoiceRow", 2.2f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(vRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 11.6f, 11.6f, 0.0f);

            createIcon(vRow, XcIconId::Mic, 4.6f, [](const XcPalette& p) { return p.accentSecondary; });
            auto* vInfo = createVStack(vRow, "VoiceInfo", 0.4f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, true, false);
            setLayoutSize(vInfo->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 11.6f, 11.6f, 0.0f);
            auto* vTitleRow = createHStack(vInfo, "VoiceTitleRow", 1.4f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(vTitleRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 6.2f, 6.2f, 0.0f);
            createText(vTitleRow, "Voice Chat", XcTextStyle::Subtitle, TMPro::TextAlignmentOptions::MidlineLeft,
                       [](const XcPalette& p) { return p.textPrimary; }, false, true);
            createBadge(vTitleRow, "v" VERSION, XcBadgeVariant::Neutral, false);
            gHubVoiceStatus = createText(vTitleRow, "Idle", XcTextStyle::Caption, TMPro::TextAlignmentOptions::MidlineLeft,
                                         [](const XcPalette& p) { return p.accentSecondary; }, false, false);
            if (gHubVoiceStatus.isAlive()) setLayoutSize(gHubVoiceStatus->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 0.0f);
            createText(vInfo, "Standalone Opus voice chat (Lobby Code & Multiplayer)", XcTextStyle::Caption,
                       TMPro::TextAlignmentOptions::MidlineLeft, [](const XcPalette& p) { return p.textSecondary; }, false, false);

            auto vOpenBtn = createButton(vRow, "Settings", XcButtonVariant::Secondary, XcButtonSize::Md, XcIconId::Gear, []() {
                navigateTo(XcPage::VoiceSettings);
            });
            setLayoutSize(vOpenBtn->go.ptr(), 22.0f, 22.0f, 0.0f, 7.4f, 7.4f, 0.0f);

            gHubVoiceToggle = createToggle(vRow, xc::quest::VoiceBridge::instance().isEnabled(), [](bool en) {
                if (gHubSyncing) return;
                xc::core::Runtime::instance().setModuleEnabled("XC.Voice", en);
                refreshActiveViews();
            });

            createSpacer(gHubRoot.ptr(), 0.0f, 1.0f);

            // Footer bar (1:1 PC XcHubFooter: Server + live REST/ENet health strip + version/user)
            auto* footRow = createHStack(gHubRoot.ptr(), "XcHubFooter", 1.6f, 1, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(footRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 6.2f, 6.2f, 0.0f);
            createText(footRow, "Server:", XcTextStyle::Caption, TMPro::TextAlignmentOptions::MidlineLeft,
                       [](const XcPalette& p) { return p.textMuted; }, false, false);
            gHubHealth = createServerHealthStrip(footRow);
            createSpacer(footRow, 1.0f, 0.0f);
            gHubFooter = createText(footRow, "XC v" VERSION " (Quest " XC_GAME_VERSION ")", XcTextStyle::Caption,
                                    TMPro::TextAlignmentOptions::MidlineRight,
                                    [](const XcPalette& p) { return p.textMuted; }, false, false);
        }

        XcErrorPresenter::setActiveHostRoot(gHubRoot.ptr());
        RefreshContent();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcModuleListViewController::DidActivate exception: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcModuleListViewController::DidDeactivate(bool, bool) {
    xc::quest::ServerHealthMonitor::instance().removeConsumer();
}

void XCQuestUI::XcModuleListViewController::RefreshContent() {
    try {
        using namespace xc::quest::ui;
        bool mpOn = xc::quest::MultiplayerBridge::instance().isEnabled();
        bool voiceOn = xc::quest::VoiceBridge::instance().isEnabled();
        int activeCount = (mpOn ? 1 : 0) + (voiceOn ? 1 : 0);
        if (gHubCountBadge) {
            gHubCountBadge->set(std::to_string(activeCount) + " / 2 ACTIVE",
                                activeCount > 0 ? XcBadgeVariant::Success : XcBadgeVariant::Neutral);
        }

        if (gHubMpStatus.isAlive()) {
            gHubMpStatus->set_text(StringW(sanitizeTekoText(xc::quest::MultiplayerBridge::instance().statusSummary())));
        }
        if (gHubVoiceStatus.isAlive()) {
            gHubVoiceStatus->set_text(StringW(sanitizeTekoText(xc::quest::VoiceBridge::instance().statusSummary())));
        }
        if (gHubMpOpenBtn) gHubMpOpenBtn->setInteractable(mpOn);
        gHubSyncing = true;
        if (gHubMpToggle) gHubMpToggle->setValue(mpOn, false);
        if (gHubVoiceToggle) gHubVoiceToggle->setValue(voiceOn, false);
        gHubSyncing = false;

        if (gHubFooter.isAlive()) {
            std::string user = xc::quest::MultiplayerBridge::instance().localUserName();
            gHubFooter->set_text(StringW(sanitizeTekoText("XC v" VERSION " (Quest " XC_GAME_VERSION ") - " + user)));
        }
    } catch (...) {
        xc::quest::ui::gHubSyncing = false;
    }
}

// ============================================================================
// XcModeSelectionViewController (Glassy XC.UI Mode Selection - 1:1 PC Parity)
// ============================================================================

namespace xc::quest::ui {
namespace {

void openQuickPlayModalOnModeSelect() noexcept {
    if (!gModeSelectRoot.isAlive()) return;
    auto modal = createModal(gModeSelectRoot.ptr(), "Quick Play", 78.0f, XcIconId::Play, true);
    if (!modal || !modal->body.isAlive()) return;

    createText(modal->body.ptr(), "Select your preferred difficulty range for Quick Play matchmaking.",
               XcTextStyle::Body, TMPro::TextAlignmentOptions::TopLeft,
               [](const XcPalette& p) { return p.textSecondary; }, true, false);

    auto mpCfg = xc::quest::MultiplayerBridge::instance().configSnapshot();
    struct QpOption {
        const char* label;
        xc::protocol::DifficultyMask mask;
    };
    static constexpr std::array<QpOption, 6> kOpts = {{
        {"All Difficulties", xc::protocol::DifficultyMask::All},
        {"Easy", xc::protocol::DifficultyMask::Easy},
        {"Normal", xc::protocol::DifficultyMask::Normal},
        {"Hard", xc::protocol::DifficultyMask::Hard},
        {"Expert", xc::protocol::DifficultyMask::Expert},
        {"Expert+", xc::protocol::DifficultyMask::ExpertPlus},
    }};

    auto selectedMask = std::make_shared<xc::protocol::DifficultyMask>(
        mpCfg.quickPlayDifficulties == 0
            ? xc::protocol::DifficultyMask::All
            : static_cast<xc::protocol::DifficultyMask>(mpCfg.quickPlayDifficulties));

    std::vector<std::string> labels;
    int initIdx = 0;
    for (int i = 0; i < static_cast<int>(kOpts.size()); ++i) {
        labels.push_back(kOpts[static_cast<size_t>(i)].label);
        if (kOpts[static_cast<size_t>(i)].mask == *selectedMask) initIdx = i;
    }

    auto* row = createSettingRow(modal->body.ptr(), "Difficulty", "Choose which skill tier to matchmake into.");
    createChoice(row, labels, initIdx, [selectedMask](int idx) {
        if (idx >= 0 && idx < static_cast<int>(kOpts.size())) {
            *selectedMask = kOpts[static_cast<size_t>(idx)].mask;
        }
    });

    createSpacer(modal->footer.ptr(), 1.0f, 0.0f);
    std::weak_ptr<XcModalHandle> weak(modal);
    auto cancelBtn = createButton(modal->footer.ptr(), "Cancel", XcButtonVariant::Secondary, XcButtonSize::Md,
                                  XcIconId::None, [weak]() {
                                      if (auto ptr = weak.lock()) ptr->close();
                                  });
    setLayoutSize(cancelBtn->go.ptr(), 22.0f, 22.0f, 0.0f, 7.4f, 7.4f, 0.0f);

    auto startBtn = createButton(modal->footer.ptr(), "Find Match", XcButtonVariant::Primary, XcButtonSize::Md,
                                 XcIconId::Play, [weak, selectedMask]() {
                                     auto cfg = xc::quest::MultiplayerBridge::instance().configSnapshot();
                                     cfg.quickPlayDifficulties = static_cast<uint8_t>(*selectedMask);
                                     xc::quest::MultiplayerBridge::instance().saveConfig(cfg);
                                     if (auto ptr = weak.lock()) ptr->close();
                                     gConnectingActionLabel = "Finding Quick Play match";
                                     xc::quest::MultiplayerBridge::instance().quickPlay(*selectedMask);
                                 });
    setLayoutSize(startBtn->go.ptr(), 26.0f, 26.0f, 0.0f, 7.4f, 7.4f, 0.0f);
}

void openJoinCodeModalOnModeSelect() noexcept {
    if (!gModeSelectRoot.isAlive()) return;
    showKeyboardModal(
        gModeSelectRoot.ptr(),
        "Join with Room Code",
        "",
        "Enter 4-8 character code...",
        [](const std::string& raw) {
            std::string code;
            for (char c : raw) {
                if (!std::isspace(static_cast<unsigned char>(c))) {
                    code.push_back(static_cast<char>(std::toupper(static_cast<unsigned char>(c))));
                }
            }
            if (!code.empty()) {
                gConnectingActionLabel = "Joining room " + code;
                xc::quest::MultiplayerBridge::instance().joinRoom(code);
            }
        },
        true,
        8);
}

void addModeActionCard(UnityEngine::Transform* parent,
                       const std::string& title,
                       const std::string& subtitle,
                       const std::string& buttonLabel,
                       XcIconId icon,
                       XcButtonVariant btnVar,
                       std::function<void()> onClick) noexcept {
    auto card = createCard(parent, XcCardVariant::Surface, XcRadius::Md, 3, 2, 1.2f, "ModeCard");
    setLayoutSize(card.go.ptr(), 0.0f, 0.0f, 1.0f, 23.0f, 23.0f, 0.0f);

    auto* top = createHStack(card.rect.ptr(), "CardTop", 1.5f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
    setLayoutSize(top->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 6.2f, 6.2f, 0.0f);
    createIcon(top, icon, 4.2f, [btnVar](const XcPalette& p) {
        return btnVar == XcButtonVariant::Primary ? p.accentPrimary : p.accentSecondary;
    });
    createText(top, title, XcTextStyle::Subtitle, TMPro::TextAlignmentOptions::MidlineLeft,
               [](const XcPalette& p) { return p.textPrimary; }, false, true);

    auto* desc = createText(card.rect.ptr(), subtitle, XcTextStyle::Caption, TMPro::TextAlignmentOptions::TopLeft,
                            [](const XcPalette& p) { return p.textSecondary; }, true, false);
    if (desc) setLayoutSize(desc->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 6.4f, -1.0f, 1.0f);

    auto btn = createButton(card.rect.ptr(), buttonLabel, btnVar, XcButtonSize::Md, icon, std::move(onClick));
    setLayoutSize(btn->go.ptr(), 0.0f, -1.0f, 1.0f, 6.6f, 6.6f, 0.0f);
}

}  // namespace
}  // namespace xc::quest::ui

void XCQuestUI::XcModeSelectionViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        xc::quest::ServerHealthMonitor::instance().addConsumer();

        if (firstActivation || !gModeSelectRoot.isAlive()) {
            gModeSelectRoot = createViewRoot(this, XcScreenSide::Center, 3.0f, 1.6f, 1.8f);

            // 1. Hero Header Card (1:1 PC XcModeSelectionViewController: Play icon + Title/Server + Health Strip)
            auto hero = createCard(gModeSelectRoot.ptr(), XcCardVariant::Surface, XcRadius::Lg, 4, 2, 0.0f, "ModeHero");
            setLayoutSize(hero.go.ptr(), 0.0f, -1.0f, 1.0f, 14.2f, 14.2f, 0.0f);
            auto* heroRow = createHStack(hero.rect.ptr(), "HeroRow", 2.2f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(heroRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 10.2f, 10.2f, 0.0f);
            createIcon(heroRow, XcIconId::Play, 5.6f, [](const XcPalette& p) { return p.accentSecondary; });

            auto* heroCol = createVStack(heroRow, "HeroCol", 0.3f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, true, false);
            setLayoutSize(heroCol->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 10.2f, 10.2f, 0.0f);
            createText(heroCol, "XC Multiplayer", XcTextStyle::Title, TMPro::TextAlignmentOptions::MidlineLeft,
                       [](const XcPalette& p) { return p.textPrimary; }, false, true);
            std::string serverUrl = xc::core::Runtime::instance().configSnapshot().serverUrl;
            createText(heroCol, "Server: " + (serverUrl.empty() ? std::string("not configured") : serverUrl),
                       XcTextStyle::Caption, TMPro::TextAlignmentOptions::MidlineLeft,
                       [](const XcPalette& p) { return p.textSecondary; }, false, false);

            gModeSelectHealth = createServerHealthStrip(heroRow);

            // 2. 2x2 Action Grid (23.0f cards with generous spacing — zero description/button collision!)
            auto* row1 = createHStack(gModeSelectRoot.ptr(), "ModeRow1", 2.4f, 0, 0, UnityEngine::TextAnchor::MiddleCenter, false, false);
            setLayoutSize(row1->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 23.0f, 23.0f, 0.0f);
            addModeActionCard(row1, "Create Server", "Host a private or public lobby with your saved defaults.",
                              "Create Server", XcIconId::Plus, XcButtonVariant::Primary, []() {
                                  gConnectingActionLabel = "Creating room";
                                  xc::quest::MultiplayerBridge::instance().createRoom();
                              });
            addModeActionCard(row1, "Join via Code", "Enter a friend's room code to jump straight into their lobby.",
                              "Join via Code", XcIconId::Keyboard, XcButtonVariant::Secondary, []() {
                                  openJoinCodeModalOnModeSelect();
                              });

            auto* row2 = createHStack(gModeSelectRoot.ptr(), "ModeRow2", 2.4f, 0, 0, UnityEngine::TextAnchor::MiddleCenter, false, false);
            setLayoutSize(row2->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 23.0f, 23.0f, 0.0f);
            addModeActionCard(row2, "Quick Play", "Matchmake into an open public lobby at your preferred difficulty.",
                              "Quick Play", XcIconId::Play, XcButtonVariant::Secondary, []() {
                                  openQuickPlayModalOnModeSelect();
                              });
            addModeActionCard(row2, "Server Browser", "Browse all currently open public XC rooms and join with one click.",
                              "Server Browser", XcIconId::Search, XcButtonVariant::Secondary, []() {
                                  navigateTo(XcPage::MpBrowser);
                              });

            // 3. Subtle Hint Footer (1:1 PC)
            createText(gModeSelectRoot.ptr(),
                       "Tip: Arena layout, compact menus, and server settings are on the left screen.",
                       XcTextStyle::Caption, TMPro::TextAlignmentOptions::Center,
                       [](const XcPalette& p) { return p.textMuted; }, false, false);
        }

        XcErrorPresenter::setActiveHostRoot(gModeSelectRoot.ptr());
        if (gPendingModeModal == PendingModeModal::QuickPlay) {
            gPendingModeModal = PendingModeModal::None;
            openQuickPlayModalOnModeSelect();
        } else if (gPendingModeModal == PendingModeModal::JoinCode) {
            gPendingModeModal = PendingModeModal::None;
            openJoinCodeModalOnModeSelect();
        }
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcModeSelectionViewController::DidActivate: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcModeSelectionViewController::DidDeactivate(bool, bool) {
    xc::quest::ServerHealthMonitor::instance().removeConsumer();
}

void XCQuestUI::XcModeSelectionViewController::RefreshContent() {}

// ============================================================================
// XcConnectingViewController (Glassy XC.UI Status Card + Cancel)
// ============================================================================

void XCQuestUI::XcConnectingViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation || !gConnectingRoot.isAlive()) {
            gConnectingRoot = createViewRoot(this, XcScreenSide::Center, 4.0f, 4.0f, 2.0f);
            createSpacer(gConnectingRoot.ptr(), 0.0f, 1.0f);

            auto card = createCard(gConnectingRoot.ptr(), XcCardVariant::Elevated, XcRadius::Lg, 5, 4, 2.2f, "ConnectingCard");
            setLayoutSize(card.go.ptr(), 82.0f, 82.0f, 0.0f, -1.0f, -1.0f, 0.0f);

            auto* top = createHStack(card.rect.ptr(), "ConnTop", 1.8f, 0, 0, UnityEngine::TextAnchor::MiddleCenter, false, false);
            createIcon(top, XcIconId::Refresh, 4.4f, [](const XcPalette& p) { return p.accentSecondary; });
            gConnectingTitleText = createText(top, "Connecting...", XcTextStyle::Title, TMPro::TextAlignmentOptions::Center,
                                              [](const XcPalette& p) { return p.textPrimary; }, false, true);

            gConnectingMessageText = createText(card.rect.ptr(), "Contacting XC server...", XcTextStyle::Body,
                                                TMPro::TextAlignmentOptions::Center,
                                                [](const XcPalette& p) { return p.textSecondary; }, true, false);

            auto* btnRow = createHStack(card.rect.ptr(), "BtnRow", 1.5f, 0, 0, UnityEngine::TextAnchor::MiddleCenter, false, false);
            auto cancelBtn = createButton(btnRow, "Cancel", XcButtonVariant::Secondary, XcButtonSize::Md, XcIconId::Close, []() {
                xc::quest::MultiplayerBridge::instance().leaveRoom();
                XcPage back = isDisconnectNoticeHostPage(gConnectingReturnPage) ? gConnectingReturnPage : XcPage::MpHome;
                navigateTo(back);
            });
            setLayoutSize(cancelBtn->go.ptr(), 28.0f, 28.0f, 0.0f, 7.4f, 7.4f, 0.0f);

            createSpacer(gConnectingRoot.ptr(), 0.0f, 1.0f);
        }
        XcErrorPresenter::setActiveHostRoot(gConnectingRoot.ptr());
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

        std::string title = gConnectingActionLabel.empty() ? "Connecting..." : gConnectingActionLabel;
        if (snap.connectionState == xc::multiplayer::ConnectionState::Handshaking) {
            title = "Joining room...";
        }
        if (gConnectingTitleText.isAlive()) {
            gConnectingTitleText->set_text(StringW(sanitizeTekoText(title)));
        }
        if (gConnectingMessageText.isAlive()) {
            std::string msg = !notice.empty() ? notice : ("Connecting to " + cfg.serverUrl + "...");
            gConnectingMessageText->set_text(StringW(sanitizeTekoText(msg)));
        }
    } catch (...) {
    }
}

// ============================================================================
// XcVoiceSettingsViewController (Glassy XC.UI 4 Tabs + Health Strip + Sync)
// ============================================================================

void XCQuestUI::XcVoiceSettingsViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        xc::quest::VoiceBridge::instance().setHudPreviewActive(true);
        xc::quest::ServerHealthMonitor::instance().addConsumer();

        if (firstActivation || !gVoiceRoot.isAlive()) {
            gVoiceRoot = createViewRoot(this, XcScreenSide::Center, 2.5f, 1.5f, 1.5f);

            // 1. Live Status Card (1:1 PC VoiceStatusCard: single horizontal row — zero overlap with tabs!)
            auto banner = createCard(gVoiceRoot.ptr(), XcCardVariant::Surface, XcRadius::Md, 3, 2, 0.0f, "VoiceBanner");
            setLayoutSize(banner.go.ptr(), 0.0f, -1.0f, 1.0f, 14.4f, 14.4f, 0.0f);

            auto* bRow = createHStack(banner.rect.ptr(), "BannerRow", 1.8f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(bRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 10.4f, 10.4f, 0.0f);
            createIcon(bRow, XcIconId::Mic, 4.2f, [](const XcPalette& p) { return p.accentSecondary; });

            auto* statusCol = createVStack(bRow, "StatusCol", 0.3f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, true, false);
            setLayoutSize(statusCol->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 10.4f, 10.4f, 0.0f);
            gVoiceStatusLine = createText(statusCol, "Voice Chat", XcTextStyle::Label, TMPro::TextAlignmentOptions::MidlineLeft,
                                          [](const XcPalette& p) { return p.textPrimary; }, false, true);
            if (gVoiceStatusLine.isAlive()) setLayoutSize(gVoiceStatusLine->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 0.0f);
            gVoiceDetailLine = createText(statusCol, "Idle", XcTextStyle::Caption, TMPro::TextAlignmentOptions::MidlineLeft,
                                          [](const XcPalette& p) { return p.textSecondary; }, false, false);
            if (gVoiceDetailLine.isAlive()) setLayoutSize(gVoiceDetailLine->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 0.0f);

            gVoiceHealth = createServerHealthStrip(bRow);

            gVoicePermBtn = createButton(bRow, "Grant Mic", XcButtonVariant::Danger, XcButtonSize::Sm, XcIconId::Mic, []() {
                xc::quest::VoiceBridge::instance().requestMicPermission();
            });
            setLayoutSize(gVoicePermBtn->go.ptr(), 20.0f, 20.0f, 0.0f, 5.8f, 5.8f, 0.0f);

            gVoiceQuickMuteBtn = createButton(bRow, "Mute", XcButtonVariant::Secondary, XcButtonSize::Sm, XcIconId::Mic, []() {
                xc::quest::VoiceBridge::instance().toggleMute();
                refreshActiveViews();
            });
            setLayoutSize(gVoiceQuickMuteBtn->go.ptr(), 18.0f, 18.0f, 0.0f, 5.8f, 5.8f, 0.0f);

            // 2. 4 Pill Tabs
            gVoiceTabBar = createSegmentedTabs(gVoiceRoot.ptr(), {"General", "Audio", "HUD", "Server"}, gVoiceActiveTab, [](int idx) {
                gVoiceActiveTab = idx;
                applyVoiceActiveTab();
            });

            auto bodyCard = createCard(gVoiceRoot.ptr(), XcCardVariant::Surface, XcRadius::Md, 2, 2, 0.0f, "VoiceTabPanel");
            setLayoutSize(bodyCard.go.ptr(), 0.0f, -1.0f, 1.0f, 14.0f, -1.0f, 1.0f);

            for (int i = 0; i < 4; ++i) {
                gVoiceTabScrolls[static_cast<size_t>(i)] = createScrollArea(bodyCard.rect.ptr(), 48.0f, true, 1.2f, 1, 1);
            }

            // Tab 0: General
            {
                auto* sc = gVoiceTabScrolls[0]->content.ptr();
                gVoiceModeChoice = createChoice(
                    createSettingRow(sc, "Voice Mode", "Choose when Voice Chat automatically joins a voice channel."),
                    {"Auto", "Multiplayer Only", "Lobby Code", "Off"}, 0, [](int idx) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.mode = static_cast<xc::voice::VoiceMode>(std::clamp(idx, 0, 3));
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                        syncVoiceSettingsWidgets();
                    });

                gVoiceCodeInput = createTextInput(
                    createSettingRow(sc, "Lobby Code", "Shared channel code used in Lobby Code or Auto mode."),
                    gVoiceRoot.ptr(), "Enter channel code...", "", "Voice Channel Code",
                    [](const std::string& val) {
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.channelCode = val;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    },
                    true, 16);

                gVoiceActivationChoice = createChoice(
                    createSettingRow(sc, "Activation Mode", "Open microphone (VAD), hold button to speak, or toggle mute."),
                    {"Open Mic", "Push to Talk", "Toggle Mute"}, 0, [](int idx) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.activationMode = static_cast<xc::voice::VoiceActivationMode>(std::clamp(idx, 0, 2));
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                        syncVoiceSettingsWidgets();
                    });

                gVoiceControllerChoice = createChoice(
                    createSettingRow(sc, "Controller Hand", "Which Touch controller triggers Push-to-Talk or Toggle Mute."),
                    {"Either", "Left", "Right"}, 0, [](int idx) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.keybindController = static_cast<xc::voice::VoiceKeybindController>(std::clamp(idx, 0, 2));
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });

                gVoiceKeybindChoice = createChoice(
                    createSettingRow(sc, "Controller Button", "Button bound for Push-to-Talk or Toggle Mute."),
                    {"A / X (Primary)", "B / Y (Secondary)", "Trigger", "Thumbstick"}, 0, [](int idx) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        static constexpr std::array<xc::voice::VoiceKeybind, 4> kMap = {
                            xc::voice::VoiceKeybind::PrimaryButton,
                            xc::voice::VoiceKeybind::SecondaryButton,
                            xc::voice::VoiceKeybind::Trigger,
                            xc::voice::VoiceKeybind::StickPress,
                        };
                        c.keybind = kMap[static_cast<size_t>(std::clamp(idx, 0, 3))];
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });

                gVoiceStartMutedToggle = createToggle(
                    createSettingRow(sc, "Start Muted", "Keep your microphone muted whenever you join a voice channel."),
                    false, [](bool v) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.startMuted = v;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });

                auto* reconSlot = createSettingRow(sc, "Voice Connection", "Restart the voice session if audio feels stuck.");
                auto reconBtn = createButton(reconSlot, "Reconnect", XcButtonVariant::Secondary, XcButtonSize::Sm, XcIconId::Play,
                                             []() { xc::quest::VoiceBridge::instance().reconnect(); });
                setLayoutSize(reconBtn->go.ptr(), 24.0f, 24.0f, 0.0f, 6.0f, 6.0f, 0.0f);
            }

            // Tab 1: Audio
            {
                auto* sc = gVoiceTabScrolls[1]->content.ptr();
                gVoiceCleanupToggle = createToggle(
                    createSettingRow(sc, "Noise & Echo Cleanup", "Suppresses room noise and Beat Saber speaker echo cleanly."),
                    true, [](bool v) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.voiceCleanup = v;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });

                gVoiceMasterVolSlider = createSlider(
                    createSettingRow(sc, "Output Volume", "Overall loudness of other players' voices."),
                    0.0f, 2.0f, 0.1f, 1.0f,
                    [](float v) { return std::to_string(static_cast<int>(std::lround(v * 100.0f))) + "%"; },
                    [](float v) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.masterVolume = v;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });

                gVoiceMicGainSlider = createSlider(
                    createSettingRow(sc, "Mic Gain", "Boost or attenuate your outgoing microphone level."),
                    0.25f, 2.0f, 0.05f, 1.0f,
                    [](float v) { return std::to_string(static_cast<int>(std::lround(v * 100.0f))) + "%"; },
                    [](float v) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.micGain = v;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });

                gVoiceVadSlider = createSlider(
                    createSettingRow(sc, "Voice Gate (VAD)", "Minimum loudness required to transmit in Open Mic mode."),
                    0.0f, 10.0f, 0.2f, 1.0f,
                    [](float v) {
                        if (v <= 0.05f) return std::string("Always On");
                        char buf[16];
                        std::snprintf(buf, sizeof(buf), "%.1f%%", v);
                        return std::string(buf);
                    },
                    [](float v) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.vadThreshold = v / 100.0f;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });
            }

            // Tab 2: HUD
            {
                auto* sc = gVoiceTabScrolls[2]->content.ptr();
                gVoiceShowHudToggle = createToggle(
                    createSettingRow(sc, "Show Helmet HUD", "Display a subtle microphone status icon in your headset view."),
                    true, [](bool v) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.showHudIndicator = v;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });

                gVoiceHudOpacitySlider = createSlider(
                    createSettingRow(sc, "HUD Opacity", "Transparency of the floating microphone status icon."),
                    0.1f, 1.0f, 0.05f, 0.8f,
                    [](float v) { return std::to_string(static_cast<int>(std::lround(v * 100.0f))) + "%"; },
                    [](float v) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.hudOpacity = v;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });

                gVoiceHudXSlider = createSlider(
                    createSettingRow(sc, "Horizontal Offset", "Move the helmet mic icon left or right."),
                    -0.5f, 0.5f, 0.02f, -0.25f,
                    [](float v) { char b[16]; std::snprintf(b, sizeof(b), "%.2f", v); return std::string(b); },
                    [](float v) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.hudOffsetCamX = v;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });

                gVoiceHudYSlider = createSlider(
                    createSettingRow(sc, "Vertical Offset", "Move the helmet mic icon up or down."),
                    -0.5f, 0.5f, 0.02f, -0.18f,
                    [](float v) { char b[16]; std::snprintf(b, sizeof(b), "%.2f", v); return std::string(b); },
                    [](float v) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.hudOffsetCamY = v;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });

                gVoiceHudZSlider = createSlider(
                    createSettingRow(sc, "Distance", "Depth distance of the helmet mic icon in meters."),
                    0.5f, 2.0f, 0.05f, 1.0f,
                    [](float v) { char b[16]; std::snprintf(b, sizeof(b), "%.2fm", v); return std::string(b); },
                    [](float v) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        c.hudOffsetCamZ = v;
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                    });

                auto* resetSlot = createSettingRow(sc, "Reset HUD Position", "Restore default helmet icon placement and opacity.");
                auto resetBtn = createButton(resetSlot, "Reset HUD", XcButtonVariant::Secondary, XcButtonSize::Sm, XcIconId::Refresh,
                                             []() {
                                                 auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                                                 xc::voice::VoiceConfig def;
                                                 c.hudOpacity = def.hudOpacity;
                                                 c.hudOffsetCamX = def.hudOffsetCamX;
                                                 c.hudOffsetCamY = def.hudOffsetCamY;
                                                 c.hudOffsetCamZ = def.hudOffsetCamZ;
                                                 xc::quest::VoiceBridge::instance().saveConfig(c);
                                                 syncVoiceSettingsWidgets();
                                             });
                setLayoutSize(resetBtn->go.ptr(), 24.0f, 24.0f, 0.0f, 6.0f, 6.0f, 0.0f);
            }

            // Tab 3: Server (MP <-> Voice Sync + Custom Override)
            {
                auto* sc = gVoiceTabScrolls[3]->content.ptr();
                gVoiceSyncServerToggle = createToggle(
                    createSettingRow(sc, "Sync with Multiplayer",
                                     "Automatically use the same XC server as Multiplayer (recommended)."),
                    true, [](bool v) {
                        if (gVoiceUpdatingUi) return;
                        xc::core::Runtime::instance().setSyncVoiceServer(v);
                        syncVoiceSettingsWidgets();
                        syncMpSettingsWidgets();
                    });

                gVoiceSyncHintText = createText(sc, "", XcTextStyle::Caption, TMPro::TextAlignmentOptions::MidlineLeft,
                                                [](const XcPalette& p) { return p.accentSecondary; }, true, false);

                gVoiceProtoChoice = createChoice(
                    createSettingRow(sc, "Protocol", "HTTP or HTTPS for a standalone custom Voice server."),
                    {"https", "http"}, 0, [](int idx) {
                        if (gVoiceUpdatingUi) return;
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        auto parts = splitServerUrl(c.serverUrl);
                        parts.protocol = (idx == 1) ? "http" : "https";
                        c.serverUrl = combineServerUrl(parts);
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                        syncVoiceSettingsWidgets();
                    });

                gVoiceHostInput = createTextInput(
                    createSettingRow(sc, "Server Host", "Domain or IP of a custom Voice server (when sync is off)."),
                    gVoiceRoot.ptr(), "xcbsmp.xcrafttm.dev", "", "Voice Server Host",
                    [](const std::string& val) {
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        auto parts = splitServerUrl(c.serverUrl);
                        parts.host = val;
                        c.serverUrl = combineServerUrl(parts);
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                        syncVoiceSettingsWidgets();
                    });

                gVoicePortInput = createTextInput(
                    createSettingRow(sc, "Port", "Optional port number (leave empty for default 80 / 443)."),
                    gVoiceRoot.ptr(), "default", "", "Voice Server Port",
                    [](const std::string& val) {
                        auto c = xc::quest::VoiceBridge::instance().configSnapshot();
                        auto parts = splitServerUrl(c.serverUrl);
                        parts.port = val;
                        c.serverUrl = combineServerUrl(parts);
                        xc::quest::VoiceBridge::instance().saveConfig(c);
                        syncVoiceSettingsWidgets();
                    });
            }
        }

        XcErrorPresenter::setActiveHostRoot(gVoiceRoot.ptr());
        if (gVoiceTabBar) gVoiceTabBar->select(gVoiceActiveTab, false);
        applyVoiceActiveTab();
        syncVoiceSettingsWidgets();
        RefreshStatus();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcVoiceSettingsViewController::DidActivate exception: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcVoiceSettingsViewController::DidDeactivate(bool, bool) {
    xc::quest::VoiceBridge::instance().setHudPreviewActive(false);
    xc::quest::ServerHealthMonitor::instance().removeConsumer();
}

void XCQuestUI::XcVoiceSettingsViewController::RefreshStatus() {
    try {
        using namespace xc::quest::ui;
        auto snap = xc::quest::VoiceBridge::instance().statusSnapshot();
        auto cfg = xc::quest::VoiceBridge::instance().configSnapshot();
        if (gVoiceStatusLine.isAlive()) {
            gVoiceStatusLine->set_text(StringW(sanitizeTekoText(xc::quest::VoiceBridge::instance().statusSummary())));
        }
        if (gVoiceDetailLine.isAlive()) {
            gVoiceDetailLine->set_text(StringW(sanitizeTekoText(buildVoiceActivationHint(cfg))));
        }
        if (gVoicePermBtn && gVoicePermBtn->go.isAlive()) {
            gVoicePermBtn->go->SetActive(snap.micPermissionDenied || !xc::quest::VoiceBridge::instance().hasMicPermission());
        }
        if (gVoiceQuickMuteBtn) {
            gVoiceQuickMuteBtn->setText(snap.isMuted ? "Unmute" : "Mute");
            gVoiceQuickMuteBtn->setIcon(snap.isMuted ? XcIconId::MicOff : XcIconId::Mic);
            gVoiceQuickMuteBtn->setVariant(snap.isMuted ? XcButtonVariant::Danger : XcButtonVariant::Secondary);
        }
    } catch (...) {
    }
}

// ============================================================================
// XcMpSettingsViewController (Glassy XC.UI Left/Center Auto-Adapt + 3 Tabs)
// ============================================================================

void XCQuestUI::XcMpSettingsViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        xc::quest::ServerHealthMonitor::instance().addConsumer();

        XcScreenSide desiredSide = (gCurrentPage == XcPage::MpHome) ? XcScreenSide::Left : XcScreenSide::Center;
        bool needBuild = firstActivation || !gMpSettingsRoot.isAlive() || (gMpSettingsBuiltSide != desiredSide);

        if (needBuild) {
            gMpSettingsBuiltSide = desiredSide;
            gMpSettingsRoot = createViewRoot(this, desiredSide, 2.0f, 1.5f, 1.4f);

            // Heading row (shown on Left side screen where Beat Saber's TopScreen bar doesn't name it, matching PC!)
            if (desiredSide == XcScreenSide::Left) {
                auto* hdrRow = createHStack(gMpSettingsRoot.ptr(), "MpSetHdr", 1.4f, 1, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
                setLayoutSize(hdrRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 6.0f, 6.0f, 0.0f);
                createIcon(hdrRow, XcIconId::Sliders, 3.8f, [](const XcPalette& p) { return p.accentSecondary; });
                createText(hdrRow, "XC Settings", XcTextStyle::Subtitle, TMPro::TextAlignmentOptions::MidlineLeft,
                           [](const XcPalette& p) { return p.textPrimary; }, false, true);
            }

            // 4 Pill Tabs (1:1 PC parity: General | Gameplay | Scoreboard | Server)
            gMpTabBar = createSegmentedTabs(gMpSettingsRoot.ptr(), {"General", "Gameplay", "Scoreboard", "Server"}, gMpActiveTab, [](int idx) {
                gMpActiveTab = idx;
                applyMpActiveTab();
            });

            auto bodyCard = createCard(gMpSettingsRoot.ptr(), XcCardVariant::Surface, XcRadius::Md, 2, 2, 0.0f, "MpTabPanel");
            setLayoutSize(bodyCard.go.ptr(), 0.0f, -1.0f, 1.0f, 16.0f, -1.0f, 1.0f);

            float scrollMaxH = (desiredSide == XcScreenSide::Left) ? 54.0f : 58.0f;
            for (int i = 0; i < 4; ++i) {
                gMpTabScrolls[static_cast<size_t>(i)] = createScrollArea(bodyCard.rect.ptr(), scrollMaxH, true, 1.1f, 1, 1);
            }

            // Tab 0: General (concise 1:1 PC labels & descriptions so side screen fits cleanly!)
            {
                auto* sc = gMpTabScrolls[0]->content.ptr();
                gMpCompactToggle = createToggle(
                    createSettingRow(sc, "Compact menus", "Shrink and move multiplayer screens closer"),
                    false, [](bool v) {
                        if (gMpSettingsUpdatingUi) return;
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        c.compactMenus = v;
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                        if (gFlow.isAlive()) updateMenuLayout(gFlow.ptr(), gCurrentPage, v);
                    });

                gMpOnlineBtnToggle = createToggle(
                    createSettingRow(sc, "Online button", "Open XC Multiplayer from the main menu Online button"),
                    true, [](bool v) {
                        if (gMpSettingsUpdatingUi) return;
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        c.replaceOnlineButton = v;
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    });

                gMpShowAvatarsToggle = createToggle(
                    createSettingRow(sc, "Show players", "Display other players' avatars in lobby and levels"),
                    true, [](bool v) {
                        if (gMpSettingsUpdatingUi) return;
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        c.showAvatars = v;
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    });

                gMpShowNotesToggle = createToggle(
                    createSettingRow(sc, "Others' notes", "Show remote players' lane notes and miss pulses"),
                    true, [](bool v) {
                        if (gMpSettingsUpdatingUi) return;
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        c.showOtherPlayersNotes = v;
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    });

                gMpLobbyMusicSlider = createSlider(
                    createSettingRow(sc, "Lobby music", "Play the running round's song while waiting in lobby"),
                    0.0f, 1.0f, 0.05f, 0.8f,
                    [](float v) { return std::to_string(static_cast<int>(std::lround(v * 100.0f))) + "%"; },
                    [](float v) {
                        if (gMpSettingsUpdatingUi) return;
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        c.lobbyMusicVolume = v;
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    });
            }

            // Tab 1: Gameplay
            {
                auto* sc = gMpTabScrolls[1]->content.ptr();
                gMpArenaChoice = createChoice(
                    createSettingRow(sc, "My Arena View", "Where other players appear around you during a song (personal setting)."),
                    {"Front", "Lanes", "Gallery"}, 0, [](int idx) {
                        if (gMpSettingsUpdatingUi) return;
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        c.arenaLayout = idx == 1 ? xc::protocol::PlayerLayout::Lanes
                                                 : (idx == 2 ? xc::protocol::PlayerLayout::Gallery
                                                             : xc::protocol::PlayerLayout::Front);
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    });

                gMpSpectateViewChoice = createChoice(
                    createSettingRow(sc, "Spectate Camera", "Camera angle relative to the watched player while spectating."),
                    {"From Right", "From Left", "Behind", "POV"}, 0, [](int idx) {
                        if (gMpSettingsUpdatingUi) return;
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        c.spectateView = static_cast<xc::multiplayer::SpectateViewMode>(std::clamp(idx, 0, 3));
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    });

                gMpHideSpecAvatarsToggle = createToggle(
                    createSettingRow(sc, "Hide Spectate Avatars", "Hide all player avatars while spectating a round."),
                    false, [](bool v) {
                        if (gMpSettingsUpdatingUi) return;
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        c.hideSpectateAvatars = v;
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    });

                gMpReplayDelaySlider = createSlider(
                    createSettingRow(sc, "Replay Delay", "Buffer applied to remote avatars and lanes for smooth playback."),
                    0.10f, 1.50f, 0.05f, 0.35f,
                    [](float v) { char b[16]; std::snprintf(b, sizeof(b), "%.2fs", v); return std::string(b); },
                    [](float v) {
                        if (gMpSettingsUpdatingUi) return;
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        c.replayDelaySec = v;
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    });

                gMpJumpInBufferSlider = createSlider(
                    createSettingRow(sc, "Jump-In Buffer", "Lead time before jumping into a round already in progress."),
                    0.5f, 5.0f, 0.5f, 1.5f,
                    [](float v) { char b[16]; std::snprintf(b, sizeof(b), "%.1fs", v); return std::string(b); },
                    [](float v) {
                        if (gMpSettingsUpdatingUi) return;
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        c.jumpInLoadBufferSec = v;
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    });
            }

            // Tab 2: Scoreboard (Solo stage preview + 15 presets incl. Floor + relative X/Y/Z, tilt, scale)
            {
                auto* sc = gMpTabScrolls[2]->content.ptr();
                std::vector<std::string> presetLabels;
                presetLabels.reserve(kLiveRankingLabels.size());
                for (auto lbl : kLiveRankingLabels) presetLabels.emplace_back(lbl);

                auto* soloSlot = createSettingRow(
                    sc, "Solo stage preview",
                    "Step into Beat Saber's solo environment with HUD guides to place the scoreboard.");
                gMpSoloPreviewBtn = createButton(
                    soloSlot, "Open Preview", XcButtonVariant::Primary, XcButtonSize::Sm, XcIconId::Play, []() {
                        if (xc::quest::MultiplayerBridge::instance().roomSnapshot().inRoom) return;
                        destroyMpScoreboardPreview();
                        enterSoloScoreboardPreview();
                    });
                setLayoutSize(gMpSoloPreviewBtn->go.ptr(), 28.0f, 28.0f, 0.0f, 5.8f, 5.8f, 0.0f);

                gMpLiveRankingChoice = createChoice(
                    createSettingRow(sc, "Preset position", "Anchor position (sides, top, bottom, floor, or hidden)."),
                    presetLabels, 0, [](int idx) {
                        if (gMpSettingsUpdatingUi) return;
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        int clamped = std::clamp(idx, 0, static_cast<int>(kLiveRankingValues.size()) - 1);
                        c.liveRankingPosition = kLiveRankingValues[static_cast<size_t>(clamped)];
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                        updateMpScoreboardPreview();
                    });

                auto fmtMeters = [](float v) {
                    char b[24];
                    std::snprintf(b, sizeof(b), "%+.2f m", v);
                    return std::string(b);
                };

                gMpScoreOffsetXSlider = createSlider(
                    createSettingRow(sc, "Left / Right", "Relative horizontal shift from the selected preset."),
                    -2.50f, 2.50f, 0.05f, 0.0f, fmtMeters,
                    [](float v) {
                        if (gMpSettingsUpdatingUi) return;
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        c.liveRankingOffsetX = v;
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                        updateMpScoreboardPreview();
                    });

                gMpScoreOffsetYSlider = createSlider(
                    createSettingRow(sc, "Up / Down", "Relative height shift (floor presets stay above the floor)."),
                    -2.00f, 2.00f, 0.05f, 0.0f, fmtMeters,
                    [](float v) {
                        if (gMpSettingsUpdatingUi) return;
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        c.liveRankingOffsetY = v;
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                        updateMpScoreboardPreview();
                    });

                gMpScoreOffsetZSlider = createSlider(
                    createSettingRow(sc, "Forward / Back", "Move closer or further away (slides Floor presets along the track)."),
                    -2.00f, 3.00f, 0.05f, 0.0f, fmtMeters,
                    [](float v) {
                        if (gMpSettingsUpdatingUi) return;
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        c.liveRankingOffsetZ = v;
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                        updateMpScoreboardPreview();
                    });

                gMpScoreTiltSlider = createSlider(
                    createSettingRow(sc, "Tilt angle", "Adjust upward/downward pitch tilt relative to the preset."),
                    -45.0f, 45.0f, 3.0f, 0.0f,
                    [](float v) {
                        char b[16];
                        std::snprintf(b, sizeof(b), "%+.0f deg", v);
                        return std::string(b);
                    },
                    [](float v) {
                        if (gMpSettingsUpdatingUi) return;
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        c.liveRankingTiltDeg = v;
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                        updateMpScoreboardPreview();
                    });

                gMpScoreScaleSlider = createSlider(
                    createSettingRow(sc, "Size", "Uniform scale of the live scoreboard."),
                    0.50f, 1.60f, 0.05f, 1.0f,
                    [](float v) {
                        return std::to_string(static_cast<int>(std::lround(v * 100.0f))) + "%";
                    },
                    [](float v) {
                        if (gMpSettingsUpdatingUi) return;
                        auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                        c.liveRankingScale = v;
                        xc::quest::MultiplayerBridge::instance().saveConfig(c);
                        updateMpScoreboardPreview();
                    });

                gMpScorePreviewToggle = createToggle(
                    createSettingRow(sc, "In-menu 3D preview", "Also float a sample scoreboard right in the normal menu while adjusting."),
                    gMpShowScoreboardPreview, [](bool v) {
                        if (gMpSettingsUpdatingUi) return;
                        gMpShowScoreboardPreview = v;
                        updateMpScoreboardPreview();
                    });

                auto* resetSlot = createSettingRow(sc, "Reset relative offsets", "Reset X/Y/Z offsets, tilt angle, and size back to defaults.");
                auto resetBtn = createButton(resetSlot, "Reset Offsets", XcButtonVariant::Secondary, XcButtonSize::Sm, XcIconId::Refresh, []() {
                    auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                    c.liveRankingOffsetX = 0.0f;
                    c.liveRankingOffsetY = 0.0f;
                    c.liveRankingOffsetZ = 0.0f;
                    c.liveRankingTiltDeg = 0.0f;
                    c.liveRankingScale = 1.0f;
                    xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    syncMpSettingsWidgets();
                    updateMpScoreboardPreview();
                });
                setLayoutSize(resetBtn->go.ptr(), 24.0f, 24.0f, 0.0f, 5.8f, 5.8f, 0.0f);
            }

            // Tab 3: Server
            {
                auto* sc = gMpTabScrolls[3]->content.ptr();

                // Live Server Health Card
                auto hCard = createCard(sc, XcCardVariant::Outlined, XcRadius::Sm, 2, 1, 0.8f, "MpHealthCard");
                auto* hRow = createHStack(hCard.rect.ptr(), "HRow", 1.4f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
                createText(hRow, "Server Status", XcTextStyle::Label, TMPro::TextAlignmentOptions::MidlineLeft,
                           [](const XcPalette& p) { return p.textPrimary; }, false, true);
                createSpacer(hRow, 1.0f, 0.0f);
                gMpHealth = createServerHealthStrip(hRow);
                gMpVoiceSyncInfoText = createText(hCard.rect.ptr(), "", XcTextStyle::Caption,
                                                  TMPro::TextAlignmentOptions::MidlineLeft,
                                                  [](const XcPalette& p) { return p.accentSecondary; }, true, false);

                gMpProtoChoice = createChoice(
                    createSettingRow(sc, "Protocol", "HTTP or HTTPS for the XC server REST endpoint."),
                    {"https", "http"}, 0, [](int idx) {
                        if (gMpSettingsUpdatingUi) return;
                        auto parts = splitServerUrl(xc::core::Runtime::instance().configSnapshot().serverUrl);
                        parts.protocol = (idx == 1) ? "http" : "https";
                        applyServerUrlEverywhere(combineServerUrl(parts));
                    });

                gMpHostInput = createTextInput(
                    createSettingRow(sc, "Server Host", "Domain or IP address of the XC server."),
                    gMpSettingsRoot.ptr(), "xcbsmp.xcrafttm.dev", "", "XC Server Host",
                    [](const std::string& val) {
                        auto parts = splitServerUrl(xc::core::Runtime::instance().configSnapshot().serverUrl);
                        parts.host = val;
                        applyServerUrlEverywhere(combineServerUrl(parts));
                    });

                gMpPortInput = createTextInput(
                    createSettingRow(sc, "Port", "Optional port number (leave empty for default 80 / 443)."),
                    gMpSettingsRoot.ptr(), "default", "", "XC Server Port",
                    [](const std::string& val) {
                        auto parts = splitServerUrl(xc::core::Runtime::instance().configSnapshot().serverUrl);
                        parts.port = val;
                        applyServerUrlEverywhere(combineServerUrl(parts));
                    });

                auto* probeRow = createHStack(sc, "ProbeBtns", 1.8f, 1, 1, UnityEngine::TextAnchor::MiddleCenter, false, false);
                setLayoutSize(probeRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 6.8f, 6.8f, 0.0f);
                auto restBtn = createButton(probeRow, "Test REST", XcButtonVariant::Secondary, XcButtonSize::Sm, XcIconId::Search, []() {
                    xc::quest::ServerHealthMonitor::instance().probeNow();
                    if (gRestProbeCb) {
                        gLastRestProbe = "REST /status: checking...";
                        refreshActiveViews();
                        gRestProbeCb([](std::string res) {
                            gLastRestProbe = std::move(res);
                            refreshActiveViews();
                        });
                    }
                });
                setLayoutSize(restBtn->go.ptr(), 0.0f, -1.0f, 1.0f, 6.2f, 6.2f, 0.0f);

                auto enetBtn = createButton(probeRow, "Test ENet", XcButtonVariant::Secondary, XcButtonSize::Sm, XcIconId::Play, []() {
                    xc::quest::ServerHealthMonitor::instance().probeNow();
                    if (gEnetProbeCb) {
                        gLastEnetProbe = "ENet UDP: checking...";
                        refreshActiveViews();
                        gEnetProbeCb([](std::string res) {
                            gLastEnetProbe = std::move(res);
                            refreshActiveViews();
                        });
                    }
                });
                setLayoutSize(enetBtn->go.ptr(), 0.0f, -1.0f, 1.0f, 6.2f, 6.2f, 0.0f);

                gMpSettingsRestText = createText(sc, gLastRestProbe, XcTextStyle::Caption,
                                                 TMPro::TextAlignmentOptions::MidlineLeft,
                                                 [](const XcPalette& p) { return p.textSecondary; }, true, false);
                gMpSettingsEnetText = createText(sc, gLastEnetProbe, XcTextStyle::Caption,
                                                 TMPro::TextAlignmentOptions::MidlineLeft,
                                                 [](const XcPalette& p) { return p.textSecondary; }, true, false);
            }
        }

        gMpSettingsActive = true;
        if (desiredSide == XcScreenSide::Center) {
            XcErrorPresenter::setActiveHostRoot(gMpSettingsRoot.ptr());
        }
        if (gMpTabBar) gMpTabBar->select(gMpActiveTab, false);
        applyMpActiveTab();
        syncMpSettingsWidgets();
        RefreshStatus();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcMpSettingsViewController::DidActivate exception: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcMpSettingsViewController::DidDeactivate(bool, bool) {
    xc::quest::ui::gMpSettingsActive = false;
    xc::quest::ui::destroyMpScoreboardPreview();
    xc::quest::ServerHealthMonitor::instance().removeConsumer();
}

void XCQuestUI::XcMpSettingsViewController::RefreshStatus() {
    try {
        using namespace xc::quest::ui;
        if (gMpSettingsRestText.isAlive()) {
            gMpSettingsRestText->set_text(StringW(sanitizeTekoText(gLastRestProbe)));
        }
        if (gMpSettingsEnetText.isAlive()) {
            gMpSettingsEnetText->set_text(StringW(sanitizeTekoText(gLastEnetProbe)));
        }
    } catch (...) {
    }
}

void XCQuestUI::XcScoreboardPreviewViewController::DidActivate(bool, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (!gScoreboardEditorRoot.isAlive()) {
            gScoreboardEditorRoot = createViewRoot(this, XcScreenSide::Left, 2.0f, 1.0f, 0.0f);

            // Solid opaque Elevated card so the live 3D scoreboard (sortingOrder = -500) never bleeds through behind the UI.
            auto frameCard = createCard(gScoreboardEditorRoot.ptr(), XcCardVariant::Elevated, XcRadius::Md, 3, 2, 1.2f, "ScoreboardPreviewFrame");
            setLayoutSize(frameCard.go.ptr(), 0.0f, -1.0f, 1.0f, 0.0f, -1.0f, 1.0f);

            auto* header = createHStack(frameCard.rect.ptr(), "ScoreboardPreviewHeader", 2.0f, 0, 0,
                                        UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(header->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 7.2f, 7.2f, 0.0f);
            createIcon(header, XcIconId::Sliders, 3.8f, [](const XcPalette& p) { return p.accentSecondary; });
            createText(header, "Scoreboard Preview", XcTextStyle::Subtitle,
                       TMPro::TextAlignmentOptions::MidlineLeft,
                       [](const XcPalette& p) { return p.textPrimary; }, false, true);
            createSpacer(header, 1.0f, 0.0f);
            auto doneBtn = createButton(header, "Done", XcButtonVariant::Primary, XcButtonSize::Sm, XcIconId::Check, []() {
                exitSoloScoreboardPreview(true);
            });
            setLayoutSize(doneBtn->go.ptr(), 22.0f, 22.0f, 0.0f, 6.4f, 6.4f, 0.0f);

            auto* dockRow = createHStack(frameCard.rect.ptr(), "ScoreboardPreviewDock", 2.0f, 0, 0,
                                         UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(dockRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 7.0f, 7.0f, 0.0f);
            auto* dockLbl = createText(dockRow, "Panel dock", XcTextStyle::Caption,
                                       TMPro::TextAlignmentOptions::MidlineLeft,
                                       [](const XcPalette& p) { return p.textSecondary; }, false, false);
            setLayoutSize(dockLbl->get_gameObject().ptr(), 20.0f, 20.0f, 0.0f, 6.4f, 6.4f, 0.0f);
            gScoreboardDockTabs = createSegmentedTabs(dockRow, {"Left", "Bottom", "Right"}, gScoreboardPreviewDock, [](int idx) {
                if (gScoreboardEditorUpdatingUi) return;
                applyScoreboardEditorDock(idx);
            });
            setLayoutSize(gScoreboardDockTabs->go.ptr(), 0.0f, -1.0f, 1.0f, 6.6f, 6.6f, 0.0f);

            auto scroll = createScrollArea(frameCard.rect.ptr(), 45.0f, true, 1.0f, 1, 1);
            auto* sc = scroll->content.ptr();

            std::vector<std::string> presetLabels;
            presetLabels.reserve(kLiveRankingLabels.size());
            for (auto lbl : kLiveRankingLabels) presetLabels.emplace_back(lbl);

            gScoreboardPresetChoice = createChoice(
                createSettingRow(sc, "Preset position", "Anchor position (sides, top, bottom, floor, or hidden)."),
                presetLabels, 0, [](int idx) {
                    if (gScoreboardEditorUpdatingUi) return;
                    auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                    int clamped = std::clamp(idx, 0, static_cast<int>(kLiveRankingValues.size()) - 1);
                    c.liveRankingPosition = kLiveRankingValues[static_cast<size_t>(clamped)];
                    xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    updateMpScoreboardPreview();
                });

            auto fmtMeters = [](float v) {
                char b[24];
                std::snprintf(b, sizeof(b), "%+.2f m", v);
                return std::string(b);
            };

            gScoreboardOffsetXSlider = createSlider(
                createSettingRow(sc, "Left / Right", "Relative horizontal shift from the selected preset."),
                -2.50f, 2.50f, 0.05f, 0.0f, fmtMeters,
                [](float v) {
                    if (gScoreboardEditorUpdatingUi) return;
                    auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                    c.liveRankingOffsetX = v;
                    xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    updateMpScoreboardPreview();
                });

            gScoreboardOffsetYSlider = createSlider(
                createSettingRow(sc, "Up / Down", "Relative height shift (floor presets stay above the floor)."),
                -2.00f, 2.00f, 0.05f, 0.0f, fmtMeters,
                [](float v) {
                    if (gScoreboardEditorUpdatingUi) return;
                    auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                    c.liveRankingOffsetY = v;
                    xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    updateMpScoreboardPreview();
                });

            gScoreboardOffsetZSlider = createSlider(
                createSettingRow(sc, "Forward / Back", "Move closer or further away (slides Floor presets along the track)."),
                -2.00f, 3.00f, 0.05f, 0.0f, fmtMeters,
                [](float v) {
                    if (gScoreboardEditorUpdatingUi) return;
                    auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                    c.liveRankingOffsetZ = v;
                    xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    updateMpScoreboardPreview();
                });

            gScoreboardTiltSlider = createSlider(
                createSettingRow(sc, "Tilt angle", "Adjust upward/downward pitch tilt relative to the preset."),
                -45.0f, 45.0f, 3.0f, 0.0f,
                [](float v) {
                    char b[16];
                    std::snprintf(b, sizeof(b), "%+.0f deg", v);
                    return std::string(b);
                },
                [](float v) {
                    if (gScoreboardEditorUpdatingUi) return;
                    auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                    c.liveRankingTiltDeg = v;
                    xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    updateMpScoreboardPreview();
                });

            gScoreboardScaleSlider = createSlider(
                createSettingRow(sc, "Size", "Uniform scale of the live scoreboard."),
                0.50f, 1.60f, 0.05f, 1.0f,
                [](float v) {
                    return std::to_string(static_cast<int>(std::lround(v * 100.0f))) + "%";
                },
                [](float v) {
                    if (gScoreboardEditorUpdatingUi) return;
                    auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                    c.liveRankingScale = v;
                    xc::quest::MultiplayerBridge::instance().saveConfig(c);
                    updateMpScoreboardPreview();
                });

            gScoreboardHudGuidesToggle = createToggle(
                createSettingRow(sc, "HUD guides", "Show Beat Saber Combo, Multiplier, and Energy reference markers."),
                gScoreboardShowHudGuides, [](bool v) {
                    if (gScoreboardEditorUpdatingUi) return;
                    gScoreboardShowHudGuides = v;
                    rebuildSoloHudGuides();
                });

            auto* resetSlot = createSettingRow(sc, "Reset relative offsets", "Reset X/Y/Z offsets, tilt angle, and size back to defaults.");
            auto resetBtn = createButton(resetSlot, "Reset Offsets", XcButtonVariant::Secondary, XcButtonSize::Sm, XcIconId::Refresh, []() {
                auto c = xc::quest::MultiplayerBridge::instance().configSnapshot();
                c.liveRankingOffsetX = 0.0f;
                c.liveRankingOffsetY = 0.0f;
                c.liveRankingOffsetZ = 0.0f;
                c.liveRankingTiltDeg = 0.0f;
                c.liveRankingScale = 1.0f;
                xc::quest::MultiplayerBridge::instance().saveConfig(c);
                syncScoreboardEditorWidgets();
                updateMpScoreboardPreview();
            });
            setLayoutSize(resetBtn->go.ptr(), 24.0f, 24.0f, 0.0f, 5.8f, 5.8f, 0.0f);
        }

        syncScoreboardEditorWidgets();
        updateMpScoreboardPreview();
        rebuildSoloHudGuides();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcScoreboardPreviewViewController::DidActivate exception: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcScoreboardPreviewViewController::DidDeactivate(bool removedFromHierarchy, bool) {
    if (removedFromHierarchy && !xc::quest::ui::gSoloPreviewActive) {
        xc::quest::ui::destroyMpScoreboardPreview();
        xc::quest::ui::destroySoloHudGuides();
    }
}
