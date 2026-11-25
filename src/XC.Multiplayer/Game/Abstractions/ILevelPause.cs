#nullable enable
namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>
    /// Pause in multiplayer levels: the game's own pause menu, but the level keeps running
    /// (song, notes, score), so the round stays in sync.
    /// </summary>
    internal interface ILevelPause
    {
        /// <summary>True while pausing keeps the level running (set for multiplayer rounds).</summary>
        bool KeepLevelRunning { get; set; }
    }
}
