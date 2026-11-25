#nullable enable
using SiraUtil.Logging;
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Session;
using XC.Protocol.Models;

namespace XC.Multiplayer.Lobby
{
    /// <summary>
    /// Starts the level when the server sends LoadLevel and reports the result when the
    /// player is back in the menu (menu context, which stays alive during levels).
    /// </summary>
    internal sealed class RoundLauncher : XcModuleBehaviour<MultiplayerModule>
    {
        private readonly MultiplayerSession _session;
        private readonly ILevelLauncher _launcher;
        private readonly SiraLog _log;

        public RoundLauncher(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, ILevelLauncher launcher, SiraLog log)
            : base(state)
        {
            _session = session;
            _launcher = launcher;
            _log = log;
        }

        protected override void OnModuleEnabled() => _session.RoundLoading += OnRoundLoading;

        protected override void OnModuleDisabled() => _session.RoundLoading -= OnRoundLoading;

        private void OnRoundLoading(ActiveRound round)
        {
            _log.Info($"Loading {round.Selection.SongName} [{round.Selection.Level.Difficulty}].");
            if (_launcher.Start(round.Selection, round.JoinOffsetSec, outcome => OnLevelFinished(round, outcome)))
            {
                _session.SetInLevel(true);
            }
            else
            {
                _session.SendLevelLoaded(false);
            }
        }

        private void OnLevelFinished(ActiveRound round, LevelOutcome outcome)
        {
            _log.Info($"Level ended: {outcome.EndReason}, {outcome.Score} points.");
            if (_session.Round != round)
            {
                _session.SetInLevel(false);
                return;   // the round already ended on the server (results timeout)
            }

            _session.SendLevelFinished(new PlayerResult
            {
                EndReason = outcome.EndReason,
                Score = outcome.Score,
                AccuracyBasisPoints = round.LastScore?.AccuracyBasisPoints ?? 0,
                Misses = outcome.Misses,
                MaxCombo = outcome.MaxCombo,
            });
            _session.SetInLevel(false);
        }
    }
}
