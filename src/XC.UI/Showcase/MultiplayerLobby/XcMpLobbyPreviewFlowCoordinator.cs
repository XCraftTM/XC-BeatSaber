#nullable enable
using System;
using HMUI;
using XC.UI.Core;
using Zenject;

namespace XC.UI.Showcase.MultiplayerLobby
{
    /// <summary>
    /// BSML-free 3-screen <see cref="XcFlowCoordinatorBase"/> presenting the redesigned
    /// Multiplayer+-inspired XC Multiplayer Lobby UI preview:
    /// Left Screen = Beat Saber's native Solo <c>GameplaySetupViewController</c> (Modifiers, Environments,
    /// Colors, Player Options, Mods — no cramped Multiplayer tab),
    /// Center Screen = Quick Controls + Selected Beatmap Stage + Room Settings,
    /// Right Screen = large <see cref="Components.XcTable"/> Player Leaderboard &amp; Last Results with
    /// Steam / Meta / Gamepad platform icons.
    /// </summary>
    public sealed class XcMpLobbyPreviewFlowCoordinator : XcFlowCoordinatorBase
    {
        private readonly XcMpLobbyPreviewState _state = new XcMpLobbyPreviewState();

        private XcMpLobbyCenterViewController _center = null!;
        private XcMpLobbyLeftViewController _fallbackLeft = null!;
        private XcMpLobbyRightViewController _right = null!;
        private ViewController? _nativeLeft;
        private Action? _prepareNativeLeft;

        /// <summary>Injects the Center, fallback Left, and Right Lobby preview view controllers.</summary>
        [Inject]
        public void Construct(
            XcMpLobbyCenterViewController center,
            XcMpLobbyLeftViewController left,
            XcMpLobbyRightViewController right)
        {
            _center = center;
            _fallbackLeft = left;
            _right = right;

            _center.BindState(_state);
            _fallbackLeft.BindState(_state);
            _right.BindState(_state);
        }

        /// <summary>
        /// Mounts Beat Saber's native Solo <c>GameplaySetupViewController</c> on the Left Screen
        /// so third-party mod tabs (BetterSongSearch, BeatLeader, etc.) and Solo Modifiers work natively.
        /// </summary>
        public void UseNativeLeftScreen(ViewController nativeLeftScreen, Action? prepareBeforeActivate = null)
        {
            _nativeLeft = nativeLeftScreen;
            _prepareNativeLeft = prepareBeforeActivate;
        }

        /// <inheritdoc />
        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            _prepareNativeLeft?.Invoke();

            if (firstActivation)
            {
                SetTitle("XC MULTIPLAYER - LOBBY PREVIEW");
                showBackButton = true;
                MountScreens(center: _center, left: _nativeLeft ?? _fallbackLeft, right: _right);
            }
            else if (addedToHierarchy && _nativeLeft != null)
            {
                SetLeftScreen(_nativeLeft, ViewController.AnimationType.In);
            }
        }
    }
}
