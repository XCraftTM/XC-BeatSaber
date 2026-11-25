#nullable enable
using SiraUtil.Logging;
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Session;
using XC.Protocol.Models;
using Zenject;

namespace XC.Multiplayer.Gameplay
{
    /// <summary>
    /// Runs inside a multiplayer level: holds the song until the server start time,
    /// reports "loaded", releases the song in sync and streams live scores.
    /// </summary>
    internal sealed class RoundGameplayController : XcModuleBehaviour<MultiplayerModule>, ITickable
    {
        private const float MillisecondsPerSecond = 1000f;

        private readonly MultiplayerSession _session;
        private readonly ISongStartGate _gate;
        private readonly IScoreSource _scores;
        private readonly Game.V1_40_8.ScoreSubmissionBlocker _submissionBlocker;
        private readonly SiraLog _log;

        private ActiveRound? _round;
        private bool _released;
        private long _nextScoreSendServerMs;

        public RoundGameplayController(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, ISongStartGate gate,
            IScoreSource scores, Game.V1_40_8.ScoreSubmissionBlocker submissionBlocker, SiraLog log)
            : base(state)
        {
            _session = session;
            _gate = gate;
            _scores = scores;
            _submissionBlocker = submissionBlocker;
            _log = log;
        }

        public void Tick()
        {
            if (_round == null || _round != _session.Round || _round.StartTimeServerMs is not long startServerMs)
            {
                return;
            }

            long nowServerMs = _session.ServerTimeMs;
            if (!_released && _gate.IsHolding && nowServerMs >= startServerMs)
            {
                _released = true;
                _gate.Release((nowServerMs - startServerMs) / MillisecondsPerSecond);
            }

            if (_released && nowServerMs >= _nextScoreSendServerMs)
            {
                _nextScoreSendServerMs = nowServerMs + (long)(MillisecondsPerSecond / System.Math.Max(1, _session.Config.ScoreSendRateHz));
                ScoreSnapshot snapshot = _scores.Snapshot();
                snapshot.SongTimeMs = (int)System.Math.Max(0, nowServerMs - startServerMs);
                _round.LastScore = snapshot;
                _session.SendScore(snapshot);
            }
        }

        protected override void OnModuleEnabled()
        {
            _round = _session.Round;
            if (_round == null)
            {
                return;
            }

            _log.Info($"Multiplayer level: {_round.Selection.SongName} with {_round.Participants.Count} player(s).");
            if (!_round.AllowScoreSubmission)
            {
                _submissionBlocker.Block("multiplayer round");
            }

            _gate.Held += OnSongHeld;
            _gate.Arm();
        }

        protected override void OnModuleDisabled()
        {
            _gate.Held -= OnSongHeld;

            // Never leave the player in a frozen level when the module is switched off.
            if (_gate.IsHolding && !_released)
            {
                _released = true;
                _gate.Release(0f);
            }

            _round = null;
        }

        private void OnSongHeld() => _session.SendLevelLoaded(true);
    }
}
