#include "quest/ui/xc_native_results.hpp"

#include <exception>
#include <optional>
#include <string>

#include "GlobalNamespace/BeatmapCharacteristicSO.hpp"
#include "GlobalNamespace/BeatmapDifficulty.hpp"
#include "GlobalNamespace/BeatmapKey.hpp"
#include "GlobalNamespace/BeatmapLevel.hpp"
#include "GlobalNamespace/GameplayModifiers.hpp"
#ifdef XC_BS_1_45_3
#include "GlobalNamespace/IBeatSaberConnectedPlayer.hpp"
#include "GlobalNamespace/LevelCompletionResultsBase.hpp"
#include "GlobalNamespace/LevelScore.hpp"
#endif
#include "GlobalNamespace/IConnectedPlayer.hpp"
#include "GlobalNamespace/LevelCompletionResults.hpp"
#include "GlobalNamespace/MockPlayer.hpp"
#include "GlobalNamespace/MockPlayerSettings.hpp"
#include "GlobalNamespace/MultiplayerLevelCompletionResults.hpp"
#include "GlobalNamespace/MultiplayerPlayerResultsData.hpp"
#include "GlobalNamespace/MultiplayerResultsData.hpp"
#include "GlobalNamespace/RankModel.hpp"
#include "System/Action_1.hpp"
#include "System/Collections/Generic/IReadOnlyList_1.hpp"
#include "System/Collections/Generic/List_1.hpp"
#include "quest/bs_compat.hpp"
#include "custom-types/shared/delegate.hpp"

#include "quest/multiplayer_bridge.hpp"
#include "quest/ui/bsml_helpers.hpp"

namespace xc::quest::ui {
namespace {

using ResultsAction = System::Action_1<UnityW<GlobalNamespace::MultiplayerResultsViewController>>;

SafePtrUnity<GlobalNamespace::MultiplayerResultsViewController> gResultsView;
SafePtr<GlobalNamespace::MultiplayerResultsData> gLastResultsData;
SafePtr<ResultsAction> gBackToLobbyDel;
SafePtr<ResultsAction> gBackToMenuDel;
std::function<void()> gOnBackToLobby;
std::function<void()> gOnBackToMenu;
bool gResultsSubscribed = false;

GlobalNamespace::RankModel_Rank rankForAccuracy(float accuracyPercent) noexcept {
    if (accuracyPercent >= 90.0f) return GlobalNamespace::RankModel_Rank::SS;
    if (accuracyPercent >= 80.0f) return GlobalNamespace::RankModel_Rank::S;
    if (accuracyPercent >= 65.0f) return GlobalNamespace::RankModel_Rank::A;
    if (accuracyPercent >= 50.0f) return GlobalNamespace::RankModel_Rank::B;
    if (accuracyPercent >= 35.0f) return GlobalNamespace::RankModel_Rank::C;
    if (accuracyPercent >= 20.0f) return GlobalNamespace::RankModel_Rank::D;
    return GlobalNamespace::RankModel_Rank::E;
}

GlobalNamespace::MultiplayerLevelCompletionResults* toMultiplayerCompletion(const xc::protocol::PlayerResult& r) {
    using EndReason = xc::protocol::LevelEndReason;
#ifdef XC_BS_1_45_3
    using LcrEndState = GlobalNamespace::LevelCompletionResultsBase_LevelEndStateType;
    using LcrEndAction = GlobalNamespace::LevelCompletionResultsBase_LevelEndAction;
#else
    using LcrEndState = GlobalNamespace::LevelCompletionResults_LevelEndStateType;
    using LcrEndAction = GlobalNamespace::LevelCompletionResults_LevelEndAction;
#endif
    using MpEndState = GlobalNamespace::MultiplayerLevelCompletionResults_MultiplayerPlayerLevelEndState;
    using MpEndReason = GlobalNamespace::MultiplayerLevelCompletionResults_MultiplayerPlayerLevelEndReason;

    const bool finished = (r.endReason != EndReason::DidNotFinish);
    LcrEndState endState = LcrEndState::Incomplete;
    if (r.endReason == EndReason::Cleared) {
        endState = LcrEndState::Cleared;
    } else if (r.endReason == EndReason::Failed) {
        endState = LcrEndState::Failed;
    }

    const LcrEndAction endAction = (r.endReason == EndReason::Quit) ? LcrEndAction::Quit : LcrEndAction::None;
    const float accPercent = static_cast<float>(r.accuracyBasisPoints) / 100.0f;
    auto* modifiers = GlobalNamespace::GameplayModifiers::New_ctor();
#ifdef XC_BS_1_45_3
    GlobalNamespace::LevelScore levelScore(r.score, r.score, r.score, r.score);
    auto* completion = GlobalNamespace::LevelCompletionResults::New_ctor(
        modifiers,
        levelScore,
        rankForAccuracy(accPercent),
        (r.misses == 0 && finished),
        0.0f,
        0.0f,
        0.0f,
        0.0f,
        endState,
        endAction,
        finished ? 1.0f : 0.0f,
        0,
        0,
        r.misses,
        0,
        0,
        0,
        0,
        0,
        0.0f,
        0.0f,
        r.maxCombo,
        0.0f,
        false,
        0.0f);
#else
    auto* completion = GlobalNamespace::LevelCompletionResults::New_ctor(
        modifiers,
        r.score,
        r.score,
        rankForAccuracy(accPercent),
        (r.misses == 0 && finished),
        0.0f,
        0.0f,
        0.0f,
        0.0f,
        endState,
        endAction,
        finished ? 1.0f : 0.0f,
        0,
        0,
        r.misses,
        0,
        0,
        0,
        0,
        0,
        0.0f,
        0.0f,
        r.maxCombo,
        0.0f,
        false);
#endif

    MpEndReason mpReason = MpEndReason::WasInactive;
    if (r.endReason == EndReason::Cleared) {
        mpReason = MpEndReason::Cleared;
    } else if (r.endReason == EndReason::Failed) {
        mpReason = MpEndReason::Failed;
    } else if (r.endReason == EndReason::Quit) {
        mpReason = MpEndReason::Quit;
    }

    const MpEndState mpState = finished ? MpEndState::SongFinished : MpEndState::NotFinished;
    return GlobalNamespace::MultiplayerLevelCompletionResults::New_ctor(mpState, mpReason, completion);
}

GlobalNamespace::MultiplayerResultsData* buildResultsData(const xc::protocol::ResultsPacket& results,
                                                          int32_t localPlayerId) {
    if (results.results.empty()) return nullptr;

    auto* all = System::Collections::Generic::List_1<GlobalNamespace::MultiplayerPlayerResultsData*>::New_ctor();
    auto* others = System::Collections::Generic::List_1<GlobalNamespace::MultiplayerPlayerResultsData*>::New_ctor();
    GlobalNamespace::MultiplayerPlayerResultsData* localData = nullptr;

    int32_t sortIdx = 0;
    for (const auto& r : results.results) {
        auto* mps = GlobalNamespace::MockPlayerSettings::New_ctor();
        mps->set_userId(std::to_string(r.playerId));
        mps->set_userName(r.playerName.empty() ? ("Player " + std::to_string(r.playerId)) : r.playerName);
        mps->set_sortIndex(sortIdx++);
        mps->set_latency(0);

        const bool isMe = (r.playerId == localPlayerId);
        auto* mp = GlobalNamespace::MockPlayer::New_ctor(mps, isMe);
        mp->set_isConnected(true);
        mp->set_isConnectionOwner(false);
        mp->set_isKicked(false);

        auto* mpCompletion = toMultiplayerCompletion(r);
#ifdef XC_BS_1_45_3
        auto* row = GlobalNamespace::MultiplayerPlayerResultsData::New_ctor(
            mp->i___GlobalNamespace__IBeatSaberConnectedPlayer(), mpCompletion);
#else
        auto* row = GlobalNamespace::MultiplayerPlayerResultsData::New_ctor(
            mp->i___GlobalNamespace__IConnectedPlayer(), mpCompletion);
#endif

        all->Add(row);
        if (isMe && !localData) {
            localData = row;
        }
        if (!isMe) {
            others->Add(row);
        }
    }

    auto* localOrFirst = localData ? localData : (all->get_Count() > 0 ? all->get_Item(0) : nullptr);
    if (!localOrFirst) return nullptr;

    // Allocate MultiplayerResultsData uninitialized (exact IL2CPP equivalent of PC
    // FormatterServices.GetUninitializedObject) because its public ctor requires vanilla IMultiplayerSessionManager.
    auto* klass = classof(GlobalNamespace::MultiplayerResultsData*);
    if (!klass) return nullptr;
    if (!klass->initialized) il2cpp_functions::Class_Init(klass);
    auto* data = reinterpret_cast<GlobalNamespace::MultiplayerResultsData*>(il2cpp_functions::object_new(klass));
    if (!data) return nullptr;

    data->_gameId = StringW("xc");
    data->_localPlayerResultData = localOrFirst;
    data->_otherPlayersData = others->i___System__Collections__Generic__IReadOnlyList_1_T_();
    data->_allPlayersSortedData = all->i___System__Collections__Generic__IReadOnlyList_1_T_();
    return data;
}

GlobalNamespace::BeatmapKey resolvePlayedBeatmapKey(const xc::multiplayer::RoomSnapshot& snap) noexcept {
    try {
        std::optional<xc::protocol::LevelRef> ref = MultiplayerBridge::instance().lastPlayedLevel();
        if (!ref.has_value() && snap.selection.has_value()) {
            ref = snap.selection->level;
        }
        if (!ref.has_value() || ref->levelId.empty()) {
            return GlobalNamespace::BeatmapKey{};
        }

        auto* localLvl = MultiplayerBridge::instance().findLevel(ref->levelId);
        StringW resolvedId = (localLvl && localLvl->levelID) ? localLvl->levelID : StringW(ref->levelId);
        auto diff = static_cast<GlobalNamespace::BeatmapDifficulty>(static_cast<int>(ref->difficulty));
        return makeBeatmapKey(resolvedId, ref->characteristic, diff);
    } catch (...) {
        return GlobalNamespace::BeatmapKey{};
    }
}

}  // namespace

NativeResultsPresenter& NativeResultsPresenter::instance() noexcept {
    static NativeResultsPresenter inst;
    return inst;
}

bool NativeResultsPresenter::prepare(GlobalNamespace::MultiplayerResultsViewController* view,
                                     const xc::multiplayer::RoomSnapshot& snap) noexcept {
    try {
        if (!view || !snap.lastResults.has_value() || snap.lastResults->results.empty()) {
            return false;
        }

        auto* data = buildResultsData(*snap.lastResults, snap.localPlayerId);
        if (!data) {
            return false;
        }

        gLastResultsData = data;
        GlobalNamespace::BeatmapKey key = resolvePlayedBeatmapKey(snap);
        view->Init(data, key, true, true);
        UiLog.info("Native MultiplayerResultsViewController initialized ({} player(s), keyValid={})",
                   snap.lastResults->results.size(), key.IsValid());
        return true;
    } catch (const std::exception& e) {
        UiLog.error("NativeResultsPresenter::prepare exception: {}", e.what());
        return false;
    } catch (...) {
        UiLog.error("NativeResultsPresenter::prepare unknown exception");
        return false;
    }
}

void NativeResultsPresenter::subscribe(GlobalNamespace::MultiplayerResultsViewController* view,
                                       bool on,
                                       std::function<void()> onBackToLobby,
                                       std::function<void()> onBackToMenu) noexcept {
    try {
        if (on) {
            if (!view) return;
            gOnBackToLobby = std::move(onBackToLobby);
            gOnBackToMenu = std::move(onBackToMenu);
            if (gResultsSubscribed && gResultsView.isAlive() && gResultsView.ptr() == view) {
                return;
            }
            if (gResultsSubscribed) {
                subscribe(gResultsView.isAlive() ? gResultsView.ptr() : nullptr, false);
            }
            gResultsView = view;

            auto* lobbyDel = custom_types::MakeDelegate<ResultsAction*>(
                std::function<void(UnityW<GlobalNamespace::MultiplayerResultsViewController>)>(
                    [](UnityW<GlobalNamespace::MultiplayerResultsViewController>) {
                        try {
                            if (gOnBackToLobby) gOnBackToLobby();
                        } catch (const std::exception& e) {
                            UiLog.error("NativeResults backToLobbyPressedEvent exception: {}", e.what());
                        } catch (...) {
                        }
                    }));
            auto* menuDel = custom_types::MakeDelegate<ResultsAction*>(
                std::function<void(UnityW<GlobalNamespace::MultiplayerResultsViewController>)>(
                    [](UnityW<GlobalNamespace::MultiplayerResultsViewController>) {
                        try {
                            if (gOnBackToMenu) gOnBackToMenu();
                        } catch (const std::exception& e) {
                            UiLog.error("NativeResults backToMenuPressedEvent exception: {}", e.what());
                        } catch (...) {
                        }
                    }));

            gBackToLobbyDel = lobbyDel;
            gBackToMenuDel = menuDel;
            view->add_backToLobbyPressedEvent(lobbyDel);
            view->add_backToMenuPressedEvent(menuDel);
            gResultsSubscribed = true;
        } else {
            auto* target = view ? view : (gResultsView.isAlive() ? gResultsView.ptr() : nullptr);
            if (target && gResultsSubscribed) {
                if (gBackToLobbyDel.isHandleValid() && gBackToLobbyDel.ptr()) {
                    target->remove_backToLobbyPressedEvent(gBackToLobbyDel.ptr());
                }
                if (gBackToMenuDel.isHandleValid() && gBackToMenuDel.ptr()) {
                    target->remove_backToMenuPressedEvent(gBackToMenuDel.ptr());
                }
            }
            gBackToLobbyDel = nullptr;
            gBackToMenuDel = nullptr;
            gOnBackToLobby = nullptr;
            gOnBackToMenu = nullptr;
            gResultsSubscribed = false;
        }
    } catch (const std::exception& e) {
        UiLog.warn("NativeResultsPresenter::subscribe exception: {}", e.what());
    } catch (...) {
    }
}

void NativeResultsPresenter::resetHandles() noexcept {
    subscribe(nullptr, false);
    gResultsView = nullptr;
    gLastResultsData = nullptr;
    gResultsSubscribed = false;
}

}  // namespace xc::quest::ui
