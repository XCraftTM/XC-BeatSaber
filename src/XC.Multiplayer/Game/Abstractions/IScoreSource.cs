#nullable enable
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>Live score of the local player (gameplay context, game-hooks H6).</summary>
    internal interface IScoreSource
    {
        /// <summary>Current values; the song time is filled by the caller.</summary>
        ScoreSnapshot Snapshot();
    }
}
