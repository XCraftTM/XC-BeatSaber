#pragma once

#include <string>

#include "GlobalNamespace/BeatmapLevelSelectionMask.hpp"
#include "GlobalNamespace/GameServerBrowserViewController.hpp"
#include "GlobalNamespace/GameplayServerConfiguration.hpp"
#ifdef XC_BS_1_45_3
#include "GlobalNamespace/IBeatSaberConnectedPlayer.hpp"
#endif
#include "GlobalNamespace/IConnectedPlayer.hpp"
#include "GlobalNamespace/INetworkPlayer.hpp"
#include "System/Object.hpp"
#include "custom-types/shared/macros.hpp"
#include "quest/bs_compat.hpp"

#include "xc/multiplayer/rest_client.hpp"

/// One public XC room presented as Beat Saber's native INetworkPlayer (1:1 port of PC XcBrowserEntry.cs).
/// Implements ALL 26 INetworkPlayer vtable slots (0..25) so IL2CPP interface dispatch is 100% safe.
DECLARE_CLASS_CODEGEN_INTERFACES(XCQuestUI, XcBrowserEntry, System::Object, GlobalNamespace::INetworkPlayer*) {
    DECLARE_INSTANCE_FIELD(StringW, _roomCode);
    DECLARE_INSTANCE_FIELD(StringW, _userName);
    DECLARE_INSTANCE_FIELD(StringW, _signature);
    DECLARE_INSTANCE_FIELD(int32_t, _currentPartySize);
    DECLARE_INSTANCE_FIELD(int32_t, _maxPlayers);
    DECLARE_INSTANCE_FIELD(GlobalNamespace::GameplayServerConfiguration, _configuration);
    DECLARE_INSTANCE_FIELD(GlobalNamespace::BeatmapLevelSelectionMask, _selectionMask);

    DECLARE_DEFAULT_CTOR();

    // INetworkPlayer vtable slots 0..25
    DECLARE_OVERRIDE_METHOD_MATCH(StringW, get_userId, &GlobalNamespace::INetworkPlayer::get_userId);
    DECLARE_OVERRIDE_METHOD_MATCH(StringW, get_userName, &GlobalNamespace::INetworkPlayer::get_userName);
    DECLARE_OVERRIDE_METHOD_MATCH(bool, get_isMe, &GlobalNamespace::INetworkPlayer::get_isMe);
    DECLARE_OVERRIDE_METHOD_MATCH(int32_t, get_currentPartySize, &GlobalNamespace::INetworkPlayer::get_currentPartySize);
    DECLARE_OVERRIDE_METHOD_MATCH(bool, get_isMyPartyOwner, &GlobalNamespace::INetworkPlayer::get_isMyPartyOwner);
#ifdef XC_BS_1_45_3
    DECLARE_OVERRIDE_METHOD_MATCH(GlobalNamespace::IBeatSaberConnectedPlayer*, get_connectedPlayer,
                                  &GlobalNamespace::INetworkPlayer::get_connectedPlayer);
#else
    DECLARE_OVERRIDE_METHOD_MATCH(GlobalNamespace::IConnectedPlayer*, get_connectedPlayer,
                                  &GlobalNamespace::INetworkPlayer::get_connectedPlayer);
#endif
    DECLARE_OVERRIDE_METHOD_MATCH(GlobalNamespace::GameplayServerConfiguration, get_configuration,
                                  &GlobalNamespace::INetworkPlayer::get_configuration);
    DECLARE_OVERRIDE_METHOD_MATCH(GlobalNamespace::BeatmapLevelSelectionMask, get_selectionMask,
                                  &GlobalNamespace::INetworkPlayer::get_selectionMask);
    DECLARE_OVERRIDE_METHOD_MATCH(bool, get_canJoin, &GlobalNamespace::INetworkPlayer::get_canJoin);

    // Slot 9: void Join()
    DECLARE_OVERRIDE_METHOD_MATCH(
        void, Join,
        static_cast<void (::GlobalNamespace::INetworkPlayer::*)()>(&::GlobalNamespace::INetworkPlayer::Join));

    // Slot 10: bool get_requiresPassword()
    DECLARE_OVERRIDE_METHOD_MATCH(bool, get_requiresPassword, &GlobalNamespace::INetworkPlayer::get_requiresPassword);

    // Slot 11: void Join(string password) — distinct C++ name, exact C# name "Join" + slot 11 MethodInfo
public:
    void JoinWithPassword(StringW password);
    ___CREATE_INSTANCE_METHOD(
        JoinWithPassword,
        "Join",
        (::il2cpp_utils::il2cpp_type_check::MetadataGetter<
             static_cast<void (::GlobalNamespace::INetworkPlayer::*)(::StringW)>(
                 &::GlobalNamespace::INetworkPlayer::Join)>::methodInfo()
             ->flags &
         ~METHOD_ATTRIBUTE_ABSTRACT) |
            METHOD_ATTRIBUTE_PUBLIC | METHOD_ATTRIBUTE_HIDE_BY_SIG,
        ::il2cpp_utils::il2cpp_type_check::MetadataGetter<
            static_cast<void (::GlobalNamespace::INetworkPlayer::*)(::StringW)>(
                &::GlobalNamespace::INetworkPlayer::Join)>::methodInfo());

    DECLARE_OVERRIDE_METHOD_MATCH(bool, get_isWaitingOnJoin, &GlobalNamespace::INetworkPlayer::get_isWaitingOnJoin);
    DECLARE_OVERRIDE_METHOD_MATCH(bool, get_canInvite, &GlobalNamespace::INetworkPlayer::get_canInvite);
    DECLARE_OVERRIDE_METHOD_MATCH(void, Invite, &GlobalNamespace::INetworkPlayer::Invite);
    DECLARE_OVERRIDE_METHOD_MATCH(bool, get_isWaitingOnInvite, &GlobalNamespace::INetworkPlayer::get_isWaitingOnInvite);
    DECLARE_OVERRIDE_METHOD_MATCH(bool, get_canKick, &GlobalNamespace::INetworkPlayer::get_canKick);
    DECLARE_OVERRIDE_METHOD_MATCH(void, Kick, &GlobalNamespace::INetworkPlayer::Kick);
    DECLARE_OVERRIDE_METHOD_MATCH(bool, get_canLeave, &GlobalNamespace::INetworkPlayer::get_canLeave);
    DECLARE_OVERRIDE_METHOD_MATCH(void, Leave, &GlobalNamespace::INetworkPlayer::Leave);
    DECLARE_OVERRIDE_METHOD_MATCH(bool, get_canBlock, &GlobalNamespace::INetworkPlayer::get_canBlock);
    DECLARE_OVERRIDE_METHOD_MATCH(void, Block, &GlobalNamespace::INetworkPlayer::Block);
    DECLARE_OVERRIDE_METHOD_MATCH(bool, get_canUnblock, &GlobalNamespace::INetworkPlayer::get_canUnblock);
    DECLARE_OVERRIDE_METHOD_MATCH(void, Unblock, &GlobalNamespace::INetworkPlayer::Unblock);
    DECLARE_OVERRIDE_METHOD_MATCH(void, SendJoinResponse, &GlobalNamespace::INetworkPlayer::SendJoinResponse,
                                  bool accept);
    DECLARE_OVERRIDE_METHOD_MATCH(void, SendInviteResponse, &GlobalNamespace::INetworkPlayer::SendInviteResponse,
                                  bool accept);

public:
    void updateFromRoom(const xc::multiplayer::PublicRoomInfo& room);
    std::string roomCodeStr() const;
    std::string signatureStr() const;

    GlobalNamespace::INetworkPlayer* asNetworkPlayer() noexcept {
        return reinterpret_cast<GlobalNamespace::INetworkPlayer*>(this);
    }
};

namespace xc::quest::ui {

/// Drives Beat Saber 1.40.8's native GameServerBrowserViewController (1:1 port of PC ServerBrowserPresenter.cs).
class NativeServerBrowser {
public:
    static NativeServerBrowser& instance() noexcept;

    /// Activates XC overrides (hiding vanilla filter / placeholder objects & wiring native events)
    /// or restores vanilla GameServerBrowserViewController cleanly on deactivation.
    void setXcActive(GlobalNamespace::GameServerBrowserViewController* view, bool active) noexcept;

    /// Clears the table selection/entries and triggers a fresh public rooms load (call after view is active).
    void prepareAndReload() noexcept;

    /// Fetches public rooms from REST GET /rooms and diffs against current signature.
    void reload() noexcept;

    /// 5-second periodic auto-refresh called from tickUiMainThread() while XcPage::MpBrowser is active.
    void tickAutoRefresh() noexcept;

    /// Whether the native browser is currently owned by XC.
    bool isActive() const noexcept;

    /// Releases all SafePtrUnity / SafePtr handles on soft restart (BSML::Events::onGameDidRestart).
    void resetHandles() noexcept;

private:
    NativeServerBrowser() = default;
};

}  // namespace xc::quest::ui
