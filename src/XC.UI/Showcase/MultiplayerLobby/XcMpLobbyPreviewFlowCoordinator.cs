#nullable enable
using XC.UI.Core;
using Zenject;

namespace XC.UI.Showcase.MultiplayerLobby
{
    /// <summary>
    /// BSML-free 3-screen <see cref="XcFlowCoordinatorBase"/> presenting the redesigned
    /// Multiplayer+-inspired XC Multiplayer Lobby UI preview (Left: Solo Modifiers &amp; state switches,
    /// Center: Quick Controls + Selected Beatmap Stage + Room Settings, Right: large <see cref="Components.XcTable"/>
    /// Player Leaderboard &amp; Last Results with Steam / Meta / Gamepad platform icons).
    /// </summary>
    public sealed class XcMpLobbyPreviewFlowCoordinator : XcFlowCoordinatorBase
    {
        private readonly XcMpLobbyPreviewState _state = new XcMpLobbyPreviewState();

        private XcMpLobbyCenterViewController _center = null!;
        private XcMpLobbyLeftViewController _left = null!;
        private XcMpLobbyRightViewController _right = null!;

        /// <summary>Injects the Left, Center, and Right Lobby preview view controllers.</summary>
        [Inject]
        public void Construct(
            XcMpLobbyCenterViewController center,
            XcMpLobbyLeftViewController left,
            XcMpLobbyRightViewController right)
        {
            _center = center;
            _left = left;
            _right = right;

            _center.BindState(_state);
            _left.BindState(_state);
            _right.BindState(_state);
        }

        /// <inheritdoc />
        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            if (firstActivation)
            {
                SetTitle("XC MULTIPLAYER - LOBBY PREVIEW");
                showBackButton = true;
                MountScreens(center: _center, left: _left, right: _right);
            }
        }
    }
}
