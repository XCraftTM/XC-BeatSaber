#include "quest/ui/xc_views.hpp"

#include <algorithm>
#include <array>
#include <chrono>
#include <cmath>
#include <exception>
#include <iomanip>
#include <memory>
#include <sstream>
#include <string>
#include <string_view>
#include <vector>

#include "GlobalNamespace/BeatmapLevel.hpp"
#include "GlobalNamespace/IPreviewMediaData.hpp"
#include "HMUI/CurvedTextMeshPro.hpp"
#include "HMUI/ImageView.hpp"
#include "HMUI/InputFieldView.hpp"
#include "System/Threading/Tasks/Task_1.hpp"
#include "TMPro/FontStyles.hpp"
#include "TMPro/TextAlignmentOptions.hpp"
#include "TMPro/TextMeshProUGUI.hpp"
#include "TMPro/TextOverflowModes.hpp"
#include "UnityEngine/CanvasGroup.hpp"
#include "UnityEngine/Color.hpp"
#include "UnityEngine/Sprite.hpp"
#include "UnityEngine/TextAnchor.hpp"
#include "UnityEngine/UI/Button.hpp"
#include "UnityEngine/UI/LayoutElement.hpp"
#include "UnityEngine/UI/Mask.hpp"
#include "UnityEngine/UI/RectMask2D.hpp"
#include "quest/bs_compat.hpp"
#include "bsml/shared/BSML-Lite.hpp"
#include "bsml/shared/BSML/MainThreadScheduler.hpp"

#include "quest/multiplayer_bridge.hpp"
#include "quest/ui/bsml_helpers.hpp"
#include "quest/voice_bridge.hpp"

DEFINE_TYPE(XCQuestUI, XcServerBrowserViewController);
DEFINE_TYPE(XCQuestUI, XcRoomSettingsViewController);
DEFINE_TYPE(XCQuestUI, XcLobbyCenterViewController);
DEFINE_TYPE(XCQuestUI, XcPlayerListViewController);
DEFINE_TYPE(XCQuestUI, XcResultsViewController);

namespace xc::quest::ui {
namespace {

// --- Server Browser cached widgets & 5s auto-refresh state ---
SafePtrUnity<XCQuestUI::XcServerBrowserViewController> gBrowserVcRef;
SafePtrUnity<TMPro::TextMeshProUGUI> gBrowserStatusText;
SafePtrUnity<TMPro::TextMeshProUGUI> gBrowserEmptyText;
SafePtrUnity<UnityEngine::GameObject> gBrowserEmptyObj;
SafePtrUnity<UnityEngine::Transform> gBrowserListHost;
SafePtrUnity<UnityEngine::UI::Button> gBrowserCreateBtn;
SafePtrUnity<UnityEngine::UI::Button> gBrowserQuickPlayBtn;
std::vector<std::pair<SafePtrUnity<UnityEngine::UI::Button>, bool>> gBrowserJoinBtns;
std::string gBrowserShownSignature;
uint64_t gBrowserReqGen = 0;
bool gBrowserLoading = false;
bool gBrowserHasLoadedOnce = false;
bool gBrowserActionInFlight = false;
std::string gBrowserActionLabel;
std::chrono::steady_clock::time_point gBrowserLastFetchAt{};

// --- Room Settings cached widgets ---
SafePtrUnity<TMPro::TextMeshProUGUI> gRoomSetHintText;
SafePtrUnity<UnityEngine::Transform> gRsScrollContent;
SafePtrUnity<BSML::ToggleSetting> gRsPublic;
SafePtrUnity<BSML::DropdownListSetting> gRsLayout;
SafePtrUnity<BSML::DropdownListSetting> gRsPickMode;
SafePtrUnity<BSML::ToggleSetting> gRsPerDiff;
SafePtrUnity<BSML::ToggleSetting> gRsPerMods;
SafePtrUnity<BSML::IncrementSetting> gRsCountdown;
SafePtrUnity<BSML::ToggleSetting> gRsSkipResults;
SafePtrUnity<BSML::IncrementSetting> gRsResultsWait;
SafePtrUnity<BSML::ToggleSetting> gRsSubmission;
SafePtrUnity<HMUI::InputFieldView> gRsBlockedMods;
SafePtrUnity<UnityEngine::GameObject> gRsHostActionsRow;
SafePtrUnity<UnityEngine::GameObject> gRsCancelStartObj;
bool gRoomSetSyncing = false;
bool gRsWasHost = false;

// --- Lobby Center cached widgets ---
SafePtrUnity<TMPro::TextMeshProUGUI> gLobbyCodeText;
SafePtrUnity<TMPro::TextMeshProUGUI> gLobbySubStatusText;
SafePtrUnity<TMPro::TextMeshProUGUI> gLobbyNoticeText;
SafePtrUnity<UnityEngine::GameObject> gLobbyNoticeObj;
SafePtrUnity<HMUI::ImageView> gLobbyCoverImage;
SafePtrUnity<TMPro::TextMeshProUGUI> gLobbySongTitle;
SafePtrUnity<TMPro::TextMeshProUGUI> gLobbySongByline;
SafePtrUnity<TMPro::TextMeshProUGUI> gLobbySongMeta;
SafePtrUnity<TMPro::TextMeshProUGUI> gLobbySongDiff;
SafePtrUnity<UnityEngine::UI::Button> gLobbyReadyBtn;
SafePtrUnity<UnityEngine::UI::Button> gLobbyModifiersBtn;
SafePtrUnity<UnityEngine::UI::Button> gLobbyBoardBtn;
SafePtrUnity<UnityEngine::GameObject> gLobbyHostRow;
SafePtrUnity<UnityEngine::UI::Button> gLobbyStartBtn;
SafePtrUnity<UnityEngine::UI::Button> gLobbyForceStartBtn;
SafePtrUnity<UnityEngine::GameObject> gLobbyEndRoundObj;
SafePtrUnity<UnityEngine::GameObject> gLobbyResultsCard;
SafePtrUnity<TMPro::TextMeshProUGUI> gLobbyResultsText;
std::string gLoadedCoverLevelId;

// --- Player List cached widgets (10 static BSML slots -> ZERO ScrollView/Mask clipping!) ---
constexpr int kMaxPlayerSlots = 10;
struct PlayerRowSlot {
    SafePtrUnity<UnityEngine::GameObject> root;
    SafePtrUnity<TMPro::TextMeshProUGUI> nameText;
    SafePtrUnity<TMPro::TextMeshProUGUI> statusText;
    SafePtrUnity<UnityEngine::GameObject> hostBtnObj;
    SafePtrUnity<UnityEngine::GameObject> kickBtnObj;
    int32_t playerId = -1;
};
SafePtrUnity<TMPro::TextMeshProUGUI> gPlayersHeaderText;
SafePtrUnity<TMPro::TextMeshProUGUI> gPlayersSubText;
std::array<PlayerRowSlot, kMaxPlayerSlots> gPlayerSlots;
std::string gLastPlayersSignature;

// --- Center Results ViewController cached widgets ---
SafePtrUnity<TMPro::TextMeshProUGUI> gResultsBannerText;
SafePtrUnity<TMPro::TextMeshProUGUI> gResultsSongText;
SafePtrUnity<UnityEngine::Transform> gResultsListHost;
std::string gLastResultsSignature;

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

const char* phaseLabel(xc::protocol::RoomPhase p) noexcept {
    switch (p) {
        case xc::protocol::RoomPhase::Lobby: return "Lobby";
        case xc::protocol::RoomPhase::Loading: return "Loading";
        case xc::protocol::RoomPhase::Playing: return "Playing";
        default: return "Lobby";
    }
}

int countdownRemainingSec(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    if (snap.startStage != xc::protocol::StartStage::Countdown || snap.countdownEndServerMs <= 0) {
        return 0;
    }
    int64_t estServerNow = xc::multiplayer::MultiplayerSession::nowMonoMs() + snap.clockOffsetMs;
    int64_t remMs = snap.countdownEndServerMs - estServerNow;
    if (remMs <= 0) return 0;
    return static_cast<int>((remMs + 999) / 1000);
}

uint8_t playerDlPercent(const xc::multiplayer::RoomSnapshot& snap, int32_t playerId) noexcept {
    auto it = snap.downloadPercent.find(playerId);
    return it == snap.downloadPercent.end() ? 0 : it->second;
}

uint16_t playerPingMs(const xc::multiplayer::RoomSnapshot& snap, int32_t playerId) noexcept {
    auto it = snap.playerPingsMs.find(playerId);
    return it == snap.playerPingsMs.end() ? 0 : it->second;
}

std::string formatDuration(float seconds) {
    int total = std::max(0, static_cast<int>(std::round(seconds)));
    int mins = total / 60;
    int secs = total % 60;
    std::ostringstream ss;
    ss << mins << ":" << std::setw(2) << std::setfill('0') << secs;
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

std::string formatScoreCommas(int32_t score) {
    bool neg = score < 0;
    std::string digits = std::to_string(neg ? -static_cast<int64_t>(score) : static_cast<int64_t>(score));
    std::string out;
    out.reserve(digits.size() + digits.size() / 3 + 1);
    int rem = static_cast<int>(digits.size()) % 3;
    for (std::size_t i = 0; i < digits.size(); ++i) {
        if (i > 0 && static_cast<int>(i % 3) == rem) {
            out.push_back(',');
        }
        out.push_back(digits[i]);
    }
    return neg ? ("-" + out) : out;
}

std::string formatDifficultyMask(xc::protocol::DifficultyMask mask) {
    using DM = xc::protocol::DifficultyMask;
    const uint8_t bits = static_cast<uint8_t>(mask) & 0x1Fu;
    if (bits == 0 || bits == static_cast<uint8_t>(DM::All)) {
        return "All";
    }
    std::vector<const char*> names;
    if (bits & static_cast<uint8_t>(DM::Easy)) names.push_back("Easy");
    if (bits & static_cast<uint8_t>(DM::Normal)) names.push_back("Normal");
    if (bits & static_cast<uint8_t>(DM::Hard)) names.push_back("Hard");
    if (bits & static_cast<uint8_t>(DM::Expert)) names.push_back("Expert");
    if (bits & static_cast<uint8_t>(DM::ExpertPlus)) names.push_back("Expert+");
    std::string out;
    for (std::size_t i = 0; i < names.size(); ++i) {
        if (i > 0) out += ", ";
        out += names[i];
    }
    return out.empty() ? "All" : out;
}

std::pair<const char*, const char*> gradeForResult(const xc::protocol::PlayerResult& r) noexcept {
    if (r.endReason != xc::protocol::LevelEndReason::Cleared) {
        return {"F", "#8A6666"};
    }
    const double acc = static_cast<double>(r.accuracyBasisPoints) / 100.0;
    if (acc >= 90.0) return {"SS", "#00E5FF"};
    if (acc >= 80.0) return {"S", "#55FFAA"};
    if (acc >= 65.0) return {"A", "#7CFC8A"};
    if (acc >= 50.0) return {"B", "#FFD54F"};
    if (acc >= 35.0) return {"C", "#FFAA44"};
    if (acc >= 20.0) return {"D", "#FF7755"};
    return {"E", "#FF5A5A"};
}

void ensureScrollRectMask(UnityEngine::Transform* content) noexcept {
    try {
        if (!content) return;
        auto* vp = safePtr(content->get_parent());
        if (!vp) return;
        auto* vpGo = safePtr(vp->get_gameObject());
        if (!vpGo) return;
        if (!vpGo->GetComponent<UnityEngine::UI::RectMask2D*>() &&
            !vpGo->GetComponent<UnityEngine::UI::Mask*>()) {
            vpGo->AddComponent<UnityEngine::UI::RectMask2D*>();
        }
    } catch (...) {
    }
}

void loadCoverSpriteAsync(const std::string& levelId) noexcept {
    try {
        if (levelId.empty() || levelId == gLoadedCoverLevelId) return;
        gLoadedCoverLevelId = levelId;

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
                    if (gLoadedCoverLevelId != expectedId || !gLobbyCoverImage.isAlive()) return;
                    if (!safeTask || !safeTask->isHandleValid() || !safeTask->ptr()) return;
                    auto* t = safeTask->ptr();
                    if (t->get_IsCompletedSuccessfully()) {
                        auto sprite = t->get_Result();
                        if (sprite) {
                            gLobbyCoverImage->set_sprite(sprite.ptr());
                        }
                    }
                } catch (...) {
                }
            });
    } catch (...) {
    }
}

// ============================================================================
// BSML XML Templates (Translucent glass panels + bounded ScrollViews!)
// ============================================================================

constexpr std::string_view kServerBrowserBsml = R"xml(
<vertical child-control-height='true' child-expand-height='false' child-align='MiddleCenter' child-control-width='true' child-expand-width='false'
          spacing='1.4' pad='1.5' pref-width='114'>
  <horizontal bg='round-rect-panel' background-color='#000000' background-alpha='0.58'
              pad-left='4' pad-right='4' pad-top='1.4' pad-bottom='1.4'
              spacing='2' pref-width='108' pref-height='11' child-align='MiddleCenter'>
    <vertical pref-width='74' child-control-height='true' child-expand-height='false' spacing='0.2'>
      <text text='Public Rooms' font-size='4.4' color='#00E5FF' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />
      <text tags='browser-status' text='Loading public rooms...' font-size='2.8' color='#CCCCCC' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />
    </vertical>
    <button tags='browser-btn-refresh' text='Refresh' pref-width='24' pref-height='7.4' font-size='3.2' />
  </horizontal>

  <vertical tags='browser-scroll-box' bg='round-rect-panel' background-color='#000000' background-alpha='0.52'
            pref-width='108' pref-height='46' child-align='MiddleCenter'>
    <text tags='browser-empty-msg' text='Loading public rooms...' font-size='3.4' color='#CCCCCC'
          align='Center' pref-width='96' word-wrapping='true' />
  </vertical>

  <horizontal spacing='3' child-expand-width='false' child-align='MiddleCenter' pref-height='9'>
    <action-button tags='browser-btn-create' text='Create Server' pref-width='36' pref-height='8.2' font-size='3.5' />
    <button tags='browser-btn-quickplay' text='Quick Play' pref-width='30' pref-height='8.2' font-size='3.4' />
  </horizontal>
</vertical>
)xml";

constexpr std::string_view kResultsBsml = R"xml(
<vertical child-control-height='true' child-expand-height='false' child-align='MiddleCenter' child-control-width='true' child-expand-width='false'
          spacing='1.3' pad='1.5' pref-width='116'>
  <!-- Header Banner -->
  <vertical bg='round-rect-panel' background-color='#000000' background-alpha='0.64'
            pad-left='4' pad-right='4' pad-top='1.4' pad-bottom='1.4'
            spacing='0.3' pref-width='112' child-control-height='true' child-expand-height='false'>
    <text tags='res-banner' text='LEVEL RESULTS' font-size='5.0' color='#FFFFFF' align='Center' rich-text='true' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='res-song' text='' font-size='3.0' color='#CCCCCC' align='Center' pref-width='104' rich-text='true' word-wrapping='false' overflow-mode='Ellipsis' />
  </vertical>

  <!-- Column Headers -->
  <horizontal pad-left='3.5' pad-right='3.5' spacing='1.2' pref-width='112' pref-height='4.2'
              child-control-width='true' child-expand-width='false' child-align='MiddleLeft'>
    <text text='#' font-size='2.5' color='#8EA4B2' align='Center' pref-width='7' word-wrapping='false' />
    <text text='PLAYER' font-size='2.5' color='#8EA4B2' align='Left' pref-width='34' word-wrapping='false' />
    <text text='SCORE' font-size='2.5' color='#8EA4B2' align='Right' pref-width='19' word-wrapping='false' />
    <text text='ACC' font-size='2.5' color='#8EA4B2' align='Right' pref-width='13' word-wrapping='false' />
    <text text='RANK' font-size='2.5' color='#8EA4B2' align='Center' pref-width='9' word-wrapping='false' />
    <text text='COMBO / MISS' font-size='2.5' color='#8EA4B2' align='Right' pref-width='20' word-wrapping='false' />
  </horizontal>

  <!-- Scrollable Ranked Results Table -->
  <vertical tags='res-scroll-box' bg='round-rect-panel' background-color='#000000' background-alpha='0.52'
            pref-width='112' pref-height='42' />

  <!-- Bottom Action Bar (PC MultiplayerResultsViewController parity) -->
  <horizontal spacing='4' child-expand-width='false' child-align='MiddleCenter' pref-height='9'>
    <action-button tags='res-btn-continue' text='Continue' pref-width='34' pref-height='8.4' font-size='3.6' />
    <button tags='res-btn-exit' text='Exit' pref-width='26' pref-height='8.4' font-size='3.4' />
  </horizontal>
</vertical>
)xml";

constexpr std::string_view kRoomSettingsBsml = R"xml(
<vertical vertical-fit='PreferredSize' pad='1' spacing='1.5' child-control-height='true' child-expand-height='false' child-align='MiddleCenter' child-control-width='true' child-expand-width='false' pref-width='104'>
  <vertical bg='round-rect-panel' background-color='#000000' background-alpha='0.58'
            pad-left='3.5' pad-right='3.5' pad-top='1' pad-bottom='1'
            spacing='0.2' pref-width='100' flexible-height='0' child-control-height='true' child-expand-height='false'>
    <text text='Room settings' font-size='4.2' color='#00E5FF' align='Center' pref-height='5' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='rs-hint' text='Host edits apply right away' font-size='2.7' align='Center' color='#CCCCCC' pref-height='3.5' word-wrapping='false' overflow-mode='Ellipsis' />
  </vertical>

  <vertical tags='rs-scroll-box' bg='round-rect-panel' background-color='#000000' background-alpha='0.52'
            pref-width='100' pref-height='44' flexible-height='0' />

  <horizontal tags='rs-host-actions' spacing='2' child-expand-width='false' child-align='MiddleCenter' pref-height='7.5' flexible-height='0'>
    <button tags='rs-btn-reroll' text='New Code' pref-width='30' pref-height='7' font-size='3.2' />
    <button tags='rs-btn-cancel' text='Cancel Start' pref-width='34' pref-height='7' font-size='3.2' />
  </horizontal>
</vertical>
)xml";

constexpr std::string_view kLobbyCenterBsml = R"xml(
<vertical pad='1.5' spacing='1.4' child-control-height='true' child-expand-height='false' child-align='MiddleCenter' child-control-width='true' child-expand-width='false' pref-width='112'>
  <!-- Top Room Status Card -->
  <vertical bg='round-rect-panel' background-color='#000000' background-alpha='0.58'
            pad-left='4' pad-right='4' pad-top='1.5' pad-bottom='1.5'
            spacing='0.3' pref-width='106' child-control-height='true' child-expand-height='false'>
    <text tags='lobby-code' text='ROOM ----' font-size='4.8' color='#00E5FF' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='lobby-substatus' text='Lobby · 0 ms' font-size='2.8' color='#CCCCCC' align='Center' pref-width='98' rich-text='true' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='lobby-notice' text='' font-size='2.7' color='#FFCC77' align='Center' pref-width='98' word-wrapping='false' overflow-mode='Ellipsis' />
  </vertical>

  <!-- PC SongCardView.bsml translucent Song Card with real Cover Art -->
  <vertical bg='round-rect-panel' background-color='#000000' background-alpha='0.64'
            pad-left='3.5' pad-right='3.5' pad-top='2' pad-bottom='1.5'
            spacing='0.8' pref-width='106' child-control-height='true' child-expand-height='false'>
    <horizontal spacing='3' child-expand-width='false' child-align='MiddleLeft' pref-height='16'>
      <image tags='lobby-song-cover' preserve-aspect='true' pref-width='15.5' pref-height='15.5' />
      <vertical spacing='0.4' child-control-height='true' child-expand-height='false' pref-width='78'>
        <text tags='lobby-song-title' text='No song selected' font-size='4.3' align='Left' pref-width='78' word-wrapping='false' overflow-mode='Ellipsis' />
        <text tags='lobby-song-byline' text='Press SELECT SONG to open Beat Saber / SongCore browser' font-size='2.8' color='#CCCCCC' align='Left' pref-width='78' word-wrapping='false' overflow-mode='Ellipsis' />
        <text tags='lobby-song-meta' text='' font-size='2.7' color='#9AA5AD' align='Left' pref-width='78' rich-text='true' word-wrapping='false' overflow-mode='Ellipsis' />
      </vertical>
    </horizontal>
    <text tags='lobby-song-diff' text='---' font-size='3.2' color='#00E5FF' align='Center' pref-width='98' word-wrapping='false' overflow-mode='Ellipsis' />
  </vertical>

  <!-- Primary Action Bar -->
  <horizontal spacing='2' child-expand-width='false' child-align='MiddleCenter' pref-height='9.5'>
    <action-button tags='lobby-btn-ready' text='READY' pref-width='27' pref-height='9' font-size='3.5' />
    <button tags='lobby-btn-song' text='SELECT SONG' pref-width='28' pref-height='9' font-size='3.2' />
    <button tags='lobby-btn-mods' text='MODIFIERS' pref-width='24' pref-height='9' font-size='3.1' />
    <button tags='lobby-btn-board' text='RANKS' pref-width='20' pref-height='9' font-size='3.0' />
  </horizontal>

  <!-- Host & Leave Bar -->
  <horizontal tags='lobby-host-row' spacing='2' child-expand-width='false' child-align='MiddleCenter' pref-height='8.5'>
    <action-button tags='lobby-btn-start' text='START' pref-width='26' pref-height='8' font-size='3.3' />
    <button tags='lobby-btn-force' text='FORCE START' pref-width='29' pref-height='8' font-size='3.1' />
    <button tags='lobby-btn-end' text='END ROUND' pref-width='26' pref-height='8' font-size='3.1' />
    <button tags='lobby-btn-leave' text='LEAVE' pref-width='19' pref-height='8' font-size='3.1' />
  </horizontal>

  <!-- Last Round Results Card -->
  <vertical tags='lobby-results-card' bg='round-rect-panel' background-color='#000000' background-alpha='0.54'
            pad-left='3.5' pad-right='3.5' pad-top='1.2' pad-bottom='1.2'
            spacing='0.4' pref-width='106' child-control-height='true' child-expand-height='false'>
    <text text='Last Round Results' font-size='3.2' color='#00E5FF' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='lobby-results-text' text='' font-size='2.8' color='#EEEEEE' align='Left' pref-width='98' rich-text='true' word-wrapping='true' />
  </vertical>
</vertical>
)xml";

std::string buildPlayerListBsml() {
    std::ostringstream xml;
    xml << "<vertical pad='1.5' spacing='1.0' child-control-height='true' child-expand-height='false' child-align='MiddleCenter' child-control-width='true' child-expand-width='false' pref-width='98'>"
        << "<vertical bg='round-rect-panel' background-color='#000000' background-alpha='0.58' "
        << "pad-left='3.5' pad-right='3.5' pad-top='1.4' pad-bottom='1.4' spacing='0.2' "
        << "pref-width='94' child-control-height='true' child-expand-height='false'>"
        << "<text tags='players-header' text='Players (0/10)' font-size='4.2' color='#00E5FF' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />"
        << "<text tags='players-sub' text='Waiting in lobby' font-size='2.6' color='#CCCCCC' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />"
        << "</vertical>"
        << "<vertical tags='players-list-box' pad='1.5' spacing='0.8' bg='round-rect-panel' background-color='#000000' background-alpha='0.44' "
        << "pref-width='94' min-height='46' pref-height='46' child-control-height='true' child-expand-height='false' child-align='UpperCenter'>";
    for (int i = 0; i < kMaxPlayerSlots; ++i) {
        xml << "<horizontal tags='p-row-" << i << "' bg='round-rect-panel' background-color='#000000' background-alpha='0.56' "
            << "pad-left='2.8' pad-right='2.2' pad-top='0.6' pad-bottom='0.6' spacing='1.2' "
            << "pref-width='90' pref-height='6.4' child-expand-width='false' child-align='MiddleLeft'>"
            << "<text tags='p-name-" << i << "' text='Player' font-size='3.2' align='Left' pref-width='46' rich-text='true' word-wrapping='false' overflow-mode='Ellipsis' />"
            << "<text tags='p-status-" << i << "' text='WAIT' font-size='2.7' align='Right' pref-width='20' rich-text='true' word-wrapping='false' overflow-mode='Ellipsis' />"
            << "<button tags='p-host-" << i << "' text='Host' pref-width='10' pref-height='5.2' font-size='2.4' />"
            << "<button tags='p-kick-" << i << "' text='Kick' pref-width='10' pref-height='5.2' font-size='2.4' />"
            << "</horizontal>";
    }
    xml << "</vertical></vertical>";
    return xml.str();
}

void sendUpdatedSettings(std::function<void(xc::protocol::RoomSettings&)> mutator) noexcept {
    if (gRoomSetSyncing) return;
    auto snap = MultiplayerBridge::instance().roomSnapshot();
    if (!snap.inRoom || !snap.isHost()) return;
    auto s = snap.settings;
    mutator(s);
    MultiplayerBridge::instance().updateRoomSettings(s);
}

void applyBrowserActionButtons(bool busy) noexcept {
    try {
        if (gBrowserCreateBtn.isAlive()) {
            gBrowserCreateBtn->set_interactable(!busy);
        }
        if (gBrowserQuickPlayBtn.isAlive()) {
            gBrowserQuickPlayBtn->set_interactable(!busy);
        }
        for (auto& [btn, isFull] : gBrowserJoinBtns) {
            if (btn.isAlive()) {
                btn->set_interactable(!busy && !isFull);
            }
        }
    } catch (...) {
    }
}

bool beginBrowserAction(const std::string& statusLabel) noexcept {
    auto snap = MultiplayerBridge::instance().roomSnapshot();
    if (gBrowserActionInFlight || snap.inRoom ||
        snap.connectionState == xc::multiplayer::ConnectionState::Connecting ||
        snap.connectionState == xc::multiplayer::ConnectionState::Handshaking) {
        return false;
    }
    gBrowserActionInFlight = true;
    gBrowserActionLabel = statusLabel;
    if (gBrowserStatusText.isAlive()) {
        gBrowserStatusText->set_text(statusLabel);
    }
    applyBrowserActionButtons(true);
    return true;
}

void syncBrowserActionState() noexcept {
    try {
        auto snap = MultiplayerBridge::instance().roomSnapshot();
        const bool busyConn =
            snap.connectionState == xc::multiplayer::ConnectionState::Connecting ||
            snap.connectionState == xc::multiplayer::ConnectionState::Handshaking;
        if (gBrowserActionInFlight && !busyConn && !snap.inRoom) {
            gBrowserActionInFlight = false;
            gBrowserActionLabel.clear();
            applyBrowserActionButtons(false);
            if (gBrowserStatusText.isAlive() && !snap.lastError.empty()) {
                gBrowserStatusText->set_text(snap.lastError);
            }
        } else {
            applyBrowserActionButtons(gBrowserActionInFlight || busyConn);
        }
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
            auto s = static_cast<std::string>(obj->ToString());
            if (s == label) {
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

void rebuildPlayerCards(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    try {
        const bool localIsHost = snap.isHost();
        for (int i = 0; i < kMaxPlayerSlots; ++i) {
            auto& slot = gPlayerSlots[i];
            if (!slot.root.isAlive()) continue;
            if (static_cast<std::size_t>(i) >= snap.players.size()) {
                slot.playerId = -1;
                slot.root->SetActive(false);
                continue;
            }

            const auto& p = snap.players[i];
            slot.playerId = p.info.playerId;
            slot.root->SetActive(true);

            const bool isHost = (p.info.playerId == snap.hostPlayerId);
            const bool isLocal = (p.info.playerId == snap.localPlayerId);
            const bool showHostBtns = localIsHost && !isLocal;

            std::string nameColor = isHost ? "#00E5FF" : (isLocal ? "#FFEE77" : "#FFFFFF");
            std::string rawName = p.info.name.empty() ? ("Player " + std::to_string(p.info.playerId)) : p.info.name;
            std::string displayName = "<color=" + nameColor + ">" + rawName + (isHost ? " [HOST]" : "") + "</color>";

            std::string statusColor = "#CCCCCC";
            std::string statusText = "WAIT";
            if (snap.phase == xc::protocol::RoomPhase::Playing) {
                statusColor = "#55CCFF";
                statusText = "PLAYING";
            } else if (p.mapAvailability == xc::protocol::MapAvailability::Downloading) {
                statusColor = "#00E5FF";
                statusText = "DL " + std::to_string(playerDlPercent(snap, p.info.playerId)) + "%";
            } else if (p.mapAvailability == xc::protocol::MapAvailability::Unavailable) {
                statusColor = "#FF6666";
                statusText = "NO MAP";
            } else if (p.isReady) {
                statusColor = "#55FF99";
                statusText = "READY";
            } else {
                statusColor = "#FFCC55";
                statusText = "WAIT";
            }
            std::string pingStr = std::to_string(playerPingMs(snap, p.info.playerId)) + "ms";
            std::string rightStr = "<color=" + statusColor + ">" + statusText + "</color> <color=#99AABB>" + pingStr + "</color>";

            if (slot.nameText.isAlive()) {
                slot.nameText->set_text(displayName);
            }
            if (slot.statusText.isAlive()) {
                slot.statusText->set_text(rightStr);
            }
            if (slot.hostBtnObj.isAlive()) {
                slot.hostBtnObj->SetActive(showHostBtns);
            }
            if (slot.kickBtnObj.isAlive()) {
                slot.kickBtnObj->SetActive(showHostBtns);
            }
        }
    } catch (const std::exception& e) {
        UiLog.error("rebuildPlayerCards exception: {}", e.what());
    } catch (...) {
    }
}

}  // namespace

void resetMultiplayerViewsHandles() noexcept {
    gBrowserVcRef = nullptr;
    gBrowserStatusText = nullptr;
    gBrowserEmptyText = nullptr;
    gBrowserEmptyObj = nullptr;
    gBrowserListHost = nullptr;
    gBrowserCreateBtn = nullptr;
    gBrowserQuickPlayBtn = nullptr;
    gBrowserJoinBtns.clear();
    gBrowserShownSignature.clear();
    ++gBrowserReqGen;
    gBrowserLoading = false;
    gBrowserHasLoadedOnce = false;
    gBrowserActionInFlight = false;
    gBrowserActionLabel.clear();
    gRoomSetHintText = nullptr;
    gRsScrollContent = nullptr;
    gRsWasHost = false;
    gRsPublic = nullptr;
    gRsLayout = nullptr;
    gRsPickMode = nullptr;
    gRsPerDiff = nullptr;
    gRsPerMods = nullptr;
    gRsCountdown = nullptr;
    gRsSkipResults = nullptr;
    gRsResultsWait = nullptr;
    gRsSubmission = nullptr;
    gRsBlockedMods = nullptr;
    gRsHostActionsRow = nullptr;
    gRsCancelStartObj = nullptr;
    gLobbyCodeText = nullptr;
    gLobbySubStatusText = nullptr;
    gLobbyNoticeText = nullptr;
    gLobbyNoticeObj = nullptr;
    gLobbyCoverImage = nullptr;
    gLobbySongTitle = nullptr;
    gLobbySongByline = nullptr;
    gLobbySongMeta = nullptr;
    gLobbySongDiff = nullptr;
    gLobbyReadyBtn = nullptr;
    gLobbyModifiersBtn = nullptr;
    gLobbyBoardBtn = nullptr;
    gLobbyHostRow = nullptr;
    gLobbyStartBtn = nullptr;
    gLobbyForceStartBtn = nullptr;
    gLobbyEndRoundObj = nullptr;
    gLobbyResultsCard = nullptr;
    gLobbyResultsText = nullptr;
    gLoadedCoverLevelId.clear();
    gPlayersHeaderText = nullptr;
    gPlayersSubText = nullptr;
    for (auto& slot : gPlayerSlots) {
        slot.root = nullptr;
        slot.nameText = nullptr;
        slot.statusText = nullptr;
        slot.hostBtnObj = nullptr;
        slot.kickBtnObj = nullptr;
        slot.playerId = -1;
    }
    gLastPlayersSignature.clear();
    gResultsBannerText = nullptr;
    gResultsSongText = nullptr;
    gResultsListHost = nullptr;
    gLastResultsSignature.clear();
}

void tickServerBrowserAutoRefresh() noexcept {
    try {
        if (!gBrowserVcRef.isAlive() || !gBrowserVcRef->get_isActiveAndEnabled()) return;
        syncBrowserActionState();
        if (gBrowserLoading || gBrowserActionInFlight) return;
        auto now = std::chrono::steady_clock::now();
        if (now - gBrowserLastFetchAt >= std::chrono::seconds(5)) {
            gBrowserVcRef->RefreshRooms();
        }
    } catch (...) {
    }
}

}  // namespace xc::quest::ui

// ============================================================================
// XcServerBrowserViewController
// ============================================================================

void XCQuestUI::XcServerBrowserViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        gBrowserVcRef = this;
        if (firstActivation) {
            auto parser = parseBsml(kServerBrowserBsml, this->get_transform(), nullptr, 0.56f);
            gBrowserStatusText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "browser-status");
            gBrowserEmptyText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "browser-empty-msg");
            gBrowserEmptyObj = findTagged(parser, "browser-empty-msg");
            if (auto* scrollBox = findTagged(parser, "browser-scroll-box")) {
                gBrowserListHost = createBoundedScrollContent(scrollBox->get_transform().ptr(), 98.0f, 1.3f);
                ensureScrollRectMask(gBrowserListHost.ptr());
            }
            if (gBrowserEmptyObj.isAlive()) {
                if (auto* le = gBrowserEmptyObj->GetComponent<UnityEngine::UI::LayoutElement*>()) {
                    le->set_ignoreLayout(true);
                } else if (auto* le2 = gBrowserEmptyObj->AddComponent<UnityEngine::UI::LayoutElement*>()) {
                    le2->set_ignoreLayout(true);
                }
                if (auto* rt = gBrowserEmptyObj->GetComponent<UnityEngine::RectTransform*>()) {
                    rt->set_anchorMin(UnityEngine::Vector2(0.5f, 0.5f));
                    rt->set_anchorMax(UnityEngine::Vector2(0.5f, 0.5f));
                    rt->set_pivot(UnityEngine::Vector2(0.5f, 0.5f));
                    rt->set_anchoredPosition(UnityEngine::Vector2(0.0f, 0.0f));
                    rt->set_sizeDelta(UnityEngine::Vector2(96.0f, 20.0f));
                }
                gBrowserEmptyObj->get_transform()->SetAsLastSibling();
            }
            bindButton(parser, "browser-btn-refresh", []() {
                if (gBrowserVcRef.isAlive()) {
                    gBrowserShownSignature.clear();
                    gBrowserVcRef->RefreshRooms();
                }
            });
            gBrowserCreateBtn = bindButton(parser, "browser-btn-create", []() {
                if (beginBrowserAction("Creating room...")) {
                    xc::quest::MultiplayerBridge::instance().createRoom();
                }
            });
            gBrowserQuickPlayBtn = bindButton(parser, "browser-btn-quickplay", []() {
                if (beginBrowserAction("Connecting...")) {
                    xc::quest::MultiplayerBridge::instance().quickPlay();
                }
            });
        }
        gBrowserShownSignature.clear();
        gBrowserHasLoadedOnce = false;
        gBrowserActionInFlight = false;
        gBrowserActionLabel.clear();
        syncBrowserActionState();
        gBrowserLastFetchAt = std::chrono::steady_clock::now();
        RefreshRooms();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcServerBrowserViewController::DidActivate exception: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcServerBrowserViewController::DidDeactivate(bool, bool) {
    using namespace xc::quest::ui;
    ++gBrowserReqGen;
    gBrowserLoading = false;
    gBrowserActionInFlight = false;
    gBrowserActionLabel.clear();
}

void XCQuestUI::XcServerBrowserViewController::RefreshRooms() {
    try {
        using namespace xc::quest::ui;
        if (gBrowserLoading) return;
        gBrowserLoading = true;
        const uint64_t reqGen = ++gBrowserReqGen;
        gBrowserLastFetchAt = std::chrono::steady_clock::now();

        if (!gBrowserHasLoadedOnce || gBrowserShownSignature.empty()) {
            gBrowserJoinBtns.clear();
            if (gBrowserListHost.isAlive()) {
                clearChildren(gBrowserListHost.ptr());
            }
            if (gBrowserStatusText.isAlive() && !gBrowserActionInFlight) {
                gBrowserStatusText->set_text("Loading public rooms...");
            }
            if (gBrowserEmptyObj.isAlive() && gBrowserEmptyText.isAlive()) {
                gBrowserEmptyObj->SetActive(true);
                gBrowserEmptyText->set_text("Loading public rooms...");
            }
        }

        xc::quest::MultiplayerBridge::instance().fetchPublicRoomsAsync(
            [reqGen](std::vector<xc::multiplayer::PublicRoomInfo> rooms, std::string err) {
                try {
                    if (reqGen != gBrowserReqGen) {
                        return;  // Stale response from prior activation/request generation!
                    }
                    gBrowserLoading = false;
                    gBrowserHasLoadedOnce = true;
                    gBrowserLastFetchAt = std::chrono::steady_clock::now();

                    if (!gBrowserListHost.isAlive()) return;
                    if (!gBrowserVcRef.isAlive() || !gBrowserVcRef->get_isActiveAndEnabled()) return;

                    if (!err.empty()) {
                        gBrowserShownSignature.clear();
                        gBrowserJoinBtns.clear();
                        clearChildren(gBrowserListHost.ptr());
                        std::string errMsg = "Could not load the rooms: " + err;
                        if (gBrowserStatusText.isAlive() && !gBrowserActionInFlight) {
                            gBrowserStatusText->set_text(errMsg);
                        }
                        if (gBrowserEmptyObj.isAlive() && gBrowserEmptyText.isAlive()) {
                            gBrowserEmptyObj->SetActive(true);
                            gBrowserEmptyText->set_text("<color=#FF7777>" + escapeTmpRichText(errMsg) + "</color>");
                        }
                        return;
                    }

                    if (rooms.empty()) {
                        gBrowserShownSignature.clear();
                        gBrowserJoinBtns.clear();
                        clearChildren(gBrowserListHost.ptr());
                        if (gBrowserStatusText.isAlive() && !gBrowserActionInFlight) {
                            gBrowserStatusText->set_text("No public rooms right now.");
                        }
                        if (gBrowserEmptyObj.isAlive() && gBrowserEmptyText.isAlive()) {
                            gBrowserEmptyObj->SetActive(true);
                            gBrowserEmptyText->set_text("No public rooms right now.\nCreate one or try Quick Play.");
                        }
                        return;
                    }

                    if (gBrowserEmptyObj.isAlive()) {
                        gBrowserEmptyObj->SetActive(false);
                    }
                    if (gBrowserStatusText.isAlive() && !gBrowserActionInFlight) {
                        gBrowserStatusText->set_text(
                            std::to_string(rooms.size()) +
                            (rooms.size() == 1 ? " public room online" : " public rooms online"));
                    }

                    // Build combined signature (matching PC XcBrowserEntry.Signature) so rows ONLY rebuild on change!
                    std::ostringstream sig;
                    for (const auto& r : rooms) {
                        sig << r.code << "|" << r.name << "|" << r.phase << "|"
                            << r.playerCount << "/" << r.maxPlayers << "|"
                            << static_cast<int>(r.difficulties) << "|"
                            << (r.isQuickPlay ? 1 : 0) << "|" << r.songName << ";";
                    }
                    std::string newSig = sig.str();
                    if (newSig == gBrowserShownSignature) {
                        syncBrowserActionState();
                        return;
                    }
                    gBrowserShownSignature = std::move(newSig);
                    gBrowserJoinBtns.clear();
                    clearChildren(gBrowserListHost.ptr());

                    for (const auto& r : rooms) {
                        std::ostringstream xml;
                        xml << "<horizontal tags='rm-card' bg='round-rect-panel' background-color='#000000' background-alpha='0.48' "
                            << "pad-left='3' pad-right='3' pad-top='1.0' pad-bottom='1.0' spacing='2' "
                            << "min-width='96' pref-width='96' min-height='11.2' pref-height='11.2' "
                            << "child-control-width='false' child-expand-width='false' "
                            << "child-control-height='false' child-expand-height='false' child-align='MiddleRight'>"
                            << "<action-button tags='rm-join' text='Join' min-width='17' pref-width='17' min-height='7.2' pref-height='7.2' font-size='3.0' />"
                            << "</horizontal>";

                        auto cardParser = parseBsml(xml.str(), gBrowserListHost.ptr(), nullptr, 0.48f);
                        if (cardParser) {
                            if (auto* cardGo = findTagged(cardParser, "rm-card")) {
                                fixSettingRow(cardGo->get_transform().ptr(), gBrowserListHost.ptr(), 11.2f, 96.0f);

                                const bool isPlaying = (!r.phase.empty() && r.phase != "Lobby");
                                const bool isFull = (r.maxPlayers > 0 && r.playerCount >= r.maxPlayers);
                                std::string rawName = r.name.empty()
                                                          ? (r.isQuickPlay ? "Quick Play" : ("Room " + r.code))
                                                          : r.name;
                                std::string titleLine = "<color=#FFFFFF>" + escapeTmpRichText(rawName) + "</color>";
                                if (isPlaying) {
                                    titleLine += " <color=#FFBB55>· playing</color>";
                                }
                                if (r.isQuickPlay) {
                                    titleLine += "  <size=80%><color=#00E5FF>[Quick Play]</color></size>";
                                }

                                std::string diffStr = formatDifficultyMask(r.difficulties);
                                std::string subLine = "<color=#9AD8E8>" + diffStr + "</color>";
                                if (!r.songName.empty()) {
                                    subLine += "  ·  <color=#CCCCCC>" + escapeTmpRichText(r.songName) + "</color>";
                                } else if (!isPlaying) {
                                    subLine += "  ·  <color=#9AA5AD>Lobby</color>";
                                }

                                auto* t1 = BSML::Lite::CreateText(
                                    cardGo->get_transform(),
                                    titleLine,
                                    TMPro::FontStyles::Bold,
                                    3.4f,
                                    UnityEngine::Vector2(0.0f, 0.0f),
                                    UnityEngine::Vector2(62.0f, 4.6f));
                                if (t1) {
                                    t1->set_richText(true);
                                    t1->set_alignment(TMPro::TextAlignmentOptions::MidlineLeft);
                                    t1->set_enableWordWrapping(false);
                                    t1->set_overflowMode(TMPro::TextOverflowModes::Ellipsis);
                                    if (auto* le = t1->get_gameObject()->AddComponent<UnityEngine::UI::LayoutElement*>()) {
                                        le->set_ignoreLayout(true);
                                    }
                                    if (auto rt = t1->get_rectTransform()) {
                                        rt->set_anchorMin(UnityEngine::Vector2(0.0f, 0.5f));
                                        rt->set_anchorMax(UnityEngine::Vector2(0.0f, 0.5f));
                                        rt->set_pivot(UnityEngine::Vector2(0.0f, 0.5f));
                                        rt->set_anchoredPosition(UnityEngine::Vector2(3.0f, 2.2f));
                                        rt->set_sizeDelta(UnityEngine::Vector2(62.0f, 4.6f));
                                    }
                                }

                                auto* t2 = BSML::Lite::CreateText(
                                    cardGo->get_transform(),
                                    subLine,
                                    TMPro::FontStyles::Normal,
                                    2.6f,
                                    UnityEngine::Vector2(0.0f, 0.0f),
                                    UnityEngine::Vector2(62.0f, 3.8f));
                                if (t2) {
                                    t2->set_richText(true);
                                    t2->set_alignment(TMPro::TextAlignmentOptions::MidlineLeft);
                                    t2->set_enableWordWrapping(false);
                                    t2->set_overflowMode(TMPro::TextOverflowModes::Ellipsis);
                                    if (auto* le = t2->get_gameObject()->AddComponent<UnityEngine::UI::LayoutElement*>()) {
                                        le->set_ignoreLayout(true);
                                    }
                                    if (auto rt = t2->get_rectTransform()) {
                                        rt->set_anchorMin(UnityEngine::Vector2(0.0f, 0.5f));
                                        rt->set_anchorMax(UnityEngine::Vector2(0.0f, 0.5f));
                                        rt->set_pivot(UnityEngine::Vector2(0.0f, 0.5f));
                                        rt->set_anchoredPosition(UnityEngine::Vector2(3.0f, -2.3f));
                                        rt->set_sizeDelta(UnityEngine::Vector2(62.0f, 3.8f));
                                    }
                                }

                                std::string countStr = std::to_string(r.playerCount) + "/" + std::to_string(r.maxPlayers);
                                std::string countRich = isFull ? ("<color=#FF7777>" + countStr + "</color>")
                                                               : ("<color=#EEEEEE>" + countStr + "</color>");
                                auto* tCount = BSML::Lite::CreateText(
                                    cardGo->get_transform(),
                                    countRich,
                                    TMPro::FontStyles::Bold,
                                    3.2f,
                                    UnityEngine::Vector2(0.0f, 0.0f),
                                    UnityEngine::Vector2(11.0f, 5.0f));
                                if (tCount) {
                                    tCount->set_richText(true);
                                    tCount->set_alignment(TMPro::TextAlignmentOptions::MidlineRight);
                                    tCount->set_enableWordWrapping(false);
                                    if (auto* le = tCount->get_gameObject()->AddComponent<UnityEngine::UI::LayoutElement*>()) {
                                        le->set_ignoreLayout(true);
                                    }
                                    if (auto rt = tCount->get_rectTransform()) {
                                        rt->set_anchorMin(UnityEngine::Vector2(1.0f, 0.5f));
                                        rt->set_anchorMax(UnityEngine::Vector2(1.0f, 0.5f));
                                        rt->set_pivot(UnityEngine::Vector2(1.0f, 0.5f));
                                        rt->set_anchoredPosition(UnityEngine::Vector2(-22.0f, 0.0f));
                                        rt->set_sizeDelta(UnityEngine::Vector2(11.0f, 5.0f));
                                    }
                                }
                            }
                            std::string joinCode = r.code;
                            const bool isFull = (r.maxPlayers > 0 && r.playerCount >= r.maxPlayers);
                            if (auto* joinBtn = bindButton(cardParser, "rm-join", [joinCode]() {
                                    if (beginBrowserAction("Connecting...")) {
                                        xc::quest::MultiplayerBridge::instance().joinRoom(joinCode);
                                    }
                                })) {
                                joinBtn->set_interactable(!isFull && !gBrowserActionInFlight);
                                gBrowserJoinBtns.emplace_back(joinBtn, isFull);
                            }
                        }
                    }
                    syncBrowserActionState();
                } catch (...) {
                    if (reqGen == gBrowserReqGen) {
                        gBrowserLoading = false;
                    }
                }
            });
    } catch (...) {
        xc::quest::ui::gBrowserLoading = false;
    }
}

// ============================================================================
// XcRoomSettingsViewController (1:1 PC RoomSettingsView.bsml, ZERO overlap!)
// ============================================================================

void XCQuestUI::XcRoomSettingsViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation) {
            auto parser = parseBsml(kRoomSettingsBsml, this->get_transform(), nullptr, 0.56f);
            gRoomSetHintText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "rs-hint");
            gRsHostActionsRow = findTagged(parser, "rs-host-actions");
            auto* cancelBtn = bindButton(parser, "rs-btn-cancel", []() {
                xc::quest::MultiplayerBridge::instance().cancelStart();
            });
            gRsCancelStartObj = cancelBtn ? cancelBtn->get_gameObject() : nullptr;

            bindButton(parser, "rs-btn-reroll", []() {
                xc::quest::MultiplayerBridge::instance().rerollCode();
            });

            if (auto* scrollBox = findTagged(parser, "rs-scroll-box")) {
                auto* content = createBoundedScrollContent(scrollBox->get_transform().ptr(), 88.0f, 1.4f);
                if (content) {
                    gRsScrollContent = content;
                    ensureScrollRectMask(content);
                    auto s = xc::quest::MultiplayerBridge::instance().roomSnapshot().settings;
                    constexpr float kRowH = 7.6f;
                    constexpr float kRowW = 86.0f;

                    gRsPublic = BSML::Lite::CreateToggle(content, "Public room", s.isPublic, [](bool v) {
                        sendUpdatedSettings([v](auto& st) { st.isPublic = v; });
                    });
                    fixSettingRow(gRsPublic.ptr(), content, kRowH, kRowW);

                    static std::array<std::string_view, 3> kLayouts{"Lanes", "Front", "Gallery"};
                    gRsLayout = BSML::Lite::CreateDropdown(content, "Players in the song", layoutLabel(s.layout), kLayouts,
                        [](StringW val) {
                            auto l = parseLayoutLabel(static_cast<std::string>(val));
                            sendUpdatedSettings([l](auto& st) { st.layout = l; });
                        });
                    fixSettingRow(gRsLayout.ptr(), content, kRowH, kRowW);

                    static std::array<std::string_view, 4> kPickModes{"Host picks", "Vote", "Round robin", "Random player"};
                    gRsPickMode = BSML::Lite::CreateDropdown(content, "Song choice", pickModeLabel(s.songSelection), kPickModes,
                        [](StringW val) {
                            auto pm = parsePickModeLabel(static_cast<std::string>(val));
                            sendUpdatedSettings([pm](auto& st) { st.songSelection = pm; });
                        });
                    fixSettingRow(gRsPickMode.ptr(), content, kRowH, kRowW);

                    gRsPerDiff = BSML::Lite::CreateToggle(content, "Own difficulty per player", s.perPlayerDifficulty, [](bool v) {
                        sendUpdatedSettings([v](auto& st) { st.perPlayerDifficulty = v; });
                    });
                    fixSettingRow(gRsPerDiff.ptr(), content, kRowH, kRowW);

                    gRsPerMods = BSML::Lite::CreateToggle(content, "Own modifiers per player", s.perPlayerModifiers, [](bool v) {
                        sendUpdatedSettings([v](auto& st) { st.perPlayerModifiers = v; });
                    });
                    fixSettingRow(gRsPerMods.ptr(), content, kRowH, kRowW);

                    gRsCountdown = BSML::Lite::CreateIncrementSetting(
                        content, "Countdown", 0, 1.0f, static_cast<float>(s.countdownSec), 0.0f, 30.0f,
                        [](float v) {
                            uint8_t sec = static_cast<uint8_t>(std::clamp(static_cast<int>(std::round(v)), 0, 30));
                            sendUpdatedSettings([sec](auto& st) { st.countdownSec = sec; });
                        });
                    if (gRsCountdown.isAlive()) {
                        gRsCountdown->formatter = [](float v) -> StringW {
                            return std::to_string(static_cast<int>(std::round(v))) + " s";
                        };
                    }
                    fixSettingRow(gRsCountdown.ptr(), content, kRowH, kRowW);

                    gRsSkipResults = BSML::Lite::CreateToggle(content, "Skip results", s.skipResults, [](bool v) {
                        sendUpdatedSettings([v](auto& st) { st.skipResults = v; });
                    });
                    fixSettingRow(gRsSkipResults.ptr(), content, kRowH, kRowW);

                    gRsResultsWait = BSML::Lite::CreateIncrementSetting(
                        content, "Results wait", 0, 5.0f, static_cast<float>(s.resultsTimeoutSec), 0.0f, 120.0f,
                        [](float v) {
                            uint8_t sec = static_cast<uint8_t>(std::clamp(static_cast<int>(std::round(v)), 0, 120));
                            sendUpdatedSettings([sec](auto& st) { st.resultsTimeoutSec = sec; });
                        });
                    if (gRsResultsWait.isAlive()) {
                        gRsResultsWait->formatter = [](float v) -> StringW {
                            return std::to_string(static_cast<int>(std::round(v))) + " s";
                        };
                    }
                    fixSettingRow(gRsResultsWait.ptr(), content, kRowH, kRowW);

                    gRsSubmission = BSML::Lite::CreateToggle(content, "Leaderboard upload", s.allowScoreSubmission, [](bool v) {
                        sendUpdatedSettings([v](auto& st) { st.allowScoreSubmission = v; });
                    });
                    fixSettingRow(gRsSubmission.ptr(), content, kRowH, kRowW);

                    std::string initialBlocked;
                    auto initSnap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                    for (std::size_t i = 0; i < initSnap.forbiddenModIds.size(); ++i) {
                        if (i > 0) initialBlocked += ", ";
                        initialBlocked += initSnap.forbiddenModIds[i];
                    }
                    gRsBlockedMods = BSML::Lite::CreateStringSetting(content, "Blocked mods", initialBlocked, [](StringW val) {
                        if (gRoomSetSyncing) return;
                        auto cur = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                        if (!cur.isHost()) return;
                        std::string raw = static_cast<std::string>(val);
                        std::vector<std::string> ids;
                        std::stringstream ss(raw);
                        std::string item;
                        while (std::getline(ss, item, ',')) {
                            std::size_t a = item.find_first_not_of(" \t\r\n");
                            if (a == std::string::npos) continue;
                            std::size_t b = item.find_last_not_of(" \t\r\n");
                            ids.push_back(item.substr(a, b - a + 1));
                        }
                        xc::quest::MultiplayerBridge::instance().updateRules(ids);
                    });
                    fixSettingRow(gRsBlockedMods.ptr(), content, kRowH, kRowW);
                }
            }
        }
        RefreshContent();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcRoomSettingsViewController::DidActivate exception: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcRoomSettingsViewController::RefreshContent() {
    try {
        using namespace xc::quest::ui;
        auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
        const bool isHost = snap.isHost();
        const auto& s = snap.settings;

        if (gRoomSetHintText.isAlive()) {
            gRoomSetHintText->set_text(isHost ? "Host edits apply right away" : "Host-only room settings (read-only)");
        }
        if (gRsHostActionsRow.isAlive()) {
            setActive(gRsHostActionsRow.ptr(), isHost);
        }
        if (gRsCancelStartObj.isAlive()) {
            setActive(gRsCancelStartObj.ptr(), isHost && snap.startStage != xc::protocol::StartStage::None);
        }

        const bool lostHost = gRsWasHost && !isHost;
        gRsWasHost = isHost;
        if (lostHost || !isHost) {
            if (gRsLayout.isAlive() && gRsLayout->dropdown) {
                gRsLayout->dropdown->Hide(false);
            }
            if (gRsPickMode.isAlive() && gRsPickMode->dropdown) {
                gRsPickMode->dropdown->Hide(false);
            }
            if (gRsBlockedMods.isAlive()) {
                dismissInputFieldKeyboard(gRsBlockedMods.ptr());
            }
        }

        gRoomSetSyncing = true;
        if (gRsPublic.isAlive()) { gRsPublic->set_Value(s.isPublic); gRsPublic->set_interactable(isHost); }
        if (gRsLayout.isAlive()) { setDropdownValueSafe(gRsLayout.ptr(), layoutLabel(s.layout)); gRsLayout->set_interactable(isHost); }
        if (gRsPickMode.isAlive()) { setDropdownValueSafe(gRsPickMode.ptr(), pickModeLabel(s.songSelection)); gRsPickMode->set_interactable(isHost); }
        if (gRsPerDiff.isAlive()) { gRsPerDiff->set_Value(s.perPlayerDifficulty); gRsPerDiff->set_interactable(isHost); }
        if (gRsPerMods.isAlive()) { gRsPerMods->set_Value(s.perPlayerModifiers); gRsPerMods->set_interactable(isHost); }
        if (gRsCountdown.isAlive()) {
            gRsCountdown->set_Value(static_cast<float>(s.countdownSec));
            gRsCountdown->set_interactable(isHost);
            if (!isHost) {
                if (gRsCountdown->decButton) gRsCountdown->decButton->set_interactable(false);
                if (gRsCountdown->incButton) gRsCountdown->incButton->set_interactable(false);
            }
        }
        if (gRsSkipResults.isAlive()) { gRsSkipResults->set_Value(s.skipResults); gRsSkipResults->set_interactable(isHost); }
        if (gRsResultsWait.isAlive()) {
            gRsResultsWait->set_Value(static_cast<float>(s.resultsTimeoutSec));
            gRsResultsWait->set_interactable(isHost);
            if (!isHost) {
                if (gRsResultsWait->decButton) gRsResultsWait->decButton->set_interactable(false);
                if (gRsResultsWait->incButton) gRsResultsWait->incButton->set_interactable(false);
            }
        }
        if (gRsSubmission.isAlive()) { gRsSubmission->set_Value(s.allowScoreSubmission); gRsSubmission->set_interactable(isHost); }
        if (gRsBlockedMods.isAlive()) {
            std::string csv;
            for (std::size_t i = 0; i < snap.forbiddenModIds.size(); ++i) {
                if (i > 0) csv += ", ";
                csv += snap.forbiddenModIds[i];
            }
            auto curTxt = gRsBlockedMods->get_text();
            if (!curTxt || static_cast<std::string>(curTxt) != csv) {
                gRsBlockedMods->SetText(csv);
            }
            gRsBlockedMods->set_interactable(isHost);
            if (auto* clearBtn = safePtr(gRsBlockedMods->_clearSearchButton)) {
                clearBtn->set_interactable(isHost && !csv.empty());
            }
        }
        if (gRsScrollContent.isAlive()) {
            int count = gRsScrollContent->get_childCount();
            for (int i = 0; i < count; ++i) {
                auto* childTr = safePtr(gRsScrollContent->GetChild(i));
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
        gRoomSetSyncing = false;
    } catch (...) {
        xc::quest::ui::gRoomSetSyncing = false;
    }
}

// ============================================================================
// XcLobbyCenterViewController (PC SongCardView + Native SongCore Browser!)
// ============================================================================

void XCQuestUI::XcLobbyCenterViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation) {
            auto parser = parseBsml(kLobbyCenterBsml, this->get_transform(), nullptr, 0.56f);
            gLobbyCodeText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "lobby-code");
            gLobbySubStatusText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "lobby-substatus");
            gLobbyNoticeText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "lobby-notice");
            gLobbyNoticeObj = findTagged(parser, "lobby-notice");

            gLobbyCoverImage = findTaggedComponent<HMUI::ImageView>(parser, "lobby-song-cover");
            gLobbySongTitle = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "lobby-song-title");
            gLobbySongByline = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "lobby-song-byline");
            gLobbySongMeta = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "lobby-song-meta");
            gLobbySongDiff = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "lobby-song-diff");

            gLobbyReadyBtn = bindButton(parser, "lobby-btn-ready", []() {
                xc::quest::MultiplayerBridge::instance().toggleReady();
            });
            bindButton(parser, "lobby-btn-song", []() {
                openNativeSongSelector();
            });
            gLobbyModifiersBtn = bindButton(parser, "lobby-btn-mods", []() {
                navigateTo(XcPage::MpModifiers);
            });
            gLobbyBoardBtn = bindButton(parser, "lobby-btn-board", []() {
                toggleLobbyRightLeaderboard();
            });

            gLobbyHostRow = findTagged(parser, "lobby-host-row");
            gLobbyStartBtn = bindButton(parser, "lobby-btn-start", []() {
                xc::quest::MultiplayerBridge::instance().startRound(false);
            });
            gLobbyForceStartBtn = bindButton(parser, "lobby-btn-force", []() {
                xc::quest::MultiplayerBridge::instance().startRound(true);
            });
            auto* endBtn = bindButton(parser, "lobby-btn-end", []() {
                xc::quest::MultiplayerBridge::instance().stopRound();
            });
            gLobbyEndRoundObj = endBtn ? endBtn->get_gameObject() : nullptr;

            bindButton(parser, "lobby-btn-leave", []() {
                xc::quest::MultiplayerBridge::instance().leaveRoom();
            });

            gLobbyResultsCard = findTagged(parser, "lobby-results-card");
            gLobbyResultsText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "lobby-results-text");
        }
        RefreshContent();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcLobbyCenterViewController::DidActivate exception: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcLobbyCenterViewController::RefreshContent() {
    try {
        using namespace xc::quest::ui;
        auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
        auto voiceSnap = xc::quest::VoiceBridge::instance().statusSnapshot();

        if (gLobbyCodeText.isAlive()) {
            std::string codeLine = "ROOM " + snap.roomCode;
            int cdSec = countdownRemainingSec(snap);
            if (cdSec > 0) {
                codeLine += "  ·  STARTING IN " + std::to_string(cdSec) + "s";
            } else if (snap.startStage == xc::protocol::StartStage::WaitingForMaps) {
                codeLine += "  ·  WAITING FOR DOWNLOADS";
            }
            gLobbyCodeText->set_text(codeLine);
        }

        if (gLobbySubStatusText.isAlive()) {
            std::ostringstream ss;
            ss << phaseLabel(snap.phase) << "  ·  " << snap.rttMs << " ms";
            if (snap.isHost()) ss << "  ·  <color=#00E5FF>Host</color>";
            if (voiceSnap.inChannel) {
                ss << "  ·  Voice: " << (voiceSnap.isMuted ? "<color=#FF7777>Muted</color>" : "<color=#55FF99>Live</color>");
            }
            gLobbySubStatusText->set_text(ss.str());
        }

        std::string notice = xc::quest::MultiplayerBridge::instance().lastNotice();
        if (gLobbyNoticeObj.isAlive()) setActive(gLobbyNoticeObj.ptr(), !notice.empty());
        if (gLobbyNoticeText.isAlive() && !notice.empty()) gLobbyNoticeText->set_text(notice);

        // Song Card
        if (snap.selection.has_value()) {
            const auto& sel = *snap.selection;
            if (gLobbySongTitle.isAlive()) {
                gLobbySongTitle->set_text(sel.songName.empty() ? sel.level.levelId : sel.songName);
            }
            if (gLobbySongByline.isAlive()) {
                std::string by = sel.songAuthor;
                if (!sel.mapper.empty()) {
                    if (!by.empty()) by += "  ·  ";
                    by += "Mapped by " + sel.mapper;
                }
                gLobbySongByline->set_text(by.empty() ? "Custom Beatmap" : by);
            }
            if (gLobbySongMeta.isAlive()) {
                auto* localLevel = xc::quest::MultiplayerBridge::instance().findLevel(sel.level.levelId);
                std::ostringstream meta;
                if (localLevel) {
                    meta << formatDuration(localLevel->songDuration) << "  ·  "
                         << static_cast<int>(std::round(localLevel->beatsPerMinute))
                         << " BPM  ·  <color=#55FF99>Ready locally</color>";
                    loadCoverSpriteAsync(sel.level.levelId);
                } else {
                    const auto* lp = snap.localPlayer();
                    if (lp && lp->mapAvailability == xc::protocol::MapAvailability::Downloading) {
                        meta << "<color=#00E5FF>Downloading map... "
                             << static_cast<int>(playerDlPercent(snap, snap.localPlayerId)) << "%</color>";
                    } else if (lp && lp->mapAvailability == xc::protocol::MapAvailability::Unavailable) {
                        meta << "<color=#FF6666>Map unavailable locally</color>";
                    } else {
                        meta << "<color=#FFCC55>Checking local map...</color>";
                    }
                }
                gLobbySongMeta->set_text(meta.str());
            }
            if (gLobbySongDiff.isAlive()) {
                std::string diff = std::string(diffLabel(sel.level.difficulty));
                if (!sel.level.characteristic.empty() && sel.level.characteristic != "Standard") {
                    diff += " (" + sel.level.characteristic + ")";
                }
                std::string mods = formatModifiers(sel.modifiers, sel.songSpeed);
                if (!mods.empty()) diff += "  ·  " + mods;
                gLobbySongDiff->set_text(diff);
            }
        } else {
            gLoadedCoverLevelId.clear();
            if (gLobbySongTitle.isAlive()) gLobbySongTitle->set_text("No song selected yet");
            if (gLobbySongByline.isAlive()) gLobbySongByline->set_text("Press SELECT SONG to open Beat Saber / SongCore browser");
            if (gLobbySongMeta.isAlive()) gLobbySongMeta->set_text("");
            if (gLobbySongDiff.isAlive()) gLobbySongDiff->set_text("Waiting for selection");
        }

        // Ready / Modifiers / Leaderboard toggle / Host controls
        bool localReady = snap.localPlayer() && snap.localPlayer()->isReady;
        if (gLobbyReadyBtn.isAlive()) {
            setButtonText(gLobbyReadyBtn.ptr(), localReady ? "UNREADY" : "READY");
            gLobbyReadyBtn->set_interactable(snap.phase == xc::protocol::RoomPhase::Lobby);
        }
        if (gLobbyModifiersBtn.isAlive()) {
            gLobbyModifiersBtn->set_interactable(snap.selection.has_value() && snap.phase == xc::protocol::RoomPhase::Lobby);
        }
        if (gLobbyBoardBtn.isAlive()) {
            setButtonText(gLobbyBoardBtn.ptr(), isShowingLobbyLeaderboard() ? "PLAYERS" : "RANKS");
            gLobbyBoardBtn->set_interactable(snap.selection.has_value());
        }

        const bool isHost = snap.isHost();
        const bool inRound = (snap.phase != xc::protocol::RoomPhase::Lobby);
        if (gLobbyStartBtn.isAlive()) {
            setActive(gLobbyStartBtn->get_gameObject(), isHost);
            gLobbyStartBtn->set_interactable(isHost && !inRound && snap.selection.has_value());
        }
        if (gLobbyForceStartBtn.isAlive()) {
            setActive(gLobbyForceStartBtn->get_gameObject(), isHost);
            gLobbyForceStartBtn->set_interactable(isHost && !inRound && snap.selection.has_value());
        }
        if (gLobbyEndRoundObj.isAlive()) {
            setActive(gLobbyEndRoundObj.ptr(), isHost && inRound);
        }

        // Last Round Results Card
        const bool hasResults = snap.lastResults.has_value() && !snap.lastResults->results.empty();
        if (gLobbyResultsCard.isAlive()) setActive(gLobbyResultsCard.ptr(), hasResults);
        if (gLobbyResultsText.isAlive() && hasResults) {
            std::ostringstream rs;
            const auto& rows = snap.lastResults->results;
            for (std::size_t i = 0; i < rows.size() && i < 4; ++i) {
                const auto& r = rows[i];
                if (i > 0) rs << "\n";
                rs << "#" << (i + 1) << "  " << r.playerName << "   "
                   << std::fixed << std::setprecision(1) << (r.accuracyBasisPoints / 100.0) << "%   "
                   << r.score;
            }
            gLobbyResultsText->set_text(rs.str());
        }
    } catch (...) {
    }
}

// ============================================================================
// XcPlayerListViewController (Bounded ScrollView -> ZERO off-screen bleed!)
// ============================================================================

void XCQuestUI::XcPlayerListViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation) {
            std::string xml = buildPlayerListBsml();
            auto parser = parseBsml(xml, this->get_transform(), nullptr, 0.56f);
            gPlayersHeaderText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "players-header");
            gPlayersSubText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "players-sub");
            if (auto* listBox = findTagged(parser, "players-list-box")) {
                if (auto* vlg = listBox->GetComponent<UnityEngine::UI::VerticalLayoutGroup*>()) {
                    vlg->set_childAlignment(UnityEngine::TextAnchor::UpperCenter);
                    vlg->set_childControlHeight(false);
                    vlg->set_childForceExpandHeight(false);
                }
            }
            for (int i = 0; i < kMaxPlayerSlots; ++i) {
                auto& slot = gPlayerSlots[i];
                std::string idx = std::to_string(i);
                slot.root = findTagged(parser, "p-row-" + idx);
                slot.nameText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "p-name-" + idx);
                slot.statusText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "p-status-" + idx);
                if (auto* hBtn = bindButton(parser, "p-host-" + idx, [i]() {
                        int32_t pid = gPlayerSlots[i].playerId;
                        if (pid >= 0) xc::quest::MultiplayerBridge::instance().transferHost(pid);
                    })) {
                    slot.hostBtnObj = hBtn->get_gameObject();
                }
                if (auto* kBtn = bindButton(parser, "p-kick-" + idx, [i]() {
                        int32_t pid = gPlayerSlots[i].playerId;
                        if (pid >= 0) xc::quest::MultiplayerBridge::instance().kickPlayer(pid);
                    })) {
                    slot.kickBtnObj = kBtn->get_gameObject();
                }
                if (slot.root.isAlive()) {
                    slot.root->SetActive(false);
                }
            }
        }
        gLastPlayersSignature.clear();
        RefreshContent();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcPlayerListViewController::DidActivate exception: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcPlayerListViewController::RefreshContent() {
    try {
        using namespace xc::quest::ui;
        auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();

        if (gPlayersHeaderText.isAlive()) {
            gPlayersHeaderText->set_text("Players (" + std::to_string(snap.players.size()) + "/10)");
        }
        if (gPlayersSubText.isAlive()) {
            std::string sub = std::string(layoutLabel(snap.settings.layout)) + "  ·  " +
                              pickModeLabel(snap.settings.songSelection);
            if (snap.settings.isPublic) sub += "  ·  Public";
            gPlayersSubText->set_text(sub);
        }

        std::ostringstream sig;
        sig << static_cast<int>(snap.phase) << "|" << snap.hostPlayerId << "|" << snap.localPlayerId << "|";
        for (const auto& p : snap.players) {
            sig << p.info.playerId << ":" << p.info.name << ":" << p.isReady << ":"
                << static_cast<int>(p.mapAvailability) << ":" << static_cast<int>(playerDlPercent(snap, p.info.playerId)) << ":"
                << (playerPingMs(snap, p.info.playerId) / 10) << ";";
        }
        std::string newSig = sig.str();
        if (newSig != gLastPlayersSignature) {
            gLastPlayersSignature = std::move(newSig);
            rebuildPlayerCards(snap);
        }
    } catch (...) {
    }
}

// ============================================================================
// XcResultsViewController (Full Center Results Screen — PC Parity!)
// ============================================================================

void XCQuestUI::XcResultsViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation) {
            auto parser = parseBsml(kResultsBsml, this->get_transform(), nullptr, 0.56f);
            gResultsBannerText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "res-banner");
            gResultsSongText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "res-song");
            if (auto* scrollBox = findTagged(parser, "res-scroll-box")) {
                gResultsListHost = createBoundedScrollContent(scrollBox->get_transform().ptr(), 104.0f, 1.0f);
                ensureScrollRectMask(gResultsListHost.ptr());
            }
            bindButton(parser, "res-btn-continue", []() {
                xc::quest::MultiplayerBridge::instance().clearPendingResults();
                navigateTo(XcPage::MpLobby);
            });
            bindButton(parser, "res-btn-exit", []() {
                xc::quest::MultiplayerBridge::instance().clearPendingResults();
                xc::quest::MultiplayerBridge::instance().leaveRoom();
                if (currentPage() != XcPage::MpHome) {
                    navigateTo(XcPage::MpHome);
                }
            });
        }
        gLastResultsSignature.clear();
        RefreshContent();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcResultsViewController::DidActivate exception: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcResultsViewController::RefreshContent() {
    try {
        using namespace xc::quest::ui;
        auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();

        // Song subtitle
        std::string songLine = "Round Results";
        if (snap.selection.has_value()) {
            const auto& sel = *snap.selection;
            std::string title = sel.songName.empty() ? sel.level.levelId : sel.songName;
            songLine = escapeTmpRichText(title) + "  ·  <color=#00E5FF>" +
                       std::string(diffLabel(sel.level.difficulty)) + "</color>";
            if (!sel.level.characteristic.empty() && sel.level.characteristic != "Standard") {
                songLine += " (" + escapeTmpRichText(sel.level.characteristic) + ")";
            }
        }
        if (gResultsSongText.isAlive()) {
            gResultsSongText->set_text(songLine);
        }

        // Local player's end reason drives the header banner (LEVEL CLEARED / LEVEL FAILED / LEVEL RESULTS).
        std::string banner = "<color=#FFFFFF><b>LEVEL RESULTS</b></color>";
        if (snap.lastResults.has_value()) {
            for (const auto& r : snap.lastResults->results) {
                if (r.playerId == snap.localPlayerId) {
                    if (r.endReason == xc::protocol::LevelEndReason::Cleared) {
                        banner = "<color=#55FFAA><b>LEVEL CLEARED</b></color>";
                    } else if (r.endReason == xc::protocol::LevelEndReason::Failed) {
                        banner = "<color=#FF5A5A><b>LEVEL FAILED</b></color>";
                    }
                    break;
                }
            }
        }
        if (gResultsBannerText.isAlive()) {
            gResultsBannerText->set_text(banner);
        }

        if (!gResultsListHost.isAlive()) return;
        if (!snap.lastResults.has_value() || snap.lastResults->results.empty()) {
            if (!gLastResultsSignature.empty()) {
                gLastResultsSignature.clear();
                clearChildren(gResultsListHost.ptr());
            }
            return;
        }

        // Order all players best-score-first.
        std::vector<xc::protocol::PlayerResult> sorted = snap.lastResults->results;
        std::stable_sort(sorted.begin(), sorted.end(),
                         [](const xc::protocol::PlayerResult& a, const xc::protocol::PlayerResult& b) {
                             if (a.score != b.score) return a.score > b.score;
                             if (a.accuracyBasisPoints != b.accuracyBasisPoints) {
                                 return a.accuracyBasisPoints > b.accuracyBasisPoints;
                             }
                             return a.playerId < b.playerId;
                         });

        std::ostringstream sig;
        sig << snap.localPlayerId << "|" << songLine << "|";
        for (const auto& r : sorted) {
            sig << r.playerId << ":" << r.playerName << ":" << r.score << ":"
                << r.accuracyBasisPoints << ":" << r.maxCombo << ":" << r.misses << ":"
                << static_cast<int>(r.endReason) << ";";
        }
        std::string newSig = sig.str();
        if (newSig == gLastResultsSignature) {
            return;
        }
        gLastResultsSignature = std::move(newSig);
        clearChildren(gResultsListHost.ptr());

        for (std::size_t idx = 0; idx < sorted.size(); ++idx) {
            const auto& r = sorted[idx];
            const bool isLocal = (r.playerId == snap.localPlayerId);
            const bool cleared = (r.endReason == xc::protocol::LevelEndReason::Cleared);

            std::string placeColor = "#DDDDDD";
            if (idx == 0) placeColor = "#FFD54F";
            else if (idx == 1) placeColor = "#E2ECF5";
            else if (idx == 2) placeColor = "#E5A168";

            std::string placeStr = "<color=" + placeColor + ">#" + std::to_string(idx + 1) + "</color>";
            std::string rawName = r.playerName.empty() ? ("Player " + std::to_string(r.playerId)) : r.playerName;
            std::string nameColor = isLocal ? "#00E5FF" : (cleared ? "#FFFFFF" : "#A0A8B0");
            std::string nameStr = "<color=" + nameColor + ">" + (isLocal ? "<b>" : "") +
                                  escapeTmpRichText(rawName) + (isLocal ? "</b>" : "") + "</color>";

            std::string scoreStr = "<color=" + std::string(cleared ? "#FFFFFF" : "#9AA2AA") + ">" +
                                   formatScoreCommas(r.score) + "</color>";

            std::ostringstream accSs;
            accSs << "<color=" << (cleared ? "#D8F0FF" : "#8C959E") << ">"
                  << std::fixed << std::setprecision(1) << (static_cast<double>(r.accuracyBasisPoints) / 100.0)
                  << "%</color>";
            std::string accStr = accSs.str();

            auto [gradeTxt, gradeColor] = gradeForResult(r);
            std::string gradeStr = std::string("<color=") + gradeColor + "><b>" + gradeTxt + "</b></color>";

            std::ostringstream comboSs;
            comboSs << "<color=" << (cleared ? "#CCCCCC" : "#888F96") << ">" << r.maxCombo << "x</color>  ";
            if (r.misses == 0 && cleared) {
                comboSs << "<color=#55FFAA>FC</color>";
            } else {
                comboSs << "<color=#FF7777>" << r.misses << "m</color>";
            }
            std::string comboMissStr = comboSs.str();

            constexpr float kRowH = 7.2f;
            constexpr float kRowW = 104.0f;
            std::string xml =
                "<horizontal tags='res-row' bg='round-rect-panel' background-color='#000000' background-alpha='0.56' "
                "min-width='104' pref-width='104' min-height='7.2' pref-height='7.2' />";

            UnityEngine::Color rowTint = isLocal
                                             ? UnityEngine::Color(0.0f, 0.36f, 0.48f, 0.78f)
                                             : UnityEngine::Color(0.03f, 0.05f, 0.09f, 0.56f);
            auto rowParser = parseBsml(xml, gResultsListHost.ptr(), nullptr, 0.0f);
            if (!rowParser) continue;
            auto* rowGo = findTagged(rowParser, "res-row");
            if (!rowGo) continue;
            applyGlassBackgrounds(rowGo->get_transform().ptr(), rowTint.a, rowTint);
            fixSettingRow(rowGo->get_transform().ptr(), gResultsListHost.ptr(), kRowH, kRowW);

            auto addCol = [&](const std::string& text, float x, float w, TMPro::TextAlignmentOptions align,
                              float fontSize, TMPro::FontStyles style) {
                auto* t = BSML::Lite::CreateText(
                    rowGo->get_transform(), text, style, fontSize,
                    UnityEngine::Vector2(0.0f, 0.0f), UnityEngine::Vector2(w, 5.4f));
                if (!t) return;
                t->set_richText(true);
                t->set_alignment(align);
                t->set_enableWordWrapping(false);
                t->set_overflowMode(TMPro::TextOverflowModes::Ellipsis);
                if (auto* le = t->get_gameObject()->AddComponent<UnityEngine::UI::LayoutElement*>()) {
                    le->set_ignoreLayout(true);
                }
                if (auto rt = t->get_rectTransform()) {
                    rt->set_anchorMin(UnityEngine::Vector2(0.0f, 0.5f));
                    rt->set_anchorMax(UnityEngine::Vector2(0.0f, 0.5f));
                    rt->set_pivot(UnityEngine::Vector2(0.0f, 0.5f));
                    rt->set_anchoredPosition(UnityEngine::Vector2(x, 0.0f));
                    rt->set_sizeDelta(UnityEngine::Vector2(w, 5.4f));
                }
            };

            addCol(placeStr, 2.0f, 7.0f, TMPro::TextAlignmentOptions::Center, 3.2f, TMPro::FontStyles::Bold);
            addCol(nameStr, 10.0f, 32.0f, TMPro::TextAlignmentOptions::MidlineLeft, 3.2f, TMPro::FontStyles::Normal);
            addCol(scoreStr, 43.0f, 18.0f, TMPro::TextAlignmentOptions::MidlineRight, 3.1f, TMPro::FontStyles::Normal);
            addCol(accStr, 62.0f, 13.0f, TMPro::TextAlignmentOptions::MidlineRight, 3.1f, TMPro::FontStyles::Normal);
            addCol(gradeStr, 76.0f, 8.0f, TMPro::TextAlignmentOptions::Center, 3.4f, TMPro::FontStyles::Bold);
            addCol(comboMissStr, 85.0f, 17.5f, TMPro::TextAlignmentOptions::MidlineRight, 2.9f, TMPro::FontStyles::Normal);
        }
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcResultsViewController::RefreshContent exception: {}", e.what());
    } catch (...) {
    }
}
