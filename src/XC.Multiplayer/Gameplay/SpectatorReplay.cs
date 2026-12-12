#nullable enable
using System.Collections.Generic;
using SiraUtil.Logging;
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Session;
using XC.Protocol.Models;
using Zenject;

namespace XC.Multiplayer.Gameplay
{
    /// <summary>
    /// Spectating (#3 stage B): queues the watched player's note events so they dissolve right when
    /// local song time reaches each note, and dynamically calibrates the spectator song clock against
    /// actual cut arrivals.
    /// </summary>
    internal sealed class SpectatorReplay : XcModuleBehaviour<MultiplayerModule>, ITickable
    {
        private const float MillisecondsPerSecond = 1000f;

        private readonly MultiplayerSession _session;
        private readonly INoteReplay _replay;
        private readonly ISongStartGate _gate;
        private readonly SpectatorSyncCalibrator _calibrator;
        private readonly SiraLog _log;
        private int _watchedTargetId;
        private int _queued;

        public SpectatorReplay(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, INoteReplay replay,
            ISongStartGate gate, SpectatorSyncCalibrator calibrator, SiraLog log) : base(state)
        {
            _session = session;
            _replay = replay;
            _gate = gate;
            _calibrator = calibrator;
            _log = log;
        }

        public void Tick()
        {
            ActiveRound? round = _session.Round;
            if (round == null || !round.IsSpectating)
            {
                return;
            }

            SyncWatchedTarget(round.SpectateTargetId);
            if (_gate.IsPlaying)
            {
                _replay.Tick(_gate.CurrentSongTimeSec);
            }
        }

        protected override void OnModuleEnabled()
        {
            _calibrator.Reset();
            _replay.Clear();
            _queued = 0;
            _watchedTargetId = _session.Round?.IsSpectating == true ? _session.Round.SpectateTargetId : 0;
            if (_session.Round?.IsSpectating == true)
            {
                _session.NoteEventsReceived += OnNoteEvents;
            }
        }

        protected override void OnModuleDisabled()
        {
            _session.NoteEventsReceived -= OnNoteEvents;
            _replay.Clear();
            _calibrator.Reset();
            _watchedTargetId = 0;
        }

        private void OnNoteEvents(int playerId, IReadOnlyList<NoteEvent> events)
        {
            ActiveRound? round = _session.Round;
            if (round == null || !round.IsSpectating)
            {
                return;
            }

            SyncWatchedTarget(round.SpectateTargetId);
            if (playerId != round.SpectateTargetId)
            {
                return;
            }

            bool canCalibrate = _gate.IsPlaying && round.StartTimeServerMs.HasValue;
            float unadjustedSongTimeSec = 0f;
            float currentSongTimeSec = 0f;
            float timeScale = _gate.TimeScale;
            if (canCalibrate)
            {
                float rawRoundSec = (_session.ServerTimeMs - round.StartTimeServerMs!.Value) / MillisecondsPerSecond;
                unadjustedSongTimeSec = _gate.ExpectedSongTimeSec(rawRoundSec);
                currentSongTimeSec = _gate.CurrentSongTimeSec;
            }

            for (int i = 0; i < events.Count; i++)
            {
                NoteEvent noteEvent = events[i];
                // Never dissolve immediately on arrival; Tick() applies each cut at its map timestamp.
                _replay.Enqueue(noteEvent);

                if (canCalibrate && (noteEvent.Result == NoteResult.GoodCut || noteEvent.Result == NoteResult.BadCut))
                {
                    _calibrator.RecordCut(
                        noteEvent.NoteTimeSec,
                        unadjustedSongTimeSec,
                        currentSongTimeSec,
                        _session.Config.ReplayDelaySec,
                        timeScale);
                }
            }

            // One log line per 50 replayed events, so tests can see the stream without flooding.
            int before = _queued / 50;
            _queued += events.Count;
            if (_queued / 50 != before || (before == 0 && _queued > 0 && _queued == events.Count))
            {
                _log.Info($"Spectator replay: {_queued} note event(s) of {_session.Room?.NameOf(playerId)} queued (clock bias {_calibrator.BiasSec * 1000f:+0;-0;0} ms).");
            }
        }

        private void SyncWatchedTarget(int targetId)
        {
            if (_watchedTargetId == targetId)
            {
                return;
            }

            _watchedTargetId = targetId;
            _replay.Clear();
            _calibrator.Reset();
            _log.Info($"Spectator target switched to {_session.Room?.NameOf(targetId)} — cleared note queue and clock bias.");
        }
    }
}
