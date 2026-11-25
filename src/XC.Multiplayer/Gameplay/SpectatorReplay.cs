#nullable enable
using System.Collections.Generic;
using SiraUtil.Logging;
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Session;
using XC.Protocol.Models;

namespace XC.Multiplayer.Gameplay
{
    /// <summary>
    /// Spectating (#3 stage B): applies the watched player's note events to the locally
    /// played map, so the spectator sees which notes they hit.
    /// </summary>
    internal sealed class SpectatorReplay : XcModuleBehaviour<MultiplayerModule>
    {
        private readonly MultiplayerSession _session;
        private readonly INoteReplay _replay;
        private readonly SiraLog _log;
        private int _applied;

        public SpectatorReplay(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, INoteReplay replay, SiraLog log) : base(state)
        {
            _session = session;
            _replay = replay;
            _log = log;
        }

        protected override void OnModuleEnabled()
        {
            if (_session.Round?.IsSpectating == true)
            {
                _session.NoteEventsReceived += OnNoteEvents;
            }
        }

        protected override void OnModuleDisabled() => _session.NoteEventsReceived -= OnNoteEvents;

        private void OnNoteEvents(int playerId, IReadOnlyList<NoteEvent> events)
        {
            if (_session.Round?.IsSpectating != true || playerId != _session.Round.SpectateTargetId)
            {
                return;
            }

            foreach (NoteEvent noteEvent in events)
            {
                _replay.Apply(noteEvent);
            }

            // One log line per 50 replayed events, so tests can see the stream without flooding.
            int before = _applied / 50;
            _applied += events.Count;
            if (_applied / 50 != before || before == 0 && _applied > 0 && _applied == events.Count)
            {
                _log.Info($"Spectator replay: {_applied} note event(s) of {_session.Room?.NameOf(playerId)} applied.");
            }
        }
    }
}
