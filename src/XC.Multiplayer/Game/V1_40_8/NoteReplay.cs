#nullable enable
using System;
using System.Collections.Generic;
using XC.Multiplayer.Game.Abstractions;
using XC.Protocol.Models;
using Zenject;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>
    /// Spectating: the spectator plays the same map locally (in sync, without own sabers);
    /// when the watched player cut a note, the matching local note dissolves. Misses need
    /// nothing: the note flies past like it did for the player.
    /// </summary>
    /// <remarks>
    /// Notes are matched by map time (± <see cref="TimeToleranceSec"/>), column, row and colour.
    /// Uses BeatmapObjectManager.noteWasSpawnedEvent/noteWasDespawnedEvent and
    /// NoteController.Dissolve(float). Verified: 1.40.8.
    /// </remarks>
    internal sealed class NoteReplay : INoteReplay, IInitializable, IDisposable
    {
        private const float TimeToleranceSec = 0.01f;
        private const float CutDissolveSec = 0.12f;

        private readonly BeatmapObjectManager _objects;
        private readonly List<NoteController> _active = new List<NoteController>();

        public NoteReplay(BeatmapObjectManager objects) => _objects = objects;

        /// <summary>Notes removed so far (logs/tests).</summary>
        public int Applied { get; private set; }

        public void Initialize()
        {
            _objects.noteWasSpawnedEvent += OnSpawned;
            _objects.noteWasDespawnedEvent += OnDespawned;
        }

        public void Dispose()
        {
            _objects.noteWasSpawnedEvent -= OnSpawned;
            _objects.noteWasDespawnedEvent -= OnDespawned;
        }

        public void Apply(NoteEvent noteEvent)
        {
            if (noteEvent.Result == NoteResult.Miss)
            {
                return;
            }

            NoteController? note = _active.Find(n => n != null && Matches(n.noteData, noteEvent));
            if (note != null)
            {
                _active.Remove(note);
                note.Dissolve(CutDissolveSec);
                Applied++;
            }
        }

        private static bool Matches(NoteData data, NoteEvent e)
        {
            NoteEvent local = NoteEventSource.Describe(data, e.Result);
            return Math.Abs(local.NoteTimeSec - e.NoteTimeSec) <= TimeToleranceSec
                && local.LineIndex == e.LineIndex && local.LineLayer == e.LineLayer && local.Color == e.Color;
        }

        private void OnSpawned(NoteController note) => _active.Add(note);

        private void OnDespawned(NoteController note) => _active.Remove(note);
    }
}
