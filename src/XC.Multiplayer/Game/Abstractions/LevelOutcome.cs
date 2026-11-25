#nullable enable
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>How a locally played level ended (our type).</summary>
    internal sealed class LevelOutcome
    {
        public LevelOutcome(LevelEndReason endReason, int score, int misses, int maxCombo)
        {
            EndReason = endReason;
            Score = score;
            Misses = misses;
            MaxCombo = maxCombo;
        }

        public LevelEndReason EndReason { get; }

        public int Score { get; }

        public int Misses { get; }

        public int MaxCombo { get; }
    }
}
