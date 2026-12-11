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

#include "GlobalNamespace/BeatmapCharacteristicSO.hpp"
#include "GlobalNamespace/BeatmapDifficulty.hpp"
#include "GlobalNamespace/BeatmapDifficultyMask.hpp"
#include "GlobalNamespace/BeatmapKey.hpp"
#include "GlobalNamespace/BeatmapLevel.hpp"
#include "GlobalNamespace/BeatmapLevelSelectionMask.hpp"
#include "GlobalNamespace/CannotStartGameReason.hpp"
#include "GlobalNamespace/EditableBeatmapSelectionView.hpp"
#include "GlobalNamespace/EditableModifiersSelectionView.hpp"
#include "GlobalNamespace/GameplayModifierMask.hpp"
#include "GlobalNamespace/IPreviewMediaData.hpp"
#include "GlobalNamespace/LevelStatsView.hpp"
#include "GlobalNamespace/LobbyPlayerData.hpp"
#include "GlobalNamespace/MultiplayerLobbyState.hpp"
#include "GlobalNamespace/MultiplayerSettingsPanelController.hpp"
#include "GlobalNamespace/SongPackMask.hpp"
#include "HMUI/ImageView.hpp"
#include "System/Threading/Tasks/Task_1.hpp"
#include "TMPro/TMP_Text.hpp"
#include "TMPro/TextMeshProUGUI.hpp"
#include "UnityEngine/CanvasGroup.hpp"
#include "UnityEngine/GameObject.hpp"
#include "UnityEngine/Quaternion.hpp"
#include "UnityEngine/RectOffset.hpp"
#include "UnityEngine/RectTransform.hpp"
#include "UnityEngine/Sprite.hpp"
#include "UnityEngine/UI/Button.hpp"
#include "UnityEngine/UI/LayoutElement.hpp"
#include "UnityEngine/UI/LayoutGroup.hpp"
#include "UnityEngine/Vector2.hpp"
#include "UnityEngine/Vector3.hpp"
#include "beatsaber-hook/shared/utils/typedefs-wrappers.hpp"
#include "bsml/shared/BSML-Lite.hpp"
#include "bsml/shared/BSML/Components/ButtonIconImage.hpp"
#include "bsml/shared/BSML/MainThreadScheduler.hpp"
#include "songcore/shared/SongCore.hpp"

#include "quest/multiplayer_bridge.hpp"
#include "quest/ui/bsml_helpers.hpp"

namespace xc::quest::ui {
namespace {

// Native Beat Saber controllers (main-thread only!)
SafePtrUnity<GlobalNamespace::LobbySetupViewController> gLobbySetup;
SafePtrUnity<GlobalNamespace::GameplaySetupViewController> gGameplaySetup;
SafePtrUnity<GlobalNamespace::MultiplayerSettingsPanelController> gMpPanel;
SafePtrUnity<GlobalNamespace::PlatformLeaderboardViewController> gLeaderboard;
SafePtrUnity<UnityEngine::GameObject> gLeaderboardStatsFooter;
SafePtrUnity<HMUI::TitleViewController> gTitleBar;

// Callbacks into FlowCoordinator
std::function<void()> gOnOpenModSettings;
std::function<void(bool)> gOnSelectRightTab;
std::function<void()> gOnCodeVisChanged;

bool gXcActive = false;
bool gCodeVisible = true;
bool gRightIsLeaderboard = false;
std::string gLastLobbySig;
int gSetupAsHost = -1;  // -1 unset, 0 guest, 1 host
std::string gDefaultCancelLabel;

// --- Left Multiplayer Tab overlays ---
SafePtrUnity<UnityEngine::GameObject> gLeftTabRoot;
SafePtrUnity<BSML::ToggleSetting> gLtPublic;
SafePtrUnity<BSML::DropdownListSetting> gLtLayout;
SafePtrUnity<BSML::DropdownListSetting> gLtPickMode;
SafePtrUnity<BSML::ToggleSetting> gLtPerDiff;
SafePtrUnity<BSML::ToggleSetting> gLtPerMods;
SafePtrUnity<BSML::IncrementSetting> gLtCountdown;
SafePtrUnity<BSML::ToggleSetting> gLtSkipResults;
SafePtrUnity<BSML::IncrementSetting> gLtResultsWait;
SafePtrUnity<BSML::ToggleSetting> gLtSubmission;
bool gLtSyncing = false;

// --- Center floating PC SongCard ---
SafePtrUnity<UnityEngine::GameObject> gSongCardRoot;
SafePtrUnity<HMUI::ImageView> gScCover;
SafePtrUnity<TMPro::TextMeshProUGUI> gScTitle;
SafePtrUnity<TMPro::TextMeshProUGUI> gScByline;
SafePtrUnity<TMPro::TextMeshProUGUI> gScMeta;
SafePtrUnity<TMPro::TextMeshProUGUI> gScDiff;
std::string gScLoadedCoverId;

// --- Center below-Start status / results bar ---
SafePtrUnity<UnityEngine::GameObject> gStatusBarRoot;
SafePtrUnity<TMPro::TextMeshProUGUI> gStatusBarText;

// --- Top TitleBar quick icon buttons (exact PC LobbyIconBarView.bsml!) ---
SafePtrUnity<UnityEngine::GameObject> gTitleIconsRoot;
SafePtrUnity<UnityEngine::UI::Button> gBtnToggleCode;
SafePtrUnity<UnityEngine::UI::Button> gBtnRerollCode;
SafePtrUnity<UnityEngine::UI::Button> gBtnTogglePublic;
SafePtrUnity<BSML::ButtonIconImage> gIconTogglePublic;
int gLastPublicIconState = -1;

// --- Right Screen bottom Lobby | Global tab bar ---
SafePtrUnity<UnityEngine::GameObject> gRightTabRoot;
SafePtrUnity<UnityEngine::UI::Button> gRightTabLobbyBtn;
SafePtrUnity<UnityEngine::UI::Button> gRightTabGlobalBtn;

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
    int total = std::max(0, static_cast<int>(std::round(seconds)));
    std::ostringstream ss;
    ss << (total / 60) << ":" << std::setw(2) << std::setfill('0') << (total % 60);
    return ss.str();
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
                        if (sprite) gScCover->set_sprite(sprite.ptr());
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
          spacing='1.2' pad='0' pref-width='96' pref-height='74'>
  <horizontal spacing='2' child-align='MiddleCenter' pref-width='92' pref-height='8'>
    <text text='XC Settings' font-size='3.6' color='#00E5FF' align='Left' pref-width='52' word-wrapping='false' overflow-mode='Ellipsis' />
    <button tags='lt-btn-settings' text='OPEN' pref-width='26' pref-height='7' font-size='3.1' />
  </horizontal>
  <vertical tags='lt-scroll-box' pref-width='94' pref-height='64' />
</vertical>
)xml";

constexpr std::string_view kFloatingSongCardBsml = R"xml(
<vertical bg='round-rect-panel' background-color='#000000' background-alpha='0.64'
          pad-left='3.5' pad-right='3.5' pad-top='1.8' pad-bottom='1.2'
          spacing='0.5' pref-width='92' child-control-height='true' child-expand-height='false'>
  <horizontal spacing='2.8' child-expand-width='false' child-align='MiddleLeft' pref-height='14.5'>
    <image tags='sc-cover' preserve-aspect='true' pref-width='14' pref-height='14' />
    <vertical spacing='0.3' child-control-height='true' child-expand-height='false' pref-width='68'>
      <text tags='sc-title' text='' font-size='4.1' align='Left' pref-width='68' word-wrapping='false' overflow-mode='Ellipsis' />
      <text tags='sc-byline' text='' font-size='2.8' color='#CCCCCC' align='Left' pref-width='68' word-wrapping='false' overflow-mode='Ellipsis' />
      <text tags='sc-meta' text='' font-size='2.6' color='#9AA5AD' align='Left' pref-width='68' rich-text='true' word-wrapping='false' overflow-mode='Ellipsis' />
    </vertical>
  </horizontal>
  <text tags='sc-diff' text='' font-size='3.0' color='#00E5FF' align='Center' pref-width='85' word-wrapping='false' overflow-mode='Ellipsis' />
</vertical>
)xml";

constexpr std::string_view kLobbyStatusBarBsml = R"xml(
<vertical bg='round-rect-panel' background-color='#000000' background-alpha='0.56'
          pad-left='3.5' pad-right='3.5' pad-top='1.2' pad-bottom='1.2'
          pref-width='96' child-control-height='true' child-expand-height='false'>
  <text tags='sb-text' text='' font-size='2.9' color='#EEEEEE' align='Center' pref-width='88' rich-text='true' word-wrapping='true' />
</vertical>
)xml";

constexpr std::string_view kTitleQuickBarBsml = R"xml(
<horizontal spacing='1.5' child-expand-width='false' child-align='MiddleLeft' pref-height='8'>
  <icon-button tags='tb-code' icon='#ArcVisibilityIcon' pref-width='8' pref-height='8' pad='0' hover-hint='Show / hide room code in title bar' />
  <icon-button tags='tb-reroll' icon='#RandomIcon' pref-width='8' pref-height='8' pad='0' hover-hint='Generate new room code' />
  <icon-button tags='tb-public' icon='#LockIcon' pref-width='8' pref-height='8' pad='0' hover-hint='Toggle Public / Private room' />
</horizontal>
)xml";

constexpr std::string_view kRightTabBarBsml = R"xml(
<horizontal bg='round-rect-panel' background-color='#000000' background-alpha='0.64'
            pad-left='1.5' pad-right='1.5' pad-top='0.8' pad-bottom='0.8'
            spacing='1.5' pref-width='60' pref-height='7.6' child-align='MiddleCenter'>
  <button tags='rt-lobby' text='LOBBY' pref-width='27' pref-height='6.2' font-size='3.1' />
  <button tags='rt-global' text='GLOBAL' pref-width='27' pref-height='6.2' font-size='3.1' />
</horizontal>
)xml";

}  // namespace

NativeLobbyUi& NativeLobbyUi::instance() noexcept {
    static NativeLobbyUi inst;
    return inst;
}

void NativeLobbyUi::attach(GlobalNamespace::LobbySetupViewController* lobbySetup,
                           GlobalNamespace::GameplaySetupViewController* gameplaySetup,
                           GlobalNamespace::PlatformLeaderboardViewController* leaderboard,
                           HMUI::TitleViewController* titleBar,
                           std::function<void()> onOpenModSettings,
                           std::function<void(bool showLeaderboard)> onSelectRightTab,
                           std::function<void()> onCodeVisibilityChanged) noexcept {
    try {
        gLobbySetup = lobbySetup;
        gGameplaySetup = gameplaySetup;
        gLeaderboard = leaderboard;
        gTitleBar = titleBar;
        gOnOpenModSettings = std::move(onOpenModSettings);
        gOnSelectRightTab = std::move(onSelectRightTab);
        gOnCodeVisChanged = std::move(onCodeVisibilityChanged);

        if (gGameplaySetup.isAlive()) {
            gMpPanel = gGameplaySetup->_multiplayerSettingsPanelController.ptr();
        }
        if (gLeaderboard.isAlive() && gLeaderboard->_levelStatsView) {
            gLeaderboardStatsFooter = gLeaderboard->_levelStatsView->get_gameObject();
        }

        attachLeftMultiplayerTab();
        attachSongCardAndControls();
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
        bindButton(parser, "lt-btn-settings", []() {
            if (gOnOpenModSettings) gOnOpenModSettings();
        });

        if (auto* scrollBox = findTagged(parser, "lt-scroll-box")) {
            auto* content = createBoundedScrollContent(scrollBox->get_transform().ptr(), 84.0f, 1.2f);
            if (content) {
                auto s = MultiplayerBridge::instance().roomSnapshot().settings;
                constexpr float kRowH = 7.4f;
                constexpr float kRowW = 82.0f;

                gLtPublic = BSML::Lite::CreateToggle(content, "Public room", s.isPublic, [](bool v) {
                    sendSettingChange([v](auto& st) { st.isPublic = v; });
                });
                fixSettingRow(gLtPublic.ptr(), content, kRowH, kRowW);

                static std::array<std::string_view, 3> kLayouts{"Lanes", "Front", "Gallery"};
                gLtLayout = BSML::Lite::CreateDropdown(content, "Players in the song", layoutLabel(s.layout), kLayouts,
                    [](StringW val) {
                        auto l = parseLayoutLabel(static_cast<std::string>(val));
                        sendSettingChange([l](auto& st) { st.layout = l; });
                    });
                fixSettingRow(gLtLayout.ptr(), content, kRowH, kRowW);

                static std::array<std::string_view, 4> kPickModes{"Host picks", "Vote", "Round robin", "Random player"};
                gLtPickMode = BSML::Lite::CreateDropdown(content, "Song choice", pickModeLabel(s.songSelection), kPickModes,
                    [](StringW val) {
                        auto pm = parsePickModeLabel(static_cast<std::string>(val));
                        sendSettingChange([pm](auto& st) { st.songSelection = pm; });
                    });
                fixSettingRow(gLtPickMode.ptr(), content, kRowH, kRowW);

                gLtPerDiff = BSML::Lite::CreateToggle(content, "Own difficulty per player", s.perPlayerDifficulty, [](bool v) {
                    sendSettingChange([v](auto& st) { st.perPlayerDifficulty = v; });
                });
                fixSettingRow(gLtPerDiff.ptr(), content, kRowH, kRowW);

                gLtPerMods = BSML::Lite::CreateToggle(content, "Own modifiers per player", s.perPlayerModifiers, [](bool v) {
                    sendSettingChange([v](auto& st) { st.perPlayerModifiers = v; });
                });
                fixSettingRow(gLtPerMods.ptr(), content, kRowH, kRowW);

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

                gLtSkipResults = BSML::Lite::CreateToggle(content, "Skip results", s.skipResults, [](bool v) {
                    sendSettingChange([v](auto& st) { st.skipResults = v; });
                });
                fixSettingRow(gLtSkipResults.ptr(), content, kRowH, kRowW);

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

                gLtSubmission = BSML::Lite::CreateToggle(content, "Leaderboard upload", s.allowScoreSubmission, [](bool v) {
                    sendSettingChange([v](auto& st) { st.allowScoreSubmission = v; });
                });
                fixSettingRow(gLtSubmission.ptr(), content, kRowH, kRowW);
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
            rt->set_sizeDelta(UnityEngine::Vector2(92.0f, 22.0f));
            rt->set_localScale(UnityEngine::Vector3::get_one());
            rt->set_localRotation(UnityEngine::Quaternion::get_identity());
            auto* le = root->AddComponent<UnityEngine::UI::LayoutElement*>();
            if (le) le->set_ignoreLayout(true);

            auto parser = parseBsml(kFloatingSongCardBsml, rt, nullptr, 0.78f);
            gScCover = findTaggedComponent<HMUI::ImageView>(parser, "sc-cover");
            gScTitle = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "sc-title");
            gScByline = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "sc-byline");
            gScMeta = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "sc-meta");
            gScDiff = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "sc-diff");

            root->SetActive(false);
            gSongCardRoot = root;
        }

        // 2. Compact XC status / results banner below Beat Saber's native Start button
        if (!gStatusBarRoot.isAlive()) {
            auto* root = UnityEngine::GameObject::New_ctor("XcLobbyStatusBar");
            auto* rt = root->AddComponent<UnityEngine::RectTransform*>();
            rt->SetParent(lobbyRt, false);
            rt->set_anchorMin(UnityEngine::Vector2(0.5f, 0.0f));
            rt->set_anchorMax(UnityEngine::Vector2(0.5f, 0.0f));
            rt->set_pivot(UnityEngine::Vector2(0.5f, 0.0f));
            rt->set_anchoredPosition(UnityEngine::Vector2(0.0f, 4.0f));
            rt->set_sizeDelta(UnityEngine::Vector2(96.0f, 12.0f));
            rt->set_localScale(UnityEngine::Vector3::get_one());
            rt->set_localRotation(UnityEngine::Quaternion::get_identity());
            auto* le = root->AddComponent<UnityEngine::UI::LayoutElement*>();
            if (le) le->set_ignoreLayout(true);

            auto parser = parseBsml(kLobbyStatusBarBsml, rt, nullptr, 0.56f);
            gStatusBarText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "sb-text");
            root->SetActive(false);
            gStatusBarRoot = root;
        }
    } catch (const std::exception& e) {
        UiLog.error("attachSongCardAndControls exception: {}", e.what());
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
        gLastPublicIconState = -1;

        // Enlarge quick icons cleanly inside their 8x8 buttons (exact PC EnlargeQuickIcons!)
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
        if (!gLeaderboard.isAlive()) return;

        auto* root = UnityEngine::GameObject::New_ctor("XcLobbyRightTabs");
        auto* rt = root->AddComponent<UnityEngine::RectTransform*>();
        rt->SetParent(gLeaderboard->get_rectTransform(), false);
        rt->set_anchorMin(UnityEngine::Vector2(0.5f, 0.0f));
        rt->set_anchorMax(UnityEngine::Vector2(0.5f, 0.0f));
        rt->set_pivot(UnityEngine::Vector2(0.5f, 0.0f));
        rt->set_anchoredPosition(UnityEngine::Vector2(0.0f, 1.5f));
        rt->set_sizeDelta(UnityEngine::Vector2(60.0f, 7.6f));
        rt->set_localScale(UnityEngine::Vector3::get_one());
        rt->set_localRotation(UnityEngine::Quaternion::get_identity());
        auto* le = root->AddComponent<UnityEngine::UI::LayoutElement*>();
        if (le) le->set_ignoreLayout(true);

        auto parser = parseBsml(kRightTabBarBsml, rt, nullptr, 0.64f);
        gRightTabLobbyBtn = bindButton(parser, "rt-lobby", []() {
            if (gOnSelectRightTab) gOnSelectRightTab(false);
        });
        gRightTabGlobalBtn = bindButton(parser, "rt-global", []() {
            if (gOnSelectRightTab) gOnSelectRightTab(true);
        });

        root->SetActive(false);
        gRightTabRoot = root;
    } catch (const std::exception& e) {
        UiLog.error("attachRightTabBar exception: {}", e.what());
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
        if (!active) {
            if (gSongCardRoot.isAlive()) gSongCardRoot->SetActive(false);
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
        if (!gRightTabRoot.isAlive() || !rightScreen) return;
        auto hostRt = rightScreen->get_rectTransform();
        if (!hostRt) return;

        auto* rt = gRightTabRoot->GetComponent<UnityEngine::RectTransform*>();
        if (rt && rt->get_parent().ptr() != hostRt.ptr()) {
            rt->SetParent(hostRt, false);
            rt->set_anchorMin(UnityEngine::Vector2(0.5f, 0.0f));
            rt->set_anchorMax(UnityEngine::Vector2(0.5f, 0.0f));
            rt->set_pivot(UnityEngine::Vector2(0.5f, 0.0f));
            rt->set_anchoredPosition(UnityEngine::Vector2(0.0f, 1.5f));
            rt->set_sizeDelta(UnityEngine::Vector2(60.0f, 7.6f));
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
                                gRightTabRoot->get_transform()->get_parent().ptr() == gLeaderboard->get_rectTransform().ptr();
        bool wantFooter = !barOnLeaderboard;
        if (gLeaderboardStatsFooter->get_activeSelf() != wantFooter) {
            gLeaderboardStatsFooter->SetActive(wantFooter);
        }
    } catch (...) {
    }
}

void NativeLobbyUi::invalidate() noexcept {
    gLastLobbySig.clear();
    gSetupAsHost = -1;
}

bool NativeLobbyUi::isCodeVisible() const noexcept {
    return gCodeVisible;
}

void NativeLobbyUi::refresh(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    if (!gXcActive) return;
    refreshLobbySetup(snap);
    refreshLeftMultiplayerTab(snap);
    refreshSongCard(snap);
    refreshStatusAndTitleIcons(snap);
    refreshRightTabBar(snap);
}

void NativeLobbyUi::refreshLobbySetup(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    try {
        if (!gLobbySetup.isAlive()) return;

        std::ostringstream sig;
        sig << snap.inRoom << "|" << snap.isHost() << "|" << static_cast<int>(snap.phase) << "|"
            << static_cast<int>(snap.startStage) << "|" << static_cast<int>(snap.kind) << "|";
        if (const auto* lp = snap.localPlayer()) {
            sig << lp->isReady << "|" << static_cast<int>(lp->mapAvailability) << "|";
        }
        if (snap.selection.has_value()) {
            sig << snap.selection->level.levelId << "|" << snap.selection->level.characteristic << "|"
                << static_cast<int>(snap.selection->level.difficulty) << "|"
                << static_cast<uint32_t>(snap.selection->modifiers) << "|"
                << static_cast<int>(snap.selection->songSpeed) << "|";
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
        const bool allowSong =
            !startingOrInRound &&
            (snap.isHost() || snap.settings.songSelection != xc::protocol::SongPickMode::HostPicks);
        const bool allowMods =
            !startingOrInRound &&
            (snap.isHost() || snap.settings.perPlayerModifiers);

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
        if (auto* bsv = gLobbySetup->_beatmapSelectionView.ptr()) {
            bsv->set_interactable(allowSong);
            if (auto* btn = bsv->_editButton.ptr()) btn->set_interactable(allowSong);
            if (auto* clr = bsv->_clearButton.ptr()) clr->set_interactable(allowSong);
        }
        if (auto* msv = gLobbySetup->_modifiersSelectionView.ptr()) {
            msv->set_interactable(allowMods);
            if (auto* btn = msv->_editButton.ptr()) btn->set_interactable(allowMods);
            if (auto* clr = msv->_clearButton.ptr()) clr->set_interactable(allowMods);
        }

        // Map XC room state to Beat Saber's MultiplayerLobbyState
        GlobalNamespace::MultiplayerLobbyState lobbyState = GlobalNamespace::MultiplayerLobbyState::LobbySetup;
        if (snap.phase == xc::protocol::RoomPhase::Playing) {
            lobbyState = GlobalNamespace::MultiplayerLobbyState::GameRunning;
        } else if (snap.phase == xc::protocol::RoomPhase::Loading) {
            lobbyState = GlobalNamespace::MultiplayerLobbyState::GameStarting;
        } else if (snap.startStage == xc::protocol::StartStage::Countdown) {
            lobbyState = GlobalNamespace::MultiplayerLobbyState::LobbyCountdown;
        }
        gLobbySetup->SetLobbyState(lobbyState);

        // Build local LobbyPlayerData with selected BeatmapKey & GameplayModifiers
        auto* lpd = GlobalNamespace::LobbyPlayerData::New_ctor();
        if (lpd) {
            lpd->set_isPartyOwner(snap.isHost());
            lpd->set_isActive(snap.phase == xc::protocol::RoomPhase::Lobby);
            lpd->set_isReady(snap.localPlayer() && snap.localPlayer()->isReady);
            lpd->set_isInLobby(true);

            if (snap.selection.has_value()) {
                const auto& sel = *snap.selection;
                auto* charSO = findBeatmapCharacteristic(sel.level.characteristic);
                if (charSO) {
                    GlobalNamespace::BeatmapKey key(
                        charSO,
                        static_cast<GlobalNamespace::BeatmapDifficulty>(static_cast<int>(sel.level.difficulty)),
                        sel.level.levelId);
                    lpd->SetBeatmapKey(byref(key));
                }
                lpd->SetGameplayModifiers(toGameModifiers(sel.modifiers, sel.songSpeed));
            } else {
                // Keep remembered modifiers visible even before selecting a song!
                lpd->SetGameplayModifiers(toGameModifiers(
                    MultiplayerBridge::instance().rememberedModifiers(),
                    MultiplayerBridge::instance().rememberedSongSpeed()));
            }
            gLobbySetup->SetLobbyPlayerData(lpd->i___GlobalNamespace__ILobbyPlayerData());
        }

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

        // Missing / downloading players hint
        std::vector<std::string> downloading;
        std::vector<std::string> missing;
        for (const auto& p : snap.players) {
            if (p.mapAvailability == xc::protocol::MapAvailability::Downloading) {
                downloading.push_back(p.info.name);
            } else if (p.mapAvailability == xc::protocol::MapAvailability::Unavailable) {
                missing.push_back(p.info.name);
            }
        }
        std::string missingText;
        if (!downloading.empty()) {
            missingText += "Downloading: ";
            for (std::size_t i = 0; i < downloading.size(); ++i) {
                if (i > 0) missingText += ", ";
                missingText += downloading[i];
            }
        }
        if (!missing.empty()) {
            if (!missingText.empty()) missingText += "  ·  ";
            missingText += "Missing map: ";
            for (std::size_t i = 0; i < missing.size(); ++i) {
                if (i > 0) missingText += ", ";
                missingText += missing[i];
            }
        }
        gLobbySetup->SetPlayersMissingLevelText(missingText);

        // Keep Beat Saber's native Cancel button clickable as "END ROUND" (during Playing/Loading)
        // or "CANCEL" (during Countdown/WaitingForMaps) for the Host — exact PC LobbyPresenter.cs!
        auto* startBtn = gLobbySetup->_startGameReadyButton.ptr();
        auto* cancelBtn = gLobbySetup->_cancelGameUnreadyButton.ptr();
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

void NativeLobbyUi::refreshLeftMultiplayerTab(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    try {
        if (!gLeftTabRoot.isAlive()) return;
        const bool isHost = snap.isHost();
        const auto& s = snap.settings;

        gLtSyncing = true;
        if (gLtPublic.isAlive()) { gLtPublic->set_Value(s.isPublic); gLtPublic->set_interactable(isHost); }
        if (gLtLayout.isAlive()) { setDropdownValueSafe(gLtLayout.ptr(), layoutLabel(s.layout)); gLtLayout->set_interactable(isHost); }
        if (gLtPickMode.isAlive()) { setDropdownValueSafe(gLtPickMode.ptr(), pickModeLabel(s.songSelection)); gLtPickMode->set_interactable(isHost); }
        if (gLtPerDiff.isAlive()) { gLtPerDiff->set_Value(s.perPlayerDifficulty); gLtPerDiff->set_interactable(isHost); }
        if (gLtPerMods.isAlive()) { gLtPerMods->set_Value(s.perPlayerModifiers); gLtPerMods->set_interactable(isHost); }
        if (gLtCountdown.isAlive()) { gLtCountdown->set_Value(static_cast<float>(s.countdownSec)); }
        if (gLtSkipResults.isAlive()) { gLtSkipResults->set_Value(s.skipResults); gLtSkipResults->set_interactable(isHost); }
        if (gLtResultsWait.isAlive()) { gLtResultsWait->set_Value(static_cast<float>(s.resultsTimeoutSec)); }
        if (gLtSubmission.isAlive()) { gLtSubmission->set_Value(s.allowScoreSubmission); gLtSubmission->set_interactable(isHost); }
        gLtSyncing = false;
    } catch (...) {
        gLtSyncing = false;
    }
}

void NativeLobbyUi::refreshSongCard(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    try {
        if (!gSongCardRoot.isAlive()) return;
        const bool show = gXcActive && snap.selection.has_value();
        gSongCardRoot->SetActive(show);
        if (!show) {
            gScLoadedCoverId.clear();
            return;
        }

        const auto& sel = *snap.selection;
        if (gScTitle.isAlive()) {
            gScTitle->set_text(sel.songName.empty() ? sel.level.levelId : sel.songName);
        }
        if (gScByline.isAlive()) {
            std::string by = sel.songAuthor;
            if (!sel.mapper.empty()) {
                if (!by.empty()) by += "  ·  ";
                by += "Mapped by " + sel.mapper;
            }
            gScByline->set_text(by.empty() ? "Custom Beatmap" : by);
        }
        if (gScMeta.isAlive()) {
            auto* lvl = MultiplayerBridge::instance().findLevel(sel.level.levelId);
            std::ostringstream m;
            if (lvl) {
                m << formatDuration(lvl->songDuration) << "  ·  "
                  << static_cast<int>(std::round(lvl->beatsPerMinute))
                  << " BPM  ·  <color=#55FF99>Ready locally</color>";
                loadSongCardCoverAsync(sel.level.levelId);
            } else {
                const auto* lp = snap.localPlayer();
                if (lp && lp->mapAvailability == xc::protocol::MapAvailability::Downloading) {
                    auto it = snap.downloadPercent.find(snap.localPlayerId);
                    int pct = (it != snap.downloadPercent.end()) ? it->second : 0;
                    m << "<color=#00E5FF>Downloading map... " << pct << "%</color>";
                } else if (lp && lp->mapAvailability == xc::protocol::MapAvailability::Unavailable) {
                    m << "<color=#FF6666>Map unavailable locally</color>";
                } else {
                    m << "<color=#FFCC55>Checking local map...</color>";
                }
            }
            gScMeta->set_text(m.str());
        }
        if (gScDiff.isAlive()) {
            std::string d = diffLabel(sel.level.difficulty);
            if (!sel.level.characteristic.empty() && sel.level.characteristic != "Standard") {
                d += " (" + sel.level.characteristic + ")";
            }
            std::string mods = formatModifiers(sel.modifiers, sel.songSpeed);
            if (!mods.empty()) d += "  ·  " + mods;
            gScDiff->set_text(d);
        }
    } catch (...) {
    }
}

void NativeLobbyUi::refreshStatusAndTitleIcons(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    try {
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
        if (gIconTogglePublic.isAlive() && pubState != gLastPublicIconState) {
            gLastPublicIconState = pubState;
            gIconTogglePublic->SetIcon(snap.settings.isPublic ? "#GlobalIcon" : "#LockIcon");
        }

        // Compact status / notice / last-results strip below native Start button
        if (!gStatusBarRoot.isAlive() || !gStatusBarText.isAlive()) return;
        std::string line;
        if (snap.startStage == xc::protocol::StartStage::Countdown && snap.countdownEndServerMs > 0) {
            int64_t estServerNow = xc::multiplayer::MultiplayerSession::nowMonoMs() + snap.clockOffsetMs;
            int sec = static_cast<int>(std::max<int64_t>(0, (snap.countdownEndServerMs - estServerNow + 999) / 1000));
            line = "<color=#FFD54F>Starting in " + std::to_string(sec) + " s...</color>";
        } else if (snap.startStage == xc::protocol::StartStage::WaitingForMaps) {
            line = "<color=#FFD54F>Waiting for players to download map...</color>";
        } else if (snap.phase == xc::protocol::RoomPhase::Playing) {
            line = "<color=#00E5FF>Round in progress</color>";
        } else if (snap.phase == xc::protocol::RoomPhase::Loading) {
            line = "<color=#FFD54F>Players loading level...</color>";
        } else {
            std::string notice = MultiplayerBridge::instance().lastNotice();
            if (!notice.empty()) {
                line = "<color=#FFAA66>" + notice + "</color>";
            } else if (snap.lastResults.has_value() && !snap.lastResults->results.empty()) {
                const auto& top = snap.lastResults->results.front();
                std::ostringstream rs;
                rs << "Last round #1: <color=#00E5FF>" << top.playerName << "</color>  "
                   << std::fixed << std::setprecision(1) << (top.accuracyBasisPoints / 100.0) << "%  (" << top.score << ")";
                line = rs.str();
            }
        }
        gStatusBarRoot->SetActive(!line.empty());
        if (!line.empty()) {
            gStatusBarText->set_text(line);
        }
    } catch (...) {
    }
}

void NativeLobbyUi::refreshRightTabBar(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    try {
        if (!gRightTabRoot.isAlive()) return;
        const bool hasSong = snap.selection.has_value();
        if (gRightTabLobbyBtn.isAlive()) {
            setButtonText(gRightTabLobbyBtn.ptr(),
                          !gRightIsLeaderboard ? "<color=#00E5FF>LOBBY</color>" : "<color=#AAAAAA>LOBBY</color>");
        }
        if (gRightTabGlobalBtn.isAlive()) {
            gRightTabGlobalBtn->set_interactable(hasSong);
            setButtonText(gRightTabGlobalBtn.ptr(),
                          gRightIsLeaderboard ? "<color=#00E5FF>GLOBAL</color>" : "<color=#AAAAAA>GLOBAL</color>");
        }
        syncLeaderboardStatsFooter();
    } catch (...) {
    }
}

void NativeLobbyUi::resetHandles() noexcept {
    setActive(false);
    gLobbySetup = nullptr;
    gGameplaySetup = nullptr;
    gMpPanel = nullptr;
    gLeaderboard = nullptr;
    gLeaderboardStatsFooter = nullptr;
    gTitleBar = nullptr;
    gOnOpenModSettings = nullptr;
    gOnSelectRightTab = nullptr;
    gOnCodeVisChanged = nullptr;

    gLeftTabRoot = nullptr;
    gLtPublic = nullptr;
    gLtLayout = nullptr;
    gLtPickMode = nullptr;
    gLtPerDiff = nullptr;
    gLtPerMods = nullptr;
    gLtCountdown = nullptr;
    gLtSkipResults = nullptr;
    gLtResultsWait = nullptr;
    gLtSubmission = nullptr;

    gSongCardRoot = nullptr;
    gScCover = nullptr;
    gScTitle = nullptr;
    gScByline = nullptr;
    gScMeta = nullptr;
    gScDiff = nullptr;
    gScLoadedCoverId.clear();

    gStatusBarRoot = nullptr;
    gStatusBarText = nullptr;

    gTitleIconsRoot = nullptr;
    gBtnToggleCode = nullptr;
    gBtnRerollCode = nullptr;
    gBtnTogglePublic = nullptr;
    gIconTogglePublic = nullptr;
    gLastPublicIconState = -1;

    gRightTabRoot = nullptr;
    gRightTabLobbyBtn = nullptr;
    gRightTabGlobalBtn = nullptr;

    gLastLobbySig.clear();
    gSetupAsHost = -1;
    gDefaultCancelLabel.clear();
    gRightIsLeaderboard = false;
}

}  // namespace xc::quest::ui
