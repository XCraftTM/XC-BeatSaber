#nullable enable
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Session;

namespace XC.Multiplayer.Gameplay
{
    /// <summary>
    /// Pause in a multiplayer level: the game's own pause menu, but the song keeps running
    /// (the round stays in sync, see <see cref="ILevelPause"/>). No difficulty switch or
    /// restart during a level.
    /// </summary>
    internal sealed class MultiplayerPauseMenu : XcModuleBehaviour<MultiplayerModule>
    {
        private readonly MultiplayerSession _session;
        private readonly ILevelPause _pause;

        public MultiplayerPauseMenu(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, ILevelPause pause)
            : base(state)
        {
            _session = session;
            _pause = pause;
        }

        protected override void OnModuleEnabled() => _pause.KeepLevelRunning = _session.Round != null;

        protected override void OnModuleDisabled() => _pause.KeepLevelRunning = false;
    }
}
