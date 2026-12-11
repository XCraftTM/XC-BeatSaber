#include "quest/multiplayer_bridge.hpp"

#include <algorithm>
#include <atomic>
#include <cctype>
#include <chrono>
#include <cmath>
#include <exception>
#include <filesystem>
#include <memory>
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
#include "bsml/shared/BSML/MainThreadScheduler.hpp"
#include "bsml/shared/Helpers/getters.hpp"
#include "custom-types/shared/delegate.hpp"
#include "paper2_scotland2/shared/logger.hpp"
#include "songcore/shared/SongCore.hpp"

#include "quest/web_utils_http.hpp"
#include "xc/core/module.hpp"
#include "xc/core/runtime.hpp"
#include "xc/multiplayer/zip_extractor.hpp"

namespace xc::quest {
namespace {

constexpr auto MLog = Paper::ConstLoggerContext("XC.Multiplayer");

std::unique_ptr<xc::multiplayer::MultiplayerSession> gMpSession;
std::string gMpConfigPath;
bool gMpBooted = false;
bool gMpEnabled = true;

std::string gUiNotice;
std::function<void()> gUiChangedCb;

// Map availability / download worker state (guarded against redundant packet spam!).
std::string gLastCheckedLevelId;
std::string gLastReportedLevelId;
xc::protocol::MapAvailability gLastReportedAvail = xc::protocol::MapAvailability::Unknown;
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
        if (levelId.empty()) return nullptr;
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
            MultiplayerBridge::instance().notifyUiChanged();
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
        notifyUiChanged();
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
    return "Ready · " + gMpSession->config().serverUrl;
}

xc::multiplayer::RoomSnapshot MultiplayerBridge::roomSnapshot() const noexcept {
    if (!gMpSession) return xc::multiplayer::RoomSnapshot{};
    return gMpSession->snapshot();
}

xc::multiplayer::MultiplayerConfig MultiplayerBridge::configSnapshot() const noexcept {
    if (!gMpSession) return xc::multiplayer::MultiplayerConfig{};
    return gMpSession->config();
}

void MultiplayerBridge::saveConfig(const xc::multiplayer::MultiplayerConfig& cfg) noexcept {
    try {
        if (!gMpSession) return;
        gMpSession->setConfig(cfg);
        if (!gMpConfigPath.empty()) {
            xc::multiplayer::saveMultiplayerConfig(gMpConfigPath, cfg);
        }
        notifyUiChanged();
    } catch (...) {
    }
}

void MultiplayerBridge::updateServerUrl(const std::string& serverUrl) noexcept {
    try {
        if (!gMpSession || serverUrl.empty()) return;
        auto cfg = gMpSession->config();
        if (cfg.serverUrl == serverUrl) return;
        cfg.serverUrl = serverUrl;
        saveConfig(cfg);
    } catch (...) {
    }
}

std::string MultiplayerBridge::localUserName() const noexcept {
    if (!gMpSession) return "QuestPlayer";
    return gMpSession->identity().userName;
}

std::string MultiplayerBridge::localUserId() const noexcept {
    if (!gMpSession) return "";
    return gMpSession->identity().userId;
}

bool MultiplayerBridge::isEnabled() const noexcept {
    return gMpEnabled;
}

std::string MultiplayerBridge::lastNotice() const noexcept {
    return gUiNotice;
}

void MultiplayerBridge::clearNotice() noexcept {
    gUiNotice.clear();
}

void MultiplayerBridge::createRoom() noexcept {
    if (!gMpSession) return;
    gUiNotice = "Creating room...";
    gLastReportedLevelId.clear();
    gLastReportedAvail = xc::protocol::MapAvailability::Unknown;
    gMpSession->createRoom();
    notifyUiChanged();
}

void MultiplayerBridge::quickPlay() noexcept {
    if (!gMpSession) return;
    gUiNotice = "Searching Quick Play...";
    gLastReportedLevelId.clear();
    gLastReportedAvail = xc::protocol::MapAvailability::Unknown;
    gMpSession->quickPlay(xc::protocol::DifficultyMask::All);
    notifyUiChanged();
}

void MultiplayerBridge::joinRoom(const std::string& code) noexcept {
    if (!gMpSession) return;
    if (code.empty()) {
        gUiNotice = "Enter a 4-character room code first.";
        notifyUiChanged();
        return;
    }
    gUiNotice = "Joining room " + code + "...";
    gLastReportedLevelId.clear();
    gLastReportedAvail = xc::protocol::MapAvailability::Unknown;
    gMpSession->joinRoom(code);
    notifyUiChanged();
}

void MultiplayerBridge::leaveRoom() noexcept {
    if (!gMpSession) return;
    cancelActiveDownload();
    gUiNotice.clear();
    gLastCheckedLevelId.clear();
    gLastReportedLevelId.clear();
    gLastReportedAvail = xc::protocol::MapAvailability::Unknown;
    gMpSession->leaveRoom();
    notifyUiChanged();
}

void MultiplayerBridge::toggleReady() noexcept {
    if (!gMpSession) return;
    auto snap = gMpSession->snapshot();
    bool currentlyReady = snap.localPlayer() && snap.localPlayer()->isReady;
    gMpSession->setReady(!currentlyReady);
    notifyUiChanged();
}

void MultiplayerBridge::startRound(bool force) noexcept {
    if (!gMpSession) return;
    gMpSession->startRound(force);
}

void MultiplayerBridge::cancelStart() noexcept {
    if (!gMpSession) return;
    gMpSession->cancelStart();
}

void MultiplayerBridge::stopRound() noexcept {
    if (!gMpSession) return;
    gMpSession->stopRound();
}

void MultiplayerBridge::rerollCode() noexcept {
    if (!gMpSession) return;
    gMpSession->rerollCode();
}

void MultiplayerBridge::kickPlayer(int32_t playerId) noexcept {
    if (!gMpSession) return;
    gMpSession->kickPlayer(playerId);
}

void MultiplayerBridge::transferHost(int32_t playerId) noexcept {
    if (!gMpSession) return;
    gMpSession->transferHost(playerId);
}

void MultiplayerBridge::updateRoomSettings(const xc::protocol::RoomSettings& s) noexcept {
    if (!gMpSession) return;
    gMpSession->updateSettings(s);
}

void MultiplayerBridge::selectLevel(const xc::protocol::LevelSelection& sel) noexcept {
    if (!gMpSession) return;
    gUiNotice.clear();
    gLastReportedLevelId.clear();
    gLastReportedAvail = xc::protocol::MapAvailability::Unknown;
    gMpSession->selectLevel(sel);
    notifyUiChanged();
}

void MultiplayerBridge::fetchPublicRoomsAsync(
    std::function<void(std::vector<xc::multiplayer::PublicRoomInfo>, std::string)> cb) noexcept {
    if (!gMpSession || !cb) return;
    std::string serverUrl = gMpSession->config().serverUrl;
    std::thread([serverUrl = std::move(serverUrl), cb = std::move(cb)]() mutable {
        std::vector<xc::multiplayer::PublicRoomInfo> rooms;
        std::string err;
        try {
            auto http = createWebUtilsHttpTransport();
            xc::multiplayer::RestClient rest(http);
            auto res = rest.getPublicRooms(serverUrl);
            if (res) {
                rooms = std::move(res.value);
            } else {
                err = res.error;
            }
        } catch (const std::exception& e) {
            err = e.what();
        } catch (...) {
            err = "Failed loading rooms";
        }
        BSML::MainThreadScheduler::Schedule(
            [cb = std::move(cb), rooms = std::move(rooms), err = std::move(err)]() mutable {
                try {
                    cb(std::move(rooms), std::move(err));
                } catch (...) {
                }
            });
    }).detach();
}

GlobalNamespace::BeatmapLevel* MultiplayerBridge::findLevel(const std::string& levelId) const noexcept {
    return findBeatmapLevel(levelId);
}

void MultiplayerBridge::setUiChangedCallback(std::function<void()> cb) noexcept {
    gUiChangedCb = std::move(cb);
}

void MultiplayerBridge::notifyUiChanged() noexcept {
    try {
        if (gUiChangedCb && !gInGameplay) {
            gUiChangedCb();
        }
    } catch (...) {
    }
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
        gUiChangedCb = nullptr;
    } catch (...) {
    }
}

void MultiplayerBridge::onRoomStateChanged() noexcept {
    if (!gMpSession) return;
    auto snap = gMpSession->snapshot();

    if (snap.inRoom && !gUiNotice.empty() &&
        (gUiNotice.rfind("Creating", 0) == 0 || gUiNotice.rfind("Joining", 0) == 0 || gUiNotice.rfind("Searching", 0) == 0)) {
        gUiNotice.clear();
    }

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
    notifyUiChanged();
}

void MultiplayerBridge::ensureMapAvailability() noexcept {
    if (!gMpSession) return;
    auto snap = gMpSession->snapshot();
    if (!snap.inRoom || !snap.selection.has_value()) {
        gLastCheckedLevelId.clear();
        gLastReportedLevelId.clear();
        gLastReportedAvail = xc::protocol::MapAvailability::Unknown;
        return;
    }

    const std::string& levelId = snap.selection->level.levelId;
    if (levelId.empty()) return;

    // Never re-report Ready/Unavailable repeatedly for the same selected song!
    if (levelId == gLastReportedLevelId &&
        (gLastReportedAvail == xc::protocol::MapAvailability::Ready ||
         gLastReportedAvail == xc::protocol::MapAvailability::Unavailable)) {
        return;
    }

    auto* existing = findBeatmapLevel(levelId);
    if (existing != nullptr) {
        gLastCheckedLevelId = levelId;
        gLastReportedLevelId = levelId;
        gLastReportedAvail = xc::protocol::MapAvailability::Ready;
        gMpSession->setMapAvailability(xc::protocol::MapAvailability::Ready);
        return;
    }

    if (levelId == gLastCheckedLevelId && gDownloadInFlight.load(std::memory_order_acquire)) {
        return;
    }
    gLastCheckedLevelId = levelId;

    std::string hash = extractCustomHash(levelId);
    if (hash.empty()) {
        gLastReportedLevelId = levelId;
        gLastReportedAvail = xc::protocol::MapAvailability::Unavailable;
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
    gLastReportedLevelId = levelId;
    gLastReportedAvail = xc::protocol::MapAvailability::Downloading;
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
                        gLastReportedLevelId = levelId;
                        gLastReportedAvail = xc::protocol::MapAvailability::Ready;
                        gMpSession->setMapAvailability(xc::protocol::MapAvailability::Ready);
                    } else {
                        gLastReportedLevelId = levelId;
                        gLastReportedAvail = xc::protocol::MapAvailability::Unavailable;
                        gMpSession->setMapAvailability(xc::protocol::MapAvailability::Unavailable);
                    }
                    MultiplayerBridge::instance().notifyUiChanged();
                });
            } else if (tryMapShare) {
                MLog.info("BeatSaver miss for {} -> requesting server MapShare", hash);
                gPendingMapShareHash = hash;
                gMpSession->requestMapShare(hash);
            } else {
                gLastReportedLevelId = levelId;
                gLastReportedAvail = xc::protocol::MapAvailability::Unavailable;
                gMpSession->setMapAvailability(xc::protocol::MapAvailability::Unavailable);
                MultiplayerBridge::instance().notifyUiChanged();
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

                    // 3D READY/SET/GO closer & cleaner size.
                    auto* cdRoot = UnityEngine::GameObject::New_ctor("XC_Countdown3D");
                    if (cdRoot) {
                        cdRoot->get_transform()->set_position(UnityEngine::Vector3(0.0f, 2.05f, 3.2f));
                        auto* cdText = cdRoot->AddComponent<TMPro::TextMeshPro*>();
                        if (cdText) {
                            cdText->set_alignment(TMPro::TextAlignmentOptions::Center);
                            cdText->set_fontSize(2.1f);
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

                        if (gMpSession) {
                            gMpSession->sendLevelFinished(pr);
                        }
                        MultiplayerBridge::instance().notifyUiChanged();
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
    notifyUiChanged();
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

}  // namespace xc::quest
