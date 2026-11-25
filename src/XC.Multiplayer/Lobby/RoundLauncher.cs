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
            _log.Info($"Loading {round.Selection.SongName} [{round.Selection.Level.Difficulty}]{(round.IsSpectating ? " to spectate" : string.Empty)}.");

            // Spectators watch without notes (Zen mode) and cannot fail.
            LevelSelection selection = round.IsSpectating ? WithoutNotes(round.Selection) : round.Selection;
            if (_launcher.Start(selection, round.JoinOffsetSec, outcome => OnLevelFinished(round, outcome)))
            {
                _session.SetInLevel(true);
            }
            else if (!round.IsSpectating)
            {
                _session.SendLevelLoaded(false);
            }
        }

        private static LevelSelection WithoutNotes(LevelSelection selection) => new LevelSelection
        {
            Level = selection.Level,
            SongName = selection.SongName,
            SongAuthor = selection.SongAuthor,
            Mapper = selection.Mapper,
            Modifiers = selection.Modifiers | ModifierFlags.ZenMode | ModifierFlags.NoFail,
            SongSpeed = selection.SongSpeed,
        };

        private void OnLevelFinished(ActiveRound round, LevelOutcome outcome)
        {
            _log.Info($"Level ended: {outcome.EndReason}, {outcome.Score} points.");
            if (round.IsSpectating)
            {
                _session.EndSpectating();
                _session.SetInLevel(false);
                return;
            }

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
