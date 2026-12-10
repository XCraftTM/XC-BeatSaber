#nullable enable
using SiraUtil.Submissions;
using XC.Multiplayer.Game.Abstractions;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>Disables leaderboard submission for this level (E4, game-hooks H11).</summary>
    internal sealed class ScoreSubmissionBlocker : IScoreSubmissionBlocker
    {
        private const string Source = "XC Multiplayer";

        private readonly Submission? _submission;

        public ScoreSubmissionBlocker([Zenject.InjectOptional] Submission? submission) => _submission = submission;

        public void Block(string reason) => _submission?.DisableScoreSubmission(Source, reason);
    }
}
