#nullable enable
using System.Linq;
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
        private readonly ILevelInfoSource _levels;
        private readonly SiraLog _log;

        public RoundLauncher(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, ILevelLauncher launcher, ILevelInfoSource levels, SiraLog log)
            : base(state)
        {
            _session = session;
            _launcher = launcher;
            _levels = levels;
            _log = log;
        }

        protected override void OnModuleEnabled() => _session.RoundLoading += OnRoundLoading;

        protected override void OnModuleDisabled() => _session.RoundLoading -= OnRoundLoading;

        private void OnRoundLoading(ActiveRound round)
        {
            // Each player's own difficulty/modifiers where the room allows them; spectators see
            // the target's. A difficulty the local copy does not have falls back to the room's.
            RoomModel? room = _session.Room;
            int player = round.IsSpectating ? round.SpectateTargetId : room?.LocalPlayerId ?? 0;
            LevelSelection selection = room?.SelectionFor(player, round.Selection) ?? round.Selection;
            if (selection != round.Selection && !_levels.Difficulties(selection.Level.LevelId, selection.Level.Characteristic).Contains(selection.Level.Difficulty))
            {
                selection = round.Selection;
            }

            // Safety guard: never launch or spectate a map whose SongCore mod requirements are missing.
            System.Collections.Generic.IReadOnlyList<string> required = selection.RequiredCapabilities.Count > 0
                ? selection.RequiredCapabilities
                : _levels.RequiredCapabilities(selection.Level);
            System.Collections.Generic.IReadOnlyList<string> missing = _levels.MissingCapabilities(required);
            if (missing.Count > 0)
            {
                _log.Warn($"Blocked {(round.IsSpectating ? "spectating" : "launching")} {selection.SongName}: missing required mod(s): {string.Join(", ", missing)}.");
                if (round.IsSpectating)
                {
                    _session.EndSpectating();
                }
                else
                {
                    _session.SendLevelLoaded(false);
                }

                return;
            }

            // Spectators play the notes locally without sabers (the watched player's cuts are
            // replayed, #3 stage B) and cannot fail.
            selection = round.IsSpectating ? WithNoFail(selection) : selection;
            _log.Info($"Loading {selection.SongName} [{selection.Level.Difficulty}] ({selection.Modifiers}){(round.IsSpectating ? " to spectate" : string.Empty)}.");
            try
            {
                if (_launcher.Start(selection, round.JoinOffsetSec, outcome => OnLevelFinished(round, outcome), startInAdvanceAndClearNotes: !round.IsSpectating))
                {
                    _session.SetInLevel(true);
                    return;
                }
            }
            catch (System.Exception ex)
            {
                _log.Error($"Level launch failed: {ex}");
            }

            if (round.IsSpectating)
            {
                _session.EndSpectating();
            }
            else
            {
                _session.SendLevelLoaded(false);
            }
        }

        private static LevelSelection WithNoFail(LevelSelection selection) => new LevelSelection
        {
            Level = selection.Level,
            SongName = selection.SongName,
            SongAuthor = selection.SongAuthor,
            Mapper = selection.Mapper,
            Modifiers = selection.Modifiers | ModifierFlags.NoFail,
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
