#nullable enable
using System;

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>
    /// Pause handling in multiplayer levels: the vanilla pause (which stops the song) is
    /// replaced, so the round stays in sync; XC shows its own overlay instead.
    /// </summary>
    internal interface ILevelPause
    {
        /// <summary>True while XC replaces the vanilla pause (set by the round controller).</summary>
        bool ReplaceVanillaPause { get; set; }

        /// <summary>The player asked to pause (pause button, focus lost) while replaced.</summary>
        event Action? PauseRequested;

        /// <summary>Leaves the level to the menu (like "Menu" in the vanilla pause menu).</summary>
        void ReturnToMenu();
    }
}
