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
        private readonly IScoreSubmissionBlocker _submissionBlocker;
        private readonly IStartCountdown _countdown;
        private readonly SiraLog _log;

        // Below this the countdown would be cut short (late LevelStart); then it is skipped.
        private const float MinCountdownSec = 1.5f;

        private ActiveRound? _round;
        private bool _countdownShown;
        private bool _released;
        private bool _loadedReported;
        private long _nextScoreSendServerMs;
        private long _nextDriftCheckServerMs;
        private int _driftChecks;
        private const float DriftCheckSec = 2f;
        private const float MaxDriftSec = 0.03f;
        private const int DriftLogEvery = 5;

        public RoundGameplayController(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, ISongStartGate gate,
            IScoreSource scores, IScoreSubmissionBlocker submissionBlocker, IStartCountdown countdown, SiraLog log)
            : base(state)
        {
            _session = session;
            _gate = gate;
            _scores = scores;
            _submissionBlocker = submissionBlocker;
            _countdown = countdown;
            _log = log;
        }

        public void Tick()
        {
            if (_round == null)
            {
                return;
            }

            if (_round != _session.Round)
            {
                // Round ended on the server (e.g. host pressed End Round) or disconnected.
                bool shouldReturnToLobby = _session.Room?.Phase == RoomPhase.Lobby && (!_round.ResultSent || _round.IsSpectating);
                _round = null;
                if (shouldReturnToLobby)
                {
                    _log.Info("Round ended by server while in level — returning to lobby.");
                    _gate.ReturnToMenu();
                }
                else
                {
                    // Disconnected while waiting at the start gate: never freeze the level.
                    ReleaseGateIfHolding();
                }

                return;
            }

            if (_round.StartTimeServerMs is not long startServerMs)
            {
                return;
            }

            long nowServerMs = _session.ServerTimeMs;
            ShowCountdownOnce(startServerMs, nowServerMs);

            // Normally the song is released at the round start; a player who joined
            // mid-song is released when the round reaches the level's start position.
            if (!_released && _gate.IsHolding
                && nowServerMs >= startServerMs + (long)(_gate.LevelStartRoundSec * MillisecondsPerSecond))
            {
                _released = true;
                _gate.ReleaseAtRoundTime((nowServerMs - startServerMs) / MillisecondsPerSecond);
            }

            CheckDrift(startServerMs, nowServerMs);

            if (_released && !_round.IsSpectating && nowServerMs >= _nextScoreSendServerMs)
            {
                _nextScoreSendServerMs = nowServerMs + (long)(MillisecondsPerSecond / System.Math.Max(1, _session.Config.ScoreSendRateHz));
                ScoreSnapshot snapshot = _scores.Snapshot();
                snapshot.SongTimeMs = (int)System.Math.Max(0, nowServerMs - startServerMs);
                _round.LastScore = snapshot;
                _session.SendScore(snapshot);
            }
        }

        /// <summary>
        /// Keeps the song on the shared clock: measures the drift every <see cref="DriftCheckSec"/>
        /// and seeks back when it is larger than <see cref="MaxDriftSec"/> (e.g. after audio hiccups).
        /// </summary>
        private void CheckDrift(long startServerMs, long nowServerMs)
        {
            if (!_released || nowServerMs < _nextDriftCheckServerMs)
            {
                return;
            }

            _nextDriftCheckServerMs = nowServerMs + (long)(DriftCheckSec * MillisecondsPerSecond);
            float roundSec = (nowServerMs - startServerMs) / MillisecondsPerSecond;
            float? drift = _gate.DriftSec(roundSec);
            if (drift == null)
            {
                return;
            }

            if (System.Math.Abs(drift.Value) > MaxDriftSec)
            {
                _gate.Resync(roundSec);
                _log.Info($"Song drifted {drift.Value * MillisecondsPerSecond:+0;-0} ms from the round clock, corrected.");
            }
            else if (++_driftChecks % DriftLogEvery == 1)
            {
                _log.Info($"Sync: song {drift.Value * MillisecondsPerSecond:+0;-0} ms from the round clock.");
            }
        }

        /// <summary>"Ready, Set, Go" up to the shared start (not for jump-in, spectating or restarts).</summary>
        private void ShowCountdownOnce(long startServerMs, long nowServerMs)
        {
            if (_countdownShown || _released || !_gate.IsHolding || _round == null || _round.IsSpectating || _gate.LevelStartRoundSec > 0f)
            {
                return;
            }

            _countdownShown = true;
            float seconds = (startServerMs - nowServerMs) / MillisecondsPerSecond;
            if (seconds >= MinCountdownSec)
            {
                _countdown.Show(seconds);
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
            _gate.Resumed += OnResumed;
            _gate.Arm();
        }

        protected override void OnModuleDisabled()
        {
            _gate.Held -= OnSongHeld;
            _gate.Resumed -= OnResumed;
            ReleaseGateIfHolding();
            _round = null;
        }

        private void ReleaseGateIfHolding()
        {
            // Never leave the player in a frozen level when the module is switched off or the round ends.
            if (_gate.IsHolding && !_released)
            {
                _released = true;
                _gate.ReleaseAtRoundTime(_gate.LevelStartRoundSec);
            }
        }

        private void OnSongHeld()
        {
            if (_round?.IsSpectating == true)
            {
                return;   // the server does not know spectators
            }

            // First hold in this level always reports LevelLoaded; only a subsequent hold
            // (restart from pause) skips a second LevelLoaded and blocks score submission.
            if (!_loadedReported)
            {
                _loadedReported = true;
                _session.SendLevelLoaded(true);
            }
            else
            {
                _submissionBlocker.Block("restarted during a multiplayer round");
            }
        }

        private void OnResumed()
        {
            // E3: song and sabers kept running while the pause menu was open, so only resync
            // if the audio actually drifted past the tolerance (avoids an unnecessary seek hiccup).
            if (!_released || _round?.StartTimeServerMs is not long startServerMs)
            {
                return;
            }

            float roundSec = (_session.ServerTimeMs - startServerMs) / MillisecondsPerSecond;
            float? drift = _gate.DriftSec(roundSec);
            if (!drift.HasValue || System.Math.Abs(drift.Value) > MaxDriftSec)
            {
                _gate.Resync(roundSec);
            }
        }
    }
}
