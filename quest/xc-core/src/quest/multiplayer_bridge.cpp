#include "quest/multiplayer_bridge.hpp"

#include <algorithm>
#include <array>
#include <atomic>
#include <cctype>
#include <chrono>
#include <cmath>
#include <exception>
#include <filesystem>
#include <memory>
#include <mutex>
#include <optional>
#include <sstream>
#include <string>
#include <string_view>
#include <thread>
#include <unordered_map>
#include <vector>

#include "GlobalNamespace/AudioTimeSyncController.hpp"
#include "GlobalNamespace/BeatmapCharacteristicSO.hpp"
#include "GlobalNamespace/BeatmapDifficulty.hpp"
#include "GlobalNamespace/BeatmapKey.hpp"
#include "GlobalNamespace/BeatmapLevel.hpp"
#include "GlobalNamespace/BeatmapLevelsModel.hpp"
#include "GlobalNamespace/ColorScheme.hpp"
#include "GlobalNamespace/ColorSchemesSettings.hpp"
#include "GlobalNamespace/ComboController.hpp"
#include "GlobalNamespace/EnvironmentsListModel.hpp"
#include "GlobalNamespace/GameEnergyCounter.hpp"
#include "GlobalNamespace/GameplayModifiers.hpp"
#include "GlobalNamespace/LevelCompletionResults.hpp"
#include "GlobalNamespace/MainFlowCoordinator.hpp"
#include "GlobalNamespace/MenuTransitionsHelper.hpp"
#include "GlobalNamespace/OverrideEnvironmentSettings.hpp"
#include "GlobalNamespace/PlayerData.hpp"
#include "GlobalNamespace/PlayerDataModel.hpp"
#include "GlobalNamespace/PlayerSpecificSettings.hpp"
#include "GlobalNamespace/PlayerTransforms.hpp"
#include "GlobalNamespace/RecordingToolManager.hpp"
#include "GlobalNamespace/ScoreController.hpp"
#include "GlobalNamespace/StandardLevelScenesTransitionSetupDataSO.hpp"
#include "System/Action.hpp"
#include "System/Action_1.hpp"
#include "System/Action_2.hpp"
#include "System/Nullable_1.hpp"
#include "TMPro/TextAlignmentOptions.hpp"
#include "TMPro/TextMeshPro.hpp"
#include "UnityEngine/Color.hpp"
#include "UnityEngine/GameObject.hpp"
#include "UnityEngine/Material.hpp"
#include "UnityEngine/MeshRenderer.hpp"
#include "UnityEngine/Object.hpp"
#include "UnityEngine/PrimitiveType.hpp"
#include "UnityEngine/Quaternion.hpp"
#include "UnityEngine/Transform.hpp"
#include "UnityEngine/Vector3.hpp"
#include "Zenject/DiContainer.hpp"
#include "beatsaber-hook/shared/utils/typedefs-wrappers.hpp"
#include "bsml/shared/BSML-Lite.hpp"
#include "bsml/shared/BSML/MainThreadScheduler.hpp"
#include "bsml/shared/Helpers/getters.hpp"
#include "custom-types/shared/delegate.hpp"
#include "paper2_scotland2/shared/logger.hpp"
#include "songcore/shared/SongCore.hpp"

#include "quest/web_utils_http.hpp"
#include "xc/core/module.hpp"
#include "xc/core/runtime.hpp"
#include "xc/multiplayer/multiplayer_config.hpp"
#include "xc/multiplayer/multiplayer_session.hpp"
#include "xc/multiplayer/zip_extractor.hpp"

namespace xc::quest {
namespace {

constexpr auto MLog = Paper::ConstLoggerContext("XC.Multiplayer");

std::unique_ptr<xc::multiplayer::MultiplayerSession> gMpSession;
std::string gMpConfigPath;
bool gMpBooted = false;
bool gMpEnabled = true;

// UI state (main-thread only).
SafePtrUnity<HMUI::ViewController> gMpViewController;
SafePtrUnity<UnityEngine::GameObject> gMpContentRoot;
SafePtrUnity<HMUI::CurvedTextMeshPro> gMpHeaderText;
SafePtrUnity<HMUI::CurvedTextMeshPro> gMpSongText;
SafePtrUnity<HMUI::CurvedTextMeshPro> gMpPlayersText;
SafePtrUnity<HMUI::CurvedTextMeshPro> gMpResultsText;
SafePtrUnity<HMUI::CurvedTextMeshPro> gMpNoticeText;
SafePtrUnity<UnityEngine::UI::Button> gMpReadyButton;

SafePtrUnity<BSML::ModalView> gActiveModal;

std::string gJoinCodeInput;
std::string gSongSearchQuery;
std::string gUiNotice;
bool gUiNeedsRebuild = false;
bool gLastUiInRoom = false;
xc::protocol::RoomPhase gLastUiPhase = xc::protocol::RoomPhase::Lobby;
std::chrono::steady_clock::time_point gLastUiRefresh{};

// Map download worker state.
std::string gLastCheckedLevelId;
std::string gActiveDownloadHash;
std::atomic<bool> gDownloadCancel{false};
std::atomic<bool> gDownloadInFlight{false};
std::string gPendingMapShareHash;

// Synchronized gameplay state (main-thread only!).
bool gInGameplay = false;
bool gWaitingForStart = false;
bool gSongStarted = false;
int64_t gLocalStartMonoMs = 0;
std::optional<xc::protocol::LoadLevelPacket> gPendingLoadLevel;

SafePtrUnity<GlobalNamespace::AudioTimeSyncController> gAudioSync;
SafePtrUnity<GlobalNamespace::ScoreController> gScoreController;
SafePtrUnity<GlobalNamespace::ComboController> gComboController;
SafePtrUnity<GlobalNamespace::GameEnergyCounter> gEnergyCounter;
SafePtrUnity<GlobalNamespace::PlayerTransforms> gPlayerTransforms;

SafePtrUnity<UnityEngine::GameObject> gCountdownRoot;
SafePtrUnity<TMPro::TextMeshPro> gCountdownText;
SafePtrUnity<UnityEngine::GameObject> gLiveHudRoot;
SafePtrUnity<TMPro::TextMeshPro> gLiveHudText;

struct RemoteAvatarObjects {
    SafePtrUnity<UnityEngine::GameObject> root;
    SafePtrUnity<UnityEngine::Transform> head;
    SafePtrUnity<UnityEngine::Transform> leftHand;
    SafePtrUnity<UnityEngine::Transform> rightHand;
    SafePtrUnity<TMPro::TextMeshPro> nameTag;
};
std::unordered_map<int32_t, RemoteAvatarObjects> gRemoteAvatars;
std::unordered_map<int32_t, xc::protocol::PlayerPose> gLatestPoses;

int64_t gLastScoreSendMs = 0;
int64_t gLastPoseSendMs = 0;
int64_t gLastHudUpdateMs = 0;

class QuestMultiplayerModule final : public xc::core::IXcModule {
public:
    std::string id() const override { return "XC.Multiplayer"; }
    std::string displayName() const override { return "Multiplayer"; }
    std::string version() const override { return VERSION; }
    std::string description() const override { return "Crossplay ENet multiplayer (PC + Quest)"; }

    std::string statusText() const override {
        return MultiplayerBridge::instance().statusSummary();
    }

    void onEnable() override {
        gMpEnabled = true;
    }

    void onDisable() override {
        gMpEnabled = false;
        if (gMpSession) {
            gMpSession->leaveRoom();
        }
    }
};

std::string extractCustomHash(const std::string& levelId) {
    static constexpr std::string_view kPrefix = "custom_level_";
    if (levelId.size() < kPrefix.size() + 40) {
        return {};
    }
    if (levelId.compare(0, kPrefix.size(), kPrefix) != 0) {
        return {};
    }
    std::string hash = levelId.substr(kPrefix.size(), 40);
    for (char& c : hash) {
        if (!std::isxdigit(static_cast<unsigned char>(c))) {
            return {};
        }
        c = static_cast<char>(std::toupper(static_cast<unsigned char>(c)));
    }
    return hash;
}

const char* difficultyName(xc::protocol::Difficulty d) noexcept {
    switch (d) {
        case xc::protocol::Difficulty::Easy: return "Easy";
        case xc::protocol::Difficulty::Normal: return "Normal";
        case xc::protocol::Difficulty::Hard: return "Hard";
        case xc::protocol::Difficulty::Expert: return "Expert";
        case xc::protocol::Difficulty::ExpertPlus: return "Expert+";
        default: return "Normal";
    }
}

const char* phaseName(xc::protocol::RoomPhase p) noexcept {
    switch (p) {
        case xc::protocol::RoomPhase::Lobby: return "Lobby";
        case xc::protocol::RoomPhase::Loading: return "Loading";
        case xc::protocol::RoomPhase::Playing: return "Playing";
        default: return "Lobby";
    }
}

GlobalNamespace::BeatmapDifficulty toBeatmapDifficulty(xc::protocol::Difficulty d) noexcept {
    switch (d) {
        case xc::protocol::Difficulty::Easy: return GlobalNamespace::BeatmapDifficulty::Easy;
        case xc::protocol::Difficulty::Normal: return GlobalNamespace::BeatmapDifficulty::Normal;
        case xc::protocol::Difficulty::Hard: return GlobalNamespace::BeatmapDifficulty::Hard;
        case xc::protocol::Difficulty::Expert: return GlobalNamespace::BeatmapDifficulty::Expert;
        case xc::protocol::Difficulty::ExpertPlus: return GlobalNamespace::BeatmapDifficulty::ExpertPlus;
        default: return GlobalNamespace::BeatmapDifficulty::Normal;
    }
}

GlobalNamespace::BeatmapLevel* findBeatmapLevel(const std::string& levelId) noexcept {
    try {
        if (auto* custom = SongCore::API::Loading::GetLevelByLevelID(levelId)) {
            return custom;
        }
        std::string hash = extractCustomHash(levelId);
        if (!hash.empty()) {
            if (auto* byHash = SongCore::API::Loading::GetLevelByHash(hash)) {
                return byHash;
            }
        }
        auto* mainFlow = BSML::Helpers::GetMainFlowCoordinator();
        if (mainFlow && mainFlow->_beatmapLevelsModel) {
            return mainFlow->_beatmapLevelsModel->GetBeatmapLevel(levelId);
        }
    } catch (const std::exception& e) {
        MLog.error("findBeatmapLevel exception: {}", e.what());
    } catch (...) {
    }
    return nullptr;
}

GlobalNamespace::GameplayModifiers* buildModifiers(xc::protocol::ModifierFlags flags,
                                                   xc::protocol::SongSpeed speed) noexcept {
    using GM = GlobalNamespace::GameplayModifiers;
    using Energy = GlobalNamespace::GameplayModifiers_EnergyType;
    using Obs = GlobalNamespace::GameplayModifiers_EnabledObstacleType;
    using Speed = GlobalNamespace::GameplayModifiers_SongSpeed;

    auto has = [flags](xc::protocol::ModifierFlags bit) {
        return (static_cast<uint32_t>(flags) & static_cast<uint32_t>(bit)) != 0;
    };

    Energy energyType = has(xc::protocol::ModifierFlags::BatteryEnergy) ? Energy::Battery : Energy::Bar;
    Obs obsType = has(xc::protocol::ModifierFlags::NoWalls) ? Obs::NoObstacles : Obs::All;
    Speed gmSpeed = Speed::Normal;
    switch (speed) {
        case xc::protocol::SongSpeed::Slower: gmSpeed = Speed::Slower; break;
        case xc::protocol::SongSpeed::Faster: gmSpeed = Speed::Faster; break;
        case xc::protocol::SongSpeed::SuperFast: gmSpeed = Speed::SuperFast; break;
        case xc::protocol::SongSpeed::Normal:
        default: gmSpeed = Speed::Normal; break;
    }

    return GM::New_ctor(
        energyType,
        has(xc::protocol::ModifierFlags::NoFail),
        has(xc::protocol::ModifierFlags::InstaFail),
        false,
        obsType,
        has(xc::protocol::ModifierFlags::NoBombs),
        false,
        has(xc::protocol::ModifierFlags::StrictAngles),
        has(xc::protocol::ModifierFlags::DisappearingArrows),
        gmSpeed,
        has(xc::protocol::ModifierFlags::NoArrows),
        has(xc::protocol::ModifierFlags::GhostNotes),
        has(xc::protocol::ModifierFlags::ProMode),
        has(xc::protocol::ModifierFlags::ZenMode),
        has(xc::protocol::ModifierFlags::SmallNotes));
}

void destroyObjectSafe(SafePtrUnity<UnityEngine::GameObject>& obj) noexcept {
    try {
        if (obj.isAlive()) {
            UnityEngine::Object::Destroy(obj.ptr());
        }
        obj = nullptr;
    } catch (...) {
    }
}

void closeActiveModal() noexcept {
    try {
        if (gActiveModal.isAlive()) {
            gActiveModal->Hide();
            UnityEngine::Object::Destroy(gActiveModal->get_gameObject());
        }
        gActiveModal = nullptr;
    } catch (...) {
    }
}

UnityEngine::GameObject* createColoredPrimitive(UnityEngine::PrimitiveType type,
                                                UnityEngine::Transform* parent,
                                                UnityEngine::Vector3 localScale,
                                                UnityEngine::Color color) noexcept {
    try {
        auto go = UnityEngine::GameObject::CreatePrimitive(type);
        if (!go) return nullptr;
        go->get_transform()->SetParent(parent, false);
        go->get_transform()->set_localScale(localScale);
        auto* renderer = go->GetComponent<UnityEngine::MeshRenderer*>();
        if (renderer) {
            if (auto* mat = BSML::Helpers::GetUINoGlowMat()) {
                auto* instMat = UnityEngine::Material::New_ctor(mat);
                instMat->set_color(color);
                renderer->set_material(instMat);
            }
        }
        return go.ptr();
    } catch (...) {
        return nullptr;
    }
}

std::string toLowerCopy(std::string s) {
    for (char& c : s) {
        c = static_cast<char>(std::tolower(static_cast<unsigned char>(c)));
    }
    return s;
}

}  // namespace

MultiplayerBridge& MultiplayerBridge::instance() noexcept {
    static MultiplayerBridge inst;
    return inst;
}

void MultiplayerBridge::registerModule(const std::string& configDir) noexcept {
    try {
        Paper::Logger::RegisterFileContextId(MLog.tag);
        gMpConfigPath = configDir.empty()
            ? "/sdcard/ModData/com.beatgames.beatsaber/Configs/XC.Multiplayer.json"
            : (configDir + "/XC.Multiplayer.json");

        auto cfg = xc::multiplayer::loadMultiplayerConfig(gMpConfigPath);
        xc::multiplayer::saveMultiplayerConfig(gMpConfigPath, cfg);

        auto http = createWebUtilsHttpTransport();
        gMpSession = std::make_unique<xc::multiplayer::MultiplayerSession>(
            cfg, std::move(http), &xc::core::Runtime::instance().roomContext());

        xc::multiplayer::SessionCallbacks cbs;
        cbs.onRoomStateChanged = [](const xc::multiplayer::RoomSnapshot&) {
            MultiplayerBridge::instance().onRoomStateChanged();
        };
        cbs.onLoadLevel = [](const xc::protocol::LoadLevelPacket& pkt) {
            MultiplayerBridge::instance().onLoadLevel(&pkt);
        };
        cbs.onLevelStart = [](const xc::protocol::LevelStartPacket&, int64_t localStartMonoMs) {
            MultiplayerBridge::instance().onLevelStart(localStartMonoMs);
        };
        cbs.onPlayerPose = [](const xc::protocol::PlayerPosePacket& pkt) {
            gLatestPoses[pkt.playerId] = pkt.pose;
        };
        cbs.onResults = [](const xc::protocol::ResultsPacket&) {
            MultiplayerBridge::instance().onResults();
        };
        cbs.onMapShareStatus = [](const xc::protocol::MapShareStatusPacket& pkt) {
            if (!pkt.available || pkt.hash.empty()) {
                return;
            }
            if (!gDownloadInFlight.load(std::memory_order_acquire) && gPendingMapShareHash == pkt.hash) {
                gPendingMapShareHash.clear();
                std::string levelId = "custom_level_" + pkt.hash;
                MultiplayerBridge::instance().startDownloadForSelection(levelId, pkt.hash);
            }
        };
        cbs.onError = [](const std::string& err) {
            MLog.warn("MultiplayerSession error: {}", err);
            gUiNotice = "Error: " + err;
            if (!gInGameplay) {
                MultiplayerBridge::instance().refreshDynamicLabels();
            }
        };
        gMpSession->setCallbacks(std::move(cbs));

        auto mod = std::make_shared<QuestMultiplayerModule>();
        xc::core::Runtime::instance().registerModule(mod);
        MLog.info("XC.Multiplayer module registered (server={})", cfg.serverUrl);
    } catch (const std::exception& e) {
        MLog.error("Failed registering XC.Multiplayer: {}", e.what());
    } catch (...) {
        MLog.error("Unknown error registering XC.Multiplayer");
    }
}

void MultiplayerBridge::startAfterBoot(std::string userId, std::string userName) noexcept {
    try {
        gMpBooted = true;
        setLocalUser(userId, userName);
        MLog.info("XC.Multiplayer ready post-boot (user={})", userName);
    } catch (...) {
    }
}

void MultiplayerBridge::setLocalUser(const std::string& userId, const std::string& userName) noexcept {
    try {
        if (!gMpSession) return;
        xc::multiplayer::PlayerIdentity id;
        id.userId = userId.empty() ? "quest-user" : userId;
        id.userName = userName.empty() ? "QuestPlayer" : userName;
        id.platform = xc::protocol::Platform::Oculus;
        id.modVersion = VERSION;
        gMpSession->setIdentity(std::move(id));
    } catch (...) {
    }
}

std::string MultiplayerBridge::statusSummary() const noexcept {
    if (!gMpSession) return "Not initialized";
    if (!gMpEnabled) return "Disabled";
    auto snap = gMpSession->snapshot();
    if (snap.inRoom) {
        return "Room " + snap.roomCode + " (" + phaseName(snap.phase) + ", " +
               std::to_string(snap.players.size()) + " players, " +
               std::to_string(snap.rttMs) + " ms)";
    }
    if (snap.connectionState == xc::multiplayer::ConnectionState::Connecting ||
        snap.connectionState == xc::multiplayer::ConnectionState::Handshaking) {
        return "Connecting...";
    }
    return "Ready (" + gMpSession->config().serverUrl + ")";
}

void MultiplayerBridge::tickMainThread() noexcept {
    try {
        if (!gMpSession || !gMpBooted) {
            return;
        }

        // Keep ServerUrl in sync if changed in XC Core.
        auto coreCfg = xc::core::Runtime::instance().configSnapshot();
        if (gMpSession->config().serverUrl != coreCfg.serverUrl) {
            auto mpCfg = gMpSession->config();
            mpCfg.serverUrl = coreCfg.serverUrl;
            gMpSession->setConfig(mpCfg);
            if (!gMpConfigPath.empty()) {
                xc::multiplayer::saveMultiplayerConfig(gMpConfigPath, mpCfg);
            }
        }

        gMpSession->tick();

        if (gInGameplay) {
            tickGameplay();
            return;
        }

        // Deferred UI rebuilds only happen when menu ViewController is active & not in gameplay.
        if (gUiNeedsRebuild && gMpViewController.isAlive() && gMpViewController->get_isActiveAndEnabled()) {
            gUiNeedsRebuild = false;
            rebuildMultiplayerUi();
        } else {
            auto now = std::chrono::steady_clock::now();
            if (now - gLastUiRefresh >= std::chrono::milliseconds(300)) {
                gLastUiRefresh = now;
                refreshDynamicLabels();
            }
        }
    } catch (const std::exception& e) {
        MLog.error("XC.Multiplayer tickMainThread exception: {}", e.what());
    } catch (...) {
    }
}

void MultiplayerBridge::onGameDidRestart() noexcept {
    try {
        cancelActiveDownload();
        cleanupGameplayObjects();
        gMpViewController = nullptr;
        gMpContentRoot = nullptr;
        gMpHeaderText = nullptr;
        gMpSongText = nullptr;
        gMpPlayersText = nullptr;
        gMpResultsText = nullptr;
        gMpNoticeText = nullptr;
        gMpReadyButton = nullptr;
        gActiveModal = nullptr;
    } catch (...) {
    }
}

void MultiplayerBridge::onRoomStateChanged() noexcept {
    if (!gMpSession) return;
    auto snap = gMpSession->snapshot();

    // If Host stopped the round while we are still playing, cleanly exit back to lobby!
    if (gInGameplay && snap.inRoom && snap.phase == xc::protocol::RoomPhase::Lobby) {
        MLog.info("Room returned to Lobby during gameplay -> stopping standard level");
        cleanupGameplayObjects();
        if (auto* mainFlow = BSML::Helpers::GetMainFlowCoordinator()) {
            if (mainFlow->_menuTransitionsHelper) {
                mainFlow->_menuTransitionsHelper->StopStandardLevel();
            }
        }
        gInGameplay = false;
    }

    ensureMapAvailability();

    if (snap.inRoom != gLastUiInRoom || snap.phase != gLastUiPhase) {
        gLastUiInRoom = snap.inRoom;
        gLastUiPhase = snap.phase;
        gUiNeedsRebuild = true;
    } else if (!gInGameplay) {
        refreshDynamicLabels();
    }
}

void MultiplayerBridge::ensureMapAvailability() noexcept {
    if (!gMpSession) return;
    auto snap = gMpSession->snapshot();
    if (!snap.inRoom || !snap.selection.has_value()) {
        gLastCheckedLevelId.clear();
        return;
    }

    const std::string& levelId = snap.selection->level.levelId;
    if (levelId.empty()) return;

    auto* existing = findBeatmapLevel(levelId);
    if (existing != nullptr) {
        gLastCheckedLevelId = levelId;
        gMpSession->setMapAvailability(xc::protocol::MapAvailability::Ready);
        return;
    }

    if (levelId == gLastCheckedLevelId && gDownloadInFlight.load(std::memory_order_acquire)) {
        return;
    }
    gLastCheckedLevelId = levelId;

    std::string hash = extractCustomHash(levelId);
    if (hash.empty()) {
        gMpSession->setMapAvailability(xc::protocol::MapAvailability::Unavailable);
        return;
    }

    startDownloadForSelection(levelId, hash);
}

void MultiplayerBridge::cancelActiveDownload() noexcept {
    gDownloadCancel.store(true, std::memory_order_release);
}

void MultiplayerBridge::startDownloadForSelection(std::string levelId, std::string hash) noexcept {
    bool expected = false;
    if (!gDownloadInFlight.compare_exchange_strong(expected, true)) {
        return;
    }
    gDownloadCancel.store(false, std::memory_order_release);
    gActiveDownloadHash = hash;
    gMpSession->setMapAvailability(xc::protocol::MapAvailability::Downloading);
    gMpSession->sendMapProgress(0);

    std::string serverUrl = gMpSession->config().serverUrl;
    std::string customRoot = SongCore::API::Loading::GetPreferredCustomLevelPath().string();
    if (customRoot.empty()) {
        customRoot = "/sdcard/ModData/com.beatgames.beatsaber/Mods/SongCore/CustomLevels";
    }

    MLog.info("Starting background map download for hash={}", hash);

    std::thread([levelId = std::move(levelId), hash = std::move(hash), serverUrl = std::move(serverUrl),
                 customRoot = std::move(customRoot)]() {
        bool downloaded = false;
        bool tryMapShare = false;
        std::string destDir;
        std::string tmpZip = customRoot + "/.xc_dl_" + hash + ".zip";

        try {
            auto http = createWebUtilsHttpTransport();
            xc::multiplayer::RestClient rest(http);

            auto onProgress = [](uint64_t done, uint64_t total) {
                if (total == 0) return;
                uint8_t pct = static_cast<uint8_t>(std::min<uint64_t>(99, (done * 100) / total));
                BSML::MainThreadScheduler::Schedule([pct]() {
                    if (gMpSession) gMpSession->sendMapProgress(pct);
                });
            };

            auto bsInfo = rest.getBeatSaverMapByHash(hash);
            if (bsInfo && !bsInfo.value.downloadUrl.empty()) {
                auto dl = rest.downloadBeatSaverZip(bsInfo.value.downloadUrl, tmpZip, onProgress, &gDownloadCancel);
                if (dl) {
                    std::string folder = xc::multiplayer::RestClient::buildBeatSaverFolderName(bsInfo.value);
                    destDir = customRoot + "/" + folder;
                    xc::multiplayer::ZipExtractOptions opts;
                    opts.flatOnly = false;
                    auto ex = xc::multiplayer::extractZipToDirectory(tmpZip, destDir, opts);
                    downloaded = ex.ok;
                    if (!ex.ok) {
                        MLog.warn("BeatSaver ZIP extract failed for {}: {}", hash, ex.error);
                    }
                }
            } else {
                // Fallback: try server MapShare directly, or ask server to request upload from host.
                auto shared = rest.downloadSharedMap(serverUrl, hash, tmpZip, onProgress, &gDownloadCancel);
                if (shared) {
                    destDir = customRoot + "/xc_shared_" + hash;
                    xc::multiplayer::ZipExtractOptions opts;
                    opts.flatOnly = true;
                    opts.enforceSharedMapRules = true;
                    auto ex = xc::multiplayer::extractZipToDirectory(tmpZip, destDir, opts);
                    downloaded = ex.ok;
                    if (!ex.ok) {
                        MLog.warn("MapShare ZIP extract failed for {}: {}", hash, ex.error);
                    }
                } else {
                    tryMapShare = true;
                }
            }
        } catch (const std::exception& e) {
            MLog.error("Map download exception: {}", e.what());
        } catch (...) {
        }

        std::error_code ec;
        std::filesystem::remove(tmpZip, ec);
        gDownloadInFlight.store(false, std::memory_order_release);

        BSML::MainThreadScheduler::Schedule([levelId, hash, downloaded, tryMapShare]() {
            if (!gMpSession) return;
            if (downloaded) {
                MLog.info("Map {} downloaded & extracted -> refreshing SongCore", hash);
                gMpSession->sendMapProgress(100);
                SongCore::API::Loading::RefreshSongs(false);
                BSML::MainThreadScheduler::ScheduleAfterTime(1.5f, [levelId]() {
                    if (!gMpSession) return;
                    if (findBeatmapLevel(levelId) != nullptr) {
                        gMpSession->setMapAvailability(xc::protocol::MapAvailability::Ready);
                    } else {
                        gMpSession->setMapAvailability(xc::protocol::MapAvailability::Unavailable);
                    }
                });
            } else if (tryMapShare) {
                MLog.info("BeatSaver miss for {} -> requesting server MapShare", hash);
                gPendingMapShareHash = hash;
                gMpSession->requestMapShare(hash);
            } else {
                gMpSession->setMapAvailability(xc::protocol::MapAvailability::Unavailable);
            }
        });
    }).detach();
}

void MultiplayerBridge::onLoadLevel(const void* loadPacketPtr) noexcept {
    if (!loadPacketPtr || !gMpSession) return;
    gPendingLoadLevel = *static_cast<const xc::protocol::LoadLevelPacket*>(loadPacketPtr);
    MLog.info("Received LoadLevel: {} [{}]",
              gPendingLoadLevel->selection.songName,
              difficultyName(gPendingLoadLevel->selection.level.difficulty));
    launchSynchronizedLevel();
}

void MultiplayerBridge::launchSynchronizedLevel() noexcept {
    try {
        if (!gPendingLoadLevel.has_value() || !gMpSession) return;
        const auto& sel = gPendingLoadLevel->selection;

        auto* mainFlow = BSML::Helpers::GetMainFlowCoordinator();
        if (!mainFlow || !mainFlow->_menuTransitionsHelper || !mainFlow->_playerDataModel) {
            MLog.error("MainFlowCoordinator or MenuTransitionsHelper unavailable");
            gMpSession->sendLevelLoaded(false);
            return;
        }

        auto* level = findBeatmapLevel(sel.level.levelId);
        if (!level) {
            MLog.warn("Level not found locally: {}", sel.level.levelId);
            gMpSession->sendLevelLoaded(false);
            return;
        }

        auto* charSO = SongCore::API::Characteristics::GetCharacteristicBySerializedName(
            sel.level.characteristic.empty() ? "Standard" : sel.level.characteristic);
        if (!charSO) {
            charSO = SongCore::API::Characteristics::GetCharacteristicBySerializedName("Standard");
        }
        if (!charSO) {
            MLog.error("BeatmapCharacteristicSO not found");
            gMpSession->sendLevelLoaded(false);
            return;
        }

        GlobalNamespace::BeatmapKey key(charSO, toBeatmapDifficulty(sel.level.difficulty), level->levelID);
        auto* modifiers = buildModifiers(sel.modifiers, sel.songSpeed);

        auto* playerData = mainFlow->_playerDataModel->playerData;
        auto* overrideEnv = playerData ? playerData->overrideEnvironmentSettings : nullptr;
        auto* colorScheme = (playerData && playerData->colorSchemesSettings)
            ? playerData->colorSchemesSettings->GetOverrideColorScheme()
            : nullptr;
        auto* playerSettings = playerData ? playerData->playerSpecificSettings : nullptr;

        GlobalNamespace::EnvironmentsListModel* envModel = nullptr;
        if (auto* container = BSML::Helpers::GetDiContainer()) {
            envModel = container->TryResolve<GlobalNamespace::EnvironmentsListModel*>();
        }

        closeActiveModal();
        gInGameplay = true;
        gWaitingForStart = true;
        gSongStarted = false;
        gLocalStartMonoMs = 0;
        gLatestPoses.clear();

        auto afterScene = custom_types::MakeDelegate<System::Action_1<Zenject::DiContainer*>*>(
            std::function<void(Zenject::DiContainer*)>([](Zenject::DiContainer* container) {
                try {
                    MLog.info("Gameplay scene loaded -> resolving controllers & pausing for sync start");
                    if (container) {
                        gAudioSync = container->TryResolve<GlobalNamespace::AudioTimeSyncController*>();
                        gScoreController = container->TryResolve<GlobalNamespace::ScoreController*>();
                        gComboController = container->TryResolve<GlobalNamespace::ComboController*>();
                        gEnergyCounter = container->TryResolve<GlobalNamespace::GameEnergyCounter*>();
                        gPlayerTransforms = container->TryResolve<GlobalNamespace::PlayerTransforms*>();
                    }
                    if (gAudioSync.isAlive()) {
                        gAudioSync->Pause();
                    }
                    // Create 3D READY/SET/GO countdown and Live Leaderboard HUD.
                    auto* cdRoot = UnityEngine::GameObject::New_ctor("XC_Countdown3D");
                    if (cdRoot) {
                        cdRoot->get_transform()->set_position(UnityEngine::Vector3(0.0f, 2.15f, 3.8f));
                        auto* cdText = cdRoot->AddComponent<TMPro::TextMeshPro*>();
                        if (cdText) {
                            cdText->set_alignment(TMPro::TextAlignmentOptions::Center);
                            cdText->set_fontSize(3.2f);
                            cdText->set_text("WAITING FOR PLAYERS...");
                            cdText->set_color(UnityEngine::Color(0.30f, 0.85f, 1.0f, 1.0f));
                            gCountdownText = cdText;
                        }
                        gCountdownRoot = cdRoot;
                    }

                    auto* hudRoot = UnityEngine::GameObject::New_ctor("XC_LiveScoreHud");
                    if (hudRoot) {
                        hudRoot->get_transform()->set_position(UnityEngine::Vector3(-2.4f, 2.3f, 4.2f));
                        hudRoot->get_transform()->set_rotation(UnityEngine::Quaternion::Euler(0.0f, -22.0f, 0.0f));
                        auto* hudText = hudRoot->AddComponent<TMPro::TextMeshPro*>();
                        if (hudText) {
                            hudText->set_alignment(TMPro::TextAlignmentOptions::TopLeft);
                            hudText->set_fontSize(1.5f);
                            hudText->set_text("XC LIVE");
                            gLiveHudText = hudText;
                        }
                        gLiveHudRoot = hudRoot;
                    }

                    if (gMpSession) {
                        gMpSession->sendLevelLoaded(true);
                    }
                } catch (const std::exception& e) {
                    MLog.error("afterSceneSwitchCallback exception: {}", e.what());
                    if (gMpSession) gMpSession->sendLevelLoaded(false);
                } catch (...) {
                    if (gMpSession) gMpSession->sendLevelLoaded(false);
                }
            }));

        auto onFinished = custom_types::MakeDelegate<
            System::Action_2<UnityW<GlobalNamespace::StandardLevelScenesTransitionSetupDataSO>,
                             GlobalNamespace::LevelCompletionResults*>*>(
            std::function<void(UnityW<GlobalNamespace::StandardLevelScenesTransitionSetupDataSO>,
                               GlobalNamespace::LevelCompletionResults*)>(
                [](UnityW<GlobalNamespace::StandardLevelScenesTransitionSetupDataSO>,
                   GlobalNamespace::LevelCompletionResults* results) {
                    try {
                        MLog.info("Gameplay finished -> reporting result and returning to lobby");
                        xc::protocol::PlayerResult pr;
                        if (gMpSession) {
                            auto snap = gMpSession->snapshot();
                            pr.playerId = snap.localPlayerId;
                            pr.playerName = gMpSession->identity().userName;
                        }
                        if (results) {
                            pr.score = results->modifiedScore;
                            pr.maxCombo = results->maxCombo;
                            pr.misses = results->missedCount + results->badCutsCount;
                            int totalNotes = results->goodCutsCount + results->badCutsCount + results->missedCount;
                            if (totalNotes > 0) {
                                int acc = static_cast<int>((static_cast<double>(results->goodCutsCount) / totalNotes) * 10000.0);
                                pr.accuracyBasisPoints = static_cast<uint16_t>(std::clamp(acc, 0, 10000));
                            }
                            if (results->levelEndStateType == GlobalNamespace::LevelCompletionResults_LevelEndStateType::Cleared) {
                                pr.endReason = xc::protocol::LevelEndReason::Cleared;
                            } else if (results->levelEndStateType == GlobalNamespace::LevelCompletionResults_LevelEndStateType::Failed) {
                                pr.endReason = xc::protocol::LevelEndReason::Failed;
                            } else {
                                pr.endReason = xc::protocol::LevelEndReason::Quit;
                            }
                        } else {
                            pr.endReason = xc::protocol::LevelEndReason::Quit;
                        }

                        MultiplayerBridge::instance().cleanupGameplayObjects();
                        gInGameplay = false;
                        gWaitingForStart = false;
                        gSongStarted = false;
                        gUiNeedsRebuild = true;

                        if (gMpSession) {
                            gMpSession->sendLevelFinished(pr);
                        }
                    } catch (const std::exception& e) {
                        MLog.error("levelFinishedCallback exception: {}", e.what());
                        gInGameplay = false;
                    } catch (...) {
                        gInGameplay = false;
                    }
                }));

        System::Nullable_1<GlobalNamespace::RecordingToolManager_SetupData> noRec{};
        mainFlow->_menuTransitionsHelper->StartStandardLevel(
            "Solo",
            byref(key),
            level,
            overrideEnv,
            colorScheme,
            false,
            nullptr,
            modifiers,
            playerSettings,
            nullptr,
            envModel,
            "XC Lobby",
            false,
            false,
            nullptr,
            afterScene,
            onFinished,
            nullptr,
            noRec);
    } catch (const std::exception& e) {
        MLog.error("launchSynchronizedLevel exception: {}", e.what());
        gInGameplay = false;
        if (gMpSession) gMpSession->sendLevelLoaded(false);
    } catch (...) {
        gInGameplay = false;
        if (gMpSession) gMpSession->sendLevelLoaded(false);
    }
}

void MultiplayerBridge::onLevelStart(int64_t localStartMonoMs) noexcept {
    gLocalStartMonoMs = localStartMonoMs;
    gWaitingForStart = true;
    gSongStarted = false;
    MLog.info("LevelStart scheduled in {} ms",
              localStartMonoMs - xc::multiplayer::MultiplayerSession::nowMonoMs());
}

void MultiplayerBridge::onResults() noexcept {
    gUiNeedsRebuild = true;
}

void MultiplayerBridge::cleanupGameplayObjects() noexcept {
    destroyObjectSafe(gCountdownRoot);
    gCountdownText = nullptr;
    destroyObjectSafe(gLiveHudRoot);
    gLiveHudText = nullptr;

    for (auto& [_, av] : gRemoteAvatars) {
        destroyObjectSafe(av.root);
        av.head = nullptr;
        av.leftHand = nullptr;
        av.rightHand = nullptr;
        av.nameTag = nullptr;
    }
    gRemoteAvatars.clear();
    gLatestPoses.clear();

    gAudioSync = nullptr;
    gScoreController = nullptr;
    gComboController = nullptr;
    gEnergyCounter = nullptr;
    gPlayerTransforms = nullptr;
}

void MultiplayerBridge::updateCountdownDisplay(int64_t remainingMs) noexcept {
    if (!gCountdownText.isAlive()) return;
    if (remainingMs > 2000) {
        gCountdownText->set_text("READY");
        gCountdownText->set_color(UnityEngine::Color(0.30f, 0.85f, 1.0f, 1.0f));
    } else if (remainingMs > 1000) {
        gCountdownText->set_text("SET");
        gCountdownText->set_color(UnityEngine::Color(1.0f, 0.85f, 0.25f, 1.0f));
    } else if (remainingMs > 0) {
        gCountdownText->set_text("GO!");
        gCountdownText->set_color(UnityEngine::Color(0.25f, 1.0f, 0.50f, 1.0f));
    } else {
        destroyObjectSafe(gCountdownRoot);
        gCountdownText = nullptr;
    }
}

void MultiplayerBridge::updateLiveLeaderboardHud() noexcept {
    if (!gLiveHudText.isAlive() || !gMpSession) return;
    auto snap = gMpSession->snapshot();
    struct Row {
        std::string name;
        int32_t score = 0;
        uint16_t accBp = 10000;
        bool isLocal = false;
    };
    std::vector<Row> rows;
    for (const auto& p : snap.players) {
        Row r;
        r.name = p.info.name;
        r.isLocal = (p.info.playerId == snap.localPlayerId);
        if (r.isLocal && gScoreController.isAlive()) {
            r.score = gScoreController->modifiedScore;
            int maxP = gScoreController->immediateMaxPossibleModifiedScore;
            r.accBp = maxP > 0 ? static_cast<uint16_t>(std::clamp((r.score * 10000) / maxP, 0, 10000)) : 10000;
        } else if (auto it = snap.liveScores.find(p.info.playerId); it != snap.liveScores.end()) {
            r.score = it->second.score;
            r.accBp = it->second.accuracyBasisPoints;
        }
        rows.push_back(std::move(r));
    }
    std::sort(rows.begin(), rows.end(), [](const Row& a, const Row& b) { return a.score > b.score; });

    std::ostringstream ss;
    ss << "XC LIVE\n";
    for (std::size_t i = 0; i < rows.size() && i < 6; ++i) {
        int accPct = rows[i].accBp / 100;
        ss << (i + 1) << ". " << rows[i].name << "  " << rows[i].score << " (" << accPct << "%)\n";
    }
    gLiveHudText->set_text(ss.str());
}

void MultiplayerBridge::updateRemoteAvatars() noexcept {
    if (!gMpSession || !gMpSession->config().showAvatars) return;
    auto snap = gMpSession->snapshot();

    int slotIdx = 0;
    for (const auto& p : snap.players) {
        if (p.info.playerId == snap.localPlayerId) continue;

        auto& av = gRemoteAvatars[p.info.playerId];
        if (!av.root.isAlive()) {
            auto* root = UnityEngine::GameObject::New_ctor("XC_Avatar_" + std::to_string(p.info.playerId));
            if (!root) continue;

            // Place remote players cleanly to the left/right lanes (skipping center lane 0).
            int side = (slotIdx % 2 == 0) ? -1 : 1;
            int rank = (slotIdx / 2) + 1;
            float laneX = static_cast<float>(side * rank) * 3.0f;
            float laneZ = (snap.settings.layout == xc::protocol::PlayerLayout::Gallery) ? 6.0f : 0.0f;
            root->get_transform()->set_position(UnityEngine::Vector3(laneX, 0.0f, laneZ));

            auto* head = createColoredPrimitive(UnityEngine::PrimitiveType::Cube, root->get_transform(),
                                                UnityEngine::Vector3(0.24f, 0.24f, 0.24f),
                                                UnityEngine::Color(0.25f, 0.85f, 0.95f, 1.0f));
            auto* left = createColoredPrimitive(UnityEngine::PrimitiveType::Cube, root->get_transform(),
                                                UnityEngine::Vector3(0.03f, 0.03f, 0.95f),
                                                UnityEngine::Color(0.95f, 0.20f, 0.25f, 1.0f));
            auto* right = createColoredPrimitive(UnityEngine::PrimitiveType::Cube, root->get_transform(),
                                                 UnityEngine::Vector3(0.03f, 0.03f, 0.95f),
                                                 UnityEngine::Color(0.20f, 0.45f, 0.98f, 1.0f));

            auto* tagObj = UnityEngine::GameObject::New_ctor("NameTag");
            if (tagObj) {
                tagObj->get_transform()->SetParent(root->get_transform(), false);
                tagObj->get_transform()->set_localPosition(UnityEngine::Vector3(0.0f, 2.15f, 0.0f));
                auto* tmp = tagObj->AddComponent<TMPro::TextMeshPro*>();
                if (tmp) {
                    tmp->set_alignment(TMPro::TextAlignmentOptions::Center);
                    tmp->set_fontSize(1.8f);
                    tmp->set_text(p.info.name);
                    av.nameTag = tmp;
                }
            }

            av.root = root;
            if (head) av.head = head->get_transform();
            if (left) av.leftHand = left->get_transform();
            if (right) av.rightHand = right->get_transform();
        }
        ++slotIdx;

        auto poseIt = gLatestPoses.find(p.info.playerId);
        if (poseIt != gLatestPoses.end()) {
            const auto& pose = poseIt->second;
            if (av.head.isAlive()) {
                av.head->set_localPosition(UnityEngine::Vector3(pose.head[0], pose.head[1], pose.head[2]));
                av.head->set_localRotation(UnityEngine::Quaternion(pose.head[3], pose.head[4], pose.head[5], pose.head[6]));
            }
            if (av.leftHand.isAlive()) {
                av.leftHand->set_localPosition(UnityEngine::Vector3(pose.leftHand[0], pose.leftHand[1], pose.leftHand[2]));
                av.leftHand->set_localRotation(UnityEngine::Quaternion(pose.leftHand[3], pose.leftHand[4], pose.leftHand[5], pose.leftHand[6]));
            }
            if (av.rightHand.isAlive()) {
                av.rightHand->set_localPosition(UnityEngine::Vector3(pose.rightHand[0], pose.rightHand[1], pose.rightHand[2]));
                av.rightHand->set_localRotation(UnityEngine::Quaternion(pose.rightHand[3], pose.rightHand[4], pose.rightHand[5], pose.rightHand[6]));
            }
        }
    }
}

void MultiplayerBridge::tickGameplay() noexcept {
    int64_t nowMs = xc::multiplayer::MultiplayerSession::nowMonoMs();

    // Handle synchronized start countdown.
    if (gWaitingForStart && !gSongStarted && gLocalStartMonoMs > 0) {
        int64_t remaining = gLocalStartMonoMs - nowMs;
        updateCountdownDisplay(remaining);
        if (remaining <= 0) {
            gSongStarted = true;
            gWaitingForStart = false;
            if (gAudioSync.isAlive()) {
                gAudioSync->Resume();
            }
            MLog.info("Synchronized song start triggered!");
        }
    }

    // Send live score at configured Hz (default 4 Hz).
    int scoreIntervalMs = std::max(100, 1000 / std::max(1, gMpSession->config().scoreSendRateHz));
    if (gSongStarted && gScoreController.isAlive() && (nowMs - gLastScoreSendMs) >= scoreIntervalMs) {
        gLastScoreSendMs = nowMs;
        xc::protocol::ScoreSnapshot s;
        s.score = gScoreController->modifiedScore;
        int maxPossible = gScoreController->immediateMaxPossibleModifiedScore;
        s.accuracyBasisPoints = maxPossible > 0
            ? static_cast<uint16_t>(std::clamp((s.score * 10000) / maxPossible, 0, 10000))
            : 10000;
        if (gComboController.isAlive()) {
            s.combo = gComboController->_combo;
        }
        if (gEnergyCounter.isAlive()) {
            s.energyPercent = static_cast<uint8_t>(std::clamp(static_cast<int>(gEnergyCounter->energy * 100.0f), 0, 100));
        }
        if (gAudioSync.isAlive()) {
            s.songTimeMs = static_cast<int32_t>(std::max(0.0f, gAudioSync->songTime * 1000.0f));
        }
        gMpSession->sendScore(s);
    }

    // Send head + saber poses at configured Hz (default 30 Hz).
    int poseIntervalMs = std::max(25, 1000 / std::max(1, gMpSession->config().poseSendRateHz));
    if (gPlayerTransforms.isAlive() && (nowMs - gLastPoseSendMs) >= poseIntervalMs) {
        gLastPoseSendMs = nowMs;
        xc::protocol::PlayerPose pose;
        auto hp = gPlayerTransforms->headPseudoLocalPos;
        auto hr = gPlayerTransforms->headPseudoLocalRot;
        pose.head = {hp.x, hp.y, hp.z, hr.x, hr.y, hr.z, hr.w};

        auto lp = gPlayerTransforms->leftHandPseudoLocalPos;
        auto lr = gPlayerTransforms->_leftHandPseudoLocalRot;
        pose.leftHand = {lp.x, lp.y, lp.z, lr.x, lr.y, lr.z, lr.w};

        auto rp = gPlayerTransforms->rightHandPseudoLocalPos;
        auto rr = gPlayerTransforms->_rightHandPseudoLocalRot;
        pose.rightHand = {rp.x, rp.y, rp.z, rr.x, rr.y, rr.z, rr.w};

        gMpSession->sendPose(pose);
    }

    updateRemoteAvatars();

    if (nowMs - gLastHudUpdateMs >= 250) {
        gLastHudUpdateMs = nowMs;
        updateLiveLeaderboardHud();
    }
}

void MultiplayerBridge::onMultiplayerViewActivated(HMUI::ViewController* self, bool /*firstActivation*/) noexcept {
    try {
        if (!self || !gMpSession) return;
        gMpViewController = self;
        gUiNeedsRebuild = false;
        rebuildMultiplayerUi();
    } catch (const std::exception& e) {
        MLog.error("onMultiplayerViewActivated exception: {}", e.what());
    } catch (...) {
    }
}

void MultiplayerBridge::rebuildMultiplayerUi() noexcept {
    if (!gMpViewController.isAlive() || !gMpSession) return;

    destroyObjectSafe(gMpContentRoot);
    gMpHeaderText = nullptr;
    gMpSongText = nullptr;
    gMpPlayersText = nullptr;
    gMpResultsText = nullptr;
    gMpNoticeText = nullptr;
    gMpReadyButton = nullptr;

    auto snap = gMpSession->snapshot();
    gLastUiInRoom = snap.inRoom;
    gLastUiPhase = snap.phase;

    auto* container = BSML::Lite::CreateVerticalLayoutGroup(gMpViewController->get_transform());
    if (!container) return;
    gMpContentRoot = container->get_gameObject();
    container->set_spacing(2.2f);
    auto parent = container->get_transform();

    if (!snap.inRoom) {
        // ---- HOME VIEW (Create / QuickPlay / Join / Server Browser) ----
        gMpHeaderText = BSML::Lite::CreateText(parent, "XC Multiplayer · " + gMpSession->config().serverUrl, 4.6f);
        gMpNoticeText = BSML::Lite::CreateText(parent, gUiNotice.empty() ? statusSummary() : gUiNotice, 3.2f);

        auto* row1 = BSML::Lite::CreateHorizontalLayoutGroup(parent);
        row1->set_spacing(2.5f);
        BSML::Lite::CreateUIButton(row1->get_transform(), "Create Room", []() {
            gUiNotice = "Creating room...";
            MultiplayerBridge::instance().refreshDynamicLabels();
            if (gMpSession) gMpSession->createRoom();
        });
        BSML::Lite::CreateUIButton(row1->get_transform(), "Quick Play", []() {
            gUiNotice = "Joining Quick Play...";
            MultiplayerBridge::instance().refreshDynamicLabels();
            if (gMpSession) gMpSession->quickPlay(xc::protocol::DifficultyMask::All);
        });
        BSML::Lite::CreateUIButton(row1->get_transform(), "Server Browser", []() {
            MultiplayerBridge::instance().openPublicRoomsModal();
        });

        BSML::Lite::CreateStringSetting(parent, "Room Code (5 chars)", gJoinCodeInput, [](StringW val) {
            gJoinCodeInput = static_cast<std::string>(val);
            for (char& c : gJoinCodeInput) c = static_cast<char>(std::toupper(static_cast<unsigned char>(c)));
        });

        BSML::Lite::CreateUIButton(parent, "Join by Code", []() {
            if (gJoinCodeInput.size() != 5) {
                gUiNotice = "Enter a 5-character room code first.";
                MultiplayerBridge::instance().refreshDynamicLabels();
                return;
            }
            gUiNotice = "Joining room " + gJoinCodeInput + "...";
            MultiplayerBridge::instance().refreshDynamicLabels();
            if (gMpSession) gMpSession->joinRoom(gJoinCodeInput);
        });

        auto cfg = gMpSession->config();
        BSML::Lite::CreateToggle(parent, "Show Other Players (Avatars)", cfg.showAvatars, [](bool v) {
            auto c = gMpSession->config();
            c.showAvatars = v;
            gMpSession->setConfig(c);
            xc::multiplayer::saveMultiplayerConfig(gMpConfigPath, c);
        });
    } else {
        // ---- ACTIVE LOBBY VIEW ----
        gMpHeaderText = BSML::Lite::CreateText(parent, "", 4.4f);
        gMpSongText = BSML::Lite::CreateText(parent, "", 3.4f);
        gMpPlayersText = BSML::Lite::CreateText(parent, "", 3.0f);
        gMpResultsText = BSML::Lite::CreateText(parent, "", 2.9f);
        gMpNoticeText = BSML::Lite::CreateText(parent, gUiNotice, 2.8f);

        auto* row1 = BSML::Lite::CreateHorizontalLayoutGroup(parent);
        row1->set_spacing(2.0f);

        gMpReadyButton = BSML::Lite::CreateUIButton(row1->get_transform(), "Ready", []() {
            if (!gMpSession) return;
            auto s = gMpSession->snapshot();
            bool curReady = s.localPlayer() ? s.localPlayer()->isReady : false;
            gMpSession->setReady(!curReady);
        });

        if (snap.canPick()) {
            BSML::Lite::CreateUIButton(row1->get_transform(), "Select Song", []() {
                MultiplayerBridge::instance().openSongPickerModal();
            });
        }

        if (snap.isHost()) {
            if (snap.phase == xc::protocol::RoomPhase::Playing) {
                BSML::Lite::CreateUIButton(row1->get_transform(), "End Round", []() {
                    if (gMpSession) gMpSession->stopRound();
                });
            } else {
                BSML::Lite::CreateUIButton(row1->get_transform(), "Start", []() {
                    if (gMpSession) gMpSession->startRound(false);
                });
                BSML::Lite::CreateUIButton(row1->get_transform(), "Force Start", []() {
                    if (gMpSession) gMpSession->startRound(true);
                });
            }
        }

        auto* row2 = BSML::Lite::CreateHorizontalLayoutGroup(parent);
        row2->set_spacing(2.0f);

        if (snap.isHost()) {
            BSML::Lite::CreateUIButton(row2->get_transform(), "Room Settings", []() {
                MultiplayerBridge::instance().openRoomSettingsModal();
            });
            BSML::Lite::CreateUIButton(row2->get_transform(), "Cancel Start", []() {
                if (gMpSession) gMpSession->cancelStart();
            });
            BSML::Lite::CreateUIButton(row2->get_transform(), "New Code", []() {
                if (gMpSession) gMpSession->rerollCode();
            });
        }

        BSML::Lite::CreateUIButton(row2->get_transform(), "Leave Room", []() {
            gUiNotice.clear();
            if (gMpSession) gMpSession->leaveRoom();
        });

        refreshDynamicLabels();
    }
}

void MultiplayerBridge::refreshDynamicLabels() noexcept {
    if (!gMpSession) return;
    auto snap = gMpSession->snapshot();

    if (!snap.inRoom) {
        if (gMpNoticeText.isAlive()) {
            gMpNoticeText->set_text(gUiNotice.empty() ? statusSummary() : gUiNotice);
        }
        return;
    }

    if (gMpHeaderText.isAlive()) {
        std::string hdr = "Room " + snap.roomCode + " · " + phaseName(snap.phase) +
                          " · " + std::to_string(snap.rttMs) + " ms" +
                          (snap.isHost() ? " · [HOST]" : "");
        if (snap.startStage == xc::protocol::StartStage::Countdown && snap.countdownEndServerMs > 0) {
            int64_t remSec = std::max<int64_t>(0, (snap.countdownEndServerMs - gMpSession->serverTimeMs() + 999) / 1000);
            hdr += " · Starting in " + std::to_string(remSec) + "s";
        }
        gMpHeaderText->set_text(hdr);
    }

    if (gMpSongText.isAlive()) {
        if (snap.selection.has_value()) {
            const auto& s = snap.selection.value();
            gMpSongText->set_text("Song: " + s.songName + " - " + s.songAuthor +
                                  " [" + difficultyName(s.level.difficulty) + "]");
        } else {
            gMpSongText->set_text("Song: none selected (Host: tap Select Song)");
        }
    }

    if (gMpPlayersText.isAlive()) {
        std::ostringstream ps;
        ps << "Players (" << snap.players.size() << "/" << static_cast<int>(snap.settings.maxPlayers) << "): ";
        for (std::size_t i = 0; i < snap.players.size(); ++i) {
            const auto& p = snap.players[i];
            if (i > 0) ps << " | ";
            ps << p.info.name;
            if (p.info.playerId == snap.hostPlayerId) ps << " [H]";
            ps << (p.isReady ? " [READY]" : " [WAIT]");
            if (p.mapAvailability == xc::protocol::MapAvailability::Downloading) {
                auto it = snap.downloadPercent.find(p.info.playerId);
                ps << " (DL " << (it != snap.downloadPercent.end() ? static_cast<int>(it->second) : 0) << "%)";
            } else if (p.mapAvailability == xc::protocol::MapAvailability::Unavailable) {
                ps << " (NO MAP)";
            }
        }
        gMpPlayersText->set_text(ps.str());
    }

    if (gMpResultsText.isAlive()) {
        if (snap.lastResults.has_value() && !snap.lastResults->results.empty()) {
            std::ostringstream rs;
            rs << "Last Results: ";
            for (std::size_t i = 0; i < snap.lastResults->results.size() && i < 4; ++i) {
                const auto& r = snap.lastResults->results[i];
                if (i > 0) rs << " | ";
                rs << (i + 1) << ". " << r.playerName << " " << r.score;
            }
            gMpResultsText->set_text(rs.str());
        } else {
            gMpResultsText->set_text("");
        }
    }

    if (gMpNoticeText.isAlive()) {
        gMpNoticeText->set_text(gUiNotice);
    }

    if (gMpReadyButton.isAlive()) {
        bool isReady = snap.localPlayer() ? snap.localPlayer()->isReady : false;
        BSML::Lite::SetButtonText(gMpReadyButton.ptr(), isReady ? "Unready" : "Ready");
    }
}

void MultiplayerBridge::openPublicRoomsModal() noexcept {
    if (!gMpViewController.isAlive() || !gMpSession) return;
    closeActiveModal();

    auto* modal = BSML::Lite::CreateModal(gMpViewController->get_transform(), {0, 0}, {85.0f, 65.0f}, []() {
        closeActiveModal();
    });
    gActiveModal = modal;
    auto* scroll = BSML::Lite::CreateScrollableModalContainer(modal);
    auto parent = scroll->get_transform();
    BSML::Lite::CreateText(parent, "Loading public rooms...", 3.5f);
    modal->Show();

    std::string serverUrl = gMpSession->config().serverUrl;
    std::thread([serverUrl]() {
        auto http = createWebUtilsHttpTransport();
        xc::multiplayer::RestClient rest(http);
        auto res = rest.getPublicRooms(serverUrl);

        BSML::MainThreadScheduler::Schedule([res = std::move(res)]() {
            if (!gActiveModal.isAlive()) return;
            if (!res) {
                gUiNotice = "Server browser error: " + res.error;
                MultiplayerBridge::instance().refreshDynamicLabels();
                closeActiveModal();
                return;
            }
            if (res.value.empty()) {
                gUiNotice = "No public rooms online right now.";
                MultiplayerBridge::instance().refreshDynamicLabels();
                closeActiveModal();
                return;
            }
            // Rebuild modal content cleanly with room buttons.
            closeActiveModal();
            if (!gMpViewController.isAlive()) return;
            auto* m2 = BSML::Lite::CreateModal(gMpViewController->get_transform(), {0, 0}, {85.0f, 65.0f}, []() {
                closeActiveModal();
            });
            gActiveModal = m2;
            auto* sc = BSML::Lite::CreateScrollableModalContainer(m2);
            BSML::Lite::CreateText(sc->get_transform(), "Public Rooms (" + std::to_string(res.value.size()) + ")", 4.5f);
            for (const auto& r : res.value) {
                std::string label = r.code + " · " + std::to_string(r.playerCount) + "/" +
                                    std::to_string(r.maxPlayers) + " · " +
                                    (r.songName.empty() ? r.phase : r.songName);
                std::string code = r.code;
                BSML::Lite::CreateUIButton(sc->get_transform(), label, [code]() {
                    closeActiveModal();
                    if (gMpSession) gMpSession->joinRoom(code);
                });
            }
            BSML::Lite::CreateUIButton(sc->get_transform(), "Close", []() { closeActiveModal(); });
            m2->Show();
        });
    }).detach();
}

void MultiplayerBridge::openSongPickerModal() noexcept {
    if (!gMpViewController.isAlive() || !gMpSession) return;
    closeActiveModal();

    auto* modal = BSML::Lite::CreateModal(gMpViewController->get_transform(), {0, 0}, {95.0f, 72.0f}, []() {
        closeActiveModal();
    });
    gActiveModal = modal;
    auto* scroll = BSML::Lite::CreateScrollableModalContainer(modal);
    auto parent = scroll->get_transform();

    BSML::Lite::CreateText(parent, "Select Custom Song (SongCore)", 4.4f);

    static xc::protocol::Difficulty sPickDiff = xc::protocol::Difficulty::Expert;
    static bool sPickNoFail = true;

    static std::array<std::string_view, 5> kDiffs = {"Easy", "Normal", "Hard", "Expert", "Expert+"};
    BSML::Lite::CreateDropdown(parent, "Difficulty", difficultyName(sPickDiff), kDiffs, [](StringW val) {
        std::string s = static_cast<std::string>(val);
        if (s == "Easy") sPickDiff = xc::protocol::Difficulty::Easy;
        else if (s == "Normal") sPickDiff = xc::protocol::Difficulty::Normal;
        else if (s == "Hard") sPickDiff = xc::protocol::Difficulty::Hard;
        else if (s == "Expert+") sPickDiff = xc::protocol::Difficulty::ExpertPlus;
        else sPickDiff = xc::protocol::Difficulty::Expert;
    });

    BSML::Lite::CreateToggle(parent, "No Fail", sPickNoFail, [](bool v) { sPickNoFail = v; });

    BSML::Lite::CreateStringSetting(parent, "Filter Songs", gSongSearchQuery, [](StringW val) {
        gSongSearchQuery = static_cast<std::string>(val);
        MultiplayerBridge::instance().openSongPickerModal();
    });

    auto allLevels = SongCore::API::Loading::GetAllLevels();
    std::string filterLower = toLowerCopy(gSongSearchQuery);
    int shown = 0;
    for (auto* lvl : allLevels) {
        if (!lvl) continue;
        std::string songName = lvl->songName ? static_cast<std::string>(lvl->songName) : "";
        std::string author = lvl->songAuthorName ? static_cast<std::string>(lvl->songAuthorName) : "";
        std::string levelId = lvl->levelID ? static_cast<std::string>(lvl->levelID) : "";
        std::string mapper;
        if (lvl->allMappers && lvl->allMappers.size() > 0 && lvl->allMappers[0]) {
            mapper = static_cast<std::string>(lvl->allMappers[0]);
        }

        if (!filterLower.empty()) {
            std::string hay = toLowerCopy(songName + " " + author + " " + mapper);
            if (hay.find(filterLower) == std::string::npos) continue;
        }

        std::string btnLabel = songName + " - " + author;
        if (btnLabel.size() > 54) btnLabel.resize(54);

        BSML::Lite::CreateUIButton(parent, btnLabel, [levelId, songName, author, mapper]() {
            if (!gMpSession) return;
            xc::protocol::LevelSelection sel;
            sel.level.levelId = levelId;
            sel.level.characteristic = "Standard";
            sel.level.difficulty = sPickDiff;
            sel.songName = songName.substr(0, xc::protocol::LevelSelection::kMaxDisplayTextLength);
            sel.songAuthor = author.substr(0, xc::protocol::LevelSelection::kMaxDisplayTextLength);
            sel.mapper = mapper.substr(0, xc::protocol::LevelSelection::kMaxDisplayTextLength);
            sel.modifiers = sPickNoFail ? xc::protocol::ModifierFlags::NoFail : xc::protocol::ModifierFlags::None;
            sel.songSpeed = xc::protocol::SongSpeed::Normal;
            gMpSession->selectLevel(sel);
            closeActiveModal();
        });

        if (++shown >= 25) break;  // Keep modal fast & low-RAM on Quest!
    }

    if (shown == 0) {
        BSML::Lite::CreateText(parent, "No custom songs matched (installed: " + std::to_string(allLevels.size()) + ")", 3.2f);
    }

    BSML::Lite::CreateUIButton(parent, "Close", []() { closeActiveModal(); });
    modal->Show();
}

void MultiplayerBridge::openRoomSettingsModal() noexcept {
    if (!gMpViewController.isAlive() || !gMpSession) return;
    closeActiveModal();

    auto snap = gMpSession->snapshot();
    if (!snap.inRoom || !snap.isHost()) return;

    auto* modal = BSML::Lite::CreateModal(gMpViewController->get_transform(), {0, 0}, {82.0f, 65.0f}, []() {
        closeActiveModal();
    });
    gActiveModal = modal;
    auto* scroll = BSML::Lite::CreateScrollableModalContainer(modal);
    auto parent = scroll->get_transform();

    BSML::Lite::CreateText(parent, "Room Settings (Host)", 4.5f);

    BSML::Lite::CreateToggle(parent, "Public Room", snap.settings.isPublic, [](bool v) {
        if (!gMpSession) return;
        auto s = gMpSession->snapshot().settings;
        s.isPublic = v;
        gMpSession->updateSettings(s);
    });

    BSML::Lite::CreateToggle(parent, "Skip Results", snap.settings.skipResults, [](bool v) {
        if (!gMpSession) return;
        auto s = gMpSession->snapshot().settings;
        s.skipResults = v;
        gMpSession->updateSettings(s);
    });

    BSML::Lite::CreateIncrementSetting(parent, "Countdown (sec)", 0, 1.0f, static_cast<float>(snap.settings.countdownSec),
                                       0.0f, 30.0f, [](float v) {
        if (!gMpSession) return;
        auto s = gMpSession->snapshot().settings;
        s.countdownSec = static_cast<uint8_t>(std::clamp(static_cast<int>(v), 0, 30));
        gMpSession->updateSettings(s);
    });

    static std::array<std::string_view, 2> kLayouts = {"Lanes", "Gallery"};
    BSML::Lite::CreateDropdown(parent, "Player Layout",
                               snap.settings.layout == xc::protocol::PlayerLayout::Gallery ? "Gallery" : "Lanes",
                               kLayouts, [](StringW val) {
        if (!gMpSession) return;
        auto s = gMpSession->snapshot().settings;
        s.layout = (static_cast<std::string>(val) == "Gallery")
            ? xc::protocol::PlayerLayout::Gallery
            : xc::protocol::PlayerLayout::Lanes;
        gMpSession->updateSettings(s);
    });

    BSML::Lite::CreateUIButton(parent, "Close", []() { closeActiveModal(); });
    modal->Show();
}

}  // namespace xc::quest
