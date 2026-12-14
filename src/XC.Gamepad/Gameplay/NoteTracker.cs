#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;

namespace XC.Gamepad.Gameplay
{
    /// <summary>
    /// Tracks live spawned notes and bombs via <see cref="BeatmapObjectManager"/> events
    /// so <see cref="GamepadGameplayController"/> can smoothly aim sabers toward upcoming notes per color.
    /// </summary>
    internal sealed class NoteTracker : IDisposable
    {
        private const float PastToleranceSeconds = 0.06f;
        private const float LookaheadSeconds = 2.5f;

        private readonly BeatmapObjectManager _objectManager;
        private readonly List<NoteController> _leftNotes = new List<NoteController>(16);
        private readonly List<NoteController> _rightNotes = new List<NoteController>(16);
        private readonly List<NoteController> _bombs = new List<NoteController>(8);

        private float _lastLeftCutTime = float.NegativeInfinity;
        private float _lastRightCutTime = float.NegativeInfinity;

        public NoteTracker(BeatmapObjectManager objectManager)
        {
            _objectManager = objectManager;
            _objectManager.noteWasSpawnedEvent += OnNoteSpawned;
            _objectManager.noteWasDespawnedEvent += OnNoteRemoved;
            _objectManager.noteWasMissedEvent += OnNoteRemoved;
            _objectManager.noteWasCutEvent += OnNoteCut;
        }

        /// <summary>
        /// Finds the earliest upcoming uncut note for <paramref name="color"/> within the approach window.
        /// </summary>
        public NoteController? GetNextNote(ColorType color, float songTime)
        {
            List<NoteController> list = color == ColorType.ColorA ? _leftNotes : _rightNotes;
            NoteController? best = null;
            float bestTime = float.MaxValue;

            for (int i = list.Count - 1; i >= 0; i--)
            {
                NoteController note = list[i];
                if (note == null || note.dissolving || !note.gameObject.activeInHierarchy)
                {
                    list.RemoveAt(i);
                    continue;
                }

                float dt = note.noteTime - songTime;
                if (dt < -PastToleranceSeconds)
                {
                    list.RemoveAt(i);
                    continue;
                }

                if (dt <= LookaheadSeconds && note.noteTime < bestTime)
                {
                    bestTime = note.noteTime;
                    best = note;
                }
            }

            return best;
        }

        /// <summary>Returns the beat time of the most recently cut note for <paramref name="color"/>.</summary>
        public float GetLastCutNoteTime(ColorType color) =>
            color == ColorType.ColorA ? _lastLeftCutTime : _lastRightCutTime;

        /// <summary>
        /// Checks whether any active bomb is dangerously close to <paramref name="localTarget"/> right now
        /// and returns a gentle repulsion offset in XY if so.
        /// </summary>
        public Vector2 ComputeBombAvoidance(Vector3 localTarget, float songTime)
        {
            Vector2 avoid = Vector2.zero;
            for (int i = _bombs.Count - 1; i >= 0; i--)
            {
                NoteController bomb = _bombs[i];
                if (bomb == null || bomb.dissolving || !bomb.gameObject.activeInHierarchy)
                {
                    _bombs.RemoveAt(i);
                    continue;
                }

                float dt = bomb.noteTime - songTime;
                if (dt < -0.05f)
                {
                    _bombs.RemoveAt(i);
                    continue;
                }

                if (dt > 0.25f)
                {
                    continue;
                }

                Vector3 bombPos = bomb.inverseWorldRotation * bomb.noteTransform.position;
                Vector2 delta = new Vector2(localTarget.x - bombPos.x, localTarget.y - bombPos.y);
                float dist = delta.magnitude;
                if (dist < 0.42f)
                {
                    Vector2 dir = dist > 0.01f ? delta / dist : Vector2.up;
                    avoid += dir * (0.42f - dist);
                }
            }

            return avoid;
        }

        public void Dispose()
        {
            _objectManager.noteWasSpawnedEvent -= OnNoteSpawned;
            _objectManager.noteWasDespawnedEvent -= OnNoteRemoved;
            _objectManager.noteWasMissedEvent -= OnNoteRemoved;
            _objectManager.noteWasCutEvent -= OnNoteCut;
            _leftNotes.Clear();
            _rightNotes.Clear();
            _bombs.Clear();
        }

        private void OnNoteSpawned(NoteController note)
        {
            if (note == null || note.noteData == null)
            {
                return;
            }

            if (note.noteData.gameplayType == NoteData.GameplayType.Bomb)
            {
                _bombs.Add(note);
                return;
            }

            if (note.noteData.colorType == ColorType.ColorA)
            {
                _leftNotes.Add(note);
            }
            else if (note.noteData.colorType == ColorType.ColorB)
            {
                _rightNotes.Add(note);
            }
        }

        private void OnNoteCut(NoteController note, in NoteCutInfo _)
        {
            if (note == null)
            {
                return;
            }

            if (note.noteData != null)
            {
                if (note.noteData.colorType == ColorType.ColorA)
                {
                    _lastLeftCutTime = note.noteTime;
                }
                else if (note.noteData.colorType == ColorType.ColorB)
                {
                    _lastRightCutTime = note.noteTime;
                }
            }

            OnNoteRemoved(note);
        }

        private void OnNoteRemoved(NoteController note)
        {
            _leftNotes.Remove(note);
            _rightNotes.Remove(note);
            _bombs.Remove(note);
        }
    }
}
