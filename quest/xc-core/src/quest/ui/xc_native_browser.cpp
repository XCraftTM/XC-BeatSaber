#include "quest/ui/xc_native_browser.hpp"

#include <chrono>
#include <exception>
#include <sstream>
#include <string>
#include <unordered_map>
#include <unordered_set>
#include <vector>

#include "GlobalNamespace/BeatmapDifficultyMask.hpp"
#include "GlobalNamespace/DiscoveryPolicy.hpp"
#include "GlobalNamespace/GameServersFilterText.hpp"
#include "GlobalNamespace/GameServersListTableView.hpp"
#include "GlobalNamespace/TableViewWithDetailCell.hpp"
#include "GlobalNamespace/GameplayModifierMask.hpp"
#include "GlobalNamespace/GameplayServerControlSettings.hpp"
#include "GlobalNamespace/GameplayServerMode.hpp"
#include "GlobalNamespace/InvitePolicy.hpp"
#include "GlobalNamespace/LoadingControl.hpp"
#include "GlobalNamespace/SongPackMask.hpp"
#include "GlobalNamespace/SongSelectionMode.hpp"
#include "System/Action.hpp"
#include "System/Action_1.hpp"
#include "System/Collections/Generic/IEnumerable_1.hpp"
#include "System/Collections/Generic/List_1.hpp"
#include "TMPro/TMP_Text.hpp"
#include "UnityEngine/Events/UnityAction.hpp"
#include "UnityEngine/GameObject.hpp"
#include "UnityEngine/Transform.hpp"
#include "UnityEngine/UI/Button.hpp"
#include "quest/bs_compat.hpp"
#include "bsml/shared/Helpers/getters.hpp"
#include "custom-types/shared/delegate.hpp"

#include "quest/multiplayer_bridge.hpp"
#include "quest/ui/bsml_helpers.hpp"

DEFINE_TYPE(XCQuestUI, XcBrowserEntry);

// ============================================================================
// XCQuestUI::XcBrowserEntry (INetworkPlayer implementation — 1:1 PC parity)
// ============================================================================

void XCQuestUI::XcBrowserEntry::updateFromRoom(const xc::multiplayer::PublicRoomInfo& room) {
    _roomCode = StringW(room.code);

    std::string rawName =
        room.name.empty() ? (room.isQuickPlay ? "Quick Play" : ("Room " + room.code)) : room.name;
    std::string dispName =
        (room.phase.empty() || room.phase == "Lobby") ? rawName : (rawName + " · playing");
    _userName = StringW(dispName);
    _currentPartySize = room.playerCount;
    _maxPlayers = room.maxPlayers;

    _configuration = GlobalNamespace::GameplayServerConfiguration(
        room.maxPlayers,
        GlobalNamespace::DiscoveryPolicy::Public,
        GlobalNamespace::InvitePolicy::NobodyCanInvite,
        room.isQuickPlay ? GlobalNamespace::GameplayServerMode::Countdown
                         : GlobalNamespace::GameplayServerMode::Managed,
        room.isQuickPlay ? GlobalNamespace::SongSelectionMode::Vote
                         : GlobalNamespace::SongSelectionMode::OwnerPicks,
        GlobalNamespace::GameplayServerControlSettings::All);

    _selectionMask = GlobalNamespace::BeatmapLevelSelectionMask(
        GlobalNamespace::BeatmapDifficultyMask(static_cast<uint8_t>(room.difficulties)),
        GlobalNamespace::GameplayModifierMask::All,
        GlobalNamespace::SongPackMask::get_all());

    std::ostringstream sig;
    sig << room.code << "|" << dispName << "|" << room.playerCount << "/" << room.maxPlayers << "|"
        << static_cast<int>(room.difficulties);
    _signature = StringW(sig.str());
}

std::string XCQuestUI::XcBrowserEntry::roomCodeStr() const {
    return _roomCode ? static_cast<std::string>(_roomCode) : std::string();
}

std::string XCQuestUI::XcBrowserEntry::signatureStr() const {
    return _signature ? static_cast<std::string>(_signature) : std::string();
}

StringW XCQuestUI::XcBrowserEntry::get_userId() {
    return _roomCode ? _roomCode : StringW("");
}

StringW XCQuestUI::XcBrowserEntry::get_userName() {
    return _userName ? _userName : StringW("");
}

bool XCQuestUI::XcBrowserEntry::get_isMe() {
    return false;
}

int32_t XCQuestUI::XcBrowserEntry::get_currentPartySize() {
    return _currentPartySize;
}

bool XCQuestUI::XcBrowserEntry::get_isMyPartyOwner() {
    return false;
}

#ifdef XC_BS_1_45_3
GlobalNamespace::IBeatSaberConnectedPlayer* XCQuestUI::XcBrowserEntry::get_connectedPlayer() {
    return nullptr;
}
#else
GlobalNamespace::IConnectedPlayer* XCQuestUI::XcBrowserEntry::get_connectedPlayer() {
    return nullptr;
}
#endif

GlobalNamespace::GameplayServerConfiguration XCQuestUI::XcBrowserEntry::get_configuration() {
    return _configuration;
}

GlobalNamespace::BeatmapLevelSelectionMask XCQuestUI::XcBrowserEntry::get_selectionMask() {
    return _selectionMask;
}

bool XCQuestUI::XcBrowserEntry::get_canJoin() {
    return _currentPartySize < _maxPlayers;
}

void XCQuestUI::XcBrowserEntry::Join() {}

bool XCQuestUI::XcBrowserEntry::get_requiresPassword() {
    return false;
}

void XCQuestUI::XcBrowserEntry::JoinWithPassword(StringW /*password*/) {}

bool XCQuestUI::XcBrowserEntry::get_isWaitingOnJoin() {
    return false;
}

bool XCQuestUI::XcBrowserEntry::get_canInvite() {
    return false;
}

void XCQuestUI::XcBrowserEntry::Invite() {}

bool XCQuestUI::XcBrowserEntry::get_isWaitingOnInvite() {
    return false;
}

bool XCQuestUI::XcBrowserEntry::get_canKick() {
    return false;
}

void XCQuestUI::XcBrowserEntry::Kick() {}

bool XCQuestUI::XcBrowserEntry::get_canLeave() {
    return false;
}

void XCQuestUI::XcBrowserEntry::Leave() {}

bool XCQuestUI::XcBrowserEntry::get_canBlock() {
    return false;
}

void XCQuestUI::XcBrowserEntry::Block() {}

bool XCQuestUI::XcBrowserEntry::get_canUnblock() {
    return false;
}

void XCQuestUI::XcBrowserEntry::Unblock() {}

void XCQuestUI::XcBrowserEntry::SendJoinResponse(bool /*accept*/) {}

void XCQuestUI::XcBrowserEntry::SendInviteResponse(bool /*accept*/) {}

// ============================================================================
// NativeServerBrowser (1:1 port of PC ServerBrowserPresenter.cs)
// ============================================================================

namespace xc::quest::ui {
namespace {

SafePtrUnity<GlobalNamespace::GameServerBrowserViewController> gBrowserView;
SafePtrUnity<GlobalNamespace::GameServerBrowserViewController> gCollectedView;
std::vector<SafePtrUnity<UnityEngine::GameObject>> gHiddenVanillaObjects;

SafePtr<System::Action_1<GlobalNamespace::INetworkPlayer*>> gJoinPressedDel;
SafePtr<UnityEngine::Events::UnityAction> gCreatePressedDel;
SafePtr<System::Action> gRefreshPressedDel;
bool gBrowserEventsSubscribed = false;

std::unordered_map<std::string, SafePtr<XCQuestUI::XcBrowserEntry>> gBrowserEntries;
std::string gBrowserShownSignature;
uint64_t gBrowserReqGen = 0;
bool gBrowserActive = false;
bool gBrowserLoading = false;
std::optional<float> gSavedBrowserTableScrollSpeed;
std::chrono::steady_clock::time_point gBrowserLastFetchAt{};

bool isConnectionBusy() noexcept {
    auto snap = MultiplayerBridge::instance().roomSnapshot();
    return snap.inRoom || snap.connectionState == xc::multiplayer::ConnectionState::Connecting ||
           snap.connectionState == xc::multiplayer::ConnectionState::Handshaking;
}

void rememberHidden(UnityEngine::GameObject* go) noexcept {
    try {
        if (!go || !go->get_activeSelf()) return;
        for (const auto& existing : gHiddenVanillaObjects) {
            if (existing.isAlive() && existing.ptr() == go) return;
        }
        gHiddenVanillaObjects.emplace_back(go);
    } catch (...) {
    }
}

void collectVanillaHiddenObjects(GlobalNamespace::GameServerBrowserViewController* view) noexcept {
    try {
        if (!view) return;
        if (gCollectedView.isAlive() && gCollectedView.ptr() == view) return;
        gHiddenVanillaObjects.clear();
        gCollectedView = view;

        if (auto* filterBtn = safePtr(view->_filterServersButton)) {
            rememberHidden(filterBtn->get_gameObject());
        }
        if (auto* filterText = safePtr(view->_filterText)) {
            rememberHidden(filterText->get_gameObject());
        }
        if (auto* smallLoading = safePtr(view->_smallLoadingControl)) {
            rememberHidden(smallLoading->get_gameObject());
        }

        // The vanilla 1.40.8 view contains an unlocalized placeholder ("!Not Defined!").
        if (auto* rootTr = safePtr(view->get_transform())) {
            auto texts = rootTr->GetComponentsInChildren<TMPro::TMP_Text*>(true);
            if (texts) {
                for (int i = 0; i < static_cast<int>(texts.size()); ++i) {
                    auto* t = texts[i];
                    if (!t) continue;
                    auto txt = t->get_text();
                    if (!txt) continue;
                    std::string s = static_cast<std::string>(txt);
                    if (s.find("Not Defined") != std::string::npos) {
                        rememberHidden(t->get_gameObject());
                    }
                }
            }
        }
    } catch (const std::exception& e) {
        UiLog.warn("collectVanillaHiddenObjects exception: {}", e.what());
    } catch (...) {
    }
}

void subscribeBrowserEvents(GlobalNamespace::GameServerBrowserViewController* view, bool on) noexcept {
    try {
        if (on) {
            if (!view) return;
            if (gBrowserEventsSubscribed && gBrowserView.isAlive() && gBrowserView.ptr() == view) {
                return;
            }
            if (gBrowserEventsSubscribed) {
                subscribeBrowserEvents(gBrowserView.isAlive() ? gBrowserView.ptr() : nullptr, false);
            }
            gBrowserView = view;

            if (auto* list = safePtr(view->_gameServersListTableView)) {
                auto* joinDel = custom_types::MakeDelegate<System::Action_1<GlobalNamespace::INetworkPlayer*>*>(
                    std::function<void(GlobalNamespace::INetworkPlayer*)>(
                        [](GlobalNamespace::INetworkPlayer* entry) {
                            try {
                                if (!gBrowserActive || !entry || isConnectionBusy()) return;
                                std::string code;
                                for (const auto& [k, v] : gBrowserEntries) {
                                    if (v.isHandleValid() && v.ptr() &&
                                        v.ptr()->asNetworkPlayer() == entry) {
                                        code = v.ptr()->roomCodeStr();
                                        break;
                                    }
                                }
                                if (code.empty()) {
                                    auto uid = entry->get_userId();
                                    if (uid) code = static_cast<std::string>(uid);
                                }
                                if (!code.empty()) {
                                    UiLog.info("Native server browser: joining room {}", code);
                                    MultiplayerBridge::instance().joinRoom(code);
                                }
                            } catch (const std::exception& e) {
                                UiLog.error("NativeServerBrowser join callback exception: {}", e.what());
                            } catch (...) {
                            }
                        }));
                gJoinPressedDel = joinDel;
                list->add_joinButtonPressedEvent(joinDel);
            }

            if (auto* createBtn = safePtr(view->_createServerButton)) {
                auto* createDel = custom_types::MakeDelegate<UnityEngine::Events::UnityAction*>(
                    std::function<void()>([]() {
                        try {
                            if (!gBrowserActive || isConnectionBusy()) return;
                            UiLog.info("Native server browser: creating room");
                            MultiplayerBridge::instance().createRoom();
                        } catch (const std::exception& e) {
                            UiLog.error("NativeServerBrowser create callback exception: {}", e.what());
                        } catch (...) {
                        }
                    }));
                gCreatePressedDel = createDel;
                createBtn->get_onClick()->AddListener(createDel);
            }

            if (auto* loading = safePtr(view->_mainLoadingControl)) {
                auto* refreshDel = custom_types::MakeDelegate<System::Action*>(
                    std::function<void()>([]() {
                        try {
                            if (!gBrowserActive) return;
                            NativeServerBrowser::instance().reload();
                        } catch (...) {
                        }
                    }));
                gRefreshPressedDel = refreshDel;
                loading->add_didPressRefreshButtonEvent(refreshDel);
            }

            gBrowserEventsSubscribed = true;
        } else {
            auto* target = view ? view : (gBrowserView.isAlive() ? gBrowserView.ptr() : nullptr);
            if (target && gBrowserEventsSubscribed) {
                if (auto* list = safePtr(target->_gameServersListTableView)) {
                    if (gJoinPressedDel.isHandleValid() && gJoinPressedDel.ptr()) {
                        list->remove_joinButtonPressedEvent(gJoinPressedDel.ptr());
                    }
                }
                if (auto* createBtn = safePtr(target->_createServerButton)) {
                    if (gCreatePressedDel.isHandleValid() && gCreatePressedDel.ptr()) {
                        createBtn->get_onClick()->RemoveListener(gCreatePressedDel.ptr());
                    }
                }
                if (auto* loading = safePtr(target->_mainLoadingControl)) {
                    if (gRefreshPressedDel.isHandleValid() && gRefreshPressedDel.ptr()) {
                        loading->remove_didPressRefreshButtonEvent(gRefreshPressedDel.ptr());
                    }
                }
            }
            gJoinPressedDel = nullptr;
            gCreatePressedDel = nullptr;
            gRefreshPressedDel = nullptr;
            gBrowserEventsSubscribed = false;
        }
    } catch (const std::exception& e) {
        UiLog.warn("subscribeBrowserEvents exception: {}", e.what());
    } catch (...) {
    }
}

void ensureTableContainer(GlobalNamespace::GameServersListTableView* list) noexcept {
    try {
        if (list && !list->_container) {
            list->_container = BSML::Helpers::GetDiContainer();
        }
    } catch (...) {
    }
}

void showRoomsInTable(GlobalNamespace::GameServersListTableView* list,
                      const std::vector<xc::multiplayer::PublicRoomInfo>& rooms) {
    if (!list) return;
    ensureTableContainer(list);

    std::vector<XCQuestUI::XcBrowserEntry*> ordered;
    ordered.reserve(rooms.size());
    std::unordered_set<std::string> liveCodes;
    liveCodes.reserve(rooms.size());

    for (const auto& room : rooms) {
        liveCodes.insert(room.code);
        XCQuestUI::XcBrowserEntry* entry = nullptr;
        auto it = gBrowserEntries.find(room.code);
        if (it != gBrowserEntries.end() && it->second.isHandleValid() && it->second.ptr()) {
            entry = it->second.ptr();
            entry->updateFromRoom(room);
        } else {
            entry = XCQuestUI::XcBrowserEntry::New_ctor();
            entry->updateFromRoom(room);
            gBrowserEntries[room.code].emplace(entry);
        }
        ordered.push_back(entry);
    }

    for (auto it = gBrowserEntries.begin(); it != gBrowserEntries.end();) {
        if (liveCodes.find(it->first) == liveCodes.end()) {
            it = gBrowserEntries.erase(it);
        } else {
            ++it;
        }
    }

    // Only push SetData when the visible signature changes so an expanded Join row stays open across 5s polls!
    std::ostringstream sig;
    for (std::size_t i = 0; i < ordered.size(); ++i) {
        if (i > 0) sig << ";";
        sig << ordered[i]->signatureStr();
    }
    std::string newSig = sig.str();
    if (newSig != gBrowserShownSignature) {
        gBrowserShownSignature = std::move(newSig);
        auto* netList = System::Collections::Generic::List_1<GlobalNamespace::INetworkPlayer*>::New_ctor();
        for (auto* entry : ordered) {
            netList->Add(entry->asNetworkPlayer());
        }
        list->SetData(netList->i___System__Collections__Generic__IEnumerable_1_T_(), false);
    }
}

}  // namespace

NativeServerBrowser& NativeServerBrowser::instance() noexcept {
    static NativeServerBrowser inst;
    return inst;
}

void NativeServerBrowser::setXcActive(GlobalNamespace::GameServerBrowserViewController* view, bool active) noexcept {
    try {
        if (active) {
            if (!view) return;
            gBrowserView = view;
            collectVanillaHiddenObjects(view);
            for (const auto& go : gHiddenVanillaObjects) {
                if (go.isAlive()) {
                    go->SetActive(false);
                }
            }
            subscribeBrowserEvents(view, true);
            if (auto* list = safePtr(view->_gameServersListTableView)) {
                if (auto* tv = safePtr(list->_tableView)) {
                    auto prev = applyCalmTableScrollSpeed(tv);
                    if (!gSavedBrowserTableScrollSpeed.has_value() && prev.has_value()) {
                        gSavedBrowserTableScrollSpeed = prev;
                    }
                }
            }
            gBrowserActive = true;
        } else {
            gBrowserActive = false;
            ++gBrowserReqGen;
            gBrowserLoading = false;
            if (gBrowserView.isAlive() && gSavedBrowserTableScrollSpeed.has_value()) {
                if (auto* list = safePtr(gBrowserView->_gameServersListTableView)) {
                    if (auto* tv = safePtr(list->_tableView)) {
                        applyCalmTableScrollSpeed(tv, *gSavedBrowserTableScrollSpeed);
                    }
                }
                gSavedBrowserTableScrollSpeed.reset();
            }
            subscribeBrowserEvents(view, false);
            for (const auto& go : gHiddenVanillaObjects) {
                if (go.isAlive()) {
                    go->SetActive(true);
                }
            }
            gBrowserEntries.clear();
            gBrowserShownSignature.clear();
        }
    } catch (const std::exception& e) {
        UiLog.warn("NativeServerBrowser::setXcActive exception: {}", e.what());
    } catch (...) {
    }
}

void NativeServerBrowser::prepareAndReload() noexcept {
    try {
        if (!gBrowserActive || !gBrowserView.isAlive()) return;
        gBrowserEntries.clear();
        gBrowserShownSignature.clear();
        gBrowserLoading = false;
        ++gBrowserReqGen;

        if (auto* list = safePtr(gBrowserView->_gameServersListTableView)) {
            ensureTableContainer(list);
            auto* empty = System::Collections::Generic::List_1<GlobalNamespace::INetworkPlayer*>::New_ctor();
            list->SetData(empty->i___System__Collections__Generic__IEnumerable_1_T_(), true);
        }
        reload();
    } catch (const std::exception& e) {
        UiLog.error("NativeServerBrowser::prepareAndReload exception: {}", e.what());
    } catch (...) {
    }
}

void NativeServerBrowser::reload() noexcept {
    try {
        if (!gBrowserActive || gBrowserLoading || !gBrowserView.isAlive()) return;
        auto* list = safePtr(gBrowserView->_gameServersListTableView);
        auto* loading = safePtr(gBrowserView->_mainLoadingControl);
        if (!list || !loading) return;

        gBrowserLoading = true;
        const uint64_t reqGen = ++gBrowserReqGen;
        gBrowserLastFetchAt = std::chrono::steady_clock::now();

        if (list->NumberOfCells() == 0) {
            loading->ShowLoading(StringW("Loading public rooms"));
        }

        MultiplayerBridge::instance().fetchPublicRoomsAsync(
            [reqGen](std::vector<xc::multiplayer::PublicRoomInfo> rooms, std::string err) {
                try {
                    if (reqGen != gBrowserReqGen) return;
                    gBrowserLoading = false;
                    gBrowserLastFetchAt = std::chrono::steady_clock::now();

                    if (!gBrowserActive || !gBrowserView.isAlive() || !gBrowserView->get_isActiveAndEnabled()) {
                        return;
                    }
                    auto* tbl = safePtr(gBrowserView->_gameServersListTableView);
                    auto* lc = safePtr(gBrowserView->_mainLoadingControl);
                    if (!tbl || !lc) return;

                    if (!err.empty()) {
                        gBrowserShownSignature.clear();
                        lc->ShowText(StringW("Could not load the rooms: " + err), true);
                        return;
                    }

                    showRoomsInTable(tbl, rooms);
                    if (rooms.empty()) {
                        lc->ShowText(StringW("No public rooms right now.\nCreate one or try Quick Play."), true);
                    } else {
                        lc->Hide();
                    }
                } catch (const std::exception& e) {
                    if (reqGen == gBrowserReqGen) gBrowserLoading = false;
                    UiLog.error("NativeServerBrowser reload callback exception: {}", e.what());
                } catch (...) {
                    if (reqGen == gBrowserReqGen) gBrowserLoading = false;
                }
            });
    } catch (const std::exception& e) {
        gBrowserLoading = false;
        UiLog.error("NativeServerBrowser::reload exception: {}", e.what());
    } catch (...) {
        gBrowserLoading = false;
    }
}

void NativeServerBrowser::tickAutoRefresh() noexcept {
    try {
        if (!gBrowserActive || gBrowserLoading || !gBrowserView.isAlive() || !gBrowserView->get_isActiveAndEnabled()) {
            return;
        }
        if (isConnectionBusy()) return;
        auto now = std::chrono::steady_clock::now();
        if (now - gBrowserLastFetchAt >= std::chrono::seconds(5)) {
            reload();
        }
    } catch (...) {
    }
}

bool NativeServerBrowser::isActive() const noexcept {
    return gBrowserActive && gBrowserView.isAlive();
}

void NativeServerBrowser::resetHandles() noexcept {
    setXcActive(nullptr, false);
    gBrowserView = nullptr;
    gCollectedView = nullptr;
    gHiddenVanillaObjects.clear();
    gBrowserEntries.clear();
    gBrowserShownSignature.clear();
    ++gBrowserReqGen;
    gBrowserLoading = false;
    gBrowserActive = false;
}

}  // namespace xc::quest::ui
