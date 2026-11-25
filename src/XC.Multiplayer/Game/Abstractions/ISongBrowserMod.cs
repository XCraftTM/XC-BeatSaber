#nullable enable
using System;

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>An installed song search/download mod that can be opened from the lobby.</summary>
    internal interface ISongBrowserMod
    {
        /// <summary>True if the mod is installed and could be found.</summary>
        bool IsAvailable { get; }

        /// <summary>
        /// Raised with the level id when the player pressed the mod's "Select" button (its
        /// "Play" while opened from the XC lobby); the mod has closed itself by then.
        /// </summary>
        event Action<string>? LevelChosen;

        /// <summary>Opens the mod on top of the current menu; closing it returns there.</summary>
        void Open();
    }
}
