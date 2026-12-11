#include "quest/multiplayer_bridge.hpp"

#include <algorithm>
#include <array>
#include <atomic>
#include <cctype>
#include <chrono>
#include <cmath>
#include <cstring>
#include <deque>
#include <exception>
#include <filesystem>
#include <future>
#include <iomanip>
#include <memory>
#include <optional>
#include <sstream>
#include <string>
#include <string_view>
#include <thread>
#include <unordered_map>
#include <unordered_set>
#include <vector>

#include "GlobalNamespace/AudioTimeSyncController.hpp"
#include "GlobalNamespace/BeatmapCharacteristicSO.hpp"
#include "GlobalNamespace/BeatmapDifficulty.hpp"
#include "GlobalNamespace/BeatmapKey.hpp"
#include "GlobalNamespace/BeatmapLevel.hpp"
#include "GlobalNamespace/BeatmapLevelsModel.hpp"
#include "GlobalNamespace/BeatmapObjectManager.hpp"
#include "GlobalNamespace/ColorScheme.hpp"
#include "GlobalNamespace/ColorSchemesSettings.hpp"
#include "GlobalNamespace/ComboController.hpp"
#include "GlobalNamespace/EnvironmentsListModel.hpp"
#include "GlobalNamespace/GameEnergyCounter.hpp"
#include "GlobalNamespace/GameSongController.hpp"
#include "GlobalNamespace/GameplayModifiers.hpp"
#include "GlobalNamespace/LevelCompletionResults.hpp"
#include "GlobalNamespace/MainFlowCoordinator.hpp"
#include "GlobalNamespace/MenuTransitionsHelper.hpp"
#include "GlobalNamespace/MultiplayerIntroCountdown.hpp"
#include "GlobalNamespace/MultiplayerOffsetPositionByLocalPlayerPosition.hpp"
#include "GlobalNamespace/NoteController.hpp"
#include "GlobalNamespace/NoteCutInfo.hpp"
#include "GlobalNamespace/NoteData.hpp"
#include "GlobalNamespace/OverrideEnvironmentSettings.hpp"
#include "GlobalNamespace/PauseController.hpp"
#include "GlobalNamespace/PauseMenuManager.hpp"
#include "GlobalNamespace/PlayerData.hpp"
#include "GlobalNamespace/PlayerDataFileModel.hpp"
#include "GlobalNamespace/PlayerDataModel.hpp"
#include "GlobalNamespace/PlayerSpecificSettings.hpp"
#include "GlobalNamespace/PlayerTransforms.hpp"
#include "GlobalNamespace/RecordingToolManager.hpp"
#include "GlobalNamespace/SaberManager.hpp"
#include "GlobalNamespace/ScoreController.hpp"
#include "GlobalNamespace/StandardLevelReturnToMenuController.hpp"
#include "GlobalNamespace/StandardLevelScenesTransitionSetupDataSO.hpp"
#include "HMUI/CurvedTextMeshPro.hpp"
#include "HMUI/ImageView.hpp"
#include "System/Action_1.hpp"
#include "System/Action_2.hpp"
#include "System/Nullable_1.hpp"
#include "TMPro/FontStyles.hpp"
#include "TMPro/TextAlignmentOptions.hpp"
#include "TMPro/TextMeshPro.hpp"
#include "TMPro/TextOverflowModes.hpp"
#include "UnityEngine/AddressableAssets/Addressables.hpp"
#include "UnityEngine/AudioClip.hpp"
#include "UnityEngine/AudioSource.hpp"
#include "UnityEngine/Camera.hpp"
#include "UnityEngine/Collider.hpp"
#include "UnityEngine/Color.hpp"
#include "UnityEngine/GameObject.hpp"
#include "UnityEngine/ImageConversion.hpp"
#include "UnityEngine/Material.hpp"
#include "UnityEngine/MeshRenderer.hpp"
#include "UnityEngine/Object.hpp"
#include "UnityEngine/PrimitiveType.hpp"
#include "UnityEngine/Quaternion.hpp"
#include "UnityEngine/Rect.hpp"
#include "UnityEngine/RectTransform.hpp"
#include "UnityEngine/ResourceManagement/AsyncOperations/AsyncOperationHandle_1.hpp"
#include "UnityEngine/ResourceManagement/AsyncOperations/AsyncOperationStatus.hpp"
#include "UnityEngine/Resources.hpp"
#include "UnityEngine/Shader.hpp"
#include "UnityEngine/Sprite.hpp"
#include "UnityEngine/Texture2D.hpp"
#include "UnityEngine/TextureFormat.hpp"
#include "UnityEngine/Time.hpp"
#include "UnityEngine/Transform.hpp"
#include "UnityEngine/UI/Button.hpp"
#include "UnityEngine/Vector2.hpp"
#include "UnityEngine/Vector3.hpp"
#include "Zenject/DiContainer.hpp"
#include "beatsaber-hook/shared/utils/hooking.hpp"
#include "beatsaber-hook/shared/utils/typedefs-wrappers.hpp"
#include "bsml/shared/BSML-Lite/Creation/Text.hpp"
#include "bsml/shared/BSML/FloatingScreen/FloatingScreen.hpp"
#include "bsml/shared/BSML/MainThreadScheduler.hpp"
#include "bsml/shared/Helpers/getters.hpp"
#include "custom-types/shared/delegate.hpp"
#include "paper2_scotland2/shared/logger.hpp"
#include "songcore/shared/SongCore.hpp"

#include "quest/ui/bsml_helpers.hpp"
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

// Remembered modifiers across songs, rounds & rooms (synced with Beat Saber PlayerData).
bool gModifiersInitialized = false;
xc::protocol::ModifierFlags gRememberedModifiers = xc::protocol::ModifierFlags::None;
xc::protocol::SongSpeed gRememberedSongSpeed = xc::protocol::SongSpeed::Normal;

void ensureRememberedModifiersInitialized() noexcept {
    if (gModifiersInitialized) return;
    gModifiersInitialized = true;
    try {
        auto* mainFlow = BSML::Helpers::GetMainFlowCoordinator();
        if (mainFlow && mainFlow->_playerDataModel && mainFlow->_playerDataModel->playerData &&
            mainFlow->_playerDataModel->playerData->gameplayModifiers) {
            auto [flags, speed] = xc::quest::ui::fromGameModifiers(
                mainFlow->_playerDataModel->playerData->gameplayModifiers);
            gRememberedModifiers = flags;
            gRememberedSongSpeed = speed;
        }
    } catch (...) {
    }
}

// Map availability / download worker state (guarded against redundant packet spam!).
std::string gLastCheckedSelectionKey;
std::string gLastReportedSelectionKey;
std::string gLastReportedLevelId;
xc::protocol::MapAvailability gLastReportedAvail = xc::protocol::MapAvailability::Unknown;
uint64_t gDownloadGen = 0;
bool gDownloadActive = false;
std::string gActiveDownloadLevelId;
std::string gActiveDownloadHash;
std::shared_ptr<std::atomic<bool>> gActiveDownloadCancel;
std::string gPendingMapShareHash;
bool gSongsLoadedHooked = false;

// Bounded in-memory BeatSaver metadata + cover sprite cache for unowned custom maps (main-thread only).
struct PreviewCacheEntry {
    xc::multiplayer::BeatSaverMapInfo info;
    SafePtrUnity<UnityEngine::Texture2D> texture;
    SafePtrUnity<UnityEngine::Sprite> sprite;
};
constexpr std::size_t kMaxPreviewCacheEntries = 24;
std::unordered_map<std::string, PreviewCacheEntry> gPreviewCache;
std::deque<std::string> gPreviewCacheOrder;
std::unordered_set<std::string> gPreviewInFlight;

void evictOldestPreviewIfNeeded() noexcept {
    while (gPreviewCache.size() >= kMaxPreviewCacheEntries && !gPreviewCacheOrder.empty()) {
        std::string oldest = gPreviewCacheOrder.front();
        gPreviewCacheOrder.pop_front();
        auto it = gPreviewCache.find(oldest);
        if (it != gPreviewCache.end()) {
            try {
                if (it->second.sprite.isAlive()) {
                    UnityEngine::Object::Destroy(it->second.sprite.ptr());
                }
                if (it->second.texture.isAlive()) {
                    UnityEngine::Object::Destroy(it->second.texture.ptr());
                }
            } catch (...) {
            }
            gPreviewCache.erase(it);
        }
    }
}

std::string makeSelectionKey(const xc::multiplayer::RoomSnapshot& snap) {
    if (!snap.inRoom || !snap.selection.has_value()) return {};
    const auto& sel = *snap.selection;
    std::ostringstream ss;
    ss << snap.roomCode << "|" << sel.level.levelId << "|" << sel.level.characteristic << "|"
       << static_cast<int>(sel.level.difficulty) << "|" << static_cast<uint32_t>(sel.modifiers) << "|"
       << static_cast<int>(sel.songSpeed);
    return ss.str();
}

void resetAvailabilityTracking() noexcept {
    gLastCheckedSelectionKey.clear();
    gLastReportedSelectionKey.clear();
    gLastReportedLevelId.clear();
    gLastReportedAvail = xc::protocol::MapAvailability::Unknown;
}

void clearRateLimitNoticeIfPresent() noexcept {
    if (gUiNotice.rfind("Error: RateLimited", 0) == 0) {
        gUiNotice.clear();
    }
}

// Synchronized gameplay state (main-thread only!).
bool gHooksInstalled = false;
bool gInGameplay = false;
bool gWaitingForStart = false;
bool gSongHeld = false;
bool gSongStarted = false;
bool gLoadedReported = false;
bool gForcedReturnToLobby = false;
bool gSabersDisabledByPause = false;
float gHeldStartOffsetSec = 0.0f;
float gLevelStartSongTime = 0.0f;
float gLevelTimeScale = 1.0f;
int64_t gLocalStartMonoMs = 0;
int64_t gNextDriftCheckMonoMs = 0;
std::optional<xc::protocol::LoadLevelPacket> gPendingLoadLevel;

SafePtrUnity<GlobalNamespace::AudioTimeSyncController> gAudioSync;
SafePtrUnity<GlobalNamespace::GameSongController> gGameSongController;
SafePtrUnity<GlobalNamespace::PauseController> gPauseController;
SafePtrUnity<GlobalNamespace::SaberManager> gSaberManager;
SafePtrUnity<GlobalNamespace::StandardLevelReturnToMenuController> gReturnToMenu;
SafePtrUnity<GlobalNamespace::ScoreController> gScoreController;
SafePtrUnity<GlobalNamespace::ComboController> gComboController;
SafePtrUnity<GlobalNamespace::GameEnergyCounter> gEnergyCounter;
SafePtrUnity<GlobalNamespace::PlayerTransforms> gPlayerTransforms;
SafePtr<GlobalNamespace::BeatmapObjectManager> gBeatmapObjectManager;
SafePtr<GlobalNamespace::BeatmapObjectManager_NoteWasCutDelegate> gNoteWasCutDel;
SafePtr<System::Action_1<UnityW<GlobalNamespace::NoteController>>> gNoteWasMissedDel;
std::vector<xc::protocol::NoteEvent> gPendingNoteEvents;
int64_t gLastNoteEventsSendMs = 0;

// Waiting banner ("WAITING FOR PLAYERS...")
SafePtrUnity<UnityEngine::GameObject> gWaitingScreenRoot;
SafePtrUnity<HMUI::CurvedTextMeshPro> gWaitingBannerText;

// Live multiplayer scoreboard (BSML FloatingScreen matching PC LiveScoreboard.cs)
SafePtrUnity<UnityEngine::GameObject> gLiveHudRoot;
SafePtrUnity<HMUI::CurvedTextMeshPro> gLiveHudText;

// 3D "READY · SET · GO" countdown prefab + audio (matching PC IntroCountdown.cs)
bool gCountdownPrefabRequested = false;
bool gCountdownPrefabHandleActive = false;
UnityEngine::ResourceManagement::AsyncOperations::AsyncOperationHandle_1<UnityEngine::GameObject*> gCountdownPrefabHandle{};
SafePtrUnity<UnityEngine::GameObject> gCountdownPrefab;
SafePtrUnity<UnityEngine::AudioClip> gCachedBuildUpClip;
SafePtrUnity<UnityEngine::AudioClip> gCachedReadyClip;
SafePtrUnity<UnityEngine::AudioClip> gCachedSetClip;
SafePtrUnity<UnityEngine::AudioClip> gCachedGoClip;
SafePtrUnity<UnityEngine::AudioClip> gSynthTickClip;
SafePtrUnity<UnityEngine::AudioClip> gSynthGoClip;

struct CountdownAnimState {
    bool active = false;
    bool usingVanillaPrefab = false;
    int64_t startMonoMs = 0;
    float initialDelaySec = 0.0f;
    float spanSec = 2.4f;
    std::array<float, 3> wordAtSec{0.0f, 1.2f, 2.4f};
    std::array<bool, 3> wordAudioPlayed{false, false, false};
    bool buildUpPlayed = false;
    float buildUpAtSec = 0.0f;
    float finishAtSec = 4.0f;
    std::array<float, 3> baseFontSizes{70.0f, 70.0f, 70.0f};
    SafePtrUnity<UnityEngine::GameObject> root;
    SafePtrUnity<UnityEngine::AudioSource> audioSource;
    std::array<SafePtrUnity<UnityEngine::Transform>, 3> vanillaGroups;
    std::array<std::vector<SafePtrUnity<TMPro::TextMeshPro>>, 3> vanillaTexts;
    SafePtrUnity<HMUI::CurvedTextMeshPro> fallbackText;
};
CountdownAnimState gCountdown;
bool gCountdownTriggered = false;

struct RemoteAvatarObjects {
    SafePtrUnity<UnityEngine::GameObject> root;
    SafePtrUnity<UnityEngine::Transform> head;
    SafePtrUnity<UnityEngine::Transform> leftHand;
    SafePtrUnity<UnityEngine::Transform> rightHand;
    SafePtrUnity<TMPro::TextMeshPro> nameTag;
    SafePtrUnity<UnityEngine::Material> laneMat;
    SafePtrUnity<UnityEngine::GameObject> hitFlashObj;
    SafePtrUnity<UnityEngine::Material> hitFlashMat;
    int64_t laneFlashUntilMs = 0;
    UnityEngine::Color laneFlashColor{0.0f, 0.55f, 0.8f, 0.35f};
    int64_t hitFlashUntilMs = 0;
    bool hasPose = false;
};
std::unordered_map<int32_t, RemoteAvatarObjects> gRemoteAvatars;
std::unordered_map<int32_t, xc::protocol::PlayerPose> gLatestPoses;
std::unordered_map<int32_t, std::vector<xc::protocol::NoteEvent>> gIncomingNoteEvents;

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

UnityEngine::Material* createAvatarMaterial(UnityEngine::Color color) noexcept {
    try {
        static constexpr std::array<const char*, 5> kShaders{
            "Custom/SimpleLit", "Custom/Glowing", "Unlit/Color", "Sprites/Default", "UI/Default"};
        for (const char* name : kShaders) {
            if (auto shader = UnityEngine::Shader::Find(name)) {
                auto* mat = UnityEngine::Material::New_ctor(shader.ptr());
                if (mat) {
                    mat->set_color(color);
                    return mat;
                }
            }
        }
        if (auto* fallback = BSML::Helpers::GetUINoGlowMat()) {
            auto* mat = UnityEngine::Material::New_ctor(fallback);
            if (mat) {
                mat->set_color(color);
                return mat;
            }
        }
    } catch (...) {
    }
    return nullptr;
}

UnityEngine::GameObject* createColoredPrimitive(UnityEngine::PrimitiveType type,
                                                UnityEngine::Transform* parent,
                                                UnityEngine::Vector3 localScale,
                                                UnityEngine::Color color,
                                                UnityEngine::Vector3 localPos = UnityEngine::Vector3(0.0f, 0.0f, 0.0f),
                                                UnityEngine::Material* sharedMat = nullptr) noexcept {
    try {
        auto go = UnityEngine::GameObject::CreatePrimitive(type);
        if (!go) return nullptr;
        if (auto* col = go->GetComponent<UnityEngine::Collider*>()) {
            UnityEngine::Object::Destroy(col);
        }
        go->get_transform()->SetParent(parent, false);
        go->get_transform()->set_localPosition(localPos);
        go->get_transform()->set_localScale(localScale);
        auto* renderer = go->GetComponent<UnityEngine::MeshRenderer*>();
        if (renderer) {
            if (sharedMat) {
                renderer->set_sharedMaterial(sharedMat);
            } else if (auto* instMat = createAvatarMaterial(color)) {
                renderer->set_sharedMaterial(instMat);
            }
        }
        return go.ptr();
    } catch (...) {
        return nullptr;
    }
}

std::string escapeRichText(const std::string& raw) {
    std::string out;
    out.reserve(raw.size());
    for (char c : raw) {
        if (c == '<') {
            out += "\xE2\x80\x8B<";  // Break TMP tag parsing without mangling name
        } else {
            out.push_back(c);
        }
    }
    return out;
}

UnityEngine::AudioClip* synthesizeToneClip(const char* name,
                                           const std::vector<float>& freqsHz,
                                           float durationSec,
                                           float gain) noexcept {
    try {
        constexpr int kSampleRate = 44100;
        const int numSamples = std::max(1, static_cast<int>(kSampleRate * durationSec));
        auto clip = UnityEngine::AudioClip::Create(name, numSamples, 1, kSampleRate, false);
        if (!clip) return nullptr;

        ArrayW<float_t> samples(numSamples);
        constexpr float kTwoPi = 6.28318530718f;
        const float invN = 1.0f / static_cast<float>(std::max<std::size_t>(1, freqsHz.size()));

        for (int i = 0; i < numSamples; ++i) {
            float t = static_cast<float>(i) / static_cast<float>(kSampleRate);
            float attack = std::min(1.0f, t / 0.008f);
            float decay = std::exp(-t * (durationSec > 0.28f ? 6.5f : 12.0f));
            float env = attack * decay;
            float sum = 0.0f;
            for (float f : freqsHz) {
                sum += std::sin(kTwoPi * f * t);
            }
            samples[i] = sum * invN * env * gain;
        }
        clip->SetData(samples, 0);
        return clip.ptr();
    } catch (...) {
        return nullptr;
    }
}

void tryFindOriginalCountdownClips() noexcept {
    try {
        if (gCachedReadyClip.isAlive() && gCachedSetClip.isAlive() && gCachedGoClip.isAlive()) {
            return;
        }
        auto clips = UnityEngine::Resources::FindObjectsOfTypeAll<UnityEngine::AudioClip*>();
        if (!clips) return;
        for (int i = 0; i < static_cast<int>(clips.size()); ++i) {
            auto* c = clips[i];
            if (!c) continue;
            std::string n = static_cast<std::string>(c->get_name());
            if (n == "MultiplayerCountdownBuildUp" && !gCachedBuildUpClip.isAlive()) {
                gCachedBuildUpClip = c;
            } else if (n == "MultiplayerCountdownReady" && !gCachedReadyClip.isAlive()) {
                gCachedReadyClip = c;
            } else if (n == "MultiplayerCountdownSet" && !gCachedSetClip.isAlive()) {
                gCachedSetClip = c;
            } else if (n == "MultiplayerCountdownGo" && !gCachedGoClip.isAlive()) {
                gCachedGoClip = c;
            }
        }
    } catch (...) {
    }
}

void ensureSynthCountdownClips() noexcept {
    if (!gSynthTickClip.isAlive()) {
        gSynthTickClip = synthesizeToneClip("XC_CountdownTick", {523.25f, 1046.5f}, 0.19f, 0.35f);
    }
    if (!gSynthGoClip.isAlive()) {
        gSynthGoClip = synthesizeToneClip("XC_CountdownGo", {523.25f, 659.25f, 783.99f, 1046.5f}, 0.36f, 0.42f);
    }
}

void destroyCountdownAnim() noexcept {
    destroyObjectSafe(gCountdown.root);
    gCountdown.audioSource = nullptr;
    gCountdown.fallbackText = nullptr;
    for (int i = 0; i < 3; ++i) {
        gCountdown.vanillaGroups[i] = nullptr;
        gCountdown.vanillaTexts[i].clear();
        gCountdown.wordAudioPlayed[i] = false;
        gCountdown.baseFontSizes[i] = 70.0f;
    }
    gCountdown.active = false;
    gCountdown.usingVanillaPrefab = false;
    gCountdown.buildUpPlayed = false;
    gCountdown.startMonoMs = 0;
}

// ============================================================================
// 4 minimal gameplay-only hooks (100% pass-through outside XC MP rounds!).
// Exact 1:1 port of PC SongStartPatch.cs and PausePatch.cs.
// ============================================================================

MAKE_HOOK_MATCH(GameSongController_StartSong,
                &GlobalNamespace::GameSongController::StartSong,
                void,
                GlobalNamespace::GameSongController* self,
                float_t songTimeOffset) {
    if (!gInGameplay || !gWaitingForStart || gSongStarted) {
        GameSongController_StartSong(self, songTimeOffset);
        return;
    }

    try {
        gGameSongController = self;
        gHeldStartOffsetSec = songTimeOffset;
        gSongHeld = true;
        if (self && self->_audioTimeSyncController) {
            gAudioSync = self->_audioTimeSyncController;
            gLevelStartSongTime = self->_audioTimeSyncController->startSongTime;
            float ts = self->_audioTimeSyncController->timeScale;
            gLevelTimeScale = ts > 0.0f ? ts : 1.0f;
        }
        MLog.info("Holding GameSongController.StartSong(offset={:.2f}) for synchronized round start", songTimeOffset);
        MultiplayerBridge::instance().onSongHeldOnMainThread();
    } catch (const std::exception& e) {
        MLog.error("GameSongController_StartSong hook exception: {}", e.what());
        gSongStarted = true;
        gWaitingForStart = false;
        GameSongController_StartSong(self, songTimeOffset);
    } catch (...) {
        gSongStarted = true;
        gWaitingForStart = false;
        GameSongController_StartSong(self, songTimeOffset);
    }
}

MAKE_HOOK_MATCH(PauseController_Pause,
                &GlobalNamespace::PauseController::Pause,
                void,
                GlobalNamespace::PauseController* self) {
    if (!gInGameplay) {
        PauseController_Pause(self);
        return;
    }

    try {
        if (!self) return;
        if (self->_paused == GlobalNamespace::PauseController_PauseState::Paused) {
            return;
        }

        // Exact 1:1 port of PC PausePatch.cs: show pause menu & disable sabers,
        // WITHOUT calling IGamePause.Pause() so song, notes & live score keep running!
        self->_pauseChangedStateTime = UnityEngine::Time::get_realtimeSinceStartup();
        self->_paused = GlobalNamespace::PauseController_PauseState::Paused;
        gPauseController = self;

        if (auto* menu = xc::quest::ui::safePtr(self->_pauseMenuManager)) {
            if (auto* restart = xc::quest::ui::safePtr(menu->_restartButton)) {
                restart->get_gameObject()->SetActive(false);
            }
            if (gSaberManager.isAlive()) {
                gSaberManager->set_disableSabers(true);
                gSabersDisabledByPause = true;
            }
            menu->ShowMenu();
        }
        MLog.info("Multiplayer pause menu shown (song & notes keep running; Restart hidden)");
    } catch (const std::exception& e) {
        MLog.error("PauseController_Pause hook exception: {}", e.what());
        PauseController_Pause(self);
    } catch (...) {
        PauseController_Pause(self);
    }
}

MAKE_HOOK_MATCH(PauseMenuManager_Start,
                &GlobalNamespace::PauseMenuManager::Start,
                void,
                GlobalNamespace::PauseMenuManager* self) {
    PauseMenuManager_Start(self);
    if (!gInGameplay || !self) return;
    try {
        if (auto* restart = xc::quest::ui::safePtr(self->_restartButton)) {
            restart->get_gameObject()->SetActive(false);
        }
    } catch (...) {
    }
}

MAKE_HOOK_MATCH(PauseMenuManager_RestartButtonPressed,
                &GlobalNamespace::PauseMenuManager::RestartButtonPressed,
                void,
                GlobalNamespace::PauseMenuManager* self) {
    if (gInGameplay) {
        MLog.info("Blocked Restart button in multiplayer round");
        return;
    }
    PauseMenuManager_RestartButtonPressed(self);
}

}  // namespace

MultiplayerBridge& MultiplayerBridge::instance() noexcept {
    static MultiplayerBridge inst;
    return inst;
}

void MultiplayerBridge::installGameplayHooks() noexcept {
    if (gHooksInstalled) return;
    try {
        Paper::Logger::RegisterFileContextId(MLog.tag);
        INSTALL_HOOK(MLog, GameSongController_StartSong);
        INSTALL_HOOK(MLog, PauseController_Pause);
        INSTALL_HOOK(MLog, PauseMenuManager_Start);
        INSTALL_HOOK(MLog, PauseMenuManager_RestartButtonPressed);
        gHooksInstalled = true;
        MLog.info("Installed 4 gameplay-only multiplayer hooks (GameSongController.StartSong, PauseController.Pause, PauseMenuManager.Start/Restart)");
    } catch (const std::exception& e) {
        MLog.error("Failed installing multiplayer gameplay hooks: {}", e.what());
    } catch (...) {
        MLog.error("Unknown error installing multiplayer gameplay hooks");
    }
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
        cbs.onPlayerNoteEvents = [](const xc::protocol::PlayerNoteEventsPacket& pkt) {
            if (!gInGameplay || pkt.events.empty()) return;
            auto& q = gIncomingNoteEvents[pkt.playerId];
            q.insert(q.end(), pkt.events.begin(), pkt.events.end());
            if (q.size() > 64) {
                q.erase(q.begin(), q.begin() + static_cast<std::ptrdiff_t>(q.size() - 32));
            }
        };
        cbs.onResults = [](const xc::protocol::ResultsPacket&) {
            MultiplayerBridge::instance().onResults();
        };
        cbs.onMapShareStatus = [](const xc::protocol::MapShareStatusPacket& pkt) {
            if (!pkt.available || pkt.hash.empty() || !gMpSession) {
                return;
            }
            if (!gDownloadActive && gPendingMapShareHash == pkt.hash) {
                gPendingMapShareHash.clear();
                auto snap = gMpSession->snapshot();
                std::string levelId = snap.selection.has_value()
                                          ? snap.selection->level.levelId
                                          : ("custom_level_" + pkt.hash);
                std::string selKey = makeSelectionKey(snap);
                MultiplayerBridge::instance().startDownloadForSelection(
                    std::move(selKey), std::move(levelId), pkt.hash);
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
        if (!gSongsLoadedHooked) {
            gSongsLoadedHooked = true;
            SongCore::API::Loading::GetSongsLoadedEvent() +=
                [](std::span<::SongCore::SongLoader::CustomBeatmapLevel* const>) {
                    BSML::MainThreadScheduler::Schedule([]() {
                        if (!gMpSession) return;
                        auto snap = gMpSession->snapshot();
                        if (!snap.inRoom || !snap.selection.has_value()) return;
                        if (findBeatmapLevel(snap.selection->level.levelId) != nullptr) {
                            MultiplayerBridge::instance().ensureMapAvailability();
                            MultiplayerBridge::instance().notifyUiChanged();
                        }
                    });
                };
        }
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
    preloadCountdownAssets();
    gUiNotice = "Creating room...";
    resetAvailabilityTracking();
    gMpSession->createRoom();
    notifyUiChanged();
}

void MultiplayerBridge::quickPlay() noexcept {
    if (!gMpSession) return;
    preloadCountdownAssets();
    gUiNotice = "Searching Quick Play...";
    resetAvailabilityTracking();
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
    preloadCountdownAssets();
    gUiNotice = "Joining room " + code + "...";
    resetAvailabilityTracking();
    gMpSession->joinRoom(code);
    notifyUiChanged();
}

void MultiplayerBridge::leaveRoom() noexcept {
    if (!gMpSession) return;
    cancelActiveDownload();
    gUiNotice.clear();
    resetAvailabilityTracking();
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
    gRememberedModifiers = sel.modifiers;
    gRememberedSongSpeed = sel.songSpeed;
    gModifiersInitialized = true;
    gUiNotice.clear();
    resetAvailabilityTracking();
    gMpSession->selectLevel(sel);
    notifyUiChanged();
}

void MultiplayerBridge::suggest(const xc::protocol::Suggestion& suggestion) noexcept {
    if (!gMpSession) return;
    gMpSession->suggest(suggestion);
    notifyUiChanged();
}

void MultiplayerBridge::setPlayerOptions(const xc::protocol::PlayerOptions& opts) noexcept {
    if (!gMpSession) return;
    gMpSession->setPlayerOptions(opts);
    notifyUiChanged();
}

xc::protocol::ModifierFlags MultiplayerBridge::rememberedModifiers() const noexcept {
    ensureRememberedModifiersInitialized();
    return gRememberedModifiers;
}

xc::protocol::SongSpeed MultiplayerBridge::rememberedSongSpeed() const noexcept {
    ensureRememberedModifiersInitialized();
    return gRememberedSongSpeed;
}

void MultiplayerBridge::setRememberedModifiers(xc::protocol::ModifierFlags flags,
                                               xc::protocol::SongSpeed speed) noexcept {
    gRememberedModifiers = flags;
    gRememberedSongSpeed = speed;
    gModifiersInitialized = true;
    try {
        auto* mainFlow = BSML::Helpers::GetMainFlowCoordinator();
        if (mainFlow && mainFlow->_playerDataModel && mainFlow->_playerDataModel->playerData) {
            mainFlow->_playerDataModel->playerData->SetGameplayModifiers(
                xc::quest::ui::toGameModifiers(flags, speed));
            mainFlow->_playerDataModel->Save();
        }
    } catch (...) {
    }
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

std::optional<BeatSaverPreview> MultiplayerBridge::cachedPreview(const std::string& levelId) const noexcept {
    std::string hash = extractCustomHash(levelId);
    if (hash.empty()) return std::nullopt;
    auto it = gPreviewCache.find(hash);
    if (it == gPreviewCache.end()) return std::nullopt;
    BeatSaverPreview out;
    out.hash = hash;
    out.songName = it->second.info.songName;
    out.songAuthor = it->second.info.songAuthorName;
    out.mapper = it->second.info.levelAuthorName;
    out.downloadUrl = it->second.info.downloadUrl;
    out.coverUrl = it->second.info.coverUrl;
    out.bpm = it->second.info.bpm;
    out.durationSec = it->second.info.durationSec;
    out.coverSprite = it->second.sprite.isAlive() ? it->second.sprite.ptr() : nullptr;
    return out;
}

std::string MultiplayerBridge::harnessSelectSong(int index, bool withNoFail) noexcept {
    try {
        auto levels = SongCore::API::Loading::GetAllLevels();
        int matchIdx = 0;
        for (auto* lvl : levels) {
            if (!lvl || !lvl->levelID) continue;
            auto* stdChar = xc::quest::ui::findBeatmapCharacteristic("Standard");
            if (!stdChar) continue;
            int pickedDiff = -1;
            // Prefer Expert (3) -> Hard (2) -> Normal (1) -> Easy (0) -> ExpertPlus (4)
            std::array<int, 5> pref{3, 2, 1, 0, 4};
            for (int want : pref) {
                if (lvl->GetDifficultyBeatmapData(stdChar, static_cast<GlobalNamespace::BeatmapDifficulty>(want)) != nullptr) {
                    pickedDiff = want;
                    break;
                }
            }
            if (pickedDiff < 0) continue;
            if (matchIdx < index) {
                ++matchIdx;
                continue;
            }

            xc::protocol::LevelSelection sel;
            sel.level.levelId = static_cast<std::string>(lvl->levelID);
            sel.level.characteristic = "Standard";
            sel.level.difficulty = static_cast<xc::protocol::Difficulty>(pickedDiff);
            sel.songName = lvl->songName ? static_cast<std::string>(lvl->songName) : sel.level.levelId;
            sel.songAuthor = lvl->songAuthorName ? static_cast<std::string>(lvl->songAuthorName) : "";
            if (lvl->allMappers && lvl->allMappers.size() > 0 && lvl->allMappers[0]) {
                sel.mapper = static_cast<std::string>(lvl->allMappers[0]);
            }
            sel.modifiers = withNoFail
                ? static_cast<xc::protocol::ModifierFlags>(
                      static_cast<uint32_t>(rememberedModifiers()) |
                      static_cast<uint32_t>(xc::protocol::ModifierFlags::NoFail))
                : rememberedModifiers();
            sel.songSpeed = rememberedSongSpeed();
            selectLevel(sel);
            return "Selected song #" + std::to_string(index) + ": " + sel.songName +
                   " (diff=" + std::to_string(pickedDiff) + ", noFail=" + (withNoFail ? "true" : "false") + ")";
        }
        return "No playable Standard custom songs found at index " + std::to_string(index);
    } catch (const std::exception& e) {
        return std::string("harnessSelectSong exception: ") + e.what();
    } catch (...) {
        return "harnessSelectSong unknown exception";
    }
}

std::string MultiplayerBridge::harnessSelectMissingSong() noexcept {
    try {
        xc::protocol::LevelSelection sel;
        sel.level.levelId = "custom_level_0000000000000000000000000000000000000000";
        sel.level.characteristic = "Standard";
        sel.level.difficulty = xc::protocol::Difficulty::ExpertPlus;
        sel.songName = "Pink Fluffy Unicorns Dancing On Rainbows";
        sel.songAuthor = "Andrew Huang";
        sel.mapper = "Simba";
        sel.modifiers = xc::protocol::ModifierFlags::NoFail;
        sel.songSpeed = xc::protocol::SongSpeed::Normal;
        selectLevel(sel);
        return "Selected missing test song: " + sel.songName;
    } catch (const std::exception& e) {
        return std::string("harnessSelectMissingSong exception: ") + e.what();
    } catch (...) {
        return "harnessSelectMissingSong unknown exception";
    }
}

std::string MultiplayerBridge::harnessSelectCustomLevel(const std::string& levelId,
                                                        int diff,
                                                        const std::string& songName,
                                                        const std::string& songAuthor) noexcept {
    try {
        xc::protocol::LevelSelection sel;
        sel.level.levelId = levelId;
        sel.level.characteristic = "Standard";
        sel.level.difficulty = static_cast<xc::protocol::Difficulty>(std::clamp(diff, 0, 4));
        sel.songName = songName.empty() ? levelId : songName;
        sel.songAuthor = songAuthor;
        sel.modifiers = xc::protocol::ModifierFlags::NoFail;
        sel.songSpeed = xc::protocol::SongSpeed::Normal;
        selectLevel(sel);
        return "Selected custom level: " + sel.songName + " (" + levelId + ")";
    } catch (const std::exception& e) {
        return std::string("harnessSelectCustomLevel exception: ") + e.what();
    } catch (...) {
        return "harnessSelectCustomLevel unknown exception";
    }
}

std::string MultiplayerBridge::harnessPause() noexcept {
    try {
        if (!gInGameplay) return "Not in gameplay";
        if (!gPauseController.isAlive()) {
            gPauseController = UnityEngine::Object::FindObjectOfType<GlobalNamespace::PauseController*>();
        }
        if (!gPauseController.isAlive()) return "PauseController not found";
        gPauseController->Pause();
        bool restartActive = false;
        if (gPauseController->_pauseMenuManager && gPauseController->_pauseMenuManager->_restartButton) {
            restartActive = gPauseController->_pauseMenuManager->_restartButton->get_gameObject()->get_activeSelf();
        }
        bool audioPlaying = gAudioSync.isAlive() &&
            gAudioSync->state == GlobalNamespace::AudioTimeSyncController_State::Playing;
        return std::string("Paused: restartActive=") + (restartActive ? "true" : "false") +
               " audioPlaying=" + (audioPlaying ? "true" : "false") +
               " sabersDisabled=" + (gSabersDisabledByPause ? "true" : "false");
    } catch (const std::exception& e) {
        return std::string("harnessPause exception: ") + e.what();
    } catch (...) {
        return "harnessPause unknown exception";
    }
}

std::string MultiplayerBridge::harnessResume() noexcept {
    try {
        if (!gInGameplay) return "Not in gameplay";
        if (!gPauseController.isAlive()) return "PauseController not found";
        gPauseController->HandlePauseMenuManagerDidPressContinueButton();
        return "Resume triggered";
    } catch (const std::exception& e) {
        return std::string("harnessResume exception: ") + e.what();
    } catch (...) {
        return "harnessResume unknown exception";
    }
}

std::string MultiplayerBridge::harnessQuitLevel() noexcept {
    try {
        if (!gInGameplay) return "Not in gameplay";
        if (gReturnToMenu.isAlive()) {
            gReturnToMenu->ReturnToMenu();
            return "ReturnToMenu triggered";
        }
        if (auto* mainFlow = BSML::Helpers::GetMainFlowCoordinator()) {
            if (mainFlow->_menuTransitionsHelper) {
                mainFlow->_menuTransitionsHelper->StopStandardLevel();
                return "StopStandardLevel triggered";
            }
        }
        return "No return controller available";
    } catch (const std::exception& e) {
        return std::string("harnessQuitLevel exception: ") + e.what();
    } catch (...) {
        return "harnessQuitLevel unknown exception";
    }
}

std::string MultiplayerBridge::harnessStateSummary() const noexcept {
    auto snap = roomSnapshot();
    std::ostringstream ss;
    ss << "inRoom=" << (snap.inRoom ? "true" : "false")
       << " code=" << snap.roomCode
       << " phase=" << phaseName(snap.phase)
       << " players=" << snap.players.size()
       << " inGameplay=" << (gInGameplay ? "true" : "false")
       << " waiting=" << (gWaitingForStart ? "true" : "false")
       << " held=" << (gSongHeld ? "true" : "false")
       << " started=" << (gSongStarted ? "true" : "false")
       << " countdownActive=" << (gCountdown.active ? "true" : "false")
       << " vanillaCd=" << (gCountdown.usingVanillaPrefab ? "true" : "false")
       << " waitingBanner=" << (gWaitingScreenRoot.isAlive() ? "true" : "false")
       << " liveHud=" << (gLiveHudRoot.isAlive() ? "true" : "false")
       << " audioState=" << (gAudioSync.isAlive() ? std::to_string(static_cast<int>(gAudioSync->state)) : "null")
       << " songTime=" << (gAudioSync.isAlive() ? gAudioSync->songTime : -1.0f)
       << " sabersOff=" << (gSabersDisabledByPause ? "true" : "false")
       << " notice=" << gUiNotice;
    return ss.str();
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

        // Poll Addressables preload of the vanilla 3D countdown prefab once requested.
        if (gCountdownPrefabHandleActive && !gCountdownPrefab.isAlive()) {
            try {
                if (gCountdownPrefabHandle.get_IsDone()) {
                    gCountdownPrefabHandleActive = false;
                    if (gCountdownPrefabHandle.get_Status() ==
                        UnityEngine::ResourceManagement::AsyncOperations::AsyncOperationStatus::Succeeded) {
                        gCountdownPrefab = gCountdownPrefabHandle.get_Result();
                        MLog.info("Preloaded vanilla MultiplayerIntroCountdown.prefab (alive={})",
                                  gCountdownPrefab.isAlive());
                    } else {
                        MLog.warn("Vanilla MultiplayerIntroCountdown.prefab preload did not succeed; will use FloatingScreen fallback");
                    }
                }
            } catch (const std::exception& e) {
                gCountdownPrefabHandleActive = false;
                MLog.warn("Countdown prefab preload check exception: {}", e.what());
            } catch (...) {
                gCountdownPrefabHandleActive = false;
            }
        }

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
        gCountdownPrefabRequested = false;
        gCountdownPrefabHandleActive = false;
        gCountdownPrefab = nullptr;
        gCachedBuildUpClip = nullptr;
        gCachedReadyClip = nullptr;
        gCachedSetClip = nullptr;
        gCachedGoClip = nullptr;
        gSynthTickClip = nullptr;
        gSynthGoClip = nullptr;
        gPreviewCache.clear();
        gPreviewCacheOrder.clear();
        gPreviewInFlight.clear();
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
        MLog.info("Room returned to Lobby during gameplay -> returning cleanly to lobby");
        gForcedReturnToLobby = true;
        bool usedReturnCtrl = false;
        if (gReturnToMenu.isAlive()) {
            try {
                gReturnToMenu->ReturnToMenu();
                usedReturnCtrl = true;
            } catch (...) {
            }
        }
        cleanupGameplayObjects();
        gInGameplay = false;
        gWaitingForStart = false;
        gSongHeld = false;
        gSongStarted = false;
        if (!usedReturnCtrl) {
            if (auto* mainFlow = BSML::Helpers::GetMainFlowCoordinator()) {
                if (mainFlow->_menuTransitionsHelper) {
                    mainFlow->_menuTransitionsHelper->StopStandardLevel();
                }
            }
        }
    } else if (gInGameplay && (!snap.inRoom || snap.connectionState == xc::multiplayer::ConnectionState::Disconnected)) {
        // Never leave the player frozen at the start gate if disconnected mid-load.
        if (gWaitingForStart && gSongHeld && !gSongStarted && gGameSongController.isAlive()) {
            MLog.warn("Disconnected while waiting at start gate -> releasing song");
            hideWaitingBanner();
            gSongStarted = true;
            gWaitingForStart = false;
            gGameSongController->StartSong(gHeldStartOffsetSec);
        }
    }

    ensureMapAvailability();
    notifyUiChanged();
}

void MultiplayerBridge::ensureMapAvailability() noexcept {
    if (!gMpSession) return;
    auto snap = gMpSession->snapshot();
    if (!snap.inRoom || !snap.selection.has_value()) {
        if (gDownloadActive) {
            cancelActiveDownload();
        }
        resetAvailabilityTracking();
        return;
    }

    const std::string& levelId = snap.selection->level.levelId;
    if (levelId.empty()) return;
    const std::string selKey = makeSelectionKey(snap);

    // Always check local availability first: if SongCore just finished loading a map
    // (even after an earlier Unavailable), immediately promote to Ready!
    auto* existing = findBeatmapLevel(levelId);
    if (existing != nullptr) {
        if (selKey == gLastReportedSelectionKey &&
            gLastReportedAvail == xc::protocol::MapAvailability::Ready) {
            return;
        }
        if (gDownloadActive && gActiveDownloadLevelId != levelId) {
            cancelActiveDownload();
        }
        clearRateLimitNoticeIfPresent();
        gLastCheckedSelectionKey = selKey;
        gLastReportedSelectionKey = selKey;
        gLastReportedLevelId = levelId;
        gLastReportedAvail = xc::protocol::MapAvailability::Ready;
        gMpSession->setMapAvailability(xc::protocol::MapAvailability::Ready);
        return;
    }

    // Do not retry a failed download in a loop for the exact same selection.
    if (selKey == gLastReportedSelectionKey &&
        gLastReportedAvail == xc::protocol::MapAvailability::Unavailable) {
        return;
    }

    // Already downloading this exact map (even if host tweaked difficulty/modifiers).
    if (gDownloadActive && gActiveDownloadLevelId == levelId) {
        if (selKey != gLastReportedSelectionKey) {
            gLastCheckedSelectionKey = selKey;
            gLastReportedSelectionKey = selKey;
            gLastReportedLevelId = levelId;
            gLastReportedAvail = xc::protocol::MapAvailability::Downloading;
            gMpSession->setMapAvailability(xc::protocol::MapAvailability::Downloading);
        }
        return;
    }

    // Host switched to a different unowned map while a previous download was running -> cancel old one.
    if (gDownloadActive && gActiveDownloadLevelId != levelId) {
        cancelActiveDownload();
    }

    gLastCheckedSelectionKey = selKey;

    std::string hash = extractCustomHash(levelId);
    if (hash.empty()) {
        gLastReportedSelectionKey = selKey;
        gLastReportedLevelId = levelId;
        gLastReportedAvail = xc::protocol::MapAvailability::Unavailable;
        gMpSession->setMapAvailability(xc::protocol::MapAvailability::Unavailable);
        return;
    }

    // Fetch ONLY lightweight BeatSaver metadata + cover JPEG (~20-40 KB, RAM-only) while browsing
    // so the player immediately sees real cover art, duration & BPM with ZERO disk I/O or SongCore refresh!
    requestBeatSaverPreview(hash);

    // Defer the full map ZIP download + SongCore refresh until the Host actually starts the round
    // (StartStage::WaitingForMaps), matching PC MapAvailabilityReporter 1:1!
    const bool shouldDownloadNow = (snap.startStage == xc::protocol::StartStage::WaitingForMaps);
    if (shouldDownloadNow) {
        startDownloadForSelection(selKey, levelId, hash);
        return;
    }

    if (selKey == gLastReportedSelectionKey &&
        gLastReportedAvail == xc::protocol::MapAvailability::NeedsDownload) {
        return;
    }
    gLastReportedSelectionKey = selKey;
    gLastReportedLevelId = levelId;
    gLastReportedAvail = xc::protocol::MapAvailability::NeedsDownload;
    gMpSession->setMapAvailability(xc::protocol::MapAvailability::NeedsDownload);
}

void MultiplayerBridge::requestBeatSaverPreview(std::string hash) noexcept {
    if (hash.empty()) return;
    if (gPreviewCache.find(hash) != gPreviewCache.end()) return;
    if (gPreviewInFlight.find(hash) != gPreviewInFlight.end()) return;
    gPreviewInFlight.insert(hash);

    MLog.info("Fetching BeatSaver cover preview for hash={}", hash);

    std::thread([hash = std::move(hash)]() {
        std::optional<xc::multiplayer::BeatSaverMapInfo> meta;
        std::vector<uint8_t> coverBytes;
        try {
            auto http = createWebUtilsHttpTransport();
            xc::multiplayer::RestClient rest(http);
            auto bsInfo = rest.getBeatSaverMapByHash(hash);
            if (bsInfo) {
                meta = std::move(bsInfo.value);
                if (!meta->coverUrl.empty()) {
                    coverBytes = fetchUrlBytes(meta->coverUrl, 2 * 1024 * 1024, 10);
                }
            }
        } catch (const std::exception& e) {
            MLog.warn("BeatSaver preview fetch exception for {}: {}", hash, e.what());
        } catch (...) {
        }

        BSML::MainThreadScheduler::Schedule(
            [hash = std::move(hash), meta = std::move(meta), coverBytes = std::move(coverBytes)]() mutable {
                gPreviewInFlight.erase(hash);
                if (!meta.has_value()) {
                    return;
                }
                try {
                    evictOldestPreviewIfNeeded();
                    auto& entry = gPreviewCache[hash];
                    entry.info = std::move(*meta);

                    if (!coverBytes.empty()) {
                        auto* tex = UnityEngine::Texture2D::New_ctor(
                            2, 2, UnityEngine::TextureFormat::RGBA32, false);
                        if (tex) {
                            ArrayW<uint8_t> arr(static_cast<il2cpp_array_size_t>(coverBytes.size()));
                            std::memcpy(arr.begin(), coverBytes.data(), coverBytes.size());
                            if (UnityEngine::ImageConversion::LoadImage(tex, arr, true)) {
                                auto sp = UnityEngine::Sprite::Create(
                                    tex,
                                    UnityEngine::Rect(0.0f, 0.0f,
                                                      static_cast<float>(tex->get_width()),
                                                      static_cast<float>(tex->get_height())),
                                    UnityEngine::Vector2(0.5f, 0.5f),
                                    100.0f);
                                if (sp) {
                                    entry.texture = tex;
                                    entry.sprite = sp.ptr();
                                } else {
                                    UnityEngine::Object::Destroy(tex);
                                }
                            } else {
                                UnityEngine::Object::Destroy(tex);
                            }
                        }
                    }

                    const bool hasSprite = entry.sprite.isAlive();
                    const std::string title = entry.info.songName;
                    gPreviewCacheOrder.push_back(hash);
                    MLog.info("BeatSaver preview cached for {} ('{}', coverLoaded={}, bytes={})",
                              hash, title, hasSprite, coverBytes.size());
                    MultiplayerBridge::instance().notifyUiChanged();
                } catch (const std::exception& e) {
                    MLog.warn("BeatSaver preview decode exception for {}: {}", hash, e.what());
                } catch (...) {
                }
            });
    }).detach();
}

void MultiplayerBridge::cancelActiveDownload() noexcept {
    ++gDownloadGen;
    if (gActiveDownloadCancel) {
        gActiveDownloadCancel->store(true, std::memory_order_release);
        gActiveDownloadCancel.reset();
    }
    gDownloadActive = false;
    gActiveDownloadLevelId.clear();
    gActiveDownloadHash.clear();
    gPendingMapShareHash.clear();
}

void MultiplayerBridge::startDownloadForSelection(std::string selKey,
                                                  std::string levelId,
                                                  std::string hash) noexcept {
    if (!gMpSession) return;

    // Cancel any previous download and advance generation so stale callbacks are ignored.
    if (gActiveDownloadCancel) {
        gActiveDownloadCancel->store(true, std::memory_order_release);
    }
    const uint64_t myGen = ++gDownloadGen;
    auto cancelFlag = std::make_shared<std::atomic<bool>>(false);
    gActiveDownloadCancel = cancelFlag;
    gDownloadActive = true;
    gActiveDownloadLevelId = levelId;
    gActiveDownloadHash = hash;
    gLastCheckedSelectionKey = selKey;
    gLastReportedSelectionKey = selKey;
    gLastReportedLevelId = levelId;
    gLastReportedAvail = xc::protocol::MapAvailability::Downloading;

    clearRateLimitNoticeIfPresent();
    gMpSession->setMapAvailability(xc::protocol::MapAvailability::Downloading);
    gMpSession->sendMapProgress(0);

    std::string serverUrl = gMpSession->config().serverUrl;
    std::string customRoot = SongCore::API::Loading::GetPreferredCustomLevelPath().string();
    if (customRoot.empty()) {
        customRoot = "/sdcard/ModData/com.beatgames.beatsaber/Mods/SongCore/CustomLevels";
    }

    std::optional<xc::multiplayer::BeatSaverMapInfo> cachedMeta;
    if (auto it = gPreviewCache.find(hash); it != gPreviewCache.end() && !it->second.info.downloadUrl.empty()) {
        cachedMeta = it->second.info;
    }

    MLog.info("Starting background map download for hash={} (gen={}, cachedMeta={})",
              hash, myGen, cachedMeta.has_value());

    auto lastPct = std::make_shared<std::atomic<int>>(0);
    auto lastSentMs = std::make_shared<std::atomic<int64_t>>(
        xc::multiplayer::MultiplayerSession::nowMonoMs());

    std::thread([myGen, levelId = std::move(levelId), hash = std::move(hash),
                 serverUrl = std::move(serverUrl), customRoot = std::move(customRoot),
                 cancelFlag = std::move(cancelFlag), lastPct = std::move(lastPct),
                 lastSentMs = std::move(lastSentMs), cachedMeta = std::move(cachedMeta)]() {
        bool downloaded = false;
        bool tryMapShare = false;
        std::string destDir;
        std::string tmpZip = customRoot + "/.xc_dl_" + hash + "_" + std::to_string(myGen) + ".zip";

        try {
            auto http = createWebUtilsHttpTransport();
            xc::multiplayer::RestClient rest(http);

            // Throttle progress strictly (>= 5% step AND >= 250 ms interval) so we never flood
            // BSML::MainThreadScheduler or trigger server RateLimited errors!
            auto onProgress = [myGen, cancelFlag, lastPct, lastSentMs](uint64_t done, uint64_t total) {
                if (total == 0 || cancelFlag->load(std::memory_order_acquire)) return;
                int pct = static_cast<int>(std::min<uint64_t>(99, (done * 100) / total));
                int prev = lastPct->load(std::memory_order_relaxed);
                int64_t nowMs = xc::multiplayer::MultiplayerSession::nowMonoMs();
                int64_t prevMs = lastSentMs->load(std::memory_order_relaxed);
                if (pct < prev + 5 || (nowMs - prevMs) < 250) {
                    return;
                }
                lastPct->store(pct, std::memory_order_relaxed);
                lastSentMs->store(nowMs, std::memory_order_relaxed);
                uint8_t u8pct = static_cast<uint8_t>(pct);
                BSML::MainThreadScheduler::Schedule([myGen, u8pct]() {
                    if (myGen != gDownloadGen || !gMpSession) return;
                    gMpSession->sendMapProgress(u8pct);
                    MultiplayerBridge::instance().notifyUiChanged();
                });
            };

            std::optional<xc::multiplayer::BeatSaverMapInfo> bsInfo = cachedMeta;
            if (!bsInfo.has_value() || bsInfo->downloadUrl.empty()) {
                auto fetched = rest.getBeatSaverMapByHash(hash);
                if (fetched) {
                    bsInfo = std::move(fetched.value);
                }
            }
            if (bsInfo.has_value() && !bsInfo->downloadUrl.empty()) {
                auto dl = rest.downloadBeatSaverZip(bsInfo->downloadUrl, tmpZip, onProgress, cancelFlag.get());
                if (dl && !cancelFlag->load(std::memory_order_acquire)) {
                    std::string folder = xc::multiplayer::RestClient::buildBeatSaverFolderName(*bsInfo);
                    destDir = customRoot + "/" + folder;
                    xc::multiplayer::ZipExtractOptions opts;
                    opts.flatOnly = false;
                    auto ex = xc::multiplayer::extractZipToDirectory(tmpZip, destDir, opts);
                    downloaded = ex.ok;
                    if (!ex.ok) {
                        MLog.warn("BeatSaver ZIP extract failed for {}: {}", hash, ex.error);
                    }
                }
            } else if (!cancelFlag->load(std::memory_order_acquire)) {
                auto shared = rest.downloadSharedMap(serverUrl, hash, tmpZip, onProgress, cancelFlag.get());
                if (shared && !cancelFlag->load(std::memory_order_acquire)) {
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

        BSML::MainThreadScheduler::Schedule([myGen, levelId, hash, destDir, downloaded, tryMapShare, cancelFlag]() {
            if (myGen != gDownloadGen || cancelFlag->load(std::memory_order_acquire)) {
                return;
            }
            gActiveDownloadCancel.reset();

            auto finishDownloadState = []() {
                gDownloadActive = false;
                gActiveDownloadLevelId.clear();
                gActiveDownloadHash.clear();
            };

            if (!gMpSession) {
                finishDownloadState();
                return;
            }
            auto snap = gMpSession->snapshot();
            if (!snap.inRoom || !snap.selection.has_value()) {
                finishDownloadState();
                return;
            }

            if (downloaded) {
                // Keep gDownloadActive=true and gActiveDownloadLevelId set until SongCore finishes
                // indexing so periodic room updates (pings, peer state) do NOT trigger a duplicate download!
                MLog.info("Map {} downloaded & extracted to '{}' -> refreshing SongCore", hash, destDir);
                gMpSession->sendMapProgress(100);

                auto refreshFuture = SongCore::API::Loading::RefreshSongs(false);
                auto sharedFut = std::make_shared<std::shared_future<void>>(std::move(refreshFuture));
                const int64_t refreshStartMs = xc::multiplayer::MultiplayerSession::nowMonoMs();

                // Wait for SongCore's real RefreshSongs future (and !AreSongsRefreshing()) instead of
                // a fixed timer, so large custom song libraries never race and lock into Unavailable!
                BSML::MainThreadScheduler::ScheduleUntil(
                    [myGen, sharedFut, refreshStartMs]() -> bool {
                        if (myGen != gDownloadGen) return true;
                        const int64_t elapsed = xc::multiplayer::MultiplayerSession::nowMonoMs() - refreshStartMs;
                        if (elapsed >= 45000) return true;
                        const bool refreshing = SongCore::API::Loading::AreSongsRefreshing();
                        if (sharedFut->valid()) {
                            const bool futReady =
                                sharedFut->wait_for(std::chrono::seconds(0)) == std::future_status::ready;
                            return futReady && !refreshing;
                        }
                        return elapsed >= 250 && !refreshing;
                    },
                    [myGen, levelId, hash, refreshStartMs]() {
                        if (myGen != gDownloadGen) return;
                        gDownloadActive = false;
                        gActiveDownloadLevelId.clear();
                        gActiveDownloadHash.clear();
                        if (!gMpSession) return;
                        const int64_t elapsed = xc::multiplayer::MultiplayerSession::nowMonoMs() - refreshStartMs;
                        auto curSnap = gMpSession->snapshot();
                        if (!curSnap.inRoom || !curSnap.selection.has_value()) return;

                        if (curSnap.selection->level.levelId != levelId) {
                            MLog.info("Selection changed during SongCore refresh -> re-evaluating");
                            MultiplayerBridge::instance().ensureMapAvailability();
                            MultiplayerBridge::instance().notifyUiChanged();
                            return;
                        }

                        const std::string curKey = makeSelectionKey(curSnap);
                        auto* loaded = findBeatmapLevel(levelId);
                        if (loaded != nullptr) {
                            std::string loadedId = loaded->levelID ? static_cast<std::string>(loaded->levelID) : "";
                            bool inModel = false;
                            if (auto* mf = BSML::Helpers::GetMainFlowCoordinator()) {
                                if (mf->_beatmapLevelsModel && loaded->levelID) {
                                    inModel = (mf->_beatmapLevelsModel->GetBeatmapLevel(loaded->levelID) != nullptr);
                                }
                            }
                            MLog.info("Map {} ready in SongCore after {} ms (levelID='{}', inBeatmapLevelsModel={}) -> reporting Ready",
                                      hash, elapsed, loadedId, inModel);
                            clearRateLimitNoticeIfPresent();
                            gLastCheckedSelectionKey = curKey;
                            gLastReportedSelectionKey = curKey;
                            gLastReportedLevelId = levelId;
                            gLastReportedAvail = xc::protocol::MapAvailability::Ready;
                            gMpSession->setMapAvailability(xc::protocol::MapAvailability::Ready);
                        } else {
                            MLog.warn("Map {} still missing from SongCore after {} ms refresh -> reporting Unavailable",
                                      hash, elapsed);
                            gLastCheckedSelectionKey = curKey;
                            gLastReportedSelectionKey = curKey;
                            gLastReportedLevelId = levelId;
                            gLastReportedAvail = xc::protocol::MapAvailability::Unavailable;
                            gMpSession->setMapAvailability(xc::protocol::MapAvailability::Unavailable);
                        }
                        MultiplayerBridge::instance().notifyUiChanged();
                    });
            } else if (tryMapShare) {
                finishDownloadState();
                MLog.info("BeatSaver miss for {} -> requesting server MapShare", hash);
                gPendingMapShareHash = hash;
                gMpSession->requestMapShare(hash);
            } else {
                finishDownloadState();
                if (snap.selection->level.levelId == levelId) {
                    const std::string curKey = makeSelectionKey(snap);
                    gLastCheckedSelectionKey = curKey;
                    gLastReportedSelectionKey = curKey;
                    gLastReportedLevelId = levelId;
                    gLastReportedAvail = xc::protocol::MapAvailability::Unavailable;
                    gMpSession->setMapAvailability(xc::protocol::MapAvailability::Unavailable);
                }
                MultiplayerBridge::instance().notifyUiChanged();
            }
        });
    }).detach();
}

void MultiplayerBridge::preloadCountdownAssets() noexcept {
    if (gCountdownPrefabRequested) return;
    gCountdownPrefabRequested = true;
    try {
        tryFindOriginalCountdownClips();
        ensureSynthCountdownClips();
        Il2CppString* keyStr = StringW("Assets/Prefabs/Effects/MultiplayerIntroCountdown.prefab");
        auto* keyObj = reinterpret_cast<System::Object*>(keyStr);
        gCountdownPrefabHandle =
            UnityEngine::AddressableAssets::Addressables::LoadAssetAsync<UnityEngine::GameObject*>(keyObj);
        gCountdownPrefabHandleActive = true;
        MLog.info("Requested Addressables preload for MultiplayerIntroCountdown.prefab");
    } catch (const std::exception& e) {
        gCountdownPrefabHandleActive = false;
        MLog.warn("Could not start countdown prefab preload: {}", e.what());
    } catch (...) {
        gCountdownPrefabHandleActive = false;
    }
}

void MultiplayerBridge::showWaitingBanner() noexcept {
    try {
        if (gWaitingScreenRoot.isAlive()) {
            gWaitingScreenRoot->SetActive(true);
            return;
        }
        auto* screen = BSML::FloatingScreen::CreateFloatingScreen(
            UnityEngine::Vector2(115.0f, 22.0f),
            false,
            UnityEngine::Vector3(0.0f, 2.25f, 5.5f),
            UnityEngine::Quaternion::get_identity(),
            0.0f,
            false);
        if (!screen) return;
        screen->get_gameObject()->set_name("XC_WaitingBanner");
        auto* txt = BSML::Lite::CreateText(
            screen->get_transform(),
            "WAITING FOR PLAYERS...",
            static_cast<TMPro::FontStyles>(
                static_cast<int>(TMPro::FontStyles::Bold) | static_cast<int>(TMPro::FontStyles::Italic)),
            7.2f,
            UnityEngine::Vector2(0.0f, 0.0f),
            UnityEngine::Vector2(112.0f, 20.0f));
        if (txt) {
            txt->set_alignment(TMPro::TextAlignmentOptions::Center);
            txt->set_color(UnityEngine::Color(0.30f, 0.88f, 1.0f, 0.95f));
            txt->set_enableWordWrapping(false);
            gWaitingBannerText = txt;
        }
        gWaitingScreenRoot = screen->get_gameObject();
    } catch (const std::exception& e) {
        MLog.warn("showWaitingBanner exception: {}", e.what());
    } catch (...) {
    }
}

void MultiplayerBridge::hideWaitingBanner() noexcept {
    destroyObjectSafe(gWaitingScreenRoot);
    gWaitingBannerText = nullptr;
}

void MultiplayerBridge::createLiveScoreboard() noexcept {
    try {
        if (gLiveHudRoot.isAlive()) return;
        // Exact PC LiveScoreboard.cs placement: left of notes, angled toward player, crisp & readable.
        auto* screen = BSML::FloatingScreen::CreateFloatingScreen(
            UnityEngine::Vector2(70.0f, 52.0f),
            false,
            UnityEngine::Vector3(-2.35f, 1.75f, 2.75f),
            UnityEngine::Quaternion::Euler(0.0f, -32.0f, 0.0f),
            0.0f,
            true);
        if (!screen) return;
        screen->get_gameObject()->set_name("XC_LiveScoreboard");

        // Translucent dark glass backing (never opaque pitch black).
        auto imgs = screen->get_gameObject()->GetComponentsInChildren<HMUI::ImageView*>(true);
        if (imgs) {
            for (int i = 0; i < static_cast<int>(imgs.size()); ++i) {
                if (auto* img = imgs[i]) {
                    img->set_gradient(false);
                    img->set_color(UnityEngine::Color(0.03f, 0.05f, 0.11f, 0.62f));
                }
            }
        }

        auto* txt = BSML::Lite::CreateText(
            screen->get_transform(),
            "<color=#00E5FF>XC</color> Live\n",
            TMPro::FontStyles::Normal,
            4.8f,
            UnityEngine::Vector2(0.0f, 0.0f),
            UnityEngine::Vector2(64.0f, 46.0f));
        if (txt) {
            txt->set_alignment(TMPro::TextAlignmentOptions::TopLeft);
            txt->set_enableWordWrapping(false);
            txt->set_overflowMode(TMPro::TextOverflowModes::Ellipsis);
            if (auto rt = txt->get_rectTransform()) {
                rt->set_anchorMin(UnityEngine::Vector2(0.0f, 0.0f));
                rt->set_anchorMax(UnityEngine::Vector2(1.0f, 1.0f));
                rt->set_offsetMin(UnityEngine::Vector2(3.0f, 2.0f));
                rt->set_offsetMax(UnityEngine::Vector2(-3.0f, -2.0f));
            }
            gLiveHudText = txt;
        }
        gLiveHudRoot = screen->get_gameObject();
        updateLiveLeaderboardHud();
    } catch (const std::exception& e) {
        MLog.warn("createLiveScoreboard exception: {}", e.what());
    } catch (...) {
    }
}

void MultiplayerBridge::onSongHeldOnMainThread() noexcept {
    try {
        if (!gMpSession) return;
        if (gLocalStartMonoMs == 0) {
            showWaitingBanner();
        }
        if (!gLoadedReported) {
            gLoadedReported = true;
            MLog.info("Song held cleanly at start gate -> sending LevelLoaded(true)");
            gMpSession->sendLevelLoaded(true);
        }
    } catch (const std::exception& e) {
        MLog.error("onSongHeldOnMainThread exception: {}", e.what());
    } catch (...) {
    }
}

void MultiplayerBridge::startIntroCountdown(float remainingSec) noexcept {
    try {
        hideWaitingBanner();
        destroyCountdownAnim();

        if (remainingSec < 0.8f) {
            return;
        }

        // Refresh audio clips if Beat Saber loaded them.
        tryFindOriginalCountdownClips();
        ensureSynthCountdownClips();

        // Check if Addressables preload finished right now.
        if (gCountdownPrefabHandleActive && !gCountdownPrefab.isAlive()) {
            try {
                if (gCountdownPrefabHandle.get_IsDone()) {
                    gCountdownPrefabHandleActive = false;
                    if (gCountdownPrefabHandle.get_Status() ==
                        UnityEngine::ResourceManagement::AsyncOperations::AsyncOperationStatus::Succeeded) {
                        gCountdownPrefab = gCountdownPrefabHandle.get_Result();
                    }
                }
            } catch (...) {
                gCountdownPrefabHandleActive = false;
            }
        }

        constexpr float kAppearSec = 0.25f;
        constexpr float kHoldSec = 0.55f;
        constexpr float kFadeSec = 0.45f;

        gCountdown.startMonoMs = xc::multiplayer::MultiplayerSession::nowMonoMs();
        gCountdown.spanSec = std::clamp(remainingSec - kAppearSec, 1.4f, 3.0f);
        gCountdown.initialDelaySec = std::max(0.0f, remainingSec - kAppearSec - gCountdown.spanSec);
        gCountdown.wordAtSec = {
            gCountdown.initialDelaySec,
            gCountdown.initialDelaySec + gCountdown.spanSec * 0.5f,
            gCountdown.initialDelaySec + gCountdown.spanSec
        };
        gCountdown.buildUpAtSec = std::max(0.0f, gCountdown.initialDelaySec + gCountdown.spanSec - 2.0f + 0.15f);
        gCountdown.finishAtSec = gCountdown.wordAtSec[2] + kAppearSec + kHoldSec + kFadeSec * 1.4f + 0.35f;

        // Path A: Beat Saber's original 4-layer 3D glowing MultiplayerIntroCountdown.prefab!
        if (gCountdownPrefab.isAlive()) {
            try {
                auto* instance = UnityEngine::Object::Instantiate(gCountdownPrefab.ptr());
                if (instance) {
                    instance->set_name("XcVanillaIntroCountdown");

                    // Remove MultiplayerOffsetPositionByLocalPlayerPosition (depends on MP scene).
                    auto offsets = instance->GetComponentsInChildren<GlobalNamespace::MultiplayerOffsetPositionByLocalPlayerPosition*>(true);
                    if (offsets) {
                        for (int i = 0; i < static_cast<int>(offsets.size()); ++i) {
                            if (auto* off = offsets[i]) {
                                off->set_enabled(false);
                                UnityEngine::Object::Destroy(off);
                            }
                        }
                    }

                    // Extract any AudioClips embedded on MultiplayerIntroCountdown if present.
                    if (auto* mpCd = instance->GetComponentInChildren<GlobalNamespace::MultiplayerIntroCountdown*>(true)) {
                        if (mpCd->_buildUpClip && !gCachedBuildUpClip.isAlive()) gCachedBuildUpClip = mpCd->_buildUpClip.ptr();
                        if (mpCd->_readyClip && !gCachedReadyClip.isAlive()) gCachedReadyClip = mpCd->_readyClip.ptr();
                        if (mpCd->_setClip && !gCachedSetClip.isAlive()) gCachedSetClip = mpCd->_setClip.ptr();
                        if (mpCd->_goClip && !gCachedGoClip.isAlive()) gCachedGoClip = mpCd->_goClip.ptr();
                    }

                    instance->SetActive(true);
                    auto tr = instance->get_transform();
                    auto ready = tr->Find("Ready");
                    auto set = tr->Find("Set");
                    auto go = tr->Find("Go");

                    if (ready && set && go) {
                        // Closer & cleanly scaled down, matching PC IntroCountdown.cs!
                        tr->SetPositionAndRotation(UnityEngine::Vector3(0.0f, 2.45f, 9.5f),
                                                   UnityEngine::Quaternion::get_identity());
                        tr->set_localScale(UnityEngine::Vector3(0.30f, 0.30f, 0.30f));

                        auto allTr = instance->GetComponentsInChildren<UnityEngine::Transform*>(true);
                        if (allTr) {
                            for (int i = 0; i < static_cast<int>(allTr.size()); ++i) {
                                if (auto* t = allTr[i]) {
                                    t->get_gameObject()->set_layer(0);
                                }
                            }
                        }

                        auto audioSrc = instance->GetComponentInChildren<UnityEngine::AudioSource*>(true);
                        if (!audioSrc) {
                            audioSrc = instance->AddComponent<UnityEngine::AudioSource*>();
                        }
                        if (audioSrc) {
                            audioSrc->set_spatialBlend(0.0f);
                            audioSrc->set_volume(0.95f);
                            gCountdown.audioSource = audioSrc;
                        }

                        std::array<UnityEngine::Transform*, 3> groups{ready.ptr(), set.ptr(), go.ptr()};
                        for (int i = 0; i < 3; ++i) {
                            groups[i]->get_gameObject()->SetActive(false);
                            gCountdown.vanillaGroups[i] = groups[i];
                            auto tmps = groups[i]->get_gameObject()->GetComponentsInChildren<TMPro::TextMeshPro*>(true);
                            if (tmps) {
                                for (int k = 0; k < static_cast<int>(tmps.size()); ++k) {
                                    if (auto* tmp = tmps[k]) {
                                        if (k == 0 && tmp->get_fontSize() > 1.0f) {
                                            gCountdown.baseFontSizes[i] = tmp->get_fontSize();
                                        }
                                        gCountdown.vanillaTexts[i].emplace_back(tmp);
                                    }
                                }
                            }
                        }

                        gCountdown.root = instance;
                        gCountdown.usingVanillaPrefab = true;
                        gCountdown.active = true;
                        MLog.info("Started vanilla 3D MultiplayerIntroCountdown ({:.2f}s, origAudio={})",
                                  remainingSec, gCachedReadyClip.isAlive());
                        return;
                    }
                    UnityEngine::Object::Destroy(instance);
                }
            } catch (const std::exception& e) {
                MLog.warn("Vanilla countdown prefab instantiation failed, falling back to FloatingScreen: {}", e.what());
            } catch (...) {
            }
        }

        // Path B: Crisp BSML FloatingScreen fallback (guaranteed Teko SDF font visible in VR!).
        auto* screen = BSML::FloatingScreen::CreateFloatingScreen(
            UnityEngine::Vector2(140.0f, 44.0f),
            false,
            UnityEngine::Vector3(0.0f, 2.3f, 6.0f),
            UnityEngine::Quaternion::get_identity(),
            0.0f,
            false);
        if (!screen) return;
        screen->get_gameObject()->set_name("XC_CountdownFallback");
        auto* txt = BSML::Lite::CreateText(
            screen->get_transform(),
            "",
            static_cast<TMPro::FontStyles>(
                static_cast<int>(TMPro::FontStyles::Bold) | static_cast<int>(TMPro::FontStyles::Italic)),
            26.0f,
            UnityEngine::Vector2(0.0f, 0.0f),
            UnityEngine::Vector2(136.0f, 42.0f));
        if (txt) {
            txt->set_alignment(TMPro::TextAlignmentOptions::Center);
            txt->set_alpha(0.0f);
            gCountdown.fallbackText = txt;
        }
        auto* audioSrc = screen->get_gameObject()->AddComponent<UnityEngine::AudioSource*>();
        if (audioSrc) {
            audioSrc->set_spatialBlend(0.0f);
            audioSrc->set_volume(0.95f);
            gCountdown.audioSource = audioSrc;
        }
        gCountdown.root = screen->get_gameObject();
        gCountdown.usingVanillaPrefab = false;
        gCountdown.active = true;
        MLog.info("Started BSML FloatingScreen countdown fallback ({:.2f}s)", remainingSec);
    } catch (const std::exception& e) {
        MLog.warn("startIntroCountdown exception: {}", e.what());
    } catch (...) {
    }
}

void MultiplayerBridge::tickIntroCountdown(int64_t nowMs) noexcept {
    if (!gCountdown.active) return;
    try {
        const float elapsed = static_cast<float>(nowMs - gCountdown.startMonoMs) / 1000.0f;
        if (elapsed >= gCountdown.finishAtSec || !gCountdown.root.isAlive()) {
            destroyCountdownAnim();
            return;
        }

        constexpr float kAppearSec = 0.25f;
        constexpr float kHoldSec = 0.55f;
        constexpr float kFadeSec = 0.45f;
        constexpr float kLayerSplitMetres = 0.75f;
        constexpr float kSoundDelaySec = 0.15f;

        if (!gCountdown.buildUpPlayed && elapsed >= gCountdown.buildUpAtSec) {
            gCountdown.buildUpPlayed = true;
            if (gCountdown.audioSource.isAlive() && gCachedBuildUpClip.isAlive()) {
                gCountdown.audioSource->PlayOneShot(gCachedBuildUpClip.ptr());
            }
        }

        auto playWordClip = [&](int idx) {
            if (!gCountdown.audioSource.isAlive()) return;
            UnityEngine::AudioClip* clip = nullptr;
            if (idx == 0) {
                clip = gCachedReadyClip.isAlive() ? gCachedReadyClip.ptr() : gSynthTickClip.ptr();
            } else if (idx == 1) {
                clip = gCachedSetClip.isAlive() ? gCachedSetClip.ptr() : gSynthTickClip.ptr();
            } else {
                clip = gCachedGoClip.isAlive() ? gCachedGoClip.ptr() : gSynthGoClip.ptr();
            }
            if (clip) {
                gCountdown.audioSource->PlayOneShot(clip);
            }
        };

        if (gCountdown.usingVanillaPrefab) {
            for (int i = 0; i < 3; ++i) {
                if (!gCountdown.wordAudioPlayed[i] && elapsed >= gCountdown.wordAtSec[i] + kSoundDelaySec) {
                    gCountdown.wordAudioPlayed[i] = true;
                    playWordClip(i);
                }

                auto& grp = gCountdown.vanillaGroups[i];
                if (!grp.isAlive()) continue;

                const bool isGo = (i == 2);
                const float fadeDur = isGo ? kFadeSec * 1.4f : kFadeSec;
                const float wordTotal = kAppearSec + kHoldSec + fadeDur;
                const float t = elapsed - gCountdown.wordAtSec[i];

                if (t < 0.0f || t >= wordTotal) {
                    if (grp->get_gameObject()->get_activeSelf()) {
                        grp->get_gameObject()->SetActive(false);
                    }
                    continue;
                }

                if (!grp->get_gameObject()->get_activeSelf()) {
                    grp->get_gameObject()->SetActive(true);
                    grp->set_localRotation(UnityEngine::Quaternion::get_identity());
                    grp->set_localScale(UnityEngine::Vector3(1.0f, 1.0f, 1.0f));
                }

                const float u = std::clamp(t / wordTotal, 0.0f, 1.0f);
                const float appear = std::clamp(t / kAppearSec, 0.0f, 1.0f);
                const float fade = (t <= kAppearSec + kHoldSec)
                    ? 1.0f
                    : 1.0f - std::clamp((t - kAppearSec - kHoldSec) / fadeDur, 0.0f, 1.0f);
                const float alpha = std::min(appear, fade);

                const float easedZ = 1.0f - std::pow(1.0f - u, 2.5f);
                const float zPos = 10.0f + (-5.0f - 10.0f) * easedZ;
                grp->set_localPosition(UnityEngine::Vector3(0.0f, 0.0f, zPos));

                const float pop = 1.45f + (1.0f - 1.45f) * (1.0f - std::pow(1.0f - appear, 3.0f));
                const float split = kLayerSplitMetres * u;
                const float r = isGo ? 0.20f : 1.0f;
                const float g = isGo ? 0.92f : 1.0f;
                const float b = 1.0f;

                auto& layers = gCountdown.vanillaTexts[i];
                const std::size_t n = layers.size();
                for (std::size_t k = 0; k < n; ++k) {
                    if (!layers[k].isAlive()) continue;
                    auto* tmp = layers[k].ptr();
                    if (!tmp->get_gameObject()->get_activeSelf()) {
                        tmp->get_gameObject()->SetActive(true);
                    }
                    if (!tmp->get_enabled()) {
                        tmp->set_enabled(true);
                    }
                    if (auto* mr = tmp->GetComponent<UnityEngine::MeshRenderer*>()) {
                        if (!mr->get_enabled()) mr->set_enabled(true);
                    }
                    tmp->get_transform()->set_localRotation(UnityEngine::Quaternion::get_identity());
                    tmp->get_transform()->set_localScale(UnityEngine::Vector3(1.0f, 1.0f, 1.0f));
                    tmp->set_fontSize(gCountdown.baseFontSizes[i] * pop);
                    float layerFactor = n > 1 ? static_cast<float>(k) / static_cast<float>(n - 1) : 0.0f;
                    float layerAlpha = alpha * (k == 0 ? 1.0f : (0.65f + (0.20f - 0.65f) * layerFactor));
                    tmp->set_color(UnityEngine::Color(r, g, b, layerAlpha));
                    tmp->set_alpha(layerAlpha);
                    tmp->get_transform()->set_localPosition(UnityEngine::Vector3(0.0f, 0.0f, static_cast<float>(k) * split));
                }
            }
        } else if (gCountdown.fallbackText.isAlive()) {
            static constexpr std::array<const char*, 3> kWords{"READY!", "SET!", "GO!"};
            int activeIdx = -1;
            for (int i = 2; i >= 0; --i) {
                if (!gCountdown.wordAudioPlayed[i] && elapsed >= gCountdown.wordAtSec[i]) {
                    gCountdown.wordAudioPlayed[i] = true;
                    playWordClip(i);
                }
                if (elapsed >= gCountdown.wordAtSec[i]) {
                    activeIdx = i;
                    break;
                }
            }
            if (activeIdx >= 0) {
                const bool isGo = (activeIdx == 2);
                const float fadeDur = isGo ? kFadeSec * 1.4f : kFadeSec;
                const float t = elapsed - gCountdown.wordAtSec[activeIdx];
                const float appear = std::clamp(t / kAppearSec, 0.0f, 1.0f);
                const float fade = (t <= kAppearSec + kHoldSec)
                    ? 1.0f
                    : 1.0f - std::clamp((t - kAppearSec - kHoldSec) / fadeDur, 0.0f, 1.0f);
                const float alpha = std::min(appear, fade);
                const float scale = 1.55f + (1.0f - 1.55f) * (1.0f - std::pow(1.0f - appear, 3.0f));
                auto* txt = gCountdown.fallbackText.ptr();
                txt->set_text(kWords[activeIdx]);
                txt->set_color(isGo ? UnityEngine::Color(0.20f, 0.92f, 1.0f, alpha)
                                    : UnityEngine::Color(1.0f, 1.0f, 1.0f, alpha));
                txt->set_alpha(alpha);
                txt->get_transform()->set_localScale(UnityEngine::Vector3(scale, scale, 1.0f));
            }
        }
    } catch (const std::exception& e) {
        MLog.warn("tickIntroCountdown exception: {}", e.what());
        destroyCountdownAnim();
    } catch (...) {
        destroyCountdownAnim();
    }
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

        preloadCountdownAssets();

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

        auto* charSO = xc::quest::ui::findBeatmapCharacteristic(
            sel.level.characteristic.empty() ? "Standard" : sel.level.characteristic);
        if (!charSO) {
            MLog.error("BeatmapCharacteristicSO not found for '{}'", sel.level.characteristic);
            gMpSession->sendLevelLoaded(false);
            return;
        }

        auto diff = toBeatmapDifficulty(sel.level.difficulty);
        GlobalNamespace::BeatmapKey key(charSO, diff, level->levelID);
        auto* modifiers = buildModifiers(sel.modifiers, sel.songSpeed);

        auto* playerData = mainFlow->_playerDataModel->playerData;
        auto* overrideEnv = playerData ? playerData->overrideEnvironmentSettings : nullptr;
        auto* colorScheme = (playerData && playerData->colorSchemesSettings)
            ? playerData->colorSchemesSettings->GetOverrideColorScheme()
            : nullptr;
        bool overrideLightshow = (playerData && playerData->colorSchemesSettings)
            ? playerData->colorSchemesSettings->ShouldOverrideLightshowColors()
            : false;
        auto* levelColorScheme = level->GetColorScheme(charSO, diff);
        auto* playerSettings = playerData ? playerData->playerSpecificSettings : nullptr;

        GlobalNamespace::EnvironmentsListModel* envModel = nullptr;
        if (auto* fileModel = mainFlow->_playerDataModel->playerDataFileModel) {
            envModel = fileModel->_environmentsListModel;
        }
        if (!envModel) {
            if (auto* container = BSML::Helpers::GetDiContainer()) {
                envModel = container->TryResolve<GlobalNamespace::EnvironmentsListModel*>();
            }
        }

        // Arm the synced start gate & multiplayer pause hooks BEFORE transitioning!
        cleanupGameplayObjects();
        gInGameplay = true;
        gWaitingForStart = true;
        gSongHeld = false;
        gSongStarted = false;
        gLoadedReported = false;
        gForcedReturnToLobby = false;
        gSabersDisabledByPause = false;
        gHeldStartOffsetSec = 0.0f;
        gLevelStartSongTime = 0.0f;
        gLevelTimeScale = 1.0f;
        gLocalStartMonoMs = 0;
        gNextDriftCheckMonoMs = 0;
        gCountdownTriggered = false;
        gLatestPoses.clear();

        auto afterScene = custom_types::MakeDelegate<System::Action_1<Zenject::DiContainer*>*>(
            std::function<void(Zenject::DiContainer*)>([](Zenject::DiContainer* container) {
                try {
                    MLog.info("Gameplay scene loaded -> resolving controllers & creating multiplayer HUD");
                    if (container) {
                        gAudioSync = container->TryResolve<GlobalNamespace::AudioTimeSyncController*>();
                        gGameSongController = container->TryResolve<GlobalNamespace::GameSongController*>();
                        gPauseController = container->TryResolve<GlobalNamespace::PauseController*>();
                        gSaberManager = container->TryResolve<GlobalNamespace::SaberManager*>();
                        gReturnToMenu = container->TryResolve<GlobalNamespace::StandardLevelReturnToMenuController*>();
                        gScoreController = container->TryResolve<GlobalNamespace::ScoreController*>();
                        gComboController = container->TryResolve<GlobalNamespace::ComboController*>();
                        gEnergyCounter = container->TryResolve<GlobalNamespace::GameEnergyCounter*>();
                        gPlayerTransforms = container->TryResolve<GlobalNamespace::PlayerTransforms*>();
                        gBeatmapObjectManager = container->TryResolve<GlobalNamespace::BeatmapObjectManager*>();
                    }
                    if (gBeatmapObjectManager.isHandleValid() && gBeatmapObjectManager.ptr()) {
                        auto* cutDel = custom_types::MakeDelegate<GlobalNamespace::BeatmapObjectManager_NoteWasCutDelegate*>(
                            std::function<void(GlobalNamespace::NoteController*, ByRef<GlobalNamespace::NoteCutInfo>)>(
                                [](GlobalNamespace::NoteController* ctrl, ByRef<GlobalNamespace::NoteCutInfo> info) {
                                    try {
                                        if (!gInGameplay || !ctrl) return;
                                        auto* data = ctrl->get_noteData();
                                        if (!data) return;
                                        xc::protocol::NoteEvent ev;
                                        ev.noteTimeSec = data->get_time();
                                        ev.lineIndex = static_cast<uint8_t>(std::clamp(data->get_lineIndex(), 0, 255));
                                        ev.lineLayer = static_cast<uint8_t>(std::clamp(static_cast<int>(data->get_noteLineLayer()), 0, 255));
                                        const bool isBomb = (data->get_gameplayType() == GlobalNamespace::NoteData_GameplayType::Bomb);
                                        ev.color = isBomb ? static_cast<uint8_t>(255)
                                                          : static_cast<uint8_t>(std::clamp(static_cast<int>(data->get_colorType()), 0, 255));
                                        ev.result = isBomb ? xc::protocol::NoteResult::BombHit
                                                           : (info->get_allIsOK() ? xc::protocol::NoteResult::GoodCut
                                                                                  : xc::protocol::NoteResult::BadCut);
                                        gPendingNoteEvents.push_back(ev);
                                    } catch (...) {
                                    }
                                }));
                        auto* missDel = custom_types::MakeDelegate<System::Action_1<UnityW<GlobalNamespace::NoteController>>*>(
                            std::function<void(UnityW<GlobalNamespace::NoteController>)>(
                                [](UnityW<GlobalNamespace::NoteController> ctrlW) {
                                    try {
                                        auto* ctrl = xc::quest::ui::safePtr(ctrlW);
                                        if (!gInGameplay || !ctrl) return;
                                        auto* data = ctrl->get_noteData();
                                        if (!data || data->get_gameplayType() == GlobalNamespace::NoteData_GameplayType::Bomb) return;
                                        xc::protocol::NoteEvent ev;
                                        ev.noteTimeSec = data->get_time();
                                        ev.lineIndex = static_cast<uint8_t>(std::clamp(data->get_lineIndex(), 0, 255));
                                        ev.lineLayer = static_cast<uint8_t>(std::clamp(static_cast<int>(data->get_noteLineLayer()), 0, 255));
                                        ev.color = static_cast<uint8_t>(std::clamp(static_cast<int>(data->get_colorType()), 0, 255));
                                        ev.result = xc::protocol::NoteResult::Miss;
                                        gPendingNoteEvents.push_back(ev);
                                    } catch (...) {
                                    }
                                }));
                        gNoteWasCutDel = cutDel;
                        gNoteWasMissedDel = missDel;
                        gBeatmapObjectManager->add_noteWasCutEvent(cutDel);
                        gBeatmapObjectManager->add_noteWasMissedEvent(missDel);
                    }
                    if (!gSaberManager.isAlive()) {
                        gSaberManager = UnityEngine::Object::FindObjectOfType<GlobalNamespace::SaberManager*>();
                    }
                    if (!gPauseController.isAlive()) {
                        gPauseController = UnityEngine::Object::FindObjectOfType<GlobalNamespace::PauseController*>();
                    }
                    if (!gReturnToMenu.isAlive()) {
                        gReturnToMenu = UnityEngine::Object::FindObjectOfType<GlobalNamespace::StandardLevelReturnToMenuController*>();
                    }

                    // Ensure Restart button is hidden right away if PauseMenuManager already exists.
                    if (gPauseController.isAlive()) {
                        if (auto* pm = xc::quest::ui::safePtr(gPauseController->_pauseMenuManager)) {
                            if (auto* restart = xc::quest::ui::safePtr(pm->_restartButton)) {
                                restart->get_gameObject()->SetActive(false);
                            }
                        }
                    }

                    MultiplayerBridge::instance().createLiveScoreboard();
                    if (gWaitingForStart && !gSongStarted && gLocalStartMonoMs == 0) {
                        MultiplayerBridge::instance().showWaitingBanner();
                    }

                    // Fallback: if hooks weren't installed for any reason, still report LevelLoaded.
                    if (!gHooksInstalled && !gLoadedReported && gMpSession) {
                        gLoadedReported = true;
                        gMpSession->sendLevelLoaded(true);
                    }
                } catch (const std::exception& e) {
                    MLog.error("afterSceneSwitchCallback exception: {}", e.what());
                    if (gMpSession && !gLoadedReported) {
                        gLoadedReported = true;
                        gMpSession->sendLevelLoaded(false);
                    }
                } catch (...) {
                    if (gMpSession && !gLoadedReported) {
                        gLoadedReported = true;
                        gMpSession->sendLevelLoaded(false);
                    }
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

                        const bool wasForcedReturn = gForcedReturnToLobby;
                        gForcedReturnToLobby = false;

                        if (gSabersDisabledByPause && gSaberManager.isAlive()) {
                            gSaberManager->set_disableSabers(false);
                        }
                        if (gMpSession && !gPendingNoteEvents.empty()) {
                            gMpSession->sendNoteEvents(gPendingNoteEvents);
                            gPendingNoteEvents.clear();
                        }
                        MultiplayerBridge::instance().cleanupGameplayObjects();
                        gInGameplay = false;
                        gWaitingForStart = false;
                        gSongHeld = false;
                        gSongStarted = false;
                        gLoadedReported = false;
                        gSabersDisabledByPause = false;

                        if (gMpSession && !wasForcedReturn) {
                            auto curSnap = gMpSession->snapshot();
                            if (curSnap.inRoom &&
                                (curSnap.phase == xc::protocol::RoomPhase::Playing ||
                                 curSnap.phase == xc::protocol::RoomPhase::Loading)) {
                                gMpSession->sendLevelFinished(pr);
                            }
                        }
                        MultiplayerBridge::instance().notifyUiChanged();
                    } catch (const std::exception& e) {
                        MLog.error("levelFinishedCallback exception: {}", e.what());
                        gInGameplay = false;
                        gWaitingForStart = false;
                        gSongHeld = false;
                        gSongStarted = false;
                    } catch (...) {
                        gInGameplay = false;
                        gWaitingForStart = false;
                        gSongHeld = false;
                        gSongStarted = false;
                    }
                }));

        System::Nullable_1<GlobalNamespace::RecordingToolManager_SetupData> noRec{};
        mainFlow->_menuTransitionsHelper->StartStandardLevel(
            "Solo",
            byref(key),
            level,
            overrideEnv,
            colorScheme,
            overrideLightshow,
            levelColorScheme,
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
        gWaitingForStart = false;
        gSongHeld = false;
        gSongStarted = false;
        if (gMpSession) gMpSession->sendLevelLoaded(false);
    } catch (...) {
        gInGameplay = false;
        gWaitingForStart = false;
        gSongHeld = false;
        gSongStarted = false;
        if (gMpSession) gMpSession->sendLevelLoaded(false);
    }
}

void MultiplayerBridge::onLevelStart(int64_t localStartMonoMs) noexcept {
    gLocalStartMonoMs = localStartMonoMs;
    const int64_t remainingMs = localStartMonoMs - xc::multiplayer::MultiplayerSession::nowMonoMs();
    MLog.info("LevelStart scheduled in {} ms (songHeld={})", remainingMs, gSongHeld);

    if (gInGameplay && !gSongStarted && !gCountdownTriggered) {
        gCountdownTriggered = true;
        startIntroCountdown(static_cast<float>(remainingMs) / 1000.0f);
    }
}

void MultiplayerBridge::onResults() noexcept {
    if (gInGameplay && gReturnToMenu.isAlive()) {
        try {
            MLog.info("Received Results packet during gameplay -> returning to lobby");
            gForcedReturnToLobby = true;
            gReturnToMenu->ReturnToMenu();
        } catch (...) {
        }
    }
    notifyUiChanged();
}

void MultiplayerBridge::cleanupGameplayObjects() noexcept {
    try {
        if (gBeatmapObjectManager.isHandleValid() && gBeatmapObjectManager.ptr()) {
            if (gNoteWasCutDel.isHandleValid() && gNoteWasCutDel.ptr()) {
                gBeatmapObjectManager->remove_noteWasCutEvent(gNoteWasCutDel.ptr());
            }
            if (gNoteWasMissedDel.isHandleValid() && gNoteWasMissedDel.ptr()) {
                gBeatmapObjectManager->remove_noteWasMissedEvent(gNoteWasMissedDel.ptr());
            }
        }
    } catch (...) {
    }
    gBeatmapObjectManager = nullptr;
    gNoteWasCutDel = nullptr;
    gNoteWasMissedDel = nullptr;
    gPendingNoteEvents.clear();
    gIncomingNoteEvents.clear();

    hideWaitingBanner();
    destroyCountdownAnim();
    destroyObjectSafe(gLiveHudRoot);
    gLiveHudText = nullptr;

    for (auto& [_, av] : gRemoteAvatars) {
        destroyObjectSafe(av.root);
        av.head = nullptr;
        av.leftHand = nullptr;
        av.rightHand = nullptr;
        av.nameTag = nullptr;
        av.laneMat = nullptr;
        av.hitFlashObj = nullptr;
        av.hitFlashMat = nullptr;
    }
    gRemoteAvatars.clear();
    gLatestPoses.clear();

    gAudioSync = nullptr;
    gGameSongController = nullptr;
    gPauseController = nullptr;
    gSaberManager = nullptr;
    gReturnToMenu = nullptr;
    gScoreController = nullptr;
    gComboController = nullptr;
    gEnergyCounter = nullptr;
    gPlayerTransforms = nullptr;
    gSabersDisabledByPause = false;
    gCountdownTriggered = false;
}

void MultiplayerBridge::updateLiveLeaderboardHud() noexcept {
    if (!gLiveHudText.isAlive() || !gMpSession) return;
    auto snap = gMpSession->snapshot();
    struct Row {
        std::string name;
        int32_t score = -1;
        uint16_t accBp = 10000;
        int32_t combo = 0;
        bool hasScore = false;
        bool isLocal = false;
    };
    std::vector<Row> rows;
    rows.reserve(snap.players.size());
    for (const auto& p : snap.players) {
        Row r;
        r.name = p.info.name.empty() ? ("Player " + std::to_string(p.info.playerId)) : p.info.name;
        if (r.name.size() > 16) {
            r.name = r.name.substr(0, 15) + "…";
        }
        r.isLocal = (p.info.playerId == snap.localPlayerId);
        if (r.isLocal && gScoreController.isAlive()) {
            r.hasScore = true;
            r.score = gScoreController->modifiedScore;
            int maxP = gScoreController->immediateMaxPossibleModifiedScore;
            r.accBp = maxP > 0 ? static_cast<uint16_t>(std::clamp((r.score * 10000) / maxP, 0, 10000)) : 10000;
            if (gComboController.isAlive()) {
                r.combo = gComboController->_combo;
            }
        } else if (auto it = snap.liveScores.find(p.info.playerId); it != snap.liveScores.end()) {
            r.hasScore = true;
            r.score = it->second.score;
            r.accBp = it->second.accuracyBasisPoints;
            r.combo = it->second.combo;
        }
        rows.push_back(std::move(r));
    }
    std::sort(rows.begin(), rows.end(), [](const Row& a, const Row& b) { return a.score > b.score; });

    // Match PC LiveRanking.Build 1:1!
    std::ostringstream ss;
    ss << "<color=#00E5FF>XC</color> Live\n";
    for (std::size_t i = 0; i < rows.size() && i < 10; ++i) {
        std::string safeName = escapeRichText(rows[i].name);
        ss << (i + 1) << ". ";
        if (rows[i].isLocal) {
            ss << "<color=#00E5FF>" << safeName << "</color>";
        } else {
            ss << safeName;
        }
        if (!rows[i].hasScore) {
            ss << "  –\n";
        } else {
            double accPct = static_cast<double>(rows[i].accBp) / 100.0;
            ss << "  " << rows[i].score << "  "
               << std::fixed << std::setprecision(1) << accPct << "%  "
               << rows[i].combo << "x\n";
        }
    }
    gLiveHudText->set_text(ss.str());
}

void MultiplayerBridge::updateRemoteAvatars() noexcept {
    if (!gMpSession || !gMpSession->config().showAvatars) return;
    auto snap = gMpSession->snapshot();
    const int64_t nowMs = xc::multiplayer::MultiplayerSession::nowMonoMs();
    const float dt = std::clamp(UnityEngine::Time::get_deltaTime(), 0.0f, 0.1f);
    const float lerpAlpha = 1.0f - std::exp(-28.0f * dt);
    auto mainCam = UnityEngine::Camera::get_main();

    static const UnityEngine::Color kLaneIdleColor(0.0f, 0.55f, 0.8f, 0.28f);
    static const UnityEngine::Color kLeftHitColor(0.95f, 0.20f, 0.25f, 0.70f);
    static const UnityEngine::Color kRightHitColor(0.18f, 0.48f, 1.0f, 0.70f);
    static const UnityEngine::Color kMissColor(1.0f, 0.08f, 0.08f, 0.85f);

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
                                                UnityEngine::Vector3(0.22f, 0.22f, 0.22f),
                                                UnityEngine::Color(0.15f, 0.85f, 0.98f, 0.75f));

            // Proper hand pivots with saber handle + 1.0m blade extending forward along +Z!
            auto* leftPivot = UnityEngine::GameObject::New_ctor("LeftHand");
            if (leftPivot) {
                leftPivot->get_transform()->SetParent(root->get_transform(), false);
                createColoredPrimitive(UnityEngine::PrimitiveType::Cube, leftPivot->get_transform(),
                                       UnityEngine::Vector3(0.042f, 0.042f, 0.16f),
                                       UnityEngine::Color(0.18f, 0.18f, 0.22f, 1.0f),
                                       UnityEngine::Vector3(0.0f, 0.0f, -0.02f));
                createColoredPrimitive(UnityEngine::PrimitiveType::Cube, leftPivot->get_transform(),
                                       UnityEngine::Vector3(0.032f, 0.032f, 1.00f),
                                       UnityEngine::Color(0.95f, 0.16f, 0.20f, 0.95f),
                                       UnityEngine::Vector3(0.0f, 0.0f, 0.50f));
            }
            auto* rightPivot = UnityEngine::GameObject::New_ctor("RightHand");
            if (rightPivot) {
                rightPivot->get_transform()->SetParent(root->get_transform(), false);
                createColoredPrimitive(UnityEngine::PrimitiveType::Cube, rightPivot->get_transform(),
                                       UnityEngine::Vector3(0.042f, 0.042f, 0.16f),
                                       UnityEngine::Color(0.18f, 0.18f, 0.22f, 1.0f),
                                       UnityEngine::Vector3(0.0f, 0.0f, -0.02f));
                createColoredPrimitive(UnityEngine::PrimitiveType::Cube, rightPivot->get_transform(),
                                       UnityEngine::Vector3(0.032f, 0.032f, 1.00f),
                                       UnityEngine::Color(0.16f, 0.45f, 1.00f, 0.95f),
                                       UnityEngine::Vector3(0.0f, 0.0f, 0.50f));
            }

            // Player lane rails + live block-cut flash cube (matches PC PlayerLane visually!)
            if (snap.settings.layout == xc::protocol::PlayerLayout::Lanes) {
                auto* laneMat = createAvatarMaterial(kLaneIdleColor);
                if (laneMat) {
                    av.laneMat = laneMat;
                    createColoredPrimitive(UnityEngine::PrimitiveType::Cube, root->get_transform(),
                                           UnityEngine::Vector3(0.06f, 0.02f, 14.0f), kLaneIdleColor,
                                           UnityEngine::Vector3(-1.2f, 0.01f, 7.5f), laneMat);
                    createColoredPrimitive(UnityEngine::PrimitiveType::Cube, root->get_transform(),
                                           UnityEngine::Vector3(0.06f, 0.02f, 14.0f), kLaneIdleColor,
                                           UnityEngine::Vector3(1.2f, 0.01f, 7.5f), laneMat);
                }
                auto* flashMat = createAvatarMaterial(kRightHitColor);
                if (auto* flashCube = createColoredPrimitive(UnityEngine::PrimitiveType::Cube, root->get_transform(),
                                                             UnityEngine::Vector3(0.36f, 0.36f, 0.36f), kRightHitColor,
                                                             UnityEngine::Vector3(0.0f, 1.0f, 0.9f), flashMat)) {
                    flashCube->SetActive(false);
                    av.hitFlashObj = flashCube;
                    av.hitFlashMat = flashMat;
                }
            }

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
            if (leftPivot) av.leftHand = leftPivot->get_transform();
            if (rightPivot) av.rightHand = rightPivot->get_transform();
        }
        ++slotIdx;

        // Smooth live pose update (0s artificial delay)
        auto poseIt = gLatestPoses.find(p.info.playerId);
        if (poseIt != gLatestPoses.end()) {
            const auto& pose = poseIt->second;
            auto applyTransform = [&av, lerpAlpha](SafePtrUnity<UnityEngine::Transform>& tr, const std::array<float, 7>& arr) {
                if (!tr.isAlive()) return;
                UnityEngine::Vector3 pos(arr[0], arr[1], arr[2]);
                UnityEngine::Quaternion rot(arr[3], arr[4], arr[5], arr[6]);
                if (!av.hasPose) {
                    tr->set_localPosition(pos);
                    tr->set_localRotation(rot);
                } else {
                    tr->set_localPosition(UnityEngine::Vector3::Lerp(tr->get_localPosition(), pos, lerpAlpha));
                    tr->set_localRotation(UnityEngine::Quaternion::Slerp(tr->get_localRotation(), rot, lerpAlpha));
                }
            };
            applyTransform(av.head, pose.head);
            applyTransform(av.leftHand, pose.leftHand);
            applyTransform(av.rightHand, pose.rightHand);
            av.hasPose = true;

            if (av.nameTag.isAlive() && av.head.isAlive()) {
                auto headWorld = av.head->get_position();
                av.nameTag->get_transform()->set_position(
                    UnityEngine::Vector3(headWorld.x, headWorld.y + 0.42f, headWorld.z));
                if (mainCam) {
                    auto camPos = mainCam->get_transform()->get_position();
                    auto tagPos = av.nameTag->get_transform()->get_position();
                    UnityEngine::Vector3 dir(tagPos.x - camPos.x, tagPos.y - camPos.y, tagPos.z - camPos.z);
                    if (dir.x * dir.x + dir.y * dir.y + dir.z * dir.z > 0.0001f) {
                        av.nameTag->get_transform()->set_rotation(UnityEngine::Quaternion::LookRotation(dir));
                    }
                }
            }
        }

        // Apply remote player note cut / miss events to their lane & hit indicator!
        if (auto evIt = gIncomingNoteEvents.find(p.info.playerId); evIt != gIncomingNoteEvents.end() && !evIt->second.empty()) {
            const auto& lastEv = evIt->second.back();
            UnityEngine::Color c = kMissColor;
            if (lastEv.result == xc::protocol::NoteResult::GoodCut) {
                c = (lastEv.color == 0) ? kLeftHitColor : kRightHitColor;
            }
            av.laneFlashColor = c;
            av.laneFlashUntilMs = nowMs + 320;
            if (av.hitFlashObj.isAlive() && av.hitFlashMat.isAlive()) {
                float x = (static_cast<float>(std::clamp<int>(lastEv.lineIndex, 0, 3)) - 1.5f) * 0.6f;
                float y = 0.55f + static_cast<float>(std::clamp<int>(lastEv.lineLayer, 0, 2)) * 0.55f;
                av.hitFlashObj->get_transform()->set_localPosition(UnityEngine::Vector3(x, y, 0.9f));
                av.hitFlashObj->get_transform()->set_localScale(
                    lastEv.result == xc::protocol::NoteResult::GoodCut
                        ? UnityEngine::Vector3(0.32f, 0.32f, 0.32f)
                        : UnityEngine::Vector3(0.42f, 0.42f, 0.42f));
                av.hitFlashMat->set_color(c);
                av.hitFlashObj->SetActive(true);
                av.hitFlashUntilMs = nowMs + 160;
            }
            evIt->second.clear();
        }

        if (av.laneMat.isAlive()) {
            if (nowMs < av.laneFlashUntilMs) {
                float t = static_cast<float>(av.laneFlashUntilMs - nowMs) / 320.0f;
                av.laneMat->set_color(UnityEngine::Color::Lerp(kLaneIdleColor, av.laneFlashColor, std::clamp(t, 0.0f, 1.0f)));
            } else {
                av.laneMat->set_color(kLaneIdleColor);
            }
        }
        if (av.hitFlashObj.isAlive() && av.hitFlashObj->get_activeSelf() && nowMs >= av.hitFlashUntilMs) {
            av.hitFlashObj->SetActive(false);
        }
    }
}

void MultiplayerBridge::tickGameplay() noexcept {
    int64_t nowMs = xc::multiplayer::MultiplayerSession::nowMonoMs();

    // Re-enable sabers the exact frame Beat Saber finishes closing the multiplayer pause menu.
    if (gSabersDisabledByPause && gPauseController.isAlive() &&
        gPauseController->_paused == GlobalNamespace::PauseController_PauseState::Playing) {
        gSabersDisabledByPause = false;
        if (gSaberManager.isAlive()) {
            gSaberManager->set_disableSabers(false);
            MLog.info("Multiplayer pause menu closed -> sabers re-enabled");
        }
    }

    // Trigger countdown if LevelStart arrived right before scene/hold finished.
    if (gWaitingForStart && !gSongStarted && gLocalStartMonoMs > 0 && !gCountdownTriggered) {
        gCountdownTriggered = true;
        float remSec = static_cast<float>(gLocalStartMonoMs - nowMs) / 1000.0f;
        startIntroCountdown(remSec);
    }

    // Release the held GameSongController at the exact synchronized server start instant!
    if (gWaitingForStart && !gSongStarted && gSongHeld && gLocalStartMonoMs > 0) {
        int64_t remaining = gLocalStartMonoMs - nowMs;
        if (remaining <= 0) {
            hideWaitingBanner();
            gSongStarted = true;
            gWaitingForStart = false;
            gNextDriftCheckMonoMs = nowMs + 2500;
            float lateBySec = std::max(0.0f, static_cast<float>(-remaining) / 1000.0f);
            if (gGameSongController.isAlive()) {
                gGameSongController->StartSong(gHeldStartOffsetSec + lateBySec);
                MLog.info("Synchronized song start released (lateBy={:.0f} ms)!", lateBySec * 1000.0f);
            } else if (gAudioSync.isAlive()) {
                gAudioSync->StartSong(gHeldStartOffsetSec + lateBySec);
                MLog.info("Synchronized song start released via AudioSync fallback!");
            }
        }
    }

    // Keep animating READY / SET / GO even after song start so GO! finishes cleanly!
    if (gCountdown.active) {
        tickIntroCountdown(nowMs);
    }

    // Drift resync check every 2.5s (keeps Quest locked with PC peers on shared round clock).
    if (gSongStarted && gLocalStartMonoMs > 0 && nowMs >= gNextDriftCheckMonoMs &&
        gAudioSync.isAlive() && gGameSongController.isAlive() &&
        gAudioSync->state == GlobalNamespace::AudioTimeSyncController_State::Playing) {
        gNextDriftCheckMonoMs = nowMs + 2500;
        float roundSec = static_cast<float>(nowMs - gLocalStartMonoMs) / 1000.0f;
        float expectedSongTime = gLevelStartSongTime + (gHeldStartOffsetSec + roundSec) * gLevelTimeScale;
        float driftSec = (gAudioSync->songTime - expectedSongTime) / gLevelTimeScale;
        if (std::fabs(driftSec) > 0.08f && roundSec > 0.5f) {
            gGameSongController->SeekTo(gHeldStartOffsetSec + std::max(0.0f, roundSec));
            MLog.info("Resynced song clock (drift={:.0f} ms)", driftSec * 1000.0f);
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

    if (!gPendingNoteEvents.empty() && (nowMs - gLastNoteEventsSendMs) >= 35) {
        gLastNoteEventsSendMs = nowMs;
        gMpSession->sendNoteEvents(gPendingNoteEvents);
        gPendingNoteEvents.clear();
    }

    int poseIntervalMs = std::max(25, 1000 / std::max(1, gMpSession->config().poseSendRateHz));
    if (gPlayerTransforms.isAlive() && (nowMs - gLastPoseSendMs) >= poseIntervalMs) {
        gLastPoseSendMs = nowMs;
        xc::protocol::PlayerPose pose;
        auto hp = gPlayerTransforms->headPseudoLocalPos;
        auto hr = gPlayerTransforms->headPseudoLocalRot;
        pose.head = {hp.x, hp.y, hp.z, hr.x, hr.y, hr.z, hr.w};

        auto lp = gPlayerTransforms->leftHandPseudoLocalPos;
        auto lr = gPlayerTransforms->leftHandPseudoLocalRot;
        pose.leftHand = {lp.x, lp.y, lp.z, lr.x, lr.y, lr.z, lr.w};

        auto rp = gPlayerTransforms->rightHandPseudoLocalPos;
        auto rr = gPlayerTransforms->rightHandPseudoLocalRot;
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
