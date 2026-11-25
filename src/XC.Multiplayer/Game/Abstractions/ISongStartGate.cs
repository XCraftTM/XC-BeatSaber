#nullable enable
using System;

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>
    /// Holds the song at time 0 when the level is ready, so all players can start it
    /// at the same server time (gameplay context, game-hooks H5).
    /// </summary>
    internal interface ISongStartGate
    {
        /// <summary>Turns holding on for this level. Must be called before the song would start.</summary>
        void Arm();

        /// <summary>True while the level is loaded and the song is being held.</summary>
        bool IsHolding { get; }

        /// <summary>Raised once when the level is ready and the song is held.</summary>
        event Action? Held;

        /// <summary>Starts the song; <paramref name="lateBySec"/> &gt; 0 skips ahead to catch up.</summary>
        void Release(float lateBySec);

        /// <summary>
        /// Jumps to the synchronized position after a pause (E3).
        /// <paramref name="secondsSinceStart"/> is real time since the server start time.
        /// </summary>
        void Resync(float secondsSinceStart);

        /// <summary>Raised when the player resumes after a pause.</summary>
        event Action? Resumed;
    }
}
