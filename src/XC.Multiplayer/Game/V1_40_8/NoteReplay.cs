#nullable enable
using System;
using System.Collections.Generic;
using XC.Multiplayer.Game.Abstractions;
using XC.Multiplayer.Gameplay;
using XC.Multiplayer.Session;
using XC.Protocol.Models;
using Zenject;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>
    /// Spectating: the spectator plays the same map locally (in sync, without own sabers);
    /// incoming note cuts are queued and dissolved right when local song time reaches each note.
    /// Misses need nothing: the note flies past like it did for the player.
    /// </summary>
    /// <remarks>
    /// Notes are matched by map time (± <see cref="TimeToleranceSec"/>), column, row and colour.
    /// Uses BeatmapObjectManager.noteWasSpawnedEvent/noteWasDespawnedEvent and
    /// NoteController.Dissolve(float). Verified: 1.40.8.
    /// </remarks>
    internal sealed class NoteReplay : INoteReplay, IInitializable, IDisposable
    {
        private const float TimeToleranceSec = 0.015f;
        private const float CutDissolveSec = 0.12f;

        private readonly BeatmapObjectManager _objects;
        private readonly MultiplayerSession? _session;
        private readonly List<NoteController> _active = new List<NoteController>();
        private readonly HashSet<(int TimeMs, byte Line, byte Layer, byte Color)> _spawnedKeys = new HashSet<(int TimeMs, byte Line, byte Layer, byte Color)>();
        private readonly NoteReplayQueue _queue = new NoteReplayQueue();

        public NoteReplay(BeatmapObjectManager objects, [InjectOptional] MultiplayerSession? session = null)
        {
            _objects = objects;
            _session = session;
        }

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
            _queue.Clear();
            _active.Clear();
            _spawnedKeys.Clear();
        }

        public void Enqueue(NoteEvent noteEvent) => _queue.Enqueue(noteEvent);

        public void Tick(float currentSongTimeSec)
        {
            Applied += _queue.DrainReady(currentSongTimeSec, TryDissolveMatchingNote);
        }

        public void Clear() => _queue.Clear();

        private bool TryDissolveMatchingNote(NoteEvent noteEvent)
        {
            bool matched = false;
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                NoteController? note = _active[i];
                if (note == null)
                {
                    _active.RemoveAt(i);
                    continue;
                }

                if (Matches(note.noteData, noteEvent))
                {
                    _active.RemoveAt(i);
                    note.Dissolve(CutDissolveSec);
                    matched = true;
                }
            }

            return matched;
        }

        private static bool Matches(NoteData data, NoteEvent e)
        {
            NoteEvent local = NoteEventSource.Describe(data, e.Result);
            return Math.Abs(local.NoteTimeSec - e.NoteTimeSec) <= TimeToleranceSec
                && local.LineIndex == e.LineIndex && local.LineLayer == e.LineLayer && local.Color == e.Color;
        }

        private static (int TimeMs, byte Line, byte Layer, byte Color) NoteKey(NoteData data)
        {
            NoteEvent described = NoteEventSource.Describe(data, NoteResult.GoodCut);
            return ((int)Math.Round(described.NoteTimeSec * 1000f), described.LineIndex, described.LineLayer, described.Color);
        }

        private void OnSpawned(NoteController note)
        {
            if (note == null)
            {
                return;
            }

            // BeatmapCallbacksController rewinds and re-emits already-spawned notes after a
            // backwards Resync()/SeekTo(); immediately dissolve duplicates in multiplayer rounds.
            if (_session?.Round != null && note.noteData != null)
            {
                (int TimeMs, byte Line, byte Layer, byte Color) key = NoteKey(note.noteData);
                if (!_spawnedKeys.Add(key))
                {
                    note.Hide(true);
                    note.Dissolve(0f);
                    return;
                }
            }

            _active.Add(note);
        }

        private void OnDespawned(NoteController note) => _active.Remove(note);
    }
}
