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
#include <list>
#include <memory>
#include <optional>
#include <sstream>
#include <string>
#include <string_view>
#include <thread>
#include <unordered_map>
#include <unordered_set>
#include <vector>

#include <dlfcn.h>

#include "BeatSaber/AvatarCore/Avatar.hpp"
#include "BeatSaber/AvatarCore/AvatarDisplayContext.hpp"
#include "BeatSaber/AvatarCore/AvatarPoseData.hpp"
#include "BeatSaber/AvatarCore/AvatarSystemCollection.hpp"
#include "BeatSaber/AvatarCore/AvatarSystemIdentifier.hpp"
#include "BeatSaber/AvatarCore/IAvatarSystem.hpp"
#include "BeatSaber/AvatarCore/IAvatarSystemMetadata.hpp"
#include "BeatSaber/AvatarCore/StaticAvatarVisualDataProvider.hpp"
#include "BeatSaber/BeatAvatarSDK/AvatarData.hpp"
#include "BeatSaber/BeatAvatarSDK/AvatarDataModel.hpp"
#include "BeatSaber/BeatAvatarSDK/BeatAvatarPoseController.hpp"
#include "GlobalNamespace/AdditionalContentModel.hpp"
#include "GlobalNamespace/AudioTimeSyncController.hpp"
#include "GlobalNamespace/BeatmapBasicData.hpp"
#include "GlobalNamespace/BeatmapCharacteristicSO.hpp"
#include "GlobalNamespace/BeatmapDifficulty.hpp"
#include "GlobalNamespace/BeatmapKey.hpp"
#include "GlobalNamespace/BeatmapLevel.hpp"
#include "GlobalNamespace/BeatmapLevelsModel.hpp"
#include "GlobalNamespace/BeatmapObjectManager.hpp"
#include "GlobalNamespace/ColorManager.hpp"
#include "GlobalNamespace/ColorScheme.hpp"
#include "GlobalNamespace/ColorSchemesSettings.hpp"
#include "GlobalNamespace/ComboController.hpp"
#include "GlobalNamespace/EntitlementStatus.hpp"
#include "GlobalNamespace/EnvironmentsListModel.hpp"
#include "GlobalNamespace/GameEnergyCounter.hpp"
#include "GlobalNamespace/GameScenesManager.hpp"
#include "GlobalNamespace/GameSongController.hpp"
#include "GlobalNamespace/GameplayModifiers.hpp"
#include "GlobalNamespace/IAdditionalContentEntitlementModel.hpp"
#include "GlobalNamespace/IAdditionalContentModel.hpp"
#include "GlobalNamespace/IEntitlementModel.hpp"
#include "GlobalNamespace/IPreviewMediaData.hpp"
#include "GlobalNamespace/IReadonlyBeatmapData.hpp"
#include "GlobalNamespace/LevelCompletionResults.hpp"
#include "GlobalNamespace/MainFlowCoordinator.hpp"
#include "GlobalNamespace/MainMenuViewController.hpp"
#include "GlobalNamespace/MenuTransitionsHelper.hpp"
#include "GlobalNamespace/MultiplayerAvatarData.hpp"
#include "GlobalNamespace/MultiplayerAvatarsData.hpp"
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
#include "GlobalNamespace/PracticeSettings.hpp"
#include "GlobalNamespace/RecordingToolManager.hpp"
#include "GlobalNamespace/RelativeScoreAndImmediateRankCounter.hpp"
#include "GlobalNamespace/Saber.hpp"
#include "GlobalNamespace/SaberManager.hpp"
#include "GlobalNamespace/SaberModelController.hpp"
#include "GlobalNamespace/ScoreController.hpp"
#include "GlobalNamespace/SongPreviewPlayer.hpp"
#include "GlobalNamespace/StandardLevelReturnToMenuController.hpp"
#include "System/AggregateException.hpp"
#include "System/String.hpp"
#ifdef XC_BS_1_45_3
#include "GlobalNamespace/BeatmapCharacteristic.hpp"
#include "GlobalNamespace/BeatmapCharacteristicExtensions.hpp"
#include "GlobalNamespace/GameMode.hpp"
#include "GlobalNamespace/GameplayAdditionalInformation.hpp"
#include "GlobalNamespace/GameplayType.hpp"
#include "GlobalNamespace/IAudioTimeSource.hpp"
#include "GlobalNamespace/LevelCompletionResultsBase.hpp"
#include "GlobalNamespace/PlaymodeOptions.hpp"
#include "GlobalNamespace/StandardLevelScenesTransitionSetupData.hpp"
#include "UnityEngine/SceneManagement/SceneHandle.hpp"
#else
#include "GlobalNamespace/StandardLevelScenesTransitionSetupDataSO.hpp"
#endif
#include "GlobalNamespace/VRController.hpp"
#include "HMUI/CurvedCanvasSettings.hpp"
#include "HMUI/CurvedTextMeshPro.hpp"
#include "HMUI/ImageView.hpp"
#include "System/Action.hpp"
#include "System/Action_1.hpp"
#include "System/Action_2.hpp"
#include "System/Collections/Generic/IReadOnlyCollection_1.hpp"
#include "System/Collections/Generic/IReadOnlyList_1.hpp"
#include "System/Collections/Generic/List_1.hpp"
#include "System/Nullable_1.hpp"
#include "System/Threading/CancellationToken.hpp"
#include "System/Threading/Tasks/Task_1.hpp"
#include "TMPro/FontStyles.hpp"
#include "TMPro/TextAlignmentOptions.hpp"
#include "TMPro/TextMeshPro.hpp"
#include "TMPro/TextMeshProUGUI.hpp"
#include "TMPro/TextOverflowModes.hpp"
#include "UnityEngine/AddressableAssets/Addressables.hpp"
#include "UnityEngine/AudioClip.hpp"
#include "UnityEngine/AudioSource.hpp"
#include "UnityEngine/Camera.hpp"
#include "UnityEngine/LayerMask.hpp"
#include "UnityEngine/Canvas.hpp"
#include "UnityEngine/CanvasGroup.hpp"
#include "UnityEngine/CanvasRenderer.hpp"
#include "UnityEngine/RaycastHit.hpp"
#include "UnityEngine/Physics.hpp"
#include "UnityEngine/Collider.hpp"
#include "UnityEngine/Color.hpp"
#include "UnityEngine/EventSystems/EventSystem.hpp"
#include "UnityEngine/EventSystems/BaseInputModule.hpp"
#include "UnityEngine/EventSystems/BaseRaycaster.hpp"
#include "UnityEngine/EventSystems/PointerEventData.hpp"
#include "UnityEngine/EventSystems/RaycastResult.hpp"
#include "UnityEngine/EventSystems/RaycasterManager.hpp"
#include "UnityEngine/GameObject.hpp"
#include "UnityEngine/ImageConversion.hpp"
#include "UnityEngine/Material.hpp"
#include "UnityEngine/MeshRenderer.hpp"
#include "UnityEngine/Object.hpp"
#include "UnityEngine/Pose.hpp"
#include "UnityEngine/PrimitiveType.hpp"
#include "UnityEngine/Quaternion.hpp"
#include "UnityEngine/Random.hpp"
#include "UnityEngine/Rect.hpp"
#include "UnityEngine/RectOffset.hpp"
#include "UnityEngine/RectTransform.hpp"
#include "UnityEngine/RenderMode.hpp"
#include "UnityEngine/ResourceManagement/AsyncOperations/AsyncOperationHandle_1.hpp"
#include "UnityEngine/ResourceManagement/AsyncOperations/AsyncOperationStatus.hpp"
#include "UnityEngine/Resources.hpp"
#include "UnityEngine/SceneManagement/Scene.hpp"
#include "UnityEngine/SceneManagement/SceneManager.hpp"
#include "UnityEngine/Shader.hpp"
#include "UnityEngine/Sprite.hpp"
#include "UnityEngine/Texture2D.hpp"
#include "UnityEngine/TextureFormat.hpp"
#include "UnityEngine/Time.hpp"
#include "UnityEngine/Transform.hpp"
#include "UnityEngine/UI/Button.hpp"
#include "UnityEngine/UI/CanvasScaler.hpp"
#include "UnityEngine/UI/ContentSizeFitter.hpp"
#include "UnityEngine/UI/HorizontalLayoutGroup.hpp"
#include "UnityEngine/UI/LayoutElement.hpp"
#include "UnityEngine/UI/LayoutRebuilder.hpp"
#include "UnityEngine/Vector2.hpp"
#include "UnityEngine/Vector3.hpp"
#include "UnityEngine/XR/XRNode.hpp"
#include "VRUIControls/PhysicsRaycasterWithCache.hpp"
#include "VRUIControls/VRGraphicRaycaster.hpp"
#include "VRUIControls/VRInputModule.hpp"
#include "VRUIControls/VRLaserPointer.hpp"
#include "VRUIControls/VRPointer.hpp"
#include "Zenject/DiContainer.hpp"
#include "quest/bs_compat.hpp"
#include "quest/safe_hook.hpp"
#include "bsml/shared/BSML-Lite/Creation/Text.hpp"
#include "bsml/shared/BSML/FloatingScreen/FloatingScreen.hpp"
#include "bsml/shared/BSML/MainThreadScheduler.hpp"
#include "bsml/shared/Helpers/getters.hpp"
#include "custom-types/shared/delegate.hpp"
#include "paper2_scotland2/shared/logger.hpp"
#include "scotland2/shared/modloader.h"
#include "songcore/shared/SongCore.hpp"

#include "quest/qounters_integration.hpp"
#include "quest/server_health.hpp"
#include "quest/ui/bsml_helpers.hpp"
#include "quest/ui/xc_ui_kit.hpp"
#include "quest/ui/xc_views.hpp"
#include "quest/web_utils_http.hpp"
#include "quest/xc_lane_notes.hpp"
#include "quest/xc_lobby_audio.hpp"
#include "quest/xc_saber_models.hpp"
#include "xc/core/error_gate.hpp"
#include "xc/core/module.hpp"
#include "xc/core/runtime.hpp"
#include "xc/multiplayer/live_ranking.hpp"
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
bool gShowResultsPending = false;
std::optional<xc::protocol::LevelRef> gLastPlayedLevel;
std::string gPendingDisconnectTitle;
std::string gPendingDisconnectMessage;
std::string gLastCapturedDisconnectSig;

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
xc::protocol::MapAvailability gLastReportedAvail = xc::protocol::MapAvailability::Unknown;
uint64_t gDownloadGen = 0;
bool gDownloadActive = false;
std::string gActiveDownloadLevelId;
std::string gActiveDownloadHash;
std::shared_ptr<std::atomic<bool>> gActiveDownloadCancel;
std::string gPendingMapShareHash;
int64_t gShareDeadlineMs = 0;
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

void resetAvailabilityTracking() noexcept {
    gLastCheckedSelectionKey.clear();
    gLastReportedSelectionKey.clear();
    gLastReportedAvail = xc::protocol::MapAvailability::Unknown;
}

void clearRateLimitNoticeIfPresent() noexcept {
    if (gUiNotice.rfind("Error: RateLimited", 0) == 0) {
        gUiNotice.clear();
    }
}

// Synchronized gameplay & spectating state (main-thread only!).
bool gHooksInstalled = false;
bool gInGameplay = false;
bool gGameplaySceneLoaded = false;
bool gIsSpectating = false;
int32_t gSpectateTargetId = 0;
std::vector<int32_t> gSpectateParticipants;
int64_t gSpectateHideSabersUntilMs = 0;
int64_t gSpectateNextHideCheckMs = 0;
bool gWaitingForStart = false;
bool gSongHeld = false;
bool gSongStarted = false;
bool gLoadedReported = false;
bool gForcedReturnToLobby = false;
bool gPendingForcedExit = false;
bool gForcedExitDispatched = false;
int64_t gSceneLoadedMonoMs = 0;
bool gSabersDisabledByPause = false;
bool gScoreSubmissionDisabledByXc = false;
int32_t gLocalMisses = 0;
uint16_t gLastLocalAccuracyBp = 10000;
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
SafePtrUnity<GlobalNamespace::RelativeScoreAndImmediateRankCounter> gRelativeScoreCounter;
SafePtrUnity<GlobalNamespace::GameEnergyCounter> gEnergyCounter;
SafePtrUnity<GlobalNamespace::PlayerTransforms> gPlayerTransforms;
SafePtrUnity<GlobalNamespace::GameScenesManager> gGameScenesManager;
SafePtr<GlobalNamespace::ColorManager> gColorManager;
SafePtr<GlobalNamespace::IReadonlyBeatmapData> gReadonlyBeatmap;
SafePtr<GlobalNamespace::BeatmapObjectManager> gBeatmapObjectManager;
SafePtr<GlobalNamespace::BeatmapObjectManager_NoteWasCutDelegate> gNoteWasCutDel;
SafePtr<System::Action_1<UnityW<GlobalNamespace::NoteController>>> gNoteWasMissedDel;
SafePtr<System::Action_1<UnityW<GlobalNamespace::NoteController>>> gNoteWasSpawnedDel;
SafePtr<System::Action_1<UnityW<GlobalNamespace::NoteController>>> gNoteWasDespawnedDel;
SafePtr<System::Action> gComboBreakDel;
SafePtr<System::Action> gPauseResumeDel;
SafePtr<System::Action> gPauseReturnDel;

// Native Beat Saber saber models + real lane notes/walls (1:1 PC SaberModels & LaneNoteSource).
QuestSaberModels gSaberModels;
QuestLaneNoteSource gLaneNoteSource;
uint64_t gEntitlementCheckGen = 0;
std::list<SafePtrUnity<GlobalNamespace::NoteController>> gActiveReplayNotes;
std::deque<xc::protocol::NoteEvent> gPendingReplayNotes;
struct ReplayNoteKey {
    int32_t timeMs = 0;
    uint8_t lineIndex = 0;
    uint8_t lineLayer = 0;
    uint8_t color = 0;

    bool operator==(const ReplayNoteKey& o) const noexcept {
        return timeMs == o.timeMs && lineIndex == o.lineIndex &&
               lineLayer == o.lineLayer && color == o.color;
    }
};
struct ReplayNoteKeyHash {
    std::size_t operator()(const ReplayNoteKey& k) const noexcept {
        const uint64_t v = (static_cast<uint64_t>(static_cast<uint32_t>(k.timeMs)) << 24) |
                           (static_cast<uint64_t>(k.lineIndex) << 16) |
                           (static_cast<uint64_t>(k.lineLayer) << 8) |
                           static_cast<uint64_t>(k.color);
        return std::hash<uint64_t>{}(v);
    }
};
std::unordered_set<ReplayNoteKey, ReplayNoteKeyHash> gSeenSpawnedNotes;
float gSpectateClockBiasSec = 0.0f;
bool gSpectateClockBiasHasSample = false;
float gLastCalibratedNoteTimeSec = -9999.0f;
std::vector<xc::protocol::NoteEvent> gPendingNoteEvents;
int64_t gLastNoteEventsSendMs = 0;
int gReplayAppliedCount = 0;

// Spectator VR UI laser pointer state (found once per gameplay load, restored on exit)
SafePtrUnity<VRUIControls::VRInputModule> gSpectateVrInputModule;
SafePtrUnity<VRUIControls::VRPointer> gSpectateVrPointer;
SafePtrUnity<UnityEngine::EventSystems::EventSystem> gSpectateEventSystem;
SafePtr<VRUIControls::PhysicsRaycasterWithCache> gSpectatePhysicsRaycaster;
SafePtrUnity<UnityEngine::Transform> gSpectateMenuControllers;
SafePtrUnity<UnityEngine::Transform> gSpectateMenuControllersOrigParent;
UnityEngine::Vector3 gSpectateMenuControllersOrigLocalPos{0.0f, 0.0f, 0.0f};
UnityEngine::Quaternion gSpectateMenuControllersOrigLocalRot{0.0f, 0.0f, 0.0f, 1.0f};
bool gSpectateMenuControllersOrigActive = false;
bool gSpectateMenuControllersReparented = false;
bool gSpectatePointerVerifiedGameplay = false;
bool gSpectatePointersSearched = false;
bool gSpectatePointersActive = false;
bool gSpectateInitialSaved = false;
// The gameplay EventSystem is lifted to the scene root while spectating (see ensureSpectatorPointersEnabled).
SafePtrUnity<UnityEngine::Transform> gSpectateEsOrigParent;
bool gSpectateEsDetached = false;
bool gSpectateEsOrigActive = false;
bool gSpectateEsOrigEnabled = false;
bool gSpectateModOrigActive = false;
bool gSpectateModOrigEnabled = false;
bool gSpectatePtrOrigActive = false;
bool gSpectatePtrOrigEnabled = false;
bool gSpectateLeftCtrlOrigActive = false;
bool gSpectateLeftCtrlOrigEnabled = false;
bool gSpectateRightCtrlOrigActive = false;
bool gSpectateRightCtrlOrigEnabled = false;

// Waiting banner ("WAITING FOR PLAYERS...")
SafePtrUnity<UnityEngine::GameObject> gWaitingScreenRoot;
SafePtrUnity<HMUI::CurvedTextMeshPro> gWaitingBannerText;

// Live multiplayer scoreboard (BSML FloatingScreen matching PC LiveScoreboard.cs)
SafePtrUnity<UnityEngine::GameObject> gLiveHudRoot;
SafePtrUnity<HMUI::CurvedTextMeshPro> gLiveHudText;
/// True once a Qounters++ counter asked for the ranking in the current level: it then
/// replaces the floating panel until the level ends.
bool gQountersShowsRanking = false;
/// The ranking text Qounters++ was last given, to tell it only about real changes.
std::string gQountersRankingText;

// Spectator controls FloatingScreen & camera rig (exact 1:1 PC SpectatorView.cs + SpectatorControlsView.bsml)
SafePtrUnity<UnityEngine::GameObject> gSpectateHudRoot;
SafePtrUnity<TMPro::TextMeshProUGUI> gSpectateTargetText;
SafePtrUnity<TMPro::TextMeshProUGUI> gSpectateViewBtnText;
SafePtrUnity<TMPro::TextMeshProUGUI> gSpectateAvatarsBtnText;
SafePtrUnity<UnityEngine::GameObject> gSpectatorRig;
SafePtrUnity<UnityEngine::Transform> gSpectatorOrigin;
SafePtrUnity<UnityEngine::Transform> gSpectatorOrigOriginParent;
int gSpectatorRigAppliedView = -1;

// Real Beat Saber Multiplayer Avatar System (1:1 port of PC VanillaAvatars.cs)
SafePtr<BeatSaber::AvatarCore::AvatarSystemCollection> gAvatarSystemCollection;
SafePtrUnity<GlobalNamespace::PlayerDataModel> gPlayerDataModel;
SafePtr<BeatSaber::BeatAvatarSDK::AvatarDataModel> gAvatarDataModel;
SafePtr<System::Action_1<BeatSaber::BeatAvatarSDK::AvatarData*>> gAvatarDataChangedDel;
SafePtr<System::Threading::Tasks::Task_1<bool>> gAnyAvatarCreatedTask;
SafePtr<System::Threading::Tasks::Task_1<GlobalNamespace::MultiplayerAvatarsData>> gLocalAvatarLookTask;
SafePtr<System::Threading::Tasks::Task_1<GlobalNamespace::MultiplayerAvatarData>> gLocalFallbackLookTask;
bool gAnyAvatarCreatedDone = false;
bool gLocalAvatarLookRequested = false;
bool gLocalAvatarLookSent = false;
bool gMainMenuReached = false;
int64_t gNextAvatarSystemLookupMs = 0;
bool gRandomAvatarInFlight = false;

// Synchronized Lobby Music state (exact 1:1 PC LobbyMusicController.cs + LobbyMusic.cs)
SafePtrUnity<GlobalNamespace::SongPreviewPlayer> gSongPreviewPlayer;
SafePtr<System::Threading::Tasks::Task_1<UnityW<UnityEngine::AudioClip>>> gLobbyMusicTask;
int64_t gLobbyMusicNextCheckMs = 0;
int64_t gLobbyMusicPlayingRoundStartMs = 0;
int gLobbyMusicVersion = 0;
int gLobbyMusicTaskVersion = 0;
float gLobbyMusicPendingPosSec = 0.0f;
float gLobbyMusicPendingSongOffset = 0.0f;
float gLobbyMusicPendingVolume = 0.8f;
std::string gLobbyMusicPendingSongName;
bool gLobbyMusicActive = false;

// Menu VR controllers for Lobby pose streaming (exact 1:1 PC PoseSource.cs)
SafePtrUnity<GlobalNamespace::VRController> gMenuLeftCtrl;
SafePtrUnity<GlobalNamespace::VRController> gMenuRightCtrl;
int64_t gNextMenuCtrlLookupMs = 0;
int64_t gLastLobbyPoseSendMs = 0;

// MapShare upload concurrency guard (one upload per hash at a time)
std::unordered_set<std::string> gActiveMapUploads;
std::mutex gMapUploadMutex;

// 3D "READY · SET · GO" countdown prefab + emergency synth audio fallback (real clips come from QuestLobbyAudio!)
bool gCountdownPrefabRequested = false;
bool gCountdownPrefabHandleActive = false;
bool gCountdownPrefabHandleValid = false;
UnityEngine::ResourceManagement::AsyncOperations::AsyncOperationHandle_1<UnityEngine::GameObject*> gCountdownPrefabHandle{};
SafePtr<System::Object> gCountdownPrefabHandleOpRoot;
SafePtr<Il2CppString> gCountdownPrefabHandleLocRoot;
SafePtrUnity<UnityEngine::GameObject> gCountdownPrefab;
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
    SafePtrUnity<UnityEngine::GameObject> fallbackLeftSaberBar;
    SafePtrUnity<UnityEngine::GameObject> fallbackRightSaberBar;
    RemoteSaberHandle leftSaberModel;
    RemoteSaberHandle rightSaberModel;
    bool sabersRequested = false;
    QuestPlayerLane playerLane;
    SafePtrUnity<BeatSaber::AvatarCore::Avatar> gameAvatar;
    SafePtrUnity<BeatSaber::BeatAvatarSDK::BeatAvatarPoseController> gameAvatarPose;
    SafePtr<System::Threading::Tasks::Task_1<GlobalNamespace::MultiplayerAvatarData>> randomLookTask;
    SafePtr<System::Threading::Tasks::Task_1<UnityW<BeatSaber::AvatarCore::Avatar>>> instantiateTask;
    /// Look seeded from the player's name, worn until (or instead of) the player's own look.
    xc::protocol::AvatarLook defaultLook;
    bool defaultLookRequested = false;
    bool holdsRandomSlot = false;
    bool gameAvatarAttached = false;
    int instantiateAttempts = 0;
    int64_t instantiateStartedMs = 0;
    bool instantiateSlowLogged = false;
    bool missingSystemLogged = false;
    int64_t createdMonoMs = 0;
    uint64_t appliedLookHash = 0;
    std::string playerName;
    SafePtrUnity<UnityEngine::GameObject> nameScreenRoot;
    SafePtrUnity<UnityEngine::RectTransform> namePillRect;
    SafePtrUnity<UnityEngine::GameObject> pingDivider;
    SafePtrUnity<HMUI::CurvedTextMeshPro> nameTag;
    SafePtrUnity<HMUI::CurvedTextMeshPro> pingTag;
    int lastPingShown = -1;
    bool hasPose = false;

    bool hasGameSabers() const noexcept {
        return leftSaberModel.isAlive() && rightSaberModel.isAlive();
    }
};
struct PoseSample {
    int64_t monoMs = 0;
    xc::protocol::PlayerPose pose;
};
std::unordered_map<int32_t, RemoteAvatarObjects> gRemoteAvatars;
std::unordered_map<int32_t, RemoteAvatarObjects> gLobbyAvatars;
std::unordered_map<int32_t, PoseSample> gLatestPoses;
std::unordered_map<int32_t, std::deque<PoseSample>> gPoseHistory;
std::unordered_map<int32_t, std::vector<xc::protocol::NoteEvent>> gIncomingNoteEvents;

float songSpeedTimeScale(xc::protocol::SongSpeed speed) noexcept {
    switch (speed) {
        case xc::protocol::SongSpeed::Slower: return 0.85f;
        case xc::protocol::SongSpeed::Faster: return 1.2f;
        case xc::protocol::SongSpeed::SuperFast: return 1.5f;
        case xc::protocol::SongSpeed::Normal:
        default: return 1.0f;
    }
}

bool tryGetDelayedPose(int32_t playerId, float delaySec, int64_t nowMs, xc::protocol::PlayerPose& out) noexcept {
    auto it = gPoseHistory.find(playerId);
    if (it == gPoseHistory.end() || it->second.empty()) return false;
    const auto& hist = it->second;
    const int64_t targetMs = nowMs - static_cast<int64_t>(std::max(0.0f, delaySec) * 1000.0f);
    if (hist.size() == 1 || targetMs <= hist.front().monoMs) {
        out = hist.front().pose;
        return true;
    }
    if (targetMs >= hist.back().monoMs) {
        out = hist.back().pose;
        return true;
    }

    auto interpPart = [](const std::array<float, 7>& a, const std::array<float, 7>& b, float t) -> std::array<float, 7> {
        UnityEngine::Vector3 p = UnityEngine::Vector3::Lerp(
            UnityEngine::Vector3(a[0], a[1], a[2]),
            UnityEngine::Vector3(b[0], b[1], b[2]),
            t);
        UnityEngine::Quaternion q = UnityEngine::Quaternion::Slerp(
            UnityEngine::Quaternion(a[3], a[4], a[5], a[6]),
            UnityEngine::Quaternion(b[3], b[4], b[5], b[6]),
            t);
        return {p.x, p.y, p.z, q.x, q.y, q.z, q.w};
    };

    for (std::size_t i = hist.size() - 1; i > 0; --i) {
        const auto& prev = hist[i - 1];
        const auto& next = hist[i];
        if (prev.monoMs <= targetMs && targetMs <= next.monoMs) {
            const int64_t span = next.monoMs - prev.monoMs;
            const float t = (span > 0)
                                ? std::clamp(static_cast<float>(targetMs - prev.monoMs) / static_cast<float>(span), 0.0f, 1.0f)
                                : 0.0f;
            out.head = interpPart(prev.pose.head, next.pose.head, t);
            out.leftHand = interpPart(prev.pose.leftHand, next.pose.leftHand, t);
            out.rightHand = interpPart(prev.pose.rightHand, next.pose.rightHand, t);
            return true;
        }
    }
    out = hist.front().pose;
    return true;
}

std::vector<std::string> collectInstalledModIds() noexcept {
    std::vector<std::string> ids;
    try {
        CModResults loaded = modloader_get_loaded();
        std::unordered_set<std::string> seen;
        if (loaded.array && loaded.size > 0) {
            for (std::size_t i = 0; i < loaded.size; ++i) {
                const char* rawId = loaded.array[i].info.id;
                if (!rawId || rawId[0] == '\0' || rawId[0] == '/') continue;
                std::string id(rawId);
                if (id.size() > 64) id.resize(64);
                if (seen.insert(id).second) {
                    ids.push_back(std::move(id));
                    if (ids.size() >= xc::protocol::ClientModsPacket::kMaxMods) break;
                }
            }
        }
        modloader_free_results(&loaded);
        std::sort(ids.begin(), ids.end());
    } catch (...) {
    }
    return ids;
}

// ============================================================================
// Exact 1:1 port of PC RingLayout.cs (Lobby arc + Lanes / Front / Gallery)
// Guarantees antisymmetric mutual gaze alignment between PC and Quest peers!
// ============================================================================

constexpr float kDegToRad = 0.01745329252f;
constexpr float kRadToDeg = 57.295779513f;

int ringIndexOf(const std::vector<int32_t>& ids, int32_t id) noexcept {
    for (std::size_t i = 0; i < ids.size(); ++i) {
        if (ids[i] == id) return static_cast<int>(i);
    }
    return 0;
}

int ringSlot(int index) noexcept {
    return (index % 2 == 0) ? (index / 2) : (-(index + 1) / 2);
}

std::pair<float, float> lobbyPolar(const std::vector<int32_t>& sortedIds, int32_t localId, int32_t playerId) noexcept {
    constexpr float kMinRadius = 6.5f;
    constexpr float kMinSpacing = 2.15f;
    constexpr float kArcMaxHalfDeg = 52.0f;
    const int count = static_cast<int>(sortedIds.size());
    if (count <= 2) return {0.0f, kMinRadius};

    const int localIdx = ringIndexOf(sortedIds, localId);
    const int otherIdx = ringIndexOf(sortedIds, playerId);
    const int rank = (otherIdx - localIdx + count) % count;
    if (rank == 0) return {0.0f, kMinRadius};

    const int others = count - 1;
    const float step = (others == 2) ? 44.0f : std::min(26.0f, (kArcMaxHalfDeg * 2.0f) / static_cast<float>(others - 1));
    const float halfSpan = step * static_cast<float>(others - 1) * 0.5f;
    const float spacingRadius = kMinSpacing / (2.0f * std::sin(step * 0.5f * kDegToRad));
    const float radius = std::max(kMinRadius, spacingRadius);
    return {halfSpan - static_cast<float>(rank - 1) * step, radius};
}

std::pair<UnityEngine::Vector3, UnityEngine::Quaternion> computeLobbyAnchor(
    const std::vector<int32_t>& sortedIds, int32_t localId, int32_t playerId) noexcept {
    auto [viewDeg, radius] = lobbyPolar(sortedIds, localId, playerId);
    auto [revDeg, _] = lobbyPolar(sortedIds, playerId, localId);
    const float rad = viewDeg * kDegToRad;
    UnityEngine::Vector3 pos(std::sin(rad) * radius, 0.0f, std::cos(rad) * radius);
    UnityEngine::Quaternion rot = UnityEngine::Quaternion::Euler(0.0f, 180.0f + viewDeg - revDeg, 0.0f);
    return {pos, rot};
}

UnityEngine::Vector3 computeFrontPos(const std::vector<int32_t>& sortedIds, int32_t localId, int32_t playerId) noexcept {
    constexpr float kInnerX = 5.8f;
    constexpr float kStepX = 2.7f;
    constexpr float kBaseZ = 10.0f;
    constexpr float kCurveZ = 0.14f;
    const int count = static_cast<int>(sortedIds.size());
    if (count <= 1) return UnityEngine::Vector3(kInnerX, 0.0f, kBaseZ);

    const int localIdx = ringIndexOf(sortedIds, localId);
    const int otherIdx = ringIndexOf(sortedIds, playerId);
    const int rank = (otherIdx - localIdx + count) % count;
    if (rank == 0) return UnityEngine::Vector3(kInnerX, 0.0f, kBaseZ);

    int side = 1;
    int sideSlot = 0;
    if (count % 2 == 0 && rank == count / 2) {
        side = (localId < playerId) ? 1 : -1;
        sideSlot = rank - 1;
    } else if (rank * 2 < count) {
        side = 1;
        sideSlot = rank - 1;
    } else {
        side = -1;
        sideSlot = count - 1 - rank;
    }
    const float x = static_cast<float>(side) * (kInnerX + static_cast<float>(sideSlot) * kStepX);
    const float z = std::max(3.5f, kBaseZ - kCurveZ * static_cast<float>(sideSlot * sideSlot));
    return UnityEngine::Vector3(x, 0.0f, z);
}

std::pair<UnityEngine::Vector3, UnityEngine::Quaternion> computeLevelAnchor(
    xc::protocol::PlayerLayout layout, const std::vector<int32_t>& sortedIds, int32_t localId, int32_t playerId) noexcept {
    if (layout == xc::protocol::PlayerLayout::Lanes) {
        const int offset = ringSlot(ringIndexOf(sortedIds, playerId)) - ringSlot(ringIndexOf(sortedIds, localId));
        return {UnityEngine::Vector3(static_cast<float>(offset) * 4.5f, 0.0f, 0.0f), UnityEngine::Quaternion::get_identity()};
    }
    if (layout == xc::protocol::PlayerLayout::Front) {
        auto pos = computeFrontPos(sortedIds, localId, playerId);
        auto rev = computeFrontPos(sortedIds, playerId, localId);
        const float viewDeg = std::atan2(pos.x, pos.z) * kRadToDeg;
        const float revDeg = std::atan2(rev.x, rev.z) * kRadToDeg;
        return {pos, UnityEngine::Quaternion::Euler(0.0f, 180.0f + viewDeg - revDeg, 0.0f)};
    }
    // Gallery: circular layout around centre (0, 0, -3).
    const int count = static_cast<int>(sortedIds.size());
    const int ringSlots = std::max(6, count);
    const float stepDeg = 360.0f / static_cast<float>(ringSlots);
    UnityEngine::Vector3 centre(0.0f, 0.0f, -3.0f);
    const int offset = ringSlot(ringIndexOf(sortedIds, playerId)) - ringSlot(ringIndexOf(sortedIds, localId));
    UnityEngine::Quaternion turn = UnityEngine::Quaternion::Euler(0.0f, static_cast<float>(offset) * stepDeg, 0.0f);
    UnityEngine::Vector3 negCentre(-centre.x, -centre.y, -centre.z);
    UnityEngine::Vector3 rotated = UnityEngine::Quaternion::op_Multiply(turn, negCentre);
    UnityEngine::Vector3 pos(centre.x + rotated.x, centre.y + rotated.y, centre.z + rotated.z);
    return {pos, turn};
}

const char* spectateViewName(xc::multiplayer::SpectateViewMode mode) noexcept {
    switch (mode) {
        case xc::multiplayer::SpectateViewMode::FromLeft: return "Left";
        case xc::multiplayer::SpectateViewMode::Behind: return "Back";
        case xc::multiplayer::SpectateViewMode::Pov: return "POV";
        default: return "Right";
    }
}

const char* spectateViewButtonLabel(xc::multiplayer::SpectateViewMode mode) noexcept {
    switch (mode) {
        case xc::multiplayer::SpectateViewMode::FromLeft: return "View: Left";
        case xc::multiplayer::SpectateViewMode::Behind: return "View: Back";
        case xc::multiplayer::SpectateViewMode::Pov: return "View: POV";
        default: return "View: Right";
    }
}

void computeSpectateRigPose(xc::multiplayer::SpectateViewMode mode,
                            UnityEngine::Vector3& outPos,
                            float& outYawDeg) noexcept {
    switch (mode) {
        case xc::multiplayer::SpectateViewMode::FromLeft:
            outPos = UnityEngine::Vector3(-2.15f, 0.0f, -1.25f);
            outYawDeg = 38.0f;
            break;
        case xc::multiplayer::SpectateViewMode::Behind:
            outPos = UnityEngine::Vector3(0.25f, 0.0f, -2.35f);
            outYawDeg = -4.0f;
            break;
        case xc::multiplayer::SpectateViewMode::Pov:
            outPos = UnityEngine::Vector3(0.0f, 0.0f, 0.0f);
            outYawDeg = 0.0f;
            break;
        default:  // FromRight
            outPos = UnityEngine::Vector3(2.15f, 0.0f, -1.25f);
            outYawDeg = -38.0f;
            break;
    }
}

int32_t stableAvatarSeed(const std::string& name) noexcept {
    uint32_t hash = 2166136261u;
    for (unsigned char c : name) {
        hash = (hash ^ static_cast<uint32_t>(c)) * 16777619u;
    }
    return static_cast<int32_t>(hash);
}

uint64_t hashAvatarLook(const xc::protocol::AvatarLook& look) noexcept {
    uint64_t h = 14695981039346656037ull;
    for (const auto& e : look.entries) {
        h = (h ^ static_cast<uint64_t>(e.typeHash)) * 1099511628211ull;
        for (uint8_t b : e.data) {
            h = (h ^ static_cast<uint64_t>(b)) * 1099511628211ull;
        }
    }
    return h;
}

bool isBeatAvatarSystem(BeatSaber::AvatarCore::IAvatarSystem* sys) noexcept {
    if (!sys) return false;
    try {
        if (sys->get_isFallbackSystem()) return true;
        auto* meta = sys->i___BeatSaber__AvatarCore__IAvatarSystemMetadata();
        if (meta) {
            auto id = meta->get_typeIdentifier();
            if (id.value) {
                std::string s = static_cast<std::string>(id.value);
                for (char& ch : s) ch = static_cast<char>(std::tolower(static_cast<unsigned char>(ch)));
                if (s.find("beat") != std::string::npos) return true;
            }
        }
    } catch (...) {
    }
    return false;
}

BeatSaber::AvatarCore::IAvatarSystem* findBeatAvatarSystem(
    BeatSaber::AvatarCore::AvatarSystemCollection* col) noexcept {
    if (!col) return nullptr;
    try {
        if (col->_fallbackAvatarSystem && isBeatAvatarSystem(col->_fallbackAvatarSystem)) {
            return col->_fallbackAvatarSystem;
        }
        if (auto* list = col->_availableAvatarSystemList) {
            auto* coll = list->i___System__Collections__Generic__IReadOnlyCollection_1_T_();
            int count = coll ? coll->get_Count() : 0;
            for (int i = 0; i < count; ++i) {
                auto* sys = list->get_Item(i);
                if (sys && isBeatAvatarSystem(sys)) {
                    return sys;
                }
            }
            if (count > 0) return list->get_Item(0);
        }
        if (col->_fallbackAvatarSystem) {
            return col->_fallbackAvatarSystem;
        }
    } catch (...) {
    }
    return nullptr;
}

void appendAvatarEntry(const GlobalNamespace::MultiplayerAvatarData& entry, xc::protocol::AvatarLook& outLook) noexcept {
    if (outLook.entries.size() >= xc::protocol::AvatarLook::kMaxEntries) return;
    if (!entry.data) return;
    const auto sz = static_cast<std::size_t>(entry.data.size());
    if (sz == 0 || sz > xc::protocol::AvatarLook::kMaxEntryBytes) return;
    xc::protocol::AvatarLookEntry e;
    e.typeHash = entry.avatarTypeIdentifierHash;
    e.data.resize(sz);
    std::memcpy(e.data.data(), entry.data.begin(), sz);
    outLook.entries.push_back(std::move(e));
}

GlobalNamespace::MultiplayerAvatarsData buildMultiplayerAvatarsData(const xc::protocol::AvatarLook& look) {
    auto* entriesList = System::Collections::Generic::List_1<GlobalNamespace::MultiplayerAvatarData>::New_ctor();
    auto* hashesList = System::Collections::Generic::List_1<uint32_t>::New_ctor();
    for (const auto& e : look.entries) {
        if (e.data.empty() || e.data.size() > xc::protocol::AvatarLook::kMaxEntryBytes) continue;
        ArrayW<uint8_t> arr(static_cast<il2cpp_array_size_t>(e.data.size()));
        std::memcpy(arr.begin(), e.data.data(), e.data.size());
        GlobalNamespace::MultiplayerAvatarData entry(e.typeHash, arr);
        entriesList->Add(entry);
        hashesList->Add(e.typeHash);
    }
    GlobalNamespace::MultiplayerAvatarsData data{};
    data._ctor(entriesList, hashesList->i___System__Collections__Generic__IEnumerable_1_T_());
    return data;
}

void setQuestScoreSubmissionAllowed(bool allowed) noexcept {
    try {
        if (!allowed && gScoreSubmissionDisabledByXc) return;
        if (allowed && !gScoreSubmissionDisabledByXc) return;
        using SetSubFn = void (*)(std::string, bool);
        static SetSubFn sSetSub = nullptr;
        static bool sLookedUp = false;
        if (!sLookedUp) {
            sLookedUp = true;
            void* sym = dlsym(RTLD_DEFAULT,
                              "_ZN8MetaCore4Game18SetScoreSubmissionENSt6__ndk112basic_stringIcNS1_11char_traitsIcEENS1_9allocatorIcEEEEb");
            if (!sym) {
                if (void* metaLib = dlopen("libmetacore.so", RTLD_LAZY | RTLD_NOLOAD)) {
                    sym = dlsym(metaLib,
                                "_ZN8MetaCore4Game18SetScoreSubmissionENSt6__ndk112basic_stringIcNS1_11char_traitsIcEENS1_9allocatorIcEEEEb");
                }
            }
            if (sym) {
                sSetSub = reinterpret_cast<SetSubFn>(sym);
                MLog.info("Resolved MetaCore::Game::SetScoreSubmission for leaderboard upload protection");
            } else {
                MLog.warn("MetaCore::Game::SetScoreSubmission symbol not found (MetaCore not loaded?)");
            }
        }
        if (sSetSub) {
            sSetSub(std::string("XC.Multiplayer"), allowed);
            gScoreSubmissionDisabledByXc = !allowed;
            MLog.info("Score submission {} via MetaCore", allowed ? "re-enabled" : "disabled");
        } else {
            gScoreSubmissionDisabledByXc = !allowed;
        }
    } catch (...) {
    }
}

uint16_t computeLocalAccuracyBasisPoints() noexcept {
    try {
        if (gRelativeScoreCounter.isAlive()) {
            float rel = gRelativeScoreCounter->get_relativeScore();
            if (std::isfinite(rel)) {
                return static_cast<uint16_t>(std::clamp(static_cast<int>(std::lround(rel * 10000.0f)), 0, 10000));
            }
        }
        if (gScoreController.isAlive()) {
            const int64_t score = static_cast<int64_t>(gScoreController->modifiedScore);
            const int64_t maxPossible = static_cast<int64_t>(gScoreController->immediateMaxPossibleModifiedScore);
            if (maxPossible > 0) {
                return static_cast<uint16_t>(std::clamp<int64_t>((score * 10000LL) / maxPossible, 0, 10000));
            }
        }
    } catch (...) {
    }
    return gLastLocalAccuracyBp;
}

/// Avatar instantiations nobody waits for any more (the player left, or the load was retried). The game
/// cannot cancel them, so their avatar is destroyed as soon as it arrives instead of standing around.
// (std::list: SafePtr cannot be move-assigned, which erasing from a vector would need.)
std::list<SafePtr<System::Threading::Tasks::Task_1<UnityW<BeatSaber::AvatarCore::Avatar>>>> gAbandonedAvatarTasks;

void abandonAvatarInstantiation(RemoteAvatarObjects& av) noexcept {
    try {
        if (av.instantiateTask.isHandleValid() && av.instantiateTask.ptr()) {
            gAbandonedAvatarTasks.emplace_back(av.instantiateTask.ptr());
        }
    } catch (...) {
    }
    av.instantiateTask = nullptr;
}

void reapAbandonedAvatarInstantiations() noexcept {
    for (auto it = gAbandonedAvatarTasks.begin(); it != gAbandonedAvatarTasks.end();) {
        bool done = true;
        try {
            if (it->isHandleValid() && it->ptr()) {
                auto* task = it->ptr();
                done = task->get_IsCompleted();
                if (done && task->get_IsCompletedSuccessfully()) {
                    if (auto* late = xc::quest::ui::safePtr(task->get_Result())) {
                        UnityEngine::Object::Destroy(late->get_gameObject());
                    }
                }
            }
        } catch (...) {
            done = true;
        }
        it = done ? gAbandonedAvatarTasks.erase(it) : std::next(it);
    }
}

void clearSingleAvatarObjects(RemoteAvatarObjects& av) noexcept {
    abandonAvatarInstantiation(av);
    av.leftSaberModel.destroy();
    av.rightSaberModel.destroy();
    av.playerLane.destroy();
    try {
        if (av.root.isAlive()) {
            UnityEngine::Object::Destroy(av.root.ptr());
        }
    } catch (...) {
    }
    if (av.holdsRandomSlot) {
        av.holdsRandomSlot = false;
        gRandomAvatarInFlight = false;
    }
    av.root = nullptr;
    av.head = nullptr;
    av.leftHand = nullptr;
    av.rightHand = nullptr;
    av.fallbackLeftSaberBar = nullptr;
    av.fallbackRightSaberBar = nullptr;
    av.sabersRequested = false;
    av.gameAvatar = nullptr;
    av.gameAvatarPose = nullptr;
    av.randomLookTask = nullptr;
    av.defaultLook.entries.clear();
    av.defaultLookRequested = false;
    av.gameAvatarAttached = false;
    av.instantiateAttempts = 0;
    av.instantiateStartedMs = 0;
    av.instantiateSlowLogged = false;
    av.missingSystemLogged = false;
    av.appliedLookHash = 0;
    av.nameScreenRoot = nullptr;
    av.nameTag = nullptr;
}

void destroyAvatarMap(std::unordered_map<int32_t, RemoteAvatarObjects>& map) noexcept {
    for (auto& [_, av] : map) {
        clearSingleAvatarObjects(av);
    }
    map.clear();
}

ReplayNoteKey makeReplayNoteKey(GlobalNamespace::NoteData* data) noexcept {
    ReplayNoteKey key;
    key.timeMs = static_cast<int32_t>(std::lround(data->get_time() * 1000.0f));
    key.lineIndex = static_cast<uint8_t>(std::clamp(data->get_lineIndex(), 0, 255));
    key.lineLayer = static_cast<uint8_t>(std::clamp(static_cast<int>(data->get_noteLineLayer()), 0, 255));
    const bool isBomb = (data->get_gameplayType() == GlobalNamespace::NoteData_GameplayType::Bomb);
    key.color = isBomb ? static_cast<uint8_t>(255)
                       : static_cast<uint8_t>(std::clamp(static_cast<int>(data->get_colorType()), 0, 255));
    return key;
}

bool replayNoteEvent(const xc::protocol::NoteEvent& ev) noexcept {
    if (ev.result == xc::protocol::NoteResult::Miss) return true;
    constexpr float kTimeToleranceSec = 0.015f;
    constexpr float kCutDissolveSec = 0.12f;
    bool matched = false;
    for (auto it = gActiveReplayNotes.end(); it != gActiveReplayNotes.begin();) {
        --it;
        if (!it->isAlive()) {
            it = gActiveReplayNotes.erase(it);
            continue;
        }
        auto* note = it->ptr();
        auto* data = note->get_noteData();
        if (!data) {
            continue;
        }
        const bool isBomb = (data->get_gameplayType() == GlobalNamespace::NoteData_GameplayType::Bomb);
        const uint8_t color = isBomb ? static_cast<uint8_t>(255)
                                     : static_cast<uint8_t>(std::clamp(static_cast<int>(data->get_colorType()), 0, 255));
        const uint8_t col = static_cast<uint8_t>(std::clamp(data->get_lineIndex(), 0, 255));
        const uint8_t row = static_cast<uint8_t>(std::clamp(static_cast<int>(data->get_noteLineLayer()), 0, 255));
        if (std::fabs(data->get_time() - ev.noteTimeSec) <= kTimeToleranceSec &&
            col == ev.lineIndex && row == ev.lineLayer && color == ev.color) {
            try {
                note->Dissolve(kCutDissolveSec);
            } catch (...) {
            }
            it = gActiveReplayNotes.erase(it);
            ++gReplayAppliedCount;
            if (gReplayAppliedCount == 1 || (gReplayAppliedCount % 50) == 0) {
                MLog.info("Spectator replay: {} note event(s) dissolved", gReplayAppliedCount);
            }
            matched = true;
        }
    }
    return matched;
}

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
#ifdef XC_BS_1_45_3
            return mainFlow->_beatmapLevelsModel->GetBeatmapLevel(levelId, false);
#else
            return mainFlow->_beatmapLevelsModel->GetBeatmapLevel(levelId);
#endif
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
        go->get_transform()->set_localRotation(UnityEngine::Quaternion::get_identity());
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

using xc::multiplayer::escapeRichText;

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

MAKE_HOOK_MATCH(MainFlowCoordinator_HandleMainMenuViewControllerDidFinish,
                &GlobalNamespace::MainFlowCoordinator::HandleMainMenuViewControllerDidFinish,
                void,
                GlobalNamespace::MainFlowCoordinator* self,
                GlobalNamespace::MainMenuViewController* viewController,
                GlobalNamespace::MainMenuViewController_MenuButton subMenuType) {
    gMainMenuReached = true;
    try {
        if (self && (!gAvatarSystemCollection.isHandleValid() || !gAvatarSystemCollection.ptr())) {
            if (auto* col = self->_avatarSystemCollection) {
                gAvatarSystemCollection = col;
                gPlayerDataModel = xc::quest::ui::safePtr(self->_playerDataModel);
            }
        }
    } catch (...) {
    }
    if (subMenuType == GlobalNamespace::MainMenuViewController_MenuButton::Multiplayer &&
        gMpEnabled && gMpSession && gMpSession->config().replaceOnlineButton) {
        try {
            auto snap = gMpSession->snapshot();
            MLog.info("Online button: opening XC Multiplayer (inRoom={})", snap.inRoom);
            xc::quest::ui::openXcFlowToPage(snap.inRoom ? xc::quest::ui::XcPage::MpLobby
                                                        : xc::quest::ui::XcPage::MpHome,
                                            true);
            return;
        } catch (const std::exception& e) {
            MLog.error("Online button redirect exception: {}", e.what());
        } catch (...) {
        }
    }
    MainFlowCoordinator_HandleMainMenuViewControllerDidFinish(self, viewController, subMenuType);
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
        XC_INSTALL_HOOK(MLog, GameSongController_StartSong);
        XC_INSTALL_HOOK(MLog, PauseController_Pause);
        XC_INSTALL_HOOK(MLog, PauseMenuManager_Start);
        XC_INSTALL_HOOK(MLog, PauseMenuManager_RestartButtonPressed);
        XC_INSTALL_HOOK(MLog, MainFlowCoordinator_HandleMainMenuViewControllerDidFinish);
        QuestLobbyAudio::instance().installHooks();
        gHooksInstalled = true;
        MLog.info("Installed multiplayer gameplay & lobby-audio hooks");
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
        // One-time migration from legacy XC.Multiplayer.json ServerUrl into shared XC.Core.json
        // so existing custom server URLs are preserved when MP <-> Voice sync is enabled.
        xc::core::Runtime::instance().seedServerUrlIfUnmigrated(cfg.serverUrl);
        auto coreCfg = xc::core::Runtime::instance().configSnapshot();
        if (!coreCfg.serverUrl.empty() && cfg.serverUrl != coreCfg.serverUrl) {
            cfg.serverUrl = coreCfg.serverUrl;
        }
        xc::multiplayer::saveMultiplayerConfig(gMpConfigPath, cfg);
        ServerHealthMonitor::instance().setTargetUrl(cfg.serverUrl);

        xc::core::Runtime::instance().addServerConfigListener([](const std::string& newUrl, bool) {
            if (!newUrl.empty()) {
                MultiplayerBridge::instance().updateServerUrl(newUrl);
                ServerHealthMonitor::instance().setTargetUrl(newUrl);
            }
        });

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
        cbs.onLoadRejected = []() {
            if (gInGameplay && !gIsSpectating && gWaitingForStart) gPendingForcedExit = true;
        };
        cbs.onLevelStart = [](const xc::protocol::LevelStartPacket& pkt, int64_t localStartMonoMs) {
            if (!gMpSession || !gInGameplay || gIsSpectating || !gWaitingForStart) return;
            if (!gMpSession->snapshot().admitsLocalPlayer(pkt)) {
                gPendingForcedExit = true;
                return;
            }
            MultiplayerBridge::instance().onLevelStart(localStartMonoMs);
        };
        cbs.onPlayerPose = [](const xc::protocol::PlayerPosePacket& pkt) {
            int64_t now = xc::multiplayer::MultiplayerSession::nowMonoMs();
            PoseSample sample{now, pkt.pose};
            gLatestPoses[pkt.playerId] = sample;
            auto& hist = gPoseHistory[pkt.playerId];
            hist.push_back(sample);
            while (hist.size() > 1 && (now - hist.front().monoMs) > 3000) {
                hist.pop_front();
            }
            if (hist.size() > 240) {
                hist.pop_front();
            }
        };
        cbs.onPlayerNoteEvents = [](const xc::protocol::PlayerNoteEventsPacket& pkt) {
            try {
                if (!gInGameplay || pkt.events.empty()) return;
                if (gIsSpectating && pkt.playerId == gSpectateTargetId) {
                    const bool canCalibrate =
                        gSongStarted && gLocalStartMonoMs > 0 && gAudioSync.isAlive() &&
#ifdef XC_BS_1_45_3
                        gAudioSync->state == GlobalNamespace::IAudioTimeSource_State::Playing;
#else
                        gAudioSync->state == GlobalNamespace::AudioTimeSyncController_State::Playing;
#endif
                    const float replayDelaySec = gMpSession ? gMpSession->config().replayDelaySec : 0.35f;
                    const int64_t nowMs = xc::multiplayer::MultiplayerSession::nowMonoMs();
                    const float roundSec = canCalibrate ? (static_cast<float>(nowMs - gLocalStartMonoMs) / 1000.0f) : 0.0f;
                    const float levelStartRoundSec = (gLevelTimeScale > 0.0f) ? (gLevelStartSongTime / gLevelTimeScale) : 0.0f;
                    const float baseExpected =
                        gLevelStartSongTime + (gHeldStartOffsetSec + roundSec - levelStartRoundSec) * gLevelTimeScale;

                    const xc::protocol::NoteEvent* calEv = nullptr;
                    for (const auto& ev : pkt.events) {
                        if (ev.result != xc::protocol::NoteResult::Miss) {
                            while (gPendingReplayNotes.size() >= 256) {
                                gPendingReplayNotes.pop_front();
                            }
                            gPendingReplayNotes.push_back(ev);
                        }
                        if (ev.result == xc::protocol::NoteResult::GoodCut ||
                            ev.result == xc::protocol::NoteResult::BadCut) {
                            calEv = &ev;
                        }
                    }

                    // Calibrate at most once per packet (and deduplicated per noteTimeSec) so multi-note chords
                    // do not overweight EMA, and reject >2s outliers.
                    if (canCalibrate && calEv != nullptr &&
                        std::fabs(calEv->noteTimeSec - gLastCalibratedNoteTimeSec) > 0.005f) {
                        const float idealSongTime = calEv->noteTimeSec - replayDelaySec * gLevelTimeScale;
                        const float cutError = baseExpected - idealSongTime;
                        if (std::fabs(cutError) <= 2.0f) {
                            gLastCalibratedNoteTimeSec = calEv->noteTimeSec;
                            const float alpha = gSpectateClockBiasHasSample ? 0.25f : 0.6f;
                            gSpectateClockBiasSec = std::clamp(
                                gSpectateClockBiasSec + alpha * (cutError - gSpectateClockBiasSec),
                                -1.5f, 1.5f);
                            gSpectateClockBiasHasSample = true;
                        }
                    }
                }
                auto& q = gIncomingNoteEvents[pkt.playerId];
                q.insert(q.end(), pkt.events.begin(), pkt.events.end());
                if (q.size() > 64) {
                    q.erase(q.begin(), q.begin() + static_cast<std::ptrdiff_t>(q.size() - 32));
                }
            } catch (...) {
            }
        };
        cbs.onResults = [](const xc::protocol::ResultsPacket&) {
            MultiplayerBridge::instance().onResults();
        };
        cbs.onUploadMapShare = [](const xc::protocol::UploadMapSharePacket& pkt) {
            MultiplayerBridge::instance().handleMapUploadRequest(pkt.hash, pkt.token);
        };
        cbs.onMapShareStatus = [](const xc::protocol::MapShareStatusPacket& pkt) {
            if (pkt.hash.empty() || !gMpSession) {
                return;
            }
            if (!pkt.available) {
                if (gPendingMapShareHash == pkt.hash) {
                    gPendingMapShareHash.clear();
                    auto snap = gMpSession->snapshot();
                    if (snap.inRoom && snap.selection.has_value() &&
                        extractCustomHash(snap.selection->level.levelId) == pkt.hash) {
                        const std::string selKey = snap.selectionKey();
                        gLastCheckedSelectionKey = selKey;
                        gLastReportedSelectionKey = selKey;
                        gLastReportedAvail = xc::protocol::MapAvailability::Unavailable;
                        gMpSession->setMapAvailability(xc::protocol::MapAvailability::Unavailable);
                        MultiplayerBridge::instance().notifyUiChanged();
                    }
                }
                return;
            }
            if (!gDownloadActive && gPendingMapShareHash == pkt.hash) {
                gPendingMapShareHash.clear();
                auto snap = gMpSession->snapshot();
                if (!snap.inRoom || !snap.selection || extractCustomHash(snap.selection->level.levelId) != pkt.hash) return;
                MultiplayerBridge::instance().startDownloadForSelection(
                    snap.selectionKey(), snap.selection->level.levelId, pkt.hash, true);
            }
        };
        cbs.onConfigChanged = [](const xc::multiplayer::MultiplayerConfig& updatedCfg) {
            if (!gMpConfigPath.empty()) {
                xc::multiplayer::saveMultiplayerConfig(gMpConfigPath, updatedCfg);
            }
        };
        cbs.onError = [](const std::string& err) {
            MLog.warn("MultiplayerSession error: {}", err);
            gUiNotice = "Error: " + err;
            // Soft lobby validation rejections belong in the inline lobby status notice,
            // not in a blocking "Connection Error" modal popup.
            const bool isSoftLobbyRejection =
                err.rfind("MapNotReady", 0) == 0 ||
                err.rfind("RateLimited", 0) == 0 ||
                err.rfind("NotAllReady", 0) == 0 ||
                err.rfind("NoLevelSelected", 0) == 0 ||
                err.rfind("InvalidState", 0) == 0 ||
                err.rfind("NotHost", 0) == 0;
            if (!isSoftLobbyRejection) {
                ui::XcErrorPresenter::report(xc::core::XcErrorCatalog::fromMessage(err, false));
            }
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
        id.userId = userId;   // empty while unknown; never a shared placeholder (see main.cpp)
        id.userName = userName.empty() ? "QuestPlayer" : userName;
        id.platform = xc::protocol::Platform::Oculus;
        id.modVersion = VERSION;
        id.installedModIds = collectInstalledModIds();
        MLog.info("Identity configured: user='{}', installedMods={}", id.userName, id.installedModIds.size());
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
        // Streamer-safe summary matching PC MultiplayerStatus.cs (never prints the raw room code in Hub!).
        const char* kindStr = (snap.kind == xc::protocol::RoomKind::QuickPlay)
                                  ? "Quick Play"
                                  : (snap.settings.isPublic ? "public room" : "private room");
        return std::string("Online - ") + kindStr + " - " +
               std::to_string(snap.players.size()) +
               (snap.players.size() == 1 ? " player - " : " players - ") +
               std::to_string(snap.rttMs) + " ms";
    }
    if (snap.connectionState == xc::multiplayer::ConnectionState::Connecting ||
        snap.connectionState == xc::multiplayer::ConnectionState::Handshaking) {
        return "Connecting...";
    }
    return "Ready - " + gMpSession->config().serverUrl;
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

bool MultiplayerBridge::shouldShowResults() const noexcept {
    return gShowResultsPending && !gInGameplay;
}

void MultiplayerBridge::clearPendingResults() noexcept {
    gShowResultsPending = false;
}

std::optional<xc::protocol::LevelRef> MultiplayerBridge::lastPlayedLevel() const noexcept {
    return gLastPlayedLevel;
}

bool MultiplayerBridge::hasPendingDisconnectNotice() const noexcept {
    return !gPendingDisconnectTitle.empty();
}

std::optional<DisconnectNotice> MultiplayerBridge::consumePendingDisconnectNotice() noexcept {
    if (gPendingDisconnectTitle.empty()) {
        return std::nullopt;
    }
    DisconnectNotice notice;
    notice.title = std::move(gPendingDisconnectTitle);
    notice.message = std::move(gPendingDisconnectMessage);
    gPendingDisconnectTitle.clear();
    gPendingDisconnectMessage.clear();
    return notice;
}

void MultiplayerBridge::createRoom() noexcept {
    if (!gMpSession) return;
    preloadCountdownAssets();
    gShowResultsPending = false;
    gLastPlayedLevel.reset();
    gPendingDisconnectTitle.clear();
    gPendingDisconnectMessage.clear();
    gLastCapturedDisconnectSig.clear();
    gUiNotice = "Creating room...";
    resetAvailabilityTracking();
    gMpSession->createRoom();
    notifyUiChanged();
}

void MultiplayerBridge::quickPlay(xc::protocol::DifficultyMask difficulties) noexcept {
    if (!gMpSession) return;
    preloadCountdownAssets();
    gShowResultsPending = false;
    gLastPlayedLevel.reset();
    gPendingDisconnectTitle.clear();
    gPendingDisconnectMessage.clear();
    gLastCapturedDisconnectSig.clear();
    gUiNotice = "Searching Quick Play...";
    resetAvailabilityTracking();
    if (difficulties == xc::protocol::DifficultyMask::None) {
        difficulties = xc::protocol::DifficultyMask::All;
    }
    gMpSession->quickPlay(difficulties);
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
    gShowResultsPending = false;
    gLastPlayedLevel.reset();
    gPendingDisconnectTitle.clear();
    gPendingDisconnectMessage.clear();
    gLastCapturedDisconnectSig.clear();
    gUiNotice = "Joining room " + code + "...";
    resetAvailabilityTracking();
    gMpSession->joinRoom(code);
    notifyUiChanged();
}

void MultiplayerBridge::leaveRoom() noexcept {
    if (!gMpSession) return;
    cancelActiveDownload();
    QuestLobbyAudio::instance().stopStartGong();
    stopLobbyMusic();
    cleanupLobbyAvatars();
    gShowResultsPending = false;
    gLastPlayedLevel.reset();
    gPendingDisconnectTitle.clear();
    gPendingDisconnectMessage.clear();
    gLastCapturedDisconnectSig.clear();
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

void MultiplayerBridge::banPlayer(int32_t playerId) noexcept {
    if (!gMpSession) return;
    gMpSession->banPlayer(playerId);
}

void MultiplayerBridge::transferHost(int32_t playerId) noexcept {
    if (!gMpSession) return;
    gMpSession->transferHost(playerId);
}

void MultiplayerBridge::updateRoomSettings(const xc::protocol::RoomSettings& s) noexcept {
    if (!gMpSession) return;
    gMpSession->updateSettings(s);
}

void MultiplayerBridge::updateRules(const std::vector<std::string>& forbiddenMods) noexcept {
    if (!gMpSession) return;
    gMpSession->updateRules(forbiddenMods);
    notifyUiChanged();
}

void MultiplayerBridge::joinRunningRound() noexcept {
    try {
        if (!gMpSession || gInGameplay) return;
        auto snap = gMpSession->snapshot();
        if (!snap.inRoom || snap.phase != xc::protocol::RoomPhase::Playing || !snap.selection.has_value()) {
            return;
        }
        if (findBeatmapLevel(snap.selection->level.levelId) == nullptr) {
            gUiNotice = "Map not installed locally — cannot join running round.";
            notifyUiChanged();
            return;
        }
        MLog.info("Requesting Jump-In to running round...");
        gMpSession->joinRunningRound();
    } catch (const std::exception& e) {
        MLog.error("joinRunningRound exception: {}", e.what());
    } catch (...) {
    }
}

void MultiplayerBridge::startSpectating() noexcept {
    try {
        if (!gMpSession || gInGameplay) return;
        auto snap = gMpSession->snapshot();
        if (!snap.inRoom || snap.phase != xc::protocol::RoomPhase::Playing || !snap.selection.has_value()) {
            return;
        }
        if (findBeatmapLevel(snap.selection->level.levelId) == nullptr) {
            gUiNotice = "Map not installed locally — cannot watch running round.";
            notifyUiChanged();
            return;
        }

        std::vector<int32_t> targets;
        if (!snap.currentParticipants.empty()) {
            for (int32_t id : snap.currentParticipants) {
                if (id != snap.localPlayerId) targets.push_back(id);
            }
        }
        if (targets.empty()) {
            gUiNotice = "No active players to watch.";
            notifyUiChanged();
            return;
        }

        auto cfg = gMpSession->config();
        const float speedMul = songSpeedTimeScale(snap.selection->songSpeed);
        float joinOffsetSec = 0.0f;
        int64_t delayedStartServerMs = 0;
        if (snap.roundStartTimeServerMs > 0) {
            delayedStartServerMs =
                snap.roundStartTimeServerMs + static_cast<int64_t>(cfg.replayDelaySec * 1000.0f);
            const float nowSec =
                static_cast<float>(gMpSession->serverTimeMs() - delayedStartServerMs) / 1000.0f;
            joinOffsetSec = std::max(0.0f, nowSec) * speedMul;
        }

        gSpectateParticipants = targets;
        gSpectateTargetId = targets.front();
        gPendingLoadLevel = xc::protocol::LoadLevelPacket{};
        gPendingLoadLevel->selection = *snap.selection;
        gPendingLoadLevel->participantIds = targets;
        gPendingLoadLevel->allowScoreSubmission = false;

        MLog.info("Starting Spectate (live replay) targeting player {} from {:.1f}s (speedMul={:.2f})",
                  gSpectateTargetId, joinOffsetSec, speedMul);
        launchSynchronizedLevel(joinOffsetSec, true, gSpectateTargetId);
        // Set delayed spectator start clock AFTER launchSynchronizedLevel resets state!
        gLocalStartMonoMs = (delayedStartServerMs > 0)
                                ? gMpSession->toLocalMonoMs(delayedStartServerMs)
                                : xc::multiplayer::MultiplayerSession::nowMonoMs();
    } catch (const std::exception& e) {
        MLog.error("startSpectating exception: {}", e.what());
    } catch (...) {
    }
}

void MultiplayerBridge::cycleSpectateTarget(int delta) noexcept {
    if (!gIsSpectating || gSpectateParticipants.empty()) return;
    int idx = 0;
    for (std::size_t i = 0; i < gSpectateParticipants.size(); ++i) {
        if (gSpectateParticipants[i] == gSpectateTargetId) {
            idx = static_cast<int>(i);
            break;
        }
    }
    const int n = static_cast<int>(gSpectateParticipants.size());
    const int nextIdx = ((idx + delta) % n + n) % n;
    gSpectateTargetId = gSpectateParticipants[static_cast<std::size_t>(nextIdx)];
    gSpectateClockBiasSec = 0.0f;
    gSpectateClockBiasHasSample = false;
    gLastCalibratedNoteTimeSec = -9999.0f;
    gPendingReplayNotes.clear();
    // Keep gSeenSpawnedNotes across target switches (matching PC NoteReplay._spawnedKeys) so already-spawned notes never duplicate!
    MLog.info("Spectate target switched to {} ({})", gSpectateTargetId, spectateTargetName());
    refreshSpectatorControls();
}

void MultiplayerBridge::setSpectateView(xc::multiplayer::SpectateViewMode mode) noexcept {
    if (!gMpSession) return;
    auto cfg = gMpSession->config();
    cfg.spectateView = mode;
    saveConfig(cfg);
    MLog.info("Spectate view changed to {}", spectateViewName(mode));
    applySpectatorRigView();
    refreshSpectatorControls();
}

void MultiplayerBridge::cycleSpectateView() noexcept {
    if (!gMpSession) return;
    auto cur = gMpSession->config().spectateView;
    xc::multiplayer::SpectateViewMode next = xc::multiplayer::SpectateViewMode::FromRight;
    if (cur == xc::multiplayer::SpectateViewMode::FromRight) {
        next = xc::multiplayer::SpectateViewMode::FromLeft;
    } else if (cur == xc::multiplayer::SpectateViewMode::FromLeft) {
        next = xc::multiplayer::SpectateViewMode::Behind;
    } else if (cur == xc::multiplayer::SpectateViewMode::Behind) {
        next = xc::multiplayer::SpectateViewMode::Pov;
    }
    setSpectateView(next);
}

void MultiplayerBridge::setHideSpectateAvatars(bool hide) noexcept {
    if (!gMpSession) return;
    auto cfg = gMpSession->config();
    cfg.hideSpectateAvatars = hide;
    saveConfig(cfg);
    MLog.info("Hide spectate avatars set to {}", hide ? "true" : "false");
    refreshSpectatorControls();
}

void MultiplayerBridge::toggleHideSpectateAvatars() noexcept {
    if (!gMpSession) return;
    setHideSpectateAvatars(!gMpSession->config().hideSpectateAvatars);
}

bool MultiplayerBridge::spectateRigPose(float& outPosX, float& outPosY, float& outPosZ, float& outYawDeg) const noexcept {
    if (!gInGameplay || !gIsSpectating || !gMpSession) return false;
    UnityEngine::Vector3 pos(0.0f, 0.0f, 0.0f);
    float yaw = 0.0f;
    computeSpectateRigPose(gMpSession->config().spectateView, pos, yaw);
    outPosX = pos.x;
    outPosY = pos.y;
    outPosZ = pos.z;
    outYawDeg = yaw;
    return true;
}

bool MultiplayerBridge::isSpectating() const noexcept {
    return gInGameplay && gIsSpectating;
}

bool MultiplayerBridge::isInGameplay() const noexcept {
    return gInGameplay;
}

std::string MultiplayerBridge::spectateTargetName() const noexcept {
    if (!gMpSession || gSpectateTargetId == 0) return "";
    auto snap = gMpSession->snapshot();
    if (const auto* p = snap.findPlayer(gSpectateTargetId)) {
        if (!p->info.name.empty()) return p->info.name;
    }
    return "Player " + std::to_string(gSpectateTargetId);
}

std::vector<xc::protocol::Difficulty> MultiplayerBridge::availableDifficulties(
    const std::string& levelId, const std::string& characteristic) const noexcept {
    std::vector<xc::protocol::Difficulty> out;
    try {
        auto* lvl = findBeatmapLevel(levelId);
        if (!lvl) return out;
        auto* charSO = xc::quest::ui::findBeatmapCharacteristic(
            characteristic.empty() ? "Standard" : characteristic);
        if (!charSO) return out;
        static constexpr std::array<xc::protocol::Difficulty, 5> kAll{
            xc::protocol::Difficulty::Easy,
            xc::protocol::Difficulty::Normal,
            xc::protocol::Difficulty::Hard,
            xc::protocol::Difficulty::Expert,
            xc::protocol::Difficulty::ExpertPlus,
        };
        for (auto d : kAll) {
#ifdef XC_BS_1_45_3
            if (lvl->GetDifficultyBeatmapData(
                    GlobalNamespace::GameplayType::BeatSaber,
                    xc::quest::ui::findBeatmapCharacteristicEnum(characteristic),
                    toBeatmapDifficulty(d)) != nullptr) {
                out.push_back(d);
            }
#else
            if (lvl->GetDifficultyBeatmapData(charSO, toBeatmapDifficulty(d)) != nullptr) {
                out.push_back(d);
            }
#endif
        }
    } catch (...) {
    }
    return out;
}

std::vector<std::string> MultiplayerBridge::requiredCapabilities(
    const std::string& levelId, const std::string& characteristic, xc::protocol::Difficulty diff) const noexcept {
    std::vector<std::string> out;
    try {
        auto* customLvl = SongCore::API::Loading::GetLevelByLevelID(levelId);
        if (!customLvl) {
            std::string hash = extractCustomHash(levelId);
            if (!hash.empty()) {
                customLvl = SongCore::API::Loading::GetLevelByHash(hash);
            }
        }
        if (!customLvl) return out;
        auto saveInfoOpt = customLvl->get_CustomSaveDataInfo();
        if (!saveInfoOpt.has_value()) return out;
        const std::string ch = characteristic.empty() ? "Standard" : characteristic;
        auto detailsOpt = saveInfoOpt->get().TryGetCharacteristicAndDifficulty(ch, toBeatmapDifficulty(diff));
        if (!detailsOpt.has_value()) return out;
        out = detailsOpt->get().requirements;
    } catch (...) {
    }
    return out;
}

std::vector<std::string> MultiplayerBridge::missingCapabilities(
    const std::vector<std::string>& required) const noexcept {
    std::vector<std::string> missing;
    try {
        for (const auto& cap : required) {
            if (cap.empty()) continue;
            if (!SongCore::API::Capabilities::IsCapabilityRegistered(cap)) {
                missing.push_back(cap);
            }
        }
    } catch (...) {
    }
    return missing;
}

std::vector<std::string> MultiplayerBridge::installedModIds() const noexcept {
    if (!gMpSession) return {};
    return gMpSession->identity().installedModIds;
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
    if (!cb) return;
    if (!gMpSession) {
        BSML::MainThreadScheduler::Schedule([cb = std::move(cb)]() mutable {
            try {
                cb({}, "Multiplayer session not initialized");
            } catch (...) {
            }
        });
        return;
    }
    try {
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
    } catch (...) {
        BSML::MainThreadScheduler::Schedule([cb = std::move(cb)]() mutable {
            try {
                cb({}, "Failed to start room fetch");
            } catch (...) {
            }
        });
    }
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
    out.songSubName = it->second.info.songSubName;
    out.songAuthor = it->second.info.songAuthorName;
    out.mapper = it->second.info.levelAuthorName;
    out.downloadUrl = it->second.info.downloadUrl;
    out.coverUrl = it->second.info.coverUrl;
    out.bpm = it->second.info.bpm;
    out.durationSec = it->second.info.durationSec;
    out.diffs = it->second.info.diffs;
    out.coverSprite = it->second.sprite.isAlive() ? it->second.sprite.ptr() : nullptr;
    return out;
}

void MultiplayerBridge::requestBeatSaverPreviewForLevel(const std::string& levelId) noexcept {
    std::string hash = extractCustomHash(levelId);
    if (!hash.empty()) {
        requestBeatSaverPreview(std::move(hash));
    }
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
#ifdef XC_BS_1_45_3
                if (lvl->GetDifficultyBeatmapData(
                        GlobalNamespace::GameplayType::BeatSaber,
                        GlobalNamespace::BeatmapCharacteristic::Standard,
                        static_cast<GlobalNamespace::BeatmapDifficulty>(want)) != nullptr) {
                    pickedDiff = want;
                    break;
                }
#else
                if (lvl->GetDifficultyBeatmapData(stdChar, static_cast<GlobalNamespace::BeatmapDifficulty>(want)) != nullptr) {
                    pickedDiff = want;
                    break;
                }
#endif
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
#ifdef XC_BS_1_45_3
            gAudioSync->state == GlobalNamespace::IAudioTimeSource_State::Playing;
#else
            gAudioSync->state == GlobalNamespace::AudioTimeSyncController_State::Playing;
#endif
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
#ifdef XC_BS_1_45_3
        gPauseController->Resume();
#else
        gPauseController->HandlePauseMenuManagerDidPressContinueButton();
#endif
        return "Resume triggered";
    } catch (const std::exception& e) {
        return std::string("harnessResume exception: ") + e.what();
    } catch (...) {
        return "harnessResume unknown exception";
    }
}

void detachGameplayDelegatesBeforeSceneUnload() noexcept {
    try {
        if (gComboController.isAlive() && gComboBreakDel.isHandleValid() && gComboBreakDel.ptr()) {
            gComboController->remove_comboBreakingEventHappenedEvent(gComboBreakDel.ptr());
        }
        if (gPauseController.isAlive()) {
            if (gPauseResumeDel.isHandleValid() && gPauseResumeDel.ptr()) {
                gPauseController->remove_didResumeEvent(gPauseResumeDel.ptr());
            }
            if (gPauseReturnDel.isHandleValid() && gPauseReturnDel.ptr()) {
                gPauseController->remove_didReturnToMenuEvent(gPauseReturnDel.ptr());
            }
        }
        if (gBeatmapObjectManager.isHandleValid() && gBeatmapObjectManager.ptr()) {
            if (gNoteWasCutDel.isHandleValid() && gNoteWasCutDel.ptr()) {
                gBeatmapObjectManager->remove_noteWasCutEvent(gNoteWasCutDel.ptr());
            }
            if (gNoteWasMissedDel.isHandleValid() && gNoteWasMissedDel.ptr()) {
                gBeatmapObjectManager->remove_noteWasMissedEvent(gNoteWasMissedDel.ptr());
            }
            if (gNoteWasSpawnedDel.isHandleValid() && gNoteWasSpawnedDel.ptr()) {
                gBeatmapObjectManager->remove_noteWasSpawnedEvent(gNoteWasSpawnedDel.ptr());
            }
            if (gNoteWasDespawnedDel.isHandleValid() && gNoteWasDespawnedDel.ptr()) {
                gBeatmapObjectManager->remove_noteWasDespawnedEvent(gNoteWasDespawnedDel.ptr());
            }
        }
    } catch (...) {
    }
    gComboBreakDel = nullptr;
    gPauseResumeDel = nullptr;
    gPauseReturnDel = nullptr;
    gNoteWasCutDel = nullptr;
    gNoteWasMissedDel = nullptr;
    gNoteWasSpawnedDel = nullptr;
    gNoteWasDespawnedDel = nullptr;
    gBeatmapObjectManager = nullptr;
    destroyAvatarMap(gRemoteAvatars);
    gSaberModels.endGameplay();
    gLaneNoteSource.endGameplay();
}

std::string MultiplayerBridge::harnessQuitLevel() noexcept {
    try {
        if (!gInGameplay) return "Not in gameplay";
        detachGameplayDelegatesBeforeSceneUnload();
        if (gReturnToMenu.isAlive()) {
            gReturnToMenu->ReturnToMenu();
            return "ReturnToMenu triggered";
        }
        if (auto* mainFlow = BSML::Helpers::GetMainFlowCoordinator()) {
            if (mainFlow->_menuTransitionsHelper) {
#ifdef XC_BS_1_45_3
                mainFlow->_menuTransitionsHelper->TryStopStandardLevel();
#else
                mainFlow->_menuTransitionsHelper->StopStandardLevel();
#endif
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

std::string MultiplayerBridge::harnessJoinRound() noexcept {
    if (!gMpSession) return "No session";
    joinRunningRound();
    return "OK join_round requested";
}

std::string MultiplayerBridge::harnessSpectate() noexcept {
    if (!gMpSession) return "No session";
    startSpectating();
    return gIsSpectating ? ("OK spectating target=" + spectateTargetName()) : ("ERR spectate: " + gUiNotice);
}

std::string MultiplayerBridge::harnessCycleSpectate(int delta) noexcept {
    if (!gIsSpectating) return "Not spectating";
    cycleSpectateTarget(delta);
    return "OK spectate target=" + spectateTargetName();
}

std::string MultiplayerBridge::harnessSetSpectateView(const std::string& mode) noexcept {
    if (!gMpSession) return "No session";
    std::string lower;
    lower.reserve(mode.size());
    for (char ch : mode) lower.push_back(static_cast<char>(std::tolower(static_cast<unsigned char>(ch))));
    if (lower.empty() || lower == "cycle" || lower == "next") {
        cycleSpectateView();
    } else if (lower == "left" || lower == "fromleft") {
        setSpectateView(xc::multiplayer::SpectateViewMode::FromLeft);
    } else if (lower == "behind" || lower == "back") {
        setSpectateView(xc::multiplayer::SpectateViewMode::Behind);
    } else if (lower == "pov" || lower == "firstperson") {
        setSpectateView(xc::multiplayer::SpectateViewMode::Pov);
    } else {
        setSpectateView(xc::multiplayer::SpectateViewMode::FromRight);
    }
    return std::string("OK spectateView=") + spectateViewName(gMpSession->config().spectateView);
}

std::string MultiplayerBridge::harnessSetLiveRanking(const std::string& name) noexcept {
    try {
        if (!gMpSession) return "No session";
        auto cfg = gMpSession->config();
        cfg.liveRankingPosition = xc::multiplayer::parseLiveRankingPosition(name);
        saveConfig(cfg);
        const auto pose = xc::multiplayer::liveRankingPose(cfg.liveRankingPosition);
        const bool visible = gLiveHudRoot.isAlive();
        if (visible) {
            // Local pose: the panel is either at the scene root or a child of the spectator rig.
            auto* panel = gLiveHudRoot->get_transform().ptr();
            panel->set_localPosition(UnityEngine::Vector3(pose.xM, pose.yM, pose.zM));
            panel->set_localRotation(UnityEngine::Quaternion::Euler(pose.pitchDeg, pose.yawDeg, 0.0f));
        }
        std::ostringstream out;
        out << "OK liveRanking=" << xc::multiplayer::liveRankingPositionName(cfg.liveRankingPosition) << " pos=("
            << pose.xM << "," << pose.yM << "," << pose.zM << ") pitch=" << pose.pitchDeg << " yaw=" << pose.yawDeg
            << " panel=" << (visible ? "moved" : "none");
        return out.str();
    } catch (...) {
        return "ERR live_ranking";
    }
}

std::string MultiplayerBridge::harnessSetHideSpectateAvatars(const std::string& arg) noexcept {
    if (!gMpSession) return "No session";
    std::string lower;
    lower.reserve(arg.size());
    for (char ch : arg) lower.push_back(static_cast<char>(std::tolower(static_cast<unsigned char>(ch))));
    if (lower == "off" || lower == "hide" || lower == "true" || lower == "1") {
        setHideSpectateAvatars(true);
    } else if (lower == "on" || lower == "show" || lower == "false" || lower == "0") {
        setHideSpectateAvatars(false);
    } else {
        toggleHideSpectateAvatars();
    }
    return std::string("OK hideSpectateAvatars=") + (gMpSession->config().hideSpectateAvatars ? "true" : "false");
}

std::string MultiplayerBridge::harnessSetRules(const std::string& csv) noexcept {
    if (!gMpSession) return "No session";
    std::vector<std::string> ids;
    std::stringstream ss(csv);
    std::string item;
    while (std::getline(ss, item, ',')) {
        std::size_t a = item.find_first_not_of(" \t\r\n");
        if (a == std::string::npos) continue;
        std::size_t b = item.find_last_not_of(" \t\r\n");
        ids.push_back(item.substr(a, b - a + 1));
    }
    updateRules(ids);
    return "OK set_rules count=" + std::to_string(ids.size());
}

std::string MultiplayerBridge::harnessStateSummary() const noexcept {
    auto snap = roomSnapshot();
    const auto& activeMap = gInGameplay ? gRemoteAvatars : gLobbyAvatars;
    int gameAvatarCount = 0;
    int gameSaberCount = 0;
    int laneGameModelCount = 0;
    for (const auto& [_, av] : activeMap) {
        if (av.gameAvatarAttached && av.gameAvatar.isAlive()) {
            ++gameAvatarCount;
        }
        if (av.hasGameSabers()) {
            ++gameSaberCount;
        }
        if (av.playerLane.usesGameModels()) {
            ++laneGameModelCount;
        }
    }
    std::ostringstream ss;
    ss << "inRoom=" << (snap.inRoom ? "true" : "false")
       << " code=" << snap.roomCode
       << " phase=" << phaseName(snap.phase)
       << " players=" << snap.players.size()
       << " inGameplay=" << (gInGameplay ? "true" : "false")
       << " spectating=" << (gIsSpectating ? "true" : "false")
       << " spectateTarget=" << (gIsSpectating ? spectateTargetName() : "")
       << " spectateView=" << (gMpSession ? spectateViewName(gMpSession->config().spectateView) : "Right")
       << " hideSpecAvatars=" << ((gMpSession && gMpSession->config().hideSpectateAvatars) ? "true" : "false")
       << " lobbyMusic=" << (gLobbyMusicActive ? "true" : "false")
       << " origCdAudio=" << (QuestLobbyAudio::instance().hasOriginalCountdownAudio() ? "true" : "false")
       << " avatarSys=" << ((gAvatarSystemCollection.isHandleValid() && gAvatarSystemCollection.ptr()) ? "true" : "false")
       << " localAvatar=" << (gLocalAvatarLookSent ? "true" : "false")
       << " gameAvatars=" << gameAvatarCount << "/" << activeMap.size()
       << " gameSabers=" << gameSaberCount << "/" << activeMap.size()
       << " laneModels=" << laneGameModelCount << "/" << activeMap.size()
       << " mods=" << (gMpSession ? gMpSession->identity().installedModIds.size() : 0)
       << " blockedMods=" << snap.forbiddenModIds.size()
       << " waiting=" << (gWaitingForStart ? "true" : "false")
       << " held=" << (gSongHeld ? "true" : "false")
       << " started=" << (gSongStarted ? "true" : "false")
       << " countdownActive=" << (gCountdown.active ? "true" : "false")
       << " vanillaCd=" << (gCountdown.usingVanillaPrefab ? "true" : "false")
       << " waitingBanner=" << (gWaitingScreenRoot.isAlive() ? "true" : "false")
       << " liveHud=" << (gLiveHudRoot.isAlive() ? "true" : "false")
       << " audioState=" << (gAudioSync.isAlive() ? std::to_string(static_cast<int>(gAudioSync->state)) : "null")
       << " songTime=" << (gAudioSync.isAlive() ? gAudioSync->songTime : -1.0f)
       << " sabersOff=" << ((gSabersDisabledByPause || gIsSpectating) ? "true" : "false")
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

        static bool sLastInGameplay = false;
        if (gInGameplay != sLastInGameplay) {
            sLastInGameplay = gInGameplay;
            ui::XcErrorPresenter::setInGameplay(gInGameplay);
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
        if (gInGameplay && gWaitingForStart && !gIsSpectating && gLocalStartMonoMs == 0 &&
            gPendingLoadLevel && gPendingLoadLevel->loadDeadlineServerMs > 0 &&
            gMpSession->serverTimeMs() > gPendingLoadLevel->loadDeadlineServerMs + 2000) {
            gPendingForcedExit = true;
        }
        if (!gPendingMapShareHash.empty() && xc::multiplayer::MultiplayerSession::nowMonoMs() >= gShareDeadlineMs) {
            MLog.warn("Server map share timed out for {}", gPendingMapShareHash);
            gPendingMapShareHash.clear();
            gLastReportedAvail = xc::protocol::MapAvailability::Unavailable;
            gMpSession->setMapAvailability(gLastReportedAvail);
        }
        QuestLobbyAudio::instance().tickMainThread();
        {
            auto curSnap = gMpSession->snapshot();
            QuestLobbyAudio::instance().syncLobbyStartStage(curSnap.startStage, curSnap.inRoom, gInGameplay);
        }

        // Complete deferred forced exit once Beat Saber finishes its scene transition AND gameplay
        // has initialized (gSongHeld/gSongStarted or 1.5s fallback) so ReturnToMenu() is never a no-op
        // that leaves Quest trapped on a black StandardGameplay screen!
        if (gPendingForcedExit && gInGameplay && !gForcedExitDispatched) {
            const bool inTransition = gGameScenesManager.isAlive() && gGameScenesManager->get_isInTransition();
            const int64_t nowExitMs = xc::multiplayer::MultiplayerSession::nowMonoMs();
            const bool sceneReady = gGameplaySceneLoaded && !inTransition &&
                (gSongHeld || gSongStarted || (gSceneLoadedMonoMs > 0 && (nowExitMs - gSceneLoadedMonoMs) >= 1500));
            if (sceneReady) {
                gPendingForcedExit = false;
                gForcedReturnToLobby = true;
                gForcedExitDispatched = true;
                detachGameplayDelegatesBeforeSceneUnload();
                bool usedReturnCtrl = false;
                if (gReturnToMenu.isAlive()) {
                    try {
                        gReturnToMenu->ReturnToMenu();
                        usedReturnCtrl = true;
                        MLog.info("Deferred ReturnToMenu() dispatched cleanly (songHeld={}, songStarted={})",
                                  gSongHeld, gSongStarted);
                    } catch (...) {
                    }
                }
                if (!usedReturnCtrl) {
                    cleanupGameplayObjects();
                    gInGameplay = false;
                    gIsSpectating = false;
                    gSpectateTargetId = 0;
                    gSpectateParticipants.clear();
                    gWaitingForStart = false;
                    gSongHeld = false;
                    gSongStarted = false;
                    if (auto* mainFlow = BSML::Helpers::GetMainFlowCoordinator()) {
                        if (mainFlow->_menuTransitionsHelper) {
#ifdef XC_BS_1_45_3
                            mainFlow->_menuTransitionsHelper->TryStopStandardLevel();
#else
                            mainFlow->_menuTransitionsHelper->StopStandardLevel();
#endif
                        }
                    }
                }
            }
        }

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

        tickAvatarSystem();

        if (gInGameplay) {
            tickGameplay();
        } else {
            tickLobbyMusic();
            tickLobbyAvatarsAndPoses();
        }
    } catch (const std::exception& e) {
        MLog.error("XC.Multiplayer tickMainThread exception: {}", e.what());
    } catch (...) {
    }
}

void MultiplayerBridge::onGameDidRestart() noexcept {
    try {
        cancelActiveDownload();
        QuestLobbyAudio::instance().onGameDidRestart();
        setQuestScoreSubmissionAllowed(true);
        stopLobbyMusic();
        cleanupLobbyAvatars();
        cleanupGameplayObjects();
        if (gAvatarDataModel.isHandleValid() && gAvatarDataModel.ptr() &&
            gAvatarDataChangedDel.isHandleValid() && gAvatarDataChangedDel.ptr()) {
            try {
                gAvatarDataModel->remove_didChangeAvatarDataEvent(gAvatarDataChangedDel.ptr());
            } catch (...) {
            }
        }
        gAvatarDataModel = nullptr;
        gAvatarDataChangedDel = nullptr;
        gGameScenesManager = nullptr;
        gPendingForcedExit = false;
        gSongPreviewPlayer = nullptr;
        gLobbyMusicTask = nullptr;
        gAvatarSystemCollection = nullptr;
        gPlayerDataModel = nullptr;
        gAnyAvatarCreatedTask = nullptr;
        gLocalAvatarLookTask = nullptr;
        gLocalFallbackLookTask = nullptr;
        gAnyAvatarCreatedDone = false;
        gLocalAvatarLookRequested = false;
        gLocalAvatarLookSent = false;
        gMainMenuReached = false;
        gNextAvatarSystemLookupMs = 0;
        gRandomAvatarInFlight = false;
        gAbandonedAvatarTasks.clear();
        gMenuLeftCtrl = nullptr;
        gMenuRightCtrl = nullptr;
        gLatestPoses.clear();
        gPoseHistory.clear();
        if (gCountdownPrefabHandleValid) {
            try {
                auto untyped = UnityEngine::ResourceManagement::AsyncOperations::AsyncOperationHandle_1<UnityEngine::GameObject*>::
                    op_Implicit___UnityEngine__ResourceManagement__AsyncOperations__AsyncOperationHandle(gCountdownPrefabHandle);
                UnityEngine::AddressableAssets::Addressables::Release(untyped);
            } catch (...) {
            }
            gCountdownPrefabHandleValid = false;
            gCountdownPrefabHandle = {};
            gCountdownPrefabHandleOpRoot = nullptr;
            gCountdownPrefabHandleLocRoot = nullptr;
        }
        gCountdownPrefabRequested = false;
        gCountdownPrefabHandleActive = false;
        gCountdownPrefab = nullptr;
        gSynthTickClip = nullptr;
        gSynthGoClip = nullptr;
        gPreviewCache.clear();
        gPreviewCacheOrder.clear();
        gPreviewInFlight.clear();
        gShowResultsPending = false;
        gLastPlayedLevel.reset();
        gPendingDisconnectTitle.clear();
        gPendingDisconnectMessage.clear();
        gLastCapturedDisconnectSig.clear();
        gUiChangedCb = nullptr;
    } catch (...) {
    }
}

void MultiplayerBridge::handleMapUploadRequest(std::string hash, std::string token) noexcept {
    try {
        if (!gMpSession || hash.empty() || token.empty()) return;
        std::string upperHash = hash;
        for (char& c : upperHash) c = static_cast<char>(std::toupper(static_cast<unsigned char>(c)));

        auto* customLvl = SongCore::API::Loading::GetLevelByHash(upperHash);
        if (!customLvl) {
            MLog.warn("MapShare upload requested for {}, but map is not loaded locally", upperHash);
            return;
        }
        std::string folder(customLvl->get_customLevelPath());
        if (folder.empty()) {
            MLog.warn("MapShare upload requested for {}, but customLevelPath is empty", upperHash);
            return;
        }

        {
            std::lock_guard<std::mutex> lk(gMapUploadMutex);
            if (!gActiveMapUploads.insert(upperHash).second) {
                MLog.info("MapShare upload for {} already in progress; ignoring duplicate request", upperHash);
                return;
            }
        }

        std::string serverUrl = gMpSession->config().serverUrl;
        std::string tmpDir = SongCore::API::Loading::GetPreferredCustomLevelPath().string();
        if (tmpDir.empty()) {
            tmpDir = "/sdcard/ModData/com.beatgames.beatsaber/Mods/SongCore/CustomLevels";
        }
        std::string tmpZip = tmpDir + "/.xc_share_" + upperHash + ".zip";

        MLog.info("Packing & uploading MapShare {} from '{}'", upperHash, folder);
        std::thread([upperHash = std::move(upperHash), token = std::move(token),
                     folder = std::move(folder), serverUrl = std::move(serverUrl),
                     tmpZip = std::move(tmpZip)]() {
            try {
                auto packed = xc::multiplayer::createMapZip(folder, tmpZip);
                if (!packed.ok) {
                    MLog.warn("MapShare pack failed for {}: {}", upperHash, packed.error);
                } else {
                    auto http = createWebUtilsHttpTransport();
                    xc::multiplayer::RestClient rest(http);
                    auto res = rest.uploadSharedMap(serverUrl, upperHash, token, tmpZip);
                    if (res.ok) {
                        MLog.info("MapShare {} uploaded cleanly ({} files, {} bytes)",
                                  upperHash, packed.filesProcessed, packed.bytesProcessed);
                    } else {
                        MLog.warn("MapShare upload failed for {}: http={} err={}",
                                  upperHash, res.httpStatus, res.error);
                    }
                }
            } catch (const std::exception& e) {
                MLog.error("MapShare upload worker exception for {}: {}", upperHash, e.what());
            } catch (...) {
            }
            std::error_code ec;
            std::filesystem::remove(tmpZip, ec);
            std::lock_guard<std::mutex> lk(gMapUploadMutex);
            gActiveMapUploads.erase(upperHash);
        }).detach();
    } catch (const std::exception& e) {
        MLog.error("handleMapUploadRequest exception: {}", e.what());
    } catch (...) {
    }
}

void MultiplayerBridge::stopLobbyMusic() noexcept {
    try {
        ++gLobbyMusicVersion;
        gLobbyMusicTask = nullptr;
        gLobbyMusicPlayingRoundStartMs = 0;
        if (gLobbyMusicActive) {
            gLobbyMusicActive = false;
            if (gSongPreviewPlayer.isAlive()) {
                gSongPreviewPlayer->CrossfadeToDefault();
            }
        }
    } catch (...) {
        gLobbyMusicActive = false;
    }
}

void MultiplayerBridge::tickLobbyMusic() noexcept {
    try {
        if (!gMpSession || gInGameplay) {
            stopLobbyMusic();
            return;
        }

        // Poll any in-flight GetPreviewAudioClip task every frame until complete.
        if (gLobbyMusicTask.isHandleValid() && gLobbyMusicTask.ptr()) {
            auto* t = gLobbyMusicTask.ptr();
            if (t->get_IsCompleted()) {
                gLobbyMusicTask = nullptr;
                if (gLobbyMusicTaskVersion == gLobbyMusicVersion && t->get_IsCompletedSuccessfully()) {
                    auto clipW = t->get_Result();
                    auto* clip = xc::quest::ui::safePtr(clipW);
                    if (!gSongPreviewPlayer.isAlive()) {
                        gSongPreviewPlayer = UnityEngine::Object::FindObjectOfType<GlobalNamespace::SongPreviewPlayer*>();
                    }
                    if (!gSongPreviewPlayer.isAlive()) {
                        // Menu scene may still be activating; allow retry on next 500ms tick.
                        gLobbyMusicPlayingRoundStartMs = 0;
                    } else if (clip) {
                        const float len = clip->get_length();
                        if (gLobbyMusicPendingPosSec < len) {
                            const float maxStart = std::max(0.0f, len - 0.1f);
                            const float start = std::clamp(
                                gLobbyMusicPendingPosSec + gLobbyMusicPendingSongOffset, 0.0f, maxStart);
                            const float dur = std::max(0.0f, len - start);
                            gSongPreviewPlayer->CrossfadeTo(clip, gLobbyMusicPendingVolume, start, dur, nullptr);
                            gLobbyMusicActive = true;
                            MLog.info("Lobby music: playing '{}' at {:.1f}s/{:.1f}s (vol={:.0f}%)",
                                      gLobbyMusicPendingSongName, start, len, gLobbyMusicPendingVolume * 100.0f);
                        } else {
                            MLog.info("Lobby music: '{}' clip length {:.1f}s <= round pos {:.1f}s (skipping)",
                                      gLobbyMusicPendingSongName, len, gLobbyMusicPendingPosSec);
                        }
                    }
                } else if (gLobbyMusicTaskVersion == gLobbyMusicVersion) {
                    MLog.warn("Lobby music: preview audio task did not succeed for '{}'", gLobbyMusicPendingSongName);
                }
            }
        }

        const int64_t nowMs = xc::multiplayer::MultiplayerSession::nowMonoMs();
        if (nowMs < gLobbyMusicNextCheckMs) return;
        gLobbyMusicNextCheckMs = nowMs + 500;

        auto snap = gMpSession->snapshot();
        auto cfg = gMpSession->config();
        const bool shouldPlay =
            snap.inRoom &&
            snap.phase == xc::protocol::RoomPhase::Playing &&
            snap.selection.has_value() &&
            snap.roundStartTimeServerMs > 0 &&
            cfg.lobbyMusicVolume > 0.0f &&
            snap.selection->songSpeed == xc::protocol::SongSpeed::Normal &&
            snap.clockSynced;

        if (!shouldPlay) {
            stopLobbyMusic();
            return;
        }

        if (gLobbyMusicPlayingRoundStartMs != snap.roundStartTimeServerMs) {
            auto* lvl = findBeatmapLevel(snap.selection->level.levelId);
            if (!lvl || !lvl->previewMediaData) {
                gLobbyMusicPlayingRoundStartMs = snap.roundStartTimeServerMs;
                MLog.info("Lobby music: '{}' is not available locally", snap.selection->songName);
                return;
            }
            if (!gSongPreviewPlayer.isAlive()) {
                gSongPreviewPlayer = UnityEngine::Object::FindObjectOfType<GlobalNamespace::SongPreviewPlayer*>();
            }
            if (!gSongPreviewPlayer.isAlive()) {
                // Menu scene has not finished restoring SongPreviewPlayer yet; retry next tick.
                return;
            }

            auto* task = lvl->previewMediaData->GetPreviewAudioClip();
            if (!task) return;
            gLobbyMusicPlayingRoundStartMs = snap.roundStartTimeServerMs;
            gLobbyMusicTask = task;
            gLobbyMusicTaskVersion = ++gLobbyMusicVersion;
            gLobbyMusicPendingPosSec = std::max(
                0.0f, static_cast<float>(gMpSession->serverTimeMs() - snap.roundStartTimeServerMs) / 1000.0f);
            gLobbyMusicPendingSongOffset = lvl->songTimeOffset;
            gLobbyMusicPendingVolume = cfg.lobbyMusicVolume;
            gLobbyMusicPendingSongName = snap.selection->songName;
        }
    } catch (const std::exception& e) {
        MLog.warn("tickLobbyMusic exception: {}", e.what());
    } catch (...) {
    }
}

void MultiplayerBridge::notifyMenuReady() noexcept {
    gMainMenuReached = true;
}

void MultiplayerBridge::tickAvatarSystem() noexcept {
    try {
        const int64_t nowMs = xc::multiplayer::MultiplayerSession::nowMonoMs();

        // Capture Beat Saber's AvatarSystemCollection & PlayerDataModel ONLY after the menu scene is live!
        // Calling BSML::Helpers::GetMainFlowCoordinator() during Beat Saber's initial boot/splash crashes Quest-BSML.
        const bool canLookupMainFlow =
            !gInGameplay && (gMainMenuReached || (gMpSession && gMpSession->snapshot().inRoom));
        if ((!gAvatarSystemCollection.isHandleValid() || !gAvatarSystemCollection.ptr()) &&
            canLookupMainFlow && nowMs >= gNextAvatarSystemLookupMs) {
            gNextAvatarSystemLookupMs = nowMs + 1000;
            if (auto* mainFlow = UnityEngine::Object::FindObjectOfType<GlobalNamespace::MainFlowCoordinator*>()) {
                if (auto* col = mainFlow->_avatarSystemCollection) {
                    gAvatarSystemCollection = col;
                    gPlayerDataModel = xc::quest::ui::safePtr(mainFlow->_playerDataModel);
                    std::ostringstream ids;
                    if (auto* list = col->_availableAvatarSystemList) {
                        auto* coll = list->i___System__Collections__Generic__IReadOnlyCollection_1_T_();
                        int count = coll ? coll->get_Count() : 0;
                        for (int i = 0; i < count; ++i) {
                            if (auto* sys = list->get_Item(i)) {
                                if (auto* meta = sys->i___BeatSaber__AvatarCore__IAvatarSystemMetadata()) {
                                    auto tid = meta->get_typeIdentifier();
                                    if (i > 0) ids << ", ";
                                    ids << (tid.value ? static_cast<std::string>(tid.value) : "?");
                                    if (sys->get_isFallbackSystem()) ids << "(fallback)";
                                }
                            }
                        }
                    }
                    MLog.info("Game avatar system captured (systems=[{}])", ids.str());
                }
            }
        }

        // Subscribe once to BeatAvatarSDK AvatarDataModel::didChangeAvatarDataEvent so editing your
        // avatar in-game immediately re-broadcasts SetAvatarLook to peers (matching PC VanillaAvatars.cs).
        if (!gAvatarDataModel.isHandleValid() || !gAvatarDataModel.ptr()) {
            if (canLookupMainFlow) {
                if (auto* container = BSML::Helpers::GetDiContainer()) {
                    if (auto* adm = container->TryResolve<BeatSaber::BeatAvatarSDK::AvatarDataModel*>()) {
                        gAvatarDataModel = adm;
                        auto* del = custom_types::MakeDelegate<System::Action_1<BeatSaber::BeatAvatarSDK::AvatarData*>*>(
                            std::function<void(BeatSaber::BeatAvatarSDK::AvatarData*)>([](BeatSaber::BeatAvatarSDK::AvatarData*) {
                                gLocalAvatarLookRequested = false;
                                gLocalAvatarLookSent = false;
                                MLog.info("Local BeatAvatar changed -> refreshing & re-broadcasting AvatarLook");
                            }));
                        gAvatarDataChangedDel = del;
                        adm->add_didChangeAvatarDataEvent(del);
                    }
                }
            }
        }

        if (!gAvatarSystemCollection.isHandleValid() || !gAvatarSystemCollection.ptr()) {
            return;
        }
        auto* col = gAvatarSystemCollection.ptr();

        // Step 1: wait for Beat Saber's startup avatar creation task (same as PC VanillaAvatars.cs).
        if (!gAnyAvatarCreatedDone) {
            if (!gAnyAvatarCreatedTask.isHandleValid() || !gAnyAvatarCreatedTask.ptr()) {
                gAnyAvatarCreatedTask = col->get_anyAvatarCreated();
            }
            if (gAnyAvatarCreatedTask.isHandleValid() && gAnyAvatarCreatedTask.ptr()) {
                if (gAnyAvatarCreatedTask.ptr()->get_IsCompleted()) {
                    gAnyAvatarCreatedTask = nullptr;
                    gAnyAvatarCreatedDone = true;
                } else {
                    return;
                }
            }
        }

        // Step 2: fetch local Beat Saber avatar look once and upload via SetAvatarLook for crossplay peers.
        if (!gLocalAvatarLookRequested) {
            gLocalAvatarLookRequested = true;
            StringW selectedId = nullptr;
            if (gPlayerDataModel.isAlive() && gPlayerDataModel->playerData) {
                selectedId = gPlayerDataModel->playerData->selectedAvatarSystemTypeId;
            }
            if (selectedId && selectedId->get_Length() > 0) {
                gLocalAvatarLookTask = col->GetMultiplayerAvatarsData(selectedId);
            } else if (auto* beatSys = findBeatAvatarSystem(col)) {
                gLocalFallbackLookTask = beatSys->GetMultiplayerAvatarsData();
            }
        }

        if (gLocalAvatarLookTask.isHandleValid() && gLocalAvatarLookTask.ptr()) {
            auto* t = gLocalAvatarLookTask.ptr();
            if (t->get_IsCompleted()) {
                gLocalAvatarLookTask = nullptr;
                xc::protocol::AvatarLook look;
                if (t->get_IsCompletedSuccessfully()) {
                    auto data = t->get_Result();
                    if (data.multiplayerAvatarsData) {
                        int count = data.multiplayerAvatarsData->get_Count();
                        for (int i = 0; i < count; ++i) {
                            appendAvatarEntry(data.multiplayerAvatarsData->get_Item(i), look);
                        }
                    }
                }
                if (!look.entries.empty() && gMpSession) {
                    gMpSession->setAvatarLook(look);
                    gLocalAvatarLookSent = true;
                    MLog.info("Local Beat Saber avatar look sent ({} entry/entries)", look.entries.size());
                } else if (auto* beatSys = findBeatAvatarSystem(col)) {
                    // Fallback directly to BeatAvatarSystem if selectedAvatarSystemTypeId returned empty.
                    gLocalFallbackLookTask = beatSys->GetMultiplayerAvatarsData();
                }
            }
        }

        if (gLocalFallbackLookTask.isHandleValid() && gLocalFallbackLookTask.ptr()) {
            auto* t = gLocalFallbackLookTask.ptr();
            if (t->get_IsCompleted()) {
                gLocalFallbackLookTask = nullptr;
                xc::protocol::AvatarLook look;
                if (t->get_IsCompletedSuccessfully()) {
                    appendAvatarEntry(t->get_Result(), look);
                }
                if (!look.entries.empty() && gMpSession) {
                    gMpSession->setAvatarLook(look);
                    gLocalAvatarLookSent = true;
                    MLog.info("Local BeatAvatar fallback look sent ({} entry)", look.entries.size());
                }
            }
        }
    } catch (const std::exception& e) {
        MLog.warn("tickAvatarSystem exception: {}", e.what());
    } catch (...) {
    }
}

void MultiplayerBridge::cleanupLobbyAvatars() noexcept {
    destroyAvatarMap(gLobbyAvatars);
}

void MultiplayerBridge::tickLobbyAvatarsAndPoses() noexcept {
    try {
        if (!gMpSession || gInGameplay) return;
        auto snap = gMpSession->snapshot();
        if (!snap.inRoom) {
            if (!gLobbyAvatars.empty()) {
                cleanupLobbyAvatars();
            }
            return;
        }

        // Always stream local lobby poses while in room (even if local ShowAvatars is off, so other players still see you!).
        const int64_t nowMs = xc::multiplayer::MultiplayerSession::nowMonoMs();
        const int poseIntervalMs = std::max(25, 1000 / std::max(1, gMpSession->config().poseSendRateHz));
        if ((nowMs - gLastLobbyPoseSendMs) >= poseIntervalMs) {
            gLastLobbyPoseSendMs = nowMs;
            if (auto mainCam = UnityEngine::Camera::get_main()) {
                const bool staleCtrls =
                    !gMenuLeftCtrl.isAlive() || !gMenuRightCtrl.isAlive() ||
                    !gMenuLeftCtrl->get_isActiveAndEnabled() || !gMenuRightCtrl->get_isActiveAndEnabled();
                if (staleCtrls && nowMs >= gNextMenuCtrlLookupMs) {
                    gNextMenuCtrlLookupMs = nowMs + 1000;
                    gMenuLeftCtrl = nullptr;
                    gMenuRightCtrl = nullptr;
                    auto ctrls = UnityEngine::Object::FindObjectsOfType<GlobalNamespace::VRController*>();
                    if (ctrls) {
                        for (int i = 0; i < static_cast<int>(ctrls.size()); ++i) {
                            auto* c = ctrls[i];
                            if (!c || !c->get_isActiveAndEnabled()) continue;
                            if (c->get_node() == UnityEngine::XR::XRNode::LeftHand && !gMenuLeftCtrl.isAlive()) {
                                gMenuLeftCtrl = c;
                            } else if (c->get_node() == UnityEngine::XR::XRNode::RightHand && !gMenuRightCtrl.isAlive()) {
                                gMenuRightCtrl = c;
                            }
                        }
                    }
                }
                xc::protocol::PlayerPose pose;
                auto hp = mainCam->get_transform()->get_position();
                auto hr = mainCam->get_transform()->get_rotation();
                pose.head = {hp.x, hp.y, hp.z, hr.x, hr.y, hr.z, hr.w};
                if (gMenuLeftCtrl.isAlive() && gMenuLeftCtrl->get_isActiveAndEnabled()) {
                    auto lp = gMenuLeftCtrl->get_position();
                    auto lr = gMenuLeftCtrl->get_rotation();
                    pose.leftHand = {lp.x, lp.y, lp.z, lr.x, lr.y, lr.z, lr.w};
                }
                if (gMenuRightCtrl.isAlive() && gMenuRightCtrl->get_isActiveAndEnabled()) {
                    auto rp = gMenuRightCtrl->get_position();
                    auto rr = gMenuRightCtrl->get_rotation();
                    pose.rightHand = {rp.x, rp.y, rp.z, rr.x, rr.y, rr.z, rr.w};
                }
                gMpSession->sendPose(pose);
            }
        }

        if (!gMpSession->config().showAvatars) {
            if (!gLobbyAvatars.empty()) {
                cleanupLobbyAvatars();
            }
            return;
        }

        updateRemoteAvatars(false);
    } catch (...) {
    }
}

void MultiplayerBridge::onRoomStateChanged() noexcept {
    if (!gMpSession) return;
    auto snap = gMpSession->snapshot();

    if (snap.inRoom) {
        gPendingDisconnectTitle.clear();
        gPendingDisconnectMessage.clear();
        gLastCapturedDisconnectSig.clear();
        ui::XcErrorPresenter::resetCooldowns();
        if (!gUiNotice.empty() &&
            (gUiNotice.rfind("Creating", 0) == 0 || gUiNotice.rfind("Joining", 0) == 0 || gUiNotice.rfind("Searching", 0) == 0)) {
            gUiNotice.clear();
        }
    } else {
        gShowResultsPending = false;
        gLastPlayedLevel.reset();
        if (!snap.lastDisconnectTitle.empty()) {
            std::string sig = snap.lastDisconnectTitle + "|" + snap.lastError;
            if (sig != gLastCapturedDisconnectSig) {
                gLastCapturedDisconnectSig = sig;
                gPendingDisconnectTitle = snap.lastDisconnectTitle;
                gPendingDisconnectMessage = snap.lastError;

                // Map to structured XC error modal through anti-spam gate (1:1 PC parity)
                xc::core::XcErrorNotice notice;
                std::string tLower = snap.lastDisconnectTitle;
                std::transform(tLower.begin(), tLower.end(), tLower.begin(),
                               [](unsigned char c) { return static_cast<char>(std::tolower(c)); });
                if (tLower.find("kick") != std::string::npos) {
                    notice = xc::core::XcErrorCatalog::fromServerError(xc::protocol::ErrorCode::Kicked, snap.lastError);
                } else if (tLower.find("ban") != std::string::npos) {
                    notice = xc::core::XcErrorCatalog::fromServerError(xc::protocol::ErrorCode::Banned, snap.lastError);
                } else if (tLower.find("replace") != std::string::npos) {
                    notice = xc::core::XcErrorCatalog::fromServerError(xc::protocol::ErrorCode::Replaced, snap.lastError);
                } else if (tLower.find("timeout") != std::string::npos || tLower.find("timed out") != std::string::npos) {
                    notice = xc::core::XcErrorCatalog::fromServerError(xc::protocol::ErrorCode::Timeout, snap.lastError);
                } else if (tLower.find("not found") != std::string::npos) {
                    notice = xc::core::XcErrorCatalog::fromServerError(xc::protocol::ErrorCode::RoomNotFound, snap.lastError);
                } else if (tLower.find("full") != std::string::npos) {
                    notice = xc::core::XcErrorCatalog::fromServerError(xc::protocol::ErrorCode::RoomFull, snap.lastError);
                } else if (tLower.find("mod") != std::string::npos || tLower.find("rule") != std::string::npos) {
                    notice = xc::core::XcErrorCatalog::fromServerError(xc::protocol::ErrorCode::ForbiddenMods, snap.lastError);
                } else {
                    notice = xc::core::XcErrorCatalog::connectionLost(snap.lastError, false);
                    if (!snap.lastDisconnectTitle.empty()) {
                        notice.title = snap.lastDisconnectTitle;
                    }
                }
                ui::XcErrorPresenter::report(notice);
            }
        }
    }

    auto exitGameplayToMenu = [&]() {
        if (gForcedExitDispatched) return;
        const bool inTransition = gGameScenesManager.isAlive() && gGameScenesManager->get_isInTransition();
        const int64_t nowExitMs = xc::multiplayer::MultiplayerSession::nowMonoMs();
        const bool sceneReady = gGameplaySceneLoaded && !inTransition &&
            (gSongHeld || gSongStarted || (gSceneLoadedMonoMs > 0 && (nowExitMs - gSceneLoadedMonoMs) >= 1500));
        if (!sceneReady) {
            // Defer ReturnToMenu until Beat Saber finishes its scene transition and StartSong/Start() runs.
            gPendingForcedExit = true;
            MLog.info("Gameplay scene still initializing (loaded={}, inTransition={}, held={}) -> deferring forced return to lobby",
                      gGameplaySceneLoaded, inTransition, gSongHeld);
            return;
        }
        gPendingForcedExit = false;
        gForcedReturnToLobby = true;
        gForcedExitDispatched = true;
        detachGameplayDelegatesBeforeSceneUnload();
        bool usedReturnCtrl = false;
        if (gReturnToMenu.isAlive()) {
            try {
                gReturnToMenu->ReturnToMenu();
                usedReturnCtrl = true;
            } catch (...) {
            }
        }
        if (!usedReturnCtrl) {
            cleanupGameplayObjects();
            gInGameplay = false;
            gIsSpectating = false;
            gSpectateTargetId = 0;
            gSpectateParticipants.clear();
            gWaitingForStart = false;
            gSongHeld = false;
            gSongStarted = false;
            if (auto* mainFlow = BSML::Helpers::GetMainFlowCoordinator()) {
                if (mainFlow->_menuTransitionsHelper) {
#ifdef XC_BS_1_45_3
                    mainFlow->_menuTransitionsHelper->TryStopStandardLevel();
#else
                    mainFlow->_menuTransitionsHelper->StopStandardLevel();
#endif
                }
            }
        }
    };

    // If Host stopped the round while we are still playing, cleanly exit back to lobby!
    if (gInGameplay && snap.inRoom && snap.phase == xc::protocol::RoomPhase::Lobby) {
        MLog.info("Room returned to Lobby during gameplay -> returning cleanly to lobby");
        exitGameplayToMenu();
    } else if (gInGameplay && gIsSpectating && snap.inRoom && snap.phase == xc::protocol::RoomPhase::Playing) {
        // Keep spectate participants list synced with live players and auto-switch if watched target left!
        std::vector<int32_t> liveTargets;
        if (!snap.currentParticipants.empty()) {
            for (int32_t id : snap.currentParticipants) {
                if (id != snap.localPlayerId && snap.findPlayer(id) != nullptr) {
                    liveTargets.push_back(id);
                }
            }
        }
        gSpectateParticipants = std::move(liveTargets);
        if (std::find(gSpectateParticipants.begin(), gSpectateParticipants.end(), gSpectateTargetId) == gSpectateParticipants.end()) {
            if (!gSpectateParticipants.empty()) {
                gSpectateTargetId = gSpectateParticipants.front();
                gSpectateClockBiasSec = 0.0f;
                gSpectateClockBiasHasSample = false;
                gLastCalibratedNoteTimeSec = -9999.0f;
                gPendingReplayNotes.clear();
                gSeenSpawnedNotes.clear();
                MLog.info("Spectate target left room -> auto-switched to {} ({})",
                          gSpectateTargetId, spectateTargetName());
                refreshSpectatorControls();
            } else {
                gSpectateTargetId = 0;
                gSpectateClockBiasSec = 0.0f;
                gSpectateClockBiasHasSample = false;
                gLastCalibratedNoteTimeSec = -9999.0f;
                gPendingReplayNotes.clear();
                gSeenSpawnedNotes.clear();
                refreshSpectatorControls();
            }
        }
    } else if (gInGameplay && (!snap.inRoom || snap.connectionState == xc::multiplayer::ConnectionState::Disconnected)) {
        if (!snap.lastDisconnectTitle.empty()) {
            // Kicked, banned, or timed out while playing -> cleanly return to menu so notice modal shows!
            MLog.warn("Disconnected during gameplay ({}) -> returning cleanly to menu", snap.lastDisconnectTitle);
            exitGameplayToMenu();
        } else if (gWaitingForStart && gSongHeld && !gSongStarted && gGameSongController.isAlive()) {
            // Never leave the player frozen at the start gate if disconnected mid-load.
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
        if (gDownloadActive || !gPendingMapShareHash.empty()) {
            cancelActiveDownload();
        }
        resetAvailabilityTracking();
        return;
    }

    const std::string& levelId = snap.selection->level.levelId;
    if (levelId.empty()) return;
    const std::string selKey = snap.selectionKey();
    if (!gPendingMapShareHash.empty() && gPendingMapShareHash != extractCustomHash(levelId)) {
        cancelActiveDownload();
    }

    auto reportAvail = [&](xc::protocol::MapAvailability avail) {
        if (selKey == gLastReportedSelectionKey && gLastReportedAvail == avail) {
            return;
        }
        if (avail == xc::protocol::MapAvailability::Ready) {
            clearRateLimitNoticeIfPresent();
        }
        MLog.info("Map {} selection #{} status={} stage={}", levelId, snap.selectionRevision,
                  static_cast<int>(avail), static_cast<int>(snap.startStage));
        gLastCheckedSelectionKey = selKey;
        gLastReportedSelectionKey = selKey;
        gLastReportedAvail = avail;
        gMpSession->setMapAvailability(avail);
    };

    // 1. Check host-declared required SongCore capabilities FIRST (e.g. Chroma / Noodle Extensions / Mapping Extensions).
    if (!snap.selection->requiredCapabilities.empty() &&
        !missingCapabilities(snap.selection->requiredCapabilities).empty()) {
        if (gDownloadActive || !gPendingMapShareHash.empty()) {
            cancelActiveDownload();
        }
        reportAvail(xc::protocol::MapAvailability::MissingMods);
        return;
    }

    // 2. Check local level + exact (characteristic, difficulty) + local map requirements + DLC entitlement!
    auto* existing = findBeatmapLevel(levelId);
    if (existing != nullptr) {
        // Wait for our own SongCore refresh to finish before checking difficulties.
        if (gDownloadActive && gActiveDownloadLevelId == levelId && !gActiveDownloadCancel) {
            reportAvail(xc::protocol::MapAvailability::Downloading);
            return;
        }
        // The level may have arrived through a different downloader during MapShare.
        if (gDownloadActive || !gPendingMapShareHash.empty()) {
            cancelActiveDownload();
        }
#ifdef XC_BS_1_45_3
        const bool hasDiff =
            existing->GetDifficultyBeatmapData(
                GlobalNamespace::GameplayType::BeatSaber,
                xc::quest::ui::findBeatmapCharacteristicEnum(
                    snap.selection->level.characteristic.empty() ? "Standard" : snap.selection->level.characteristic),
                toBeatmapDifficulty(snap.selection->level.difficulty)) != nullptr;
#else
        auto* charSO = xc::quest::ui::findBeatmapCharacteristic(
            snap.selection->level.characteristic.empty() ? "Standard" : snap.selection->level.characteristic);
        const bool hasDiff =
            charSO != nullptr &&
            existing->GetDifficultyBeatmapData(charSO, toBeatmapDifficulty(snap.selection->level.difficulty)) != nullptr;
#endif
        if (!hasDiff) {
            reportAvail(xc::protocol::MapAvailability::Unavailable);
            return;
        }

        // Check local custom map's own _requirements even if host didn't send requiredCapabilities.
        auto localReqs = requiredCapabilities(
            levelId, snap.selection->level.characteristic, snap.selection->level.difficulty);
        if (!localReqs.empty() && !missingCapabilities(localReqs).empty()) {
            reportAvail(xc::protocol::MapAvailability::MissingMods);
            return;
        }

        // For non-custom (OST/DLC) maps, verify ownership via BeatmapLevelsModel.entitlements
        // (matching PC LevelCatalog.cs: returns Owned for built-in OST/Extras packs AND checks DLC ownership;
        // AdditionalContentModel alone only knows paid DLC packs and rejects built-in OST songs like 100Bills!).
        const bool isCustom = !extractCustomHash(levelId).empty();
        if (!isCustom) {
            if (selKey == gLastCheckedSelectionKey &&
                (gLastReportedAvail == xc::protocol::MapAvailability::Ready ||
                 gLastReportedAvail == xc::protocol::MapAvailability::Unavailable)) {
                return;
            }
            GlobalNamespace::IEntitlementModel* entModel = nullptr;
            try {
                if (auto* mainFlow = BSML::Helpers::GetMainFlowCoordinator()) {
                    if (auto* blm = mainFlow->_beatmapLevelsModel) {
                        entModel = blm->get_entitlements();
                    }
                }
            } catch (...) {
            }
            if (entModel && existing->levelID) {
                try {
                    auto* task = entModel->GetLevelEntitlementStatusAsync(
                        existing->levelID, System::Threading::CancellationToken::get_None());
                    if (task) {
                        gLastCheckedSelectionKey = selKey;
                        const uint64_t entGen = ++gEntitlementCheckGen;
                        auto safeTask = std::make_shared<
                            SafePtr<System::Threading::Tasks::Task_1<GlobalNamespace::EntitlementStatus>>>(task);
                        std::string expectKey = selKey;
                        std::string expectLid = levelId;
                        BSML::MainThreadScheduler::ScheduleUntil(
                            [entGen, safeTask]() -> bool {
                                if (entGen != gEntitlementCheckGen) return true;
                                if (!safeTask || !safeTask->isHandleValid() || !safeTask->ptr()) return true;
                                return safeTask->ptr()->get_IsCompleted();
                            },
                            [entGen, safeTask, expectKey, expectLid]() {
                                if (entGen != gEntitlementCheckGen || !gMpSession) return;
                                auto curSnap = gMpSession->snapshot();
                                if (!curSnap.inRoom || curSnap.selectionKey() != expectKey) return;
                                bool owned = true;
                                int rawStatus = -1;
                                try {
                                    if (safeTask && safeTask->isHandleValid() && safeTask->ptr() &&
                                        safeTask->ptr()->get_IsCompletedSuccessfully()) {
                                        auto status = safeTask->ptr()->get_Result();
                                        rawStatus = static_cast<int>(status);
                                        owned = (status == GlobalNamespace::EntitlementStatus::Owned);
                                    }
                                } catch (...) {
                                }
                                auto avail = owned ? xc::protocol::MapAvailability::Ready
                                                   : xc::protocol::MapAvailability::Unavailable;
                                MLog.info("Map {} entitlement status={} -> avail={}", expectLid, rawStatus,
                                          static_cast<int>(avail));
                                gLastCheckedSelectionKey = expectKey;
                                gLastReportedSelectionKey = expectKey;
                                gLastReportedAvail = avail;
                                gMpSession->setMapAvailability(avail);
                                MultiplayerBridge::instance().notifyUiChanged();
                            });
                        return;
                    }
                } catch (...) {
                }
            }
        }

        reportAvail(xc::protocol::MapAvailability::Ready);
        return;
    }

    // Do not retry a failed download in a loop for the exact same selection.
    if (selKey == gLastReportedSelectionKey &&
        gLastReportedAvail == xc::protocol::MapAvailability::Unavailable) {
        return;
    }

    // While awaiting an upload, ping and player events must not restart BeatSaver.
    if (!gPendingMapShareHash.empty()) {
        reportAvail(xc::protocol::MapAvailability::Downloading);
        return;
    }

    // Already downloading this exact map (even if host tweaked difficulty/modifiers).
    if (gDownloadActive && gActiveDownloadLevelId == levelId) {
        if (selKey != gLastReportedSelectionKey) {
            gLastCheckedSelectionKey = selKey;
            gLastReportedSelectionKey = selKey;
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
        gLastReportedAvail = xc::protocol::MapAvailability::Unavailable;
        gMpSession->setMapAvailability(xc::protocol::MapAvailability::Unavailable);
        return;
    }

    // Fetch ONLY lightweight BeatSaver metadata + cover JPEG (~20-40 KB, RAM-only) while browsing
    // so the player immediately sees real cover art, duration & BPM with ZERO disk I/O or SongCore refresh!
    requestBeatSaverPreview(hash);

    // Defer the full map ZIP download + SongCore refresh until the Host starts the round
    // (WaitingForMaps) OR when joining a round already Loading/Playing (for Watch / Jump-In),
    // matching PC MapAvailabilityReporter 1:1!
    if (snap.shouldDownloadNow()) {
        startDownloadForSelection(selKey, levelId, hash);
        return;
    }

    if (selKey == gLastReportedSelectionKey &&
        gLastReportedAvail == xc::protocol::MapAvailability::NeedsDownload) {
        return;
    }
    gLastReportedSelectionKey = selKey;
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
#ifdef XC_BS_1_45_3
                            if (UnityEngine::ImageConversion::LoadImage(tex, arr)) {
#else
                            if (UnityEngine::ImageConversion::LoadImage(tex, arr, true)) {
#endif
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
                                                  std::string hash, bool sharedOnly) noexcept {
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

    std::thread([myGen, sharedOnly, levelId = std::move(levelId), hash = std::move(hash),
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
            std::filesystem::create_directories(customRoot);
            if (!sharedOnly && (!bsInfo.has_value() || bsInfo->downloadUrl.empty())) {
                auto fetched = rest.getBeatSaverMapByHash(hash);
                if (fetched) {
                    bsInfo = std::move(fetched.value);
                } else {
                    MLog.warn("BeatSaver metadata {} failed: HTTP {} {}", hash, fetched.httpStatus, fetched.error);
                }
            }
            if (!sharedOnly && bsInfo.has_value() && !bsInfo->downloadUrl.empty()) {
                auto dl = rest.downloadBeatSaverZip(bsInfo->downloadUrl, tmpZip, onProgress, cancelFlag.get());
                if (!dl && !cancelFlag->load()) MLog.warn("BeatSaver download {} failed: HTTP {} {}", hash, dl.httpStatus, dl.error);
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
            }
            // If BeatSaver had no entry OR download/extract failed, cleanly fall back to XC server MapShare!
            if (!downloaded && !cancelFlag->load(std::memory_order_acquire)) {
                std::error_code rmEc;
                std::filesystem::remove(tmpZip, rmEc);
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
                    // A failed download after the upload acknowledgement is final for this attempt.
                    tryMapShare = !sharedOnly;
                    if (!cancelFlag->load()) MLog.warn("Map share download {} failed: HTTP {} {}", hash, shared.httpStatus, shared.error);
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
            if (!snap.inRoom || !snap.selection || snap.selection->level.levelId != levelId) {
                finishDownloadState();
                return;
            }

            if (downloaded) {
                // Keep gDownloadActive=true and gActiveDownloadLevelId set until SongCore finishes
                // indexing so periodic room updates (pings, peer state) do NOT trigger a duplicate download!
                MLog.info("Map {} downloaded & extracted to '{}' -> refreshing SongCore", hash, destDir);
                gMpSession->sendMapProgress(99);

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

                        const std::string curKey = curSnap.selectionKey();
                        auto* loaded = findBeatmapLevel(levelId);
                        if (loaded != nullptr) {
                            auto localReqs = MultiplayerBridge::instance().requiredCapabilities(
                                levelId, curSnap.selection->level.characteristic, curSnap.selection->level.difficulty);
                            const bool missingLocalMods =
                                !localReqs.empty() &&
                                !MultiplayerBridge::instance().missingCapabilities(localReqs).empty();
#ifdef XC_BS_1_45_3
                            const bool hasDiff =
                                loaded->GetDifficultyBeatmapData(
                                    GlobalNamespace::GameplayType::BeatSaber,
                                    xc::quest::ui::findBeatmapCharacteristicEnum(
                                        curSnap.selection->level.characteristic.empty()
                                            ? "Standard"
                                            : curSnap.selection->level.characteristic),
                                    toBeatmapDifficulty(curSnap.selection->level.difficulty)) != nullptr;
#else
                            auto* charSO = xc::quest::ui::findBeatmapCharacteristic(
                                curSnap.selection->level.characteristic.empty()
                                    ? "Standard"
                                    : curSnap.selection->level.characteristic);
                            const bool hasDiff =
                                charSO != nullptr &&
                                loaded->GetDifficultyBeatmapData(
                                    charSO, toBeatmapDifficulty(curSnap.selection->level.difficulty)) != nullptr;
#endif
                            if (missingLocalMods) {
                                MLog.warn("Map {} loaded in SongCore but missing required capabilities -> reporting MissingMods", hash);
                                gLastCheckedSelectionKey = curKey;
                                gLastReportedSelectionKey = curKey;
                                gLastReportedAvail = xc::protocol::MapAvailability::MissingMods;
                                gMpSession->setMapAvailability(xc::protocol::MapAvailability::MissingMods);
                            } else if (!hasDiff) {
                                MLog.warn("Map {} loaded in SongCore but missing requested difficulty -> reporting Unavailable", hash);
                                gLastCheckedSelectionKey = curKey;
                                gLastReportedSelectionKey = curKey;
                                gLastReportedAvail = xc::protocol::MapAvailability::Unavailable;
                                gMpSession->setMapAvailability(xc::protocol::MapAvailability::Unavailable);
                            } else {
                                std::string loadedId = loaded->levelID ? static_cast<std::string>(loaded->levelID) : "";
                                MLog.info("Map {} ready in SongCore after {} ms (levelID='{}') -> reporting Ready",
                                          hash, elapsed, loadedId);
                                clearRateLimitNoticeIfPresent();
                                gLastCheckedSelectionKey = curKey;
                                gLastReportedSelectionKey = curKey;
                                gLastReportedAvail = xc::protocol::MapAvailability::Ready;
                                gMpSession->sendMapProgress(100);
                                gMpSession->setMapAvailability(xc::protocol::MapAvailability::Ready);
                            }
                        } else {
                            MLog.warn("Map {} still missing from SongCore after {} ms refresh -> reporting Unavailable",
                                      hash, elapsed);
                            gLastCheckedSelectionKey = curKey;
                            gLastReportedSelectionKey = curKey;
                            gLastReportedAvail = xc::protocol::MapAvailability::Unavailable;
                            gMpSession->setMapAvailability(xc::protocol::MapAvailability::Unavailable);
                        }
                        MultiplayerBridge::instance().notifyUiChanged();
                    });
            } else if (tryMapShare) {
                finishDownloadState();
                MLog.info("BeatSaver miss for {} -> requesting server MapShare", hash);
                gPendingMapShareHash = hash;
                gShareDeadlineMs = xc::multiplayer::MultiplayerSession::nowMonoMs() + 65000;
                if (!gMpSession->requestMapShare(hash)) {
                    gPendingMapShareHash.clear();
                    gLastReportedAvail = xc::protocol::MapAvailability::Unavailable;
                    gMpSession->setMapAvailability(gLastReportedAvail);
                }
            } else {
                finishDownloadState();
                if (snap.selection->level.levelId == levelId) {
                    const std::string curKey = snap.selectionKey();
                    gLastCheckedSelectionKey = curKey;
                    gLastReportedSelectionKey = curKey;
                    gLastReportedAvail = xc::protocol::MapAvailability::Unavailable;
                    gMpSession->setMapAvailability(xc::protocol::MapAvailability::Unavailable);
                }
                MultiplayerBridge::instance().notifyUiChanged();
            }
        });
    }).detach();
}

void MultiplayerBridge::preloadCountdownAssets() noexcept {
    QuestLobbyAudio::instance().ensureCountdownAudioLoading();
    if (gCountdownPrefabRequested) return;
    gCountdownPrefabRequested = true;
    try {
        ensureSynthCountdownClips();
        Il2CppString* keyStr = toIl2CppString(StringW("Assets/Prefabs/Effects/MultiplayerIntroCountdown.prefab"));
        auto* keyObj = reinterpret_cast<System::Object*>(keyStr);
        gCountdownPrefabHandle =
            UnityEngine::AddressableAssets::Addressables::LoadAssetAsync<UnityEngine::GameObject*>(keyObj);
        gCountdownPrefabHandleOpRoot = reinterpret_cast<System::Object*>(gCountdownPrefabHandle.m_InternalOp);
        gCountdownPrefabHandleLocRoot = toIl2CppString(gCountdownPrefabHandle.m_LocationName);
        gCountdownPrefabHandleActive = true;
        gCountdownPrefabHandleValid = true;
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

namespace {

/// Pose of the live ranking panel for the player's "Scoreboard" settings (preset + relative offsets + tilt + scale).
xc::multiplayer::LiveRankingPose liveRankingPanelPose() noexcept {
    if (gMpSession) {
        return xc::multiplayer::resolveLiveRankingPose(gMpSession->config());
    }
    return xc::multiplayer::liveRankingPose(xc::multiplayer::LiveRankingPosition::FarLeft);
}

}  // namespace

void MultiplayerBridge::createLiveScoreboard() noexcept {
    try {
        if (gLiveHudRoot.isAlive()) return;
        // A Qounters++ counter already shows the ranking in this level.
        if (gQountersShowsRanking) return;
        if (gMpSession && gMpSession->config().liveRankingPosition == xc::multiplayer::LiveRankingPosition::Off) {
            return;
        }
        // Same size, styling, preset + relative offsets, tilt, scale, and alignment as LiveScoreboard.cs on PC.
        const auto pose = liveRankingPanelPose();
        auto* screen = BSML::FloatingScreen::CreateFloatingScreen(
            UnityEngine::Vector2(58.0f, 46.0f),
            false,
            UnityEngine::Vector3(pose.xM, pose.yM, pose.zM),
            UnityEngine::Quaternion::Euler(pose.pitchDeg, pose.yawDeg, 0.0f),
            0.0f,
            false);
        if (!screen) return;
        screen->get_gameObject()->set_name("XC_LiveScoreboard");
        const float s = 0.02f * pose.scale;
        screen->get_transform()->set_localScale(UnityEngine::Vector3(s, s, s));

        auto* txt = BSML::Lite::CreateText(
            screen->get_transform(),
            "<color=#00E5FF>XC</color> Live\n",
            TMPro::FontStyles::Normal,
            3.8f,
            UnityEngine::Vector2(0.0f, 0.0f),
            UnityEngine::Vector2(58.0f, 46.0f));
        if (txt) {
            txt->set_alignment(pose.centered ? TMPro::TextAlignmentOptions::Top : TMPro::TextAlignmentOptions::TopLeft);
            txt->set_enableWordWrapping(false);
            txt->set_overflowMode(TMPro::TextOverflowModes::Ellipsis);
            gLiveHudText = txt;
        }
        gLiveHudRoot = screen->get_gameObject();
        updateLiveLeaderboardHud();
    } catch (const std::exception& e) {
        MLog.warn("createLiveScoreboard exception: {}", e.what());
    } catch (...) {
    }
}

void MultiplayerBridge::ensureSpectatorRigAttached() noexcept {
    try {
        if (!gIsSpectating || !gGameplaySceneLoaded || gSpectatorRig.isAlive()) return;
        UnityEngine::Transform* origin = nullptr;
        if (gPlayerTransforms.isAlive()) {
            origin = xc::quest::ui::safePtr(gPlayerTransforms->_originTransform);
        }
        if (!origin) {
            if (auto mainCam = UnityEngine::Camera::get_main()) {
                origin = mainCam->get_transform()->get_parent().ptr();
            }
        }
        if (!origin) return;

        auto* origParent = origin->get_parent().ptr();
        auto* rig = UnityEngine::GameObject::New_ctor("XC_SpectatorRig");
        if (!rig) return;
        rig->get_transform()->SetParent(origParent, false);
        rig->get_transform()->set_localPosition(UnityEngine::Vector3(0.0f, 0.0f, 0.0f));
        rig->get_transform()->set_localRotation(UnityEngine::Quaternion::get_identity());
        origin->SetParent(rig->get_transform(), false);

        gSpectatorRig = rig;
        gSpectatorOrigin = origin;
        gSpectatorOrigOriginParent = origParent;
        gSpectatorRigAppliedView = -1;

        if (gSpectateHudRoot.isAlive()) {
            gSpectateHudRoot->get_transform()->SetParent(rig->get_transform(), false);
            gSpectateHudRoot->get_transform()->set_localPosition(UnityEngine::Vector3(0.0f, 0.55f, 1.75f));
            gSpectateHudRoot->get_transform()->set_localRotation(UnityEngine::Quaternion::Euler(42.0f, 0.0f, 0.0f));
        }
        if (gLiveHudRoot.isAlive()) {
            gLiveHudRoot->get_transform()->SetParent(rig->get_transform(), false);
            const auto pose = liveRankingPanelPose();
            gLiveHudRoot->get_transform()->set_localPosition(UnityEngine::Vector3(pose.xM, pose.yM, pose.zM));
            gLiveHudRoot->get_transform()->set_localRotation(
                UnityEngine::Quaternion::Euler(pose.pitchDeg, pose.yawDeg, 0.0f));
        }
        applySpectatorRigView();
        MLog.info("Spectator camera rig attached to Origin");
    } catch (const std::exception& e) {
        MLog.warn("ensureSpectatorRigAttached exception: {}", e.what());
    } catch (...) {
    }
}

void MultiplayerBridge::applySpectatorRigView() noexcept {
    try {
        if (!gIsSpectating || !gSpectatorRig.isAlive() || !gMpSession) return;
        const auto view = gMpSession->config().spectateView;
        if (gSpectatorRigAppliedView == static_cast<int>(view)) return;
        gSpectatorRigAppliedView = static_cast<int>(view);
        UnityEngine::Vector3 pos(0.0f, 0.0f, 0.0f);
        float yaw = 0.0f;
        computeSpectateRigPose(view, pos, yaw);
        gSpectatorRig->get_transform()->set_localPosition(pos);
        gSpectatorRig->get_transform()->set_localRotation(UnityEngine::Quaternion::Euler(0.0f, yaw, 0.0f));
    } catch (...) {
    }
}

void MultiplayerBridge::ensureSpectatorPointersEnabled() noexcept {
    try {
        if (!gIsSpectating || !gGameplaySceneLoaded) return;
        // Do not fight Beat Saber's pause menu while paused.
        if (gPauseController.isAlive() &&
            gPauseController->_paused != GlobalNamespace::PauseController_PauseState::Playing) {
            return;
        }

        if (!gSpectatePointersSearched) {
            bool hasGameplayScene = false;
            int32_t gameplaySceneHandle = -1;
            auto sceneHandleToInt = [](UnityEngine::SceneManagement::Scene sc) -> int32_t {
#ifdef XC_BS_1_45_3
                return UnityEngine::SceneManagement::SceneHandle::op_Implicit_int32_t(sc.get_handle());
#else
                return sc.get_handle();
#endif
            };
            if (gAudioSync.isAlive() && gAudioSync->get_gameObject()) {
                auto sc = gAudioSync->get_gameObject()->get_scene();
                if (sc.IsValid()) {
                    hasGameplayScene = true;
                    gameplaySceneHandle = sceneHandleToInt(sc);
                }
            }
            if (!hasGameplayScene) {
                // Wait until gAudioSync is resolved so we NEVER fall back onto MainMenu's VRInputModule/VRPointer!
                return;
            }
            auto inGameplayScene = [gameplaySceneHandle, sceneHandleToInt](UnityEngine::Component* comp) -> bool {
                if (!comp || !comp->get_gameObject()) return false;
                auto sc = comp->get_gameObject()->get_scene();
                return sc.IsValid() && sceneHandleToInt(sc) == gameplaySceneHandle;
            };

            gSpectatePointersSearched = true;
            if (!gSpectateVrInputModule.isAlive()) {
                if (auto allMods = UnityEngine::Resources::FindObjectsOfTypeAll<VRUIControls::VRInputModule*>()) {
                    VRUIControls::VRInputModule* bestMod = nullptr;
                    for (int i = 0; i < static_cast<int>(allMods.size()); ++i) {
                        auto* m = allMods[i];
                        if (!m || !inGameplayScene(m)) continue;
                        auto* ptr = xc::quest::ui::safePtr(m->_vrPointer);
                        const bool hasActiveCtrls =
                            ptr && inGameplayScene(ptr) &&
                            ((xc::quest::ui::safePtr(ptr->_leftVRController) &&
                              ptr->_leftVRController->get_gameObject()->get_activeInHierarchy()) ||
                             (xc::quest::ui::safePtr(ptr->_rightVRController) &&
                              ptr->_rightVRController->get_gameObject()->get_activeInHierarchy()));
                        if (hasActiveCtrls) {
                            bestMod = m;
                            break;
                        }
                        if (!bestMod || m->get_gameObject()->get_activeInHierarchy()) {
                            bestMod = m;
                        }
                    }
                    if (bestMod) {
                        gSpectateVrInputModule = bestMod;
                        if (!gSpectateVrPointer.isAlive()) {
                            if (auto* p = xc::quest::ui::safePtr(bestMod->_vrPointer)) {
                                if (inGameplayScene(p)) {
                                    gSpectateVrPointer = p;
                                    gSpectatePointerVerifiedGameplay = true;
                                }
                            }
                        }
                    }
                }
            }

            if (!gSpectateVrPointer.isAlive()) {
                if (auto allPtrs = UnityEngine::Resources::FindObjectsOfTypeAll<VRUIControls::VRPointer*>()) {
                    VRUIControls::VRPointer* bestPtr = nullptr;
                    for (int i = 0; i < static_cast<int>(allPtrs.size()); ++i) {
                        auto* p = allPtrs[i];
                        if (!p || !inGameplayScene(p)) continue;
                        const bool hasActiveCtrls =
                            (xc::quest::ui::safePtr(p->_leftVRController) &&
                             p->_leftVRController->get_gameObject()->get_activeInHierarchy()) ||
                            (xc::quest::ui::safePtr(p->_rightVRController) &&
                             p->_rightVRController->get_gameObject()->get_activeInHierarchy());
                        if (hasActiveCtrls) {
                            bestPtr = p;
                            break;
                        }
                        if (!bestPtr || p->get_gameObject()->get_activeInHierarchy()) {
                            bestPtr = p;
                        }
                    }
                    if (bestPtr) {
                        gSpectateVrPointer = bestPtr;
                        gSpectatePointerVerifiedGameplay = true;
                    }
                }
            }

            if (!gSpectateEventSystem.isAlive()) {
                if (gSpectateVrPointer.isAlive() && xc::quest::ui::safePtr(gSpectateVrPointer->_eventSystem) &&
                    inGameplayScene(gSpectateVrPointer->_eventSystem.ptr())) {
                    gSpectateEventSystem = gSpectateVrPointer->_eventSystem.ptr();
                } else if (gSpectateVrInputModule.isAlive()) {
                    if (auto* es = gSpectateVrInputModule->GetComponent<UnityEngine::EventSystems::EventSystem*>()) {
                        if (inGameplayScene(es)) {
                            gSpectateEventSystem = es;
                        }
                    }
                }
                if (!gSpectateEventSystem.isAlive()) {
                    if (auto allEs = UnityEngine::Resources::FindObjectsOfTypeAll<UnityEngine::EventSystems::EventSystem*>()) {
                        for (int i = 0; i < static_cast<int>(allEs.size()); ++i) {
                            if (allEs[i] && inGameplayScene(allEs[i])) {
                                gSpectateEventSystem = allEs[i];
                                if (allEs[i]->get_gameObject()->get_activeInHierarchy()) break;
                            }
                        }
                    }
                }
            }

            MLog.info("Spectator VR pointers lookup (gameplay scene): es={}, inputMod={}, vrPtr={}",
                      gSpectateEventSystem.isAlive(), gSpectateVrInputModule.isAlive(), gSpectateVrPointer.isAlive());
        }

        if (!gSpectateInitialSaved &&
            (gSpectateEventSystem.isAlive() || gSpectateVrInputModule.isAlive() || gSpectateVrPointer.isAlive())) {
            gSpectateInitialSaved = true;
            if (gSpectateEventSystem.isAlive()) {
                gSpectateEsOrigActive = gSpectateEventSystem->get_gameObject()->get_activeSelf();
                gSpectateEsOrigEnabled = gSpectateEventSystem->get_enabled();
            }
            if (gSpectateVrInputModule.isAlive()) {
                gSpectateModOrigActive = gSpectateVrInputModule->get_gameObject()->get_activeSelf();
                gSpectateModOrigEnabled = gSpectateVrInputModule->get_enabled();
            }
            if (gSpectateVrPointer.isAlive()) {
                gSpectatePtrOrigActive = gSpectateVrPointer->get_gameObject()->get_activeSelf();
                gSpectatePtrOrigEnabled = gSpectateVrPointer->get_enabled();
                if (auto* lc = xc::quest::ui::safePtr(gSpectateVrPointer->_leftVRController)) {
                    gSpectateLeftCtrlOrigActive = lc->get_gameObject()->get_activeSelf();
                    gSpectateLeftCtrlOrigEnabled = lc->get_enabled();
                }
                if (auto* rc = xc::quest::ui::safePtr(gSpectateVrPointer->_rightVRController)) {
                    gSpectateRightCtrlOrigActive = rc->get_gameObject()->get_activeSelf();
                    gSpectateRightCtrlOrigEnabled = rc->get_enabled();
                }
            }
        }

        if (gSpectateEventSystem.isAlive()) {
            if (!gSpectateEventSystem->get_gameObject()->get_activeSelf()) {
                gSpectateEventSystem->get_gameObject()->SetActive(true);
            }
            if (!gSpectateEventSystem->get_enabled()) {
                gSpectateEventSystem->set_enabled(true);
            }
        }
        // EventSystem, VRInputModule and VRPointer share one object inside the pause menu, whose root is
        // inactive unless the game is paused. Inactive in hierarchy, the EventSystem never updates: the
        // lasers show, but nothing is hovered or clicked. Lift it to the scene root while spectating; its
        // position does not matter. Activating it also runs VRPointer.Awake, which creates the lasers.
        if (gSpectateEventSystem.isAlive() && !gSpectateEsDetached &&
            !gSpectateEventSystem->get_gameObject()->get_activeInHierarchy()) {
            auto* esTransform = gSpectateEventSystem->get_transform().ptr();
            gSpectateEsOrigParent = xc::quest::ui::safePtr(esTransform->get_parent());
            esTransform->SetParent(nullptr, false);
            gSpectateEsDetached = true;
            MLog.info("Spectator EventSystem lifted out of the inactive pause menu (activeInHierarchy={})",
                      gSpectateEventSystem->get_gameObject()->get_activeInHierarchy());
        }
        if (gSpectateVrInputModule.isAlive()) {
            if (!gSpectateVrInputModule->get_gameObject()->get_activeSelf()) {
                gSpectateVrInputModule->get_gameObject()->SetActive(true);
            }
            if (!gSpectateVrInputModule->get_enabled()) {
                gSpectateVrInputModule->set_enabled(true);
            }
        }
        if (gSpectateVrPointer.isAlive()) {
            auto* ptr = gSpectateVrPointer.ptr();
            if (!ptr->get_gameObject()->get_activeSelf()) {
                ptr->get_gameObject()->SetActive(true);
            }
            if (!ptr->get_enabled()) {
                ptr->set_enabled(true);
            }

            auto* leftCtrl = xc::quest::ui::safePtr(ptr->_leftVRController);
            auto* rightCtrl = xc::quest::ui::safePtr(ptr->_rightVRController);

            // Locate MenuControllers (shared parent of left/right VR controllers or PauseMenuManager's MenuControllers),
            // reparent it under gSpectatorOrigin (inside XC_SpectatorRig, preserving VRCenterAdjust room offset!),
            // and keep MenuControllers + both VR controllers active every tick (survives Pause close!).
            if (!gSpectateMenuControllers.isAlive()) {
                UnityEngine::Transform* leftTr = leftCtrl ? leftCtrl->get_transform().ptr() : nullptr;
                UnityEngine::Transform* rightTr = rightCtrl ? rightCtrl->get_transform().ptr() : nullptr;
                UnityEngine::Transform* menuCtrls = nullptr;
                if (leftTr && rightTr && leftTr->get_parent() &&
                    leftTr->get_parent().ptr() == rightTr->get_parent().ptr()) {
                    menuCtrls = leftTr->get_parent().ptr();
                } else if (leftTr && leftTr->get_parent()) {
                    menuCtrls = leftTr->get_parent().ptr();
                } else if (rightTr && rightTr->get_parent()) {
                    menuCtrls = rightTr->get_parent().ptr();
                }
                if (!menuCtrls && gPauseController.isAlive()) {
                    if (auto* pm = xc::quest::ui::safePtr(gPauseController->_pauseMenuManager)) {
                        if (auto found = pm->get_transform()->Find("MenuControllers")) {
                            menuCtrls = found.ptr();
                        } else if (auto* pc = xc::quest::ui::safePtr(pm->_pauseContainerTransform)) {
                            if (auto found2 = pc->Find("MenuControllers")) {
                                menuCtrls = found2.ptr();
                            }
                        }
                    }
                }
                if (menuCtrls) {
                    gSpectateMenuControllers = menuCtrls;
                }
            }

            auto isInsidePauseAnimatedHierarchy = [](UnityEngine::Transform* t) -> bool {
                if (!t || !gPauseController.isAlive()) return false;
                auto* pm = xc::quest::ui::safePtr(gPauseController->_pauseMenuManager);
                if (!pm) return false;
                if (auto* pc = xc::quest::ui::safePtr(pm->_pauseContainerTransform)) {
                    if (t == pc || t->IsChildOf(pc)) return true;
                }
                return false;
            };

            if (!gSpectateMenuControllersReparented && gSpectateMenuControllers.isAlive() &&
                gSpectatorOrigin.isAlive() &&
                !isInsidePauseAnimatedHierarchy(gSpectateMenuControllers.ptr()) &&
                gSpectateMenuControllers.ptr() != gSpectatorOrigin.ptr() &&
                !gSpectatorOrigin->IsChildOf(gSpectateMenuControllers.ptr())) {
                gSpectateMenuControllersOrigParent = gSpectateMenuControllers->get_parent().ptr();
                gSpectateMenuControllersOrigLocalPos = gSpectateMenuControllers->get_localPosition();
                gSpectateMenuControllersOrigLocalRot = gSpectateMenuControllers->get_localRotation();
                gSpectateMenuControllersOrigActive = gSpectateMenuControllers->get_gameObject()->get_activeSelf();
                gSpectateMenuControllers->SetParent(gSpectatorOrigin.ptr(), false);
                gSpectateMenuControllers->set_localPosition(UnityEngine::Vector3(0.0f, 0.0f, 0.0f));
                gSpectateMenuControllers->set_localRotation(UnityEngine::Quaternion::get_identity());
                gSpectateMenuControllersReparented = true;
                MLog.info("Spectator MenuControllers reparented under Spectator Origin");
            }

            if (gSpectateMenuControllers.isAlive()) {
                if (gSpectateMenuControllersReparented && gSpectatorOrigin.isAlive() &&
                    gSpectateMenuControllers->get_parent().ptr() != gSpectatorOrigin.ptr() &&
                    !gSpectatorOrigin->IsChildOf(gSpectateMenuControllers.ptr())) {
                    gSpectateMenuControllers->SetParent(gSpectatorOrigin.ptr(), false);
                    gSpectateMenuControllers->set_localPosition(UnityEngine::Vector3(0.0f, 0.0f, 0.0f));
                    gSpectateMenuControllers->set_localRotation(UnityEngine::Quaternion::get_identity());
                }
                if (!gSpectateMenuControllers->get_gameObject()->get_activeSelf()) {
                    gSpectateMenuControllers->get_gameObject()->SetActive(true);
                }
            }
            if (leftCtrl) {
                if (!leftCtrl->get_gameObject()->get_activeSelf()) {
                    leftCtrl->get_gameObject()->SetActive(true);
                }
                if (!leftCtrl->get_enabled()) {
                    leftCtrl->set_enabled(true);
                }
            }
            if (rightCtrl) {
                if (!rightCtrl->get_gameObject()->get_activeSelf()) {
                    rightCtrl->get_gameObject()->SetActive(true);
                }
                if (!rightCtrl->get_enabled()) {
                    rightCtrl->set_enabled(true);
                }
            }

            if (!ptr->_hasLaserPointers) {
                ptr->_hasLaserPointers = ptr->CreateLaserPointers();
            }
            if (!ptr->_hasCursors && xc::quest::ui::safePtr(ptr->_cursorPrefab)) {
                ptr->_hasCursors = ptr->CreateCursors();
            }
            auto* activeLaser = xc::quest::ui::safePtr(ptr->_laserPointer);
            if (!gSpectatePointersActive || !activeLaser || !activeLaser->get_gameObject()->get_activeInHierarchy()) {
#ifdef XC_BS_1_45_3
                ptr->ShowLastSelectedPointer();
#else
                ptr->EnabledLastSelectedPointer();
#endif
                gSpectatePointersActive = true;
            }
        }

        // Verify XC_SpectatorControls has an enabled VRGraphicRaycaster with a valid PhysicsRaycasterWithCache.
        if (gSpectateHudRoot.isAlive()) {
            auto* raycaster = gSpectateHudRoot->GetComponent<VRUIControls::VRGraphicRaycaster*>();
            if (!raycaster) {
                raycaster = gSpectateHudRoot->GetComponentInChildren<VRUIControls::VRGraphicRaycaster*>(true);
            }
            if (!raycaster) {
                raycaster = gSpectateHudRoot->AddComponent<VRUIControls::VRGraphicRaycaster*>();
            }
            if (raycaster) {
                if (!raycaster->_physicsRaycaster) {
                    if (!gSpectatePhysicsRaycaster.isHandleValid() || !gSpectatePhysicsRaycaster.ptr()) {
                        if (auto allRc = UnityEngine::Resources::FindObjectsOfTypeAll<VRUIControls::VRGraphicRaycaster*>()) {
                            for (int i = 0; i < static_cast<int>(allRc.size()); ++i) {
                                if (allRc[i] && allRc[i]->_physicsRaycaster) {
                                    gSpectatePhysicsRaycaster = allRc[i]->_physicsRaycaster;
                                    break;
                                }
                            }
                        }
                    }
                    if (gSpectatePhysicsRaycaster.isHandleValid() && gSpectatePhysicsRaycaster.ptr()) {
                        raycaster->_physicsRaycaster = gSpectatePhysicsRaycaster.ptr();
                    }
                }
                if (!raycaster->get_enabled()) {
                    raycaster->set_enabled(true);
                }
            }
        }

        // Keep local sabers hidden while VR UI lasers are active!
        if (gSaberManager.isAlive()) {
            gSaberManager->set_disableSabers(true);
        }
    } catch (const std::exception& e) {
        MLog.warn("ensureSpectatorPointersEnabled exception: {}", e.what());
    } catch (...) {
    }
}

void MultiplayerBridge::createSpectatorControls() noexcept {
    try {
        if (gSpectateHudRoot.isAlive()) return;
        // Exact 1:1 PC SpectatorView.cs placement: low center panel angled toward viewer.
        auto* screen = BSML::FloatingScreen::CreateFloatingScreen(
            UnityEngine::Vector2(138.0f, 12.0f),
            false,
            UnityEngine::Vector3(0.0f, 0.55f, 1.75f),
            UnityEngine::Quaternion::Euler(42.0f, 0.0f, 0.0f),
            0.0f,
            false);
        if (!screen) return;
        screen->get_gameObject()->set_name("XC_SpectatorControls");

        static constexpr std::string_view kSpecControlsBsml = R"xml(
<horizontal bg='round-rect-panel' background-color='#000000' background-alpha='0.73'
            pad-left='3' pad-right='3' pad-top='2' pad-bottom='2'
            spacing='2' child-expand-width='false' child-align='MiddleCenter' pref-width='138' pref-height='12'>
  <button tags='spec-prev' text='Previous' pref-width='19' pref-height='7.5' font-size='3.2' />
  <text tags='spec-target' text='' font-size='3.5' align='Center' pref-width='40' rich-text='true' word-wrapping='false' overflow-mode='Ellipsis' />
  <button tags='spec-view' text='View: Right' pref-width='22' pref-height='7.5' font-size='3.1' />
  <button tags='spec-avatars' text='Avatars: On' pref-width='24' pref-height='7.5' font-size='3.1' />
  <button tags='spec-next' text='Next' pref-width='19' pref-height='7.5' font-size='3.2' />
</horizontal>
)xml";

        auto parser = xc::quest::ui::parseBsml(kSpecControlsBsml, screen->get_transform(), nullptr, 0.73f);
        gSpectateTargetText = xc::quest::ui::findTaggedComponent<TMPro::TextMeshProUGUI>(parser, "spec-target");
        if (auto* viewBtn = xc::quest::ui::findTagged(parser, "spec-view")) {
            gSpectateViewBtnText = viewBtn->GetComponentInChildren<TMPro::TextMeshProUGUI*>();
        }
        if (auto* avBtn = xc::quest::ui::findTagged(parser, "spec-avatars")) {
            gSpectateAvatarsBtnText = avBtn->GetComponentInChildren<TMPro::TextMeshProUGUI*>();
        }
        xc::quest::ui::bindButton(parser, "spec-prev", []() {
            MultiplayerBridge::instance().cycleSpectateTarget(-1);
        });
        xc::quest::ui::bindButton(parser, "spec-view", []() {
            MultiplayerBridge::instance().cycleSpectateView();
        });
        xc::quest::ui::bindButton(parser, "spec-avatars", []() {
            MultiplayerBridge::instance().toggleHideSpectateAvatars();
        });
        xc::quest::ui::bindButton(parser, "spec-next", []() {
            MultiplayerBridge::instance().cycleSpectateTarget(1);
        });

        gSpectateHudRoot = screen->get_gameObject();
        if (gSpectatorRig.isAlive()) {
            gSpectateHudRoot->get_transform()->SetParent(gSpectatorRig->get_transform(), false);
            gSpectateHudRoot->get_transform()->set_localPosition(UnityEngine::Vector3(0.0f, 0.55f, 1.75f));
            gSpectateHudRoot->get_transform()->set_localRotation(UnityEngine::Quaternion::Euler(42.0f, 0.0f, 0.0f));
        }
        refreshSpectatorControls();
    } catch (const std::exception& e) {
        MLog.warn("createSpectatorControls exception: {}", e.what());
    } catch (...) {
    }
}

void MultiplayerBridge::refreshSpectatorControls() noexcept {
    try {
        if (gSpectateTargetText.isAlive()) {
            std::string target = escapeRichText(spectateTargetName());
            gSpectateTargetText->set_text("Spectating <color=#00E5FF>" + target + "</color>");
        }
        if (gSpectateViewBtnText.isAlive() && gMpSession) {
            gSpectateViewBtnText->set_text(spectateViewButtonLabel(gMpSession->config().spectateView));
        }
        if (gSpectateAvatarsBtnText.isAlive() && gMpSession) {
            gSpectateAvatarsBtnText->set_text(
                gMpSession->config().hideSpectateAvatars ? "Avatars: Off" : "Avatars: On");
        }
    } catch (...) {
    }
}

void MultiplayerBridge::onSongHeldOnMainThread() noexcept {
    try {
        if (!gMpSession) return;
        if (gIsSpectating) {
            MLog.info("Spectator level held at start gate (no LevelLoaded sent to server)");
            return;
        }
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

        if (remainingSec < 1.5f) {
            return;
        }

        // Ensure original Beat Saber countdown AudioClips + emergency synth fallback are ready.
        QuestLobbyAudio::instance().ensureCountdownAudioLoading();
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
                            audioSrc->set_volume(1.0f);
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
                                  remainingSec, QuestLobbyAudio::instance().hasOriginalCountdownAudio());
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
            if (gCountdown.audioSource.isAlive()) {
                if (auto* bu = QuestLobbyAudio::instance().buildUpClip()) {
                    gCountdown.audioSource->PlayOneShot(bu);
                }
            }
        }

        auto playWordClip = [&](int idx) {
            if (!gCountdown.audioSource.isAlive()) return;
            auto& la = QuestLobbyAudio::instance();
            UnityEngine::AudioClip* clip = nullptr;
            if (idx == 0) {
                clip = la.readyClip() ? la.readyClip() : (gSynthTickClip.isAlive() ? gSynthTickClip.ptr() : nullptr);
            } else if (idx == 1) {
                clip = la.setClip() ? la.setClip() : (gSynthTickClip.isAlive() ? gSynthTickClip.ptr() : nullptr);
            } else {
                clip = la.goClip() ? la.goClip() : (gSynthGoClip.isAlive() ? gSynthGoClip.ptr() : nullptr);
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
    const auto& pkt = *static_cast<const xc::protocol::LoadLevelPacket*>(loadPacketPtr);
    auto snap = gMpSession->snapshot();
    gLastPlayedLevel = pkt.selection.level;

    bool participating = false;
    for (int32_t id : pkt.participantIds) {
        if (id == snap.localPlayerId) {
            participating = true;
            break;
        }
    }
    if (!participating) {
        MLog.info("Received LoadLevel without local player in participants -> staying in lobby");
        return;
    }
    if (gInGameplay) {
        MLog.info("Received LoadLevel while already in gameplay (late joiner update) -> ignoring re-launch");
        return;
    }

    gShowResultsPending = false;
    gPendingLoadLevel = pkt;
    float joinOffsetSec = 0.0f;
    if (snap.phase == xc::protocol::RoomPhase::Playing && snap.roundStartTimeServerMs > 0) {
        const float speedMul = songSpeedTimeScale(pkt.selection.songSpeed);
        float nowSec = static_cast<float>(gMpSession->serverTimeMs() - snap.roundStartTimeServerMs) / 1000.0f;
        joinOffsetSec = std::max(0.0f, (nowSec + gMpSession->config().jumpInLoadBufferSec) * speedMul);
        MLog.info("Received Jump-In LoadLevel: {} [{}] offset={:.1f}s (speedMul={:.2f})",
                  pkt.selection.songName, difficultyName(pkt.selection.level.difficulty), joinOffsetSec, speedMul);
    } else {
        MLog.info("Received LoadLevel: {} [{}]",
                  pkt.selection.songName, difficultyName(pkt.selection.level.difficulty));
    }
    launchSynchronizedLevel(joinOffsetSec, false, 0);
}

void MultiplayerBridge::launchSynchronizedLevel(float joinOffsetSec,
                                                bool spectating,
                                                int32_t spectateTargetId) noexcept {
    try {
        if (!gPendingLoadLevel.has_value() || !gMpSession) return;
        stopLobbyMusic();
        cleanupLobbyAvatars();

        auto snap = gMpSession->snapshot();
        xc::protocol::LevelSelection sel = gPendingLoadLevel->selection;

        // Apply per-player difficulty & per-player modifiers (exact PC RoundLauncher.cs parity!).
        const int32_t optionsOwner = spectating ? spectateTargetId : snap.localPlayerId;
        if (auto optIt = snap.playerOptions.find(optionsOwner); optIt != snap.playerOptions.end()) {
            if (snap.settings.perPlayerDifficulty && optIt->second.hasDifficulty) {
                auto avail = availableDifficulties(sel.level.levelId, sel.level.characteristic);
                if (std::find(avail.begin(), avail.end(), optIt->second.difficulty) != avail.end()) {
                    sel.level.difficulty = optIt->second.difficulty;
                }
            }
            if (snap.settings.perPlayerModifiers && optIt->second.hasModifiers) {
                sel.modifiers = optIt->second.modifiers;
            }
        }
        if (spectating) {
            sel.modifiers = static_cast<xc::protocol::ModifierFlags>(
                static_cast<uint32_t>(sel.modifiers) |
                static_cast<uint32_t>(xc::protocol::ModifierFlags::NoFail));
        }

        if (!spectating) {
            preloadCountdownAssets();
        }

        auto* mainFlow = BSML::Helpers::GetMainFlowCoordinator();
        if (!mainFlow || !mainFlow->_menuTransitionsHelper || !mainFlow->_playerDataModel) {
            MLog.error("MainFlowCoordinator or MenuTransitionsHelper unavailable");
            if (!spectating) gMpSession->sendLevelLoaded(false);
            return;
        }

        auto* level = findBeatmapLevel(sel.level.levelId);
        if (!level) {
            MLog.warn("Level not found locally: {}", sel.level.levelId);
            if (!spectating) gMpSession->sendLevelLoaded(false);
            return;
        }

        auto diff = toBeatmapDifficulty(sel.level.difficulty);
        GlobalNamespace::BeatmapKey key = xc::quest::ui::makeBeatmapKey(
            level->levelID,
            sel.level.characteristic.empty() ? "Standard" : sel.level.characteristic,
            diff);
        if (!key.IsValid()) {
            MLog.error("BeatmapKey invalid for '{}' ({})", sel.level.levelId, sel.level.characteristic);
            if (!spectating) gMpSession->sendLevelLoaded(false);
            return;
        }
        gLastPlayedLevel = sel.level;
        if (level->levelID) {
            gLastPlayedLevel->levelId = static_cast<std::string>(level->levelID);
        }
        auto* modifiers = buildModifiers(sel.modifiers, sel.songSpeed);
        const float speedMul = songSpeedTimeScale(sel.songSpeed);
        GlobalNamespace::PracticeSettings* practiceSettings = nullptr;
        if (joinOffsetSec > 0.0f) {
            practiceSettings = GlobalNamespace::PracticeSettings::New_ctor(joinOffsetSec, speedMul);
            if (practiceSettings && spectating) {
                practiceSettings->set_startInAdvanceAndClearNotes(false);
            }
        }

        auto* playerData = mainFlow->_playerDataModel->playerData;
        auto* overrideEnv = playerData ? playerData->overrideEnvironmentSettings : nullptr;
        auto* colorScheme = (playerData && playerData->colorSchemesSettings)
            ? playerData->colorSchemesSettings->GetOverrideColorScheme()
            : nullptr;
        bool overrideLightshow = (playerData && playerData->colorSchemesSettings)
            ? playerData->colorSchemesSettings->ShouldOverrideLightshowColors()
            : false;
#ifndef XC_BS_1_45_3
        auto* charSO = xc::quest::ui::findBeatmapCharacteristic(
            sel.level.characteristic.empty() ? "Standard" : sel.level.characteristic);
        auto* levelColorScheme = charSO ? level->GetColorScheme(charSO, diff) : nullptr;
#endif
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

        // Arm the synced start gate, score submission guard & multiplayer pause hooks BEFORE transitioning!
        QuestLobbyAudio::instance().stopStartGong();
        const bool allowSubmission = !spectating && joinOffsetSec <= 0.0f && gPendingLoadLevel->allowScoreSubmission;

        gShowResultsPending = false;
        cleanupLobbyAvatars();
        cleanupGameplayObjects();
        setQuestScoreSubmissionAllowed(allowSubmission);

        gInGameplay = true;
        gGameplaySceneLoaded = false;
        gIsSpectating = spectating;
        gSpectateTargetId = spectating ? spectateTargetId : 0;
        gSpectateHideSabersUntilMs = spectating ? (xc::multiplayer::MultiplayerSession::nowMonoMs() + 6000) : 0;
        gSpectateNextHideCheckMs = 0;
        gWaitingForStart = true;
        gSongHeld = false;
        gSongStarted = false;
        gLoadedReported = false;
        gForcedReturnToLobby = false;
        gPendingForcedExit = false;
        gForcedExitDispatched = false;
        gSceneLoadedMonoMs = 0;
        gSabersDisabledByPause = false;
        gLocalMisses = 0;
        gLastLocalAccuracyBp = 10000;
        gHeldStartOffsetSec = 0.0f;
        gLevelStartSongTime = 0.0f;
        gLevelTimeScale = songSpeedTimeScale(sel.songSpeed);
        gLocalStartMonoMs = 0;
        gNextDriftCheckMonoMs = 0;
        gCountdownTriggered = false;
        gReplayAppliedCount = 0;
        gPendingReplayNotes.clear();
        gSeenSpawnedNotes.clear();
        gSpectateClockBiasSec = 0.0f;
        gSpectateClockBiasHasSample = false;
        gLastCalibratedNoteTimeSec = -9999.0f;

        auto afterScene = custom_types::MakeDelegate<System::Action_1<Zenject::DiContainer*>*>(
            std::function<void(Zenject::DiContainer*)>([](Zenject::DiContainer* container) {
                try {
                    MLog.info("Gameplay scene loaded (spectating={}) -> resolving controllers, sabers, lane notes & HUD", gIsSpectating);
                    gGameplaySceneLoaded = true;
                    gSceneLoadedMonoMs = xc::multiplayer::MultiplayerSession::nowMonoMs();
                    if (container) {
                        gAudioSync = container->TryResolve<GlobalNamespace::AudioTimeSyncController*>();
                        gGameSongController = container->TryResolve<GlobalNamespace::GameSongController*>();
                        gPauseController = container->TryResolve<GlobalNamespace::PauseController*>();
                        gSaberManager = container->TryResolve<GlobalNamespace::SaberManager*>();
                        gReturnToMenu = container->TryResolve<GlobalNamespace::StandardLevelReturnToMenuController*>();
                        gScoreController = container->TryResolve<GlobalNamespace::ScoreController*>();
                        gComboController = container->TryResolve<GlobalNamespace::ComboController*>();
                        gRelativeScoreCounter = container->TryResolve<GlobalNamespace::RelativeScoreAndImmediateRankCounter*>();
                        gEnergyCounter = container->TryResolve<GlobalNamespace::GameEnergyCounter*>();
                        gPlayerTransforms = container->TryResolve<GlobalNamespace::PlayerTransforms*>();
                        gGameScenesManager = container->TryResolve<GlobalNamespace::GameScenesManager*>();
                        gColorManager = container->TryResolve<GlobalNamespace::ColorManager*>();
                        gReadonlyBeatmap = container->TryResolve<GlobalNamespace::IReadonlyBeatmapData*>();
                        gBeatmapObjectManager = container->TryResolve<GlobalNamespace::BeatmapObjectManager*>();

                        // Initialize native Beat Saber saber models (with SaberTrail) & real lane note/wall templates!
                        gSaberModels.beginGameplay(
                            container,
                            (gColorManager.isHandleValid() ? gColorManager.ptr() : nullptr));
                        gLaneNoteSource.beginGameplay(
                            (gReadonlyBeatmap.isHandleValid() ? gReadonlyBeatmap.ptr() : nullptr),
                            (gColorManager.isHandleValid() ? gColorManager.ptr() : nullptr),
                            (gBeatmapObjectManager.isHandleValid() ? gBeatmapObjectManager.ptr() : nullptr));
                        if (gIsSpectating) {
                            gSpectatePhysicsRaycaster = container->TryResolve<VRUIControls::PhysicsRaycasterWithCache*>();
                            if (auto* mod = container->TryResolve<VRUIControls::VRInputModule*>()) {
                                gSpectateVrInputModule = mod;
                                if (auto* p = xc::quest::ui::safePtr(mod->_vrPointer)) {
                                    gSpectateVrPointer = p;
                                    gSpectatePointerVerifiedGameplay = true;
                                }
                            }
                            if (!gSpectateVrPointer.isAlive()) {
                                if (auto* p = container->TryResolve<VRUIControls::VRPointer*>()) {
                                    gSpectateVrPointer = p;
                                    gSpectatePointerVerifiedGameplay = true;
                                }
                            }
                            if (gSpectateVrPointer.isAlive() && xc::quest::ui::safePtr(gSpectateVrPointer->_eventSystem)) {
                                gSpectateEventSystem = gSpectateVrPointer->_eventSystem.ptr();
                            } else if (gSpectateVrInputModule.isAlive()) {
                                gSpectateEventSystem =
                                    gSpectateVrInputModule->GetComponent<UnityEngine::EventSystems::EventSystem*>();
                            }
                            if (!gSpectateEventSystem.isAlive()) {
                                gSpectateEventSystem = container->TryResolve<UnityEngine::EventSystems::EventSystem*>();
                            }
                            if (gSpectateVrInputModule.isAlive() && gSpectateVrPointer.isAlive()) {
                                gSpectatePointersSearched = true;
                                MLog.info("Spectator VR pointers resolved from gameplay Zenject container: es={}, inputMod={}, vrPtr={}",
                                          gSpectateEventSystem.isAlive(), gSpectateVrInputModule.isAlive(),
                                          gSpectateVrPointer.isAlive());
                            }
                        }
                    }
                    if (gBeatmapObjectManager.isHandleValid() && gBeatmapObjectManager.ptr()) {
                        if (gIsSpectating) {
                            auto* spawnDel = custom_types::MakeDelegate<System::Action_1<UnityW<GlobalNamespace::NoteController>>*>(
                                std::function<void(UnityW<GlobalNamespace::NoteController>)>(
                                    [](UnityW<GlobalNamespace::NoteController> ctrlW) {
                                        try {
                                            if (auto* ctrl = xc::quest::ui::safePtr(ctrlW)) {
                                                if (auto* data = ctrl->get_noteData()) {
                                                    ReplayNoteKey key = makeReplayNoteKey(data);
                                                    if (!gSeenSpawnedNotes.insert(key).second) {
                                                        // Duplicate respawn after backwards SeekTo -> hide & dissolve immediately!
                                                        ctrl->Hide(true);
                                                        ctrl->Dissolve(0.0f);
                                                        return;
                                                    }
                                                }
                                                gActiveReplayNotes.emplace_back(ctrl);
                                            }
                                        } catch (...) {
                                        }
                                    }));
                            auto* despawnDel = custom_types::MakeDelegate<System::Action_1<UnityW<GlobalNamespace::NoteController>>*>(
                                std::function<void(UnityW<GlobalNamespace::NoteController>)>(
                                    [](UnityW<GlobalNamespace::NoteController> ctrlW) {
                                        auto* ctrl = xc::quest::ui::safePtr(ctrlW);
                                        gActiveReplayNotes.remove_if(
                                            [ctrl](const SafePtrUnity<GlobalNamespace::NoteController>& p) {
                                                return !p.isAlive() || p.ptr() == ctrl;
                                            });
                                    }));
                            gNoteWasSpawnedDel = spawnDel;
                            gNoteWasDespawnedDel = despawnDel;
                            gBeatmapObjectManager->add_noteWasSpawnedEvent(spawnDel);
                            gBeatmapObjectManager->add_noteWasDespawnedEvent(despawnDel);
                        } else {
                            auto* cutDel = custom_types::MakeDelegate<GlobalNamespace::BeatmapObjectManager_NoteWasCutDelegate*>(
                                std::function<void(GlobalNamespace::NoteController*, ByRef<GlobalNamespace::NoteCutInfo>)>(
                                    [](GlobalNamespace::NoteController* ctrl, ByRef<GlobalNamespace::NoteCutInfo> info) {
                                        try {
                                            if (!gInGameplay || gIsSpectating || !ctrl) return;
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
                                            if (!gInGameplay || gIsSpectating || !ctrl) return;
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
                    if (!gGameScenesManager.isAlive()) {
                        gGameScenesManager = UnityEngine::Object::FindObjectOfType<GlobalNamespace::GameScenesManager*>();
                    }

                    // Track live misses via ComboController::comboBreakingEventHappenedEvent (exact PC ScoreSource.cs!).
                    if (!gIsSpectating && gComboController.isAlive()) {
                        auto* cbDel = custom_types::MakeDelegate<System::Action*>(std::function<void()>([]() {
                            ++gLocalMisses;
                        }));
                        gComboBreakDel = cbDel;
                        gComboController->add_comboBreakingEventHappenedEvent(cbDel);
                    }

                    // Subscribe to PauseController resume/return events for immediate drift resync & saber restore.
                    if (gPauseController.isAlive()) {
                        auto* resDel = custom_types::MakeDelegate<System::Action*>(std::function<void()>([]() {
                            gNextDriftCheckMonoMs = 0;  // Immediate drift check on next tick!
                            if (gSabersDisabledByPause && !gIsSpectating && gSaberManager.isAlive()) {
                                gSabersDisabledByPause = false;
                                gSaberManager->set_disableSabers(false);
                            }
                        }));
                        auto* retDel = custom_types::MakeDelegate<System::Action*>(std::function<void()>([]() {
                            if (gSabersDisabledByPause && gSaberManager.isAlive()) {
                                gSabersDisabledByPause = false;
                                gSaberManager->set_disableSabers(false);
                            }
                            detachGameplayDelegatesBeforeSceneUnload();
                        }));
                        gPauseResumeDel = resDel;
                        gPauseReturnDel = retDel;
                        gPauseController->add_didResumeEvent(resDel);
                        gPauseController->add_didReturnToMenuEvent(retDel);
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
                    if (gIsSpectating) {
                        gSpectateHideSabersUntilMs = xc::multiplayer::MultiplayerSession::nowMonoMs() + 5000;
                        gSpectateNextHideCheckMs = 0;
                        MultiplayerBridge::instance().createSpectatorControls();
                        MultiplayerBridge::instance().ensureSpectatorRigAttached();
                        MultiplayerBridge::instance().ensureSpectatorPointersEnabled();
                    } else if (gWaitingForStart && !gSongStarted && gLocalStartMonoMs == 0) {
                        MultiplayerBridge::instance().showWaitingBanner();
                    }

                    // Fallback: if hooks weren't installed for any reason, still report LevelLoaded.
                    if (!gIsSpectating && !gHooksInstalled && !gLoadedReported && gMpSession) {
                        gLoadedReported = true;
                        gMpSession->sendLevelLoaded(true);
                    }
                } catch (const std::exception& e) {
                    MLog.error("afterSceneSwitchCallback exception: {}", e.what());
                    if (!gIsSpectating && gMpSession && !gLoadedReported) {
                        gLoadedReported = true;
                        gMpSession->sendLevelLoaded(false);
                    }
                } catch (...) {
                    if (!gIsSpectating && gMpSession && !gLoadedReported) {
                        gLoadedReported = true;
                        gMpSession->sendLevelLoaded(false);
                    }
                }
            }));

#ifdef XC_BS_1_45_3
        using StandardLevelSetupData = GlobalNamespace::StandardLevelScenesTransitionSetupData*;
        using LcrEndStateType = GlobalNamespace::LevelCompletionResultsBase_LevelEndStateType;
#else
        using StandardLevelSetupData = UnityW<GlobalNamespace::StandardLevelScenesTransitionSetupDataSO>;
        using LcrEndStateType = GlobalNamespace::LevelCompletionResults_LevelEndStateType;
#endif
        auto onFinished = custom_types::MakeDelegate<
            System::Action_2<StandardLevelSetupData,
                             GlobalNamespace::LevelCompletionResults*>*>(
            std::function<void(StandardLevelSetupData,
                               GlobalNamespace::LevelCompletionResults*)>(
                [](StandardLevelSetupData,
                   GlobalNamespace::LevelCompletionResults* results) {
                    try {
                        const bool wasSpectating = gIsSpectating;
                        const bool wasForcedReturn = gForcedReturnToLobby;
                        gForcedReturnToLobby = false;

                        MLog.info("Gameplay finished (spectating={}, forced={}) -> returning to lobby",
                                  wasSpectating, wasForcedReturn);

                        xc::protocol::PlayerResult pr;
                        if (!wasSpectating && gMpSession) {
                            auto snap = gMpSession->snapshot();
                            pr.playerId = snap.localPlayerId;
                            pr.playerName = gMpSession->identity().userName;
                            if (results) {
#ifdef XC_BS_1_45_3
                                pr.score = results->score.modified;
                                pr.maxCombo = results->maxCombo;
                                pr.misses = results->missedCutsCount + results->badCutsCount;
#else
                                pr.score = results->modifiedScore;
                                pr.maxCombo = results->maxCombo;
                                pr.misses = results->missedCount + results->badCutsCount;
#endif
                                // Use Beat Saber's real score accuracy (RelativeScoreAndImmediateRankCounter / last live score),
                                // NOT goodCuts / totalNotes hit-ratio!
                                pr.accuracyBasisPoints = computeLocalAccuracyBasisPoints();
                                if (results->levelEndStateType == LcrEndStateType::Cleared) {
                                    pr.endReason = xc::protocol::LevelEndReason::Cleared;
                                } else if (results->levelEndStateType == LcrEndStateType::Failed) {
                                    pr.endReason = xc::protocol::LevelEndReason::Failed;
                                } else {
                                    pr.endReason = xc::protocol::LevelEndReason::Quit;
                                }
                            } else {
                                pr.endReason = xc::protocol::LevelEndReason::Quit;
                            }
                        }

                        if (gSabersDisabledByPause && gSaberManager.isAlive()) {
                            gSaberManager->set_disableSabers(false);
                        }
                        if (!wasSpectating && gMpSession && !gPendingNoteEvents.empty()) {
                            gMpSession->sendNoteEvents(gPendingNoteEvents);
                            gPendingNoteEvents.clear();
                        }
                        MultiplayerBridge::instance().cleanupGameplayObjects();
                        gInGameplay = false;
                        gIsSpectating = false;
                        gSpectateTargetId = 0;
                        gSpectateParticipants.clear();
                        // Menu scene re-activates SongPreviewPlayer and fades back to default music;
                        // refresh our reference and wait briefly before resuming synchronized lobby music.
                        gSongPreviewPlayer = nullptr;
                        gLobbyMusicPlayingRoundStartMs = 0;
                        gLobbyMusicNextCheckMs = xc::multiplayer::MultiplayerSession::nowMonoMs() + 800;
                        gWaitingForStart = false;
                        gSongHeld = false;
                        gSongStarted = false;
                        gLoadedReported = false;
                        gGameplaySceneLoaded = false;
                        gSabersDisabledByPause = false;

                        if (!wasSpectating && gMpSession && !wasForcedReturn) {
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
                        gIsSpectating = false;
                        gWaitingForStart = false;
                        gSongHeld = false;
                        gSongStarted = false;
                    } catch (...) {
                        gInGameplay = false;
                        gIsSpectating = false;
                        gWaitingForStart = false;
                        gSongHeld = false;
                        gSongStarted = false;
                    }
                }));

#ifdef XC_BS_1_45_3
        auto* additionalInfo = GlobalNamespace::GameplayAdditionalInformation::New_ctor(
            StringW("XC Lobby"),
            false,
            false,
            GlobalNamespace::PlaymodeOptions::Default,
            nullptr,
            false,
            StringW(""),
            false);
        mainFlow->_menuTransitionsHelper->StartStandardLevel(
            GlobalNamespace::GameMode::Solo,
            byref(key),
            level,
            overrideEnv,
            colorScheme,
            overrideLightshow,
            modifiers,
            playerSettings,
            practiceSettings,
            envModel,
            additionalInfo,
            nullptr,
            afterScene,
            onFinished,
            nullptr,
            nullptr);
#else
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
            practiceSettings,
            envModel,
            "XC Lobby",
            false,
            false,
            nullptr,
            afterScene,
            onFinished,
            nullptr,
            noRec);
#endif
    } catch (const std::exception& e) {
        MLog.error("launchSynchronizedLevel exception: {}", e.what());
        gInGameplay = false;
        gIsSpectating = false;
        gWaitingForStart = false;
        gSongHeld = false;
        gSongStarted = false;
        if (!spectating && gMpSession) gMpSession->sendLevelLoaded(false);
    } catch (...) {
        gInGameplay = false;
        gIsSpectating = false;
        gWaitingForStart = false;
        gSongHeld = false;
        gSongStarted = false;
        if (!spectating && gMpSession) gMpSession->sendLevelLoaded(false);
    }
}

void MultiplayerBridge::onLevelStart(int64_t localStartMonoMs) noexcept {
    if (gIsSpectating) {
        // Keep spectator's delayed replay clock untouched (exact PC MultiplayerSession.cs line 574).
        return;
    }
    gLocalStartMonoMs = localStartMonoMs;
    const int64_t remainingMs = localStartMonoMs - xc::multiplayer::MultiplayerSession::nowMonoMs();
    MLog.info("LevelStart scheduled in {} ms (songHeld={})", remainingMs, gSongHeld);

    const float levelStartRoundSec = (gLevelTimeScale > 0.0f) ? (gLevelStartSongTime / gLevelTimeScale) : 0.0f;
    if (gInGameplay && !gSongStarted && !gCountdownTriggered && levelStartRoundSec <= 0.0f) {
        gCountdownTriggered = true;
        startIntroCountdown(static_cast<float>(remainingMs) / 1000.0f);
    }
}

void MultiplayerBridge::onResults() noexcept {
    if (gMpSession) {
        auto snap = gMpSession->snapshot();
        if (!snap.settings.skipResults && snap.lastResults.has_value() && !snap.lastResults->results.empty()) {
            gShowResultsPending = true;
        } else {
            gShowResultsPending = false;
        }
    }
    if (gInGameplay) {
        if (gGameScenesManager.isAlive() && gGameScenesManager->get_isInTransition()) {
            gPendingForcedExit = true;
            MLog.info("Received Results packet during scene transition -> deferring return to lobby");
        } else if (gReturnToMenu.isAlive()) {
            try {
                MLog.info("Received Results packet during gameplay -> returning to lobby");
                gForcedReturnToLobby = true;
                gReturnToMenu->ReturnToMenu();
            } catch (...) {
            }
        }
    }
    notifyUiChanged();
}

void MultiplayerBridge::cleanupGameplayObjects() noexcept {
    setQuestScoreSubmissionAllowed(true);
    try {
        if (gComboController.isAlive() && gComboBreakDel.isHandleValid() && gComboBreakDel.ptr()) {
            gComboController->remove_comboBreakingEventHappenedEvent(gComboBreakDel.ptr());
        }
        if (gPauseController.isAlive()) {
            if (gPauseResumeDel.isHandleValid() && gPauseResumeDel.ptr()) {
                gPauseController->remove_didResumeEvent(gPauseResumeDel.ptr());
            }
            if (gPauseReturnDel.isHandleValid() && gPauseReturnDel.ptr()) {
                gPauseController->remove_didReturnToMenuEvent(gPauseReturnDel.ptr());
            }
        }
        if (gBeatmapObjectManager.isHandleValid() && gBeatmapObjectManager.ptr()) {
            if (gNoteWasCutDel.isHandleValid() && gNoteWasCutDel.ptr()) {
                gBeatmapObjectManager->remove_noteWasCutEvent(gNoteWasCutDel.ptr());
            }
            if (gNoteWasMissedDel.isHandleValid() && gNoteWasMissedDel.ptr()) {
                gBeatmapObjectManager->remove_noteWasMissedEvent(gNoteWasMissedDel.ptr());
            }
            if (gNoteWasSpawnedDel.isHandleValid() && gNoteWasSpawnedDel.ptr()) {
                gBeatmapObjectManager->remove_noteWasSpawnedEvent(gNoteWasSpawnedDel.ptr());
            }
            if (gNoteWasDespawnedDel.isHandleValid() && gNoteWasDespawnedDel.ptr()) {
                gBeatmapObjectManager->remove_noteWasDespawnedEvent(gNoteWasDespawnedDel.ptr());
            }
        }
    } catch (...) {
    }
    gComboBreakDel = nullptr;
    gPauseResumeDel = nullptr;
    gPauseReturnDel = nullptr;
    gBeatmapObjectManager = nullptr;
    gNoteWasCutDel = nullptr;
    gNoteWasMissedDel = nullptr;
    gNoteWasSpawnedDel = nullptr;
    gNoteWasDespawnedDel = nullptr;
    gActiveReplayNotes.clear();
    gPendingReplayNotes.clear();
    gSeenSpawnedNotes.clear();
    gSpectateClockBiasSec = 0.0f;
    gSpectateClockBiasHasSample = false;
    gLastCalibratedNoteTimeSec = -9999.0f;
    gPendingNoteEvents.clear();
    gIncomingNoteEvents.clear();

    // Cleanly hide spectator VR laser pointers & restore original active/enabled states ONLY on verified gameplay VRPointer!
    try {
        if (gSpectatePointersActive && gSpectatePointerVerifiedGameplay && gSpectateVrPointer.isAlive()) {
            gSpectateVrPointer->HideLaserPointersAndCursors();
        }
        if (gSpectateInitialSaved && gSpectatePointerVerifiedGameplay) {
            if (gSpectateVrPointer.isAlive()) {
                if (auto* lc = xc::quest::ui::safePtr(gSpectateVrPointer->_leftVRController)) {
                    lc->set_enabled(gSpectateLeftCtrlOrigEnabled);
                    lc->get_gameObject()->SetActive(gSpectateLeftCtrlOrigActive);
                }
                if (auto* rc = xc::quest::ui::safePtr(gSpectateVrPointer->_rightVRController)) {
                    rc->set_enabled(gSpectateRightCtrlOrigEnabled);
                    rc->get_gameObject()->SetActive(gSpectateRightCtrlOrigActive);
                }
                gSpectateVrPointer->set_enabled(gSpectatePtrOrigEnabled);
                gSpectateVrPointer->get_gameObject()->SetActive(gSpectatePtrOrigActive);
            }
            if (gSpectateVrInputModule.isAlive()) {
                gSpectateVrInputModule->set_enabled(gSpectateModOrigEnabled);
                gSpectateVrInputModule->get_gameObject()->SetActive(gSpectateModOrigActive);
            }
            if (gSpectateEventSystem.isAlive()) {
                gSpectateEventSystem->set_enabled(gSpectateEsOrigEnabled);
                gSpectateEventSystem->get_gameObject()->SetActive(gSpectateEsOrigActive);
            }
        }
    } catch (...) {
    }
    try {
        if (gSpectateEsDetached && gSpectateEventSystem.isAlive() && gSpectateEsOrigParent.isAlive()) {
            gSpectateEventSystem->get_transform()->SetParent(gSpectateEsOrigParent.ptr(), false);
        }
    } catch (...) {
    }
    gSpectateEsOrigParent = nullptr;
    gSpectateEsDetached = false;
    // Restore MenuControllers parent/pose/active state BEFORE restoring Spectator Origin & destroying Rig!
    try {
        if (gSpectateMenuControllersReparented && gSpectateMenuControllers.isAlive()) {
            gSpectateMenuControllers->SetParent(
                gSpectateMenuControllersOrigParent.isAlive() ? gSpectateMenuControllersOrigParent.ptr() : nullptr,
                false);
            gSpectateMenuControllers->set_localPosition(gSpectateMenuControllersOrigLocalPos);
            gSpectateMenuControllers->set_localRotation(gSpectateMenuControllersOrigLocalRot);
            gSpectateMenuControllers->get_gameObject()->SetActive(gSpectateMenuControllersOrigActive);
        }
    } catch (...) {
    }
    gSpectateMenuControllers = nullptr;
    gSpectateMenuControllersOrigParent = nullptr;
    gSpectateMenuControllersReparented = false;
    gSpectateMenuControllersOrigActive = false;
    gSpectatePointerVerifiedGameplay = false;
    gSpectateInitialSaved = false;
    gSpectateVrInputModule = nullptr;
    gSpectateVrPointer = nullptr;
    gSpectateEventSystem = nullptr;
    gSpectatePhysicsRaycaster = nullptr;
    gSpectatePointersSearched = false;
    gSpectatePointersActive = false;

    hideWaitingBanner();
    destroyCountdownAnim();
    // Restore VR Origin parent BEFORE destroying XC_SpectatorRig & HUDs!
    try {
        if (gSpectatorOrigin.isAlive() && gSpectatorRig.isAlive() &&
            gSpectatorOrigin->get_parent().ptr() == gSpectatorRig->get_transform().ptr()) {
            gSpectatorOrigin->SetParent(
                gSpectatorOrigOriginParent.isAlive() ? gSpectatorOrigOriginParent.ptr() : nullptr, false);
        }
    } catch (...) {
    }
    gSpectatorOrigin = nullptr;
    gSpectatorOrigOriginParent = nullptr;
    gSpectatorRigAppliedView = -1;
    destroyObjectSafe(gLiveHudRoot);
    gLiveHudText = nullptr;
    gQountersShowsRanking = false;
    gQountersRankingText.clear();
    destroyObjectSafe(gSpectateHudRoot);
    gSpectateTargetText = nullptr;
    gSpectateViewBtnText = nullptr;
    gSpectateAvatarsBtnText = nullptr;
    destroyObjectSafe(gSpectatorRig);

    destroyAvatarMap(gRemoteAvatars);
    gSaberModels.endGameplay();
    gLaneNoteSource.endGameplay();

    gAudioSync = nullptr;
    gGameSongController = nullptr;
    gPauseController = nullptr;
    gSaberManager = nullptr;
    gReturnToMenu = nullptr;
    gScoreController = nullptr;
    gComboController = nullptr;
    gRelativeScoreCounter = nullptr;
    gEnergyCounter = nullptr;
    gPlayerTransforms = nullptr;
    gColorManager = nullptr;
    gReadonlyBeatmap = nullptr;
    gGameplaySceneLoaded = false;
    gSabersDisabledByPause = false;
    gCountdownTriggered = false;
    gPendingForcedExit = false;
    gForcedExitDispatched = false;
    gSceneLoadedMonoMs = 0;
}

namespace {

/// Text of the live ranking for the current round: the participants (without the local
/// player while spectating), best score first.
std::string buildLiveRankingText() {
    if (!gMpSession) return {};
    auto snap = gMpSession->snapshot();
    std::unordered_set<int32_t> participants(snap.currentParticipants.begin(), snap.currentParticipants.end());
    const bool filterParticipants = !participants.empty();
    const int32_t highlightId = (gIsSpectating && gSpectateTargetId != 0) ? gSpectateTargetId : snap.localPlayerId;

    std::vector<xc::multiplayer::LiveRankingRow> rows;
    rows.reserve(snap.players.size());
    for (const auto& p : snap.players) {
        const int32_t pid = p.info.playerId;
        if (filterParticipants && participants.find(pid) == participants.end()) {
            continue;
        }
        if (gIsSpectating && pid == snap.localPlayerId) {
            continue;
        }
        xc::multiplayer::LiveRankingRow r;
        r.name = p.info.name.empty() ? ("Player " + std::to_string(pid)) : p.info.name;
        r.highlighted = (pid == highlightId);
        if (!gIsSpectating && pid == snap.localPlayerId && gScoreController.isAlive()) {
            r.hasScore = true;
            r.score = gScoreController->modifiedScore;
            r.accuracyBasisPoints = computeLocalAccuracyBasisPoints();
            if (gComboController.isAlive()) {
                r.combo = gComboController->_combo;
            }
        } else if (auto it = snap.liveScores.find(pid); it != snap.liveScores.end()) {
            r.hasScore = true;
            r.score = it->second.score;
            r.accuracyBasisPoints = it->second.accuracyBasisPoints;
            r.combo = it->second.combo;
        }
        rows.push_back(std::move(r));
    }
    return xc::multiplayer::formatLiveRanking(std::move(rows));
}

}  // namespace

void MultiplayerBridge::updateLiveLeaderboardHud() noexcept {
    try {
        const bool panel = gLiveHudText.isAlive();
        if (!gMpSession || (!panel && !gQountersShowsRanking)) return;
        const std::string text = buildLiveRankingText();
        if (panel) gLiveHudText->set_text(text);
        // Qounters++ reads the text again (qountersLiveRankingText) once it is told to.
        if (gQountersShowsRanking && text != gQountersRankingText) {
            QountersIntegration::instance().notifyLiveRankingChanged();
        }
    } catch (const std::exception& e) {
        MLog.warn("updateLiveLeaderboardHud exception: {}", e.what());
    } catch (...) {
    }
}

std::string MultiplayerBridge::qountersLiveRankingText(bool preview) noexcept {
    try {
        if (preview) return xc::multiplayer::formatLiveRanking(xc::multiplayer::sampleLiveRankingRows());
        // Outside of a round the counter stays empty. While spectating the ranking stays on
        // the floating panel, which travels with the spectator view; the HUD does not.
        if (!gInGameplay || gIsSpectating || !gMpSession) return {};
        if (!gQountersShowsRanking) {
            gQountersShowsRanking = true;
            destroyObjectSafe(gLiveHudRoot);
            gLiveHudText = nullptr;
            MLog.info("Live ranking shown as Qounters++ counter; the floating panel stays hidden");
        }
        gQountersRankingText = buildLiveRankingText();
        return gQountersRankingText;
    } catch (const std::exception& e) {
        MLog.warn("qountersLiveRankingText exception: {}", e.what());
    } catch (...) {
    }
    return {};
}

std::string MultiplayerBridge::harnessQounters(const std::string& mode, int anchor) noexcept {
    try {
        auto& qounters = QountersIntegration::instance();
        if (mode == "template") {
            const std::string json = qounters.templateGroupJson(anchor);
            return json.empty() ? "ERR qounters not attached: " + qounters.status() : "OK " + json;
        }
        if (mode == "preview") return "OK " + qountersLiveRankingText(true);
        std::ostringstream out;
        out << "OK qounters attached=" << (qounters.attached() ? 1 : 0) << " showsRanking="
            << (gQountersShowsRanking ? 1 : 0) << " panel=" << (gLiveHudRoot.isAlive() ? 1 : 0) << " status=\""
            << qounters.status() << "\" text=" << gQountersRankingText.size() << "B";
        return out.str();
    } catch (...) {
        return "ERR qounters";
    }
}

namespace {

/// How long one avatar instantiation may run before it is given up and tried again (normally < 100 ms).
constexpr int64_t kAvatarInstantiateTimeoutMs = 8000;
/// How many instantiations are tried for one remote player (failed or timed out ones count).
constexpr int kAvatarInstantiateMaxAttempts = 3;

/// Reduces `look` to the entries `sys` can display (crossplay looks may carry other avatar systems).
xc::protocol::AvatarLook lookForSystem(BeatSaber::AvatarCore::AvatarSystemCollection* col,
                                       BeatSaber::AvatarCore::IAvatarSystem* sys,
                                       const xc::protocol::AvatarLook& look) noexcept {
    xc::protocol::AvatarLook out;
    try {
        for (const auto& e : look.entries) {
            if (e.data.empty()) continue;
            if (col->GetAvatarSystem(e.typeHash) == sys) out.entries.push_back(e);
        }
    } catch (...) {
        out.entries.clear();
    }
    return out;
}

std::string taskFailureText(System::Threading::Tasks::Task* task) noexcept {
    try {
        if (!task) return "no task";
        if (task->get_IsCanceled()) return "cancelled";
        if (auto* ex = task->get_Exception()) {
            if (auto msg = ex->get_Message()) return static_cast<std::string>(msg);
        }
    } catch (...) {
    }
    return "unknown error";
}

/// Starts or finishes creating the real Beat Saber avatar of one remote player.
void tickAvatarInstantiation(RemoteAvatarObjects& av, BeatSaber::AvatarCore::IAvatarSystem* sys,
                             bool inLevel, int64_t nowMs) noexcept {
    const char* where = inLevel ? "level" : "lobby";
    if (av.instantiateTask.isHandleValid() && av.instantiateTask.ptr()) {
        auto* task = av.instantiateTask.ptr();
        if (!task->get_IsCompleted()) {
            if (nowMs - av.instantiateStartedMs <= kAvatarInstantiateTimeoutMs) return;
            if (av.instantiateAttempts >= kAvatarInstantiateMaxAttempts) {
                // Last attempt: keep waiting, it is attached if it ever arrives.
                if (!av.instantiateSlowLogged) {
                    av.instantiateSlowLogged = true;
                    MLog.warn("Game avatar for '{}' ({}) is still loading after {} ms (attempt {}, no retries left)",
                              av.playerName, where, nowMs - av.instantiateStartedMs, av.instantiateAttempts);
                }
                return;
            }
            MLog.warn("Game avatar for '{}' ({}) did not load within {} ms (attempt {}); retrying", av.playerName,
                      where, nowMs - av.instantiateStartedMs, av.instantiateAttempts);
            abandonAvatarInstantiation(av);
        }
    }
    if (av.instantiateTask.isHandleValid() && av.instantiateTask.ptr()) {
        auto* task = av.instantiateTask.ptr();
        av.instantiateTask = nullptr;
        try {
            if (!task->get_IsCompletedSuccessfully()) {
                MLog.warn("Game avatar for '{}' ({}) failed to load (attempt {}): {}", av.playerName, where,
                          av.instantiateAttempts, taskFailureText(task));
                return;
            }
            auto* gameAv = xc::quest::ui::safePtr(task->get_Result());
            if (!gameAv) {
                MLog.warn("Game avatar for '{}' ({}) loaded as null (attempt {})", av.playerName, where,
                          av.instantiateAttempts);
                return;
            }
            if (!av.root.isAlive()) {
                UnityEngine::Object::Destroy(gameAv->get_gameObject());   // the player left while it was loading
                return;
            }
            auto tr = gameAv->get_transform();
            tr->SetParent(av.root->get_transform(), false);
            tr->set_localPosition(UnityEngine::Vector3(0.0f, 0.0f, 0.0f));
            tr->set_localRotation(UnityEngine::Quaternion::get_identity());
            av.gameAvatar = gameAv;
            av.gameAvatarPose = gameAv->GetComponentInChildren<BeatSaber::BeatAvatarSDK::BeatAvatarPoseController*>();
            av.gameAvatarAttached = true;
            av.appliedLookHash = 0;
            MLog.info("Game avatar attached for '{}' ({}, hasPoseCtrl={}, {} ms)", av.playerName, where,
                      av.gameAvatarPose.isAlive(), nowMs - av.instantiateStartedMs);
        } catch (const std::exception& e) {
            MLog.warn("Attach game avatar exception for '{}': {}", av.playerName, e.what());
        } catch (...) {
            MLog.warn("Attach game avatar unknown exception for '{}'", av.playerName);
        }
        return;
    }

    if (av.gameAvatar.isAlive() || av.instantiateAttempts >= kAvatarInstantiateMaxAttempts) return;
    ++av.instantiateAttempts;
    av.instantiateStartedMs = nowMs;
    av.instantiateSlowLogged = false;
    try {
        // container null: the avatar system injects from its own container (same call as PC VanillaAvatars.cs).
        auto* task = sys->InstantiateAvatar(BeatSaber::AvatarCore::AvatarDisplayContext::MultiplayerGameplay, 0, nullptr);
        if (task) {
            av.instantiateTask = task;
            MLog.info("Loading game avatar for '{}' ({}, attempt {})", av.playerName, where, av.instantiateAttempts);
        } else {
            MLog.warn("InstantiateAvatar returned no task for '{}' (attempt {})", av.playerName, av.instantiateAttempts);
        }
    } catch (const std::exception& e) {
        MLog.warn("InstantiateAvatar exception for '{}': {}", av.playerName, e.what());
    } catch (...) {
        MLog.warn("InstantiateAvatar unknown exception for '{}'", av.playerName);
    }
}

/// Requests (once) and collects the default look: the game's randomizer seeded with the player's name,
/// so every client shows the same default avatar for the same player.
void tickDefaultAvatarLook(RemoteAvatarObjects& av, BeatSaber::AvatarCore::IAvatarSystem* sys, int64_t nowMs) noexcept {
    if (av.randomLookTask.isHandleValid() && av.randomLookTask.ptr()) {
        auto* task = av.randomLookTask.ptr();
        if (!task->get_IsCompleted()) return;
        av.randomLookTask = nullptr;
        if (av.holdsRandomSlot) {
            av.holdsRandomSlot = false;
            gRandomAvatarInFlight = false;
        }
        try {
            if (task->get_IsCompletedSuccessfully()) {
                appendAvatarEntry(task->get_Result(), av.defaultLook);
            }
            if (av.defaultLook.entries.empty()) {
                MLog.warn("Default avatar look for '{}' could not be created: {}", av.playerName,
                          task->get_IsCompletedSuccessfully() ? "empty look" : taskFailureText(task));
            }
        } catch (...) {
        }
        return;
    }

    // The game's randomizer uses the global UnityEngine.Random: one request at a time.
    if (av.defaultLookRequested || gRandomAvatarInFlight) return;
    av.defaultLookRequested = true;
    try {
        UnityEngine::Random::InitState(stableAvatarSeed(av.playerName));
        if (auto* task = sys->__GetRandomizedMultiplayerAvatarsData()) {
            av.randomLookTask = task;
            av.holdsRandomSlot = true;
            gRandomAvatarInFlight = true;
        } else {
            MLog.warn("Default avatar look for '{}' returned no task", av.playerName);
        }
        UnityEngine::Random::InitState(static_cast<int32_t>(nowMs ^ (nowMs >> 17)));
    } catch (const std::exception& e) {
        MLog.warn("Default avatar look exception for '{}': {}", av.playerName, e.what());
    } catch (...) {
        MLog.warn("Default avatar look unknown exception for '{}'", av.playerName);
    }
}

/// Shows one remote player as a real Beat Saber avatar.
/// The avatar is created as soon as the player appears. It wears the player's own look when this client
/// can display it, otherwise the default look; a look that arrives or changes later is applied in place.
void updateRemoteGameAvatar(RemoteAvatarObjects& av, BeatSaber::AvatarCore::AvatarSystemCollection* col,
                            const xc::protocol::AvatarLook* remoteLook, bool inLevel, int64_t nowMs) noexcept {
    if (!col || !gAnyAvatarCreatedDone || !av.root.isAlive()) return;
    auto* sys = findBeatAvatarSystem(col);
    if (!sys) {
        if (!av.missingSystemLogged) {
            av.missingSystemLogged = true;
            MLog.warn("No Beat Saber avatar system available: '{}' stays invisible", av.playerName);
        }
        return;
    }

    tickAvatarInstantiation(av, sys, inLevel, nowMs);

    xc::protocol::AvatarLook ownLook;
    if (remoteLook && !remoteLook->entries.empty()) ownLook = lookForSystem(col, sys, *remoteLook);
    const bool hasOwnLook = !ownLook.entries.empty();
    if (!hasOwnLook) tickDefaultAvatarLook(av, sys, nowMs);

    if (!av.gameAvatar.isAlive()) return;
    const xc::protocol::AvatarLook& wanted = hasOwnLook ? ownLook : av.defaultLook;
    if (wanted.entries.empty()) return;
    const uint64_t wantedHash = hashAvatarLook(wanted);
    if (wantedHash == av.appliedLookHash) return;
    av.appliedLookHash = wantedHash;
    try {
        auto data = buildMultiplayerAvatarsData(wanted);
        if (auto* provider = BeatSaber::AvatarCore::StaticAvatarVisualDataProvider::New_ctor(data)) {
            av.gameAvatar->SetVisualDataProvider(provider->i___BeatSaber__AvatarCore__IAvatarVisualDataProvider());
            MLog.info("Avatar look applied for '{}' ({}, hash {:016x})", av.playerName,
                      hasOwnLook ? "own look" : "default look", wantedHash);
        }
    } catch (const std::exception& e) {
        MLog.warn("Apply avatar look exception for '{}': {}", av.playerName, e.what());
    } catch (...) {
        MLog.warn("Apply avatar look unknown exception for '{}'", av.playerName);
    }
}

}  // namespace

namespace {

/// True when the wrapper still holds a pointer, even to a destroyed Unity object.
template <typename T>
bool holdsPointer(const UnityW<T>& wrapper) noexcept {
#ifdef XC_BS_1_45_3
    return wrapper.unsafe_ptr() != nullptr;
#else
    return wrapper.unsafePtr() != nullptr;
#endif
}

}  // namespace

std::string MultiplayerBridge::harnessSpectateProbe(const std::string& mode, int clickIndex) noexcept {
    const bool click = mode == "click";
    const bool manualProcess = mode == "process";
    const bool resetPointerData = mode == "reset";
    using UnityEngine::EventSystems::EventSystem;
    std::ostringstream out;
    try {
        auto describe = [](UnityEngine::Component* comp) -> std::string {
            if (!comp) return "null";
            auto* go = xc::quest::ui::safePtr(comp->get_gameObject());
            if (!go) return "destroyed";
            std::string text = static_cast<std::string>(go->get_name());
            text += go->get_activeInHierarchy() ? "(active," : "(inactive,";
            text += static_cast<std::string>(go->get_scene().get_name()) + ")";
            return text;
        };
        auto className = [](void* obj) -> std::string {
            return obj ? std::string(reinterpret_cast<Il2CppObject*>(obj)->klass->name) : "null";
        };
        auto currentRaw = EventSystem::get_current();
        auto* current = xc::quest::ui::safePtr(currentRaw);
        auto* ours = gSpectateEventSystem.isAlive() ? gSpectateEventSystem.ptr() : nullptr;
        out << "spectating=" << gIsSpectating << " pointersActive=" << gSpectatePointersActive
            << "\ncurrentEventSystem=" << (current ? describe(current) : std::string(holdsPointer(currentRaw) ? "DESTROYED OBJECT" : "null")) << " oursIsCurrent=" << (current && current == ours)
            << " ours=" << describe(ours) << " oursEnabled=" << (ours && ours->get_enabled());
        if (ours) {
            out << "\noursPath=";
            for (auto* t = ours->get_transform().ptr(); t; t = xc::quest::ui::safePtr(t->get_parent())) {
                out << "/" << static_cast<std::string>(t->get_name()) << (t->get_gameObject()->get_activeSelf() ? "" : "(off)");
            }
            out << " detached=" << gSpectateEsDetached;
        }
        if (auto* systems = EventSystem::getStaticF_m_EventSystems()) {
            out << "\neventSystems=" << systems->get_Count() << ":";
            for (int i = 0; i < systems->get_Count(); ++i) {
                auto item = systems->get_Item(i);
                auto* alive = xc::quest::ui::safePtr(item);
                out << " [" << i << "]" << (alive ? describe(alive) : std::string(holdsPointer(item) ? "DESTROYED OBJECT" : "null"));
            }
        }
        if (current) {
            auto* module = xc::quest::ui::safePtr(current->get_currentInputModule());
            out << "\ncurrentInputModule=" << className(module) << " " << describe(module);
        }
        if (gSpectateVrInputModule.isAlive()) {
            auto* module = gSpectateVrInputModule.ptr();
            out << "\nvrInputModule=" << describe(module) << " enabled=" << module->get_enabled()
                << " activeAndEnabled=" << module->get_isActiveAndEnabled()
                << " pointerIsOurs=" << (gSpectateVrPointer.isAlive() && xc::quest::ui::safePtr(module->_vrPointer) == gSpectateVrPointer.ptr());
        } else {
            out << "\nvrInputModule=none";
        }
        GlobalNamespace::VRController* controller = nullptr;
        if (gSpectateVrPointer.isAlive()) {
            auto* pointer = gSpectateVrPointer.ptr();
            controller = xc::quest::ui::safePtr(pointer->_lastSelectedVrController);
            auto* laser = xc::quest::ui::safePtr(pointer->_laserPointer);
            out << "\nvrPointer=" << describe(pointer) << " enabled=" << pointer->get_enabled()
                << " lastController=" << describe(controller)
                << " trigger=" << (controller ? controller->get_triggerValue() : -1.0f)
                << " laser=" << describe(laser);
            if (auto* data = pointer->_currentPointerData) {
                auto over = data->get_pointerCurrentRaycast().m_GameObject;
                out << " pointingOver=" << (xc::quest::ui::safePtr(over) ? static_cast<std::string>(over->get_name()) : std::string("nothing"));
            } else {
                out << " pointerData=null";
            }
        } else {
            out << "\nvrPointer=none";
        }
        if (resetPointerData && gSpectateVrPointer.isAlive()) {
            // Cleared here, set again by the game's next input frame: shows whether input frames run at all.
            gSpectateVrPointer->_currentPointerData = nullptr;
            out << "\npointerData cleared";
        }
        if (manualProcess && gSpectateVrInputModule.isAlive() && gSpectateVrPointer.isAlive()) {
            // One input frame by hand: an exception here is what would silently kill every frame's processing.
            try {
                gSpectateVrInputModule->Process();
                out << "\nmanualProcess=ok pointerDataAfter=" << (gSpectateVrPointer->_currentPointerData != nullptr);
            } catch (const std::exception& e) {
                out << "\nmanualProcess EXCEPTION: " << e.what();
            }
        }
        if (auto* raycasters = UnityEngine::EventSystems::RaycasterManager::GetRaycasters()) {
            out << "\nactiveRaycasters=" << raycasters->get_Count() << ":";
            for (int i = 0; i < raycasters->get_Count(); ++i) {
                auto* rc = xc::quest::ui::safePtr(raycasters->get_Item(i));
                out << " " << (rc ? className(rc) + "@" + describe(rc) : std::string("DEAD"));
            }
        }
        if (!gSpectateHudRoot.isAlive()) {
            out << "\nspectatorControls=none";
            return out.str();
        }
        auto hudRaycasters = gSpectateHudRoot->GetComponentsInChildren<VRUIControls::VRGraphicRaycaster*>(true);
        out << "\nhudRaycasters=" << (hudRaycasters ? static_cast<int>(hudRaycasters.size()) : 0);
        for (int i = 0; hudRaycasters && i < static_cast<int>(hudRaycasters.size()); ++i) {
            auto* rc = hudRaycasters[i];
            auto* canvas = rc->GetComponent<UnityEngine::Canvas*>();
            out << " {" << describe(rc) << " enabled=" << rc->get_enabled() << " activeAndEnabled=" << rc->get_isActiveAndEnabled()
                << " physics=" << (rc->_physicsRaycaster != nullptr) << " mask=" << rc->_blockingMask.get_value()
                << " canvasField=" << (xc::quest::ui::safePtr(rc->_canvas) != nullptr)
                << " canvasEnabled=" << (canvas && canvas->get_enabled())
                << " layer=" << rc->get_gameObject()->get_layer() << "}";
        }

        auto buttons = gSpectateHudRoot->GetComponentsInChildren<UnityEngine::UI::Button*>(true);
        auto* cam = xc::quest::ui::safePtr(UnityEngine::Camera::get_main());
        if (!ours || !buttons || !cam) {
            out << "\nrayTest skipped (eventSystem=" << (ours != nullptr) << " camera=" << (cam != nullptr) << ")";
            return out.str();
        }
        const UnityEngine::Vector3 eye = cam->get_transform()->get_position();
        out << "\neye=(" << eye.x << "," << eye.y << "," << eye.z << ")";
        for (int i = 0; i < static_cast<int>(buttons.size()); ++i) {
            auto* button = buttons[i];
            const UnityEngine::Vector3 target = button->get_transform()->get_position();
            UnityEngine::Vector3 dir{target.x - eye.x, target.y - eye.y, target.z - eye.z};
            const float len = std::sqrt(dir.x * dir.x + dir.y * dir.y + dir.z * dir.z);
            if (len < 0.001f) continue;
            dir = UnityEngine::Vector3{dir.x / len, dir.y / len, dir.z / len};
            out << "\nbutton '" << static_cast<std::string>(button->get_gameObject()->get_name()) << "' interactable="
                << button->IsInteractable() << " dist=" << len;
            UnityEngine::RaycastHit hit{};
            constexpr float kUiRayLengthM = 6.0f;
            constexpr int32_t kAllLayers = -1;
            if (UnityEngine::Physics::Raycast(eye, dir, byref(hit), kUiRayLengthM, kAllLayers)) {
                auto* collider = xc::quest::ui::safePtr(hit.get_collider());
                out << " collider=" << (collider ? static_cast<std::string>(collider->get_gameObject()->get_name()) : std::string("?"))
                    << "@" << hit.get_distance() << "m layer=" << (collider ? collider->get_gameObject()->get_layer() : -1);
            } else {
                out << " collider=none";
            }
            if (click && i == clickIndex) {
                const std::string before = spectateViewName(gMpSession->config().spectateView) + std::string("/") + spectateTargetName();
                button->OnPointerClick(UnityEngine::EventSystems::PointerEventData::New_ctor(ours));
                out << " CLICKED: " << before << " -> " << spectateViewName(gMpSession->config().spectateView) << "/" << spectateTargetName();
            }
            auto* data = UnityEngine::EventSystems::PointerEventData::New_ctor(ours);
            UnityEngine::EventSystems::RaycastResult ray{};
            ray.worldPosition = eye;
            ray.worldNormal = dir;
            data->set_pointerCurrentRaycast(ray);
            auto* results = System::Collections::Generic::List_1<UnityEngine::EventSystems::RaycastResult>::New_ctor();
            ours->RaycastAll(data, results);
            out << " uiHits=" << results->get_Count();
            for (int h = 0; h < results->get_Count() && h < 3; ++h) {
                auto res = results->get_Item(h);
                out << " [" << (xc::quest::ui::safePtr(res.m_GameObject) ? static_cast<std::string>(res.m_GameObject->get_name()) : std::string("null"))
                    << "@" << res.distance << "m]";
            }
        }
    } catch (const std::exception& e) {
        out << "\nspectate_probe exception: " << e.what();
    } catch (...) {
        out << "\nspectate_probe unknown exception";
    }
    return out.str();
}

std::string MultiplayerBridge::harnessAvatarProbe(bool start) noexcept {
    struct Probe {
        SafePtr<System::Threading::Tasks::Task_1<UnityW<BeatSaber::AvatarCore::Avatar>>> task;
        int64_t startedMs = 0;
        int64_t doneMs = -1;
        std::string result;
    };
    static std::vector<Probe> probes;
    std::ostringstream out;
    try {
        const int64_t nowMs = xc::multiplayer::MultiplayerSession::nowMonoMs();
        auto* col = (gAvatarSystemCollection.isHandleValid() && gAvatarSystemCollection.ptr())
                        ? gAvatarSystemCollection.ptr() : nullptr;
        if (start) {
            auto* sys = col ? findBeatAvatarSystem(col) : nullptr;
            if (!sys) return "no avatar system (anyAvatarCreated=" + std::string(gAnyAvatarCreatedDone ? "true" : "false") + ")";
            Probe probe;
            probe.startedMs = nowMs;
            probe.task = sys->InstantiateAvatar(BeatSaber::AvatarCore::AvatarDisplayContext::MultiplayerGameplay, 0, nullptr);
            probes.push_back(std::move(probe));
        }
        out << "probes=" << probes.size() << " anyAvatarCreated=" << (gAnyAvatarCreatedDone ? "true" : "false");
        for (std::size_t i = 0; i < probes.size(); ++i) {
            auto& probe = probes[i];
            if (probe.doneMs < 0 && probe.task.isHandleValid() && probe.task.ptr() && probe.task.ptr()->get_IsCompleted()) {
                auto* task = probe.task.ptr();
                probe.doneMs = nowMs - probe.startedMs;
                if (task->get_IsCompletedSuccessfully()) {
                    auto* avatar = xc::quest::ui::safePtr(task->get_Result());
                    probe.result = avatar ? "ok" : "null";
                    if (avatar) UnityEngine::Object::Destroy(avatar->get_gameObject());
                } else {
                    probe.result = "failed: " + taskFailureText(task);
                }
                probe.task = nullptr;
            }
            out << " | #" << i << " ";
            if (probe.doneMs >= 0) out << probe.result << " (seen after " << probe.doneMs << " ms)";
            else out << "pending " << (nowMs - probe.startedMs) << " ms status="
                     << (probe.task.isHandleValid() && probe.task.ptr() ? static_cast<int>(probe.task.ptr()->get_Status().value__) : -1);
        }
    } catch (const std::exception& e) {
        out << " exception: " << e.what();
    } catch (...) {
        out << " unknown exception";
    }
    return out.str();
}

void MultiplayerBridge::updateRemoteAvatars(bool inLevel) noexcept {
    reapAbandonedAvatarInstantiations();
    auto& avatarMap = inLevel ? gRemoteAvatars : gLobbyAvatars;
    if (!gMpSession || !gMpSession->config().showAvatars ||
        (inLevel && gIsSpectating && gMpSession->config().hideSpectateAvatars)) {
        if (!avatarMap.empty()) destroyAvatarMap(avatarMap);
        return;
    }
    auto snap = gMpSession->snapshot();
    if (!snap.inRoom) {
        if (!avatarMap.empty()) destroyAvatarMap(avatarMap);
        return;
    }

    const auto cfg = gMpSession->config();
    const int64_t nowMs = xc::multiplayer::MultiplayerSession::nowMonoMs();
    constexpr int64_t kStalePoseMs = 3000;
    const float dt = std::clamp(UnityEngine::Time::get_deltaTime(), 0.0f, 0.1f);
    const float lerpAlpha = 1.0f - std::exp(-28.0f * dt);
    auto mainCam = UnityEngine::Camera::get_main();

    // Build sorted player ID list for exact PC RingLayout parity!
    std::vector<int32_t> sortedIds;
    sortedIds.reserve(snap.players.size());
    std::unordered_set<int32_t> activeRemoteIds;
    for (const auto& p : snap.players) {
        sortedIds.push_back(p.info.playerId);
        if (p.info.playerId != snap.localPlayerId) {
            activeRemoteIds.insert(p.info.playerId);
        }
    }
    std::sort(sortedIds.begin(), sortedIds.end());

    // Prune players who left the room.
    for (auto it = avatarMap.begin(); it != avatarMap.end();) {
        if (activeRemoteIds.find(it->first) == activeRemoteIds.end()) {
            clearSingleAvatarObjects(it->second);
            it = avatarMap.erase(it);
        } else {
            ++it;
        }
    }

    auto* avatarCol = (gAvatarSystemCollection.isHandleValid() && gAvatarSystemCollection.ptr())
        ? gAvatarSystemCollection.ptr()
        : nullptr;
    const int32_t spectateTarget = (inLevel && gIsSpectating) ? gSpectateTargetId : 0;

    for (const auto& p : snap.players) {
        const int32_t pid = p.info.playerId;
        if (pid == snap.localPlayerId) continue;

        auto poseIt = gLatestPoses.find(pid);
        const bool fresh = (poseIt != gLatestPoses.end()) && ((nowMs - poseIt->second.monoMs) < kStalePoseMs);

        auto& av = avatarMap[pid];
        if (!av.root.isAlive()) {
            if (!fresh) continue;
            auto* root = UnityEngine::GameObject::New_ctor(
                (inLevel ? "XC_Avatar_" : "XC_LobbyAvatar_") + std::to_string(pid));
            if (!root) continue;
            if (inLevel) {
                // Place gameplay avatars directly into the active gameplay scene (NOT DontDestroyOnLoad)
                // so SaberTrail and its scene-owned SaberTrailRenderer unload atomically together on every
                // exit path (clear, fail, quit, host stop) — preventing SaberTrail::LateUpdate crashes!
                bool movedToGameScene = false;
                if (gAudioSync.isAlive()) {
                    try {
                        auto gameScene = gAudioSync->get_gameObject()->get_scene();
                        if (gameScene.IsValid() && gameScene.get_isLoaded()) {
                            UnityEngine::SceneManagement::SceneManager::MoveGameObjectToScene(root, gameScene);
                            movedToGameScene = true;
                        }
                    } catch (...) {
                    }
                }
                if (!movedToGameScene) {
                    UnityEngine::Object::DontDestroyOnLoad(root);
                }
            }

            // Head and hands are empty pivots that carry the smoothed pose; the visible body is always the
            // real Beat Saber avatar (updateRemoteGameAvatar), never a placeholder primitive.
            auto* headPivot = UnityEngine::GameObject::New_ctor("Head");
            if (headPivot) {
                headPivot->get_transform()->SetParent(root->get_transform(), false);
            }

            auto* leftPivot = UnityEngine::GameObject::New_ctor("LeftHand");
            UnityEngine::GameObject* leftSaberBar = nullptr;
            if (leftPivot) {
                leftPivot->get_transform()->SetParent(root->get_transform(), false);
                if (inLevel) {
                    // Thin fallback bar hidden immediately once real Beat Saber SaberModelController attaches!
                    leftSaberBar = createColoredPrimitive(UnityEngine::PrimitiveType::Cube, leftPivot->get_transform(),
                                                          UnityEngine::Vector3(0.035f, 0.035f, 1.00f),
                                                          UnityEngine::Color(0.95f, 0.16f, 0.20f, 0.95f),
                                                          UnityEngine::Vector3(0.0f, 0.0f, 0.50f));
                }
            }
            auto* rightPivot = UnityEngine::GameObject::New_ctor("RightHand");
            UnityEngine::GameObject* rightSaberBar = nullptr;
            if (rightPivot) {
                rightPivot->get_transform()->SetParent(root->get_transform(), false);
                if (inLevel) {
                    rightSaberBar = createColoredPrimitive(UnityEngine::PrimitiveType::Cube, rightPivot->get_transform(),
                                                           UnityEngine::Vector3(0.035f, 0.035f, 1.00f),
                                                           UnityEngine::Color(0.16f, 0.45f, 1.00f, 0.95f),
                                                           UnityEngine::Vector3(0.0f, 0.0f, 0.50f));
                }
            }

            // Occluded XC.UI WorldSpace Pill nametag — exact 1:1 port of PC RemoteAvatar.cs:
            // Plain WorldSpace Canvas with sortingOrder = -50 (NOT BSML::FloatingScreen which overrides sorting above menus),
            // ContentSizeFitter hugging [Platform Icon] [Name] | [Ping] cleanly behind all lobby menus & modals!
            auto* tagGo = UnityEngine::GameObject::New_ctor(StringW("XC.AvatarNameTag"));
            if (tagGo) {
                tagGo->set_layer(5);  // UI
                auto* tagRt = tagGo->AddComponent<UnityEngine::RectTransform*>();
                tagRt->SetParent(root->get_transform(), false);
                tagRt->set_sizeDelta(UnityEngine::Vector2(64.0f, 10.0f));
                tagRt->set_localScale(UnityEngine::Vector3(0.026f, 0.026f, 0.026f));

                if (auto* canvas = tagGo->AddComponent<UnityEngine::Canvas*>()) {
                    canvas->set_renderMode(UnityEngine::RenderMode::WorldSpace);
                    canvas->set_scaleFactor(1.0f);
                    canvas->set_referencePixelsPerUnit(10.0f);
                    canvas->set_overrideSorting(true);
                    canvas->set_sortingOrder(-50);
                }
                tagGo->AddComponent<UnityEngine::CanvasRenderer*>();
                if (auto* scaler = tagGo->AddComponent<UnityEngine::UI::CanvasScaler*>()) {
                    scaler->set_referencePixelsPerUnit(10.0f);
                    scaler->set_dynamicPixelsPerUnit(3.44f);
                }
                if (auto* curved = tagGo->AddComponent<HMUI::CurvedCanvasSettings*>()) {
                    curved->SetRadius(0.0f);
                }
                if (auto* group = tagGo->AddComponent<UnityEngine::CanvasGroup*>()) {
                    group->set_blocksRaycasts(false);
                    group->set_interactable(false);
                }

                const auto& pal = ui::XcTheme::current();
                auto* pillGo = UnityEngine::GameObject::New_ctor(StringW("Pill"));
                pillGo->set_layer(5);
                auto* pillRt = pillGo->AddComponent<UnityEngine::RectTransform*>();
                pillRt->SetParent(tagRt, false);
                pillRt->set_anchorMin(UnityEngine::Vector2(0.5f, 0.5f));
                pillRt->set_anchorMax(UnityEngine::Vector2(0.5f, 0.5f));
                pillRt->set_pivot(UnityEngine::Vector2(0.5f, 0.5f));
                pillRt->set_anchoredPosition(UnityEngine::Vector2(0.0f, 0.0f));

                if (auto* bg = pillGo->AddComponent<HMUI::ImageView*>()) {
                    if (auto* mat = ui::XcAssets::noGlowMaterial()) bg->set_material(mat);
                    bg->set_sprite(ui::XcAssets::filledRect(ui::XcRadius::Pill));
                    bg->set_type(UnityEngine::UI::Image_Type::Sliced);
                    bg->set_pixelsPerUnitMultiplier(1.0f);
                    bg->set_color(UnityEngine::Color(0.10f, 0.16f, 0.25f, 0.94f));
                    bg->set_raycastTarget(false);
                }

                auto* borderGo = UnityEngine::GameObject::New_ctor(StringW("Border"));
                borderGo->set_layer(5);
                auto* borderRt = borderGo->AddComponent<UnityEngine::RectTransform*>();
                borderRt->SetParent(pillRt, false);
                ui::stretchToParent(borderRt, 0.0f, 0.0f, 0.0f, 0.0f);
                if (auto* bLe = borderGo->AddComponent<UnityEngine::UI::LayoutElement*>()) {
                    bLe->set_ignoreLayout(true);
                }
                if (auto* border = borderGo->AddComponent<HMUI::ImageView*>()) {
                    if (auto* mat = ui::XcAssets::noGlowMaterial()) border->set_material(mat);
                    border->set_sprite(ui::XcAssets::outlineRect(ui::XcRadius::Pill));
                    border->set_type(UnityEngine::UI::Image_Type::Sliced);
                    border->set_pixelsPerUnitMultiplier(1.0f);
                    border->set_color(ui::withAlpha(pal.accentSecondary, 0.58f));
                    border->set_raycastTarget(false);
                }

                if (auto* hlg = pillGo->AddComponent<UnityEngine::UI::HorizontalLayoutGroup*>()) {
                    hlg->set_padding(UnityEngine::RectOffset::New_ctor(4, 4, 2, 2));
                    hlg->set_spacing(1.8f);
                    hlg->set_childAlignment(UnityEngine::TextAnchor::MiddleCenter);
                    hlg->set_childControlWidth(true);
                    hlg->set_childControlHeight(true);
                    hlg->set_childForceExpandWidth(false);
                    hlg->set_childForceExpandHeight(false);
                }
                if (auto* csf = pillGo->AddComponent<UnityEngine::UI::ContentSizeFitter*>()) {
                    csf->set_horizontalFit(UnityEngine::UI::ContentSizeFitter_FitMode::PreferredSize);
                    csf->set_verticalFit(UnityEngine::UI::ContentSizeFitter_FitMode::PreferredSize);
                }

                ui::XcIconId platIcon = ui::XcIconId::User;
                const bool isOculus = (p.info.platform == xc::protocol::Platform::Oculus);
                if (isOculus) platIcon = ui::XcIconId::Meta;
                else if (p.info.platform == xc::protocol::Platform::Steam) platIcon = ui::XcIconId::Steam;
                ui::createIcon(pillRt, platIcon, 3.4f, [isOculus](const ui::XcPalette& tp) {
                    return isOculus ? tp.accentSecondary : tp.textSecondary;
                });

                auto* txt = ui::createText(pillRt, p.info.name.empty() ? ("Player " + std::to_string(pid)) : p.info.name,
                                           ui::XcTextStyle::Label, TMPro::TextAlignmentOptions::MidlineLeft,
                                           [](const ui::XcPalette& tp) { return tp.textPrimary; }, false, false);
                if (txt) {
                    txt->set_fontSize(3.6f);
                    txt->set_fontStyle(TMPro::FontStyles::Bold);
                    txt->set_enableWordWrapping(false);
                    txt->set_overflowMode(TMPro::TextOverflowModes::Overflow);
                    av.nameTag = txt;
                }

                auto* divGo = UnityEngine::GameObject::New_ctor(StringW("PingDivider"));
                divGo->set_layer(5);
                auto* divRt = divGo->AddComponent<UnityEngine::RectTransform*>();
                divRt->SetParent(pillRt, false);
                ui::setLayoutSize(divGo, 0.35f, 0.35f, 0.0f, 3.4f, 3.4f, 0.0f);
                if (auto* divImg = divGo->AddComponent<HMUI::ImageView*>()) {
                    if (auto* mat = ui::XcAssets::noGlowMaterial()) divImg->set_material(mat);
                    divImg->set_sprite(ui::XcAssets::whiteSquare());
                    divImg->set_color(ui::withAlpha(pal.border, 0.65f));
                    divImg->set_raycastTarget(false);
                }
                divGo->SetActive(false);
                av.pingDivider = divGo;

                auto* pTxt = ui::createText(pillRt, "", ui::XcTextStyle::Caption, TMPro::TextAlignmentOptions::MidlineLeft,
                                            [](const ui::XcPalette& tp) { return tp.textSecondary; }, false, false);
                if (pTxt) {
                    pTxt->set_fontSize(3.2f);
                    pTxt->set_enableWordWrapping(false);
                    pTxt->set_overflowMode(TMPro::TextOverflowModes::Overflow);
                    pTxt->get_gameObject()->SetActive(false);
                    av.pingTag = pTxt;
                }

                UnityEngine::UI::LayoutRebuilder::ForceRebuildLayoutImmediate(pillRt);
                av.namePillRect = pillRt;
                av.lastPingShown = -1;
                av.nameScreenRoot = tagGo;
            }

            av.root = root;
            if (headPivot) av.head = headPivot->get_transform();
            if (leftPivot) av.leftHand = leftPivot->get_transform();
            if (rightPivot) av.rightHand = rightPivot->get_transform();
            av.fallbackLeftSaberBar = leftSaberBar;
            av.fallbackRightSaberBar = rightSaberBar;
            av.sabersRequested = false;
            av.createdMonoMs = nowMs;
            av.playerName = p.info.name.empty() ? ("Player " + std::to_string(pid)) : p.info.name;
            av.gameAvatarAttached = false;
            av.appliedLookHash = 0;
        }

        // In gameplay: attach Beat Saber's REAL SaberModelController + SaberTrail (retries for 2.5s during scene init, exact PC RemoteAvatar.cs!).
        if (inLevel && !av.hasGameSabers() &&
            (!av.sabersRequested || (nowMs - av.createdMonoMs) <= 2500)) {
            if (!av.leftSaberModel.isAlive() && av.leftHand.isAlive()) {
                if (gSaberModels.createSaber(true, av.leftHand.ptr(), av.leftSaberModel)) {
                    if (av.fallbackLeftSaberBar.isAlive()) {
                        av.fallbackLeftSaberBar->SetActive(false);
                    }
                }
            }
            if (!av.rightSaberModel.isAlive() && av.rightHand.isAlive()) {
                if (gSaberModels.createSaber(false, av.rightHand.ptr(), av.rightSaberModel)) {
                    if (av.fallbackRightSaberBar.isAlive()) {
                        av.fallbackRightSaberBar->SetActive(false);
                    }
                }
            }
            av.sabersRequested = true;
        }

        {
            auto lookIt = snap.avatarLooks.find(pid);
            updateRemoteGameAvatar(av, avatarCol, lookIt != snap.avatarLooks.end() ? &lookIt->second : nullptr,
                                   inLevel, nowMs);
        }

        if (av.root.isAlive()) {
            if (av.root->get_activeSelf() != fresh) {
                av.root->SetActive(fresh);
            }
        }
        if (!fresh || !av.root.isAlive()) continue;

        // Place using exact PC RingLayout (watched player always stays centered ON the platform at 0,0,0!).
        UnityEngine::Vector3 anchorPos(0.0f, 0.0f, 0.0f);
        UnityEngine::Quaternion anchorRot = UnityEngine::Quaternion::get_identity();
        if (inLevel && pid == spectateTarget) {
            anchorPos = UnityEngine::Vector3(0.0f, 0.0f, 0.0f);
            anchorRot = UnityEngine::Quaternion::get_identity();
        } else if (inLevel) {
            auto [pos, rot] = computeLevelAnchor(cfg.arenaLayout, sortedIds, snap.localPlayerId, pid);
            anchorPos = pos;
            anchorRot = rot;
        } else {
            auto [pos, rot] = computeLobbyAnchor(sortedIds, snap.localPlayerId, pid);
            anchorPos = pos;
            anchorRot = rot;
        }
        av.root->get_transform()->set_position(anchorPos);
        av.root->get_transform()->set_rotation(anchorRot);

        // In POV spectating, hide the watched player's head/body & nametag so they never clip your visor
        // while keeping their swinging red & blue sabers visible!
        const bool hideBodyForPov =
            (inLevel && pid == spectateTarget && cfg.spectateView == xc::multiplayer::SpectateViewMode::Pov);
        if (av.head.isAlive() && av.head->get_gameObject()->get_activeSelf() == hideBodyForPov) {
            av.head->get_gameObject()->SetActive(!hideBodyForPov);
        }
        if (av.gameAvatar.isAlive() && av.gameAvatar->get_gameObject()->get_activeSelf() == hideBodyForPov) {
            av.gameAvatar->get_gameObject()->SetActive(!hideBodyForPov);
        }
        if (av.nameScreenRoot.isAlive() && av.nameScreenRoot->get_activeSelf() == hideBodyForPov) {
            av.nameScreenRoot->SetActive(!hideBodyForPov);
        }

        // Live side-by-side play & lobby use real-time poses; spectating target uses ReplayDelaySec buffer!
        xc::protocol::PlayerPose pose = poseIt->second.pose;
        if (inLevel && pid == spectateTarget) {
            tryGetDelayedPose(pid, cfg.replayDelaySec, nowMs, pose);
        }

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

        // Drive the real Beat Saber multiplayer avatar from smoothed head & hand transforms!
        if (av.head.isAlive() && av.leftHand.isAlive() && av.rightHand.isAlive()) {
            const auto hp = av.head->get_localPosition();
            const auto hr = av.head->get_localRotation();
            const auto lp = av.leftHand->get_localPosition();
            const auto lr = av.leftHand->get_localRotation();
            const auto rp = av.rightHand->get_localPosition();
            const auto rr = av.rightHand->get_localRotation();
            if (av.gameAvatarPose.isAlive()) {
                av.gameAvatarPose->UpdateTransforms(hp, lp, rp, hr, lr, rr);
            } else if (av.gameAvatar.isAlive()) {
                BeatSaber::AvatarCore::AvatarPoseData pd(
                    UnityEngine::Pose(hp, hr),
                    UnityEngine::Pose(lp, lr),
                    UnityEngine::Pose(rp, rr));
                av.gameAvatar->UpdateAvatarFromPose(pd);
            }
        }
        if (inLevel) {
            av.leftSaberModel.update();
            av.rightSaberModel.update();
        }

        if (av.pingTag.isAlive()) {
            int pingVal = 0;
            if (auto pit = snap.playerPingsMs.find(pid); pit != snap.playerPingsMs.end()) {
                pingVal = static_cast<int>(pit->second);
            }
            if (pingVal != av.lastPingShown) {
                av.lastPingShown = pingVal;
                const bool showPing = pingVal > 0;
                const auto& pal = ui::XcTheme::current();
                if (av.pingDivider.isAlive() && av.pingDivider->get_activeSelf() != showPing) {
                    av.pingDivider->SetActive(showPing);
                }
                if (av.pingTag->get_gameObject()->get_activeSelf() != showPing) {
                    av.pingTag->get_gameObject()->SetActive(showPing);
                }
                if (showPing) {
                    av.pingTag->set_text(StringW(std::to_string(pingVal) + "ms"));
                    av.pingTag->set_color(pingVal < 60 ? pal.success : (pingVal < 120 ? pal.warning : pal.danger));
                }
                if (av.namePillRect.isAlive()) {
                    UnityEngine::UI::LayoutRebuilder::ForceRebuildLayoutImmediate(av.namePillRect.ptr());
                }
            }
        }

        if (av.nameScreenRoot.isAlive() && av.head.isAlive()) {
            auto headWorld = av.head->get_position();
            auto nameTr = av.nameScreenRoot->get_transform();
            nameTr->set_position(UnityEngine::Vector3(headWorld.x, headWorld.y + 0.56f, headWorld.z));
            if (mainCam) {
                auto camPos = mainCam->get_transform()->get_position();
                auto tagPos = nameTr->get_position();
                UnityEngine::Vector3 dir(tagPos.x - camPos.x, tagPos.y - camPos.y, tagPos.z - camPos.z);
                if (dir.x * dir.x + dir.y * dir.y + dir.z * dir.z > 0.0001f) {
                    nameTr->set_rotation(UnityEngine::Quaternion::LookRotation(dir));
                }
            }
        }

        if (!inLevel) continue;

        // Real 1:1 PC PlayerLane + LaneNotes (rails + Beat Saber note models + walls + dynamic spectate-target toggling!).
        const bool wantLane = (cfg.arenaLayout == xc::protocol::PlayerLayout::Lanes && pid != spectateTarget);
        if (wantLane && !av.playerLane.isAttached() && av.root.isAlive()) {
            av.playerLane.attach(av.root->get_transform().ptr(), &gLaneNoteSource);
        }
        if (av.playerLane.isAttached()) {
            av.playerLane.setVisible(wantLane);
            if (wantLane) {
                av.playerLane.alignWithLocalTrack();
                if (auto evIt = gIncomingNoteEvents.find(pid); evIt != gIncomingNoteEvents.end() && !evIt->second.empty()) {
                    av.playerLane.addNoteEvents(evIt->second);
                    evIt->second.clear();
                }
                int32_t remoteMisses = -1;
                if (auto sit = snap.liveScores.find(pid); sit != snap.liveScores.end()) {
                    remoteMisses = sit->second.misses;
                }
                const float laneSongTime = gAudioSync.isAlive()
                                               ? std::max(0.0f, gAudioSync->songTime - cfg.replayDelaySec * gLevelTimeScale)
                                               : 0.0f;
                av.playerLane.update(laneSongTime, remoteMisses, cfg.showOtherPlayersNotes);
            } else {
                if (auto evIt = gIncomingNoteEvents.find(pid); evIt != gIncomingNoteEvents.end()) {
                    evIt->second.clear();
                }
            }
        }
    }
}

void MultiplayerBridge::tickGameplay() noexcept {
    int64_t nowMs = xc::multiplayer::MultiplayerSession::nowMonoMs();

    if (gIsSpectating && gGameplaySceneLoaded) {
        ensureSpectatorRigAttached();
        applySpectatorRigView();
        ensureSpectatorPointersEnabled();
    }

    // Spectator mode: disable & hide local player's own sabers (never remote avatars' sabers!) during startup window.
    if (gIsSpectating && nowMs < gSpectateHideSabersUntilMs && nowMs >= gSpectateNextHideCheckMs) {
        gSpectateNextHideCheckMs = nowMs + 400;
        try {
            if (!gSaberManager.isAlive()) {
                gSaberManager = UnityEngine::Object::FindObjectOfType<GlobalNamespace::SaberManager*>();
            }
            bool disabledViaManager = false;
            int hiddenOwn = 0;
            if (gSaberManager.isAlive()) {
                gSaberManager->set_disableSabers(true);
                disabledViaManager = true;
                auto hideUnderSaber = [&hiddenOwn](UnityW<GlobalNamespace::Saber> saberW) {
                    auto* s = xc::quest::ui::safePtr(saberW);
                    if (!s) return;
                    auto models = s->GetComponentsInChildren<GlobalNamespace::SaberModelController*>(true);
                    if (models) {
                        for (int i = 0; i < static_cast<int>(models.size()); ++i) {
                            if (auto* m = models[i]) {
                                m->get_gameObject()->SetActive(false);
                                ++hiddenOwn;
                            }
                        }
                    }
                };
                hideUnderSaber(gSaberManager->_leftSaber);
                hideUnderSaber(gSaberManager->_rightSaber);
            }
            if (hiddenOwn < 2) {
                auto models = UnityEngine::Object::FindObjectsOfType<GlobalNamespace::SaberModelController*>();
                if (models) {
                    for (int i = 0; i < static_cast<int>(models.size()); ++i) {
                        auto* m = models[i];
                        if (!m) continue;
                        if (m->GetComponentInParent<GlobalNamespace::Saber*>() != nullptr) {
                            m->get_gameObject()->SetActive(false);
                            ++hiddenOwn;
                        }
                    }
                }
            }
            if (disabledViaManager && (hiddenOwn >= 2 || nowMs + 500 >= gSpectateHideSabersUntilMs)) {
                gSpectateHideSabersUntilMs = 0;
                MLog.info("Spectator mode: disabled local sabers via SaberManager (hiddenModels={})", hiddenOwn);
            }
        } catch (...) {
        }
    }

    // Re-enable sabers the exact frame Beat Saber finishes closing the multiplayer pause menu (never while spectating).
    if (gSabersDisabledByPause && gPauseController.isAlive() &&
        gPauseController->_paused == GlobalNamespace::PauseController_PauseState::Playing) {
        gSabersDisabledByPause = false;
        if (gSaberManager.isAlive() && !gIsSpectating) {
            gSaberManager->set_disableSabers(false);
            MLog.info("Multiplayer pause menu closed -> sabers re-enabled");
        }
    }

    const float levelStartRoundSec = (gLevelTimeScale > 0.0f) ? (gLevelStartSongTime / gLevelTimeScale) : 0.0f;

    // Trigger countdown if LevelStart arrived right before scene/hold finished (not for Jump-In or Spectating).
    if (gWaitingForStart && !gSongStarted && gLocalStartMonoMs > 0 && !gCountdownTriggered &&
        !gIsSpectating && levelStartRoundSec <= 0.0f) {
        gCountdownTriggered = true;
        float remSec = static_cast<float>(gLocalStartMonoMs - nowMs) / 1000.0f;
        startIntroCountdown(remSec);
    }

    // Release the held GameSongController at the exact synchronized round/jump-in/spectate instant!
    if (gWaitingForStart && !gSongStarted && gSongHeld && gLocalStartMonoMs > 0) {
        const int64_t releaseMonoMs =
            gLocalStartMonoMs + static_cast<int64_t>(levelStartRoundSec * 1000.0f);
        const bool spectateEarlyReady = gIsSpectating && gGameplaySceneLoaded && gAudioSync.isAlive();
        if (nowMs >= releaseMonoMs || spectateEarlyReady) {
            hideWaitingBanner();
            gSongStarted = true;
            gWaitingForStart = false;
            gNextDriftCheckMonoMs = nowMs + (gIsSpectating ? 1000 : 2500);
            float roundSec = static_cast<float>(nowMs - gLocalStartMonoMs) / 1000.0f;
            if (gIsSpectating) {
                const float minOffset = -(gLevelStartSongTime / std::max(0.01f, gLevelTimeScale));
                const float targetOffset = std::max(minOffset, gHeldStartOffsetSec + (roundSec - levelStartRoundSec));
                if (gGameSongController.isAlive()) {
                    gGameSongController->StartSong(targetOffset);
                    MLog.info("Spectator fast-sync song start released (levelStart={:.2f}s, targetOffset={:.2f}s)",
                              levelStartRoundSec, targetOffset);
                } else if (gAudioSync.isAlive()) {
                    gAudioSync->StartSong(targetOffset);
                    MLog.info("Spectator fast-sync song start released via AudioSync fallback (targetOffset={:.2f}s)!",
                              targetOffset);
                }
            } else {
                float lateBySec = std::max(0.0f, roundSec - levelStartRoundSec);
                if (gGameSongController.isAlive()) {
                    gGameSongController->StartSong(gHeldStartOffsetSec + lateBySec);
                    MLog.info("Synchronized song start released (spectating=false, levelStart={:.1f}s, lateBy={:.0f}ms)",
                              levelStartRoundSec, lateBySec * 1000.0f);
                } else if (gAudioSync.isAlive()) {
                    gAudioSync->StartSong(gHeldStartOffsetSec + lateBySec);
                    MLog.info("Synchronized song start released via AudioSync fallback!");
                }
            }
        }
    }

    // Drain queued spectator note cut events at exact local noteTime (discarding events > 0.6s stale).
    if (gIsSpectating && gSongStarted && gAudioSync.isAlive() && !gPendingReplayNotes.empty()) {
        const float localSongTime = gAudioSync->songTime;
        for (auto it = gPendingReplayNotes.begin(); it != gPendingReplayNotes.end();) {
            if (localSongTime > it->noteTimeSec + 0.6f) {
                it = gPendingReplayNotes.erase(it);
            } else if (localSongTime >= it->noteTimeSec - 0.02f) {
                if (replayNoteEvent(*it)) {
                    it = gPendingReplayNotes.erase(it);
                } else {
                    ++it;
                }
            } else {
                ++it;
            }
        }
    }

    // Keep animating READY / SET / GO even after song start so GO! finishes cleanly!
    if (gCountdown.active) {
        tickIntroCountdown(nowMs);
    }

    // Drift resync check (1000 ms / 0.045s with cut-delay bias while spectating; 2000 ms / 0.03s playing — exact PC RoundGameplayController!)
    // using Beat Saber's exact SeekTo invariant:
    // AudioTimeSyncController.SeekTo(offset) sets _songTime = _startSongTime + offset * timeScale.
    if (gSongStarted && gLocalStartMonoMs > 0 && nowMs >= gNextDriftCheckMonoMs &&
        gAudioSync.isAlive() && gGameSongController.isAlive() &&
#ifdef XC_BS_1_45_3
        gAudioSync->state == GlobalNamespace::IAudioTimeSource_State::Playing) {
#else
        gAudioSync->state == GlobalNamespace::AudioTimeSyncController_State::Playing) {
#endif
        const int64_t checkIntervalMs = gIsSpectating ? 1000 : 2000;
        const float driftThresholdSec = gIsSpectating ? 0.045f : 0.03f;
        gNextDriftCheckMonoMs = nowMs + checkIntervalMs;
        float roundSec = static_cast<float>(nowMs - gLocalStartMonoMs) / 1000.0f;
        float biasSec = gIsSpectating ? gSpectateClockBiasSec : 0.0f;
        float expected =
            gLevelStartSongTime + (gHeldStartOffsetSec + roundSec - levelStartRoundSec) * gLevelTimeScale - biasSec;
        float driftSec = (gAudioSync->songTime - expected) / gLevelTimeScale;
        if (std::fabs(driftSec) > driftThresholdSec && (gIsSpectating || (roundSec - levelStartRoundSec) > 0.5f)) {
            const float minOffset = -(gLevelStartSongTime / std::max(0.01f, gLevelTimeScale));
            float seekOffset = std::max(
                minOffset,
                gHeldStartOffsetSec + (roundSec - levelStartRoundSec) - (biasSec / gLevelTimeScale));
            gGameSongController->SeekTo(seekOffset);
            MLog.info("Resynced song clock (spectating={}, drift={:.0f} ms, bias={:.0f} ms)",
                      gIsSpectating, driftSec * 1000.0f, biasSec * 1000.0f);
        }
    }

    if (!gIsSpectating) {
        int scoreIntervalMs = std::max(100, 1000 / std::max(1, gMpSession->config().scoreSendRateHz));
        if (gSongStarted && gScoreController.isAlive() && (nowMs - gLastScoreSendMs) >= scoreIntervalMs) {
            gLastScoreSendMs = nowMs;
            xc::protocol::ScoreSnapshot s;
            s.score = gScoreController->modifiedScore;
            s.accuracyBasisPoints = computeLocalAccuracyBasisPoints();
            gLastLocalAccuracyBp = s.accuracyBasisPoints;
            s.misses = gLocalMisses;
            if (gComboController.isAlive()) {
                s.combo = gComboController->_combo;
            }
            if (gEnergyCounter.isAlive()) {
                s.energyPercent = static_cast<uint8_t>(std::clamp(static_cast<int>(gEnergyCounter->energy * 100.0f), 0, 100));
            }
            auto curSnap = gMpSession->snapshot();
            if (curSnap.roundStartTimeServerMs > 0) {
                s.songTimeMs = static_cast<int32_t>(
                    std::clamp<int64_t>(gMpSession->serverTimeMs() - curSnap.roundStartTimeServerMs, 0, INT32_MAX));
            } else if (gAudioSync.isAlive()) {
                s.songTimeMs = static_cast<int32_t>(std::max(0.0f, gAudioSync->songTime * 1000.0f));
            }
            gMpSession->sendScore(s);
        }

        if (!gPendingNoteEvents.empty() && (nowMs - gLastNoteEventsSendMs) >= 35) {
            gLastNoteEventsSendMs = nowMs;
            gMpSession->sendNoteEvents(gPendingNoteEvents);
            gPendingNoteEvents.clear();
        }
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

    if (gGameplaySceneLoaded) {
        updateRemoteAvatars(true);
    }

    if (nowMs - gLastHudUpdateMs >= 250) {
        gLastHudUpdateMs = nowMs;
        updateLiveLeaderboardHud();
    }
}

}  // namespace xc::quest
