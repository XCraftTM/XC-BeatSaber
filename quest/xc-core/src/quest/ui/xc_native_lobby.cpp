#include "quest/ui/xc_native_lobby.hpp"

#include <algorithm>
#include <array>
#include <cmath>
#include <exception>
#include <iomanip>
#include <memory>
#include <sstream>
#include <string>
#include <string_view>
#include <vector>

#include "GlobalNamespace/BeatmapBasicData.hpp"
#include "GlobalNamespace/BeatmapCharacteristicSO.hpp"
#include "GlobalNamespace/BeatmapDifficulty.hpp"
#include "GlobalNamespace/BeatmapDifficultyMask.hpp"
#include "GlobalNamespace/BeatmapDifficultyMethods.hpp"
#include "GlobalNamespace/BeatmapKey.hpp"
#include "GlobalNamespace/BeatmapLevel.hpp"
#include "GlobalNamespace/BeatmapLevelsModel.hpp"
#include "GlobalNamespace/BeatmapLevelSelectionMask.hpp"
#include "GlobalNamespace/BeatmapSelectionView.hpp"
#include "GlobalNamespace/CannotStartGameReason.hpp"
#include "GlobalNamespace/EditableBeatmapSelectionView.hpp"
#include "GlobalNamespace/EditableModifiersSelectionView.hpp"
#include "GlobalNamespace/GameServerPlayerTableCell.hpp"
#include "GlobalNamespace/GameServerPlayersTableView.hpp"
#include "GlobalNamespace/GameplayModifierMask.hpp"
#include "GlobalNamespace/GameplayModifiers.hpp"
#ifdef XC_BS_1_45_3
#include "GlobalNamespace/IBeatSaberConnectedPlayer.hpp"
#endif
#include "GlobalNamespace/IConnectedPlayer.hpp"
#include "GlobalNamespace/ILobbyPlayerData.hpp"
#include "GlobalNamespace/ILobbyPlayersDataModel.hpp"
#include "GlobalNamespace/ILobbyStateDataModel.hpp"
#include "GlobalNamespace/IPreviewMediaData.hpp"
#include "GlobalNamespace/LevelBar.hpp"
#include "GlobalNamespace/LevelStatsView.hpp"
#include "GlobalNamespace/LobbyPlayerData.hpp"
#include "GlobalNamespace/LobbyPlayersDataModel.hpp"
#include "GlobalNamespace/MockPlayer.hpp"
#include "GlobalNamespace/MockPlayerSettings.hpp"
#include "GlobalNamespace/MultiplayerLobbyState.hpp"
#include "GlobalNamespace/MultiplayerSettingsPanelController.hpp"
#include "GlobalNamespace/ServerPlayerListViewController.hpp"
#include "GlobalNamespace/SongPackMask.hpp"
#include "HMUI/CurvedTextMeshPro.hpp"
#include "HMUI/HoverHint.hpp"
#include "HMUI/ImageView.hpp"
#include "HMUI/InputFieldView.hpp"
#include "HMUI/Screen.hpp"
#include "HMUI/ScrollView.hpp"
#include "HMUI/SegmentedControl.hpp"
#include "HMUI/SegmentedControlCell.hpp"
#include "HMUI/TableView.hpp"
#include "HMUI/TableViewSelectionType.hpp"
#include "HMUI/TextSegmentedControl.hpp"
#include "HMUI/TextSegmentedControlCell.hpp"
#include "System/Action_1.hpp"
#include "System/Action_2.hpp"
#include "System/Collections/Generic/Dictionary_2.hpp"
#include "System/Collections/Generic/List_1.hpp"
#include "System/Collections/Generic/Queue_1.hpp"
#include "System/Threading/CancellationTokenSource.hpp"
#include "System/Threading/Tasks/Task_1.hpp"
#include "TMPro/TMP_Text.hpp"
#include "TMPro/TextMeshProUGUI.hpp"
#include "UnityEngine/CanvasGroup.hpp"
#include "UnityEngine/Color.hpp"
#include "UnityEngine/GameObject.hpp"
#include "UnityEngine/Material.hpp"
#include "UnityEngine/Object.hpp"
#include "UnityEngine/Quaternion.hpp"
#include "UnityEngine/Rect.hpp"
#include "UnityEngine/RectOffset.hpp"
#include "UnityEngine/RectTransform.hpp"
#include "UnityEngine/Sprite.hpp"
#include "UnityEngine/UI/Button.hpp"
#include "UnityEngine/UI/Image.hpp"
#include "UnityEngine/UI/LayoutElement.hpp"
#include "UnityEngine/UI/LayoutGroup.hpp"
#include "UnityEngine/UI/RectMask2D.hpp"
#include "UnityEngine/Vector2.hpp"
#include "UnityEngine/Vector3.hpp"
#include "quest/bs_compat.hpp"
#include "bsml/shared/BSML-Lite.hpp"
#include "bsml/shared/BSML/Components/ButtonIconImage.hpp"
#include "bsml/shared/BSML/Components/ModalView.hpp"
#include "bsml/shared/BSML/MainThreadScheduler.hpp"
#include "bsml/shared/Helpers/utilities.hpp"
#include "custom-types/shared/delegate.hpp"
#include "songcore/shared/SongCore.hpp"

#include "quest/multiplayer_bridge.hpp"
#include "quest/safe_hook.hpp"
#include "quest/ui/bsml_helpers.hpp"
#include "quest/ui/xc_views.hpp"

namespace xc::quest::ui {
namespace {

// Native Beat Saber controllers (main-thread only!)
SafePtrUnity<GlobalNamespace::LobbySetupViewController> gLobbySetup;
SafePtrUnity<GlobalNamespace::GameplaySetupViewController> gGameplaySetup;
SafePtrUnity<GlobalNamespace::MultiplayerSettingsPanelController> gMpPanel;
SafePtrUnity<GlobalNamespace::ServerPlayerListViewController> gNativePlayerList;
SafePtrUnity<GlobalNamespace::PlatformLeaderboardViewController> gLeaderboard;
SafePtrUnity<UnityEngine::GameObject> gLeaderboardStatsFooter;
SafePtrUnity<HMUI::TitleViewController> gTitleBar;

// Isolated LobbyPlayersDataModel for native GameServerPlayersTableView (1:1 PC XcLobbyPlayersDataModel)
SafePtr<GlobalNamespace::LobbyPlayersDataModel> gPlayersDataModel;
SafePtr<System::Action_1<StringW>> gTableKickDel;
SafePtr<System::Action_1<GlobalNamespace::BeatmapKey>> gTableUseLevelDel;
SafePtr<System::Action_1<GlobalNamespace::GameplayModifiers*>> gTableUseModsDel;
SafePtr<System::Action_2<UnityW<HMUI::TableView>, int32_t>> gTableSelectRowDel;
std::optional<float> gSavedPlayerTableScrollSpeed;
std::vector<int32_t> gPlayerRowIds;
bool gTableEventsSubscribed = false;
bool gNativePlayerListHooksInstalled = false;
bool gNativePlayerListGuardActive = false;

// --- Host Player Info Modal (Make Host / Kick / Ban / Close — 1:1 PC PlayerInfoModalView.bsml) ---
SafePtrUnity<BSML::ModalView> gHostPlayerModal;
SafePtrUnity<TMPro::TextMeshProUGUI> gHostModalNameText;
SafePtrUnity<TMPro::TextMeshProUGUI> gHostModalStatusText;
SafePtrUnity<TMPro::TextMeshProUGUI> gHostModalSugText;
enum class HostAction { None, Transfer, Kick, Ban };
HostAction gHostAction = HostAction::None;
int64_t gHostActionAfterMs = 0;
SafePtrUnity<UnityEngine::GameObject> gHostActionRow;
SafePtrUnity<UnityEngine::GameObject> gHostConfirmRow;
SafePtrUnity<UnityEngine::UI::Button> gHostConfirmBtn;
int32_t gHostModalTargetId = 0;
bool gHostModalVisible = false;

// Callbacks into FlowCoordinator
std::function<void()> gOnOpenModSettings;
std::function<void(bool)> gOnSelectRightTab;
std::function<void()> gOnCodeVisChanged;

bool gXcActive = false;
bool gCodeVisible = false;  // Streamer-safe default (hidden until user clicks Show Code, matching PC!)
bool gRightIsLeaderboard = false;
std::string gLastLobbySig;
std::string gLastPlayerListSig;
int gSetupAsHost = -1;  // -1 unset, 0 guest, 1 host
std::string gDefaultCancelLabel;

// Exact 1:1 port of PC ServerPlayerListPatch.cs: while XC lobby owns ServerPlayerListViewController,
// skip vanilla DidActivate/DidDeactivate (which subscribe to disconnected vanilla multiplayer services).
MAKE_HOOK_MATCH(ServerPlayerListViewController_DidActivate,
                &GlobalNamespace::ServerPlayerListViewController::DidActivate,
                void,
                GlobalNamespace::ServerPlayerListViewController* self,
                bool firstActivation,
                bool addedToHierarchy,
                bool screenSystemEnabling) {
    if (gNativePlayerListGuardActive) {
        try {
            if (self) {
                if (auto* invBtn = safePtr(self->_invitePlayerButton)) {
                    invBtn->get_gameObject()->SetActive(false);
                }
            }
        } catch (...) {
        }
        return;
    }
    // Defensive guard: never let vanilla DidActivate throw NullReferenceException if
    // ServerPlayerListViewController is activated outside an active vanilla multiplayer session.
    bool hasVanillaSession = false;
    try {
        hasVanillaSession =
            self != nullptr &&
            self->_lobbyStateDataModel != nullptr &&
            self->_lobbyPlayersDataModel != nullptr &&
            self->_lobbyStateDataModel->get_connectedPlayers() != nullptr;
    } catch (...) {
        hasVanillaSession = false;
    }
    if (!hasVanillaSession) {
        UiLog.warn("ServerPlayerListViewController::DidActivate skipped defensively (guard=false, no vanilla session)");
        return;
    }
    ServerPlayerListViewController_DidActivate(self, firstActivation, addedToHierarchy, screenSystemEnabling);
}

MAKE_HOOK_MATCH(ServerPlayerListViewController_DidDeactivate,
                &GlobalNamespace::ServerPlayerListViewController::DidDeactivate,
                void,
                GlobalNamespace::ServerPlayerListViewController* self,
                bool removedFromHierarchy,
                bool screenSystemDisabling) {
    if (gNativePlayerListGuardActive) {
        return;
    }
    if (!self || !self->_lobbyPlayersDataModel || !self->_lobbyStateDataModel) {
        return;
    }
    ServerPlayerListViewController_DidDeactivate(self, removedFromHierarchy, screenSystemDisabling);
}

std::string escapePlayerNameForTmp(const std::string& raw) {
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

int roundPingMs(int rttMs) noexcept {
    constexpr int kStep = 5;
    return ((rttMs + kStep / 2) / kStep) * kStep;
}

const char* pingColorHex(int rttMs) noexcept {
    if (rttMs < 60) return "7CFC8A";
    if (rttMs < 120) return "FFD54F";
    return "FF6B6B";
}

// --- Left Multiplayer Tab overlays ---
SafePtrUnity<UnityEngine::GameObject> gLeftTabRoot;
SafePtrUnity<UnityEngine::GameObject> gLtReadOnlyHintObj;
SafePtrUnity<UnityEngine::Transform> gLtScrollContent;
SafePtrUnity<BSML::ToggleSetting> gLtPublic;
SafePtrUnity<BSML::DropdownListSetting> gLtLayout;
SafePtrUnity<BSML::DropdownListSetting> gLtPickMode;
SafePtrUnity<BSML::ToggleSetting> gLtPerDiff;
SafePtrUnity<BSML::ToggleSetting> gLtPerMods;
SafePtrUnity<BSML::IncrementSetting> gLtCountdown;
SafePtrUnity<BSML::ToggleSetting> gLtSkipResults;
SafePtrUnity<BSML::IncrementSetting> gLtResultsWait;
SafePtrUnity<BSML::ToggleSetting> gLtSubmission;
SafePtrUnity<HMUI::InputFieldView> gLtBlockedMods;
bool gLtSyncing = false;
bool gLtWasHost = false;

// --- Center Difficulty Picker bar (exact 1:1 PC DifficultyPicker.cs) ---
SafePtrUnity<UnityEngine::GameObject> gDiffPickerRoot;
SafePtrUnity<UnityEngine::CanvasGroup> gDiffPickerGroup;
SafePtrUnity<HMUI::TextSegmentedControl> gDiffPickerSegs;
SafePtrUnity<HMUI::ImageView> gDiffPickerBg;
std::vector<xc::protocol::Difficulty> gDiffPickerShown;
std::string gDiffPickerShownKey;
bool gDiffPickerSyncing = false;
bool gDiffPickerHasLastY = false;
float gDiffPickerLastY = 0.0f;

// --- Center floating PC SongCard (exact 1:1 PC SongCardView.bsml with all 8 native icons) ---
SafePtrUnity<UnityEngine::GameObject> gSongCardRoot;
SafePtrUnity<HMUI::ImageView> gScCover;
SafePtrUnity<TMPro::TextMeshProUGUI> gScTitle;
SafePtrUnity<TMPro::TextMeshProUGUI> gScByline;
SafePtrUnity<TMPro::TextMeshProUGUI> gScStatLength;
SafePtrUnity<TMPro::TextMeshProUGUI> gScStatBpm;
SafePtrUnity<TMPro::TextMeshProUGUI> gScStatNps;
SafePtrUnity<TMPro::TextMeshProUGUI> gScStatNjs;
SafePtrUnity<TMPro::TextMeshProUGUI> gScStatOffset;
SafePtrUnity<TMPro::TextMeshProUGUI> gScStatNotes;
SafePtrUnity<TMPro::TextMeshProUGUI> gScStatWalls;
SafePtrUnity<TMPro::TextMeshProUGUI> gScStatBombs;
SafePtrUnity<TMPro::TextMeshProUGUI> gScDiff;
std::string gScLoadedCoverId;

// --- Center below-Start status / Join / Watch controls ---
SafePtrUnity<UnityEngine::GameObject> gStatusBarRoot;
SafePtrUnity<UnityEngine::GameObject> gStatusBarCard;
SafePtrUnity<TMPro::TextMeshProUGUI> gStatusBarText;
SafePtrUnity<UnityEngine::GameObject> gRunningBtnsRow;
SafePtrUnity<UnityEngine::UI::Button> gBtnJoinRound;
SafePtrUnity<UnityEngine::UI::Button> gBtnWatchRound;
bool gStatusBarHasLastY = false;
float gStatusBarLastY = 0.0f;

// --- Top TitleBar quick icon buttons (exact PC LobbyIconBarView.bsml!) ---
SafePtrUnity<UnityEngine::GameObject> gTitleIconsRoot;
SafePtrUnity<UnityEngine::UI::Button> gBtnToggleCode;
SafePtrUnity<UnityEngine::UI::Button> gBtnRerollCode;
SafePtrUnity<UnityEngine::UI::Button> gBtnTogglePublic;
SafePtrUnity<BSML::ButtonIconImage> gIconTogglePublic;
SafePtrUnity<HMUI::HoverHint> gHintTogglePublic;
int gLastPublicIconState = -1;

// --- Right Screen bottom Lobby | Global tab bar (native HMUI::TextSegmentedControl, 1:1 PC LobbyRightTabBar.cs!) ---
SafePtrUnity<UnityEngine::GameObject> gRightTabRoot;
SafePtrUnity<HMUI::TextSegmentedControl> gRightTabSegs;
bool gRightTabSyncing = false;

// --- Formatting helpers ---
const char* diffLabel(xc::protocol::Difficulty d) noexcept {
    switch (d) {
        case xc::protocol::Difficulty::Easy: return "Easy";
        case xc::protocol::Difficulty::Normal: return "Normal";
        case xc::protocol::Difficulty::Hard: return "Hard";
        case xc::protocol::Difficulty::Expert: return "Expert";
        case xc::protocol::Difficulty::ExpertPlus: return "Expert+";
        default: return "Expert";
    }
}

const char* layoutLabel(xc::protocol::PlayerLayout l) noexcept {
    switch (l) {
        case xc::protocol::PlayerLayout::Lanes: return "Lanes";
        case xc::protocol::PlayerLayout::Gallery: return "Gallery";
        case xc::protocol::PlayerLayout::Front: return "Front";
        default: return "Lanes";
    }
}

xc::protocol::PlayerLayout parseLayoutLabel(const std::string& s) noexcept {
    if (s == "Gallery") return xc::protocol::PlayerLayout::Gallery;
    if (s == "Front") return xc::protocol::PlayerLayout::Front;
    return xc::protocol::PlayerLayout::Lanes;
}

const char* pickModeLabel(xc::protocol::SongPickMode m) noexcept {
    switch (m) {
        case xc::protocol::SongPickMode::HostPicks: return "Host picks";
        case xc::protocol::SongPickMode::Vote: return "Vote";
        case xc::protocol::SongPickMode::RoundRobin: return "Round robin";
        case xc::protocol::SongPickMode::RandomPlayer: return "Random player";
        default: return "Host picks";
    }
}

xc::protocol::SongPickMode parsePickModeLabel(const std::string& s) noexcept {
    if (s == "Vote") return xc::protocol::SongPickMode::Vote;
    if (s == "Round robin") return xc::protocol::SongPickMode::RoundRobin;
    if (s == "Random player") return xc::protocol::SongPickMode::RandomPlayer;
    return xc::protocol::SongPickMode::HostPicks;
}

std::string formatDuration(float seconds) {
    if (!std::isfinite(seconds) || seconds < 0.0f) seconds = 0.0f;
    int total = static_cast<int>(std::floor(seconds));
    std::ostringstream ss;
    ss << (total / 60) << ":" << std::setw(2) << std::setfill('0') << (total % 60);
    return ss.str();
}

std::string formatFixed2(float val) {
    if (!std::isfinite(val)) return "–";
    std::ostringstream ss;
    ss << std::fixed << std::setprecision(2) << val;
    return ss.str();
}

std::string formatDecimalTrim(float val, int maxDecimals) {
    if (!std::isfinite(val)) return "–";
    if (std::fabs(val) < 1e-4f) val = 0.0f;
    std::ostringstream ss;
    ss << std::fixed << std::setprecision(maxDecimals) << val;
    std::string out = ss.str();
    if (out.find('.') != std::string::npos) {
        while (!out.empty() && out.back() == '0') out.pop_back();
        if (!out.empty() && out.back() == '.') out.pop_back();
    }
    return out;
}

std::string toUpperAscii(std::string s) {
    for (char& ch : s) {
        ch = static_cast<char>(std::toupper(static_cast<unsigned char>(ch)));
    }
    return s;
}

bool iequalsAscii(std::string_view a, std::string_view b) noexcept {
    if (a.size() != b.size()) return false;
    for (std::size_t i = 0; i < a.size(); ++i) {
        if (std::tolower(static_cast<unsigned char>(a[i])) !=
            std::tolower(static_cast<unsigned char>(b[i]))) {
            return false;
        }
    }
    return true;
}

std::string joinStringArray(ArrayW<StringW> arr) {
    std::string out;
    if (!arr) return out;
    for (int i = 0; i < static_cast<int>(arr.size()); ++i) {
        if (!arr[i]) continue;
        std::string s = static_cast<std::string>(arr[i]);
        if (s.empty()) continue;
        if (!out.empty()) out += ", ";
        out += s;
    }
    return out;
}

bool roomSettingsEqual(const xc::protocol::RoomSettings& a, const xc::protocol::RoomSettings& b) noexcept {
    return a.maxPlayers == b.maxPlayers &&
           a.resultsTimeoutSec == b.resultsTimeoutSec &&
           a.allowScoreSubmission == b.allowScoreSubmission &&
           a.isPublic == b.isPublic &&
           a.layout == b.layout &&
           a.countdownSec == b.countdownSec &&
           a.skipResults == b.skipResults &&
           a.songSelection == b.songSelection &&
           a.perPlayerDifficulty == b.perPlayerDifficulty &&
           a.perPlayerModifiers == b.perPlayerModifiers;
}

void ensureScrollRectMask(UnityEngine::Transform* scrollBox) noexcept {
    try {
        if (!scrollBox) return;
        auto* sv = scrollBox->GetComponentInChildren<HMUI::ScrollView*>(true);
        applyCalmScrollTuning(sv);
    } catch (...) {
    }
}

void addSettingHoverHint(UnityEngine::Component* widget, const char* text) noexcept {
    try {
        if (!widget || !text || !*text) return;
        if (auto* go = safePtr(widget->get_gameObject())) {
            BSML::Lite::AddHoverHint(go, text);
        }
    } catch (...) {
    }
}

std::string formatModifiers(xc::protocol::ModifierFlags flags, xc::protocol::SongSpeed speed) {
    std::vector<std::string> parts;
    auto has = [flags](xc::protocol::ModifierFlags bit) {
        return (static_cast<uint32_t>(flags) & static_cast<uint32_t>(bit)) != 0;
    };
    if (has(xc::protocol::ModifierFlags::NoFail)) parts.push_back("NF");
    if (has(xc::protocol::ModifierFlags::InstaFail)) parts.push_back("IF");
    if (has(xc::protocol::ModifierFlags::BatteryEnergy)) parts.push_back("BE");
    if (has(xc::protocol::ModifierFlags::NoWalls)) parts.push_back("NW");
    if (has(xc::protocol::ModifierFlags::NoBombs)) parts.push_back("NB");
    if (has(xc::protocol::ModifierFlags::NoArrows)) parts.push_back("NA");
    if (has(xc::protocol::ModifierFlags::GhostNotes)) parts.push_back("GN");
    if (has(xc::protocol::ModifierFlags::DisappearingArrows)) parts.push_back("DA");
    if (has(xc::protocol::ModifierFlags::SmallNotes)) parts.push_back("SN");
    if (has(xc::protocol::ModifierFlags::ProMode)) parts.push_back("PM");
    if (has(xc::protocol::ModifierFlags::StrictAngles)) parts.push_back("SA");
    if (speed == xc::protocol::SongSpeed::Slower) parts.push_back("SS");
    else if (speed == xc::protocol::SongSpeed::Faster) parts.push_back("FS");
    else if (speed == xc::protocol::SongSpeed::SuperFast) parts.push_back("SF");
    if (parts.empty()) return "";
    std::string out;
    for (std::size_t i = 0; i < parts.size(); ++i) {
        if (i > 0) out += " · ";
        out += parts[i];
    }
    return out;
}

void sendSettingChange(std::function<void(xc::protocol::RoomSettings&)> fn) noexcept {
    if (gLtSyncing) return;
    auto snap = MultiplayerBridge::instance().roomSnapshot();
    if (!snap.inRoom || !snap.isHost()) return;
    auto s = snap.settings;
    fn(s);
    if (roomSettingsEqual(s, snap.settings)) return;
    MultiplayerBridge::instance().updateRoomSettings(s);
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

void loadSongCardCoverAsync(const std::string& levelId) noexcept {
    try {
        if (levelId.empty() || levelId == gScLoadedCoverId) return;
        gScLoadedCoverId = levelId;
        if (gScCover.isAlive()) {
            gScCover->set_sprite(nullptr);
            gScCover->get_gameObject()->SetActive(false);
        }

        auto* level = MultiplayerBridge::instance().findLevel(levelId);
        if (!level || !level->previewMediaData) return;
        auto* task = level->previewMediaData->GetCoverSpriteAsync();
        if (!task) return;

        auto safeTask = std::make_shared<SafePtr<System::Threading::Tasks::Task_1<UnityW<UnityEngine::Sprite>>>>(task);
        std::string expectedId = levelId;
        BSML::MainThreadScheduler::ScheduleUntil(
            [safeTask]() -> bool {
                try {
                    if (!safeTask || !safeTask->isHandleValid() || !safeTask->ptr()) return true;
                    return safeTask->ptr()->get_IsCompleted();
                } catch (...) {
                    return true;
                }
            },
            [safeTask, expectedId]() {
                try {
                    if (gScLoadedCoverId != expectedId || !gScCover.isAlive()) return;
                    if (!safeTask || !safeTask->isHandleValid() || !safeTask->ptr()) return;
                    auto* t = safeTask->ptr();
                    if (t->get_IsCompletedSuccessfully()) {
                        auto sprite = t->get_Result();
                        if (sprite) {
                            gScCover->set_sprite(sprite.ptr());
                            gScCover->get_gameObject()->SetActive(true);
                        } else {
                            gScCover->set_sprite(nullptr);
                            gScCover->get_gameObject()->SetActive(false);
                        }
                    }
                } catch (...) {
                }
            });
    } catch (...) {
    }
}

// --- BSML templates for native overlays ---

constexpr std::string_view kLeftTabBsml = R"xml(
<vertical child-control-height='true' child-expand-height='false' child-align='UpperCenter'
          spacing='1.0' pad='0' pref-width='96' pref-height='74'>
  <horizontal spacing='2' child-align='MiddleCenter' pref-width='92' pref-height='8'>
    <text text='XC Settings' font-size='3.6' color='#00E5FF' align='Left' pref-width='52' word-wrapping='false' overflow-mode='Ellipsis' />
    <button tags='lt-btn-settings' text='OPEN' pref-width='26' pref-height='7' font-size='3.1' />
  </horizontal>
  <text tags='lt-readonly-hint' text='Host-only room settings (read-only)' font-size='2.5' color='#9AA5AD'
        align='Center' pref-width='92' pref-height='3.6' word-wrapping='false' overflow-mode='Ellipsis' />
  <vertical tags='lt-scroll-box' pref-width='94' pref-height='60' />
</vertical>
)xml";

// Exact 1:1 port of PC PlayerInfoModalView.bsml (86x54, centered header + status, dark suggestion box, 3 action buttons + centered Close)
constexpr std::string_view kHostPlayerModalBsml = R"xml(
<vertical tags='hm-root-bg' bg='round-rect-panel' background-color='#000000' background-alpha='0.92'
          pad='4' spacing='1.5' pref-width='86' pref-height='54'
          child-control-width='true' child-expand-width='true'
          child-control-height='true' child-expand-height='false' child-align='MiddleCenter'>
  <text tags='hm-name' text='Player' font-size='4.4' pref-height='7' color='#FFFFFF' align='Center' pref-width='78'
        rich-text='true' word-wrapping='false' overflow-mode='Overflow' />
  <text tags='hm-status' text='' font-size='3.3' pref-height='5' color='#CCCCCC' align='Center' pref-width='78'
        rich-text='true' word-wrapping='false' overflow-mode='Overflow' />
  <vertical tags='hm-sug-box' bg='round-rect-panel' background-color='#000000' background-alpha='0.53'
            pad-left='3' pad-right='3' pad-top='2' pad-bottom='2' pref-width='78'
            child-control-height='true' child-expand-height='false' child-align='MiddleCenter'>
    <text tags='hm-sug' text='' font-size='3.3' color='#E0F7FA' align='Center' pref-width='72'
          rich-text='true' word-wrapping='true' overflow-mode='Ellipsis' />
  </vertical>
  <horizontal tags='hm-actions' spacing='2.5' pad-top='1' child-control-width='true' child-expand-width='true'
              child-control-height='true' child-expand-height='false' child-align='MiddleCenter' pref-height='10'>
    <button tags='hm-btn-host' text='Make Host' pref-width='24' pref-height='9' font-size='3.5'
            hover-hint='Transfer host rights to this player' />
    <button tags='hm-btn-kick' text='Kick' pref-width='24' pref-height='9' font-size='3.5'
            hover-hint='Remove this player from the lobby (they can rejoin)' />
    <button tags='hm-btn-ban' text='Ban' font-color='#FF5A5A' pref-width='24' pref-height='9' font-size='3.5'
            hover-hint='Permanently ban this player from this lobby' />
  </horizontal>
  <horizontal tags='hm-confirm' child-align='MiddleCenter' child-expand-width='false' pref-height='10'>
    <button tags='hm-btn-confirm' text='Confirm' pref-width='48' pref-height='9' font-size='3.5' />
  </horizontal>
  <horizontal pad-top='1' child-control-width='false' child-expand-width='false' child-align='MiddleCenter' pref-height='8'>
    <button tags='hm-btn-close' text='Close' pref-width='32' pref-height='7.5' font-size='3.3' />
  </horizontal>
</vertical>
)xml";

// Exact 1:1 port of PC SongCardView.bsml (cover + title/subname + byline + all 8 Beat Saber stat icons + difficulty)
constexpr std::string_view kFloatingSongCardBsml = R"xml(
<vertical bg='round-rect-panel' background-color='#000000' background-alpha='0.80'
          pad-left='3' pad-right='3' pad-top='2' pad-bottom='1'
          spacing='0.5' pref-width='92' pref-height='28' child-control-height='true' child-expand-height='false'>
  <horizontal spacing='2.5' child-expand-width='false' child-align='MiddleLeft' pref-height='19.5'>
    <horizontal pref-width='15' pref-height='15' child-align='MiddleCenter'>
      <image tags='sc-cover' preserve-aspect='true' pref-width='15' pref-height='15' />
    </horizontal>
    <vertical spacing='0.3' child-control-height='true' child-expand-height='false' pref-width='68' pref-height='19'>
      <text tags='sc-title' text=' ' font-size='4.3' align='Left' pref-width='68' pref-height='5.0' rich-text='true' word-wrapping='false' overflow-mode='Ellipsis' />
      <text tags='sc-byline' text=' ' font-size='2.9' color='#CCCCCC' align='Left' pref-width='68' pref-height='3.4' rich-text='true' word-wrapping='false' overflow-mode='Ellipsis' />
      <horizontal spacing='0.2' child-expand-width='false' child-align='MiddleLeft' pad-top='1' pref-height='8.2'>
        <vertical spacing='0.1' pref-width='8.2' child-align='MiddleCenter' hover-hint='Length'>
          <image tags='sc-icon-length' src='#ClockIcon' pref-width='3.1' pref-height='3.1' preserve-aspect='true' />
          <text tags='sc-stat-length' text='–' font-size='2.4' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
        </vertical>
        <vertical spacing='0.1' pref-width='8.2' child-align='MiddleCenter' hover-hint='Beats per minute'>
          <image tags='sc-icon-bpm' src='#MetronomeIcon' pref-width='3.1' pref-height='3.1' preserve-aspect='true' />
          <text tags='sc-stat-bpm' text='–' font-size='2.4' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
        </vertical>
        <vertical spacing='0.1' pref-width='8.2' child-align='MiddleCenter' hover-hint='Notes per second'>
          <image tags='sc-icon-nps' src='#NPSIcon' pref-width='3.1' pref-height='3.1' preserve-aspect='true' />
          <text tags='sc-stat-nps' text='–' font-size='2.4' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
        </vertical>
        <vertical spacing='0.1' pref-width='8.2' child-align='MiddleCenter' hover-hint='Note jump speed'>
          <image tags='sc-icon-njs' src='#FastNotesIcon' pref-width='3.1' pref-height='3.1' preserve-aspect='true' />
          <text tags='sc-stat-njs' text='–' font-size='2.4' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
        </vertical>
        <vertical spacing='0.1' pref-width='8.2' child-align='MiddleCenter' hover-hint='Note jump offset'>
          <image tags='sc-icon-offset' src='#NoteJumpOffsetIcon' pref-width='3.1' pref-height='3.1' preserve-aspect='true' />
          <text tags='sc-stat-offset' text='–' font-size='2.4' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
        </vertical>
        <vertical spacing='0.1' pref-width='8.2' child-align='MiddleCenter' hover-hint='Notes'>
          <image tags='sc-icon-notes' src='#GameNoteIcon' pref-width='3.1' pref-height='3.1' preserve-aspect='true' />
          <text tags='sc-stat-notes' text='–' font-size='2.4' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
        </vertical>
        <vertical spacing='0.1' pref-width='8.2' child-align='MiddleCenter' hover-hint='Walls'>
          <image tags='sc-icon-walls' src='#ObstacleIcon' pref-width='3.1' pref-height='3.1' preserve-aspect='true' />
          <text tags='sc-stat-walls' text='–' font-size='2.4' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
        </vertical>
        <vertical spacing='0.1' pref-width='8.2' child-align='MiddleCenter' hover-hint='Bombs'>
          <image tags='sc-icon-bombs' src='#BombIcon' pref-width='3.1' pref-height='3.1' preserve-aspect='true' />
          <text tags='sc-stat-bombs' text='–' font-size='2.4' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
        </vertical>
      </horizontal>
    </vertical>
  </horizontal>
  <text tags='sc-diff' text=' ' font-size='3.2' color='#00E5FF' align='Center' pref-width='85' pref-height='4.0' word-wrapping='false' overflow-mode='Ellipsis' />
</vertical>
)xml";

constexpr std::string_view kLobbyStatusBarBsml = R"xml(
<vertical pad='0' spacing='1.2' child-control-height='true' child-expand-height='false'
          child-align='UpperCenter' pref-width='98'>
  <horizontal tags='sb-card' bg='round-rect-panel' background-color='#000000' background-alpha='0.58'
              pad-left='3' pad-right='3' pad-top='1' pad-bottom='1'
              pref-width='96' child-align='MiddleCenter'>
    <text tags='sb-text' text=' ' font-size='2.9' color='#EEEEEE' align='Center' pref-width='88' rich-text='true' word-wrapping='true' />
  </horizontal>
  <horizontal tags='sb-run-row' spacing='2.5' child-expand-width='false' child-align='MiddleCenter' pref-height='7'>
    <button tags='sb-btn-join' text='Join' pref-width='24' pref-height='6.8' font-size='3.2'
            hover-hint='Join the running song at the current position (no leaderboard upload)' />
    <button tags='sb-btn-watch' text='Watch' pref-width='24' pref-height='6.8' font-size='3.2'
            hover-hint='Watch a player of the running song (live replay)' />
  </horizontal>
</vertical>
)xml";

std::string joinCsv(const std::vector<std::string>& items) {
    std::string out;
    for (std::size_t i = 0; i < items.size(); ++i) {
        if (i > 0) out += ", ";
        out += items[i];
    }
    return out;
}

std::vector<std::string> splitCsv(const std::string& raw) {
    std::vector<std::string> ids;
    std::stringstream ss(raw);
    std::string item;
    while (std::getline(ss, item, ',')) {
        std::size_t a = item.find_first_not_of(" \t\r\n");
        if (a == std::string::npos) continue;
        std::size_t b = item.find_last_not_of(" \t\r\n");
        ids.push_back(item.substr(a, b - a + 1));
    }
    return ids;
}

std::string nameOfPlayer(const xc::multiplayer::RoomSnapshot& snap, int32_t playerId) {
    if (const auto* p = snap.findPlayer(playerId)) {
        if (!p->info.name.empty()) return p->info.name;
    }
    return "Player " + std::to_string(playerId);
}

constexpr std::string_view kTitleQuickBarBsml = R"xml(
<horizontal spacing='1.5' child-expand-width='false' child-align='MiddleLeft' pref-height='8'>
  <icon-button tags='tb-code' icon='#ArcVisibilityIcon' pref-width='8' pref-height='8' pad='0' hover-hint='Show / hide room code in title bar' />
  <icon-button tags='tb-reroll' icon='#RandomIcon' pref-width='8' pref-height='8' pad='0' hover-hint='Generate new room code' />
  <icon-button tags='tb-public' icon='#LockIcon' pref-width='8' pref-height='8' pad='0' hover-hint='Room is private — click to make public' />
</horizontal>
)xml";

void hideHostPlayerModal(bool animated = false) noexcept {
    try {
        gHostModalVisible = false;
        gHostModalTargetId = 0;
        if (gHostPlayerModal.isAlive()) {
            auto* hmModal = static_cast<HMUI::ModalView*>(gHostPlayerModal.ptr());
            if (hmModal && hmModal->_isShown) {
                hmModal->Hide(animated, nullptr);
            }
        }
    } catch (...) {
    }
}

void setHostAction(HostAction action) {
    gHostAction = action;
    gHostActionAfterMs = xc::multiplayer::MultiplayerSession::nowMonoMs() + 300;
    if (gHostActionRow.isAlive()) gHostActionRow->SetActive(action == HostAction::None);
    if (gHostConfirmRow.isAlive()) gHostConfirmRow->SetActive(action != HostAction::None);
    if (gHostConfirmBtn.isAlive()) {
        setButtonText(gHostConfirmBtn.ptr(), action == HostAction::Kick ? "Confirm kick" :
            action == HostAction::Ban ? "Confirm ban" : "Confirm transfer");
    }
}

void requestHostAction(HostAction action) {
    if (gHostModalVisible && gHostAction == HostAction::None &&
        xc::multiplayer::MultiplayerSession::nowMonoMs() >= gHostActionAfterMs) setHostAction(action);
}

void confirmHostAction() {
    if (!gHostModalVisible || xc::multiplayer::MultiplayerSession::nowMonoMs() < gHostActionAfterMs) return;
    auto& bridge = MultiplayerBridge::instance();
    const auto snap = bridge.roomSnapshot();
    const int32_t target = gHostModalTargetId;
    const auto action = gHostAction;
    hideHostPlayerModal(false);
    if (!snap.isHost() || target == 0 || target == snap.localPlayerId || !snap.findPlayer(target)) return;
    switch (action) {
        case HostAction::Transfer: bridge.transferHost(target); break;
        case HostAction::Kick: bridge.kickPlayer(target); break;
        case HostAction::Ban: bridge.banPlayer(target); break;
        case HostAction::None: break;
    }
}

void updateHostPlayerModalContent(const xc::multiplayer::RoomSnapshot& snap, int32_t targetId) noexcept {
    try {
        const auto* target = snap.findPlayer(targetId);
        if (!target) {
            hideHostPlayerModal(false);
            return;
        }
        std::string rawName = target->info.name.empty() ? ("Player " + std::to_string(targetId)) : target->info.name;
        // Keep the action target visible even with a long display name.
        std::size_t end = 0;
        for (int chars = 0; chars < 21 && end < rawName.size(); ++chars) {
            ++end;
            while (end < rawName.size() && (static_cast<unsigned char>(rawName[end]) & 0xC0) == 0x80) ++end;
        }
        if (end < rawName.size()) rawName = rawName.substr(0, end) + "…";
        std::string badge;
        if (targetId == snap.hostPlayerId) {
            badge = "<color=#00E5FF>Host</color>";
        } else if (snap.phase == xc::protocol::RoomPhase::Playing &&
                   std::find(snap.currentParticipants.begin(), snap.currentParticipants.end(), targetId) != snap.currentParticipants.end()) {
            badge = "<color=#55CCFF>Playing</color>";
        } else if (snap.phase == xc::protocol::RoomPhase::Loading &&
                   std::find(snap.currentParticipants.begin(), snap.currentParticipants.end(), targetId) != snap.currentParticipants.end()) {
            badge = "<color=#FFD54F>Loading</color>";
        } else if (target->isReady) {
            badge = "<color=#7CFC8A>Ready</color>";
        } else {
            badge = "<color=#FFD54F>Not Ready</color>";
        }
        if (gHostModalNameText.isAlive()) {
            gHostModalNameText->set_text("<b>" + escapePlayerNameForTmp(rawName) + "</b>  <size=75%>[" + badge + "]</size>");
        }

        std::string pingStr = "<color=#AAAAAA>– ms</color>";
        if (auto pit = snap.playerPingsMs.find(targetId); pit != snap.playerPingsMs.end()) {
            int ms = static_cast<int>(pit->second);
            pingStr = "<color=#" + std::string(pingColorHex(ms)) + ">" + std::to_string(ms) + " ms</color>";
        }

        std::string mapStr;
        if (snap.violatesRules(targetId)) {
            mapStr = "<color=#FF5A5A>Forbidden mods</color>";
        } else if (!snap.selection.has_value()) {
            mapStr = "<color=#AAAAAA>No song selected</color>";
        } else {
            switch (target->mapAvailability) {
                case xc::protocol::MapAvailability::Ready:
                    mapStr = "<color=#7CFC8A>Ready</color>";
                    break;
                case xc::protocol::MapAvailability::Downloading: {
                    auto dit = snap.downloadPercent.find(targetId);
                    int pct = (dit != snap.downloadPercent.end()) ? dit->second : 0;
                    mapStr = "<color=#00E5FF>Downloading " + std::to_string(pct) + "%</color>";
                    break;
                }
                case xc::protocol::MapAvailability::NeedsDownload:
                    mapStr = "<color=#FFD54F>Needs DL</color>";
                    break;
                case xc::protocol::MapAvailability::MissingMods:
                    mapStr = "<color=#FF5A5A>Missing mods</color>";
                    break;
                case xc::protocol::MapAvailability::Unavailable:
                    mapStr = "<color=#FF9800>No map</color>";
                    break;
                default:
                    mapStr = "<color=#AAAAAA>Checking…</color>";
                    break;
            }
        }
        if (gHostModalStatusText.isAlive()) {
            gHostModalStatusText->set_text("Ping: " + pingStr + "   ·   Map: " + mapStr);
        }

        std::string sugStr = "<color=#999999>No beatmap suggested</color>";
        if (auto sit = snap.suggestions.find(targetId); sit != snap.suggestions.end() && sit->second.level.has_value()) {
            const auto& sl = *sit->second.level;
            std::string title = sl.songName.empty() ? sl.level.levelId : sl.songName;
            sugStr = "Suggested: <b>" + escapePlayerNameForTmp(title) +
                     "</b>  <color=#00E5FF>(" + std::string(diffLabel(sl.level.difficulty)) + ")</color>";
        }
        if (gHostModalSugText.isAlive()) {
            gHostModalSugText->set_text(sugStr);
        }
    } catch (...) {
    }
}

void openHostPlayerModal(int32_t targetId) noexcept {
    try {
        auto snap = MultiplayerBridge::instance().roomSnapshot();
        if (!snap.inRoom || !snap.isHost() || targetId == 0 || targetId == snap.localPlayerId) {
            return;
        }
        if (!snap.findPlayer(targetId) || !gLobbySetup.isAlive()) {
            return;
        }
        auto* parentVc = static_cast<HMUI::ViewController*>(gLobbySetup.ptr());
        if (!parentVc || !parentVc->get_isActiveAndEnabled() || parentVc->get_isInTransition() ||
            safePtr(parentVc->get_screen()) == nullptr) {
            return;
        }

        if (!gHostPlayerModal.isAlive()) {
            auto* modal = BSML::Lite::CreateModal(
                gLobbySetup->get_transform(),
                UnityEngine::Vector2(0.0f, 0.0f),
                UnityEngine::Vector2(86.0f, 54.0f),
                []() {
                    gHostModalVisible = false;
                    gHostModalTargetId = 0;
                },
                true);
            if (!modal) return;
            modal->moveToCenter = true;
            auto parser = parseBsml(kHostPlayerModalBsml, modal->get_transform(), nullptr, 0.0f);
            if (auto* rootBg = findTaggedComponent<BSML::Backgroundable>(parser, "hm-root-bg")) {
                if (rootBg->background) {
                    rootBg->background->set_color(UnityEngine::Color(0.03f, 0.05f, 0.09f, 0.92f));
                    rootBg->background->set_gradient(false);
                }
            }
            if (auto* sugBg = findTaggedComponent<BSML::Backgroundable>(parser, "hm-sug-box")) {
                if (sugBg->background) {
                    sugBg->background->set_color(UnityEngine::Color(0.0f, 0.0f, 0.0f, 0.53f));
                    sugBg->background->set_gradient(false);
                }
            }
            gHostModalNameText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "hm-name");
            gHostModalStatusText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "hm-status");
            gHostModalSugText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "hm-sug");
            gHostActionRow = findTagged(parser, "hm-actions");
            gHostConfirmRow = findTagged(parser, "hm-confirm");
            gHostConfirmBtn = bindButton(parser, "hm-btn-confirm", confirmHostAction);
            bindButton(parser, "hm-btn-host", []() { requestHostAction(HostAction::Transfer); });
            bindButton(parser, "hm-btn-kick", []() { requestHostAction(HostAction::Kick); });
            if (auto* banBtn = bindButton(parser, "hm-btn-ban", []() { requestHostAction(HostAction::Ban); })) {
                setButtonText(banBtn, "<color=#FF5A5A><b>Ban</b></color>");
                auto borderTr = banBtn->get_transform()->Find("Border");
                if (!borderTr) borderTr = banBtn->get_transform()->Find("Underline");
                if (borderTr) {
                    if (auto* borderImg = borderTr->GetComponent<HMUI::ImageView*>()) {
                        borderImg->set_color(UnityEngine::Color(1.0f, 0.35f, 0.35f, 0.9f));
                    }
                }
            }
            bindButton(parser, "hm-btn-close", []() {
                hideHostPlayerModal(false);
            });
            gHostPlayerModal = modal;
        }

        auto* hmModal = static_cast<HMUI::ModalView*>(gHostPlayerModal.ptr());
        if (!hmModal) return;

        setHostAction(HostAction::None);
        gHostModalTargetId = targetId;
        updateHostPlayerModalContent(snap, targetId);
        if (!hmModal->_isShown) {
            gHostModalVisible = true;
            hmModal->Show(true, true, nullptr);
        } else {
            gHostModalVisible = true;
        }
    } catch (const std::exception& e) {
        UiLog.error("openHostPlayerModal exception: {}", e.what());
    } catch (...) {
    }
}

}  // namespace

NativeLobbyUi& NativeLobbyUi::instance() noexcept {
    static NativeLobbyUi inst;
    return inst;
}

void NativeLobbyUi::installHooks() noexcept {
    if (gNativePlayerListHooksInstalled) return;
    try {
        XC_INSTALL_HOOK(UiLog, ServerPlayerListViewController_DidActivate);
        XC_INSTALL_HOOK(UiLog, ServerPlayerListViewController_DidDeactivate);
        gNativePlayerListHooksInstalled = true;
        UiLog.info("Installed 2 native ServerPlayerListViewController guard hooks (100% pass-through outside XC lobby)");
    } catch (const std::exception& e) {
        UiLog.error("NativeLobbyUi::installHooks exception: {}", e.what());
    } catch (...) {
    }
}

void NativeLobbyUi::setPlayerListGuard(bool active) noexcept {
    gNativePlayerListGuardActive = active;
}

void NativeLobbyUi::attach(GlobalNamespace::LobbySetupViewController* lobbySetup,
                           GlobalNamespace::GameplaySetupViewController* gameplaySetup,
                           GlobalNamespace::ServerPlayerListViewController* playerList,
                           GlobalNamespace::PlatformLeaderboardViewController* leaderboard,
                           HMUI::TitleViewController* titleBar,
                           std::function<void()> onOpenModSettings,
                           std::function<void(bool showLeaderboard)> onSelectRightTab,
                           std::function<void()> onCodeVisibilityChanged) noexcept {
    try {
        gLobbySetup = lobbySetup;
        gGameplaySetup = gameplaySetup;
        gNativePlayerList = playerList;
        gLeaderboard = leaderboard;
        gTitleBar = titleBar;
        gOnOpenModSettings = std::move(onOpenModSettings);
        gOnSelectRightTab = std::move(onSelectRightTab);
        gOnCodeVisChanged = std::move(onCodeVisibilityChanged);

        if (gGameplaySetup.isAlive()) {
            gMpPanel = safePtr(gGameplaySetup->_multiplayerSettingsPanelController);
        }
        if (gLeaderboard.isAlive() && gLeaderboard->_levelStatsView) {
            gLeaderboardStatsFooter = gLeaderboard->_levelStatsView->get_gameObject();
        }

        attachLeftMultiplayerTab();
        attachSongCardAndControls();
        attachDifficultyPicker();
        attachTitleQuickButtons();
        attachRightTabBar();
    } catch (const std::exception& e) {
        UiLog.error("NativeLobbyUi::attach exception: {}", e.what());
    } catch (...) {
    }
}

void NativeLobbyUi::attachLeftMultiplayerTab() noexcept {
    try {
        if (gLeftTabRoot.isAlive() || !gMpPanel.isAlive()) return;

        auto* root = UnityEngine::GameObject::New_ctor("XcLobbyMultiplayerTab");
        if (!root) return;
        auto* rt = root->AddComponent<UnityEngine::RectTransform*>();
        rt->SetParent(gMpPanel->get_transform(), false);
        // Positioned cleanly BELOW Beat Saber's MULTIPLAYER | PLAYER OPTIONS | COLORS tab bar!
        rt->set_anchorMin(UnityEngine::Vector2(0.5f, 1.0f));
        rt->set_anchorMax(UnityEngine::Vector2(0.5f, 1.0f));
        rt->set_pivot(UnityEngine::Vector2(0.5f, 1.0f));
        rt->set_sizeDelta(UnityEngine::Vector2(96.0f, 68.0f));
        rt->set_anchoredPosition(UnityEngine::Vector2(0.0f, -1.5f));
        rt->set_localScale(UnityEngine::Vector3(0.82f, 0.82f, 1.0f));
        rt->set_localRotation(UnityEngine::Quaternion::get_identity());

        auto* le = root->AddComponent<UnityEngine::UI::LayoutElement*>();
        if (le) le->set_ignoreLayout(true);

        auto parser = parseBsml(kLeftTabBsml, rt, nullptr, 0.0f);
        gLtReadOnlyHintObj = findTagged(parser, "lt-readonly-hint");
        if (gLtReadOnlyHintObj.isAlive()) {
            gLtReadOnlyHintObj->SetActive(false);
        }
        bindButton(parser, "lt-btn-settings", []() {
            if (gOnOpenModSettings) gOnOpenModSettings();
        });

        if (auto* scrollBox = findTagged(parser, "lt-scroll-box")) {
            auto* content = createBoundedScrollContent(scrollBox->get_transform().ptr(), 84.0f, 1.2f);
            ensureScrollRectMask(scrollBox->get_transform().ptr());
            if (content) {
                gLtScrollContent = content;
                auto initSnap = MultiplayerBridge::instance().roomSnapshot();
                auto s = initSnap.settings;
                constexpr float kRowH = 7.4f;
                constexpr float kRowW = 82.0f;

                gLtPublic = BSML::Lite::CreateToggle(content, "Public room", s.isPublic, [](bool v) {
                    sendSettingChange([v](auto& st) { st.isPublic = v; });
                });
                fixSettingRow(gLtPublic.ptr(), content, kRowH, kRowW);
                addSettingHoverHint(gLtPublic.ptr(),
                                    "Listed in the server browser; otherwise only joinable with the code");

                static std::array<std::string_view, 3> kLayouts{"Lanes", "Front", "Gallery"};
                gLtLayout = BSML::Lite::CreateDropdown(content, "Players in the song", layoutLabel(s.layout), kLayouts,
                    [](StringW val) {
                        auto l = parseLayoutLabel(static_cast<std::string>(val));
                        sendSettingChange([l](auto& st) { st.layout = l; });
                    });
                fixSettingRow(gLtLayout.ptr(), content, kRowH, kRowW);
                addSettingHoverHint(gLtLayout.ptr(),
                                    "Lanes: own lanes beside you with notes. Front: 50:50 front-left and front-right facing inward, no lanes or notes. Gallery: behind you.");

                static std::array<std::string_view, 4> kPickModes{"Host picks", "Vote", "Round robin", "Random player"};
                gLtPickMode = BSML::Lite::CreateDropdown(content, "Song choice", pickModeLabel(s.songSelection), kPickModes,
                    [](StringW val) {
                        auto pm = parsePickModeLabel(static_cast<std::string>(val));
                        sendSettingChange([pm](auto& st) { st.songSelection = pm; });
                    });
                fixSettingRow(gLtPickMode.ptr(), content, kRowH, kRowW);
                addSettingHoverHint(gLtPickMode.ptr(),
                                    "Host picks · Vote: the most suggested song wins when the host starts · Round robin: players take turns · Random player: a random player picks each round");

                gLtPerDiff = BSML::Lite::CreateToggle(content, "Own difficulty per player", s.perPlayerDifficulty, [](bool v) {
                    sendSettingChange([v](auto& st) { st.perPlayerDifficulty = v; });
                });
                fixSettingRow(gLtPerDiff.ptr(), content, kRowH, kRowW);
                addSettingHoverHint(gLtPerDiff.ptr(),
                                    "Everybody may choose their own difficulty of the song in the lobby");

                gLtPerMods = BSML::Lite::CreateToggle(content, "Own modifiers per player", s.perPlayerModifiers, [](bool v) {
                    sendSettingChange([v](auto& st) { st.perPlayerModifiers = v; });
                });
                fixSettingRow(gLtPerMods.ptr(), content, kRowH, kRowW);
                addSettingHoverHint(gLtPerMods.ptr(),
                                    "Everybody may use own modifiers (song speed always stays the room's)");

                gLtCountdown = BSML::Lite::CreateIncrementSetting(
                    content, "Countdown", 0, 1.0f, static_cast<float>(s.countdownSec), 0.0f, 30.0f,
                    [](float v) {
                        uint8_t sec = static_cast<uint8_t>(std::clamp(static_cast<int>(std::round(v)), 0, 30));
                        sendSettingChange([sec](auto& st) { st.countdownSec = sec; });
                    });
                if (gLtCountdown.isAlive()) {
                    gLtCountdown->formatter = [](float v) -> StringW {
                        return std::to_string(static_cast<int>(std::round(v))) + " s";
                    };
                }
                fixSettingRow(gLtCountdown.ptr(), content, kRowH, kRowW);
                addSettingHoverHint(gLtCountdown.ptr(), "Lobby countdown once everybody has the map");

                gLtSkipResults = BSML::Lite::CreateToggle(content, "Skip results", s.skipResults, [](bool v) {
                    sendSettingChange([v](auto& st) { st.skipResults = v; });
                });
                fixSettingRow(gLtSkipResults.ptr(), content, kRowH, kRowW);
                addSettingHoverHint(gLtSkipResults.ptr(),
                                    "Go straight back to the lobby after a song instead of showing the results screen");

                gLtResultsWait = BSML::Lite::CreateIncrementSetting(
                    content, "Results wait", 0, 5.0f, static_cast<float>(s.resultsTimeoutSec), 0.0f, 120.0f,
                    [](float v) {
                        uint8_t sec = static_cast<uint8_t>(std::clamp(static_cast<int>(std::round(v)), 0, 120));
                        sendSettingChange([sec](auto& st) { st.resultsTimeoutSec = sec; });
                    });
                if (gLtResultsWait.isAlive()) {
                    gLtResultsWait->formatter = [](float v) -> StringW {
                        return std::to_string(static_cast<int>(std::round(v))) + " s";
                    };
                }
                fixSettingRow(gLtResultsWait.ptr(), content, kRowH, kRowW);
                addSettingHoverHint(gLtResultsWait.ptr(),
                                    "How long to wait for slower players after the first one finished");

                gLtSubmission = BSML::Lite::CreateToggle(content, "Leaderboard upload", s.allowScoreSubmission, [](bool v) {
                    sendSettingChange([v](auto& st) { st.allowScoreSubmission = v; });
                });
                fixSettingRow(gLtSubmission.ptr(), content, kRowH, kRowW);
                addSettingHoverHint(gLtSubmission.ptr(),
                                    "Allow BeatLeader/ScoreSaber uploads of normal rounds (never for jump-in, pauses or spectating)");

                gLtBlockedMods = BSML::Lite::CreateStringSetting(
                    content, "Blocked mods", joinCsv(initSnap.forbiddenModIds), [](StringW val) {
                        if (gLtSyncing) return;
                        auto cur = MultiplayerBridge::instance().roomSnapshot();
                        if (!cur.inRoom || !cur.isHost()) return;
                        MultiplayerBridge::instance().updateRules(splitCsv(static_cast<std::string>(val)));
                    });
                fixSettingRow(gLtBlockedMods.ptr(), content, kRowH, kRowW);
                addSettingHoverHint(gLtBlockedMods.ptr(),
                                    "Mods that must be off to get ready (mod IDs, comma separated, e.g. IntroSkip)");
            }
        }

        root->SetActive(false);
        gLeftTabRoot = root;
    } catch (const std::exception& e) {
        UiLog.error("attachLeftMultiplayerTab exception: {}", e.what());
    } catch (...) {
    }
}

void NativeLobbyUi::attachSongCardAndControls() noexcept {
    try {
        if (!gLobbySetup.isAlive()) return;
        auto lobbyRt = gLobbySetup->get_rectTransform();
        if (!lobbyRt) return;

        // 1. Floating PC SongCard above the lobby title bar (exact PC SongCard.cs placement!)
        if (!gSongCardRoot.isAlive()) {
            auto* root = UnityEngine::GameObject::New_ctor("XcSongCard");
            auto* rt = root->AddComponent<UnityEngine::RectTransform*>();
            rt->SetParent(lobbyRt, false);
            rt->set_anchorMin(UnityEngine::Vector2(0.5f, 1.0f));
            rt->set_anchorMax(UnityEngine::Vector2(0.5f, 1.0f));
            rt->set_pivot(UnityEngine::Vector2(0.5f, 0.0f));
            rt->set_anchoredPosition(UnityEngine::Vector2(0.0f, 12.0f));
            rt->set_sizeDelta(UnityEngine::Vector2(92.0f, 28.0f));
            rt->set_localScale(UnityEngine::Vector3::get_one());
            rt->set_localRotation(UnityEngine::Quaternion::get_identity());
            auto* le = root->AddComponent<UnityEngine::UI::LayoutElement*>();
            if (le) le->set_ignoreLayout(true);

            auto parser = parseBsml(kFloatingSongCardBsml, rt, nullptr, 0.80f);
            gScCover = findTaggedComponent<HMUI::ImageView>(parser, "sc-cover");
            if (gScCover.isAlive()) {
                gScCover->set_sprite(nullptr);
                gScCover->get_gameObject()->SetActive(false);
            }
            gScTitle = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "sc-title");
            gScByline = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "sc-byline");
            gScStatLength = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "sc-stat-length");
            gScStatBpm = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "sc-stat-bpm");
            gScStatNps = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "sc-stat-nps");
            gScStatNjs = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "sc-stat-njs");
            gScStatOffset = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "sc-stat-offset");
            gScStatNotes = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "sc-stat-notes");
            gScStatWalls = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "sc-stat-walls");
            gScStatBombs = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "sc-stat-bombs");
            gScDiff = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "sc-diff");

            // Ensure all 8 native Beat Saber stat icons are bound cleanly via BSML::Utilities::SetImage.
            static constexpr std::array<std::pair<const char*, const char*>, 8> kStatIcons{{
                {"sc-icon-length", "#ClockIcon"},
                {"sc-icon-bpm", "#MetronomeIcon"},
                {"sc-icon-nps", "#NPSIcon"},
                {"sc-icon-njs", "#FastNotesIcon"},
                {"sc-icon-offset", "#NoteJumpOffsetIcon"},
                {"sc-icon-notes", "#GameNoteIcon"},
                {"sc-icon-walls", "#ObstacleIcon"},
                {"sc-icon-bombs", "#BombIcon"},
            }};
            for (const auto& [tag, spriteName] : kStatIcons) {
                if (auto* img = findTaggedComponent<UnityEngine::UI::Image>(parser, tag)) {
                    BSML::Utilities::SetImage(img, spriteName);
                }
            }

            root->SetActive(false);
            gSongCardRoot = root;
        }

        // 2. Compact XC status / Join / Watch controls dynamically positioned below Beat Saber's Start/Cancel button
        if (!gStatusBarRoot.isAlive()) {
            auto* root = UnityEngine::GameObject::New_ctor("XcLobbyStatusBar");
            auto* rt = root->AddComponent<UnityEngine::RectTransform*>();
            rt->SetParent(lobbyRt, false);
            rt->set_anchorMin(UnityEngine::Vector2(0.5f, 1.0f));
            rt->set_anchorMax(UnityEngine::Vector2(0.5f, 1.0f));
            rt->set_pivot(UnityEngine::Vector2(0.5f, 1.0f));
            rt->set_anchoredPosition(UnityEngine::Vector2(0.0f, -54.0f));
            rt->set_sizeDelta(UnityEngine::Vector2(98.0f, 24.0f));
            rt->set_localScale(UnityEngine::Vector3::get_one());
            rt->set_localRotation(UnityEngine::Quaternion::get_identity());
            auto* le = root->AddComponent<UnityEngine::UI::LayoutElement*>();
            if (le) le->set_ignoreLayout(true);

            auto parser = parseBsml(kLobbyStatusBarBsml, rt, nullptr, 0.56f);
            gStatusBarCard = findTagged(parser, "sb-card");
            gStatusBarText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "sb-text");
            gRunningBtnsRow = findTagged(parser, "sb-run-row");
            gBtnJoinRound = bindButton(parser, "sb-btn-join", []() {
                MultiplayerBridge::instance().joinRunningRound();
            });
            gBtnWatchRound = bindButton(parser, "sb-btn-watch", []() {
                MultiplayerBridge::instance().startSpectating();
            });
            if (gStatusBarCard.isAlive()) gStatusBarCard->SetActive(false);
            if (gRunningBtnsRow.isAlive()) gRunningBtnsRow->SetActive(false);
            root->SetActive(false);
            gStatusBarRoot = root;
        }
    } catch (const std::exception& e) {
        UiLog.error("attachSongCardAndControls exception: {}", e.what());
    } catch (...) {
    }
}

void NativeLobbyUi::attachDifficultyPicker() noexcept {
    try {
        if (gDiffPickerRoot.isAlive() || !gLobbySetup.isAlive()) return;
        auto lobbyRt = gLobbySetup->get_rectTransform();
        if (!lobbyRt) return;

        auto* root = UnityEngine::GameObject::New_ctor("XcDifficultyPicker");
        if (!root) return;
        auto* rt = root->AddComponent<UnityEngine::RectTransform*>();
        rt->SetParent(lobbyRt, false);
        rt->set_anchorMin(UnityEngine::Vector2(0.5f, 0.5f));
        rt->set_anchorMax(UnityEngine::Vector2(0.5f, 0.5f));
        rt->set_pivot(UnityEngine::Vector2(0.5f, 0.5f));
        rt->set_sizeDelta(UnityEngine::Vector2(80.0f, 6.0f));
        rt->set_localScale(UnityEngine::Vector3::get_one());
        rt->set_localRotation(UnityEngine::Quaternion::get_identity());
        auto* le = root->AddComponent<UnityEngine::UI::LayoutElement*>();
        if (le) le->set_ignoreLayout(true);
        auto* cg = root->AddComponent<UnityEngine::CanvasGroup*>();

        // Translucent panel matching Beat Saber's modifier bar above (exact PC DifficultyPicker.cs).
        auto* bgObj = UnityEngine::GameObject::New_ctor("BG");
        if (bgObj) {
            auto* bgRt = bgObj->AddComponent<UnityEngine::RectTransform*>();
            bgRt->SetParent(rt, false);
            bgRt->set_anchorMin(UnityEngine::Vector2(0.0f, 0.0f));
            bgRt->set_anchorMax(UnityEngine::Vector2(1.0f, 1.0f));
            bgRt->set_offsetMin(UnityEngine::Vector2(0.0f, 0.0f));
            bgRt->set_offsetMax(UnityEngine::Vector2(0.0f, 0.0f));
            auto* img = bgObj->AddComponent<HMUI::ImageView*>();
            if (img) {
                img->set_raycastTarget(false);
                img->set_color(UnityEngine::Color(0.0f, 0.0f, 0.0f, 0.55f));
                // Copy exact sprite/gradient/material from Beat Saber's modifier bar above!
                if (auto* msv = safePtr(gLobbySetup->_modifiersSelectionView)) {
                    auto imgs = msv->GetComponentsInChildren<HMUI::ImageView*>(true);
                    HMUI::ImageView* best = nullptr;
                    float bestArea = 0.0f;
                    if (imgs) {
                        for (int i = 0; i < static_cast<int>(imgs.size()); ++i) {
                            auto* cand = imgs[i];
                            if (!cand) continue;
                            auto crt = cand->get_rectTransform();
                            if (!crt) continue;
                            auto r = crt->get_rect();
                            float area = std::fabs(r.get_width() * r.get_height());
                            bool nameMatch = cand->get_gameObject()->get_name() &&
                                             static_cast<std::string>(cand->get_gameObject()->get_name()).find("BG") != std::string::npos;
                            if ((r.get_width() >= 30.0f || nameMatch) && area >= bestArea) {
                                bestArea = area;
                                best = cand;
                            }
                        }
                    }
                    if (best) {
                        img->set_sprite(best->get_sprite());
                        img->set_material(best->get_material());
                        img->set_color(best->get_color());
                        img->set_type(best->get_type());
                        img->set_pixelsPerUnitMultiplier(best->get_pixelsPerUnitMultiplier());
                        img->set_gradient(best->get_gradient());
                        img->set_color0(best->get_color0());
                        img->set_color1(best->get_color1());
                    }
                }
                gDiffPickerBg = img;
            }
        }

        static std::array<std::string_view, 1> kInit{"-"};
        auto* segs = BSML::Lite::CreateTextSegmentedControl(
            rt, UnityEngine::Vector2(0.0f, 0.0f), UnityEngine::Vector2(80.0f, 6.0f),
            std::span<std::string_view>(kInit),
            [](int idx) {
                try {
                    if (gDiffPickerSyncing) return;
                    if (idx < 0 || idx >= static_cast<int>(gDiffPickerShown.size())) return;
                    auto snap = MultiplayerBridge::instance().roomSnapshot();
                    if (!snap.inRoom || !snap.selection.has_value()) return;
                    if (snap.phase != xc::protocol::RoomPhase::Lobby ||
                        snap.startStage != xc::protocol::StartStage::None) {
                        return;
                    }
                    xc::protocol::Difficulty picked = gDiffPickerShown[static_cast<std::size_t>(idx)];
                    if (!snap.isHost()) {
                        if (snap.settings.perPlayerDifficulty) {
                            xc::protocol::PlayerOptions opts;
                            if (auto it = snap.playerOptions.find(snap.localPlayerId);
                                it != snap.playerOptions.end()) {
                                opts = it->second;
                            }
                            if (!opts.hasDifficulty || opts.difficulty != picked) {
                                opts.hasDifficulty = true;
                                opts.difficulty = picked;
                                MultiplayerBridge::instance().setPlayerOptions(opts);
                            }
                        }
                        return;
                    }
                    if (picked == snap.selection->level.difficulty) return;
                    auto nextSel = *snap.selection;
                    nextSel.level.difficulty = picked;
                    MultiplayerBridge::instance().selectLevel(nextSel);
                } catch (...) {
                }
            });
        if (segs) {
            if (auto* srt = segs->GetComponent<UnityEngine::RectTransform*>()) {
                srt->set_anchorMin(UnityEngine::Vector2(0.0f, 0.0f));
                srt->set_anchorMax(UnityEngine::Vector2(1.0f, 1.0f));
                srt->set_offsetMin(UnityEngine::Vector2(0.0f, 0.0f));
                srt->set_offsetMax(UnityEngine::Vector2(0.0f, 0.0f));
            }
            gDiffPickerSegs = segs;
        }

        root->SetActive(false);
        gDiffPickerRoot = root;
        gDiffPickerGroup = cg;
    } catch (const std::exception& e) {
        UiLog.error("attachDifficultyPicker exception: {}", e.what());
    } catch (...) {
    }
}

void NativeLobbyUi::attachTitleQuickButtons() noexcept {
    try {
        if (gTitleIconsRoot.isAlive() || !gTitleBar.isAlive()) return;
        auto titleRt = gTitleBar->get_rectTransform();
        if (!titleRt) return;

        auto* root = UnityEngine::GameObject::New_ctor("XcTitleQuickIcons");
        auto* rt = root->AddComponent<UnityEngine::RectTransform*>();
        rt->SetParent(titleRt, false);
        // Exact PC LobbyControlsPanel.cs placement: pivot left-middle at x=+44 so icons sit
        // cleanly to the right of the centered title text with ZERO overlap!
        rt->set_anchorMin(UnityEngine::Vector2(0.5f, 0.5f));
        rt->set_anchorMax(UnityEngine::Vector2(0.5f, 0.5f));
        rt->set_pivot(UnityEngine::Vector2(0.0f, 0.5f));
        rt->set_anchoredPosition(UnityEngine::Vector2(44.0f, 0.0f));
        rt->set_sizeDelta(UnityEngine::Vector2(28.0f, 8.0f));
        rt->set_localScale(UnityEngine::Vector3::get_one());
        rt->set_localRotation(UnityEngine::Quaternion::get_identity());
        auto* le = root->AddComponent<UnityEngine::UI::LayoutElement*>();
        if (le) le->set_ignoreLayout(true);

        auto parser = parseBsml(kTitleQuickBarBsml, rt, nullptr, 0.0f);
        gBtnToggleCode = bindButton(parser, "tb-code", []() {
            gCodeVisible = !gCodeVisible;
            if (gOnCodeVisChanged) gOnCodeVisChanged();
        });
        gBtnRerollCode = bindButton(parser, "tb-reroll", []() {
            MultiplayerBridge::instance().rerollCode();
        });
        gBtnTogglePublic = bindButton(parser, "tb-public", []() {
            auto snap = MultiplayerBridge::instance().roomSnapshot();
            if (!snap.inRoom || !snap.isHost()) return;
            auto s = snap.settings;
            s.isPublic = !s.isPublic;
            MultiplayerBridge::instance().updateRoomSettings(s);
        });
        gIconTogglePublic = findTaggedComponent<BSML::ButtonIconImage>(parser, "tb-public");
        if (gBtnTogglePublic.isAlive()) {
            auto* hh = gBtnTogglePublic->GetComponent<HMUI::HoverHint*>();
            if (!hh) hh = gBtnTogglePublic->GetComponentInChildren<HMUI::HoverHint*>(true);
            if (!hh) hh = BSML::Lite::AddHoverHint(gBtnTogglePublic->get_gameObject(), "Room is private — click to make public");
            gHintTogglePublic = hh;
        }
        gLastPublicIconState = -1;

        // Keep quick icons crisp and cleanly framed INSIDE their 8x8 buttons (Quest BSML icon-button
        // already fills the button rect at scale 1.0; scaling to 1.5x overflows outside the button frame).
        auto btns = root->GetComponentsInChildren<UnityEngine::UI::Button*>(true);
        if (btns) {
            for (int i = 0; i < btns.size(); ++i) {
                auto* b = btns[i];
                if (!b) continue;
                auto content = b->get_transform()->Find("Content");
                if (content) {
                    if (auto* lg = content->GetComponent<UnityEngine::UI::LayoutGroup*>()) {
                        lg->set_padding(UnityEngine::RectOffset::New_ctor(1, 1, 1, 1));
                    }
                }
                auto icon = content ? content->Find("Icon") : b->get_transform()->Find("Icon");
                if (icon) {
                    icon->set_localScale(UnityEngine::Vector3(0.95f, 0.95f, 1.0f));
                }
            }
        }

        root->SetActive(false);
        gTitleIconsRoot = root;
    } catch (const std::exception& e) {
        UiLog.error("attachTitleQuickButtons exception: {}", e.what());
    } catch (...) {
    }
}

void NativeLobbyUi::attachRightTabBar() noexcept {
    try {
        if (gRightTabRoot.isAlive()) return;
        UnityEngine::RectTransform* initialHost = nullptr;
        if (gNativePlayerList.isAlive()) {
            initialHost = safePtr(gNativePlayerList->get_rectTransform());
        } else if (gLeaderboard.isAlive()) {
            initialHost = safePtr(gLeaderboard->get_rectTransform());
        }
        if (!initialHost) return;

        auto* root = UnityEngine::GameObject::New_ctor("XcLobbyRightTabs");
        auto* rt = root->AddComponent<UnityEngine::RectTransform*>();
        rt->SetParent(initialHost, false);
        rt->set_anchorMin(UnityEngine::Vector2(0.5f, 0.0f));
        rt->set_anchorMax(UnityEngine::Vector2(0.5f, 0.0f));
        rt->set_pivot(UnityEngine::Vector2(0.5f, 0.0f));
        rt->set_anchoredPosition(UnityEngine::Vector2(0.0f, 1.5f));
        rt->set_sizeDelta(UnityEngine::Vector2(64.0f, 7.5f));
        rt->set_localScale(UnityEngine::Vector3::get_one());
        rt->set_localRotation(UnityEngine::Quaternion::get_identity());
        auto* le = root->AddComponent<UnityEngine::UI::LayoutElement*>();
        if (le) le->set_ignoreLayout(true);

        static std::array<std::string_view, 2> kInitTabs{"Lobby", "Global"};
        auto* segs = BSML::Lite::CreateTextSegmentedControl(
            rt, UnityEngine::Vector2(0.0f, 0.0f), UnityEngine::Vector2(64.0f, 7.5f),
            std::span<std::string_view>(kInitTabs),
            [](int idx) {
                try {
                    if (gRightTabSyncing) return;
                    if (idx == 1) {
                        auto snap = MultiplayerBridge::instance().roomSnapshot();
                        if (snap.selection.has_value()) {
                            if (gOnSelectRightTab) gOnSelectRightTab(true);
                        } else {
                            gRightTabSyncing = true;
                            if (gRightTabSegs.isAlive()) {
                                gRightTabSegs->SelectCellWithNumber(0);
                            }
                            gRightTabSyncing = false;
                        }
                    } else {
                        if (gOnSelectRightTab) gOnSelectRightTab(false);
                    }
                } catch (...) {
                    gRightTabSyncing = false;
                }
            });

        if (segs) {
            if (auto* srt = segs->GetComponent<UnityEngine::RectTransform*>()) {
                srt->set_anchorMin(UnityEngine::Vector2(0.0f, 0.0f));
                srt->set_anchorMax(UnityEngine::Vector2(1.0f, 1.0f));
                srt->set_offsetMin(UnityEngine::Vector2(0.0f, 0.0f));
                srt->set_offsetMax(UnityEngine::Vector2(0.0f, 0.0f));
            }

            // Exact 1:1 port of PC LobbyRightTabBar.ApplyTabStyle (clones pill prefabs from GameplaySetupViewController)
            segs->_hideCellBackground = false;
            HMUI::TextSegmentedControl* tmpl =
                gGameplaySetup.isAlive() ? safePtr(gGameplaySetup->_selectionSegmentedControl) : nullptr;
            if (tmpl) {
                segs->_firstCellPrefab = tmpl->_firstCellPrefab;
                segs->_middleCellPrefab = tmpl->_middleCellPrefab;
                segs->_lastCellPrefab = tmpl->_lastCellPrefab;
                segs->_singleCellPrefab = tmpl->_singleCellPrefab;
                segs->_separatorPrefab = tmpl->_separatorPrefab;
                segs->_fontSize = tmpl->_fontSize;
                segs->_padding = tmpl->_padding;
            }

            if (auto* cells = segs->_cells) {
                for (int i = 0; i < cells->get_Count(); ++i) {
                    if (auto* c = safePtr(cells->get_Item(i))) {
                        if (auto* go = safePtr(c->get_gameObject())) {
                            UnityEngine::Object::DestroyImmediate(go);
                        }
                    }
                }
                cells->Clear();
            }
            if (auto* seps = segs->_separators) {
                for (int i = 0; i < seps->get_Count(); ++i) {
                    if (auto* go = safePtr(seps->get_Item(i))) {
                        UnityEngine::Object::DestroyImmediate(go);
                    }
                }
                seps->Clear();
            }
            if (auto* pools = segs->_reusableCellPools) {
                pools->Clear();
            }
            if (auto* map = segs->_cellToPrefabMap) {
                map->Clear();
            }

            auto* list = System::Collections::Generic::List_1<StringW>::New_ctor();
            list->Add(StringW("Lobby"));
            list->Add(StringW("Global"));
            gRightTabSyncing = true;
            segs->SetTexts(list->i___System__Collections__Generic__IReadOnlyList_1_T_(), nullptr);
            segs->SelectCellWithNumber(0);
            gRightTabSyncing = false;
            gRightTabSegs = segs;
        }

        root->SetActive(false);
        gRightTabRoot = root;
    } catch (const std::exception& e) {
        gRightTabSyncing = false;
        UiLog.error("attachRightTabBar exception: {}", e.what());
    } catch (...) {
        gRightTabSyncing = false;
    }
}

void NativeLobbyUi::subscribePlayerTableEvents(bool on) noexcept {
    try {
        if (on && gTableEventsSubscribed) return;
        if (!on && !gTableEventsSubscribed) return;
        auto* table = gNativePlayerList.isAlive() ? safePtr(gNativePlayerList->_gameServerPlayersTableView) : nullptr;
        if (on) {
            if (!table) return;
            auto* kickDel = custom_types::MakeDelegate<System::Action_1<StringW>*>(
                std::function<void(StringW)>([](StringW userId) {
                    try {
                        if (!userId) return;
                        int32_t pid = std::stoi(static_cast<std::string>(userId));
                        auto snap = MultiplayerBridge::instance().roomSnapshot();
                        if (snap.inRoom && snap.isHost() && pid != snap.localPlayerId) {
                            openHostPlayerModal(pid);
                        }
                    } catch (...) {
                    }
                }));
            auto* selectRowDel = custom_types::MakeDelegate<System::Action_2<UnityW<HMUI::TableView>, int32_t>*>(
                std::function<void(UnityW<HMUI::TableView>, int32_t)>([](UnityW<HMUI::TableView> tvW, int32_t idx) {
                    try {
                        if (auto* tv = safePtr(tvW)) {
                            tv->ClearSelection();
                        }
                        if (idx < 0 || static_cast<std::size_t>(idx) >= gPlayerRowIds.size()) return;
                        int32_t pid = gPlayerRowIds[static_cast<std::size_t>(idx)];
                        auto snap = MultiplayerBridge::instance().roomSnapshot();
                        if (snap.inRoom && snap.isHost() && pid != snap.localPlayerId) {
                            openHostPlayerModal(pid);
                        }
                    } catch (...) {
                    }
                }));
            auto* useLvlDel = custom_types::MakeDelegate<System::Action_1<GlobalNamespace::BeatmapKey>*>(
                std::function<void(GlobalNamespace::BeatmapKey)>([](GlobalNamespace::BeatmapKey key) {
                    try {
                        auto snap = MultiplayerBridge::instance().roomSnapshot();
                        if (!snap.inRoom || snap.phase != xc::protocol::RoomPhase::Lobby ||
                            snap.startStage != xc::protocol::StartStage::None || !key.IsValid()) return;
                        std::string lid = key.levelId ? static_cast<std::string>(key.levelId) : "";
                        std::string ch = beatmapKeyCharacteristicName(key);
                        auto diff = static_cast<xc::protocol::Difficulty>(static_cast<int>(key.difficulty));

                        // Prefer network suggestion/selection metadata (works even if map is not installed locally yet!)
                        xc::protocol::LevelSelection chosen;
                        bool foundMeta = false;
                        for (const auto& [pid, sug] : snap.suggestions) {
                            if (sug.level.has_value() && sug.level->level.levelId == lid &&
                                sug.level->level.difficulty == diff &&
                                (ch.empty() || sug.level->level.characteristic == ch)) {
                                chosen = *sug.level;
                                foundMeta = true;
                                break;
                            }
                        }
                        if (!foundMeta && snap.selection.has_value() &&
                            snap.selection->level.levelId == lid &&
                            snap.selection->level.difficulty == diff &&
                            (ch.empty() || snap.selection->level.characteristic == ch)) {
                            chosen = *snap.selection;
                            foundMeta = true;
                        }
                        if (!foundMeta) {
                            chosen.level.levelId = lid;
                            chosen.level.characteristic = ch;
                            chosen.level.difficulty = diff;
                            if (auto* lvl = MultiplayerBridge::instance().findLevel(lid)) {
                                chosen.songName = lvl->songName ? static_cast<std::string>(lvl->songName) : lid;
                                chosen.songAuthor = lvl->songAuthorName ? static_cast<std::string>(lvl->songAuthorName) : "";
                                chosen.mapper = joinStringArray(lvl->allMappers);
                            } else {
                                chosen.songName = lid;
                            }
                        }
                        if (chosen.requiredCapabilities.empty()) {
                            chosen.requiredCapabilities = MultiplayerBridge::instance().requiredCapabilities(
                                chosen.level.levelId, chosen.level.characteristic, chosen.level.difficulty);
                        }
                        chosen.modifiers = snap.selection.has_value()
                                               ? snap.selection->modifiers
                                               : MultiplayerBridge::instance().rememberedModifiers();
                        chosen.songSpeed = snap.selection.has_value()
                                               ? snap.selection->songSpeed
                                               : MultiplayerBridge::instance().rememberedSongSpeed();
                        if (snap.canPick()) {
                            MultiplayerBridge::instance().selectLevel(chosen);
                        } else {
                            xc::protocol::Suggestion sug;
                            if (auto it = snap.suggestions.find(snap.localPlayerId); it != snap.suggestions.end()) {
                                sug = it->second;
                            }
                            sug.level = chosen;
                            MultiplayerBridge::instance().suggest(sug);
                        }
                    } catch (const std::exception& e) {
                        UiLog.warn("selectSuggestedLevelEvent exception: {}", e.what());
                    } catch (...) {
                    }
                }));
            auto* useModsDel = custom_types::MakeDelegate<System::Action_1<GlobalNamespace::GameplayModifiers*>*>(
                std::function<void(GlobalNamespace::GameplayModifiers*)>([](GlobalNamespace::GameplayModifiers* gm) {
                    try {
                        auto snap = MultiplayerBridge::instance().roomSnapshot();
                        if (!snap.inRoom || snap.phase != xc::protocol::RoomPhase::Lobby ||
                            snap.startStage != xc::protocol::StartStage::None || !gm) return;
                        auto [flags, speed] = fromGameModifiers(gm);
                        if (snap.isHost() && snap.selection.has_value()) {
                            auto updated = *snap.selection;
                            updated.modifiers = flags;
                            updated.songSpeed = speed;
                            MultiplayerBridge::instance().setRememberedModifiers(flags, speed);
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
                    } catch (...) {
                    }
                }));
            gTableKickDel = kickDel;
            gTableUseLevelDel = useLvlDel;
            gTableUseModsDel = useModsDel;
            gTableSelectRowDel = selectRowDel;
            table->add_kickPlayerEvent(kickDel);
            table->add_selectSuggestedLevelEvent(useLvlDel);
            table->add_selectSuggestedGameplayModifiersEvent(useModsDel);
            if (auto* tv = safePtr(table->_tableView)) {
                auto curSnap = MultiplayerBridge::instance().roomSnapshot();
                tv->set_selectionType(curSnap.isHost() ? HMUI::TableViewSelectionType::Single
                                                       : HMUI::TableViewSelectionType::None);
                tv->add_didSelectCellWithIdxEvent(selectRowDel);
                auto prev = applyCalmTableScrollSpeed(tv);
                if (!gSavedPlayerTableScrollSpeed.has_value() && prev.has_value()) {
                    gSavedPlayerTableScrollSpeed = prev;
                }
            }
            gTableEventsSubscribed = true;
        } else {
            if (table) {
                if (gTableKickDel.isHandleValid() && gTableKickDel.ptr())
                    table->remove_kickPlayerEvent(gTableKickDel.ptr());
                if (gTableUseLevelDel.isHandleValid() && gTableUseLevelDel.ptr())
                    table->remove_selectSuggestedLevelEvent(gTableUseLevelDel.ptr());
                if (gTableUseModsDel.isHandleValid() && gTableUseModsDel.ptr())
                    table->remove_selectSuggestedGameplayModifiersEvent(gTableUseModsDel.ptr());
                if (auto* tv = safePtr(table->_tableView)) {
                    if (gTableSelectRowDel.isHandleValid() && gTableSelectRowDel.ptr())
                        tv->remove_didSelectCellWithIdxEvent(gTableSelectRowDel.ptr());
                    tv->set_selectionType(HMUI::TableViewSelectionType::None);
                    if (gSavedPlayerTableScrollSpeed.has_value()) {
                        applyCalmTableScrollSpeed(tv, *gSavedPlayerTableScrollSpeed);
                        gSavedPlayerTableScrollSpeed.reset();
                    }
                }
            }
            gTableKickDel = nullptr;
            gTableUseLevelDel = nullptr;
            gTableUseModsDel = nullptr;
            gTableSelectRowDel = nullptr;
            gTableEventsSubscribed = false;
        }
    } catch (const std::exception& e) {
        UiLog.warn("subscribePlayerTableEvents exception: {}", e.what());
    } catch (...) {
    }
}

void NativeLobbyUi::setActive(bool active, HMUI::ViewController* activeRightScreen) noexcept {
    try {
        gXcActive = active;

        if (gMpPanel.isAlive()) {
            gMpPanel->HideConnectionSettings(active);
            gMpPanel->HideSpectateSettings(active);
        }
        if (gLeftTabRoot.isAlive()) {
            gLeftTabRoot->SetActive(active);
        }
        if (gTitleIconsRoot.isAlive()) {
            gTitleIconsRoot->SetActive(active);
        }
        if (gNativePlayerList.isAlive()) {
            if (auto* invBtn = safePtr(gNativePlayerList->_invitePlayerButton)) {
                invBtn->get_gameObject()->SetActive(!active);
            }
        }
        subscribePlayerTableEvents(active);
        if (!active) {
            hideHostPlayerModal(false);
            if (gSongCardRoot.isAlive()) gSongCardRoot->SetActive(false);
            if (gDiffPickerRoot.isAlive()) gDiffPickerRoot->SetActive(false);
            if (gStatusBarRoot.isAlive()) gStatusBarRoot->SetActive(false);
            if (gRightTabRoot.isAlive()) gRightTabRoot->SetActive(false);
        } else if (activeRightScreen) {
            setRightTabHost(activeRightScreen, gRightIsLeaderboard);
        }

        syncLeaderboardStatsFooter();
    } catch (const std::exception& e) {
        UiLog.error("NativeLobbyUi::setActive exception: {}", e.what());
    } catch (...) {
    }
}

void NativeLobbyUi::setRightTabHost(HMUI::ViewController* rightScreen, bool isLeaderboard) noexcept {
    try {
        gRightIsLeaderboard = isLeaderboard;
        if (!isLeaderboard) {
            gLastPlayerListSig.clear();
        }
        if (!gRightTabRoot.isAlive() || !rightScreen) return;
        auto hostRt = rightScreen->get_rectTransform();
        if (!hostRt) return;

        auto* rt = gRightTabRoot->GetComponent<UnityEngine::RectTransform*>();
        if (rt && safePtr(rt->get_parent()) != safePtr(hostRt)) {
            rt->SetParent(hostRt, false);
            rt->set_anchorMin(UnityEngine::Vector2(0.5f, 0.0f));
            rt->set_anchorMax(UnityEngine::Vector2(0.5f, 0.0f));
            rt->set_pivot(UnityEngine::Vector2(0.5f, 0.0f));
            rt->set_anchoredPosition(UnityEngine::Vector2(0.0f, 1.5f));
            rt->set_sizeDelta(UnityEngine::Vector2(64.0f, 7.5f));
            rt->set_localScale(UnityEngine::Vector3::get_one());
            rt->set_localRotation(UnityEngine::Quaternion::get_identity());
        }
        if (rt) rt->SetAsLastSibling();
        gRightTabRoot->SetActive(gXcActive);
        syncLeaderboardStatsFooter();
    } catch (...) {
    }
}

void NativeLobbyUi::syncLeaderboardStatsFooter() noexcept {
    try {
        if (!gLeaderboardStatsFooter.isAlive()) return;
        bool barOnLeaderboard = gXcActive && gRightTabRoot.isAlive() && gRightTabRoot->get_activeSelf() &&
                                gLeaderboard.isAlive() &&
                                safePtr(gRightTabRoot->get_transform()->get_parent()) == safePtr(gLeaderboard->get_rectTransform());
        bool wantFooter = !barOnLeaderboard;
        if (gLeaderboardStatsFooter->get_activeSelf() != wantFooter) {
            gLeaderboardStatsFooter->SetActive(wantFooter);
        }
    } catch (...) {
    }
}

void NativeLobbyUi::invalidate() noexcept {
    gLastLobbySig.clear();
    gLastPlayerListSig.clear();
    gDiffPickerShownKey.clear();
    gSetupAsHost = -1;
}

void NativeLobbyUi::hideHostModal(bool animated) noexcept {
    hideHostPlayerModal(animated);
}

bool NativeLobbyUi::isCodeVisible() const noexcept {
    return gCodeVisible;
}

void resetNativeLobbyCodeVisibility() noexcept {
    gCodeVisible = false;
}

void NativeLobbyUi::refresh(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    if (!gXcActive) return;
    if (gHostModalVisible && (!snap.inRoom || !snap.isHost() || !snap.findPlayer(gHostModalTargetId))) {
        hideHostPlayerModal(false);
    }
    refreshLobbySetup(snap);
    refreshPlayerList(snap);
    refreshLeftMultiplayerTab(snap);
    refreshSongCard(snap);
    refreshDifficultyPicker(snap);
    refreshStatusAndTitleIcons(snap);
    refreshRightTabBar(snap);
}

void NativeLobbyUi::refreshLobbySetup(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    try {
        if (!gLobbySetup.isAlive()) return;

        // For Host, the center lower picker displays the room's selected song.
        // For Non-Host (Guest), it displays ONLY the guest's own suggestion (so guests never see
        // the host's song duplicated in their suggestion picker, and X clears their suggestion!).
        std::optional<xc::protocol::LevelSelection> barSelection;
        std::optional<xc::protocol::Suggestion> ownSuggestion;
        if (auto sit = snap.suggestions.find(snap.localPlayerId); sit != snap.suggestions.end()) {
            ownSuggestion = sit->second;
        }
        if (snap.isHost()) {
            barSelection = snap.selection;
        } else if (ownSuggestion.has_value() && ownSuggestion->level.has_value()) {
            barSelection = ownSuggestion->level;
        }

        GlobalNamespace::BeatmapLevel* barLocalLvl =
            barSelection.has_value()
                ? MultiplayerBridge::instance().findLevel(barSelection->level.levelId)
                : nullptr;
        auto barPreview =
            (barSelection.has_value() && barLocalLvl == nullptr)
                ? MultiplayerBridge::instance().cachedPreview(barSelection->level.levelId)
                : std::nullopt;

        std::ostringstream sig;
        sig << snap.inRoom << "|" << snap.isHost() << "|" << static_cast<int>(snap.phase) << "|"
            << static_cast<int>(snap.startStage) << "|" << static_cast<int>(snap.kind) << "|"
            << snap.settings.perPlayerModifiers << "|";
        if (const auto* lp = snap.localPlayer()) {
            sig << lp->isReady << "|" << static_cast<int>(lp->mapAvailability) << "|";
            if (lp->mapAvailability == xc::protocol::MapAvailability::Downloading) {
                auto dit = snap.downloadPercent.find(snap.localPlayerId);
                sig << ((dit != snap.downloadPercent.end()) ? (dit->second / 5) : 0) << "|";
            }
        }
        if (snap.selection.has_value()) {
            sig << "rs:" << snap.selection->level.levelId << "|" << static_cast<uint32_t>(snap.selection->modifiers)
                << "|" << static_cast<int>(snap.selection->songSpeed) << "|rc:"
                << snap.selection->requiredCapabilities.size() << "|";
        }
        if (barSelection.has_value()) {
            sig << "bs:" << barSelection->level.levelId << "|" << barSelection->level.characteristic << "|"
                << static_cast<int>(barSelection->level.difficulty) << "|"
                << barSelection->songName << "|" << barSelection->songAuthor << "|loc:"
                << (barLocalLvl != nullptr ? 1 : 0) << "|prv:"
                << (barPreview.has_value() && barPreview->coverSprite != nullptr ? 1 : 0) << "|";
        }
        if (ownSuggestion.has_value()) {
            sig << "os:" << ownSuggestion->hasModifiers << "|" << static_cast<uint32_t>(ownSuggestion->modifiers)
                << "|" << static_cast<int>(ownSuggestion->songSpeed) << "|";
        }
        if (auto oit = snap.playerOptions.find(snap.localPlayerId); oit != snap.playerOptions.end()) {
            sig << "po:" << oit->second.hasModifiers << "|" << static_cast<uint32_t>(oit->second.modifiers) << "|";
        }
        for (const auto& p : snap.players) {
            sig << p.info.playerId << ":" << static_cast<int>(p.mapAvailability) << ";";
        }
        sig << "|rm:" << static_cast<uint32_t>(MultiplayerBridge::instance().rememberedModifiers())
            << ":" << static_cast<int>(MultiplayerBridge::instance().rememberedSongSpeed());
        std::string newSig = sig.str();
        if (newSig == gLastLobbySig) return;
        gLastLobbySig = newSig;

        const bool startingOrInRound =
            (snap.phase != xc::protocol::RoomPhase::Lobby ||
             snap.startStage != xc::protocol::StartStage::None);
        // Guests can suggest songs & modifiers while in Lobby (matching PC!); all edit buttons lock while starting/in-round.
        const bool allowSong = !startingOrInRound;
        const bool allowMods = !startingOrInRound;

        const int hostFlag = snap.isHost() ? 1 : 0;
        if (gSetupAsHost != hostFlag) {
            gSetupAsHost = hostFlag;
            GlobalNamespace::BeatmapLevelSelectionMask mask(
                GlobalNamespace::BeatmapDifficultyMask::All,
                GlobalNamespace::GameplayModifierMask::All,
                GlobalNamespace::SongPackMask::get_all());
            gLobbySetup->Setup(mask, snap.isHost(), true, true, false, false);
        }

        // Keep selected song & modifiers visible while starting, but disable their buttons immediately!
        if (auto* bsv = safePtr(gLobbySetup->_beatmapSelectionView)) {
            bsv->set_interactable(allowSong);
            if (auto* btn = safePtr(bsv->_editButton)) btn->set_interactable(allowSong);
            if (auto* clr = safePtr(bsv->_clearButton)) clr->set_interactable(allowSong);
        }
        if (auto* msv = safePtr(gLobbySetup->_modifiersSelectionView)) {
            msv->set_interactable(allowMods);
            if (auto* btn = safePtr(msv->_editButton)) btn->set_interactable(allowMods);
            if (auto* clr = safePtr(msv->_clearButton)) clr->set_interactable(allowMods);
        }

        // Map XC room state to Beat Saber's MultiplayerLobbyState (matching PC LobbyPresenter.cs)
        GlobalNamespace::MultiplayerLobbyState lobbyState = GlobalNamespace::MultiplayerLobbyState::LobbySetup;
        if (snap.phase == xc::protocol::RoomPhase::Playing) {
            lobbyState = GlobalNamespace::MultiplayerLobbyState::GameRunning;
        } else if (snap.phase == xc::protocol::RoomPhase::Loading ||
                   snap.startStage == xc::protocol::StartStage::Countdown) {
            lobbyState = GlobalNamespace::MultiplayerLobbyState::GameStarting;
        } else if (snap.startStage == xc::protocol::StartStage::WaitingForMaps) {
            lobbyState = snap.isHost()
                             ? GlobalNamespace::MultiplayerLobbyState::GameStarting
                             : GlobalNamespace::MultiplayerLobbyState::LobbyCountdown;
        }
        gLobbySetup->SetLobbyState(lobbyState);

        // Build local LobbyPlayerData with selected BeatmapKey & GameplayModifiers
        auto* lpd = GlobalNamespace::LobbyPlayerData::New_ctor();
        if (lpd) {
            lpd->set_isPartyOwner(snap.isHost());
            lpd->set_isActive(snap.phase == xc::protocol::RoomPhase::Lobby);
            lpd->set_isReady(snap.localPlayer() && snap.localPlayer()->isReady);
            lpd->set_isInLobby(true);

            if (barSelection.has_value()) {
                const auto& sel = *barSelection;
                StringW resolvedId =
                    (barLocalLvl && barLocalLvl->levelID)
                        ? barLocalLvl->levelID
                        : StringW(sel.level.levelId);
                GlobalNamespace::BeatmapKey key = makeBeatmapKey(
                    resolvedId,
                    sel.level.characteristic,
                    static_cast<GlobalNamespace::BeatmapDifficulty>(static_cast<int>(sel.level.difficulty)));
                if (key.IsValid()) {
                    lpd->SetBeatmapKey(byref(key));
                }
            }

            if (snap.isHost()) {
                if (snap.selection.has_value()) {
                    lpd->SetGameplayModifiers(toGameModifiers(snap.selection->modifiers, snap.selection->songSpeed));
                } else {
                    lpd->SetGameplayModifiers(toGameModifiers(
                        MultiplayerBridge::instance().rememberedModifiers(),
                        MultiplayerBridge::instance().rememberedSongSpeed()));
                }
            } else {
                auto optIt = snap.playerOptions.find(snap.localPlayerId);
                if (snap.settings.perPlayerModifiers && optIt != snap.playerOptions.end() && optIt->second.hasModifiers) {
                    auto spd = snap.selection.has_value() ? snap.selection->songSpeed : xc::protocol::SongSpeed::Normal;
                    lpd->SetGameplayModifiers(toGameModifiers(optIt->second.modifiers, spd));
                } else if (ownSuggestion.has_value() && ownSuggestion->hasModifiers) {
                    lpd->SetGameplayModifiers(toGameModifiers(ownSuggestion->modifiers, ownSuggestion->songSpeed));
                }
            }
            gLobbySetup->SetLobbyPlayerData(lpd->i___GlobalNamespace__ILobbyPlayerData());
        }

        // Prevent Beat Saber's "!Not Defined! / !Not Defined! · Easy" placeholder when host picked an unowned map!
        applyFallbackLevelBarIfMissing(snap);

        // Hide vanilla's misleading spectator warning banner (exact PC LobbyPresenter.cs fix!)
        if (gLobbySetup->_spectatorWarningTextWrapper) {
            gLobbySetup->_spectatorWarningTextWrapper->SetActive(false);
        }

        // Start button enablement
        auto reason = GlobalNamespace::CannotStartGameReason::None;
        if (snap.phase != xc::protocol::RoomPhase::Lobby) {
            reason = GlobalNamespace::CannotStartGameReason::AllPlayersNotInLobby;
        } else if (!snap.selection.has_value() && snap.kind != xc::protocol::RoomKind::QuickPlay) {
            reason = GlobalNamespace::CannotStartGameReason::NoSongSelected;
        }
        gLobbySetup->SetStartGameEnabled(reason);

        // Missing / downloading / missing-mods players hint (exact 1:1 PC LobbyPresenter.cs:519-549!)
        std::vector<std::string> downloading;
        std::vector<std::string> missingMods;
        std::vector<std::string> missing;
        for (const auto& p : snap.players) {
            if (p.mapAvailability == xc::protocol::MapAvailability::Downloading) {
                downloading.push_back(p.info.name);
            } else if (p.mapAvailability == xc::protocol::MapAvailability::MissingMods) {
                missingMods.push_back(p.info.name);
            } else if (p.mapAvailability == xc::protocol::MapAvailability::Unavailable) {
                missing.push_back(p.info.name);
            }
        }
        std::string missingText;
        if (!downloading.empty()) {
            missingText += "Downloading: " + joinCsv(downloading);
        }
        if (!missingMods.empty()) {
            if (!missingText.empty()) missingText += "  ·  ";
            missingText += "Missing mods: " + joinCsv(missingMods);
            if (snap.selection.has_value() && !snap.selection->requiredCapabilities.empty()) {
                auto localMissing = MultiplayerBridge::instance().missingCapabilities(snap.selection->requiredCapabilities);
                if (!localMissing.empty()) {
                    missingText += " (you need: " + joinCsv(localMissing) + ")";
                }
            }
        }
        if (!missing.empty()) {
            if (!missingText.empty()) missingText += "  ·  ";
            missingText += "Missing map: " + joinCsv(missing);
        }
        gLobbySetup->SetPlayersMissingLevelText(missingText);

        // Keep Beat Saber's native Cancel button clickable as "END ROUND" (during Playing/Loading)
        // or "CANCEL" (during Countdown/WaitingForMaps) for the Host — exact PC LobbyPresenter.cs!
        auto* startBtn = safePtr(gLobbySetup->_startGameReadyButton);
        auto* cancelBtn = safePtr(gLobbySetup->_cancelGameUnreadyButton);
        TMPro::TMP_Text* cancelLbl = cancelBtn ? cancelBtn->GetComponentInChildren<TMPro::TMP_Text*>(true) : nullptr;
        if (cancelLbl && gDefaultCancelLabel.empty() && cancelLbl->get_text()) {
            gDefaultCancelLabel = static_cast<std::string>(cancelLbl->get_text());
        }
        bool hostCanCancelStart = snap.isHost() && snap.phase == xc::protocol::RoomPhase::Lobby &&
                                  snap.startStage != xc::protocol::StartStage::None;
        bool hostCanEndRound = snap.isHost() &&
                               (snap.phase == xc::protocol::RoomPhase::Playing || snap.phase == xc::protocol::RoomPhase::Loading);
        if ((hostCanCancelStart || hostCanEndRound) && cancelBtn) {
            if (startBtn) startBtn->get_gameObject()->SetActive(false);
            cancelBtn->get_gameObject()->SetActive(true);
            cancelBtn->set_interactable(true);
            if (cancelLbl) {
                cancelLbl->set_text(hostCanEndRound ? "END ROUND"
                                                    : (gDefaultCancelLabel.empty() ? "CANCEL" : gDefaultCancelLabel));
            }
        } else if (cancelLbl && !gDefaultCancelLabel.empty()) {
            cancelLbl->set_text(gDefaultCancelLabel);
        }
    } catch (const std::exception& e) {
        UiLog.error("refreshLobbySetup exception: {}", e.what());
    } catch (...) {
    }
}

void NativeLobbyUi::applyFallbackLevelBarIfMissing(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    try {
        if (!gLobbySetup.isAlive()) return;
        std::optional<xc::protocol::LevelSelection> barSelection;
        if (snap.isHost()) {
            barSelection = snap.selection;
        } else if (auto sit = snap.suggestions.find(snap.localPlayerId);
                   sit != snap.suggestions.end() && sit->second.level.has_value()) {
            barSelection = sit->second.level;
        }
        if (!barSelection.has_value()) return;
        const auto& sel = *barSelection;
        auto* bsv = safePtr(gLobbySetup->_beatmapSelectionView);
        if (!bsv) return;
        auto* levelBar = safePtr(bsv->_levelBar);
        if (!levelBar) return;

        auto* localLvl = MultiplayerBridge::instance().findLevel(sel.level.levelId);
        StringW resolvedId =
            (localLvl && localLvl->levelID) ? localLvl->levelID : StringW(sel.level.levelId);

        // Check the EXACT same BeatmapLevelsModel that LevelBar.Setup(BeatmapKey) queries.
#ifdef XC_BS_1_45_3
        if (levelBar->_beatmapLevelsModel &&
            levelBar->_beatmapLevelsModel->GetBeatmapLevel(resolvedId, false) != nullptr) {
            return;
        }
#else
        if (levelBar->_beatmapLevelsModel &&
            levelBar->_beatmapLevelsModel->GetBeatmapLevel(resolvedId) != nullptr) {
            return;
        }
#endif

        // If SongCore already loaded the BeatmapLevel locally even though _beatmapLevelsModel
        // did not resolve it by key, bind it directly via LevelBar::Setup(BeatmapLevel*, ...)
        // so real cover art, title, author, and difficulty render natively instead of "Not installed".
        if (localLvl != nullptr) {
            if (auto* noLvl = safePtr(bsv->_noLevelText)) {
                noLvl->set_enabled(false);
            }
            levelBar->set_hide(false);
#ifdef XC_BS_1_45_3
            levelBar->Setup(
                localLvl,
                static_cast<GlobalNamespace::BeatmapDifficulty>(static_cast<int>(sel.level.difficulty)),
                findBeatmapCharacteristicEnum(sel.level.characteristic));
            return;
#else
            if (auto* charSO = findBeatmapCharacteristic(sel.level.characteristic)) {
                levelBar->Setup(
                    localLvl,
                    static_cast<GlobalNamespace::BeatmapDifficulty>(static_cast<int>(sel.level.difficulty)),
                    charSO);
                return;
            }
#endif
        }

        if (levelBar->_cancellationTokenSource) {
            levelBar->_cancellationTokenSource->Cancel();
        }
        if (auto* noLvl = safePtr(bsv->_noLevelText)) {
            noLvl->set_enabled(false);
        }
        levelBar->set_hide(false);

        MultiplayerBridge::instance().requestBeatSaverPreviewForLevel(sel.level.levelId);
        auto preview = MultiplayerBridge::instance().cachedPreview(sel.level.levelId);
        auto* defArt = safePtr(levelBar->_defaultArtworkImage);
        auto* artSprite = (preview && preview->coverSprite) ? preview->coverSprite : defArt;
        if (auto* art = safePtr(levelBar->_songArtworkImageView)) {
            if (artSprite) art->set_sprite(artSprite);
        }
        if (levelBar->_useArtworkBackground) {
            if (auto* bgArt = safePtr(levelBar->_artworkBackgroundImage)) {
                if (artSprite) bgArt->set_sprite(artSprite);
            }
        }
        if (auto* single = safePtr(levelBar->_singleLineSongInfoContainer)) {
            single->SetActive(true);
        }
        if (auto* multi = safePtr(levelBar->_multiLineSongInfoContainer)) {
            multi->SetActive(false);
        }

        std::string title = sel.songName.empty()
                                ? ((preview && !preview->songName.empty()) ? preview->songName : sel.level.levelId)
                                : sel.songName;
        std::string status = "Not installed";
        if (!snap.isHost()) {
            status = "Suggested";
        } else if (const auto* lp = snap.localPlayer()) {
            switch (lp->mapAvailability) {
                case xc::protocol::MapAvailability::Downloading: {
                    auto it = snap.downloadPercent.find(snap.localPlayerId);
                    int pct = (it != snap.downloadPercent.end()) ? it->second : 0;
                    status = "Downloading " + std::to_string(pct) + "%";
                    break;
                }
                case xc::protocol::MapAvailability::NeedsDownload:
                    status = "Downloads on start";
                    break;
                case xc::protocol::MapAvailability::MissingMods:
                    status = "Missing mods";
                    break;
                default:
                    status = "Not installed";
                    break;
            }
        }
        std::string author = sel.songAuthor.empty()
                                 ? ((preview && !preview->songAuthor.empty()) ? preview->songAuthor : "")
                                 : sel.songAuthor;
        std::string subLine = author.empty() ? status : (author + "  ·  " + status);

        if (auto* nameTxt = safePtr(levelBar->_songNameText)) {
            nameTxt->set_text(title);
        }
        if (auto* authTxt = safePtr(levelBar->_authorNameText)) {
            authTxt->set_text(subLine);
        }
        if (levelBar->_showDifficultyAndCharacteristic) {
            if (auto* diffTxt = safePtr(levelBar->_difficultyText)) {
                diffTxt->set_text(diffLabel(sel.level.difficulty));
            }
            if (auto* charImg = safePtr(levelBar->_characteristicIconImageView)) {
                auto* charSO = findBeatmapCharacteristic(sel.level.characteristic);
                charImg->set_sprite(charSO ? safePtr(charSO->get_icon()) : nullptr);
            }
        }
    } catch (const std::exception& e) {
        UiLog.warn("applyFallbackLevelBarIfMissing exception: {}", e.what());
    } catch (...) {
    }
}

void NativeLobbyUi::refreshPlayerList(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    try {
        if (!gNativePlayerList.isAlive()) return;
        if (!gNativePlayerList->get_isActiveAndEnabled()) return;
        auto* table = safePtr(gNativePlayerList->_gameServerPlayersTableView);
        if (!table) return;

        const bool selectedFoundLocally =
            snap.selection.has_value() &&
            MultiplayerBridge::instance().findLevel(snap.selection->level.levelId) != nullptr;
        std::ostringstream sig;
        sig << snap.inRoom << "|" << snap.localPlayerId << "|" << snap.hostPlayerId << "|"
            << static_cast<int>(snap.phase) << "|"
            << snap.settings.perPlayerDifficulty << "|" << snap.settings.perPlayerModifiers << "|"
            << selectedFoundLocally << "|";
        if (snap.selection.has_value()) {
            sig << snap.selection->level.levelId << "|" << snap.selection->level.characteristic << "|"
                << static_cast<int>(snap.selection->level.difficulty) << "|" << snap.selection->songName << "|"
                << static_cast<uint32_t>(snap.selection->modifiers) << "|"
                << static_cast<int>(snap.selection->songSpeed) << "|";
        }
        for (const auto& p : snap.players) {
            int32_t id = p.info.playerId;
            int pingRounded = -1;
            if (auto pit = snap.playerPingsMs.find(id); pit != snap.playerPingsMs.end()) {
                pingRounded = roundPingMs(static_cast<int>(pit->second));
            } else if (id == snap.localPlayerId && snap.rttMs > 0) {
                pingRounded = roundPingMs(static_cast<int>(snap.rttMs));
            }
            int dlBucket = -1;
            if (p.mapAvailability == xc::protocol::MapAvailability::Downloading) {
                auto dit = snap.downloadPercent.find(id);
                dlBucket = (dit != snap.downloadPercent.end()) ? (dit->second / 5) : 0;
            }
            sig << "p:" << id << "," << p.info.name << "," << p.isReady << ","
                << static_cast<int>(p.mapAvailability) << "," << snap.violatesRules(id) << ","
                << pingRounded << "," << dlBucket << ";";
            if (auto oit = snap.playerOptions.find(id); oit != snap.playerOptions.end()) {
                sig << "o:" << oit->second.hasDifficulty << "," << static_cast<int>(oit->second.difficulty)
                    << "," << oit->second.hasModifiers << "," << static_cast<uint32_t>(oit->second.modifiers) << ";";
            }
            if (auto sit = snap.suggestions.find(id); sit != snap.suggestions.end()) {
                sig << "s:" << (sit->second.level.has_value() ? sit->second.level->level.levelId : "") << ","
                    << (sit->second.level.has_value() ? static_cast<int>(sit->second.level->level.difficulty) : -1) << ","
                    << (sit->second.level.has_value() ? sit->second.level->songName : "") << ","
                    << sit->second.hasModifiers << "," << static_cast<uint32_t>(sit->second.modifiers) << ","
                    << static_cast<int>(sit->second.songSpeed) << ";";
            }
        }
        std::string newSig = sig.str();
        if (newSig == gLastPlayerListSig) return;
        gLastPlayerListSig = newSig;

        if (!gPlayersDataModel.isHandleValid() || !gPlayersDataModel.ptr()) {
            gPlayersDataModel = GlobalNamespace::LobbyPlayersDataModel::New_ctor();
        }
        auto* model = gPlayersDataModel.ptr();
        if (!model) return;
        if (!model->_playersData) {
            model->_playersData =
                System::Collections::Generic::Dictionary_2<StringW, GlobalNamespace::LobbyPlayerData*>::New_ctor();
        }
        model->_playersData->Clear();
        model->set_partyOwnerId(std::to_string(snap.hostPlayerId));

#ifdef XC_BS_1_45_3
        auto* players = System::Collections::Generic::List_1<GlobalNamespace::IBeatSaberConnectedPlayer*>::New_ctor();
#else
        auto* players = System::Collections::Generic::List_1<GlobalNamespace::IConnectedPlayer*>::New_ctor();
#endif
        std::vector<std::string> fallbackSongNames;
        fallbackSongNames.reserve(snap.players.size());
        gPlayerRowIds.clear();
        gPlayerRowIds.reserve(snap.players.size());

        int sortIdx = 0;
        for (const auto& player : snap.players) {
            const int32_t id = player.info.playerId;
            gPlayerRowIds.push_back(id);
            const std::string uidStr = std::to_string(id);

            std::string displayName = escapePlayerNameForTmp(player.info.name);
            if (snap.violatesRules(id)) {
                displayName += " <color=#FF5A5A>(forbidden mods)</color>";
            }
            if (snap.selection.has_value()) {
                switch (player.mapAvailability) {
                    case xc::protocol::MapAvailability::Ready:
                        displayName += " <size=65%><color=#7CFC8A>Ready</color></size>";
                        break;
                    case xc::protocol::MapAvailability::Downloading: {
                        auto dit = snap.downloadPercent.find(id);
                        int pct = (dit != snap.downloadPercent.end()) ? dit->second : 0;
                        displayName += " <size=65%><color=#00E5FF>DL " + std::to_string(pct) + "%</color></size>";
                        break;
                    }
                    case xc::protocol::MapAvailability::NeedsDownload:
                        displayName += " <size=65%><color=#FFD54F>Needs DL</color></size>";
                        break;
                    case xc::protocol::MapAvailability::MissingMods:
                        displayName += " <size=65%><color=#FF5A5A>Missing mods</color></size>";
                        break;
                    case xc::protocol::MapAvailability::Unavailable:
                        displayName += " <size=65%><color=#FF9800>No map</color></size>";
                        break;
                    default:
                        break;
                }
            }
            int rttMs = -1;
            if (auto pit = snap.playerPingsMs.find(id); pit != snap.playerPingsMs.end()) {
                rttMs = static_cast<int>(pit->second);
            } else if (id == snap.localPlayerId && snap.rttMs > 0) {
                rttMs = static_cast<int>(snap.rttMs);
            }
            if (rttMs >= 0) {
                displayName += " <size=65%><color=#";
                displayName += pingColorHex(rttMs);
                displayName += ">";
                displayName += std::to_string(roundPingMs(rttMs));
                displayName += " ms</color></size>";
            }

            auto* mps = GlobalNamespace::MockPlayerSettings::New_ctor();
            mps->set_userId(uidStr);
            mps->set_userName(displayName);
            mps->set_sortIndex(sortIdx++);
            mps->set_latency(0);

            auto* mp = GlobalNamespace::MockPlayer::New_ctor(mps, id == snap.localPlayerId);
            mp->set_isConnected(true);
            mp->set_isConnectionOwner(id == snap.hostPlayerId);
            mp->set_isKicked(false);
#ifdef XC_BS_1_45_3
            players->Add(mp->i___GlobalNamespace__IBeatSaberConnectedPlayer());
#else
            players->Add(mp->i___GlobalNamespace__IConnectedPlayer());
#endif

            auto* pd = GlobalNamespace::LobbyPlayerData::New_ctor();
            pd->set_isPartyOwner(id == snap.hostPlayerId);
            pd->set_isActive(true);
            pd->set_isReady(player.isReady || id == snap.hostPlayerId);
            pd->set_isInLobby(true);

            // Mirror PC LobbyPresenter.cs (lines 178-208): host shows active selection,
            // per-player options show effective map/mods, other players show their suggestion.
            std::string fallbackName;
            auto optIt = snap.playerOptions.find(id);
            const bool ownOptions =
                (snap.settings.perPlayerDifficulty || snap.settings.perPlayerModifiers) &&
                optIt != snap.playerOptions.end();

            auto resolveLocalLevelId = [](const std::string& rawId) -> StringW {
                if (auto* lvl = MultiplayerBridge::instance().findLevel(rawId)) {
                    if (lvl->levelID) return lvl->levelID;
                }
                return StringW(rawId);
            };

            if (snap.selection.has_value() && ownOptions) {
                xc::protocol::LevelSelection played = *snap.selection;
                if (snap.settings.perPlayerDifficulty && optIt->second.hasDifficulty) {
                    played.level.difficulty = optIt->second.difficulty;
                }
                if (snap.settings.perPlayerModifiers && optIt->second.hasModifiers) {
                    played.modifiers = optIt->second.modifiers;
                }
                GlobalNamespace::BeatmapKey key = makeBeatmapKey(
                    resolveLocalLevelId(played.level.levelId),
                    played.level.characteristic,
                    static_cast<GlobalNamespace::BeatmapDifficulty>(static_cast<int>(played.level.difficulty)));
                if (key.IsValid()) {
                    pd->SetBeatmapKey(byref(key));
                }
                pd->SetGameplayModifiers(toGameModifiers(played.modifiers, played.songSpeed));
                fallbackName = played.songName.empty() ? played.level.levelId : played.songName;
            } else if (id == snap.hostPlayerId && snap.selection.has_value()) {
                const auto& sel = *snap.selection;
                GlobalNamespace::BeatmapKey key = makeBeatmapKey(
                    resolveLocalLevelId(sel.level.levelId),
                    sel.level.characteristic,
                    static_cast<GlobalNamespace::BeatmapDifficulty>(static_cast<int>(sel.level.difficulty)));
                if (key.IsValid()) {
                    pd->SetBeatmapKey(byref(key));
                }
                pd->SetGameplayModifiers(toGameModifiers(sel.modifiers, sel.songSpeed));
                fallbackName = sel.songName.empty() ? sel.level.levelId : sel.songName;
            } else if (auto sugIt = snap.suggestions.find(id); sugIt != snap.suggestions.end()) {
                const auto& sug = sugIt->second;
                if (sug.level.has_value()) {
                    GlobalNamespace::BeatmapKey key = makeBeatmapKey(
                        resolveLocalLevelId(sug.level->level.levelId),
                        sug.level->level.characteristic,
                        static_cast<GlobalNamespace::BeatmapDifficulty>(static_cast<int>(sug.level->level.difficulty)));
                    if (key.IsValid()) {
                        pd->SetBeatmapKey(byref(key));
                        fallbackName = sug.level->songName.empty() ? sug.level->level.levelId : sug.level->songName;
                    }
                }
                if (sug.hasModifiers) {
                    pd->SetGameplayModifiers(toGameModifiers(sug.modifiers, sug.songSpeed));
                }
            }

            fallbackSongNames.push_back(std::move(fallbackName));
            model->_playersData->set_Item(uidStr, pd);
        }

        if (auto* invBtn = safePtr(gNativePlayerList->_invitePlayerButton)) {
            invBtn->get_gameObject()->SetActive(false);
        }

        const bool inLobby = snap.phase == xc::protocol::RoomPhase::Lobby &&
                             snap.startStage == xc::protocol::StartStage::None;
        table->SetData(
            players,
            model->i___GlobalNamespace__ILobbyPlayersDataModel(),
            snap.isHost(),
            inLobby,
            true,
            true,
            true);
        if (auto* tv = safePtr(table->_tableView)) {
            tv->set_selectionType(snap.isHost() ? HMUI::TableViewSelectionType::Single
                                                : HMUI::TableViewSelectionType::None);
        }

        // Keep Host Player Info Modal live-updated (or auto-closed non-animated if target left / host changed).
        if (gHostModalVisible && gHostModalTargetId != 0) {
            if (!snap.isHost() || !snap.findPlayer(gHostModalTargetId)) {
                hideHostPlayerModal(false);
            } else {
                updateHostPlayerModalContent(snap, gHostModalTargetId);
            }
        }

        // Configure each active GameServerPlayerTableCell:
        // 1. Inject transparent full-row HMUI::ImageView hitbox on remote rows for host so clicking row body fires didSelectCellWithIdxEvent.
        // 2. Keep _kickPlayerButton interactable on remote rows for host even during active phases.
        // 3. Fill in network-provided song names for any row whose beatmap is not installed locally yet.
        auto cells = table->GetComponentsInChildren<GlobalNamespace::GameServerPlayerTableCell*>(false);
        if (cells) {
            for (int i = 0; i < static_cast<int>(cells.size()); ++i) {
                auto* cell = cells[i];
                if (!cell) continue;
                int idx = cell->get_idx();
                if (idx < 0 || idx >= static_cast<int>(gPlayerRowIds.size())) continue;

                const int32_t rowPid = gPlayerRowIds[static_cast<std::size_t>(idx)];
                const bool isMe = (rowPid == snap.localPlayerId);
                const bool wantHitbox = snap.isHost() && !isMe;

                cell->set_interactable(wantHitbox);
                auto hitboxTr = cell->get_transform()->Find("XcRowHitbox");
                HMUI::ImageView* hitboxImg = nullptr;
                if (!hitboxTr && wantHitbox) {
                    if (auto* hbGo = UnityEngine::GameObject::New_ctor("XcRowHitbox")) {
                        auto* rt = hbGo->AddComponent<UnityEngine::RectTransform*>();
                        rt->SetParent(cell->get_transform(), false);
                        rt->set_anchorMin(UnityEngine::Vector2(0.0f, 0.0f));
                        rt->set_anchorMax(UnityEngine::Vector2(1.0f, 1.0f));
                        rt->set_offsetMin(UnityEngine::Vector2(0.0f, 0.0f));
                        rt->set_offsetMax(UnityEngine::Vector2(0.0f, 0.0f));
                        rt->set_sizeDelta(UnityEngine::Vector2(0.0f, 0.0f));
                        rt->SetAsFirstSibling();
                        hitboxImg = hbGo->AddComponent<HMUI::ImageView*>();
                        if (hitboxImg) {
                            hitboxImg->set_color(UnityEngine::Color(0.0f, 0.0f, 0.0f, 0.0f));
                            hitboxImg->set_raycastTarget(true);
                        }
                        hitboxTr = rt;
                    }
                } else if (hitboxTr) {
                    hitboxImg = hitboxTr->GetComponent<HMUI::ImageView*>();
                }
                if (hitboxTr) {
                    hitboxTr->SetAsFirstSibling();
                    hitboxTr->get_gameObject()->SetActive(wantHitbox);
                    if (hitboxImg) {
                        hitboxImg->set_raycastTarget(wantHitbox);
                    }
                }

                if (snap.isHost()) {
                    if (auto* kickBtn = safePtr(cell->_kickPlayerButton)) {
                        kickBtn->set_interactable(!isMe);
                    }
                }

                if (idx < static_cast<int>(fallbackSongNames.size()) && !fallbackSongNames[idx].empty()) {
                    if (auto* sugTxt = safePtr(cell->_suggestedLevelText)) {
                        auto cur = sugTxt->get_text();
                        if (!cur || static_cast<std::string>(cur).empty()) {
                            sugTxt->set_text(fallbackSongNames[idx]);
                        }
                    }
                }
            }
        }

        // Enable rich text on player cells so Ready/DL/ping colors render (exact PC LobbyPresenter.cs!).
        auto texts = table->GetComponentsInChildren<TMPro::TMP_Text*>(true);
        if (texts) {
            for (int i = 0; i < static_cast<int>(texts.size()); ++i) {
                auto* txt = texts[i];
                if (!txt) continue;
                auto cur = txt->get_text();
                if (!cur) continue;
                std::string s = static_cast<std::string>(cur);
                if (!txt->get_richText() && s.find('<') != std::string::npos) {
                    txt->set_richText(true);
                    txt->ForceMeshUpdate(false, false);
                }
            }
        }
    } catch (const std::exception& e) {
        UiLog.error("refreshPlayerList exception: {}", e.what());
    } catch (...) {
    }
}

void NativeLobbyUi::refreshLeftMultiplayerTab(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    try {
        if (!gLeftTabRoot.isAlive()) return;
        const bool isHost = snap.isHost();
        const auto& s = snap.settings;

        if (gLtReadOnlyHintObj.isAlive()) {
            xc::quest::ui::setActive(gLtReadOnlyHintObj.ptr(), !isHost);
        }

        const bool lostHost = gLtWasHost && !isHost;
        gLtWasHost = isHost;
        if (lostHost || !isHost) {
            if (gLtLayout.isAlive() && gLtLayout->dropdown) {
                gLtLayout->dropdown->Hide(false);
            }
            if (gLtPickMode.isAlive() && gLtPickMode->dropdown) {
                gLtPickMode->dropdown->Hide(false);
            }
            if (gLtBlockedMods.isAlive()) {
                dismissInputFieldKeyboard(gLtBlockedMods.ptr());
            }
        }

        gLtSyncing = true;
        if (gLtPublic.isAlive()) { gLtPublic->set_Value(s.isPublic); gLtPublic->set_interactable(isHost); }
        if (gLtLayout.isAlive()) { setDropdownValueSafe(gLtLayout.ptr(), layoutLabel(s.layout)); gLtLayout->set_interactable(isHost); }
        if (gLtPickMode.isAlive()) { setDropdownValueSafe(gLtPickMode.ptr(), pickModeLabel(s.songSelection)); gLtPickMode->set_interactable(isHost); }
        if (gLtPerDiff.isAlive()) { gLtPerDiff->set_Value(s.perPlayerDifficulty); gLtPerDiff->set_interactable(isHost); }
        if (gLtPerMods.isAlive()) { gLtPerMods->set_Value(s.perPlayerModifiers); gLtPerMods->set_interactable(isHost); }
        if (gLtCountdown.isAlive()) {
            gLtCountdown->set_Value(static_cast<float>(s.countdownSec));
            gLtCountdown->set_interactable(isHost);
            if (!isHost) {
                if (gLtCountdown->decButton) gLtCountdown->decButton->set_interactable(false);
                if (gLtCountdown->incButton) gLtCountdown->incButton->set_interactable(false);
            }
        }
        if (gLtSkipResults.isAlive()) { gLtSkipResults->set_Value(s.skipResults); gLtSkipResults->set_interactable(isHost); }
        if (gLtResultsWait.isAlive()) {
            gLtResultsWait->set_Value(static_cast<float>(s.resultsTimeoutSec));
            gLtResultsWait->set_interactable(isHost);
            if (!isHost) {
                if (gLtResultsWait->decButton) gLtResultsWait->decButton->set_interactable(false);
                if (gLtResultsWait->incButton) gLtResultsWait->incButton->set_interactable(false);
            }
        }
        if (gLtSubmission.isAlive()) { gLtSubmission->set_Value(s.allowScoreSubmission); gLtSubmission->set_interactable(isHost); }
        if (gLtBlockedMods.isAlive()) {
            std::string csv = joinCsv(snap.forbiddenModIds);
            auto curTxt = gLtBlockedMods->get_text();
            if (!curTxt || static_cast<std::string>(curTxt) != csv) {
                gLtBlockedMods->SetText(csv);
            }
            gLtBlockedMods->set_interactable(isHost);
            if (auto* clearBtn = safePtr(gLtBlockedMods->_clearSearchButton)) {
                clearBtn->set_interactable(isHost && !csv.empty());
            }
        }
        // Apply per-row read-only CanvasGroup for guests while keeping blocksRaycasts=true so VR thumbstick scrolling works!
        if (gLtScrollContent.isAlive()) {
            int count = gLtScrollContent->get_childCount();
            for (int i = 0; i < count; ++i) {
                auto* childTr = safePtr(gLtScrollContent->GetChild(i));
                if (!childTr) continue;
                auto* rowObj = safePtr(childTr->get_gameObject());
                if (!rowObj) continue;
                auto* cg = rowObj->GetComponent<UnityEngine::CanvasGroup*>();
                if (!cg) cg = rowObj->AddComponent<UnityEngine::CanvasGroup*>();
                if (cg) {
                    cg->set_interactable(isHost);
                    cg->set_blocksRaycasts(true);
                    cg->set_alpha(isHost ? 1.0f : 0.45f);
                }
            }
        }
        gLtSyncing = false;
    } catch (...) {
        gLtSyncing = false;
    }
}

void NativeLobbyUi::placeDifficultyPicker() noexcept {
    try {
        if (!gDiffPickerRoot.isAlive() || !gLobbySetup.isAlive()) return;
        auto* msv = safePtr(gLobbySetup->_modifiersSelectionView);
        auto* startBtn = safePtr(gLobbySetup->_startGameReadyButton);
        auto* cancelBtn = safePtr(gLobbySetup->_cancelGameUnreadyButton);
        if (!msv || !startBtn) return;

        auto* above = msv->GetComponent<UnityEngine::RectTransform*>();
        auto* below = startBtn->GetComponent<UnityEngine::RectTransform*>();
        auto* belowFallback = cancelBtn ? cancelBtn->GetComponent<UnityEngine::RectTransform*>() : nullptr;
        auto* parent = safePtr(gDiffPickerRoot->get_transform()->get_parent());
        if (!above || !below || !parent) return;
        auto aboveRect = above->get_rect();
        if (aboveRect.get_height() <= 0.0f) return;

        float top = parent->InverseTransformPoint(
            above->TransformPoint(UnityEngine::Vector3(0.0f, aboveRect.get_yMin(), 0.0f))).y;
        UnityEngine::RectTransform* activeBelow = nullptr;
        if (below->get_gameObject()->get_activeInHierarchy()) {
            activeBelow = below;
        } else if (belowFallback && belowFallback->get_gameObject()->get_activeInHierarchy()) {
            activeBelow = belowFallback;
        }

        float y = top - 6.0f;
        if (activeBelow) {
            float bottom = parent->InverseTransformPoint(
                activeBelow->TransformPoint(UnityEngine::Vector3(0.0f, activeBelow->get_rect().get_yMax(), 0.0f))).y;
            y = (top + bottom) * 0.5f;
            gDiffPickerLastY = y;
            gDiffPickerHasLastY = true;
        } else if (gDiffPickerHasLastY) {
            y = gDiffPickerLastY;
        }
        gDiffPickerRoot->get_transform()->set_localPosition(UnityEngine::Vector3(0.0f, y, 0.0f));
    } catch (...) {
    }
}

void NativeLobbyUi::refreshDifficultyPicker(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    try {
        if (!gDiffPickerRoot.isAlive() || !gDiffPickerSegs.isAlive()) return;
        std::vector<xc::protocol::Difficulty> avail;
        if (snap.inRoom && snap.selection.has_value()) {
            avail = MultiplayerBridge::instance().availableDifficulties(
                snap.selection->level.levelId, snap.selection->level.characteristic);
        }
        const bool show = gXcActive && snap.inRoom && snap.selection.has_value() &&
                          !avail.empty() && snap.phase == xc::protocol::RoomPhase::Lobby;
        gDiffPickerRoot->SetActive(show);
        placeDifficultyPicker();
        if (!show) {
            gDiffPickerShownKey.clear();
            return;
        }

        const auto& sel = *snap.selection;
        const bool own = !snap.isHost() && snap.settings.perPlayerDifficulty;
        xc::protocol::Difficulty shownDiff = sel.level.difficulty;
        if (own) {
            if (auto it = snap.playerOptions.find(snap.localPlayerId);
                it != snap.playerOptions.end() && it->second.hasDifficulty) {
                shownDiff = it->second.difficulty;
            }
        }

        std::ostringstream key;
        key << sel.level.levelId << "|" << sel.level.characteristic << "|"
            << static_cast<int>(shownDiff) << "|" << own << "|";
        for (auto d : avail) key << static_cast<int>(d) << ",";
        std::string keyStr = key.str();
        if (keyStr != gDiffPickerShownKey) {
            gDiffPickerShownKey = keyStr;
            gDiffPickerShown = avail;
            auto* list = System::Collections::Generic::List_1<StringW>::New_ctor();
            int selectedIdx = 0;
            for (std::size_t i = 0; i < avail.size(); ++i) {
                list->Add(StringW(diffLabel(avail[i])));
                if (avail[i] == shownDiff) {
                    selectedIdx = static_cast<int>(i);
                }
            }
            gDiffPickerSyncing = true;
            gDiffPickerSegs->SetTexts(list->i___System__Collections__Generic__IReadOnlyList_1_T_(), nullptr);
            gDiffPickerSegs->SelectCellWithNumber(selectedIdx);
            gDiffPickerSyncing = false;
        }

        const bool canChange = (snap.isHost() || own) && snap.startStage == xc::protocol::StartStage::None;
        if (gDiffPickerGroup.isAlive()) {
            gDiffPickerGroup->set_interactable(canChange);
            gDiffPickerGroup->set_alpha(canChange ? 1.0f : 0.6f);
        }
    } catch (...) {
        gDiffPickerSyncing = false;
    }
}

void NativeLobbyUi::refreshSongCard(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    try {
        if (!gSongCardRoot.isAlive()) return;
        const bool show = gXcActive && snap.selection.has_value();
        gSongCardRoot->SetActive(show);
        if (!show) {
            gScLoadedCoverId.clear();
            if (gScCover.isAlive()) {
                gScCover->set_sprite(nullptr);
                gScCover->get_gameObject()->SetActive(false);
            }
            return;
        }

        const auto& sel = *snap.selection;
        auto* lvl = MultiplayerBridge::instance().findLevel(sel.level.levelId);
        auto bd = static_cast<GlobalNamespace::BeatmapDifficulty>(static_cast<int>(sel.level.difficulty));
#ifdef XC_BS_1_45_3
        GlobalNamespace::BeatmapBasicData* basic =
            lvl ? lvl->GetDifficultyBeatmapData(
                      GlobalNamespace::GameplayType::BeatSaber,
                      findBeatmapCharacteristicEnum(sel.level.characteristic),
                      bd)
                : nullptr;
#else
        auto* charSO = lvl ? findBeatmapCharacteristic(sel.level.characteristic) : nullptr;
        GlobalNamespace::BeatmapBasicData* basic =
            (lvl && charSO) ? lvl->GetDifficultyBeatmapData(charSO, bd) : nullptr;
#endif

        const bool missingLocalCounts =
            (lvl == nullptr) ||
            (basic != nullptr && basic->notesCount <= 0 && basic->obstaclesCount <= 0 && basic->bombsCount <= 0);
        std::optional<BeatSaverPreview> preview;
        if (missingLocalCounts) {
            MultiplayerBridge::instance().requestBeatSaverPreviewForLevel(sel.level.levelId);
            preview = MultiplayerBridge::instance().cachedPreview(sel.level.levelId);
        }

        // Title + SubName (escaped for TMP rich text, matching PC SongCard.cs:141-143)
        std::string rawTitle;
        std::string rawSubName;
        std::string rawAuthor;
        std::string rawMapper;

        if (lvl) {
            rawTitle = (lvl->songName && static_cast<std::string>(lvl->songName).size() > 0)
                           ? static_cast<std::string>(lvl->songName)
                           : (sel.songName.empty() ? sel.level.levelId : sel.songName);
            rawSubName = lvl->songSubName ? static_cast<std::string>(lvl->songSubName) : "";
            rawAuthor = lvl->songAuthorName ? static_cast<std::string>(lvl->songAuthorName) : sel.songAuthor;
            if (basic && basic->mappers && basic->mappers.size() > 0) {
                rawMapper = joinStringArray(basic->mappers);
            }
            if (rawMapper.empty()) {
                rawMapper = joinStringArray(lvl->allMappers);
            }
            if (rawMapper.empty()) {
                rawMapper = sel.mapper;
            }
        } else {
            rawTitle = sel.songName.empty()
                           ? ((preview && !preview->songName.empty()) ? preview->songName : sel.level.levelId)
                           : sel.songName;
            rawSubName = preview ? preview->songSubName : "";
            rawAuthor = sel.songAuthor.empty()
                            ? ((preview && !preview->songAuthor.empty()) ? preview->songAuthor : "")
                            : sel.songAuthor;
            rawMapper = sel.mapper.empty()
                            ? ((preview && !preview->mapper.empty()) ? preview->mapper : "")
                            : sel.mapper;
        }

        if (gScTitle.isAlive()) {
            std::string safeTitle = escapePlayerNameForTmp(rawTitle);
            if (!rawSubName.empty()) {
                safeTitle += " <size=70%><color=#AAAAAA>" + escapePlayerNameForTmp(rawSubName) + "</color></size>";
            }
            gScTitle->set_text(safeTitle);
        }
        if (gScByline.isAlive()) {
            std::string safeAuthor = escapePlayerNameForTmp(rawAuthor);
            std::string safeMapper = escapePlayerNameForTmp(rawMapper);
            std::string by = safeAuthor;
            if (!safeMapper.empty()) {
                if (!by.empty()) by += "  ·  ";
                by += "Mapped by <u>" + safeMapper + "</u>";
            }
            gScByline->set_text(by.empty() ? "Custom Beatmap" : by);
        }

        // Cover art: hide image object completely while sprite is null / loading so no white square flashes!
        if (lvl) {
            loadSongCardCoverAsync(sel.level.levelId);
        } else {
            gScLoadedCoverId.clear();
            if (gScCover.isAlive()) {
                if (preview && preview->coverSprite) {
                    gScCover->set_sprite(preview->coverSprite);
                    gScCover->get_gameObject()->SetActive(true);
                } else {
                    gScCover->set_sprite(nullptr);
                    gScCover->get_gameObject()->SetActive(false);
                }
            }
        }

        // All 8 beatmap metrics (exact 1:1 PC SongCard.SetStats!)
        std::string sLen = "–";
        std::string sBpm = "–";
        std::string sNps = "–";
        std::string sNjs = "–";
        std::string sOff = "–";
        std::string sNotes = "–";
        std::string sWalls = "–";
        std::string sBombs = "–";

        auto findPreviewDiff = [&]() -> const xc::multiplayer::BeatSaverDiffStats* {
            if (!preview.has_value()) return nullptr;
            const std::string wantChar = sel.level.characteristic.empty() ? "Standard" : sel.level.characteristic;
            for (const auto& d : preview->diffs) {
                if (d.difficulty == sel.level.difficulty &&
                    iequalsAscii(d.characteristic.empty() ? "Standard" : d.characteristic, wantChar)) {
                    return &d;
                }
            }
            return nullptr;
        };

        if (lvl) {
            float dur = (std::isfinite(lvl->songDuration) && lvl->songDuration >= 0.0f) ? lvl->songDuration : 0.0f;
            sLen = formatDuration(dur);
            if (std::isfinite(lvl->beatsPerMinute) && lvl->beatsPerMinute > 0.0f) {
                sBpm = std::to_string(static_cast<int>(std::round(lvl->beatsPerMinute)));
            }
            if (basic) {
                int notes = std::max(0, basic->notesCount);
                int walls = std::max(0, basic->obstaclesCount);
                int bombs = std::max(0, basic->bombsCount);
                float njs = (basic->noteJumpMovementSpeed > 0.0f)
                                ? basic->noteJumpMovementSpeed
                                : GlobalNamespace::BeatmapDifficultyMethods::DefaultNoteJumpMovementSpeed(bd);
                float off = basic->noteJumpStartBeatOffset;
                sNjs = formatDecimalTrim(njs, 1);
                sOff = formatDecimalTrim(off, 2);

                const bool hasCounts = (notes > 0 || walls > 0 || bombs > 0);
                if (hasCounts) {
                    float nps = (dur > 0.0f) ? (static_cast<float>(notes) / dur) : 0.0f;
                    sNps = formatFixed2(nps);
                    sNotes = std::to_string(notes);
                    sWalls = std::to_string(walls);
                    sBombs = std::to_string(bombs);
                } else if (const auto* matchedDiff = findPreviewDiff()) {
                    float nps = matchedDiff->nps;
                    if (nps <= 0.0f && dur > 0.0f && matchedDiff->notes > 0) {
                        nps = static_cast<float>(matchedDiff->notes) / dur;
                    }
                    sNps = formatFixed2(nps);
                    sNotes = std::to_string(std::max(0, matchedDiff->notes));
                    sWalls = std::to_string(std::max(0, matchedDiff->obstacles));
                    sBombs = std::to_string(std::max(0, matchedDiff->bombs));
                }
            }
        } else if (preview.has_value()) {
            if (preview->durationSec > 0) {
                sLen = formatDuration(static_cast<float>(preview->durationSec));
            }
            if (preview->bpm > 0.0f) {
                sBpm = std::to_string(static_cast<int>(std::round(preview->bpm)));
            }
            if (const auto* matchedDiff = findPreviewDiff()) {
                float nps = matchedDiff->nps;
                if (nps <= 0.0f && preview->durationSec > 0 && matchedDiff->notes > 0) {
                    nps = static_cast<float>(matchedDiff->notes) / static_cast<float>(preview->durationSec);
                }
                sNps = formatFixed2(nps);
                sNjs = formatDecimalTrim(matchedDiff->njs, 1);
                sOff = formatDecimalTrim(matchedDiff->offset, 2);
                sNotes = std::to_string(std::max(0, matchedDiff->notes));
                sWalls = std::to_string(std::max(0, matchedDiff->obstacles));
                sBombs = std::to_string(std::max(0, matchedDiff->bombs));
            }
        }

        if (gScStatLength.isAlive()) gScStatLength->set_text(sLen);
        if (gScStatBpm.isAlive()) gScStatBpm->set_text(sBpm);
        if (gScStatNps.isAlive()) gScStatNps->set_text(sNps);
        if (gScStatNjs.isAlive()) gScStatNjs->set_text(sNjs);
        if (gScStatOffset.isAlive()) gScStatOffset->set_text(sOff);
        if (gScStatNotes.isAlive()) gScStatNotes->set_text(sNotes);
        if (gScStatWalls.isAlive()) gScStatWalls->set_text(sWalls);
        if (gScStatBombs.isAlive()) gScStatBombs->set_text(sBombs);

        if (gScDiff.isAlive()) {
            std::string d;
            if (!sel.level.characteristic.empty() && sel.level.characteristic != "Standard") {
                d = sel.level.characteristic + " · ";
            }
            d += diffLabel(sel.level.difficulty);
            d = toUpperAscii(std::move(d));
            std::string mods = formatModifiers(sel.modifiers, sel.songSpeed);
            if (!mods.empty()) d += "  ·  " + mods;
            gScDiff->set_text(d);
        }
    } catch (...) {
    }
}

void NativeLobbyUi::refreshStatusAndTitleIcons(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    try {
        // Keep title bar icons strictly synced with whether LobbySetupViewController is actually visible
        // (so Leave confirmation dialog, Song Selector, Modifiers, or Results hide them cleanly).
        if (gTitleIconsRoot.isAlive()) {
            bool lobbyVisible = gXcActive && gLobbySetup.isAlive() &&
                                gLobbySetup->get_gameObject()->get_activeInHierarchy();
            if (gTitleIconsRoot->get_activeSelf() != lobbyVisible) {
                gTitleIconsRoot->SetActive(lobbyVisible);
            }
        }

        // Title bar quick icon buttons (exact PC LobbyControlsPanel.cs icons!)
        const bool isCustom = (snap.kind != xc::protocol::RoomKind::QuickPlay);
        const bool isHost = snap.isHost();
        if (gBtnToggleCode.isAlive()) {
            xc::quest::ui::setActive(gBtnToggleCode->get_gameObject(), isCustom);
        }
        if (gBtnRerollCode.isAlive()) {
            xc::quest::ui::setActive(gBtnRerollCode->get_gameObject(), isCustom && isHost);
        }
        if (gBtnTogglePublic.isAlive()) {
            xc::quest::ui::setActive(gBtnTogglePublic->get_gameObject(), isCustom && isHost);
        }
        int pubState = snap.settings.isPublic ? 1 : 0;
        if (pubState != gLastPublicIconState) {
            gLastPublicIconState = pubState;
            if (gIconTogglePublic.isAlive()) {
                gIconTogglePublic->SetIcon(snap.settings.isPublic ? "#GlobalIcon" : "#LockIcon");
            }
            if (gHintTogglePublic.isAlive()) {
                gHintTogglePublic->set_text(snap.settings.isPublic
                                                ? "Room is public — click to make private"
                                                : "Room is private — click to make public");
            }
        }

        // Compact status + Join / Watch controls below native Start button (exact 1:1 PC LobbyControlsPanel.cs)
        if (!gStatusBarRoot.isAlive() || !gStatusBarText.isAlive()) return;
        const bool inGameplay = MultiplayerBridge::instance().isInGameplay();
        const bool canJoinRound = snap.inRoom && snap.phase == xc::protocol::RoomPhase::Playing && !inGameplay;

        std::string line;
        int64_t estServerNow = xc::multiplayer::MultiplayerSession::nowMonoMs() + snap.clockOffsetMs;
        int secLeft = (snap.countdownEndServerMs > 0)
            ? static_cast<int>(std::max<int64_t>(0, (snap.countdownEndServerMs - estServerNow + 999) / 1000))
            : 0;

        if (snap.startStage == xc::protocol::StartStage::WaitingForMaps) {
            line = "<color=#FFD54F>Waiting for downloads (" + std::to_string(secLeft) + " s)</color>";
        } else if (snap.startStage == xc::protocol::StartStage::Countdown) {
            line = "<color=#FFD54F>Starting in " + std::to_string(secLeft) + " s</color>";
        } else if (snap.phase == xc::protocol::RoomPhase::Playing && !inGameplay) {
            line = "<color=#00E5FF>Round in progress</color>";
        } else if (snap.phase == xc::protocol::RoomPhase::Loading && !inGameplay) {
            line = "<color=#FFD54F>Players loading level…</color>";
        } else if (snap.kind == xc::protocol::RoomKind::QuickPlay && snap.phase == xc::protocol::RoomPhase::Lobby) {
            line = "Suggest a level and press Ready";
        } else if (snap.phase == xc::protocol::RoomPhase::Lobby &&
                   snap.pickerPlayerId == snap.localPlayerId && !snap.isHost()) {
            line = "<color=#00E5FF>Your turn: pick the song</color>";
        } else if (snap.phase == xc::protocol::RoomPhase::Lobby &&
                   snap.pickerPlayerId != snap.hostPlayerId && snap.pickerPlayerId != 0) {
            line = escapePlayerNameForTmp(nameOfPlayer(snap, snap.pickerPlayerId)) + " picks the song";
        } else if (snap.phase == xc::protocol::RoomPhase::Lobby &&
                   snap.settings.songSelection == xc::protocol::SongPickMode::Vote) {
            line = "Vote: suggest a song, the most wanted one is played";
        } else {
            std::string notice = MultiplayerBridge::instance().lastNotice();
            if (!notice.empty()) {
                line = "<color=#FFAA66>" + escapePlayerNameForTmp(notice) + "</color>";
            }
        }

        const bool hasStatus = !line.empty();
        const bool showBar = hasStatus || canJoinRound;
        gStatusBarRoot->SetActive(showBar);
        if (showBar && gLobbySetup.isAlive()) {
            // Dynamic placement directly below _startGameReadyButton / _cancelGameUnreadyButton (PC LobbyControlsPanel.Place)
            auto* startBtn = safePtr(gLobbySetup->_startGameReadyButton);
            auto* cancelBtn = safePtr(gLobbySetup->_cancelGameUnreadyButton);
            UnityEngine::RectTransform* anchor = nullptr;
            if (startBtn && startBtn->get_gameObject()->get_activeInHierarchy()) {
                if (auto* srt = startBtn->GetComponent<UnityEngine::RectTransform*>()) {
                    if (srt->get_rect().get_height() > 0.0f) anchor = srt;
                }
            }
            if (!anchor && cancelBtn && cancelBtn->get_gameObject()->get_activeInHierarchy()) {
                if (auto* crt = cancelBtn->GetComponent<UnityEngine::RectTransform*>()) {
                    if (crt->get_rect().get_height() > 0.0f) anchor = crt;
                }
            }
            auto* parent = safePtr(gStatusBarRoot->get_transform()->get_parent());
            if (anchor && parent) {
                auto aRect = anchor->get_rect();
                auto bottom = parent->InverseTransformPoint(
                    anchor->TransformPoint(UnityEngine::Vector3(aRect.get_center().x, aRect.get_yMin(), 0.0f)));
                float y = bottom.y - 2.0f;
                gStatusBarLastY = y;
                gStatusBarHasLastY = true;
                gStatusBarRoot->get_transform()->set_localPosition(UnityEngine::Vector3(0.0f, y, 0.0f));
            } else if (gStatusBarHasLastY) {
                gStatusBarRoot->get_transform()->set_localPosition(UnityEngine::Vector3(0.0f, gStatusBarLastY, 0.0f));
            }
        }
        if (gStatusBarCard.isAlive()) {
            gStatusBarCard->SetActive(hasStatus);
        }
        if (hasStatus) {
            gStatusBarText->set_text(line);
        }
        if (gRunningBtnsRow.isAlive()) {
            gRunningBtnsRow->SetActive(canJoinRound);
        }
        if (canJoinRound && gBtnJoinRound.isAlive() && gBtnWatchRound.isAlive()) {
            const auto* local = snap.localPlayer();
            bool hasMap = local && local->mapAvailability == xc::protocol::MapAvailability::Ready;
            bool hasTargets = std::any_of(snap.currentParticipants.begin(), snap.currentParticipants.end(),
                [&](int32_t id) { return id != snap.localPlayerId; });
            bool blocked = std::find(snap.ruleViolatorIds.begin(), snap.ruleViolatorIds.end(), snap.localPlayerId)
                           != snap.ruleViolatorIds.end();
            gBtnJoinRound->set_interactable(hasMap && !blocked);
            gBtnWatchRound->set_interactable(hasMap && hasTargets);
        }
    } catch (...) {
    }
}

void NativeLobbyUi::refreshRightTabBar(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    try {
        if (!gRightTabRoot.isAlive()) return;
        const bool hasSong = snap.selection.has_value();
        const int wanted = (gRightIsLeaderboard && hasSong) ? 1 : 0;
        if (gRightTabSegs.isAlive()) {
            gRightTabSyncing = true;
            if (gRightTabSegs->get_selectedCellNumber() != wanted) {
                gRightTabSegs->SelectCellWithNumber(wanted);
            }
            if (auto* cells = gRightTabSegs->_cells) {
                if (cells->get_Count() > 0) {
                    if (auto* c0 = safePtr(cells->get_Item(0))) c0->set_interactable(true);
                }
                if (cells->get_Count() > 1) {
                    if (auto* c1 = safePtr(cells->get_Item(1))) c1->set_interactable(hasSong);
                }
            }
            gRightTabSyncing = false;
        }
        syncLeaderboardStatsFooter();
    } catch (...) {
        gRightTabSyncing = false;
    }
}

void NativeLobbyUi::resetHandles() noexcept {
    setActive(false);
    gNativePlayerListGuardActive = false;
    gCodeVisible = false;
    gLobbySetup = nullptr;
    gGameplaySetup = nullptr;
    gMpPanel = nullptr;
    gNativePlayerList = nullptr;
    gPlayersDataModel = nullptr;
    gLeaderboard = nullptr;
    gLeaderboardStatsFooter = nullptr;
    gTitleBar = nullptr;
    gOnOpenModSettings = nullptr;
    gOnSelectRightTab = nullptr;
    gOnCodeVisChanged = nullptr;

    gLeftTabRoot = nullptr;
    gLtReadOnlyHintObj = nullptr;
    gLtScrollContent = nullptr;
    gLtWasHost = false;
    gHostActionRow = nullptr;
    gHostConfirmRow = nullptr;
    gHostConfirmBtn = nullptr;
    gHostPlayerModal = nullptr;
    gHostModalNameText = nullptr;
    gHostModalStatusText = nullptr;
    gHostModalSugText = nullptr;
    gHostModalTargetId = 0;
    gHostModalVisible = false;
    gPlayerRowIds.clear();
    gLtPublic = nullptr;
    gLtLayout = nullptr;
    gLtPickMode = nullptr;
    gLtPerDiff = nullptr;
    gLtPerMods = nullptr;
    gLtCountdown = nullptr;
    gLtSkipResults = nullptr;
    gLtResultsWait = nullptr;
    gLtSubmission = nullptr;
    gLtBlockedMods = nullptr;

    gDiffPickerRoot = nullptr;
    gDiffPickerGroup = nullptr;
    gDiffPickerSegs = nullptr;
    gDiffPickerBg = nullptr;
    gDiffPickerShown.clear();
    gDiffPickerShownKey.clear();
    gDiffPickerSyncing = false;
    gDiffPickerHasLastY = false;
    gDiffPickerLastY = 0.0f;

    gSongCardRoot = nullptr;
    gScCover = nullptr;
    gScTitle = nullptr;
    gScByline = nullptr;
    gScStatLength = nullptr;
    gScStatBpm = nullptr;
    gScStatNps = nullptr;
    gScStatNjs = nullptr;
    gScStatOffset = nullptr;
    gScStatNotes = nullptr;
    gScStatWalls = nullptr;
    gScStatBombs = nullptr;
    gScDiff = nullptr;
    gScLoadedCoverId.clear();

    gStatusBarRoot = nullptr;
    gStatusBarCard = nullptr;
    gStatusBarText = nullptr;
    gRunningBtnsRow = nullptr;
    gBtnJoinRound = nullptr;
    gBtnWatchRound = nullptr;
    gStatusBarHasLastY = false;
    gStatusBarLastY = 0.0f;

    gTitleIconsRoot = nullptr;
    gBtnToggleCode = nullptr;
    gBtnRerollCode = nullptr;
    gBtnTogglePublic = nullptr;
    gIconTogglePublic = nullptr;
    gHintTogglePublic = nullptr;
    gLastPublicIconState = -1;

    gRightTabRoot = nullptr;
    gRightTabSegs = nullptr;
    gRightTabSyncing = false;

    gLastLobbySig.clear();
    gLastPlayerListSig.clear();
    gSetupAsHost = -1;
    gDefaultCancelLabel.clear();
    gRightIsLeaderboard = false;
}

}  // namespace xc::quest::ui
