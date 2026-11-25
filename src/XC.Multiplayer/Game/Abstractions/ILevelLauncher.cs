#nullable enable
using System;
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>Starts a beatmap as a regular solo level (menu context, game-hooks H2/H3).</summary>
    internal interface ILevelLauncher
    {
        /// <summary>
        /// Starts <paramref name="selection"/> with its forced modifiers.
        /// <paramref name="finished"/> runs after the player is back in the menu.
        /// Returns false if the level is not installed.
        /// </summary>
        bool Start(LevelSelection selection, Action<LevelOutcome> finished);
    }
}
