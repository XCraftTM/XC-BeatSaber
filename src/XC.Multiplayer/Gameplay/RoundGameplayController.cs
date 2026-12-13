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
        private readonly SpectatorSyncCalibrator _spectatorCalibrator;
        private readonly SiraLog _log;

        // Below this the countdown would be cut short (late LevelStart); then it is skipped.
        private const float MinCountdownSec = 1.5f;

        private ActiveRound? _round;
        private bool _countdownShown;
        private bool _released;
        private bool _loadedReported;
        private bool _pendingForcedExit;
        private long _nextScoreSendServerMs;
        private long _nextDriftCheckServerMs;
        private int _driftChecks;
        private const float DriftCheckSec = 2f;
        private const float MaxDriftSec = 0.03f;
        private const float SpectatorDriftCheckSec = 1.0f;
        private const float SpectatorMaxDriftSec = 0.045f;
        private const int DriftLogEvery = 5;

        public RoundGameplayController(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, ISongStartGate gate,
            IScoreSource scores, IScoreSubmissionBlocker submissionBlocker, IStartCountdown countdown,
            SpectatorSyncCalibrator spectatorCalibrator, SiraLog log)
            : base(state)
        {
            _session = session;
            _gate = gate;
            _scores = scores;
            _submissionBlocker = submissionBlocker;
            _countdown = countdown;
            _spectatorCalibrator = spectatorCalibrator;
            _log = log;
        }

        public void Tick()
        {
            if (_pendingForcedExit)
            {
                if (!_gate.IsSceneInTransition)
                {
                    _pendingForcedExit = false;
                    _log.Info("Session or round ended during level load — returning to menu.");
                    _gate.ReturnToMenu();
                }

                return;
            }

            if (_round == null)
            {
                return;
            }

            if (_round != _session.Round)
            {
                // Round ended on the server (e.g. host pressed End Round) or forced disconnect (kicked/banned/timeout).
                bool shouldReturnToLobby = _session.Room != null && !_round.ResultSent
                    && (_session.Room.Phase == RoomPhase.Lobby || !_round.StartTimeServerMs.HasValue);
                bool forcedDisconnect = _session.ForcedDisconnect;
                _round = null;
                if (shouldReturnToLobby || forcedDisconnect)
                {
                    if (_gate.IsSceneInTransition)
                    {
                        _pendingForcedExit = true;
                    }
                    else
                    {
                        _log.Info(forcedDisconnect
                            ? "Session ended by kick/ban/timeout while in level — returning to menu."
                            : "Round ended by server while in level — returning to lobby.");
                        _gate.ReturnToMenu();
                    }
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

            // Normally the song is released at the round start (or LevelStartRoundSec for jump-in).
            // Spectators joining a running round release immediately once loaded so they never stall
            // waiting for the jump-in load buffer if their scene loaded quickly.
            if (!_released && _gate.IsHolding)
            {
                bool readyToRelease = (_round.IsSpectating && _gate.LevelStartRoundSec > 0f)
                    || nowServerMs >= startServerMs + (long)(_gate.LevelStartRoundSec * MillisecondsPerSecond);
                if (readyToRelease)
                {
                    _released = true;
                    _gate.ReleaseAtRoundTime(TargetRoundSec(startServerMs, nowServerMs));
                }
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
        /// (or <see cref="SpectatorDriftCheckSec"/> with cut-delay calibration while spectating)
        /// and seeks back when it exceeds the tolerance.
        /// </summary>
        private void CheckDrift(long startServerMs, long nowServerMs)
        {
            if (!_released || nowServerMs < _nextDriftCheckServerMs || _round == null)
            {
                return;
            }

            bool spectating = _round.IsSpectating;
            float cooldownSec = spectating ? SpectatorDriftCheckSec : DriftCheckSec;
            float maxDriftSec = spectating ? SpectatorMaxDriftSec : MaxDriftSec;
            _nextDriftCheckServerMs = nowServerMs + (long)(cooldownSec * MillisecondsPerSecond);

            float targetRoundSec = TargetRoundSec(startServerMs, nowServerMs);
            float? drift = _gate.DriftSec(targetRoundSec);
            if (drift == null)
            {
                return;
            }

            if (System.Math.Abs(drift.Value) > maxDriftSec)
            {
                _gate.Resync(targetRoundSec);
                _log.Info(spectating
                    ? $"Spectator song drifted {drift.Value * MillisecondsPerSecond:+0;-0} ms (bias {_spectatorCalibrator.BiasSec * MillisecondsPerSecond:+0;-0;0} ms), corrected."
                    : $"Song drifted {drift.Value * MillisecondsPerSecond:+0;-0} ms from the round clock, corrected.");
            }
            else if (++_driftChecks % DriftLogEvery == 1)
            {
                _log.Info($"Sync: song {drift.Value * MillisecondsPerSecond:+0;-0} ms from the round clock.");
            }
        }

        private float TargetRoundSec(long startServerMs, long nowServerMs)
        {
            float rawRoundSec = (nowServerMs - startServerMs) / MillisecondsPerSecond;
            if (_round?.IsSpectating != true)
            {
                return rawRoundSec;
            }

            float scale = System.Math.Max(0.01f, _gate.TimeScale);
            return System.Math.Max(0f, rawRoundSec - _spectatorCalibrator.BiasSec / scale);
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
                if (_session.ForcedDisconnect || (_session.IsInLevel && _session.Room != null))
                {
                    _pendingForcedExit = true;
                }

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
            _pendingForcedExit = false;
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

            float roundSec = TargetRoundSec(startServerMs, _session.ServerTimeMs);
            float maxDrift = _round.IsSpectating ? SpectatorMaxDriftSec : MaxDriftSec;
            float? drift = _gate.DriftSec(roundSec);
            if (!drift.HasValue || System.Math.Abs(drift.Value) > maxDrift)
            {
                _gate.Resync(roundSec);
            }
        }
    }
}
