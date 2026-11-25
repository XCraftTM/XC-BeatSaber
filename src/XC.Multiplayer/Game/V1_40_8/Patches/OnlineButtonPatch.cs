#nullable enable
using SiraUtil.Affinity;
using SiraUtil.Logging;
using XC.Core.Api;
using XC.Multiplayer.Session;
using XC.Multiplayer.Game.V1_40_8.Ui;

namespace XC.Multiplayer.Game.V1_40_8.Patches
{
    /// <summary>
    /// The main menu's "Online" button opens XC Multiplayer instead of the vanilla
    /// multiplayer (which XC does not use).
    /// </summary>
    /// <remarks>
    /// Target   : MainFlowCoordinator.HandleMainMenuViewControllerDidFinish(MainMenuViewController, MainMenuViewController.MenuButton)  (docs/game-hooks.md#h1)
    /// Kind     : Prefix
    /// Purpose  : One way into multiplayer. Off when the module is disabled or ReplaceOnlineButton is false.
    /// Verified : 1.40.8
    /// On update: The method is private, so its name is given as a string; MenuButton.Multiplayer must still mean "Online".
    /// </remarks>
    internal sealed class OnlineButtonPatch : IAffinity
    {
        private readonly IXcModuleState<MultiplayerModule> _state;
        private readonly MultiplayerSession _session;
        private readonly IXcPages _pages;
        private readonly SiraLog _log;

        public OnlineButtonPatch(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, IXcPages pages, SiraLog log)
        {
            _state = state;
            _session = session;
            _pages = pages;
            _log = log;
        }

        [AffinityPrefix]
        [AffinityPatch(typeof(MainFlowCoordinator), "HandleMainMenuViewControllerDidFinish")]
        private bool BeforeMainMenuButton(MainMenuViewController.MenuButton subMenuType)
        {
            if (!_state.IsEnabled || !_session.Config.ReplaceOnlineButton || subMenuType != MainMenuViewController.MenuButton.Multiplayer)
            {
                return true;
            }

            _log.Info("Online button: opening XC Multiplayer.");
            _pages.OpenFromMainMenu<XcLobbyFlowCoordinator>();
            return false;
        }
    }
}
