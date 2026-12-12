#nullable enable
using System;
using System.Collections.Generic;
using XC.Protocol.Models;

namespace XC.Multiplayer.Gameplay
{
    /// <summary>
    /// Time-ordered buffer of incoming watched-player note events for spectator replay.
    /// Holds events until the spectator's local song time reaches <c>NoteTimeSec - TriggerLeadSec</c>
    /// instead of dissolving notes immediately upon packet arrival, and drops stale events older
    /// than <see cref="StaleAgeSec"/>.
    /// </summary>
    internal sealed class NoteReplayQueue
    {
        /// <summary>Apply events this many seconds before <c>NoteTimeSec</c> so the dissolve lines up with the swing.</summary>
        public const float TriggerLeadSec = 0.02f;

        /// <summary>Drop queued events once local song time is more than this far past <c>NoteTimeSec</c>.</summary>
        public const float StaleAgeSec = 0.6f;

        /// <summary>Hard cap on queued events to prevent unbounded growth during unusual packet bursts.</summary>
        public const int MaxQueuedEvents = 256;

        private readonly List<NoteEvent> _pending = new List<NoteEvent>();

        /// <summary>Number of note events currently waiting to be applied.</summary>
        public int Count => _pending.Count;

        /// <summary>Queues a cut/bomb event for time-aligned replay (misses are ignored so notes fly past).</summary>
        public void Enqueue(NoteEvent noteEvent)
        {
            if (noteEvent.Result == NoteResult.Miss)
            {
                return;
            }

            if (_pending.Count >= MaxQueuedEvents)
            {
                _pending.RemoveAt(0);
            }

            _pending.Add(noteEvent);
        }

        /// <summary>
        /// Evaluates queued events against <paramref name="currentSongTimeSec"/>: drops stale events
        /// older than <see cref="StaleAgeSec"/>, and invokes <paramref name="tryApply"/> for each
        /// event whose time has arrived (removing it once applied). Returns the number applied.
        /// </summary>
        public int DrainReady(float currentSongTimeSec, Func<NoteEvent, bool> tryApply)
        {
            int applied = 0;
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                NoteEvent ev = _pending[i];
                if (currentSongTimeSec - ev.NoteTimeSec > StaleAgeSec)
                {
                    _pending.RemoveAt(i);
                    continue;
                }

                if (currentSongTimeSec >= ev.NoteTimeSec - TriggerLeadSec && tryApply(ev))
                {
                    _pending.RemoveAt(i);
                    applied++;
                }
            }

            return applied;
        }

        /// <summary>Discards all pending events (e.g. when switching the spectated target).</summary>
        public void Clear() => _pending.Clear();
    }
}
