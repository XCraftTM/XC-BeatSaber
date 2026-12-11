#include "quest/ui/xc_views.hpp"

#include <algorithm>
#include <array>
#include <cctype>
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
#include "HMUI/ImageView.hpp"
#include "System/Threading/Tasks/Task_1.hpp"
#include "TMPro/TextMeshProUGUI.hpp"
#include "UnityEngine/Sprite.hpp"
#include "UnityEngine/UI/Button.hpp"
#include "beatsaber-hook/shared/utils/typedefs-wrappers.hpp"
#include "bsml/shared/BSML-Lite.hpp"
#include "bsml/shared/BSML/MainThreadScheduler.hpp"
#include "songcore/shared/SongCore.hpp"

#include "quest/multiplayer_bridge.hpp"
#include "quest/ui/bsml_helpers.hpp"
#include "quest/voice_bridge.hpp"

DEFINE_TYPE(XCQuestUI, XcMpHomeViewController);
DEFINE_TYPE(XCQuestUI, XcServerBrowserViewController);
DEFINE_TYPE(XCQuestUI, XcRoomSettingsViewController);
DEFINE_TYPE(XCQuestUI, XcLobbyCenterViewController);
DEFINE_TYPE(XCQuestUI, XcPlayerListViewController);
DEFINE_TYPE(XCQuestUI, XcSongPickerViewController);

namespace xc::quest::ui {
namespace {

// --- MP Home cached widgets ---
SafePtrUnity<TMPro::TextMeshProUGUI> gHomeIdentityText;
SafePtrUnity<TMPro::TextMeshProUGUI> gHomeNoticeText;
SafePtrUnity<UnityEngine::GameObject> gHomeNoticeCard;
std::string gHomeJoinCodeInput;

// --- Server Browser cached widgets ---
SafePtrUnity<TMPro::TextMeshProUGUI> gBrowserStatusText;
SafePtrUnity<UnityEngine::Transform> gBrowserListHost;

// --- Room Settings cached widgets ---
SafePtrUnity<TMPro::TextMeshProUGUI> gRoomSetHintText;
SafePtrUnity<BSML::ToggleSetting> gRsPublic;
SafePtrUnity<BSML::DropdownListSetting> gRsLayout;
SafePtrUnity<BSML::DropdownListSetting> gRsPickMode;
SafePtrUnity<BSML::ToggleSetting> gRsPerDiff;
SafePtrUnity<BSML::ToggleSetting> gRsPerMods;
SafePtrUnity<BSML::IncrementSetting> gRsCountdown;
SafePtrUnity<BSML::ToggleSetting> gRsSkipResults;
SafePtrUnity<BSML::IncrementSetting> gRsResultsWait;
SafePtrUnity<BSML::ToggleSetting> gRsSubmission;
SafePtrUnity<UnityEngine::GameObject> gRsHostActionsRow;
SafePtrUnity<UnityEngine::GameObject> gRsCancelStartObj;
bool gRoomSetSyncing = false;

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
SafePtrUnity<UnityEngine::GameObject> gLobbyHostRow;
SafePtrUnity<UnityEngine::UI::Button> gLobbyStartBtn;
SafePtrUnity<UnityEngine::UI::Button> gLobbyForceStartBtn;
SafePtrUnity<UnityEngine::GameObject> gLobbyEndRoundObj;
SafePtrUnity<UnityEngine::GameObject> gLobbyResultsCard;
SafePtrUnity<TMPro::TextMeshProUGUI> gLobbyResultsText;
std::string gLoadedCoverLevelId;

// --- Player List cached widgets ---
SafePtrUnity<TMPro::TextMeshProUGUI> gPlayersHeaderText;
SafePtrUnity<TMPro::TextMeshProUGUI> gPlayersSubText;
SafePtrUnity<UnityEngine::Transform> gPlayersListHost;
std::string gLastPlayersSignature;

// --- Song Picker cached widgets ---
SafePtrUnity<TMPro::TextMeshProUGUI> gPickerCountText;
SafePtrUnity<UnityEngine::Transform> gPickerListHost;
std::string gPickerSearch;
xc::protocol::Difficulty gPickerDifficulty = xc::protocol::Difficulty::Expert;
bool gPickerNoFail = false;
bool gPickerFastSong = false;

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

xc::protocol::Difficulty parseDiffLabel(const std::string& s) noexcept {
    if (s == "Easy") return xc::protocol::Difficulty::Easy;
    if (s == "Normal") return xc::protocol::Difficulty::Normal;
    if (s == "Hard") return xc::protocol::Difficulty::Hard;
    if (s == "Expert+") return xc::protocol::Difficulty::ExpertPlus;
    return xc::protocol::Difficulty::Expert;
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

const char* phaseLabel(xc::protocol::RoomPhase p) noexcept {
    switch (p) {
        case xc::protocol::RoomPhase::Lobby: return "Lobby";
        case xc::protocol::RoomPhase::Loading: return "Loading";
        case xc::protocol::RoomPhase::Playing: return "Playing";
        default: return "Lobby";
    }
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

std::string toLowerCopy(std::string s) {
    for (char& c : s) c = static_cast<char>(std::tolower(static_cast<unsigned char>(c)));
    return s;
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

// --- BSML XML Templates ---

constexpr std::string_view kMpHomeBsml = R"xml(
<vertical child-control-height='true' child-expand-height='false' child-align='UpperCenter'
          spacing='2' pad='2' pref-width='112'>
  <!-- Header Card -->
  <vertical bg='round-rect-panel' background-color='#000000B0' pad-left='4' pad-right='4' pad-top='2' pad-bottom='2'
            spacing='0.4' pref-width='106' child-control-height='true' child-expand-height='false'>
    <text text='XC Multiplayer' font-size='5.2' color='#00E5FF' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='home-identity' text='Signed in as ...' font-size='3.0' color='#CCCCCC' align='Center' pref-width='98' word-wrapping='false' overflow-mode='Ellipsis' />
  </vertical>

  <!-- Primary Play Actions Card -->
  <vertical bg='round-rect-panel' background-color='#000000AA' pad-left='4' pad-right='4' pad-top='2.5' pad-bottom='2.5'
            spacing='1.8' pref-width='106' child-control-height='true' child-expand-height='false'>
    <text text='Start or Join a Crossplay Lobby (PC &amp; Quest)' font-size='3.1' color='#CCCCCC' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
    <horizontal spacing='3' child-expand-width='false' child-align='MiddleCenter' pref-height='11'>
      <action-button tags='home-btn-create' text='CREATE ROOM' pref-width='44' pref-height='10.5' font-size='4.0' />
      <button tags='home-btn-quickplay' text='QUICK PLAY' pref-width='44' pref-height='10.5' font-size='4.0' />
    </horizontal>
  </vertical>

  <!-- Join by Room Code Card -->
  <vertical bg='round-rect-panel' background-color='#00000099' pad-left='4' pad-right='4' pad-top='2' pad-bottom='2'
            spacing='1.2' pref-width='106' child-control-height='true' child-expand-height='false'>
    <text text='Join by Room Code' font-size='3.6' color='#00E5FF' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
    <horizontal spacing='2.5' child-align='MiddleCenter' pref-height='9'>
      <vertical tags='home-code-host' pref-width='66' child-control-width='true' child-expand-width='true' child-control-height='true' child-expand-height='false' />
      <action-button tags='home-btn-join' text='JOIN' pref-width='24' pref-height='8.5' font-size='3.6' />
    </horizontal>
  </vertical>

  <!-- Notice / Error Banner -->
  <vertical tags='home-notice-card' bg='round-rect-panel' background-color='#441818CC' pad-left='3' pad-right='3' pad-top='1.2' pad-bottom='1.2'
            pref-width='106' child-control-height='true' child-expand-height='false'>
    <text tags='home-notice-text' text='' font-size='3.0' color='#FFCC99' align='Center' pref-width='98' word-wrapping='true' />
  </vertical>
</vertical>
)xml";

constexpr std::string_view kServerBrowserBsml = R"xml(
<vertical child-control-height='true' child-expand-height='false' child-align='UpperCenter'
          spacing='1.5' pad='2' pref-width='96'>
  <horizontal bg='round-rect-panel' background-color='#000000B0' pad-left='3.5' pad-right='3.5' pad-top='1.5' pad-bottom='1.5'
              spacing='2' pref-width='92' pref-height='10.5' child-align='MiddleCenter'>
    <vertical pref-width='60' child-control-height='true' child-expand-height='false' spacing='0.2'>
      <text text='Public Rooms' font-size='4.2' color='#00E5FF' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />
      <text tags='browser-status' text='Tap Refresh to scan' font-size='2.6' color='#CCCCCC' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />
    </vertical>
    <button tags='browser-btn-refresh' text='Refresh' pref-width='22' pref-height='7.5' font-size='3.2' />
  </horizontal>

  <horizontal bg='round-rect-panel' background-color='#00000088' pad='1' pref-width='92' pref-height='56' child-align='MiddleCenter'>
    <scrollable-settings-container pref-width='90' pref-height='54'>
      <vertical tags='browser-list-host' child-control-width='true' child-expand-width='true'
                child-control-height='true' child-expand-height='false' spacing='1.2' pad='1.5' pref-width='82' />
    </scrollable-settings-container>
  </horizontal>
</vertical>
)xml";

constexpr std::string_view kRoomSettingsBsml = R"xml(
<vertical pad='1.5' spacing='1.4' child-control-height='true' child-expand-height='false' child-align='UpperCenter' pref-width='104'>
  <!-- PC RoomSettingsView.bsml exact header card -->
  <vertical bg='round-rect-panel' background-color='#000000AA' pad-left='3.5' pad-right='3.5' pad-top='1.5' pad-bottom='1.5'
            spacing='0.3' pref-width='100' child-control-height='true' child-expand-height='false'>
    <text text='Room settings' font-size='4.5' color='#00E5FF' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='rs-hint' text='Host edits apply right away' font-size='2.8' align='Center' color='#CCCCCC' word-wrapping='false' overflow-mode='Ellipsis' />
  </vertical>

  <horizontal bg='round-rect-panel' background-color='#00000088' pad='1' pref-width='100' pref-height='50' child-align='MiddleCenter'>
    <scrollable-settings-container pref-width='98' pref-height='48'>
      <vertical tags='rs-host' child-control-width='true' child-expand-width='true'
                child-control-height='true' child-expand-height='false' spacing='0.5' pad-left='1.5' pad-right='1.5' pref-width='88' />
    </scrollable-settings-container>
  </horizontal>

  <horizontal tags='rs-host-actions' spacing='2' child-expand-width='false' child-align='MiddleCenter' pref-height='8'>
    <button tags='rs-btn-reroll' text='New Code' pref-width='30' pref-height='7.5' font-size='3.2' />
    <button tags='rs-btn-cancel' text='Cancel Start' pref-width='34' pref-height='7.5' font-size='3.2' />
  </horizontal>
</vertical>
)xml";

constexpr std::string_view kLobbyCenterBsml = R"xml(
<vertical pad='1.5' spacing='1.4' child-control-height='true' child-expand-height='false' child-align='UpperCenter' pref-width='112'>
  <!-- Top Room Status Card -->
  <vertical bg='round-rect-panel' background-color='#000000B0' pad-left='4' pad-right='4' pad-top='1.5' pad-bottom='1.5'
            spacing='0.3' pref-width='106' child-control-height='true' child-expand-height='false'>
    <text tags='lobby-code' text='ROOM ----' font-size='5.0' color='#00E5FF' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='lobby-substatus' text='Lobby · 0 ms' font-size='2.8' color='#CCCCCC' align='Center' pref-width='98' rich-text='true' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='lobby-notice' text='' font-size='2.7' color='#FFCC77' align='Center' pref-width='98' word-wrapping='false' overflow-mode='Ellipsis' />
  </vertical>

  <!-- PC SongCardView.bsml exact rounded Song Card with real Cover Art -->
  <vertical bg='round-rect-panel' background-color='#000000CC' pad-left='3.5' pad-right='3.5' pad-top='2' pad-bottom='1.5'
            spacing='0.8' pref-width='106' child-control-height='true' child-expand-height='false'>
    <horizontal spacing='3' child-expand-width='false' child-align='MiddleLeft' pref-height='16'>
      <image tags='lobby-song-cover' preserve-aspect='true' pref-width='15.5' pref-height='15.5' />
      <vertical spacing='0.4' child-control-height='true' child-expand-height='false' pref-width='78'>
        <text tags='lobby-song-title' text='No song selected' font-size='4.3' align='Left' pref-width='78' word-wrapping='false' overflow-mode='Ellipsis' />
        <text tags='lobby-song-byline' text='Select a song to begin' font-size='2.9' color='#CCCCCC' align='Left' pref-width='78' word-wrapping='false' overflow-mode='Ellipsis' />
        <text tags='lobby-song-meta' text='' font-size='2.7' color='#9AA5AD' align='Left' pref-width='78' rich-text='true' word-wrapping='false' overflow-mode='Ellipsis' />
      </vertical>
    </horizontal>
    <text tags='lobby-song-diff' text='---' font-size='3.2' color='#00E5FF' align='Center' pref-width='98' word-wrapping='false' overflow-mode='Ellipsis' />
  </vertical>

  <!-- Main Player Action Bar -->
  <horizontal spacing='2.5' child-expand-width='false' child-align='MiddleCenter' pref-height='10'>
    <action-button tags='lobby-btn-ready' text='READY' pref-width='36' pref-height='9.5' font-size='3.8' />
    <button tags='lobby-btn-song' text='SELECT SONG' pref-width='34' pref-height='9.5' font-size='3.4' />
    <button tags='lobby-btn-leave' text='LEAVE' pref-width='26' pref-height='9.5' font-size='3.4' />
  </horizontal>

  <!-- Host Control Bar -->
  <horizontal tags='lobby-host-row' spacing='2.5' child-expand-width='false' child-align='MiddleCenter' pref-height='8.5'>
    <action-button tags='lobby-btn-start' text='START' pref-width='30' pref-height='8' font-size='3.4' />
    <button tags='lobby-btn-force' text='FORCE START' pref-width='34' pref-height='8' font-size='3.2' />
    <button tags='lobby-btn-end' text='END ROUND' pref-width='32' pref-height='8' font-size='3.2' />
  </horizontal>

  <!-- Last Round Results Card -->
  <vertical tags='lobby-results-card' bg='round-rect-panel' background-color='#00000099' pad-left='3.5' pad-right='3.5' pad-top='1.2' pad-bottom='1.2'
            spacing='0.4' pref-width='106' child-control-height='true' child-expand-height='false'>
    <text text='Last Round Results' font-size='3.2' color='#00E5FF' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='lobby-results-text' text='' font-size='2.8' color='#EEEEEE' align='Left' pref-width='98' rich-text='true' word-wrapping='true' />
  </vertical>
</vertical>
)xml";

constexpr std::string_view kPlayerListBsml = R"xml(
<vertical pad='1.5' spacing='1.4' child-control-height='true' child-expand-height='false' child-align='UpperCenter' pref-width='98'>
  <vertical bg='round-rect-panel' background-color='#000000B0' pad-left='3.5' pad-right='3.5' pad-top='1.5' pad-bottom='1.5'
            spacing='0.3' pref-width='94' child-control-height='true' child-expand-height='false'>
    <text tags='players-header' text='Players (0/10)' font-size='4.4' color='#00E5FF' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='players-sub' text='Waiting in lobby' font-size='2.6' color='#CCCCCC' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
  </vertical>

  <horizontal bg='round-rect-panel' background-color='#00000088' pad='1' pref-width='94' pref-height='56' child-align='MiddleCenter'>
    <scrollable-settings-container pref-width='92' pref-height='54'>
      <vertical tags='players-list-host' child-control-width='true' child-expand-width='true'
                child-control-height='true' child-expand-height='false' spacing='1.0' pad='1.2' pref-width='84' />
    </scrollable-settings-container>
  </horizontal>
</vertical>
)xml";

constexpr std::string_view kSongPickerBsml = R"xml(
<vertical pad='1.5' spacing='1.4' child-control-height='true' child-expand-height='false' child-align='UpperCenter' pref-width='122'>
  <!-- Filter Header Card -->
  <vertical bg='round-rect-panel' background-color='#000000B0' pad-left='3.5' pad-right='3.5' pad-top='1.5' pad-bottom='1.5'
            spacing='0.8' pref-width='118' child-control-height='true' child-expand-height='false'>
    <horizontal spacing='2' child-align='MiddleCenter' pref-height='6'>
      <text text='Select Song (Custom Levels)' font-size='4.2' color='#00E5FF' align='Left' pref-width='66' word-wrapping='false' overflow-mode='Ellipsis' />
      <text tags='picker-count' text='0 songs' font-size='2.8' color='#CCCCCC' align='Right' pref-width='42' word-wrapping='false' overflow-mode='Ellipsis' />
    </horizontal>
    <vertical tags='picker-filters-host' child-control-width='true' child-expand-width='true'
              child-control-height='true' child-expand-height='false' spacing='0.4' pref-width='110' />
  </vertical>

  <!-- Scrollable Song List -->
  <horizontal bg='round-rect-panel' background-color='#00000088' pad='1' pref-width='118' pref-height='44' child-align='MiddleCenter'>
    <scrollable-settings-container pref-width='116' pref-height='42'>
      <vertical tags='picker-list-host' child-control-width='true' child-expand-width='true'
                child-control-height='true' child-expand-height='false' spacing='1.0' pad='1.2' pref-width='106' />
    </scrollable-settings-container>
  </horizontal>
</vertical>
)xml";

void sendUpdatedSettings(std::function<void(xc::protocol::RoomSettings&)> mutator) noexcept {
    if (gRoomSetSyncing) return;
    auto snap = MultiplayerBridge::instance().roomSnapshot();
    if (!snap.inRoom || !snap.isHost()) return;
    auto s = snap.settings;
    mutator(s);
    MultiplayerBridge::instance().updateRoomSettings(s);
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
        if (!gPlayersListHost.isAlive()) return;
        clearChildren(gPlayersListHost.ptr());

        const bool localIsHost = snap.isHost();
        for (const auto& p : snap.players) {
            const bool isHost = (p.info.playerId == snap.hostPlayerId);
            const bool isLocal = (p.info.playerId == snap.localPlayerId);

            std::string nameColor = isHost ? "#00E5FF" : (isLocal ? "#FFEE77" : "#FFFFFF");
            std::string displayName = escapeXml(p.info.name);
            if (isHost) displayName += " [HOST]";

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

            std::string pingStr = std::to_string(playerPingMs(snap, p.info.playerId)) + " ms";
            const bool showHostBtns = localIsHost && !isLocal;

            std::ostringstream xml;
            xml << "<horizontal bg='round-rect-panel' background-color='#000000AA' "
                << "pad-left='2.5' pad-right='2.5' pad-top='1' pad-bottom='1' spacing='1.5' "
                << "pref-width='82' pref-height='9.5' child-align='MiddleLeft'>"
                << "<vertical pref-width='" << (showHostBtns ? "44" : "60")
                << "' child-control-height='true' child-expand-height='false' spacing='0.1'>"
                << "<text text='" << displayName << "' color='" << nameColor
                << "' font-size='3.2' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />"
                << "<text text='" << statusText << "  ·  " << pingStr << "' color='" << statusColor
                << "' font-size='2.5' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />"
                << "</vertical>";
            if (showHostBtns) {
                xml << "<button tags='p-host' text='Host' pref-width='15' pref-height='6.5' font-size='2.6' />"
                    << "<button tags='p-kick' text='Kick' pref-width='15' pref-height='6.5' font-size='2.6' />";
            }
            xml << "</horizontal>";

            auto cardParser = parseBsml(xml.str(), gPlayersListHost.ptr());
            if (showHostBtns && cardParser) {
                int32_t pid = p.info.playerId;
                bindButton(cardParser, "p-host", [pid]() {
                    MultiplayerBridge::instance().transferHost(pid);
                });
                bindButton(cardParser, "p-kick", [pid]() {
                    MultiplayerBridge::instance().kickPlayer(pid);
                });
            }
        }
    } catch (const std::exception& e) {
        UiLog.error("rebuildPlayerCards exception: {}", e.what());
    } catch (...) {
    }
}

}  // namespace

void resetMultiplayerViewsHandles() noexcept {
    gHomeIdentityText = nullptr;
    gHomeNoticeText = nullptr;
    gHomeNoticeCard = nullptr;
    gBrowserStatusText = nullptr;
    gBrowserListHost = nullptr;
    gRoomSetHintText = nullptr;
    gRsPublic = nullptr;
    gRsLayout = nullptr;
    gRsPickMode = nullptr;
    gRsPerDiff = nullptr;
    gRsPerMods = nullptr;
    gRsCountdown = nullptr;
    gRsSkipResults = nullptr;
    gRsResultsWait = nullptr;
    gRsSubmission = nullptr;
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
    gLobbyHostRow = nullptr;
    gLobbyStartBtn = nullptr;
    gLobbyForceStartBtn = nullptr;
    gLobbyEndRoundObj = nullptr;
    gLobbyResultsCard = nullptr;
    gLobbyResultsText = nullptr;
    gLoadedCoverLevelId.clear();
    gPlayersHeaderText = nullptr;
    gPlayersSubText = nullptr;
    gPlayersListHost = nullptr;
    gLastPlayersSignature.clear();
    gPickerCountText = nullptr;
    gPickerListHost = nullptr;
}

}  // namespace xc::quest::ui

// ============================================================================
// XcMpHomeViewController
// ============================================================================

void XCQuestUI::XcMpHomeViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation) {
            auto parser = parseBsml(kMpHomeBsml, this->get_transform());
            gHomeIdentityText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "home-identity");
            gHomeNoticeText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "home-notice-text");
            gHomeNoticeCard = findTagged(parser, "home-notice-card");

            bindButton(parser, "home-btn-create", []() {
                xc::quest::MultiplayerBridge::instance().createRoom();
            });
            bindButton(parser, "home-btn-quickplay", []() {
                xc::quest::MultiplayerBridge::instance().quickPlay();
            });
            bindButton(parser, "home-btn-join", []() {
                xc::quest::MultiplayerBridge::instance().joinRoom(gHomeJoinCodeInput);
            });

            if (auto* codeHost = findTagged(parser, "home-code-host")) {
                BSML::Lite::CreateStringSetting(codeHost->get_transform(), "Room Code", gHomeJoinCodeInput,
                    [](StringW val) {
                        gHomeJoinCodeInput = static_cast<std::string>(val);
                    });
            }
        }
        RefreshContent();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcMpHomeViewController::DidActivate exception: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcMpHomeViewController::RefreshContent() {
    try {
        using namespace xc::quest::ui;
        if (gHomeIdentityText.isAlive()) {
            auto cfg = xc::quest::MultiplayerBridge::instance().configSnapshot();
            std::string user = xc::quest::MultiplayerBridge::instance().localUserName();
            gHomeIdentityText->set_text("Signed in as " + user + "  ·  " + cfg.serverUrl);
        }
        std::string notice = xc::quest::MultiplayerBridge::instance().lastNotice();
        if (gHomeNoticeCard.isAlive()) {
            setActive(gHomeNoticeCard.ptr(), !notice.empty());
        }
        if (gHomeNoticeText.isAlive() && !notice.empty()) {
            gHomeNoticeText->set_text(notice);
        }
    } catch (...) {
    }
}

// ============================================================================
// XcServerBrowserViewController
// ============================================================================

void XCQuestUI::XcServerBrowserViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation) {
            auto parser = parseBsml(kServerBrowserBsml, this->get_transform());
            gBrowserStatusText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "browser-status");
            if (auto* host = findTagged(parser, "browser-list-host")) {
                gBrowserListHost = host->get_transform();
            }
            bindButton(parser, "browser-btn-refresh", [self = this]() {
                if (self) self->RefreshRooms();
            });
        }
        RefreshRooms();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcServerBrowserViewController::DidActivate exception: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcServerBrowserViewController::RefreshRooms() {
    try {
        using namespace xc::quest::ui;
        if (gBrowserStatusText.isAlive()) {
            gBrowserStatusText->set_text("Loading public rooms...");
        }
        xc::quest::MultiplayerBridge::instance().fetchPublicRoomsAsync(
            [](std::vector<xc::multiplayer::PublicRoomInfo> rooms, std::string err) {
                try {
                    if (!gBrowserListHost.isAlive()) return;
                    clearChildren(gBrowserListHost.ptr());

                    if (!err.empty()) {
                        if (gBrowserStatusText.isAlive()) gBrowserStatusText->set_text("Error: " + err);
                        return;
                    }
                    if (gBrowserStatusText.isAlive()) {
                        gBrowserStatusText->set_text(
                            rooms.empty() ? "No public rooms online right now"
                                          : (std::to_string(rooms.size()) + " public room(s) online"));
                    }
                    for (const auto& r : rooms) {
                        std::string code = escapeXml(r.code);
                        std::string host = escapeXml(r.name.empty() ? (r.isQuickPlay ? "Quick Play" : "Public Room") : r.name);
                        std::string song = r.songName.empty() ? "In Lobby" : escapeXml(r.songName);
                        std::string phase = escapeXml(r.phase);

                        std::ostringstream xml;
                        xml << "<horizontal bg='round-rect-panel' background-color='#000000AA' "
                            << "pad-left='2.5' pad-right='2.5' pad-top='1.2' pad-bottom='1.2' spacing='1.5' "
                            << "pref-width='80' pref-height='11' child-align='MiddleLeft'>"
                            << "<vertical pref-width='58' child-control-height='true' child-expand-height='false' spacing='0.2'>"
                            << "<text text='[" << code << "] " << host << " (" << r.playerCount << "/" << r.maxPlayers
                            << ")' color='#00E5FF' font-size='3.2' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />"
                            << "<text text='" << phase << "  ·  " << song
                            << "' color='#CCCCCC' font-size='2.5' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />"
                            << "</vertical>"
                            << "<action-button tags='rm-join' text='Join' pref-width='16' pref-height='7' font-size='2.9' />"
                            << "</horizontal>";

                        auto cardParser = parseBsml(xml.str(), gBrowserListHost.ptr());
                        if (cardParser) {
                            std::string joinCode = r.code;
                            bindButton(cardParser, "rm-join", [joinCode]() {
                                xc::quest::MultiplayerBridge::instance().joinRoom(joinCode);
                            });
                        }
                    }
                } catch (...) {
                }
            });
    } catch (...) {
    }
}

// ============================================================================
// XcRoomSettingsViewController (PC RoomSettingsView.bsml 1:1 parity)
// ============================================================================

void XCQuestUI::XcRoomSettingsViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation) {
            auto parser = parseBsml(kRoomSettingsBsml, this->get_transform());
            gRoomSetHintText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "rs-hint");
            gRsHostActionsRow = findTagged(parser, "rs-host-actions");
            auto* cancelBtn = bindButton(parser, "rs-btn-cancel", []() {
                xc::quest::MultiplayerBridge::instance().cancelStart();
            });
            gRsCancelStartObj = cancelBtn ? cancelBtn->get_gameObject() : nullptr;

            bindButton(parser, "rs-btn-reroll", []() {
                xc::quest::MultiplayerBridge::instance().rerollCode();
            });

            if (auto* host = findTagged(parser, "rs-host")) {
                auto parent = host->get_transform();
                auto s = xc::quest::MultiplayerBridge::instance().roomSnapshot().settings;

                gRsPublic = BSML::Lite::CreateToggle(parent, "Public room", s.isPublic, [](bool v) {
                    sendUpdatedSettings([v](auto& st) { st.isPublic = v; });
                });

                static std::array<std::string_view, 3> kLayouts{"Lanes", "Front", "Gallery"};
                gRsLayout = BSML::Lite::CreateDropdown(parent, "Players in the song", layoutLabel(s.layout), kLayouts,
                    [](StringW val) {
                        auto l = parseLayoutLabel(static_cast<std::string>(val));
                        sendUpdatedSettings([l](auto& st) { st.layout = l; });
                    });

                static std::array<std::string_view, 4> kPickModes{"Host picks", "Vote", "Round robin", "Random player"};
                gRsPickMode = BSML::Lite::CreateDropdown(parent, "Song choice", pickModeLabel(s.songSelection), kPickModes,
                    [](StringW val) {
                        auto pm = parsePickModeLabel(static_cast<std::string>(val));
                        sendUpdatedSettings([pm](auto& st) { st.songSelection = pm; });
                    });

                gRsPerDiff = BSML::Lite::CreateToggle(parent, "Own difficulty per player", s.perPlayerDifficulty, [](bool v) {
                    sendUpdatedSettings([v](auto& st) { st.perPlayerDifficulty = v; });
                });

                gRsPerMods = BSML::Lite::CreateToggle(parent, "Own modifiers per player", s.perPlayerModifiers, [](bool v) {
                    sendUpdatedSettings([v](auto& st) { st.perPlayerModifiers = v; });
                });

                gRsCountdown = BSML::Lite::CreateIncrementSetting(
                    parent, "Countdown", 0, 1.0f, static_cast<float>(s.countdownSec), 0.0f, 30.0f,
                    [](float v) {
                        uint8_t sec = static_cast<uint8_t>(std::clamp(static_cast<int>(std::round(v)), 0, 30));
                        sendUpdatedSettings([sec](auto& st) { st.countdownSec = sec; });
                    });
                if (gRsCountdown.isAlive()) {
                    gRsCountdown->formatter = [](float v) -> StringW {
                        return std::to_string(static_cast<int>(std::round(v))) + " s";
                    };
                }

                gRsSkipResults = BSML::Lite::CreateToggle(parent, "Skip results", s.skipResults, [](bool v) {
                    sendUpdatedSettings([v](auto& st) { st.skipResults = v; });
                });

                gRsResultsWait = BSML::Lite::CreateIncrementSetting(
                    parent, "Results wait", 0, 5.0f, static_cast<float>(s.resultsTimeoutSec), 0.0f, 120.0f,
                    [](float v) {
                        uint8_t sec = static_cast<uint8_t>(std::clamp(static_cast<int>(std::round(v)), 0, 120));
                        sendUpdatedSettings([sec](auto& st) { st.resultsTimeoutSec = sec; });
                    });
                if (gRsResultsWait.isAlive()) {
                    gRsResultsWait->formatter = [](float v) -> StringW {
                        return std::to_string(static_cast<int>(std::round(v))) + " s";
                    };
                }

                gRsSubmission = BSML::Lite::CreateToggle(parent, "Leaderboard upload", s.allowScoreSubmission, [](bool v) {
                    sendUpdatedSettings([v](auto& st) { st.allowScoreSubmission = v; });
                });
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
            gRoomSetHintText->set_text(isHost ? "Host edits apply right away" : "View only — Host controls room settings");
        }
        if (gRsHostActionsRow.isAlive()) {
            setActive(gRsHostActionsRow.ptr(), isHost);
        }
        if (gRsCancelStartObj.isAlive()) {
            setActive(gRsCancelStartObj.ptr(), isHost && snap.startStage != xc::protocol::StartStage::None);
        }

        gRoomSetSyncing = true;
        if (gRsPublic.isAlive()) { gRsPublic->set_Value(s.isPublic); gRsPublic->set_interactable(isHost); }
        if (gRsLayout.isAlive()) { setDropdownValueSafe(gRsLayout.ptr(), layoutLabel(s.layout)); gRsLayout->set_interactable(isHost); }
        if (gRsPickMode.isAlive()) { setDropdownValueSafe(gRsPickMode.ptr(), pickModeLabel(s.songSelection)); gRsPickMode->set_interactable(isHost); }
        if (gRsPerDiff.isAlive()) { gRsPerDiff->set_Value(s.perPlayerDifficulty); gRsPerDiff->set_interactable(isHost); }
        if (gRsPerMods.isAlive()) { gRsPerMods->set_Value(s.perPlayerModifiers); gRsPerMods->set_interactable(isHost); }
        if (gRsCountdown.isAlive()) { gRsCountdown->set_Value(static_cast<float>(s.countdownSec)); }
        if (gRsSkipResults.isAlive()) { gRsSkipResults->set_Value(s.skipResults); gRsSkipResults->set_interactable(isHost); }
        if (gRsResultsWait.isAlive()) { gRsResultsWait->set_Value(static_cast<float>(s.resultsTimeoutSec)); }
        if (gRsSubmission.isAlive()) { gRsSubmission->set_Value(s.allowScoreSubmission); gRsSubmission->set_interactable(isHost); }
        gRoomSetSyncing = false;
    } catch (...) {
        xc::quest::ui::gRoomSetSyncing = false;
    }
}

// ============================================================================
// XcLobbyCenterViewController (PC SongCardView + LobbyControlsView parity)
// ============================================================================

void XCQuestUI::XcLobbyCenterViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation) {
            auto parser = parseBsml(kLobbyCenterBsml, this->get_transform());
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
                navigateTo(XcPage::SongPicker);
            });
            bindButton(parser, "lobby-btn-leave", []() {
                xc::quest::MultiplayerBridge::instance().leaveRoom();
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
            if (gLobbySongByline.isAlive()) gLobbySongByline->set_text("Click SELECT SONG to pick a map");
            if (gLobbySongMeta.isAlive()) gLobbySongMeta->set_text("");
            if (gLobbySongDiff.isAlive()) gLobbySongDiff->set_text("Waiting for selection");
        }

        // Ready / Host controls
        bool localReady = snap.localPlayer() && snap.localPlayer()->isReady;
        if (gLobbyReadyBtn.isAlive()) {
            setButtonText(gLobbyReadyBtn.ptr(), localReady ? "UNREADY" : "READY");
            gLobbyReadyBtn->set_interactable(snap.phase == xc::protocol::RoomPhase::Lobby);
        }

        const bool isHost = snap.isHost();
        const bool inRound = (snap.phase != xc::protocol::RoomPhase::Lobby);
        if (gLobbyHostRow.isAlive()) setActive(gLobbyHostRow.ptr(), isHost);
        if (gLobbyStartBtn.isAlive()) gLobbyStartBtn->set_interactable(isHost && !inRound && snap.selection.has_value());
        if (gLobbyForceStartBtn.isAlive()) gLobbyForceStartBtn->set_interactable(isHost && !inRound && snap.selection.has_value());
        if (gLobbyEndRoundObj.isAlive()) setActive(gLobbyEndRoundObj.ptr(), isHost && inRound);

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
// XcPlayerListViewController
// ============================================================================

void XCQuestUI::XcPlayerListViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation) {
            auto parser = parseBsml(kPlayerListBsml, this->get_transform());
            gPlayersHeaderText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "players-header");
            gPlayersSubText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "players-sub");
            if (auto* host = findTagged(parser, "players-list-host")) {
                gPlayersListHost = host->get_transform();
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

        // Only rebuild player cards when players/states/host/phase actually changed (keeps buttons clickable!).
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
// XcSongPickerViewController
// ============================================================================

void XCQuestUI::XcSongPickerViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation) {
            auto parser = parseBsml(kSongPickerBsml, this->get_transform());
            gPickerCountText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "picker-count");
            if (auto* host = findTagged(parser, "picker-list-host")) {
                gPickerListHost = host->get_transform();
            }

            if (auto* fHost = findTagged(parser, "picker-filters-host")) {
                auto parent = fHost->get_transform();
                BSML::Lite::CreateStringSetting(parent, "Search song / artist / mapper", gPickerSearch,
                    [self = this](StringW val) {
                        gPickerSearch = static_cast<std::string>(val);
                        if (self) self->RefreshSongList();
                    });

                static std::array<std::string_view, 5> kDiffs{"Easy", "Normal", "Hard", "Expert", "Expert+"};
                BSML::Lite::CreateDropdown(parent, "Difficulty", diffLabel(gPickerDifficulty), kDiffs,
                    [](StringW val) {
                        gPickerDifficulty = parseDiffLabel(static_cast<std::string>(val));
                    });

                auto* modRow = BSML::Lite::CreateHorizontalLayoutGroup(parent);
                modRow->set_spacing(4.0f);
                BSML::Lite::CreateToggle(modRow->get_transform(), "No Fail", gPickerNoFail, [](bool v) {
                    gPickerNoFail = v;
                });
                BSML::Lite::CreateToggle(modRow->get_transform(), "Fast Song", gPickerFastSong, [](bool v) {
                    gPickerFastSong = v;
                });
            }
        }
        RefreshSongList();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcSongPickerViewController::DidActivate exception: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcSongPickerViewController::RefreshSongList() {
    try {
        using namespace xc::quest::ui;
        if (!gPickerListHost.isAlive()) return;
        clearChildren(gPickerListHost.ptr());

        auto allLevels = SongCore::API::Loading::GetAllLevels();
        std::string needle = toLowerCopy(gPickerSearch);

        int shown = 0;
        int matched = 0;
        for (auto* lvl : allLevels) {
            if (!lvl) continue;
            std::string id = lvl->levelID ? static_cast<std::string>(lvl->levelID) : "";
            std::string title = lvl->songName ? static_cast<std::string>(lvl->songName) : id;
            std::string author = lvl->songAuthorName ? static_cast<std::string>(lvl->songAuthorName) : "";
            if (!needle.empty()) {
                if (toLowerCopy(title).find(needle) == std::string::npos &&
                    toLowerCopy(author).find(needle) == std::string::npos) {
                    continue;
                }
            }
            ++matched;
            if (shown >= 35) continue;

            std::string eTitle = escapeXml(title);
            std::string eAuthor = escapeXml(author.empty() ? "Custom Beatmap" : author);
            std::string dur = formatDuration(lvl->songDuration);
            int bpm = static_cast<int>(std::round(lvl->beatsPerMinute));

            std::ostringstream xml;
            xml << "<horizontal bg='round-rect-panel' background-color='#000000AA' "
                << "pad-left='3' pad-right='3' pad-top='1' pad-bottom='1' spacing='2' "
                << "pref-width='104' pref-height='9.5' child-align='MiddleLeft'>"
                << "<vertical pref-width='80' child-control-height='true' child-expand-height='false' spacing='0.1'>"
                << "<text text='" << eTitle << "' font-size='3.3' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />"
                << "<text text='" << eAuthor << "  ·  " << dur << "  ·  " << bpm
                << " BPM' color='#CCCCCC' font-size='2.5' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />"
                << "</vertical>"
                << "<action-button tags='song-pick' text='Pick' pref-width='16' pref-height='6.8' font-size='3.0' />"
                << "</horizontal>";

            auto cardParser = parseBsml(xml.str(), gPickerListHost.ptr());
            if (cardParser) {
                bindButton(cardParser, "song-pick", [id, title, author]() {
                    xc::protocol::LevelSelection sel;
                    sel.level.levelId = id;
                    sel.level.characteristic = "Standard";
                    sel.level.difficulty = gPickerDifficulty;
                    sel.songName = title;
                    sel.songAuthor = author;
                    if (gPickerNoFail) sel.modifiers = xc::protocol::ModifierFlags::NoFail;
                    sel.songSpeed = gPickerFastSong ? xc::protocol::SongSpeed::Faster : xc::protocol::SongSpeed::Normal;
                    xc::quest::MultiplayerBridge::instance().selectLevel(sel);
                    navigateTo(XcPage::MpLobby);
                });
            }
            ++shown;
        }

        if (gPickerCountText.isAlive()) {
            gPickerCountText->set_text("Showing " + std::to_string(shown) + " / " + std::to_string(matched) + " custom songs");
        }
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcSongPickerViewController::RefreshSongList exception: {}", e.what());
    } catch (...) {
    }
}
