#nullable enable

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>
    /// Prevents leaderboard mods (ScoreSaber, BeatLeader) from uploading a level's score (E4).
    /// Implemented once per game version.
    /// </summary>
    internal interface IScoreSubmissionBlocker
    {
        /// <summary>Blocks score submission for the current level with the given reason.</summary>
        void Block(string reason);
    }
}
