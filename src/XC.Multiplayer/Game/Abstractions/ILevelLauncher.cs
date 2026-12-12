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
        /// <param name="selection">Level and forced modifiers.</param>
        /// <param name="startTimeSec">Wall-clock round offset to start at; 0 for a normal start.</param>
        /// <param name="finished">Called after the player is back in the menu.</param>
        /// <param name="startInAdvanceAndClearNotes">
        /// True for playing jump-in (gives a 1 s lead-in and filters notes before the target time);
        /// false for spectators releasing immediately so early notes are not filtered out.
        /// </param>
        bool Start(LevelSelection selection, float startTimeSec, Action<LevelOutcome> finished, bool startInAdvanceAndClearNotes = true);
    }
}
