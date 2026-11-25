#nullable enable
using System;
using SiraUtil.Affinity;
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;

namespace XC.Multiplayer.Game.V1_40_8.Patches
{
    /// <summary>
    /// In multiplayer levels the vanilla pause would stop the song and break the sync, so it
    /// is skipped and XC shows its own pause overlay while the level keeps running.
    /// </summary>
    /// <remarks>
    /// Target   : PauseController.Pause()  (docs/game-hooks.md#h10-pause)
    /// Kind     : Prefix
    /// Purpose  : Pause without stopping the song (multiplayer rounds only).
    /// Verified : 1.40.8
    /// On update: Pause() must still be the single entry point (pause button, focus loss, start paused).
    /// </remarks>
    internal sealed class PausePatch : IAffinity, ILevelPause
    {
        private readonly IXcModuleState<MultiplayerModule> _state;
        private readonly IReturnToMenuController _returnToMenu;

        public PausePatch(IXcModuleState<MultiplayerModule> state, IReturnToMenuController returnToMenu)
        {
            _state = state;
            _returnToMenu = returnToMenu;
        }

        public bool ReplaceVanillaPause { get; set; }

        public event Action? PauseRequested;

        public void ReturnToMenu() => _returnToMenu.ReturnToMenu();

        [AffinityPrefix]
        [AffinityPatch(typeof(PauseController), nameof(PauseController.Pause))]
        private bool BeforePause()
        {
            if (!_state.IsEnabled || !ReplaceVanillaPause)
            {
                return true;
            }

            PauseRequested?.Invoke();
            return false;
        }
    }
}
