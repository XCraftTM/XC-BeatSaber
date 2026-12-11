#include "quest/ui/xc_views.hpp"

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

#include "quest/multiplayer_bridge.hpp"
#include "quest/ui/bsml_helpers.hpp"
#include "quest/voice_bridge.hpp"

DEFINE_TYPE(XCQuestUI, XcServerBrowserViewController);
DEFINE_TYPE(XCQuestUI, XcRoomSettingsViewController);
DEFINE_TYPE(XCQuestUI, XcLobbyCenterViewController);
DEFINE_TYPE(XCQuestUI, XcPlayerListViewController);

namespace xc::quest::ui {
namespace {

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
SafePtrUnity<UnityEngine::UI::Button> gLobbyModifiersBtn;
SafePtrUnity<UnityEngine::UI::Button> gLobbyBoardBtn;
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
<vertical child-control-height='true' child-expand-height='false' child-align='UpperCenter'
          spacing='1.5' pad='2' pref-width='112'>
  <horizontal bg='round-rect-panel' background-color='#000000' background-alpha='0.58'
              pad-left='4' pad-right='4' pad-top='1.5' pad-bottom='1.5'
              spacing='2' pref-width='106' pref-height='11' child-align='MiddleCenter'>
    <vertical pref-width='72' child-control-height='true' child-expand-height='false' spacing='0.2'>
      <text text='Public Rooms' font-size='4.4' color='#00E5FF' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />
      <text tags='browser-status' text='Loading public rooms...' font-size='2.8' color='#CCCCCC' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />
    </vertical>
    <button tags='browser-btn-refresh' text='Refresh' pref-width='24' pref-height='7.5' font-size='3.2' />
  </horizontal>

  <vertical tags='browser-scroll-box' bg='round-rect-panel' background-color='#000000' background-alpha='0.52'
            pref-width='106' pref-height='56' />
</vertical>
)xml";

constexpr std::string_view kRoomSettingsBsml = R"xml(
<vertical pad='1.5' spacing='1.4' child-control-height='true' child-expand-height='false' child-align='UpperCenter' pref-width='104'>
  <vertical bg='round-rect-panel' background-color='#000000' background-alpha='0.58'
            pad-left='3.5' pad-right='3.5' pad-top='1.5' pad-bottom='1.5'
            spacing='0.3' pref-width='100' child-control-height='true' child-expand-height='false'>
    <text text='Room settings' font-size='4.5' color='#00E5FF' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='rs-hint' text='Host edits apply right away' font-size='2.8' align='Center' color='#CCCCCC' word-wrapping='false' overflow-mode='Ellipsis' />
  </vertical>

  <vertical tags='rs-scroll-box' bg='round-rect-panel' background-color='#000000' background-alpha='0.52'
            pref-width='100' pref-height='50' />

  <horizontal tags='rs-host-actions' spacing='2' child-expand-width='false' child-align='MiddleCenter' pref-height='8'>
    <button tags='rs-btn-reroll' text='New Code' pref-width='30' pref-height='7.5' font-size='3.2' />
    <button tags='rs-btn-cancel' text='Cancel Start' pref-width='34' pref-height='7.5' font-size='3.2' />
  </horizontal>
</vertical>
)xml";

constexpr std::string_view kLobbyCenterBsml = R"xml(
<vertical pad='1.5' spacing='1.4' child-control-height='true' child-expand-height='false' child-align='UpperCenter' pref-width='112'>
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

constexpr std::string_view kPlayerListBsml = R"xml(
<vertical pad='1.5' spacing='1.4' child-control-height='true' child-expand-height='false' child-align='UpperCenter' pref-width='98'>
  <vertical bg='round-rect-panel' background-color='#000000' background-alpha='0.58'
            pad-left='3.5' pad-right='3.5' pad-top='1.5' pad-bottom='1.5'
            spacing='0.3' pref-width='94' child-control-height='true' child-expand-height='false'>
    <text tags='players-header' text='Players (0/10)' font-size='4.4' color='#00E5FF' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
    <text tags='players-sub' text='Waiting in lobby' font-size='2.6' color='#CCCCCC' align='Center' word-wrapping='false' overflow-mode='Ellipsis' />
  </vertical>

  <vertical tags='players-scroll-box' bg='round-rect-panel' background-color='#000000' background-alpha='0.52'
            pref-width='94' pref-height='56' />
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
            xml << "<horizontal tags='p-card' bg='round-rect-panel' background-color='#000000' background-alpha='0.48' "
                << "pad-left='2.5' pad-right='2.5' pad-top='1' pad-bottom='1' spacing='1.5' "
                << "pref-width='84' pref-height='9.5' child-align='MiddleLeft'>"
                << "<vertical pref-width='" << (showHostBtns ? "46" : "76")
                << "' child-control-height='true' child-expand-height='false' spacing='0.2'>"
                << "<text text='" << displayName << "' color='" << nameColor
                << "' font-size='3.3' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />"
                << "<text text='" << statusText << "  ·  " << pingStr << "' color='" << statusColor
                << "' font-size='2.6' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />"
                << "</vertical>";
            if (showHostBtns) {
                xml << "<button tags='p-host' text='Host' pref-width='15' pref-height='6.8' font-size='2.6' />"
                    << "<button tags='p-kick' text='Kick' pref-width='15' pref-height='6.8' font-size='2.6' />";
            }
            xml << "</horizontal>";

            auto cardParser = parseBsml(xml.str(), gPlayersListHost.ptr(), nullptr, 0.45f);
            if (cardParser) {
                if (auto* cardGo = findTagged(cardParser, "p-card")) {
                    fixSettingRow(cardGo->get_transform().ptr(), gPlayersListHost.ptr(), 9.5f, 84.0f);
                }
                if (showHostBtns) {
                    int32_t pid = p.info.playerId;
                    bindButton(cardParser, "p-host", [pid]() {
                        MultiplayerBridge::instance().transferHost(pid);
                    });
                    bindButton(cardParser, "p-kick", [pid]() {
                        MultiplayerBridge::instance().kickPlayer(pid);
                    });
                }
            }
        }
    } catch (const std::exception& e) {
        UiLog.error("rebuildPlayerCards exception: {}", e.what());
    } catch (...) {
    }
}

}  // namespace

void resetMultiplayerViewsHandles() noexcept {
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
    gPlayersListHost = nullptr;
    gLastPlayersSignature.clear();
}

}  // namespace xc::quest::ui

// ============================================================================
// XcServerBrowserViewController
// ============================================================================

void XCQuestUI::XcServerBrowserViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation) {
            auto parser = parseBsml(kServerBrowserBsml, this->get_transform(), nullptr, 0.56f);
            gBrowserStatusText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "browser-status");
            if (auto* scrollBox = findTagged(parser, "browser-scroll-box")) {
                gBrowserListHost = createBoundedScrollContent(scrollBox->get_transform().ptr(), 96.0f, 1.4f);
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
                        xml << "<horizontal tags='rm-card' bg='round-rect-panel' background-color='#000000' background-alpha='0.48' "
                            << "pad-left='3' pad-right='3' pad-top='1.2' pad-bottom='1.2' spacing='2' "
                            << "pref-width='94' pref-height='11' child-align='MiddleLeft'>"
                            << "<vertical pref-width='68' child-control-height='true' child-expand-height='false' spacing='0.2'>"
                            << "<text text='[" << code << "] " << host << " (" << r.playerCount << "/" << r.maxPlayers
                            << ")' color='#00E5FF' font-size='3.4' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />"
                            << "<text text='" << phase << "  ·  " << song
                            << "' color='#CCCCCC' font-size='2.6' align='Left' word-wrapping='false' overflow-mode='Ellipsis' />"
                            << "</vertical>"
                            << "<action-button tags='rm-join' text='Join' pref-width='18' pref-height='7.2' font-size='3.0' />"
                            << "</horizontal>";

                        auto cardParser = parseBsml(xml.str(), gBrowserListHost.ptr(), nullptr, 0.45f);
                        if (cardParser) {
                            if (auto* cardGo = findTagged(cardParser, "rm-card")) {
                                fixSettingRow(cardGo->get_transform().ptr(), gBrowserListHost.ptr(), 11.0f, 94.0f);
                            }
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
            auto parser = parseBsml(kPlayerListBsml, this->get_transform(), nullptr, 0.56f);
            gPlayersHeaderText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "players-header");
            gPlayersSubText = findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "players-sub");
            if (auto* scrollBox = findTagged(parser, "players-scroll-box")) {
                gPlayersListHost = createBoundedScrollContent(scrollBox->get_transform().ptr(), 86.0f, 1.2f);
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
