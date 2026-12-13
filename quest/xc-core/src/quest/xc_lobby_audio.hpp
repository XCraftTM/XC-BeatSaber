#pragma once

#include <cstdint>

#include "UnityEngine/AudioClip.hpp"
#include "UnityEngine/AudioSource.hpp"
#include "UnityEngine/GameObject.hpp"
#include "UnityEngine/ResourceManagement/AsyncOperations/AsyncOperationHandle_1.hpp"
#include "UnityEngine/ResourceManagement/ResourceProviders/SceneInstance.hpp"
#include "quest/bs_compat.hpp"
#include "xc/protocol/models.hpp"

namespace xc::quest {

/// 1:1 Quest port of PC XC.Multiplayer LobbySounds.cs + IntroCountdown.cs original audio extraction.
/// - Plays Beat Saber's native lobby start gong ("Assets/Audio/SFX/Multiplayer/MultiplayerLobbyGong.wav")
///   on entering lobby Countdown and stops it cleanly on cancel / leave / gameplay entry.
/// - Extracts Beat Saber's 4 original countdown AudioClips ("MultiplayerCountdownBuildUp",
///   "MultiplayerCountdownReady", "MultiplayerCountdownSet", "MultiplayerCountdownGo") once via
///   additive Addressables load of "MultiplayerGameplay" while suppressing its Zenject context,
///   then preserves the clips and unloads the scene immediately. The scene is loaded with
///   activation: held or released un-activated it would block Unity's async operation queue.
///   (The clips are not addressable themselves and the countdown prefab does not carry them.)
class QuestLobbyAudio {
public:
    static QuestLobbyAudio& instance() noexcept;

    /// Installs the minimal Zenject context guard hook (100% pass-through except while extracting
    /// MultiplayerGameplay for countdown audio).
    void installHooks() noexcept;

    /// Synchronizes lobby start gong playback with the current room StartStage.
    void syncLobbyStartStage(xc::protocol::StartStage stage, bool inRoom, bool inGameplay) noexcept;
    void stopStartGong() noexcept;

    /// Starts async extraction of the 4 original Beat Saber countdown clips once per session.
    void ensureCountdownAudioLoading() noexcept;

    /// Advances async Addressables handles safely on the Unity main thread (call once per frame).
    void tickMainThread() noexcept;

    UnityEngine::AudioClip* buildUpClip() const noexcept;
    UnityEngine::AudioClip* readyClip() const noexcept;
    UnityEngine::AudioClip* setClip() const noexcept;
    UnityEngine::AudioClip* goClip() const noexcept;
    bool hasOriginalCountdownAudio() const noexcept;

    /// Cleanly releases Addressables handles & destroys AudioSource on soft restart.
    void onGameDidRestart() noexcept;

private:
    enum class CountdownExtractState : uint8_t {
        Idle = 0,
        LoadingScene = 1,
        UnloadingScene = 2,
        Done = 3,
    };

    QuestLobbyAudio() = default;

    void tickGongHandle() noexcept;
    void playGongClipNow() noexcept;
    void releaseGongHandle() noexcept;

    void tickCountdownExtract() noexcept;
    bool tryFindInLoadedResources() noexcept;
    void extractFromCountdownComponent(UnityEngine::GameObject* root) noexcept;
    static void preserveClip(SafePtrUnity<UnityEngine::AudioClip>& clip) noexcept;

    bool hooksInstalled_ = false;

    // Lobby start gong state.
    xc::protocol::StartStage lastStage_ = xc::protocol::StartStage::None;
    bool lastInRoom_ = false;
    bool lastInGameplay_ = false;
    uint64_t gongPlayGen_ = 0;
    uint64_t pendingGongGen_ = 0;
    SafePtrUnity<UnityEngine::GameObject> gongSourceGo_;
    SafePtrUnity<UnityEngine::AudioSource> gongSource_;
    SafePtrUnity<UnityEngine::AudioClip> gongClip_;
    bool gongHandleActive_ = false;
    bool gongHandleValid_ = false;
    UnityEngine::ResourceManagement::AsyncOperations::AsyncOperationHandle_1<UnityEngine::AudioClip*> gongHandle_{};
    SafePtr<System::Object> gongHandleOpRoot_;
    SafePtr<Il2CppString> gongHandleLocRoot_;

    // Original Beat Saber countdown clips & async MultiplayerGameplay extraction state.
    SafePtrUnity<UnityEngine::AudioClip> buildUpClip_;
    SafePtrUnity<UnityEngine::AudioClip> readyClip_;
    SafePtrUnity<UnityEngine::AudioClip> setClip_;
    SafePtrUnity<UnityEngine::AudioClip> goClip_;

    CountdownExtractState extractState_ = CountdownExtractState::Idle;
    bool sceneHandleValid_ = false;
    UnityEngine::ResourceManagement::AsyncOperations::AsyncOperationHandle_1<
        UnityEngine::ResourceManagement::ResourceProviders::SceneInstance>
        sceneHandle_{};
    SafePtr<System::Object> sceneHandleOpRoot_;
    SafePtr<Il2CppString> sceneHandleLocRoot_;
    UnityEngine::ResourceManagement::ResourceProviders::SceneInstance sceneInstance_{};
    bool unloadHandleValid_ = false;
    UnityEngine::ResourceManagement::AsyncOperations::AsyncOperationHandle_1<
        UnityEngine::ResourceManagement::ResourceProviders::SceneInstance>
        unloadHandle_{};
    SafePtr<System::Object> unloadHandleOpRoot_;
    SafePtr<Il2CppString> unloadHandleLocRoot_;
};

}  // namespace xc::quest
