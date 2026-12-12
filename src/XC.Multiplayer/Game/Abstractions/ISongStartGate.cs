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

        /// <summary>True while the level audio is actively playing.</summary>
        bool IsPlaying { get; }

        /// <summary>Current local beatmap song time in seconds (0 if not initialized).</summary>
        float CurrentSongTimeSec { get; }

        /// <summary>Song playback speed multiplier (1.0 for normal speed).</summary>
        float TimeScale { get; }

        /// <summary>Expected beatmap song time in seconds for <paramref name="roundSec"/>.</summary>
        float ExpectedSongTimeSec(float roundSec);

        /// <summary>Raised once when the level is ready and the song is held.</summary>
        event Action? Held;

        /// <summary>
        /// Round time (real seconds since the server start time) at which this level's
        /// audio begins: 0 normally, later for a practice start (joining mid-song).
        /// Valid while <see cref="IsHolding"/>.
        /// </summary>
        float LevelStartRoundSec { get; }

        /// <summary>Starts the song at the position matching <paramref name="roundSec"/> (real seconds since the round start).</summary>
        void ReleaseAtRoundTime(float roundSec);

        /// <summary>Jumps to the position matching <paramref name="roundSec"/>, e.g. after a pause (E3).</summary>
        void Resync(float roundSec);

        /// <summary>
        /// How far the running song is ahead (+) or behind (−) of where it should be at round
        /// time <paramref name="roundSec"/>, in seconds; null while not playing.
        /// </summary>
        float? DriftSec(float roundSec);

        /// <summary>Raised when the player resumes after a pause.</summary>
        event Action? Resumed;

        /// <summary>True while Beat Saber's scene manager is mid-transition (e.g. level load fade).</summary>
        bool IsSceneInTransition { get; }

        /// <summary>Returns the player straight to the lobby (e.g. when the host ended the round).</summary>
        void ReturnToMenu();
    }
}
