#include "quest/xc_lobby_audio.hpp"

#include <atomic>
#include <exception>
#include <string>

#include "GlobalNamespace/MultiplayerIntroCountdown.hpp"
#include "System/Object.hpp"
#include "UnityEngine/AddressableAssets/Addressables.hpp"
#include "UnityEngine/AsyncOperation.hpp"
#include "UnityEngine/AudioClip.hpp"
#include "UnityEngine/AudioDataLoadState.hpp"
#include "UnityEngine/AudioSource.hpp"
#include "UnityEngine/GameObject.hpp"
#include "UnityEngine/HideFlags.hpp"
#include "UnityEngine/Object.hpp"
#include "UnityEngine/ResourceManagement/AsyncOperations/AsyncOperationHandle.hpp"
#include "UnityEngine/ResourceManagement/AsyncOperations/AsyncOperationHandle_1.hpp"
#include "UnityEngine/ResourceManagement/AsyncOperations/AsyncOperationStatus.hpp"
#include "UnityEngine/ResourceManagement/ResourceProviders/SceneInstance.hpp"
#include "UnityEngine/Resources.hpp"
#include "UnityEngine/SceneManagement/LoadSceneMode.hpp"
#ifdef XC_BS_1_45_3
#include "UnityEngine/SceneManagement/LoadSceneParameters.hpp"
#include "UnityEngine/SceneManagement/LocalPhysicsMode.hpp"
#endif
#include "UnityEngine/SceneManagement/Scene.hpp"
#include "UnityEngine/SceneManagement/UnloadSceneOptions.hpp"
#include "Zenject/RunnableContext.hpp"
#include "Zenject/SceneContext.hpp"
#include "quest/bs_compat.hpp"
#include "paper2_scotland2/shared/logger.hpp"

namespace xc::quest {
namespace {

constexpr auto ALog = Paper::ConstLoggerContext("XC.LobbyAudio");

constexpr const char* kGongKey = "Assets/Audio/SFX/Multiplayer/MultiplayerLobbyGong.wav";
constexpr const char* kMultiplayerGameplaySceneKey = "MultiplayerGameplay";
constexpr const char* kMultiplayerGameplaySceneName = "MultiplayerGameplay";

std::atomic<bool> gSuppressMultiplayerSceneContext{false};

template <typename T>
inline T* safeUnityPtr(UnityW<T> w) noexcept {
    return w ? w.ptr() : nullptr;
}

template <typename T>
inline void rootAsyncHandle(
    const UnityEngine::ResourceManagement::AsyncOperations::AsyncOperationHandle_1<T>& handle,
    SafePtr<System::Object>& opRoot,
    SafePtr<Il2CppString>& locRoot) noexcept {
    opRoot = reinterpret_cast<System::Object*>(handle.m_InternalOp);
    locRoot = toIl2CppString(handle.m_LocationName);
}

inline void clearAsyncHandleRoots(SafePtr<System::Object>& opRoot,
                                  SafePtr<Il2CppString>& locRoot) noexcept {
    opRoot = nullptr;
    locRoot = nullptr;
}

template <typename T>
inline UnityEngine::ResourceManagement::AsyncOperations::AsyncOperationHandle toUntypedHandle(
    UnityEngine::ResourceManagement::AsyncOperations::AsyncOperationHandle_1<T> handle) {
    return UnityEngine::ResourceManagement::AsyncOperations::AsyncOperationHandle_1<T>::
        op_Implicit___UnityEngine__ResourceManagement__AsyncOperations__AsyncOperationHandle(handle);
}

std::string clipNameOrNull(const SafePtrUnity<UnityEngine::AudioClip>& clip) noexcept {
    try {
        if (clip.isAlive()) {
            if (auto n = clip->get_name()) {
                return static_cast<std::string>(n);
            }
        }
    } catch (...) {
    }
    return "null";
}

// Note: In Beat Saber 1.40.8 Quest, Zenject::SceneContext::Awake (0x4b2912c) is a 4-byte single-instruction
// tail-call to Zenject::RunnableContext::Initialize (0x4b25a58, size 0x9c), immediately followed by
// SceneContext::Validate (0x4b29130). Hooking RunnableContext::Initialize safely intercepts SceneContext::Awake
// (and any GameObjectContext inside MultiplayerGameplay) without overwriting adjacent code under And64InlineHook.
MAKE_HOOK_MATCH(RunnableContext_Initialize,
                &Zenject::RunnableContext::Initialize,
                void,
                Zenject::RunnableContext* self) {
    if (gSuppressMultiplayerSceneContext.load(std::memory_order_acquire) && self) {
        try {
            if (auto* go = safeUnityPtr(self->get_gameObject())) {
                auto scene = go->get_scene();
                if (scene.IsValid()) {
                    if (auto name = scene.get_name()) {
                        if (static_cast<std::string>(name) == kMultiplayerGameplaySceneName) {
                            return;
                        }
                    }
                }
            }
        } catch (...) {
        }
    }
    RunnableContext_Initialize(self);
}

}  // namespace

QuestLobbyAudio& QuestLobbyAudio::instance() noexcept {
    static QuestLobbyAudio inst;
    return inst;
}

void QuestLobbyAudio::installHooks() noexcept {
    if (hooksInstalled_) return;
    hooksInstalled_ = true;
    try {
        INSTALL_HOOK(ALog, RunnableContext_Initialize);
    } catch (const std::exception& e) {
        ALog.error("Failed to install RunnableContext::Initialize guard hook: {}", e.what());
        hooksInstalled_ = false;
    } catch (...) {
        hooksInstalled_ = false;
    }
}

void QuestLobbyAudio::syncLobbyStartStage(xc::protocol::StartStage stage,
                                          bool inRoom,
                                          bool inGameplay) noexcept {
    try {
        const bool activeCountdown = inRoom && !inGameplay && (stage == xc::protocol::StartStage::Countdown);
        const bool wasActiveCountdown =
            lastInRoom_ && !lastInGameplay_ && (lastStage_ == xc::protocol::StartStage::Countdown);

        lastStage_ = stage;
        lastInRoom_ = inRoom;
        lastInGameplay_ = inGameplay;

        if (activeCountdown && !wasActiveCountdown) {
            ++gongPlayGen_;
            pendingGongGen_ = gongPlayGen_;
            if (gongClip_.isAlive()) {
                pendingGongGen_ = 0;
                playGongClipNow();
            } else if (!gongHandleActive_) {
                releaseGongHandle();
                Il2CppString* keyStr = toIl2CppString(StringW(kGongKey));
                auto* keyObj = reinterpret_cast<System::Object*>(keyStr);
                gongHandle_ = UnityEngine::AddressableAssets::Addressables::LoadAssetAsync<UnityEngine::AudioClip*>(keyObj);
                rootAsyncHandle(gongHandle_, gongHandleOpRoot_, gongHandleLocRoot_);
                gongHandleValid_ = true;
                gongHandleActive_ = true;
            }
        } else if (!activeCountdown && (wasActiveCountdown || pendingGongGen_ != 0)) {
            stopStartGong();
        }
    } catch (const std::exception& e) {
        ALog.warn("Start gong failed: {}", e.what());
        gongHandleActive_ = false;
    } catch (...) {
        gongHandleActive_ = false;
    }
}

void QuestLobbyAudio::stopStartGong() noexcept {
    ++gongPlayGen_;
    pendingGongGen_ = 0;
    try {
        if (gongSource_.isAlive() && gongSource_->get_isPlaying()) {
            gongSource_->Stop();
            ALog.info("Start gong stopped.");
        }
    } catch (...) {
    }
}

void QuestLobbyAudio::playGongClipNow() noexcept {
    try {
        if (!gongClip_.isAlive()) return;
        if (!gongSource_.isAlive()) {
            if (gongSourceGo_.isAlive()) {
                UnityEngine::Object::Destroy(gongSourceGo_.ptr());
                gongSourceGo_.clear();
            }
            auto* go = UnityEngine::GameObject::New_ctor("XcLobbySounds");
            if (!go) return;
            UnityEngine::Object::DontDestroyOnLoad(go);
            auto* src = go->AddComponent<UnityEngine::AudioSource*>();
            if (!src) {
                UnityEngine::Object::Destroy(go);
                return;
            }
            src->set_spatialBlend(0.0f);  // 2D UI sound, not positional
            gongSourceGo_ = go;
            gongSource_ = src;
        }

        gongSource_->Stop();
        gongSource_->set_clip(gongClip_.ptr());
        gongSource_->Play();
        ALog.info("Start gong played.");
    } catch (const std::exception& e) {
        ALog.warn("Start gong playback failed: {}", e.what());
    } catch (...) {
    }
}

void QuestLobbyAudio::releaseGongHandle() noexcept {
    try {
        if (gongHandleValid_ && gongHandle_.IsValid()) {
            UnityEngine::AddressableAssets::Addressables::Release(toUntypedHandle(gongHandle_));
        }
    } catch (...) {
    }
    gongHandleActive_ = false;
    gongHandleValid_ = false;
    gongHandle_ = {};
    clearAsyncHandleRoots(gongHandleOpRoot_, gongHandleLocRoot_);
}

void QuestLobbyAudio::tickGongHandle() noexcept {
    if (!gongHandleActive_) return;
    try {
        if (!gongHandleValid_ || !gongHandle_.IsValid()) {
            gongHandleActive_ = false;
            gongHandleValid_ = false;
            return;
        }
        if (!gongHandle_.get_IsDone()) {
            return;
        }

        gongHandleActive_ = false;
        if (gongHandle_.get_Status() ==
            UnityEngine::ResourceManagement::AsyncOperations::AsyncOperationStatus::Succeeded) {
            auto* clip = gongHandle_.get_Result();
            if (clip) {
                gongClip_ = clip;
                preserveClip(gongClip_);
                releaseGongHandle();
                if (pendingGongGen_ != 0 && pendingGongGen_ == gongPlayGen_) {
                    pendingGongGen_ = 0;
                    playGongClipNow();
                }
                return;
            }
        }

        ALog.warn("Start gong Addressables load did not succeed.");
        releaseGongHandle();
    } catch (const std::exception& e) {
        ALog.warn("Start gong poll exception: {}", e.what());
        releaseGongHandle();
    } catch (...) {
        releaseGongHandle();
    }
}

bool QuestLobbyAudio::hasOriginalCountdownAudio() const noexcept {
    return readyClip_.isAlive() && setClip_.isAlive() && goClip_.isAlive();
}

UnityEngine::AudioClip* QuestLobbyAudio::buildUpClip() const noexcept {
    return buildUpClip_.isAlive() ? buildUpClip_.ptr() : nullptr;
}

UnityEngine::AudioClip* QuestLobbyAudio::readyClip() const noexcept {
    return readyClip_.isAlive() ? readyClip_.ptr() : nullptr;
}

UnityEngine::AudioClip* QuestLobbyAudio::setClip() const noexcept {
    return setClip_.isAlive() ? setClip_.ptr() : nullptr;
}

UnityEngine::AudioClip* QuestLobbyAudio::goClip() const noexcept {
    return goClip_.isAlive() ? goClip_.ptr() : nullptr;
}

bool QuestLobbyAudio::tryFindInLoadedResources() noexcept {
    try {
        auto clips = UnityEngine::Resources::FindObjectsOfTypeAll<UnityEngine::AudioClip*>();
        if (clips) {
            for (int i = 0; i < static_cast<int>(clips.size()); ++i) {
                auto* clip = clips[i];
                if (!clip) continue;
                auto n = clip->get_name();
                if (!n) continue;
                const std::string name = static_cast<std::string>(n);
                if (name == "MultiplayerCountdownBuildUp") {
                    if (!buildUpClip_.isAlive()) buildUpClip_ = clip;
                } else if (name == "MultiplayerCountdownReady") {
                    if (!readyClip_.isAlive()) readyClip_ = clip;
                } else if (name == "MultiplayerCountdownSet") {
                    if (!setClip_.isAlive()) setClip_ = clip;
                } else if (name == "MultiplayerCountdownGo") {
                    if (!goClip_.isAlive()) goClip_ = clip;
                }
            }
        }
    } catch (...) {
    }
    return hasOriginalCountdownAudio();
}

void QuestLobbyAudio::extractFromCountdownComponent(UnityEngine::GameObject* root) noexcept {
    try {
        if (!root) return;
        auto* countdown = root->GetComponentInChildren<GlobalNamespace::MultiplayerIntroCountdown*>(true);
        if (!countdown) return;
        if (!buildUpClip_.isAlive()) {
            if (auto* c = safeUnityPtr(countdown->_buildUpClip)) buildUpClip_ = c;
        }
        if (!readyClip_.isAlive()) {
            if (auto* c = safeUnityPtr(countdown->_readyClip)) readyClip_ = c;
        }
        if (!setClip_.isAlive()) {
            if (auto* c = safeUnityPtr(countdown->_setClip)) setClip_ = c;
        }
        if (!goClip_.isAlive()) {
            if (auto* c = safeUnityPtr(countdown->_goClip)) goClip_ = c;
        }
    } catch (...) {
    }
}

void QuestLobbyAudio::preserveClip(SafePtrUnity<UnityEngine::AudioClip>& clip) noexcept {
    try {
        if (!clip.isAlive()) return;
        const auto curFlags = clip->get_hideFlags();
        const int32_t newFlags =
            static_cast<int32_t>(curFlags) | static_cast<int32_t>(UnityEngine::HideFlags::DontUnloadUnusedAsset);
        clip->set_hideFlags(static_cast<UnityEngine::HideFlags>(newFlags));
        if (clip->get_loadState() == UnityEngine::AudioDataLoadState::Unloaded) {
            clip->LoadAudioData();
        }
    } catch (...) {
    }
}

void QuestLobbyAudio::ensureCountdownAudioLoading() noexcept {
    if (hasOriginalCountdownAudio()) {
        extractState_ = CountdownExtractState::Done;
        return;
    }
    if (extractState_ != CountdownExtractState::Idle) {
        return;
    }

    try {
        if (tryFindInLoadedResources()) {
            preserveClip(buildUpClip_);
            preserveClip(readyClip_);
            preserveClip(setClip_);
            preserveClip(goClip_);
            extractState_ = CountdownExtractState::Done;
            ALog.info("Found original countdown audio in loaded resources: buildUp={}, ready={}, set={}, go={}.",
                      clipNameOrNull(buildUpClip_), clipNameOrNull(readyClip_),
                      clipNameOrNull(setClip_), clipNameOrNull(goClip_));
            return;
        }

        if (!hooksInstalled_) {
            installHooks();
        }
        if (!hooksInstalled_) {
            ALog.warn("Skipping MultiplayerGameplay scene extraction because context guard hook is not installed.");
            extractState_ = CountdownExtractState::Done;
            return;
        }

        Il2CppString* keyStr = toIl2CppString(StringW(kMultiplayerGameplaySceneKey));
        auto* keyObj = reinterpret_cast<System::Object*>(keyStr);
#ifdef XC_BS_1_45_3
        UnityEngine::SceneManagement::LoadSceneParameters loadParams(
            UnityEngine::SceneManagement::LoadSceneMode::Additive,
            UnityEngine::SceneManagement::LocalPhysicsMode::None);
        sceneHandle_ = UnityEngine::AddressableAssets::Addressables::LoadSceneAsync(
            keyObj,
            loadParams,
            false,
            100);
#else
        sceneHandle_ = UnityEngine::AddressableAssets::Addressables::LoadSceneAsync(
            keyObj,
            UnityEngine::SceneManagement::LoadSceneMode::Additive,
            false,
            100);
#endif
        rootAsyncHandle(sceneHandle_, sceneHandleOpRoot_, sceneHandleLocRoot_);
        sceneHandleValid_ = true;
        extractState_ = CountdownExtractState::LoadingScene;
        ALog.info("Requested additive Addressables load of MultiplayerGameplay for original countdown audio.");
    } catch (const std::exception& e) {
        ALog.warn("Could not start MultiplayerGameplay countdown audio extraction: {}", e.what());
        sceneHandleValid_ = false;
        sceneHandle_ = {};
        clearAsyncHandleRoots(sceneHandleOpRoot_, sceneHandleLocRoot_);
        extractState_ = CountdownExtractState::Done;
    } catch (...) {
        sceneHandleValid_ = false;
        sceneHandle_ = {};
        clearAsyncHandleRoots(sceneHandleOpRoot_, sceneHandleLocRoot_);
        extractState_ = CountdownExtractState::Done;
    }
}

void QuestLobbyAudio::tickCountdownExtract() noexcept {
    switch (extractState_) {
        case CountdownExtractState::Idle:
        case CountdownExtractState::Done:
            return;

        case CountdownExtractState::LoadingScene: {
            try {
                if (!sceneHandleValid_ || !sceneHandle_.IsValid()) {
                    sceneHandleValid_ = false;
                    extractState_ = CountdownExtractState::Done;
                    return;
                }
                if (!sceneHandle_.get_IsDone()) {
                    return;
                }

                if (sceneHandle_.get_Status() !=
                    UnityEngine::ResourceManagement::AsyncOperations::AsyncOperationStatus::Succeeded) {
                    ALog.warn("MultiplayerGameplay Addressables load did not succeed; keeping fallback countdown audio.");
                    try {
                        UnityEngine::AddressableAssets::Addressables::Release(toUntypedHandle(sceneHandle_));
                    } catch (...) {
                    }
                    sceneHandleValid_ = false;
                    sceneHandle_ = {};
                    clearAsyncHandleRoots(sceneHandleOpRoot_, sceneHandleLocRoot_);
                    extractState_ = CountdownExtractState::Done;
                    return;
                }

                sceneInstance_ = sceneHandle_.get_Result();

                // Check whether loading the bundle alone already brought the AudioClips into memory.
                if (tryFindInLoadedResources()) {
                    preserveClip(buildUpClip_);
                    preserveClip(readyClip_);
                    preserveClip(setClip_);
                    preserveClip(goClip_);
                    ALog.info("Loaded original Beat Saber countdown audio: buildUp={}, ready={}, set={}, go={} (activated=false).",
                              clipNameOrNull(buildUpClip_), clipNameOrNull(readyClip_),
                              clipNameOrNull(setClip_), clipNameOrNull(goClip_));
                    try {
                        UnityEngine::AddressableAssets::Addressables::Release(toUntypedHandle(sceneHandle_));
                    } catch (...) {
                    }
                    sceneHandleValid_ = false;
                    sceneHandle_ = {};
                    clearAsyncHandleRoots(sceneHandleOpRoot_, sceneHandleLocRoot_);
                    sceneInstance_ = {};
                    extractState_ = CountdownExtractState::Done;
                    return;
                }

                // Activate MultiplayerGameplay while suppressing Zenject context init so scene assets materialize.
                gSuppressMultiplayerSceneContext.store(true, std::memory_order_release);
                auto* op = sceneInstance_.ActivateAsync();
                if (!op) {
                    gSuppressMultiplayerSceneContext.store(false, std::memory_order_release);
                    try {
                        UnityEngine::AddressableAssets::Addressables::Release(toUntypedHandle(sceneHandle_));
                    } catch (...) {
                    }
                    sceneHandleValid_ = false;
                    sceneHandle_ = {};
                    clearAsyncHandleRoots(sceneHandleOpRoot_, sceneHandleLocRoot_);
                    sceneInstance_ = {};
                    extractState_ = CountdownExtractState::Done;
                    return;
                }

                activateOp_ = op;
                extractState_ = CountdownExtractState::ActivatingScene;
            } catch (const std::exception& e) {
                gSuppressMultiplayerSceneContext.store(false, std::memory_order_release);
                ALog.warn("MultiplayerGameplay scene activation setup failed: {}", e.what());
                try {
                    if (sceneHandleValid_ && sceneHandle_.IsValid()) {
                        UnityEngine::AddressableAssets::Addressables::Release(toUntypedHandle(sceneHandle_));
                    }
                } catch (...) {
                }
                sceneHandleValid_ = false;
                sceneHandle_ = {};
                clearAsyncHandleRoots(sceneHandleOpRoot_, sceneHandleLocRoot_);
                sceneInstance_ = {};
                activateOp_.clear();
                extractState_ = CountdownExtractState::Done;
            } catch (...) {
                gSuppressMultiplayerSceneContext.store(false, std::memory_order_release);
                sceneHandleValid_ = false;
                sceneHandle_ = {};
                clearAsyncHandleRoots(sceneHandleOpRoot_, sceneHandleLocRoot_);
                sceneInstance_ = {};
                activateOp_.clear();
                extractState_ = CountdownExtractState::Done;
            }
            return;
        }

        case CountdownExtractState::ActivatingScene: {
            bool done = true;
            try {
                done = !activateOp_ || activateOp_->get_isDone();
            } catch (...) {
                done = true;
            }
            if (!done) {
                return;
            }

            try {
                auto mpScene = sceneInstance_.get_Scene();
                if (mpScene.IsValid()) {
                    auto roots = mpScene.GetRootGameObjects();
                    if (roots) {
                        for (int i = 0; i < static_cast<int>(roots.size()); ++i) {
                            if (auto* root = safeUnityPtr(roots[i])) {
                                root->SetActive(false);
                                extractFromCountdownComponent(root);
                            }
                        }
                    }
                }

                tryFindInLoadedResources();
                preserveClip(buildUpClip_);
                preserveClip(readyClip_);
                preserveClip(setClip_);
                preserveClip(goClip_);

                ALog.info("Loaded original Beat Saber countdown audio: buildUp={}, ready={}, set={}, go={} (activated=true).",
                          clipNameOrNull(buildUpClip_), clipNameOrNull(readyClip_),
                          clipNameOrNull(setClip_), clipNameOrNull(goClip_));
            } catch (const std::exception& e) {
                ALog.warn("Failed extracting countdown clips from MultiplayerGameplay: {}", e.what());
            } catch (...) {
            }

            // Always restore Zenject context execution before unloading!
            gSuppressMultiplayerSceneContext.store(false, std::memory_order_release);
            activateOp_.clear();

            try {
                if (sceneHandleValid_ && sceneHandle_.IsValid()) {
                    unloadHandle_ = UnityEngine::AddressableAssets::Addressables::UnloadSceneAsync(
                        toUntypedHandle(sceneHandle_),
                        UnityEngine::SceneManagement::UnloadSceneOptions::None,
                        true);
                    rootAsyncHandle(unloadHandle_, unloadHandleOpRoot_, unloadHandleLocRoot_);
                    unloadHandleValid_ = true;
                    sceneHandleValid_ = false;
                    sceneHandle_ = {};
                    clearAsyncHandleRoots(sceneHandleOpRoot_, sceneHandleLocRoot_);
                    sceneInstance_ = {};
                    extractState_ = CountdownExtractState::UnloadingScene;
                    return;
                }
            } catch (const std::exception& e) {
                ALog.warn("Could not unload temporary MultiplayerGameplay scene: {}", e.what());
            } catch (...) {
            }

            sceneHandleValid_ = false;
            sceneHandle_ = {};
            clearAsyncHandleRoots(sceneHandleOpRoot_, sceneHandleLocRoot_);
            sceneInstance_ = {};
            extractState_ = CountdownExtractState::Done;
            return;
        }

        case CountdownExtractState::UnloadingScene: {
            try {
                if (!unloadHandleValid_ || !unloadHandle_.IsValid() || unloadHandle_.get_IsDone()) {
                    ALog.info("Temporary MultiplayerGameplay scene unloaded cleanly.");
                    unloadHandleValid_ = false;
                    unloadHandle_ = {};
                    clearAsyncHandleRoots(unloadHandleOpRoot_, unloadHandleLocRoot_);
                    extractState_ = CountdownExtractState::Done;
                }
            } catch (...) {
                unloadHandleValid_ = false;
                unloadHandle_ = {};
                clearAsyncHandleRoots(unloadHandleOpRoot_, unloadHandleLocRoot_);
                extractState_ = CountdownExtractState::Done;
            }
            return;
        }
    }
}

void QuestLobbyAudio::tickMainThread() noexcept {
    tickGongHandle();
    tickCountdownExtract();
}

void QuestLobbyAudio::onGameDidRestart() noexcept {
    gSuppressMultiplayerSceneContext.store(false, std::memory_order_release);

    lastStage_ = xc::protocol::StartStage::None;
    lastInRoom_ = false;
    lastInGameplay_ = false;
    ++gongPlayGen_;
    pendingGongGen_ = 0;

    try {
        if (gongSourceGo_.isAlive()) {
            UnityEngine::Object::Destroy(gongSourceGo_.ptr());
        } else if (gongSource_.isAlive()) {
            if (auto* go = safeUnityPtr(gongSource_->get_gameObject())) {
                UnityEngine::Object::Destroy(go);
            }
        }
    } catch (...) {
    }
    gongSource_.clear();
    gongSourceGo_.clear();
    gongClip_.clear();
    releaseGongHandle();

    try {
        if (sceneHandleValid_ && sceneHandle_.IsValid()) {
            if (extractState_ == CountdownExtractState::ActivatingScene) {
                UnityEngine::AddressableAssets::Addressables::UnloadSceneAsync(
                    toUntypedHandle(sceneHandle_),
                    UnityEngine::SceneManagement::UnloadSceneOptions::None,
                    true);
            } else {
                UnityEngine::AddressableAssets::Addressables::Release(toUntypedHandle(sceneHandle_));
            }
        }
    } catch (...) {
    }

    sceneHandleValid_ = false;
    sceneHandle_ = {};
    clearAsyncHandleRoots(sceneHandleOpRoot_, sceneHandleLocRoot_);
    sceneInstance_ = {};
    activateOp_.clear();
    unloadHandleValid_ = false;
    unloadHandle_ = {};
    clearAsyncHandleRoots(unloadHandleOpRoot_, unloadHandleLocRoot_);

    buildUpClip_.clear();
    readyClip_.clear();
    setClip_.clear();
    goClip_.clear();
    extractState_ = CountdownExtractState::Idle;
}

}  // namespace xc::quest
