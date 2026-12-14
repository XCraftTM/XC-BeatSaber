#include "quest/ui/xc_views.hpp"

#include <algorithm>
#include <array>
#include <chrono>
#include <cmath>
#include <cstdio>
#include <exception>
#include <iomanip>
#include <memory>
#include <sstream>
#include <string>
#include <string_view>
#include <vector>

#include "GlobalNamespace/BeatmapBasicData.hpp"
#include "GlobalNamespace/BeatmapDifficulty.hpp"
#include "GlobalNamespace/BeatmapLevel.hpp"
#include "GlobalNamespace/IPreviewMediaData.hpp"
#include "HMUI/CurvedTextMeshPro.hpp"
#include "HMUI/ImageView.hpp"
#include "System/Threading/Tasks/Task_1.hpp"
#include "TMPro/TextAlignmentOptions.hpp"
#include "UnityEngine/Color.hpp"
#include "UnityEngine/GUIUtility.hpp"
#include "UnityEngine/Sprite.hpp"
#include "UnityEngine/TextAnchor.hpp"
#include "UnityEngine/UI/Image.hpp"
#include "quest/bs_compat.hpp"
#include "bsml/shared/BSML/MainThreadScheduler.hpp"

#include "quest/multiplayer_bridge.hpp"
#include "quest/server_health.hpp"
#include "quest/ui/bsml_helpers.hpp"
#include "quest/ui/xc_ui_kit.hpp"
#include "quest/voice_bridge.hpp"
#include "xc/core/runtime.hpp"

DEFINE_TYPE(XCQuestUI, XcServerBrowserViewController);
DEFINE_TYPE(XCQuestUI, XcRoomSettingsViewController);
DEFINE_TYPE(XCQuestUI, XcLobbyCenterViewController);
DEFINE_TYPE(XCQuestUI, XcPlayerListViewController);
DEFINE_TYPE(XCQuestUI, XcResultsViewController);

namespace xc::quest::ui {
namespace {

// ============================================================================
// Formatting & Icon Helpers
// ============================================================================

const char* difficultyName(xc::protocol::Difficulty d) noexcept {
    switch (d) {
        case xc::protocol::Difficulty::Easy: return "Easy";
        case xc::protocol::Difficulty::Normal: return "Normal";
        case xc::protocol::Difficulty::Hard: return "Hard";
        case xc::protocol::Difficulty::Expert: return "Expert";
        case xc::protocol::Difficulty::ExpertPlus: return "Expert+";
        default: return "Expert";
    }
}

const char* difficultyShort(xc::protocol::Difficulty d) noexcept {
    switch (d) {
        case xc::protocol::Difficulty::Easy: return "E";
        case xc::protocol::Difficulty::Normal: return "N";
        case xc::protocol::Difficulty::Hard: return "H";
        case xc::protocol::Difficulty::Expert: return "Ex";
        case xc::protocol::Difficulty::ExpertPlus: return "Ex+";
        default: return "Ex";
    }
}

XcIconId platformIcon(xc::protocol::Platform p) noexcept {
    switch (p) {
        case xc::protocol::Platform::Oculus: return XcIconId::Meta;
        case xc::protocol::Platform::Steam: return XcIconId::Steam;
        default: return XcIconId::Gamepad;
    }
}

const char* platformLabel(xc::protocol::Platform p) noexcept {
    switch (p) {
        case xc::protocol::Platform::Oculus: return "Meta Quest";
        case xc::protocol::Platform::Steam: return "Steam / PCVR";
        default: return "PC / Gamepad";
    }
}

std::string formatDuration(int sec) {
    if (sec <= 0) return "--:--";
    int m = sec / 60;
    int s = sec % 60;
    char buf[16];
    std::snprintf(buf, sizeof(buf), "%d:%02d", m, s);
    return buf;
}

std::string formatModifiersShort(xc::protocol::ModifierFlags flags, xc::protocol::SongSpeed speed) {
    using MF = xc::protocol::ModifierFlags;
    auto has = [flags](MF bit) {
        return (static_cast<uint32_t>(flags) & static_cast<uint32_t>(bit)) != 0;
    };
    std::vector<const char*> parts;
    if (has(MF::NoFail)) parts.push_back("NF");
    if (has(MF::InstaFail)) parts.push_back("IF");
    if (has(MF::BatteryEnergy)) parts.push_back("BE");
    if (has(MF::NoBombs)) parts.push_back("NB");
    if (has(MF::NoWalls)) parts.push_back("NW");
    if (has(MF::NoArrows)) parts.push_back("NA");
    if (has(MF::GhostNotes)) parts.push_back("GN");
    if (has(MF::DisappearingArrows)) parts.push_back("DA");
    if (has(MF::SmallNotes)) parts.push_back("SN");
    if (has(MF::ProMode)) parts.push_back("PM");
    if (has(MF::StrictAngles)) parts.push_back("SA");
    if (has(MF::ZenMode)) parts.push_back("ZM");
    if (speed == xc::protocol::SongSpeed::Slower) parts.push_back("SS");
    else if (speed == xc::protocol::SongSpeed::Faster) parts.push_back("FS");
    else if (speed == xc::protocol::SongSpeed::SuperFast) parts.push_back("SF");
    if (parts.empty()) return "None";
    std::string out;
    for (size_t i = 0; i < parts.size(); ++i) {
        if (i > 0) out += " ";
        out += parts[i];
    }
    return out;
}

std::vector<std::pair<XcIconId, const char*>> collectModifierIcons(xc::protocol::ModifierFlags flags,
                                                                   xc::protocol::SongSpeed speed) {
    using MF = xc::protocol::ModifierFlags;
    auto has = [flags](MF bit) {
        return (static_cast<uint32_t>(flags) & static_cast<uint32_t>(bit)) != 0;
    };
    std::vector<std::pair<XcIconId, const char*>> out;
    if (has(MF::NoFail)) out.emplace_back(XcIconId::ModNoFail, "No Fail");
    if (has(MF::InstaFail)) out.emplace_back(XcIconId::ModOneLife, "1 Life");
    if (has(MF::BatteryEnergy)) out.emplace_back(XcIconId::ModFourLives, "4 Lives");
    if (has(MF::NoBombs)) out.emplace_back(XcIconId::ModNoBombs, "No Bombs");
    if (has(MF::NoWalls)) out.emplace_back(XcIconId::ModNoWalls, "No Walls");
    if (has(MF::NoArrows)) out.emplace_back(XcIconId::ModNoArrows, "No Arrows");
    if (has(MF::GhostNotes)) out.emplace_back(XcIconId::ModGhostNotes, "Ghost Notes");
    if (has(MF::DisappearingArrows)) out.emplace_back(XcIconId::ModDisappearingArrows, "Disappearing Arrows");
    if (has(MF::SmallNotes)) out.emplace_back(XcIconId::ModSmallNotes, "Small Notes");
    if (has(MF::ProMode)) out.emplace_back(XcIconId::ModProMode, "Pro Mode");
    if (has(MF::StrictAngles)) out.emplace_back(XcIconId::ModStrictAngles, "Strict Angles");
    if (has(MF::ZenMode)) out.emplace_back(XcIconId::ModZenMode, "Zen Mode");
    if (speed == xc::protocol::SongSpeed::Slower) out.emplace_back(XcIconId::ModSlowerSong, "Slower Song");
    else if (speed == xc::protocol::SongSpeed::Faster) out.emplace_back(XcIconId::ModFasterSong, "Faster Song");
    else if (speed == xc::protocol::SongSpeed::SuperFast) out.emplace_back(XcIconId::ModSuperFastSong, "Super Fast");
    return out;
}

std::string joinCsv(const std::vector<std::string>& items) {
    std::string out;
    for (size_t i = 0; i < items.size(); ++i) {
        if (i > 0) out += ", ";
        out += items[i];
    }
    return out;
}

std::vector<std::string> splitCsv(const std::string& raw) {
    std::vector<std::string> out;
    std::string cur;
    for (char c : raw) {
        if (c == ',' || c == ';') {
            auto b = cur.find_first_not_of(" \t\r\n");
            auto e = cur.find_last_not_of(" \t\r\n");
            if (b != std::string::npos) out.push_back(cur.substr(b, e - b + 1));
            cur.clear();
        } else {
            cur.push_back(c);
        }
    }
    auto b = cur.find_first_not_of(" \t\r\n");
    auto e = cur.find_last_not_of(" \t\r\n");
    if (b != std::string::npos) out.push_back(cur.substr(b, e - b + 1));
    return out;
}

int arenaLayoutToIdx(xc::protocol::PlayerLayout l) noexcept {
    switch (l) {
        case xc::protocol::PlayerLayout::Lanes: return 1;
        case xc::protocol::PlayerLayout::Gallery: return 2;
        case xc::protocol::PlayerLayout::Front:
        default: return 0;
    }
}

xc::protocol::PlayerLayout idxToArenaLayout(int idx) noexcept {
    if (idx == 1) return xc::protocol::PlayerLayout::Lanes;
    if (idx == 2) return xc::protocol::PlayerLayout::Gallery;
    return xc::protocol::PlayerLayout::Front;
}

// ============================================================================
// 1. Server Browser State (Glassy XcTable + 5s Auto-Refresh)
// ============================================================================

SafePtrUnity<XCQuestUI::XcServerBrowserViewController> gBrowserVc;
SafePtrUnity<UnityEngine::RectTransform> gBrowserRoot;
std::shared_ptr<XcServerHealthStripHandle> gBrowserHealth;
std::shared_ptr<XcBadgeHandle> gBrowserCountBadge;
SafePtrUnity<HMUI::CurvedTextMeshPro> gBrowserStatusText;
std::shared_ptr<XcTableHandle> gBrowserTable;
uint64_t gBrowserReqGen = 0;
bool gBrowserLoading = false;
std::string gBrowserSignature;
std::chrono::steady_clock::time_point gBrowserLastFetch{};

std::string formatDiffMaskLabel(xc::protocol::DifficultyMask mask) {
    using xc::protocol::DifficultyMask;
    switch (mask) {
        case DifficultyMask::Easy: return "Easy";
        case DifficultyMask::Normal: return "Normal";
        case DifficultyMask::Hard: return "Hard";
        case DifficultyMask::Expert: return "Expert";
        case DifficultyMask::ExpertPlus: return "Expert+";
        default: return "All";
    }
}

void renderBrowserRooms(const std::vector<xc::multiplayer::PublicRoomInfo>& rooms, const std::string& err) noexcept {
    if (!gBrowserTable) return;

    std::ostringstream sig;
    sig << err << "|";
    for (const auto& r : rooms) {
        sig << r.code << ":" << r.name << ":" << r.phase << ":" << r.playerCount << "/" << r.maxPlayers
            << ":" << (r.isQuickPlay ? 1 : 0) << ":" << static_cast<int>(r.difficulties) << ":" << r.songName << "|";
    }
    if (sig.str() == gBrowserSignature) return;
    gBrowserSignature = sig.str();

    gBrowserTable->clearRows();
    if (!err.empty()) {
        gBrowserTable->setEmptyMessage("Could not load public rooms: " + err);
        if (gBrowserCountBadge) gBrowserCountBadge->set("OFFLINE", XcBadgeVariant::Danger);
        if (gBrowserStatusText.isAlive()) {
            gBrowserStatusText->set_text(StringW("Connection failed - press Refresh to try again."));
        }
        gBrowserTable->finalizeRows(false);
        return;
    }

    if (gBrowserCountBadge) {
        gBrowserCountBadge->set(
            rooms.size() == 1 ? "1 ROOM" : (std::to_string(rooms.size()) + " ROOMS"),
            rooms.empty() ? XcBadgeVariant::Neutral : XcBadgeVariant::Success);
    }
    if (gBrowserStatusText.isAlive()) {
        gBrowserStatusText->set_text(StringW(
            rooms.empty() ? "No open public rooms - tap Create Server."
                          : "Auto-refreshes every 5s - tap Join to enter."));
    }

    if (rooms.empty()) {
        gBrowserTable->setEmptyMessage("No public rooms right now.\nTap Create Server or try Quick Play.");
        gBrowserTable->finalizeRows(false);
        return;
    }

    for (const auto& r : rooms) {
        std::string code = r.code;
        bool full = (r.maxPlayers > 0 && r.playerCount >= r.maxPlayers);
        auto cols = gBrowserTable->addRow(8.2f, [code, full]() {
            if (!full && !code.empty()) {
                MultiplayerBridge::instance().joinRoom(code);
            }
        });
        if (cols.size() < 5) continue;

        // Col 0: Room Name + song/code subtitle
        auto* roomCol = createVStack(cols[0], "RoomCol", 0.1f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, true, false);
        setLayoutSize(roomCol->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 7.2f, 7.2f, 0.0f);
        createText(roomCol, r.name.empty() ? ("Room " + r.code) : r.name,
                   XcTextStyle::Label, TMPro::TextAlignmentOptions::MidlineLeft,
                   [](const XcPalette& p) { return p.textPrimary; }, false, true);
        std::string sub = r.songName.empty() ? ("Code: " + r.code) : (r.songName + " - " + r.code);
        createText(roomCol, sub, XcTextStyle::Caption, TMPro::TextAlignmentOptions::MidlineLeft,
                   [](const XcPalette& p) { return p.textSecondary; }, false, false);

        // Col 1: Mode
        std::string modeLbl = r.isQuickPlay ? ("Quick - " + formatDiffMaskLabel(r.difficulties)) : "Custom";
        createText(cols[1], modeLbl, XcTextStyle::Caption, TMPro::TextAlignmentOptions::MidlineLeft,
                   [](const XcPalette& p) { return p.textSecondary; }, false, false);

        // Col 2: Players
        createText(cols[2], std::to_string(r.playerCount) + " / " + std::to_string(r.maxPlayers),
                   XcTextStyle::Body, TMPro::TextAlignmentOptions::Center,
                   [](const XcPalette& p) { return p.textPrimary; }, false, true);

        // Col 3: Status badge
        bool inLobbyPhase = (r.phase.empty() || r.phase == "Lobby");
        std::string phaseText = full ? "FULL" : (inLobbyPhase ? "LOBBY" : "PLAYING");
        XcBadgeVariant phaseVar = full ? XcBadgeVariant::Warning : (inLobbyPhase ? XcBadgeVariant::Success : XcBadgeVariant::Accent);
        createBadge(cols[3], phaseText, phaseVar, false);

        // Col 4: Join button
        auto joinBtn = createButton(cols[4], full ? "Full" : "Join",
                                    full ? XcButtonVariant::Ghost : XcButtonVariant::Primary,
                                    XcButtonSize::Sm, XcIconId::None,
                                    [code]() { MultiplayerBridge::instance().joinRoom(code); });
        joinBtn->setInteractable(!full);
        setLayoutSize(joinBtn->go.ptr(), 14.5f, 14.5f, 0.0f, 5.6f, 5.6f, 0.0f);
    }
    gBrowserTable->finalizeRows(true);
}

void triggerBrowserFetch() noexcept {
    if (gBrowserLoading) return;
    gBrowserLoading = true;
    gBrowserLastFetch = std::chrono::steady_clock::now();
    uint64_t gen = ++gBrowserReqGen;

    MultiplayerBridge::instance().fetchPublicRoomsAsync(
        [gen](std::vector<xc::multiplayer::PublicRoomInfo> rooms, std::string err) {
            BSML::MainThreadScheduler::Schedule([gen, rooms = std::move(rooms), err = std::move(err)]() {
                if (gen != gBrowserReqGen) return;
                gBrowserLoading = false;
                if (!gBrowserVc.isAlive()) return;
                renderBrowserRooms(rooms, err);
            });
        });
}

// ============================================================================
// 2. Lobby Center State (1:1 PC Glassy Center Screen + Inline Room Settings)
// ============================================================================

SafePtrUnity<UnityEngine::RectTransform> gLobbyRoot;
std::shared_ptr<XcBadgeHandle> gLobbyVisibilityBadge;
std::shared_ptr<XcButtonHandle> gLobbyCodeBtn;
std::shared_ptr<XcButtonHandle> gLobbyEyeBtn;
std::shared_ptr<XcButtonHandle> gLobbyLockBtn;
std::shared_ptr<XcButtonHandle> gLobbyVoiceBtn;
std::shared_ptr<XcButtonHandle> gLobbyRoomSettingsBtn;

std::shared_ptr<XcButtonHandle> gLobbyStartReadyBtn;
std::shared_ptr<XcToggleHandle> gLobbySpectateToggle;
std::shared_ptr<XcButtonHandle> gLobbySearchBtn;
std::shared_ptr<XcButtonHandle> gLobbySelectBtn;

std::shared_ptr<XcChoiceHandle> gLobbyArenaChoice;
std::shared_ptr<XcChoiceHandle> gLobbySongChoice;
std::shared_ptr<XcToggleHandle> gLobbyOwnDiffToggle;
std::shared_ptr<XcToggleHandle> gLobbyOwnModsToggle;
SafePtrUnity<HMUI::CurvedTextMeshPro> gLobbyPlayersPingText;
std::shared_ptr<XcBadgeHandle> gLobbyCharBadge;
SafePtrUnity<HMUI::CurvedTextMeshPro> gRightPlayerCountText;

SafePtrUnity<UnityEngine::GameObject> gLobbySongStageObj;
SafePtrUnity<UnityEngine::GameObject> gLobbySettingsStageObj;
std::shared_ptr<XcScrollAreaHandle> gLobbySettingsScroll;

// Song Info Card widgets
SafePtrUnity<HMUI::ImageView> gLobbyCoverImage;
SafePtrUnity<HMUI::CurvedTextMeshPro> gLobbySongTitle;
SafePtrUnity<HMUI::CurvedTextMeshPro> gLobbySongByline;
SafePtrUnity<UnityEngine::RectTransform> gLobbyStatsRow;
SafePtrUnity<UnityEngine::RectTransform> gLobbyDiffRow;
SafePtrUnity<UnityEngine::GameObject> gLobbyReqWarnObj;
SafePtrUnity<HMUI::CurvedTextMeshPro> gLobbyReqWarnText;
SafePtrUnity<UnityEngine::GameObject> gLobbyDlRowObj;
std::shared_ptr<XcProgressBarHandle> gLobbyDlBar;
SafePtrUnity<HMUI::CurvedTextMeshPro> gLobbyDlLabel;
SafePtrUnity<UnityEngine::GameObject> gLobbySuggestStripObj;
SafePtrUnity<HMUI::CurvedTextMeshPro> gLobbySuggestText;

// Inline Room Settings widgets
std::shared_ptr<XcToggleHandle> gRsPublicToggle;
std::shared_ptr<XcSliderHandle> gRsMaxPlayersSlider;
std::shared_ptr<XcSliderHandle> gRsCountdownSlider;
std::shared_ptr<XcToggleHandle> gRsSkipResultsToggle;
std::shared_ptr<XcSliderHandle> gRsResultsWaitSlider;
std::shared_ptr<XcToggleHandle> gRsScoreSubToggle;
std::shared_ptr<XcToggleHandle> gRsOwnModsToggle;
std::shared_ptr<XcTextInputHandle> gRsBlockedModsInput;
std::shared_ptr<XcButtonHandle> gRsSaveDefaultsBtn;
std::shared_ptr<XcButtonHandle> gRsRerollCodeBtn;

// Footer widgets
SafePtrUnity<HMUI::CurvedTextMeshPro> gLobbyFooterNotice;
std::shared_ptr<XcBadgeHandle> gLobbyRoleBadge;

bool gLobbyCodeVisible = false;
bool gLobbyShowingRoomSettings = false;
bool gLobbySpectateLocal = false;
bool gLobbyUiSyncing = false;
std::string gLobbyLastCode;
std::string gLoadedCoverLevelId;
bool gLoadedCoverHasArt = false;
std::string gLobbyLastDiffSig;
std::string gLobbyLastStatsSig;

void loadCoverSpriteAsync(const std::string& levelId) noexcept {
    try {
        if (levelId.empty()) {
            gLoadedCoverLevelId.clear();
            gLoadedCoverHasArt = false;
            if (gLobbyCoverImage.isAlive()) {
                gLobbyCoverImage->set_sprite(XcAssets::filledRect(XcRadius::Sm));
                gLobbyCoverImage->set_color(XcTheme::current().controlBg);
            }
            return;
        }
        if (levelId == gLoadedCoverLevelId && gLoadedCoverHasArt) return;
        const bool sameLevelPending = (levelId == gLoadedCoverLevelId);
        gLoadedCoverLevelId = levelId;
        gLoadedCoverHasArt = false;

        if (auto preview = MultiplayerBridge::instance().cachedPreview(levelId);
            preview.has_value() && preview->coverSprite != nullptr) {
            if (gLobbyCoverImage.isAlive()) {
                gLobbyCoverImage->set_sprite(preview->coverSprite);
                gLobbyCoverImage->set_color(UnityEngine::Color(1, 1, 1, 1));
                gLoadedCoverHasArt = true;
            }
            return;
        }

        auto* level = MultiplayerBridge::instance().findLevel(levelId);
        if (!level || !level->previewMediaData) {
            if (!sameLevelPending) {
                MultiplayerBridge::instance().requestBeatSaverPreviewForLevel(levelId);
            }
            if (gLobbyCoverImage.isAlive()) {
                gLobbyCoverImage->set_sprite(XcAssets::filledRect(XcRadius::Sm));
                gLobbyCoverImage->set_color(XcTheme::current().controlBg);
            }
            return;
        }

        auto* task = level->previewMediaData->GetCoverSpriteAsync();
        if (!task) return;
        gLoadedCoverHasArt = true;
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
                    if (!t->get_IsFaulted() && !t->get_IsCanceled()) {
                        auto sp = t->get_Result();
                        if (sp) {
                            gLobbyCoverImage->set_sprite(sp.ptr());
                            gLobbyCoverImage->set_color(UnityEngine::Color(1, 1, 1, 1));
                        }
                    }
                } catch (...) {
                }
            });
    } catch (...) {
    }
}

void rebuildSongStatsRow(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    if (!gLobbyStatsRow.isAlive()) return;
    if (!snap.selection.has_value()) {
        if (!gLobbyLastStatsSig.empty()) {
            gLobbyLastStatsSig.clear();
            clearChildren(gLobbyStatsRow.ptr());
        }
        return;
    }

    const auto& sel = *snap.selection;
    float bpm = 0.0f;
    int durationSec = 0;
    float njs = 0.0f;
    int notes = -1;
    int bombs = -1;
    int walls = -1;
    float nps = -1.0f;

    auto* localLvl = MultiplayerBridge::instance().findLevel(sel.level.levelId);
    GlobalNamespace::BeatmapBasicData* basic = nullptr;
    if (localLvl) {
        bpm = localLvl->beatsPerMinute;
        durationSec = static_cast<int>(std::lround(localLvl->songDuration));
        auto bd = static_cast<GlobalNamespace::BeatmapDifficulty>(static_cast<int>(sel.level.difficulty));
#ifdef XC_BS_1_45_3
        basic = localLvl->GetDifficultyBeatmapData(
            GlobalNamespace::GameplayType::BeatSaber,
            findBeatmapCharacteristicEnum(sel.level.characteristic),
            bd);
#else
        auto* chSo = findBeatmapCharacteristic(sel.level.characteristic);
        basic = chSo ? localLvl->GetDifficultyBeatmapData(chSo, bd) : nullptr;
#endif
        if (basic) {
            if (basic->noteJumpMovementSpeed > 0.0f) njs = basic->noteJumpMovementSpeed;
            if (basic->notesCount > 0 || basic->bombsCount > 0 || basic->obstaclesCount > 0) {
                notes = basic->notesCount;
                bombs = basic->bombsCount;
                walls = basic->obstaclesCount;
                if (durationSec > 0 && notes >= 0) {
                    nps = static_cast<float>(notes) / static_cast<float>(durationSec);
                }
            }
        }
    }

    // SongCore on Quest leaves custom-level BeatmapBasicData note/bomb/wall counts at 0 until played;
    // fall back to BeatSaver preview metadata whenever local counts are missing (1:1 PC SongCard parity).
    if (notes < 0) {
        MultiplayerBridge::instance().requestBeatSaverPreviewForLevel(sel.level.levelId);
        if (auto preview = MultiplayerBridge::instance().cachedPreview(sel.level.levelId)) {
            if (bpm <= 0.5f) bpm = preview->bpm;
            if (durationSec <= 0) durationSec = preview->durationSec;
            for (const auto& d : preview->diffs) {
                if (d.characteristic == sel.level.characteristic && d.difficulty == sel.level.difficulty) {
                    if (njs <= 0.0f && d.njs > 0.0f) njs = d.njs;
                    notes = d.notes;
                    bombs = d.bombs;
                    walls = d.obstacles;
                    nps = d.nps;
                    break;
                }
            }
        }
    }

    char sigBuf[160];
    std::snprintf(sigBuf, sizeof(sigBuf), "%s|%d|%.1f|%d|%.1f|%d|%d|%d|%.2f",
                  sel.level.levelId.c_str(), static_cast<int>(sel.level.difficulty),
                  bpm, durationSec, njs, notes, bombs, walls, nps);
    if (gLobbyLastStatsSig == sigBuf) return;
    gLobbyLastStatsSig = sigBuf;

    clearChildren(gLobbyStatsRow.ptr());
    auto addChip = [&](XcIconId icon, const std::string& val, const std::string& tip) {
        auto* chip = createHStack(gLobbyStatsRow.ptr(), "StatChip", 0.9f, 1, 0,
                                  UnityEngine::TextAnchor::MiddleLeft, false, false);
        setLayoutSize(chip->get_gameObject().ptr(), -1.0f, -1.0f, 0.0f, 4.4f, 4.4f, 0.0f);
        createIcon(chip, icon, 2.7f, [](const XcPalette& p) { return p.accentSecondary; });
        createText(chip, val, XcTextStyle::Caption, TMPro::TextAlignmentOptions::MidlineLeft,
                   [](const XcPalette& p) { return p.textSecondary; }, false, true);
        setTooltip(chip->get_gameObject().ptr(), tip);
    };

    addChip(XcIconId::StatDuration, formatDuration(durationSec), "Song Length");
    if (bpm > 0.5f) {
        addChip(XcIconId::StatBpm, std::to_string(static_cast<int>(std::lround(bpm))), "Beats Per Minute (BPM)");
    }
    if (njs > 0.0f) {
        char buf[16];
        std::snprintf(buf, sizeof(buf), "%.0f", njs);
        addChip(XcIconId::StatNjs, buf, "Note Jump Speed (NJS)");
    }
    if (nps >= 0.0f) {
        char buf[16];
        std::snprintf(buf, sizeof(buf), "%.1f", nps);
        addChip(XcIconId::StatNps, buf, "Notes Per Second (NPS)");
    }
    if (notes >= 0) addChip(XcIconId::StatNotes, std::to_string(notes), "Total Notes");
    if (bombs >= 0) addChip(XcIconId::StatBombs, std::to_string(bombs), "Bombs");
    if (walls >= 0) addChip(XcIconId::StatObstacles, std::to_string(walls), "Obstacles / Walls");
}

void rebuildDifficultyBar(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    if (!gLobbyDiffRow.isAlive()) return;
    if (!snap.selection.has_value()) {
        if (!gLobbyLastDiffSig.empty()) {
            gLobbyLastDiffSig.clear();
            clearChildren(gLobbyDiffRow.ptr());
        }
        return;
    }

    const auto& sel = *snap.selection;
    auto diffs = MultiplayerBridge::instance().availableDifficulties(sel.level.levelId, sel.level.characteristic);
    if (diffs.empty()) {
        diffs = {sel.level.difficulty};
    }

    xc::protocol::Difficulty activeDiff = sel.level.difficulty;
    if (!snap.isHost() && snap.settings.perPlayerDifficulty) {
        if (auto it = snap.playerOptions.find(snap.localPlayerId);
            it != snap.playerOptions.end() && it->second.hasDifficulty) {
            activeDiff = it->second.difficulty;
        }
    }

    const bool canPickDiff =
        (snap.phase == xc::protocol::RoomPhase::Lobby && snap.startStage == xc::protocol::StartStage::None) &&
        (snap.isHost() || snap.settings.perPlayerDifficulty);

    std::ostringstream sig;
    sig << sel.level.levelId << "|" << static_cast<int>(activeDiff) << "|" << (canPickDiff ? 1 : 0) << "|";
    for (auto d : diffs) sig << static_cast<int>(d) << ",";
    if (gLobbyLastDiffSig == sig.str()) return;
    gLobbyLastDiffSig = sig.str();

    clearChildren(gLobbyDiffRow.ptr());
    static constexpr std::array<xc::protocol::Difficulty, 5> kAllDiffs = {
        xc::protocol::Difficulty::Easy,
        xc::protocol::Difficulty::Normal,
        xc::protocol::Difficulty::Hard,
        xc::protocol::Difficulty::Expert,
        xc::protocol::Difficulty::ExpertPlus,
    };
    for (auto d : kAllDiffs) {
        bool avail = (std::find(diffs.begin(), diffs.end(), d) != diffs.end());
        bool selected = (d == activeDiff);
        auto variant = selected ? XcButtonVariant::Primary
                                : (avail ? XcButtonVariant::Secondary : XcButtonVariant::Ghost);
        auto btn = createButton(gLobbyDiffRow.ptr(), difficultyName(d),
                                variant,
                                XcButtonSize::Sm, XcIconId::None,
                                [d]() {
                                    auto cur = MultiplayerBridge::instance().roomSnapshot();
                                    if (!cur.inRoom || !cur.selection.has_value()) return;
                                    if (cur.isHost()) {
                                        auto updated = *cur.selection;
                                        updated.level.difficulty = d;
                                        MultiplayerBridge::instance().selectLevel(updated);
                                    } else if (cur.settings.perPlayerDifficulty) {
                                        xc::protocol::PlayerOptions opts;
                                        if (auto it = cur.playerOptions.find(cur.localPlayerId);
                                            it != cur.playerOptions.end()) {
                                            opts = it->second;
                                        }
                                        opts.hasDifficulty = true;
                                        opts.difficulty = d;
                                        MultiplayerBridge::instance().setPlayerOptions(opts);
                                    }
                                });
        btn->setInteractable(avail && canPickDiff);
        setLayoutSize(btn->go.ptr(), 0.0f, -1.0f, 1.0f, 5.4f, 5.4f, 0.0f);
    }
}

void applyRoomSettingsStageVisibility() noexcept {
    if (gLobbySongStageObj.isAlive()) gLobbySongStageObj->SetActive(!gLobbyShowingRoomSettings);
    if (gLobbySettingsStageObj.isAlive()) gLobbySettingsStageObj->SetActive(gLobbyShowingRoomSettings);
    if (gLobbyRoomSettingsBtn) {
        gLobbyRoomSettingsBtn->setVariant(gLobbyShowingRoomSettings ? XcButtonVariant::Primary : XcButtonVariant::Secondary);
    }
    if (gLobbyShowingRoomSettings && gLobbySettingsScroll) {
        gLobbySettingsScroll->refreshLayout();
    }
}

// ============================================================================
// 3. Player List (Right Screen: 3-Col Table + Player Modal + Last Results)
// ============================================================================

SafePtrUnity<UnityEngine::RectTransform> gPlayerListRoot;
std::shared_ptr<XcSegmentedTabsHandle> gRightTabs;
std::shared_ptr<XcButtonHandle> gRightGlobalBoardBtn;
std::shared_ptr<XcTableHandle> gPlayersTable;
SafePtrUnity<UnityEngine::GameObject> gResultsPanelObj;
std::shared_ptr<XcTableHandle> gLastResultsTable;
int gRightTabIdx = 0;
std::string gPlayersLastSig;
std::string gLastResultsSig;

void openPlayerModal(const xc::multiplayer::RoomSnapshot& snap, const xc::protocol::RoomPlayer& target) noexcept {
    if (!gPlayerListRoot.isAlive()) return;
    bool isSelf = (target.info.playerId == snap.localPlayerId);
    bool isHost = snap.isHost();
    int32_t targetId = target.info.playerId;
    std::string targetUserId = target.info.userId;

    auto modal = createModal(gPlayerListRoot.ptr(),
                             target.info.name.empty() ? ("Player " + std::to_string(targetId)) : target.info.name,
                             78.0f, platformIcon(target.info.platform), true);
    if (!modal || !modal->body.isAlive()) return;

    // Platform + Ping + Role meta strip
    auto* meta = createHStack(modal->body.ptr(), "PlayerMeta", 1.6f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
    setLayoutSize(meta->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 5.0f, 5.0f, 0.0f);
    createBadge(meta, platformLabel(target.info.platform), XcBadgeVariant::Info, false);
    if (targetId == snap.hostPlayerId) {
        createBadge(meta, "HOST", XcBadgeVariant::Warning, false);
    }
    if (auto pit = snap.playerPingsMs.find(targetId); pit != snap.playerPingsMs.end()) {
        int ms = static_cast<int>(pit->second);
        createBadge(meta, std::to_string(ms) + " ms",
                    ms < 60 ? XcBadgeVariant::Success : (ms < 120 ? XcBadgeVariant::Warning : XcBadgeVariant::Danger), true);
    }

    // Pick / Use Suggested Map (if player suggested one)
    if (auto sit = snap.suggestions.find(targetId); sit != snap.suggestions.end() && sit->second.level.has_value()) {
        auto sug = sit->second;
        auto sugCard = createCard(modal->body.ptr(), XcCardVariant::Outlined, XcRadius::Sm, 3, 2, 1.2f, "SugCard");
        createText(sugCard.rect.ptr(), "Suggested map: " + (sug.level->songName.empty() ? sug.level->level.levelId : sug.level->songName),
                   XcTextStyle::Body, TMPro::TextAlignmentOptions::MidlineLeft,
                   [](const XcPalette& p) { return p.textPrimary; }, true, true);
        if (isHost) {
            std::weak_ptr<XcModalHandle> weak(modal);
            auto pickBtn = createButton(sugCard.rect.ptr(), "Pick This Song", XcButtonVariant::Primary, XcButtonSize::Sm,
                                        XcIconId::Check, [sug, weak]() {
                                            if (sug.level.has_value()) {
                                                xc::protocol::LevelSelection sel = *sug.level;
                                                if (sug.hasModifiers) {
                                                    sel.modifiers = sug.modifiers;
                                                    sel.songSpeed = sug.songSpeed;
                                                }
                                                MultiplayerBridge::instance().selectLevel(sel);
                                            }
                                            if (auto ptr = weak.lock()) ptr->close();
                                        });
            setLayoutSize(pickBtn->go.ptr(), 0.0f, -1.0f, 1.0f, 6.2f, 6.2f, 0.0f);
        }
    }

    // Per-player Voice Volume & Mute (for other players)
    if (!isSelf && !targetUserId.empty()) {
        float curVol = VoiceBridge::instance().getUserVolume(targetUserId);
        auto* volSlot = createSettingRow(modal->body.ptr(), "Voice Volume", "Adjust this player's voice loudness.");
        auto volSlider = createSlider(volSlot, 0.0f, 2.0f, 0.1f, curVol,
                                      [](float v) { return std::to_string(static_cast<int>(std::lround(v * 100.0f))) + "%"; },
                                      [targetUserId](float v) {
                                          VoiceBridge::instance().setUserVolume(targetUserId, v);
                                      });
        auto* muteSlot = createSettingRow(modal->body.ptr(), "Mute Player", "Silence this player locally.");
        createToggle(muteSlot, curVol <= 0.001f, [targetUserId, volSlider](bool muted) {
            float nv = muted ? 0.0f : 1.0f;
            VoiceBridge::instance().setUserVolume(targetUserId, nv);
            if (volSlider) volSlider->setValue(nv, false);
        });
    }

    // Host moderation actions (only for Host viewing another player)
    if (isHost && !isSelf) {
        createDivider(modal->body.ptr(), 0.35f);
        auto* modRow = createHStack(modal->body.ptr(), "HostModActions", 1.8f, 0, 0,
                                    UnityEngine::TextAnchor::MiddleCenter, false, false);
        setLayoutSize(modRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 7.2f, 7.2f, 0.0f);
        std::weak_ptr<XcModalHandle> weak(modal);

        auto hostBtn = createButton(modRow, "Make Host", XcButtonVariant::Secondary, XcButtonSize::Md, XcIconId::Crown,
                                    [targetId, weak]() {
                                        MultiplayerBridge::instance().transferHost(targetId);
                                        if (auto ptr = weak.lock()) ptr->close();
                                    });
        setLayoutSize(hostBtn->go.ptr(), 0.0f, -1.0f, 1.0f, 7.0f, 7.0f, 0.0f);

        auto kickBtn = createButton(modRow, "Kick", XcButtonVariant::Danger, XcButtonSize::Md, XcIconId::Close,
                                    [targetId, weak]() {
                                        MultiplayerBridge::instance().kickPlayer(targetId);
                                        if (auto ptr = weak.lock()) ptr->close();
                                    });
        setLayoutSize(kickBtn->go.ptr(), 0.0f, -1.0f, 1.0f, 7.0f, 7.0f, 0.0f);

        auto banBtn = createButton(modRow, "Ban", XcButtonVariant::Danger, XcButtonSize::Md, XcIconId::Shield,
                                   [targetId, weak]() {
                                       MultiplayerBridge::instance().banPlayer(targetId);
                                       if (auto ptr = weak.lock()) ptr->close();
                                   });
        setLayoutSize(banBtn->go.ptr(), 0.0f, -1.0f, 1.0f, 7.0f, 7.0f, 0.0f);
    }

    createSpacer(modal->footer.ptr(), 1.0f, 0.0f);
    std::weak_ptr<XcModalHandle> weak(modal);
    auto closeBtn = createButton(modal->footer.ptr(), "Close", XcButtonVariant::Primary, XcButtonSize::Md, XcIconId::Check,
                                 [weak]() {
                                     if (auto ptr = weak.lock()) ptr->close();
                                 });
    setLayoutSize(closeBtn->go.ptr(), 22.0f, 22.0f, 0.0f, 7.2f, 7.2f, 0.0f);
}

void applyRightTabVisibility() noexcept {
    if (gPlayersTable && gPlayersTable->go.isAlive()) {
        gPlayersTable->go->SetActive(gRightTabIdx == 0);
    }
    if (gResultsPanelObj.isAlive()) {
        gResultsPanelObj->SetActive(gRightTabIdx == 1);
    }
}

// ============================================================================
// 4. Fallback Results ViewController State
// ============================================================================

SafePtrUnity<UnityEngine::RectTransform> gFallbackResultsRoot;
std::shared_ptr<XcTableHandle> gFallbackResultsTable;
SafePtrUnity<HMUI::CurvedTextMeshPro> gFallbackResultsSongText;

}  // namespace

void showLobbyLeaveConfirmModal() noexcept {
    if (!gLobbyRoot.isAlive()) {
        MultiplayerBridge::instance().leaveRoom();
        navigateTo(XcPage::MpHome);
        return;
    }
    showConfirmDialog(
        gLobbyRoot.ptr(),
        "Leave Room",
        "Are you sure you want to disconnect from this multiplayer lobby?",
        "Leave Room",
        []() {
            MultiplayerBridge::instance().leaveRoom();
            navigateTo(XcPage::MpHome);
        },
        true,
        "Stay");
}

void tickServerBrowserAutoRefresh() noexcept {
    if (!gBrowserVc.isAlive() || !gBrowserVc->get_isActiveAndEnabled()) return;
    auto now = std::chrono::steady_clock::now();
    if (now - gBrowserLastFetch >= std::chrono::seconds(5)) {
        triggerBrowserFetch();
    }
}

void resetMultiplayerViewsHandles() noexcept {
    gBrowserVc = nullptr;
    gBrowserRoot = nullptr;
    if (gBrowserHealth) gBrowserHealth->unbindLive();
    gBrowserHealth.reset();
    gBrowserCountBadge.reset();
    gBrowserStatusText = nullptr;
    gBrowserTable.reset();
    gBrowserLoading = false;
    gBrowserSignature.clear();

    gLobbyRoot = nullptr;
    gLobbyVisibilityBadge.reset();
    gLobbyCodeBtn.reset();
    gLobbyEyeBtn.reset();
    gLobbyLockBtn.reset();
    gLobbyVoiceBtn.reset();
    gLobbyRoomSettingsBtn.reset();
    gLobbyStartReadyBtn.reset();
    gLobbySpectateToggle.reset();
    gLobbySearchBtn.reset();
    gLobbySelectBtn.reset();
    gLobbyArenaChoice.reset();
    gLobbySongChoice.reset();
    gLobbyOwnDiffToggle.reset();
    gLobbyOwnModsToggle.reset();
    gLobbyPlayersPingText = nullptr;
    gLobbyCharBadge.reset();
    gRightPlayerCountText = nullptr;
    gLobbySongStageObj = nullptr;
    gLobbySettingsStageObj = nullptr;
    gLobbySettingsScroll.reset();
    gLobbyCoverImage = nullptr;
    gLobbySongTitle = nullptr;
    gLobbySongByline = nullptr;
    gLobbyStatsRow = nullptr;
    gLobbyDiffRow = nullptr;
    gLobbyReqWarnObj = nullptr;
    gLobbyReqWarnText = nullptr;
    gLobbyDlRowObj = nullptr;
    gLobbyDlBar.reset();
    gLobbyDlLabel = nullptr;
    gLobbySuggestStripObj = nullptr;
    gLobbySuggestText = nullptr;
    gRsPublicToggle.reset();
    gRsMaxPlayersSlider.reset();
    gRsCountdownSlider.reset();
    gRsSkipResultsToggle.reset();
    gRsResultsWaitSlider.reset();
    gRsScoreSubToggle.reset();
    gRsOwnModsToggle.reset();
    gRsBlockedModsInput.reset();
    gRsSaveDefaultsBtn.reset();
    gRsRerollCodeBtn.reset();
    gLobbyFooterNotice = nullptr;
    gLobbyRoleBadge.reset();
    gLobbyCodeVisible = false;
    gLobbyShowingRoomSettings = false;
    gLobbySpectateLocal = false;
    gLobbyLastCode.clear();
    gLoadedCoverLevelId.clear();
    gLoadedCoverHasArt = false;
    gLobbyLastDiffSig.clear();
    gLobbyLastStatsSig.clear();

    gPlayerListRoot = nullptr;
    gRightTabs.reset();
    gRightGlobalBoardBtn.reset();
    gPlayersTable.reset();
    gResultsPanelObj = nullptr;
    gLastResultsTable.reset();
    gRightTabIdx = 0;
    gPlayersLastSig.clear();
    gLastResultsSig.clear();

    gFallbackResultsRoot = nullptr;
    gFallbackResultsTable.reset();
    gFallbackResultsSongText = nullptr;
}

}  // namespace xc::quest::ui

// ============================================================================
// XcServerBrowserViewController
// ============================================================================

void XCQuestUI::XcServerBrowserViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        gBrowserVc = this;
        xc::quest::ServerHealthMonitor::instance().addConsumer();

        if (firstActivation || !gBrowserRoot.isAlive()) {
            gBrowserRoot = createViewRoot(this, XcScreenSide::Center, 2.5f, 1.8f, 1.6f);

            // Header bar (1:1 PC XcServerBrowserViewController: 2-line title + count badge + status + Refresh + Create Server)
            auto hdrCard = createCard(gBrowserRoot.ptr(), XcCardVariant::Surface, XcRadius::Md, 3, 2, 0.0f, "BrowserHeader");
            setLayoutSize(hdrCard.go.ptr(), 0.0f, -1.0f, 1.0f, 13.8f, 13.8f, 0.0f);
            auto* hdrRow = createHStack(hdrCard.rect.ptr(), "Row", 1.8f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(hdrRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 9.8f, 9.8f, 0.0f);

            createIcon(hdrRow, XcIconId::Search, 4.2f, [](const XcPalette& p) { return p.accentSecondary; });
            auto* titleCol = createVStack(hdrRow, "TitleCol", 0.2f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, true, false);
            setLayoutSize(titleCol->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 9.8f, 9.8f, 0.0f);
            auto* titleLine = createHStack(titleCol, "TitleLine", 1.4f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(titleLine->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 5.8f, 5.8f, 0.0f);
            createText(titleLine, "Server Browser", XcTextStyle::Subtitle, TMPro::TextAlignmentOptions::MidlineLeft,
                       [](const XcPalette& p) { return p.textPrimary; }, false, true);
            gBrowserCountBadge = createBadge(titleLine, "0 ROOMS", XcBadgeVariant::Neutral, false);
            gBrowserStatusText = createText(titleCol, "Loading public rooms...", XcTextStyle::Caption,
                                            TMPro::TextAlignmentOptions::MidlineLeft,
                                            [](const XcPalette& p) { return p.textSecondary; }, false, false);
            if (gBrowserStatusText.isAlive()) {
                setLayoutSize(gBrowserStatusText->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 0.0f);
            }

            gBrowserHealth = createServerHealthStrip(hdrRow);

            auto refreshBtn = createButton(hdrRow, "Refresh", XcButtonVariant::Secondary, XcButtonSize::Sm, XcIconId::Refresh,
                                           []() {
                                               gBrowserSignature.clear();
                                               triggerBrowserFetch();
                                           });
            setLayoutSize(refreshBtn->go.ptr(), 19.0f, 19.0f, 0.0f, 6.0f, 6.0f, 0.0f);

            auto createBtn = createButton(hdrRow, "Create Server", XcButtonVariant::Primary, XcButtonSize::Sm, XcIconId::Plus,
                                          []() { xc::quest::MultiplayerBridge::instance().createRoom(); });
            setLayoutSize(createBtn->go.ptr(), 27.0f, 27.0f, 0.0f, 6.0f, 6.0f, 0.0f);

            gBrowserTable = createTable(
                gBrowserRoot.ptr(),
                {
                    {"ROOM", 2.4f, TMPro::TextAlignmentOptions::MidlineLeft, 0.0f},
                    {"MODE", 1.0f, TMPro::TextAlignmentOptions::MidlineLeft, 18.0f},
                    {"PLAYERS", 1.0f, TMPro::TextAlignmentOptions::Center, 13.0f},
                    {"STATUS", 1.0f, TMPro::TextAlignmentOptions::Center, 15.0f},
                    {"ACTION", 1.0f, TMPro::TextAlignmentOptions::Center, 16.0f},
                },
                "Loading public rooms...",
                48.0f);
        }

        XcErrorPresenter::setActiveHostRoot(gBrowserRoot.ptr());
        gBrowserSignature.clear();
        triggerBrowserFetch();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcServerBrowserViewController::DidActivate: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcServerBrowserViewController::DidDeactivate(bool, bool) {
    xc::quest::ServerHealthMonitor::instance().removeConsumer();
}

void XCQuestUI::XcServerBrowserViewController::RefreshRooms() {
    xc::quest::ui::triggerBrowserFetch();
}

// ============================================================================
// XcRoomSettingsViewController (Legacy shim - room settings now live inline in Lobby Center)
// ============================================================================

void XCQuestUI::XcRoomSettingsViewController::DidActivate(bool firstActivation, bool, bool) {
    if (firstActivation) {
        auto* root = xc::quest::ui::createViewRoot(this, xc::quest::ui::XcScreenSide::Left, 2.0f, 2.0f, 1.5f);
        auto card = xc::quest::ui::createCard(root, xc::quest::ui::XcCardVariant::Surface, xc::quest::ui::XcRadius::Md);
        xc::quest::ui::createText(card.rect.ptr(), "Room settings are available via the Room button on the center screen.",
                                  xc::quest::ui::XcTextStyle::Body, TMPro::TextAlignmentOptions::Center, nullptr, true);
    }
}

void XCQuestUI::XcRoomSettingsViewController::RefreshContent() {}

// ============================================================================
// XcLobbyCenterViewController (1:1 PC Glassy Lobby Center + Inline Room Settings)
// ============================================================================

void XCQuestUI::XcLobbyCenterViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation || !gLobbyRoot.isAlive()) {
            gLobbyRoot = createViewRoot(this, XcScreenSide::Center, 2.0f, 1.4f, 1.3f);

            // --- 1. Top Bar (1:1 PC LobbyTopBar: Badge | Code | Players-Ping | Spacer | Lock | Eye | Mic | Room) ---
            auto* topRow = createHStack(gLobbyRoot.ptr(), "LobbyTopBar", 1.4f, 1, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(topRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 6.2f, 6.2f, 0.0f);

            gLobbyVisibilityBadge = createBadge(topRow, "PRIVATE", XcBadgeVariant::Warning, true);
            gLobbyCodeBtn = createButton(topRow, "*****", XcButtonVariant::Secondary, XcButtonSize::Sm, XcIconId::Copy,
                                         []() {
                                             auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                                             if (!snap.roomCode.empty()) {
                                                 try {
                                                     UnityEngine::GUIUtility::set_systemCopyBuffer(StringW(snap.roomCode));
                                                 } catch (...) {
                                                 }
                                             }
                                         });
            gLobbyCodeBtn->setTooltip("Copy room code");
            setLayoutSize(gLobbyCodeBtn->go.ptr(), 18.0f, 18.0f, 0.0f, 5.8f, 5.8f, 0.0f);

            gLobbyPlayersPingText = createText(topRow, "1 / 12", XcTextStyle::Body, TMPro::TextAlignmentOptions::MidlineLeft,
                                               [](const XcPalette& p) { return p.textSecondary; }, false, false);

            createSpacer(topRow, 1.0f, 0.0f);

            gLobbyLockBtn = createButton(topRow, "", XcButtonVariant::Secondary, XcButtonSize::Sm, XcIconId::Lock,
                                         []() {
                                             auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                                             if (!snap.inRoom || !snap.isHost()) return;
                                             auto s = snap.settings;
                                             s.isPublic = !s.isPublic;
                                             xc::quest::MultiplayerBridge::instance().updateRoomSettings(s);
                                         });
            gLobbyLockBtn->setTooltip("Toggle Public / Private room (Host)");
            setLayoutSize(gLobbyLockBtn->go.ptr(), 5.8f, 5.8f, 0.0f, 5.8f, 5.8f, 0.0f);

            gLobbyEyeBtn = createButton(topRow, "", XcButtonVariant::Secondary, XcButtonSize::Sm, XcIconId::Eye,
                                        []() {
                                            gLobbyCodeVisible = !gLobbyCodeVisible;
                                            refreshActiveViews();
                                        });
            gLobbyEyeBtn->setTooltip("Show or hide room code (streamer mode)");
            setLayoutSize(gLobbyEyeBtn->go.ptr(), 5.8f, 5.8f, 0.0f, 5.8f, 5.8f, 0.0f);

            gLobbyVoiceBtn = createButton(topRow, "", XcButtonVariant::Secondary, XcButtonSize::Sm, XcIconId::Mic,
                                          []() {
                                              xc::quest::VoiceBridge::instance().toggleMute();
                                              refreshActiveViews();
                                          });
            gLobbyVoiceBtn->setTooltip("Mute / Unmute Voice Chat");
            setLayoutSize(gLobbyVoiceBtn->go.ptr(), 5.8f, 5.8f, 0.0f, 5.8f, 5.8f, 0.0f);

            gLobbyRoomSettingsBtn = createButton(topRow, "Room", XcButtonVariant::Secondary, XcButtonSize::Sm, XcIconId::Gear,
                                                 []() {
                                                     gLobbyShowingRoomSettings = !gLobbyShowingRoomSettings;
                                                     applyRoomSettingsStageVisibility();
                                                 });
            setLayoutSize(gLobbyRoomSettingsBtn->go.ptr(), 18.0f, 18.0f, 0.0f, 5.8f, 5.8f, 0.0f);

            // --- 2. Primary Action Bar Card (1:1 PC PrimaryActionBar: START | Eye+Spectate+Toggle | Spacer | Search | Select) ---
            auto actCard = createCard(gLobbyRoot.ptr(), XcCardVariant::Surface, XcRadius::Md, 2, 1, 0.0f, "PrimaryActionBar");
            setLayoutSize(actCard.go.ptr(), 0.0f, -1.0f, 1.0f, 10.6f, 10.6f, 0.0f);
            auto* actRow = createHStack(actCard.rect.ptr(), "ActionBar", 2.0f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(actRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 8.6f, 8.6f, 0.0f);

            gLobbyStartReadyBtn = createButton(actRow, "START", XcButtonVariant::Primary, XcButtonSize::Lg, XcIconId::Play,
                                               []() {
                                                   auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                                                   if (!snap.inRoom) return;
                                                   if (snap.phase == xc::protocol::RoomPhase::Playing) {
                                                       if (gLobbySpectateLocal) {
                                                           xc::quest::MultiplayerBridge::instance().startSpectating();
                                                       } else {
                                                           xc::quest::MultiplayerBridge::instance().joinRunningRound();
                                                       }
                                                       return;
                                                   }
                                                   if (snap.isHost()) {
                                                       if (snap.startStage != xc::protocol::StartStage::None) {
                                                           xc::quest::MultiplayerBridge::instance().cancelStart();
                                                       } else {
                                                           xc::quest::MultiplayerBridge::instance().startRound(false);
                                                       }
                                                   } else {
                                                       xc::quest::MultiplayerBridge::instance().toggleReady();
                                                   }
                                               });
            setLayoutSize(gLobbyStartReadyBtn->go.ptr(), 27.5f, 28.5f, 0.0f, 8.4f, 8.4f, 0.0f);

            // Spectate toggle on the LEFT next to START/READY with Eye icon (1:1 PC)
            auto* specRow = createHStack(actRow, "SpectateBox", 1.4f, 1, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(specRow->get_gameObject().ptr(), -1.0f, -1.0f, 0.0f, 6.2f, 6.2f, 0.0f);
            createIcon(specRow, XcIconId::Eye, 3.6f, [](const XcPalette& p) { return p.accentSecondary; });
            createText(specRow, "Spectate", XcTextStyle::Label, TMPro::TextAlignmentOptions::MidlineLeft,
                       [](const XcPalette& p) { return p.textPrimary; }, false, true);
            gLobbySpectateToggle = createToggle(specRow, false, [](bool v) {
                gLobbySpectateLocal = v;
                refreshActiveViews();
            });

            createSpacer(actRow, 1.0f, 0.0f);

            gLobbySearchBtn = createButton(actRow, "Search", XcButtonVariant::Secondary, XcButtonSize::Md, XcIconId::Download,
                                           []() { openBetterSongSearchOrSelector(); });
            setLayoutSize(gLobbySearchBtn->go.ptr(), 21.5f, 21.5f, 0.0f, 8.4f, 8.4f, 0.0f);

            gLobbySelectBtn = createButton(actRow, "Select", XcButtonVariant::Primary, XcButtonSize::Md, XcIconId::Search,
                                           []() { openNativeSongSelector(); });
            setLayoutSize(gLobbySelectBtn->go.ptr(), 21.5f, 21.5f, 0.0f, 8.4f, 8.4f, 0.0f);

            // --- 3. Quick Room Controls Card (1:1 PC 2x2 Grid: My Arena | Song Choice / Own Difficulty | Own Modifiers) ---
            auto quickCard = createCard(gLobbyRoot.ptr(), XcCardVariant::Surface, XcRadius::Md, 3, 1, 1.0f, "QuickRoomControlsCard");
            setLayoutSize(quickCard.go.ptr(), 0.0f, -1.0f, 1.0f, 15.2f, 15.2f, 0.0f);

            auto makeQuickCell = [](UnityEngine::Transform* parent, const char* lbl) -> UnityEngine::RectTransform* {
                auto* cell = createHStack(parent, "QuickCell", 1.4f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
                setLayoutSize(cell->get_gameObject().ptr(), 0.0f, 0.0f, 1.0f, 5.8f, 5.8f, 0.0f);
                auto* t = createText(cell, lbl, XcTextStyle::Label, TMPro::TextAlignmentOptions::MidlineLeft,
                                     [](const XcPalette& p) { return p.textPrimary; }, false, true);
                if (t) setLayoutSize(t->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 0.0f);
                return cell;
            };

            auto* qRow1 = createHStack(quickCard.rect.ptr(), "QuickRow1", 4.0f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(qRow1->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 6.0f, 6.0f, 0.0f);
            auto* arenaCell = makeQuickCell(qRow1, "My Arena");
            gLobbyArenaChoice = createChoice(arenaCell, {"Front", "Lanes", "Gallery"}, 0, [](int idx) {
                if (gLobbyUiSyncing) return;
                auto cfg = xc::quest::MultiplayerBridge::instance().configSnapshot();
                cfg.arenaLayout = idxToArenaLayout(idx);
                xc::quest::MultiplayerBridge::instance().saveConfig(cfg);
            });
            setLayoutSize(gLobbyArenaChoice->go.ptr(), 22.0f, 22.0f, 0.0f, 5.6f, 5.6f, 0.0f);

            auto* pickCell = makeQuickCell(qRow1, "Song Choice");
            gLobbySongChoice = createChoice(pickCell, {"Host Picks", "Vote", "Round Robin", "Random"}, 0, [](int idx) {
                if (gLobbyUiSyncing) return;
                auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                if (!snap.inRoom || !snap.isHost()) return;
                auto s = snap.settings;
                s.songSelection = static_cast<xc::protocol::SongPickMode>(std::clamp(idx, 0, 3));
                xc::quest::MultiplayerBridge::instance().updateRoomSettings(s);
            });
            setLayoutSize(gLobbySongChoice->go.ptr(), 28.0f, 28.0f, 0.0f, 5.6f, 5.6f, 0.0f);

            auto* qRow2 = createHStack(quickCard.rect.ptr(), "QuickRow2", 4.0f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(qRow2->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 5.8f, 5.8f, 0.0f);
            auto* diffCell = makeQuickCell(qRow2, "Own Difficulty");
            gLobbyOwnDiffToggle = createToggle(diffCell, false, [](bool v) {
                if (gLobbyUiSyncing) return;
                auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                if (!snap.inRoom || !snap.isHost()) return;
                auto s = snap.settings;
                s.perPlayerDifficulty = v;
                xc::quest::MultiplayerBridge::instance().updateRoomSettings(s);
            });
            auto* modsCell = makeQuickCell(qRow2, "Own Modifiers");
            gLobbyOwnModsToggle = createToggle(modsCell, false, [](bool v) {
                if (gLobbyUiSyncing) return;
                auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                if (!snap.inRoom || !snap.isHost()) return;
                auto s = snap.settings;
                s.perPlayerModifiers = v;
                xc::quest::MultiplayerBridge::instance().updateRoomSettings(s);
            });

            // --- 4A. Main Stage: Compact Song Info Card (1:1 PC BeatmapStage — hugs content, no huge empty box!) ---
            auto songCard = createCard(gLobbyRoot.ptr(), XcCardVariant::Surface, XcRadius::Md, 3, 2, 1.3f, "SongInfoCard");
            gLobbySongStageObj = songCard.go.ptr();
            setLayoutSize(songCard.go.ptr(), 0.0f, -1.0f, 1.0f, 26.0f, -1.0f, 0.0f);

            auto* songTop = createHStack(songCard.rect.ptr(), "SongTop", 2.4f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(songTop->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 15.5f, 15.5f, 0.0f);

            // Cover Art Box (15x15 matching PC)
            auto* coverGo = UnityEngine::GameObject::New_ctor(StringW("CoverArt"));
            auto* coverRt = coverGo->AddComponent<UnityEngine::RectTransform*>();
            coverRt->SetParent(songTop, false);
            setLayoutSize(coverGo, 15.0f, 15.0f, 0.0f, 15.0f, 15.0f, 0.0f);
            auto* coverImg = coverGo->AddComponent<HMUI::ImageView*>();
            if (coverImg) {
                if (auto* mat = XcAssets::noGlowMaterial()) coverImg->set_material(mat);
                coverImg->set_sprite(XcAssets::filledRect(XcRadius::Sm));
                coverImg->set_color(XcTheme::current().controlBg);
                coverImg->set_preserveAspect(true);
                coverImg->set_raycastTarget(false);
            }
            gLobbyCoverImage = coverImg;

            auto* metaCol = createVStack(songTop, "SongMeta", 0.4f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, true, false);
            setLayoutSize(metaCol->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 15.5f, 15.5f, 0.0f);
            auto* songTitleRow = createHStack(metaCol, "SongTitleRow", 1.2f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(songTitleRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 6.2f, 6.2f, 0.0f);
            gLobbySongTitle = createText(songTitleRow, "No beatmap selected", XcTextStyle::Title, TMPro::TextAlignmentOptions::MidlineLeft,
                                         [](const XcPalette& p) { return p.textPrimary; }, false, true);
            if (gLobbySongTitle.isAlive()) setLayoutSize(gLobbySongTitle->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 0.0f);
            gLobbyCharBadge = createBadge(songTitleRow, "STANDARD", XcBadgeVariant::Accent, false);

            gLobbySongByline = createText(metaCol, "Press Select or Search to pick a song", XcTextStyle::Body,
                                          TMPro::TextAlignmentOptions::MidlineLeft,
                                          [](const XcPalette& p) { return p.textSecondary; }, false, false);
            gLobbyStatsRow = createHStack(metaCol, "SongStats", 2.0f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(gLobbyStatsRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 4.8f, 4.8f, 0.0f);

            createDivider(songCard.rect.ptr(), 0.35f);

            // Interactive 5-Difficulty Bar (Easy | Normal | Hard | Expert | Expert+)
            gLobbyDiffRow = createHStack(songCard.rect.ptr(), "DiffBar", 1.2f, 0, 0, UnityEngine::TextAnchor::MiddleCenter, false, false);
            setLayoutSize(gLobbyDiffRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 5.8f, 5.8f, 0.0f);

            // Requirement warning strip
            auto reqCard = createCard(songCard.rect.ptr(), XcCardVariant::Outlined, XcRadius::Sm, 2, 1, 0.0f, "ReqWarn");
            gLobbyReqWarnObj = reqCard.go.ptr();
            auto* reqRow = createHStack(reqCard.rect.ptr(), "ReqRow", 1.2f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            createIcon(reqRow, XcIconId::Warning, 3.0f, [](const XcPalette& p) { return p.warning; });
            gLobbyReqWarnText = createText(reqRow, "", XcTextStyle::Caption, TMPro::TextAlignmentOptions::MidlineLeft,
                                           [](const XcPalette& p) { return p.warning; }, true, true);
            reqCard.go->SetActive(false);

            // Download progress row
            auto* dlRow = createVStack(songCard.rect.ptr(), "DlRow", 0.6f, 0, 0, UnityEngine::TextAnchor::UpperLeft, true, false);
            gLobbyDlRowObj = dlRow->get_gameObject().ptr();
            gLobbyDlLabel = createText(dlRow, "Downloading map...", XcTextStyle::Caption, TMPro::TextAlignmentOptions::MidlineLeft,
                                       [](const XcPalette& p) { return p.accentSecondary; }, false, true);
            gLobbyDlBar = createProgressBar(dlRow, 1.5f);
            gLobbyDlRowObj->SetActive(false);

            // Non-host YOUR SUGGESTION strip
            auto sugCard = createCard(songCard.rect.ptr(), XcCardVariant::Outlined, XcRadius::Sm, 2, 1, 0.0f, "YourSuggestion");
            gLobbySuggestStripObj = sugCard.go.ptr();
            auto* sugRow = createHStack(sugCard.rect.ptr(), "SugRow", 1.2f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            gLobbySuggestText = createText(sugRow, "", XcTextStyle::Caption, TMPro::TextAlignmentOptions::MidlineLeft,
                                           [](const XcPalette& p) { return p.textSecondary; }, false, true);
            if (gLobbySuggestText.isAlive()) {
                setLayoutSize(gLobbySuggestText->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 4.8f, 4.8f, 0.0f);
            }
            auto clearSugBtn = createButton(sugRow, "", XcButtonVariant::Ghost, XcButtonSize::Sm, XcIconId::Close,
                                            []() {
                                                xc::protocol::Suggestion empty;
                                                xc::quest::MultiplayerBridge::instance().suggest(empty);
                                            });
            setLayoutSize(clearSugBtn->go.ptr(), 5.2f, 5.2f, 0.0f, 5.2f, 5.2f, 0.0f);
            sugCard.go->SetActive(false);

            // --- 4B. Main Stage: Inline Room Settings Card (toggled by Room button) ---
            auto rsCard = createCard(gLobbyRoot.ptr(), XcCardVariant::Surface, XcRadius::Md, 3, 2, 1.4f, "RoomSettingsStage");
            gLobbySettingsStageObj = rsCard.go.ptr();
            setLayoutSize(rsCard.go.ptr(), 0.0f, -1.0f, 1.0f, 28.0f, -1.0f, 1.0f);

            gLobbySettingsScroll = createScrollArea(rsCard.rect.ptr(), 36.0f, false, 1.4f, 1, 1);
            auto* sc = gLobbySettingsScroll->content.ptr();

            gRsPublicToggle = createToggle(
                createSettingRow(sc, "Public Room", "List this lobby in the public Server Browser."),
                false, [](bool v) {
                    if (gLobbyUiSyncing) return;
                    auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                    if (!snap.isHost()) return;
                    auto s = snap.settings;
                    s.isPublic = v;
                    xc::quest::MultiplayerBridge::instance().updateRoomSettings(s);
                });

            gRsMaxPlayersSlider = createSlider(
                createSettingRow(sc, "Max Players", "Maximum number of players allowed in this room."),
                2.0f, 16.0f, 1.0f, 16.0f,
                [](float v) { return std::to_string(static_cast<int>(std::lround(v))); },
                [](float v) {
                    if (gLobbyUiSyncing) return;
                    auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                    if (!snap.isHost()) return;
                    auto s = snap.settings;
                    s.maxPlayers = static_cast<uint8_t>(std::clamp<int>(static_cast<int>(std::lround(v)), 2, 16));
                    xc::quest::MultiplayerBridge::instance().updateRoomSettings(s);
                });

            gRsCountdownSlider = createSlider(
                createSettingRow(sc, "Start Countdown", "Countdown seconds before a round begins."),
                0.0f, 15.0f, 1.0f, 5.0f,
                [](float v) { return std::to_string(static_cast<int>(std::lround(v))) + "s"; },
                [](float v) {
                    if (gLobbyUiSyncing) return;
                    auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                    if (!snap.isHost()) return;
                    auto s = snap.settings;
                    s.countdownSec = static_cast<uint8_t>(std::clamp<int>(static_cast<int>(std::lround(v)), 0, 30));
                    xc::quest::MultiplayerBridge::instance().updateRoomSettings(s);
                });

            gRsSkipResultsToggle = createToggle(
                createSettingRow(sc, "Skip Results", "Return straight to lobby after a song finishes."),
                false, [](bool v) {
                    if (gLobbyUiSyncing) return;
                    auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                    if (!snap.isHost()) return;
                    auto s = snap.settings;
                    s.skipResults = v;
                    xc::quest::MultiplayerBridge::instance().updateRoomSettings(s);
                });

            gRsResultsWaitSlider = createSlider(
                createSettingRow(sc, "Results Wait", "Seconds to stay on the results screen before returning."),
                0.0f, 60.0f, 5.0f, 10.0f,
                [](float v) { return std::to_string(static_cast<int>(std::lround(v))) + "s"; },
                [](float v) {
                    if (gLobbyUiSyncing) return;
                    auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                    if (!snap.isHost()) return;
                    auto s = snap.settings;
                    s.resultsTimeoutSec = static_cast<uint16_t>(std::clamp<int>(static_cast<int>(std::lround(v)), 0, 120));
                    xc::quest::MultiplayerBridge::instance().updateRoomSettings(s);
                });

            gRsScoreSubToggle = createToggle(
                createSettingRow(sc, "Leaderboard Upload", "Allow players to submit scores to BeatLeader / ScoreSaber."),
                true, [](bool v) {
                    if (gLobbyUiSyncing) return;
                    auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                    if (!snap.isHost()) return;
                    auto s = snap.settings;
                    s.allowScoreSubmission = v;
                    xc::quest::MultiplayerBridge::instance().updateRoomSettings(s);
                });

            gRsOwnModsToggle = createToggle(
                createSettingRow(sc, "Own Modifiers", "Allow each player to choose their own gameplay modifiers."),
                false, [](bool v) {
                    if (gLobbyUiSyncing) return;
                    auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                    if (!snap.isHost()) return;
                    auto s = snap.settings;
                    s.perPlayerModifiers = v;
                    xc::quest::MultiplayerBridge::instance().updateRoomSettings(s);
                });

            gRsBlockedModsInput = createTextInput(
                createSettingRow(sc, "Blocked Mods", "Comma-separated mod IDs disallowed in this room."),
                gLobbyRoot.ptr(), "None", "", "Blocked Mod IDs (comma-separated)",
                [](const std::string& val) {
                    auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                    if (!snap.isHost()) return;
                    xc::quest::MultiplayerBridge::instance().updateRules(splitCsv(val));
                });

            auto* rsBtnRow = createHStack(sc, "HostDefaultBtns", 1.8f, 2, 1, UnityEngine::TextAnchor::MiddleRight, false, false);
            setLayoutSize(rsBtnRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 7.2f, 7.2f, 0.0f);
            gRsSaveDefaultsBtn = createButton(rsBtnRow, "Save as Defaults", XcButtonVariant::Secondary, XcButtonSize::Sm, XcIconId::Check,
                                              []() {
                                                  auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
                                                  if (!snap.isHost()) return;
                                                  auto cfg = xc::quest::MultiplayerBridge::instance().configSnapshot();
                                                  cfg.roomDefaults = xc::multiplayer::sanitizeRoomDefaultsForStorage(snap.settings);
                                                  cfg.roomForbiddenMods = xc::multiplayer::normalizeForbiddenModIds(snap.forbiddenModIds);
                                                  xc::quest::MultiplayerBridge::instance().saveConfig(cfg);
                                              });
            setLayoutSize(gRsSaveDefaultsBtn->go.ptr(), 28.0f, 28.0f, 0.0f, 6.4f, 6.4f, 0.0f);

            gRsRerollCodeBtn = createButton(rsBtnRow, "Generate New Code", XcButtonVariant::Secondary, XcButtonSize::Sm, XcIconId::Refresh,
                                            []() { xc::quest::MultiplayerBridge::instance().rerollCode(); });
            setLayoutSize(gRsRerollCodeBtn->go.ptr(), 30.0f, 30.0f, 0.0f, 6.4f, 6.4f, 0.0f);

            rsCard.go->SetActive(false);

            createSpacer(gLobbyRoot.ptr(), 0.0f, 1.0f);

            // --- 5. Footer ---
            auto* footRow = createHStack(gLobbyRoot.ptr(), "LobbyFooter", 1.6f, 1, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(footRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 6.2f, 6.2f, 0.0f);

            auto xcSetBtn = createButton(footRow, "XC Settings", XcButtonVariant::Secondary, XcButtonSize::Sm, XcIconId::Sliders,
                                         []() { openXcSettingsFromLobby(); });
            setLayoutSize(xcSetBtn->go.ptr(), 21.0f, 21.0f, 0.0f, 5.8f, 5.8f, 0.0f);

            gLobbyFooterNotice = createText(footRow, "", XcTextStyle::Body, TMPro::TextAlignmentOptions::Center,
                                            [](const XcPalette& p) { return p.success; }, false, false);
            if (gLobbyFooterNotice.isAlive()) {
                setLayoutSize(gLobbyFooterNotice->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 0.0f);
            }
            gLobbyRoleBadge = createBadge(footRow, "GUEST", XcBadgeVariant::Neutral, false);
        }

        XcErrorPresenter::setActiveHostRoot(gLobbyRoot.ptr());
        applyRoomSettingsStageVisibility();
        RefreshContent();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcLobbyCenterViewController::DidActivate: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcLobbyCenterViewController::DidDeactivate(bool, bool) {}

void XCQuestUI::XcLobbyCenterViewController::RefreshContent() {
    try {
        using namespace xc::quest::ui;
        if (!gLobbyRoot.isAlive()) return;
        auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
        auto cfg = xc::quest::MultiplayerBridge::instance().configSnapshot();
        auto voiceSnap = xc::quest::VoiceBridge::instance().statusSnapshot();
        if (!snap.inRoom) return;

        if (snap.roomCode != gLobbyLastCode) {
            gLobbyLastCode = snap.roomCode;
            gLobbyCodeVisible = false;
        }

        const bool isHost = snap.isHost();
        const bool inLobby = (snap.phase == xc::protocol::RoomPhase::Lobby);
        const bool starting = (snap.startStage != xc::protocol::StartStage::None);

        gLobbyUiSyncing = true;

        // Top Bar
        if (gLobbyVisibilityBadge) {
            if (snap.kind == xc::protocol::RoomKind::QuickPlay) {
                gLobbyVisibilityBadge->set("QUICK PLAY", XcBadgeVariant::Info);
            } else {
                gLobbyVisibilityBadge->set(snap.settings.isPublic ? "PUBLIC" : "PRIVATE",
                                           snap.settings.isPublic ? XcBadgeVariant::Success : XcBadgeVariant::Warning);
            }
        }
        if (gLobbyCodeBtn) {
            gLobbyCodeBtn->setText(gLobbyCodeVisible ? snap.roomCode : "*****");
        }
        if (gLobbyEyeBtn) {
            gLobbyEyeBtn->setVariant(gLobbyCodeVisible ? XcButtonVariant::Primary : XcButtonVariant::Secondary);
        }
        if (gLobbyLockBtn) {
            gLobbyLockBtn->setIcon(snap.settings.isPublic ? XcIconId::Unlock : XcIconId::Lock);
            gLobbyLockBtn->setInteractable(isHost && snap.kind != xc::protocol::RoomKind::QuickPlay);
        }
        if (gLobbyPlayersPingText.isAlive()) {
            std::string pp = std::to_string(snap.players.size()) + " / " + std::to_string(snap.settings.maxPlayers);
            if (snap.rttMs > 0) pp += "  -  " + std::to_string(snap.rttMs) + " ms";
            gLobbyPlayersPingText->set_text(StringW(pp));
        }
        if (gLobbyRoomSettingsBtn) {
            gLobbyRoomSettingsBtn->setVariant(gLobbyShowingRoomSettings ? XcButtonVariant::Primary : XcButtonVariant::Secondary);
        }
        if (gLobbyVoiceBtn) {
            bool muted = voiceSnap.isMuted || voiceSnap.micPermissionDenied;
            gLobbyVoiceBtn->setIcon(muted ? XcIconId::MicOff : XcIconId::Mic);
            gLobbyVoiceBtn->setVariant(muted ? XcButtonVariant::Danger : (voiceSnap.isTransmitting ? XcButtonVariant::Success : XcButtonVariant::Secondary));
        }

        // Action Bar
        bool localReady = false;
        xc::protocol::MapAvailability localAvail = xc::protocol::MapAvailability::Unknown;
        for (const auto& p : snap.players) {
            if (p.info.playerId == snap.localPlayerId) {
                localReady = p.isReady;
                localAvail = p.mapAvailability;
                break;
            }
        }

        if (gLobbyStartReadyBtn) {
            if (snap.phase == xc::protocol::RoomPhase::Playing) {
                gLobbyStartReadyBtn->setText(gLobbySpectateLocal ? "SPECTATE" : "JOIN IN");
                gLobbyStartReadyBtn->setVariant(XcButtonVariant::Primary);
                gLobbyStartReadyBtn->setInteractable(true);
            } else if (isHost) {
                if (starting) {
                    gLobbyStartReadyBtn->setText("CANCEL");
                    gLobbyStartReadyBtn->setVariant(XcButtonVariant::Danger);
                } else {
                    gLobbyStartReadyBtn->setText("START");
                    gLobbyStartReadyBtn->setVariant(XcButtonVariant::Success);
                }
                gLobbyStartReadyBtn->setInteractable(snap.selection.has_value());
            } else {
                gLobbyStartReadyBtn->setText(localReady ? "UNREADY" : "READY");
                gLobbyStartReadyBtn->setVariant(localReady ? XcButtonVariant::Success : XcButtonVariant::Primary);
                gLobbyStartReadyBtn->setInteractable(true);
            }
        }
        if (gLobbySearchBtn) gLobbySearchBtn->setInteractable(inLobby && !starting);
        if (gLobbySelectBtn) gLobbySelectBtn->setInteractable(inLobby && !starting);

        // Quick Row
        if (gLobbyArenaChoice) gLobbyArenaChoice->setIndex(arenaLayoutToIdx(cfg.arenaLayout), false);
        if (gLobbySongChoice) {
            gLobbySongChoice->setIndex(static_cast<int>(snap.settings.songSelection), false);
            gLobbySongChoice->setInteractable(isHost && inLobby && !starting);
        }
        if (gLobbyOwnDiffToggle) {
            gLobbyOwnDiffToggle->setValue(snap.settings.perPlayerDifficulty, false);
            gLobbyOwnDiffToggle->setInteractable(isHost && inLobby && !starting);
        }
        if (gLobbyOwnModsToggle) {
            gLobbyOwnModsToggle->setValue(snap.settings.perPlayerModifiers, false);
            gLobbyOwnModsToggle->setInteractable(isHost && inLobby && !starting);
        }

        // Song Info Card
        if (snap.selection.has_value()) {
            const auto& sel = *snap.selection;
            const auto& lvl = sel.level;
            loadCoverSpriteAsync(lvl.levelId);
            if (gLobbySongTitle.isAlive()) {
                gLobbySongTitle->set_text(StringW(sanitizeTekoText(sel.songName.empty() ? lvl.levelId : sel.songName)));
            }
            if (gLobbyCharBadge) {
                std::string ch = lvl.characteristic.empty() ? "STANDARD" : lvl.characteristic;
                for (auto& c : ch) c = static_cast<char>(std::toupper(static_cast<unsigned char>(c)));
                gLobbyCharBadge->set(ch, XcBadgeVariant::Accent);
                if (gLobbyCharBadge->go.isAlive()) gLobbyCharBadge->go->SetActive(true);
            }
            if (gLobbySongByline.isAlive()) {
                std::string by = sel.songAuthor;
                if (!sel.mapper.empty()) {
                    if (!by.empty()) by += " - ";
                    by += "Mapped by " + sel.mapper;
                }
                if (by.empty()) by = lvl.characteristic;
                gLobbySongByline->set_text(StringW(sanitizeTekoText(by)));
            }
            rebuildSongStatsRow(snap);
            rebuildDifficultyBar(snap);

            auto req = xc::quest::MultiplayerBridge::instance().requiredCapabilities(
                lvl.levelId, lvl.characteristic, lvl.difficulty);
            auto missing = xc::quest::MultiplayerBridge::instance().missingCapabilities(req);
            if (gLobbyReqWarnObj.isAlive()) {
                gLobbyReqWarnObj->SetActive(!missing.empty());
                if (!missing.empty() && gLobbyReqWarnText.isAlive()) {
                    gLobbyReqWarnText->set_text(StringW("Missing required mods: " + joinCsv(missing)));
                }
            }

            bool isDl = (localAvail == xc::protocol::MapAvailability::Downloading);
            if (gLobbyDlRowObj.isAlive()) {
                gLobbyDlRowObj->SetActive(isDl);
                if (isDl) {
                    int pct = 0;
                    if (auto dit = snap.downloadPercent.find(snap.localPlayerId); dit != snap.downloadPercent.end()) {
                        pct = static_cast<int>(dit->second);
                    }
                    if (gLobbyDlBar) gLobbyDlBar->setProgress(static_cast<float>(pct) / 100.0f);
                    if (gLobbyDlLabel.isAlive()) {
                        gLobbyDlLabel->set_text(StringW("Downloading beatmap... " + std::to_string(pct) + "%"));
                    }
                }
            }
        } else {
            loadCoverSpriteAsync("");
            if (gLobbySongTitle.isAlive()) gLobbySongTitle->set_text(StringW("No beatmap selected"));
            if (gLobbyCharBadge && gLobbyCharBadge->go.isAlive()) gLobbyCharBadge->go->SetActive(false);
            if (gLobbySongByline.isAlive()) {
                gLobbySongByline->set_text(StringW(isHost ? "Tap Select or Search to pick a song." : "Waiting for the host to pick a song, or suggest one."));
            }
            rebuildSongStatsRow(snap);
            rebuildDifficultyBar(snap);
            if (gLobbyReqWarnObj.isAlive()) gLobbyReqWarnObj->SetActive(false);
            if (gLobbyDlRowObj.isAlive()) gLobbyDlRowObj->SetActive(false);
        }

        // Non-host suggestion strip
        bool hasOwnSug = false;
        std::string ownSugText;
        if (!isHost) {
            if (auto sit = snap.suggestions.find(snap.localPlayerId);
                sit != snap.suggestions.end() && sit->second.level.has_value()) {
                hasOwnSug = true;
                ownSugText = "YOUR SUGGESTION: " +
                             (sit->second.level->songName.empty() ? sit->second.level->level.levelId : sit->second.level->songName);
            }
        }
        if (gLobbySuggestStripObj.isAlive()) {
            gLobbySuggestStripObj->SetActive(hasOwnSug);
            if (hasOwnSug && gLobbySuggestText.isAlive()) {
                gLobbySuggestText->set_text(StringW(sanitizeTekoText(ownSugText)));
            }
        }

        // Inline Room Settings sync
        const bool canEditRoom = isHost && inLobby && !starting;
        if (gRsPublicToggle) {
            gRsPublicToggle->setValue(snap.settings.isPublic, false);
            gRsPublicToggle->setInteractable(canEditRoom && snap.kind != xc::protocol::RoomKind::QuickPlay);
        }
        if (gRsMaxPlayersSlider) {
            gRsMaxPlayersSlider->setValue(static_cast<float>(snap.settings.maxPlayers), false);
            gRsMaxPlayersSlider->setInteractable(canEditRoom);
        }
        if (gRsCountdownSlider) {
            gRsCountdownSlider->setValue(static_cast<float>(snap.settings.countdownSec), false);
            gRsCountdownSlider->setInteractable(canEditRoom);
        }
        if (gRsSkipResultsToggle) {
            gRsSkipResultsToggle->setValue(snap.settings.skipResults, false);
            gRsSkipResultsToggle->setInteractable(canEditRoom);
        }
        if (gRsResultsWaitSlider) {
            gRsResultsWaitSlider->setValue(static_cast<float>(snap.settings.resultsTimeoutSec), false);
            gRsResultsWaitSlider->setInteractable(canEditRoom && !snap.settings.skipResults);
        }
        if (gRsScoreSubToggle) {
            gRsScoreSubToggle->setValue(snap.settings.allowScoreSubmission, false);
            gRsScoreSubToggle->setInteractable(canEditRoom);
        }
        if (gRsOwnModsToggle) {
            gRsOwnModsToggle->setValue(snap.settings.perPlayerModifiers, false);
            gRsOwnModsToggle->setInteractable(canEditRoom);
        }
        if (gRsBlockedModsInput) {
            gRsBlockedModsInput->setValue(joinCsv(snap.forbiddenModIds));
            gRsBlockedModsInput->setInteractable(canEditRoom);
        }
        if (gRsSaveDefaultsBtn) gRsSaveDefaultsBtn->setInteractable(isHost);
        if (gRsRerollCodeBtn) gRsRerollCodeBtn->setInteractable(canEditRoom && snap.kind != xc::protocol::RoomKind::QuickPlay);

        // Footer
        if (gLobbyFooterNotice.isAlive()) {
            std::string notice = xc::quest::MultiplayerBridge::instance().lastNotice();
            if (notice.empty()) {
                if (snap.startStage == xc::protocol::StartStage::Countdown) notice = "Match starting...";
                else if (snap.phase == xc::protocol::RoomPhase::Playing) notice = "Round in progress - tap Join In or Spectate";
                else notice = "Lobby ready";
            }
            gLobbyFooterNotice->set_text(StringW(sanitizeTekoText(notice)));
        }
        if (gLobbyRoleBadge) {
            gLobbyRoleBadge->set(isHost ? "HOST" : "GUEST", isHost ? XcBadgeVariant::Warning : XcBadgeVariant::Neutral);
        }

        gLobbyUiSyncing = false;
    } catch (const std::exception& e) {
        xc::quest::ui::gLobbyUiSyncing = false;
        xc::quest::ui::UiLog.error("XcLobbyCenterViewController::RefreshContent: {}", e.what());
    } catch (...) {
        xc::quest::ui::gLobbyUiSyncing = false;
    }
}

// ============================================================================
// XcPlayerListViewController (Right Screen: 3-Col Table + Player Modal + Last Results)
// ============================================================================

void XCQuestUI::XcPlayerListViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation || !gPlayerListRoot.isAlive()) {
            gPlayerListRoot = createViewRoot(this, XcScreenSide::Right, 2.0f, 1.5f, 1.4f);

            // Header matching PC XcLobbyRightViewController: Crown + Lobby Players + Count + Spacer + Tabs + Global btn
            auto* topRow = createHStack(gPlayerListRoot.ptr(), "RightTopRow", 1.4f, 1, 0,
                                        UnityEngine::TextAnchor::MiddleLeft, false, false);
            setLayoutSize(topRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 6.4f, 6.4f, 0.0f);

            createIcon(topRow, XcIconId::Crown, 3.8f, [](const XcPalette& p) { return p.accentSecondary; });
            createText(topRow, "Lobby Players", XcTextStyle::Subtitle, TMPro::TextAlignmentOptions::MidlineLeft,
                       [](const XcPalette& p) { return p.textPrimary; }, false, true);
            gRightPlayerCountText = createText(topRow, "1 / 12", XcTextStyle::Caption, TMPro::TextAlignmentOptions::MidlineLeft,
                                               [](const XcPalette& p) { return p.textMuted; }, false, false);
            createSpacer(topRow, 1.0f, 0.0f);

            gRightTabs = createSegmentedTabs(topRow, {"Players", "Last Results"}, gRightTabIdx, [](int idx) {
                gRightTabIdx = idx;
                applyRightTabVisibility();
            });
            setLayoutSize(gRightTabs->go.ptr(), 38.0f, 38.0f, 0.0f, 6.0f, 6.0f, 0.0f);

            gRightGlobalBoardBtn = createButton(topRow, "", XcButtonVariant::Secondary, XcButtonSize::Sm, XcIconId::Star,
                                                []() { toggleLobbyRightLeaderboard(); });
            gRightGlobalBoardBtn->setTooltip("Toggle song global leaderboard");
            setLayoutSize(gRightGlobalBoardBtn->go.ptr(), 6.2f, 6.2f, 0.0f, 6.0f, 6.0f, 0.0f);

            gPlayersTable = createTable(
                gPlayerListRoot.ptr(),
                {
                    {"Player", 2.1f, TMPro::TextAlignmentOptions::MidlineLeft, 0.0f},
                    {"Suggested Map", 3.2f, TMPro::TextAlignmentOptions::MidlineLeft, 0.0f},
                    {"Mods", 1.0f, TMPro::TextAlignmentOptions::Center, 13.5f},
                },
                "No players in lobby.",
                52.0f);

            auto resCard = createCard(gPlayerListRoot.ptr(), XcCardVariant::Surface, XcRadius::Md, 2, 2, 1.2f, "LastResultsPanel");
            gResultsPanelObj = resCard.go.ptr();
            setLayoutSize(resCard.go.ptr(), 0.0f, -1.0f, 1.0f, 32.0f, -1.0f, 1.0f);
            gLastResultsTable = createTable(
                resCard.rect.ptr(),
                {
                    {"#", 1.0f, TMPro::TextAlignmentOptions::Center, 6.0f},
                    {"Player", 2.5f, TMPro::TextAlignmentOptions::MidlineLeft, 0.0f},
                    {"Score", 1.0f, TMPro::TextAlignmentOptions::MidlineRight, 15.0f},
                    {"Acc", 1.0f, TMPro::TextAlignmentOptions::MidlineRight, 12.0f},
                },
                "No round results yet.",
                48.0f);
            resCard.go->SetActive(false);

            createText(gPlayerListRoot.ptr(), "Tap a player for map pick, voice volume & moderation",
                       XcTextStyle::Caption, TMPro::TextAlignmentOptions::Center,
                       [](const XcPalette& p) { return p.textMuted; }, false, false);
        }

        applyRightTabVisibility();
        gPlayersLastSig.clear();
        gLastResultsSig.clear();
        RefreshContent();
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcPlayerListViewController::DidActivate: {}", e.what());
    } catch (...) {
    }
}

void XCQuestUI::XcPlayerListViewController::DidDeactivate(bool, bool) {}

void XCQuestUI::XcPlayerListViewController::RefreshContent() {
    try {
        using namespace xc::quest::ui;
        if (!gPlayerListRoot.isAlive()) return;
        auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
        if (!snap.inRoom) return;

        if (gRightGlobalBoardBtn) {
            gRightGlobalBoardBtn->setInteractable(snap.selection.has_value());
        }
        if (gRightPlayerCountText.isAlive()) {
            gRightPlayerCountText->set_text(
                StringW(std::to_string(snap.players.size()) + " / " + std::to_string(snap.settings.maxPlayers)));
        }

        // Rebuild Players table only when content changes
        if (gPlayersTable) {
            std::ostringstream sig;
            sig << snap.hostPlayerId << "|" << snap.localPlayerId << "|";
            for (const auto& p : snap.players) {
                sig << p.info.playerId << ":" << p.info.name << ":" << static_cast<int>(p.info.platform)
                    << ":" << (p.isReady ? 1 : 0) << ":" << static_cast<int>(p.mapAvailability);
                if (auto pit = snap.playerPingsMs.find(p.info.playerId); pit != snap.playerPingsMs.end()) sig << ":" << pit->second;
                if (auto dit = snap.downloadPercent.find(p.info.playerId); dit != snap.downloadPercent.end()) sig << ":d" << static_cast<int>(dit->second);
                if (auto sit = snap.suggestions.find(p.info.playerId); sit != snap.suggestions.end() && sit->second.level.has_value()) {
                    sig << ":s" << sit->second.level->songName << ":" << static_cast<uint32_t>(sit->second.modifiers);
                }
                if (auto oit = snap.playerOptions.find(p.info.playerId); oit != snap.playerOptions.end()) {
                    sig << ":o" << static_cast<int>(oit->second.difficulty) << ":" << static_cast<uint32_t>(oit->second.modifiers);
                }
                sig << "|";
            }
            if (sig.str() != gPlayersLastSig) {
                gPlayersLastSig = sig.str();
                gPlayersTable->clearRows();

                for (const auto& p : snap.players) {
                    auto pCopy = p;
                    auto snapCopy = snap;
                    bool isSelf = (p.info.playerId == snap.localPlayerId);
                    bool isRoomHost = (p.info.playerId == snap.hostPlayerId);

                    auto cols = gPlayersTable->addRow(9.2f, [snapCopy, pCopy]() {
                        openPlayerModal(snapCopy, pCopy);
                    }, isSelf || isRoomHost);
                    if (cols.size() < 3) continue;

                    // Column 0 (1:1 PC): Leading Status Icon + VStack( [Platform + Bold Name], [Status - Ping caption] )
                    XcIconId statusIc = isRoomHost ? XcIconId::Crown
                                                   : (p.isReady ? XcIconId::Check : XcIconId::User);
                    XcBadgeVariant statusVar = isRoomHost ? XcBadgeVariant::Warning
                                                          : (p.isReady ? XcBadgeVariant::Success : XcBadgeVariant::Neutral);
                    std::string statusNote = isRoomHost ? "Host" : (p.isReady ? "Ready" : "Not ready");
                    if (p.mapAvailability == xc::protocol::MapAvailability::Downloading) {
                        statusIc = XcIconId::Download;
                        statusVar = XcBadgeVariant::Warning;
                        int pct = 0;
                        if (auto dit = snap.downloadPercent.find(p.info.playerId); dit != snap.downloadPercent.end()) pct = dit->second;
                        statusNote = "DL " + std::to_string(pct) + "%";
                    } else if (p.mapAvailability == xc::protocol::MapAvailability::Unavailable ||
                               p.mapAvailability == xc::protocol::MapAvailability::MissingMods) {
                        statusIc = XcIconId::Warning;
                        statusVar = XcBadgeVariant::Danger;
                        statusNote = p.mapAvailability == xc::protocol::MapAvailability::MissingMods ? "Missing mods" : "Missing map";
                    }

                    createIcon(cols[0], statusIc, 3.2f, [statusVar](const XcPalette& pal) {
                        if (statusVar == XcBadgeVariant::Warning) return pal.warning;
                        if (statusVar == XcBadgeVariant::Success) return pal.success;
                        if (statusVar == XcBadgeVariant::Danger) return pal.danger;
                        return pal.textMuted;
                    });

                    auto* nameStack = createVStack(cols[0], "NameStack", 0.0f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, true, false);
                    setLayoutSize(nameStack->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 8.2f, 8.2f, 0.0f);

                    auto* nameRow = createHStack(nameStack, "NameRow", 0.9f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
                    setLayoutSize(nameRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 4.6f, 4.6f, 0.0f);
                    XcIconId platIc = platformIcon(p.info.platform);
                    createIcon(nameRow, platIc, 2.8f, [platIc](const XcPalette& pal) {
                        return platIc == XcIconId::Meta ? pal.accentSecondary : pal.textSecondary;
                    });
                    auto* nameTxt = createText(nameRow, p.info.name.empty() ? ("Player " + std::to_string(p.info.playerId)) : p.info.name,
                                               XcTextStyle::Body, TMPro::TextAlignmentOptions::MidlineLeft,
                                               [](const XcPalette& pal) { return pal.textPrimary; },
                                               false, true);
                    if (nameTxt) setLayoutSize(nameTxt->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 0.0f);

                    std::string subLine = statusNote;
                    if (auto pit = snap.playerPingsMs.find(p.info.playerId); pit != snap.playerPingsMs.end() && pit->second > 0) {
                        subLine += " - " + std::to_string(static_cast<int>(pit->second)) + "ms";
                    }
                    auto* subTxt = createText(nameStack, subLine, XcTextStyle::Caption, TMPro::TextAlignmentOptions::MidlineLeft,
                                              [statusVar](const XcPalette& pal) {
                                                  if (statusVar == XcBadgeVariant::Warning) return pal.warning;
                                                  if (statusVar == XcBadgeVariant::Danger) return pal.danger;
                                                  return pal.textMuted;
                                              },
                                              false, false);
                    if (subTxt) setLayoutSize(subTxt->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 0.0f);

                    // Column 1 (1:1 PC): 2-line Suggested / Active Map + Difficulty subtitle
                    std::string songLine = "-";
                    std::string mapSub;
                    if (auto sit = snap.suggestions.find(p.info.playerId);
                        sit != snap.suggestions.end() && sit->second.level.has_value()) {
                        songLine = sit->second.level->songName.empty() ? sit->second.level->level.levelId : sit->second.level->songName;
                        mapSub = difficultyName(sit->second.level->level.difficulty);
                    } else if (isRoomHost && snap.selection.has_value()) {
                        songLine = snap.selection->songName.empty() ? snap.selection->level.levelId : snap.selection->songName;
                        mapSub = difficultyName(snap.selection->level.difficulty);
                    }
                    if (snap.settings.perPlayerDifficulty) {
                        if (auto oit = snap.playerOptions.find(p.info.playerId);
                            oit != snap.playerOptions.end() && oit->second.hasDifficulty) {
                            mapSub = difficultyName(oit->second.difficulty);
                        }
                    }

                    auto* mapStack = createVStack(cols[1], "MapStack", 0.0f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, true, false);
                    setLayoutSize(mapStack->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 8.2f, 8.2f, 0.0f);
                    auto* songTxt = createText(mapStack, songLine, XcTextStyle::Body, TMPro::TextAlignmentOptions::MidlineLeft,
                                               [songLine](const XcPalette& pal) {
                                                   return songLine == "-" ? pal.textMuted : pal.textPrimary;
                                               },
                                               false, false);
                    if (songTxt) setLayoutSize(songTxt->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 0.0f);
                    if (!mapSub.empty()) {
                        auto* diffSubTxt = createText(mapStack, mapSub, XcTextStyle::Caption, TMPro::TextAlignmentOptions::MidlineLeft,
                                                      [](const XcPalette& pal) { return pal.textMuted; }, false, false);
                        if (diffSubTxt) setLayoutSize(diffSubTxt->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 0.0f);
                    }

                    // Column 2: Modifiers (recolored game icons + short text fallback)
                    xc::protocol::ModifierFlags mFlags = xc::protocol::ModifierFlags::None;
                    xc::protocol::SongSpeed mSpeed = xc::protocol::SongSpeed::Normal;
                    if (auto oit = snap.playerOptions.find(p.info.playerId);
                        oit != snap.playerOptions.end() && oit->second.hasModifiers) {
                        mFlags = oit->second.modifiers;
                    } else if (auto sit = snap.suggestions.find(p.info.playerId);
                               sit != snap.suggestions.end() && sit->second.hasModifiers) {
                        mFlags = sit->second.modifiers;
                        mSpeed = sit->second.songSpeed;
                    } else if (isRoomHost && snap.selection.has_value()) {
                        mFlags = snap.selection->modifiers;
                        mSpeed = snap.selection->songSpeed;
                    }
                    auto icons = collectModifierIcons(mFlags, mSpeed);
                    if (icons.empty()) {
                        createText(cols[2], "-", XcTextStyle::Caption, TMPro::TextAlignmentOptions::MidlineRight,
                                   [](const XcPalette& pal) { return pal.textMuted; }, false, false);
                    } else {
                        createSpacer(cols[2], 1.0f, 0.0f);
                        int shown = 0;
                        for (const auto& [ic, tip] : icons) {
                            if (shown++ >= 4) break;
                            auto* img = createIcon(cols[2], ic, 2.9f, [](const XcPalette& pal) { return pal.accentSecondary; });
                            if (img) setTooltip(img->get_gameObject().ptr(), tip);
                        }
                    }
                }
                gPlayersTable->finalizeRows(!snap.players.empty());
            }
        }

        // Rebuild Last Results table when results change
        if (gLastResultsTable) {
            std::ostringstream rsig;
            if (snap.lastResults.has_value()) {
                for (const auto& r : snap.lastResults->results) {
                    rsig << r.playerId << ":" << r.score << ":" << r.accuracyBasisPoints << "|";
                }
            }
            if (rsig.str() != gLastResultsSig) {
                gLastResultsSig = rsig.str();
                gLastResultsTable->clearRows();
                bool has = snap.lastResults.has_value() && !snap.lastResults->results.empty();
                if (has) {
                    auto rows = snap.lastResults->results;
                    std::sort(rows.begin(), rows.end(), [](const auto& a, const auto& b) {
                        return a.score > b.score;
                    });
                    for (size_t i = 0; i < rows.size(); ++i) {
                        const auto& r = rows[i];
                        std::string name = !r.playerName.empty() ? r.playerName : ("Player " + std::to_string(r.playerId));
                        auto cols = gLastResultsTable->addRow(6.8f, nullptr, r.playerId == snap.localPlayerId);
                        if (cols.size() < 4) continue;
                        createText(cols[0], std::to_string(i + 1), XcTextStyle::Label, TMPro::TextAlignmentOptions::Center,
                                   [i](const XcPalette& pal) { return i == 0 ? pal.warning : pal.textSecondary; }, false, true);
                        createText(cols[1], name, XcTextStyle::Body, TMPro::TextAlignmentOptions::MidlineLeft,
                                   [](const XcPalette& pal) { return pal.textPrimary; }, false, r.playerId == snap.localPlayerId);
                        createText(cols[2], std::to_string(r.score), XcTextStyle::Body, TMPro::TextAlignmentOptions::MidlineRight,
                                   [](const XcPalette& pal) { return pal.accentSecondary; }, false, true);
                        char accBuf[16];
                        std::snprintf(accBuf, sizeof(accBuf), "%.1f%%", static_cast<float>(r.accuracyBasisPoints) / 100.0f);
                        createText(cols[3], accBuf, XcTextStyle::Caption, TMPro::TextAlignmentOptions::MidlineRight,
                                   [](const XcPalette& pal) { return pal.success; }, false, true);
                    }
                }
                gLastResultsTable->finalizeRows(has);
            }
        }
    } catch (const std::exception& e) {
        xc::quest::ui::UiLog.error("XcPlayerListViewController::RefreshContent: {}", e.what());
    } catch (...) {
    }
}

// ============================================================================
// XcResultsViewController (Glassy fallback if native MultiplayerResultsVC unavailable)
// ============================================================================

void XCQuestUI::XcResultsViewController::DidActivate(bool firstActivation, bool, bool) {
    try {
        using namespace xc::quest::ui;
        if (firstActivation || !gFallbackResultsRoot.isAlive()) {
            gFallbackResultsRoot = createViewRoot(this, XcScreenSide::Center, 3.0f, 2.0f, 1.8f);
            auto hdr = createCard(gFallbackResultsRoot.ptr(), XcCardVariant::Surface, XcRadius::Md, 3, 2, 1.0f, "ResultsHeader");
            auto* row = createHStack(hdr.rect.ptr(), "Row", 1.6f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
            createIcon(row, XcIconId::Crown, 4.0f, [](const XcPalette& p) { return p.warning; });
            gFallbackResultsSongText = createText(row, "Round Results", XcTextStyle::Title, TMPro::TextAlignmentOptions::MidlineLeft,
                                                  [](const XcPalette& p) { return p.textPrimary; }, false, true);
            createSpacer(row, 1.0f, 0.0f);
            auto contBtn = createButton(row, "Back to Lobby", XcButtonVariant::Primary, XcButtonSize::Md, XcIconId::Check,
                                        []() {
                                            xc::quest::MultiplayerBridge::instance().clearPendingResults();
                                            navigateTo(XcPage::MpLobby);
                                        });
            setLayoutSize(contBtn->go.ptr(), 28.0f, 28.0f, 0.0f, 7.2f, 7.2f, 0.0f);

            gFallbackResultsTable = createTable(
                gFallbackResultsRoot.ptr(),
                {
                    {"Rank", 0.7f, TMPro::TextAlignmentOptions::Center},
                    {"Player", 2.4f, TMPro::TextAlignmentOptions::MidlineLeft},
                    {"Score", 1.5f, TMPro::TextAlignmentOptions::MidlineRight},
                    {"Accuracy", 1.2f, TMPro::TextAlignmentOptions::MidlineRight},
                },
                "No results available.",
                48.0f);
        }
        RefreshContent();
    } catch (...) {
    }
}

void XCQuestUI::XcResultsViewController::RefreshContent() {
    try {
        using namespace xc::quest::ui;
        if (!gFallbackResultsTable) return;
        auto snap = xc::quest::MultiplayerBridge::instance().roomSnapshot();
        gFallbackResultsTable->clearRows();
        bool has = snap.lastResults.has_value() && !snap.lastResults->results.empty();
        if (has) {
            auto rows = snap.lastResults->results;
            std::sort(rows.begin(), rows.end(), [](const auto& a, const auto& b) {
                return a.score > b.score;
            });
            for (size_t i = 0; i < rows.size(); ++i) {
                const auto& r = rows[i];
                std::string name = !r.playerName.empty() ? r.playerName : ("Player " + std::to_string(r.playerId));
                auto cols = gFallbackResultsTable->addRow(7.2f, nullptr, r.playerId == snap.localPlayerId);
                if (cols.size() < 4) continue;
                createText(cols[0], "#" + std::to_string(i + 1), XcTextStyle::Label, TMPro::TextAlignmentOptions::Center,
                           [i](const XcPalette& pal) { return i == 0 ? pal.warning : pal.textPrimary; }, false, true);
                createText(cols[1], name, XcTextStyle::Label, TMPro::TextAlignmentOptions::MidlineLeft,
                           [](const XcPalette& pal) { return pal.textPrimary; }, false, true);
                createText(cols[2], std::to_string(r.score), XcTextStyle::Label, TMPro::TextAlignmentOptions::MidlineRight,
                           [](const XcPalette& pal) { return pal.accentSecondary; }, false, true);
                char accBuf[16];
                std::snprintf(accBuf, sizeof(accBuf), "%.2f%%", static_cast<float>(r.accuracyBasisPoints) / 100.0f);
                createText(cols[3], accBuf, XcTextStyle::Body, TMPro::TextAlignmentOptions::MidlineRight,
                           [](const XcPalette& pal) { return pal.success; }, false, true);
            }
        }
        gFallbackResultsTable->finalizeRows(has);
    } catch (...) {
    }
}
