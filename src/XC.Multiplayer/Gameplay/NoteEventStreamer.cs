#nullable enable
using System.Collections.Generic;
using UnityEngine;
using XC.Core.Api;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Session;
using XC.Protocol.Models;
using XC.Protocol.Packets.Gameplay;
using Zenject;

namespace XC.Multiplayer.Gameplay
{
    /// <summary>
    /// Multiplayer level: sends the local note events in batches (live replay for spectators,
    /// note pulses on the lanes of the others). Spectators send nothing.
    /// </summary>
    internal sealed class NoteEventStreamer : XcModuleBehaviour<MultiplayerModule>, ITickable
    {
        private const float SendIntervalSec = 0.035f;

        private readonly MultiplayerSession _session;
        private readonly INoteEventSource _source;
        private readonly List<NoteEvent> _pending = new List<NoteEvent>();
        private float _nextSend;
        private bool _active;

        public NoteEventStreamer(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, INoteEventSource source) : base(state)
        {
            _session = session;
            _source = source;
        }

        /// <summary>Events sent in this level (logs/tests).</summary>
        public int Sent { get; private set; }

        public void Tick()
        {
            if (!_active || _pending.Count == 0 || Time.unscaledTime < _nextSend)
            {
                return;
            }

            _nextSend = Time.unscaledTime + SendIntervalSec;
            Flush();
        }

        protected override void OnModuleEnabled()
        {
            _active = _session.Round != null && !_session.Round.IsSpectating;
            if (_active)
            {
                _source.NoteHappened += OnNote;
            }
        }

        protected override void OnModuleDisabled()
        {
            _source.NoteHappened -= OnNote;
            if (_active)
            {
                Flush();
            }

            _pending.Clear();
            _active = false;
        }

        private void Flush()
        {
            while (_pending.Count > 0)
            {
                int count = System.Math.Min(_pending.Count, NoteEventsPacket.MaxEvents);
                _session.SendNoteEvents(_pending.GetRange(0, count));
                _pending.RemoveRange(0, count);
                Sent += count;
            }
        }

        private void OnNote(NoteEvent noteEvent) => _pending.Add(noteEvent);
    }
}
