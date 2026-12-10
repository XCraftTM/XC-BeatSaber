#nullable enable
using SiraUtil.Affinity;
using XC.Core.Api;
using XC.Multiplayer.Game.V1_40_8.Ui;

namespace XC.Multiplayer.Game.V1_40_8.Patches
{
    /// <summary>
    /// Lets XC reuse the vanilla player list: while the XC lobby is shown, the view
    /// controller's own activation (which reads the disconnected vanilla session and
    /// would throw) is skipped; XC fills the inner table itself.
    /// </summary>
    /// <remarks>
    /// Target   : ServerPlayerListViewController.DidActivate(bool, bool, bool) and DidDeactivate(bool, bool)  (docs/game-hooks.md#h1b)
    /// Kind     : Prefix
    /// Purpose  : Vanilla-looking player list in the XC lobby.
    /// Verified : 1.40.8
    /// On update: DidActivate must still only subscribe to vanilla lobby models and call SetDataToTable.
    /// The methods are protected, so their names are given as strings.
    /// </remarks>
    internal sealed class ServerPlayerListPatch : IAffinity
    {
        private readonly IXcModuleState<MultiplayerModule> _state;
        private readonly VanillaUiGuard _guard;

        public ServerPlayerListPatch(IXcModuleState<MultiplayerModule> state, VanillaUiGuard guard)
        {
            _state = state;
            _guard = guard;
        }

        [AffinityPrefix]
        [AffinityPatch(typeof(ServerPlayerListViewController), "DidActivate")]
        private bool BeforeDidActivate() => !(_state.IsEnabled && _guard.XcLobbyActive);

        [AffinityPrefix]
        [AffinityPatch(typeof(ServerPlayerListViewController), "DidDeactivate")]
        private bool BeforeDidDeactivate() => !(_state.IsEnabled && _guard.XcLobbyActive);
    }
}
