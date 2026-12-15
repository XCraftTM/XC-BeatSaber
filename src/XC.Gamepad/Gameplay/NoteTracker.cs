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
        private const float SimultaneousClusterWindowSeconds = 0.018f;
        private const float FollowNoteWindowSeconds = 0.11f;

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
        /// Collects all earliest upcoming simultaneous uncut notes for <paramref name="color"/>
        /// (within <c>18 ms</c> of the earliest note: vertical stacks, towers, windows, doubles)
        /// into <paramref name="clusterOut"/>, and also returns the immediate next follow-up note
        /// (within <c>110 ms</c>) for chain / inline-slider flow.
        /// </summary>
        public float GetNextNoteCluster(
            ColorType color,
            float songTime,
            List<NoteController> clusterOut,
            out NoteController? followNote)
        {
            clusterOut.Clear();
            followNote = null;

            List<NoteController> list = color == ColorType.ColorA ? _leftNotes : _rightNotes;
            float earliestTime = float.MaxValue;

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

                if (dt <= LookaheadSeconds && note.noteTime < earliestTime)
                {
                    earliestTime = note.noteTime;
                }
            }

            if (earliestTime == float.MaxValue)
            {
                return float.PositiveInfinity;
            }

            float clusterCutoff = earliestTime + SimultaneousClusterWindowSeconds;
            float followCutoff = earliestTime + FollowNoteWindowSeconds;
            float bestFollowTime = float.MaxValue;

            for (int i = 0; i < list.Count; i++)
            {
                NoteController note = list[i];
                if (note == null || note.dissolving || !note.gameObject.activeInHierarchy)
                {
                    continue;
                }

                float t = note.noteTime;
                if (t <= clusterCutoff)
                {
                    clusterOut.Add(note);
                }
                else if (t <= followCutoff && t < bestFollowTime)
                {
                    bestFollowTime = t;
                    followNote = note;
                }
            }

            return earliestTime - songTime;
        }

        /// <summary>Returns the beat time of the most recently cut note for <paramref name="color"/>.</summary>
        public float GetLastCutNoteTime(ColorType color) =>
            color == ColorType.ColorA ? _lastLeftCutTime : _lastRightCutTime;

        /// <summary>
        /// Evaluates imminent bombs around <paramref name="localTarget"/> and returns both an XY evasion
        /// vector and a Z retraction factor (<c>0..1</c>) to pull the 1m blade clear of approaching bombs.
        /// </summary>
        public (Vector2 OffsetXY, float RetractZ) ComputeBombAvoidance(Vector3 localTarget, float songTime, bool preferLeft)
        {
            const float BombRadius = 0.72f;
            const float BombLookaheadSec = 0.55f;

            Vector2 avoid = Vector2.zero;
            float maxRetract = 0f;

            for (int i = _bombs.Count - 1; i >= 0; i--)
            {
                NoteController bomb = _bombs[i];
                if (bomb == null || bomb.dissolving || !bomb.gameObject.activeInHierarchy)
                {
                    _bombs.RemoveAt(i);
                    continue;
                }

                float dt = bomb.noteTime - songTime;
                if (dt < -0.10f)
                {
                    _bombs.RemoveAt(i);
                    continue;
                }

                if (dt > BombLookaheadSec)
                {
                    continue;
                }

                Vector3 bombPos = bomb.inverseWorldRotation * bomb.noteTransform.position;
                Vector2 delta = new Vector2(localTarget.x - bombPos.x, localTarget.y - bombPos.y);
                float dist = delta.magnitude;
                if (dist < BombRadius)
                {
                    // Urgency rises smoothly as the bomb nears the cut plane.
                    float timeWeight = Mathf.Clamp01(1f - Mathf.Max(0f, dt) / BombLookaheadSec);
                    float strength = (BombRadius - dist) * (0.65f + 0.85f * timeWeight);

                    // If dead-on with the bomb, dodge toward the hand's natural outer side & slightly up/down.
                    Vector2 dir = dist > 0.04f
                        ? delta / dist
                        : new Vector2(preferLeft ? -0.85f : 0.85f, localTarget.y > 1.35f ? 0.52f : -0.52f);

                    avoid += dir * strength;
                    float prox = Mathf.Clamp01(1f - dist / BombRadius);
                    maxRetract = Mathf.Max(maxRetract, prox * (0.45f + 0.55f * timeWeight));
                }
            }

            if (avoid.magnitude > 0.95f)
            {
                avoid = avoid.normalized * 0.95f;
            }

            return (avoid, Mathf.Clamp01(maxRetract));
        }

        /// <summary>
        /// Checks imminent opposite-color notes so an idle or nearby saber smoothly steps out of the
        /// other color's path (preventing wrong-color bad cuts and saber tangling).
        /// </summary>
        public (Vector2 OffsetXY, float RetractZ) ComputeWrongColorAvoidance(
            ColorType myColor,
            Vector3 localTarget,
            float songTime,
            bool preferLeft)
        {
            const float ClearRadius = 0.62f;
            const float LookaheadSec = 0.48f;

            List<NoteController> otherList = myColor == ColorType.ColorA ? _rightNotes : _leftNotes;
            Vector2 avoid = Vector2.zero;
            float maxRetract = 0f;

            for (int i = otherList.Count - 1; i >= 0; i--)
            {
                NoteController note = otherList[i];
                if (note == null || note.dissolving || !note.gameObject.activeInHierarchy)
                {
                    otherList.RemoveAt(i);
                    continue;
                }

                float dt = note.noteTime - songTime;
                if (dt < -0.08f)
                {
                    otherList.RemoveAt(i);
                    continue;
                }

                if (dt > LookaheadSec)
                {
                    continue;
                }

                Vector3 notePos = note.inverseWorldRotation * note.noteTransform.position;
                Vector2 delta = new Vector2(localTarget.x - notePos.x, localTarget.y - notePos.y);
                float dist = delta.magnitude;
                if (dist < ClearRadius)
                {
                    float timeWeight = Mathf.Clamp01(1f - Mathf.Max(0f, dt) / LookaheadSec);
                    float strength = (ClearRadius - dist) * (0.60f + 0.70f * timeWeight);
                    // Prefer moving outward toward this saber's own side so Red doesn't block Blue and vice versa.
                    Vector2 dir = dist > 0.08f
                        ? (delta / dist + new Vector2(preferLeft ? -0.55f : 0.55f, 0f)).normalized
                        : new Vector2(preferLeft ? -1f : 1f, 0f);

                    avoid += dir * strength;
                    float prox = Mathf.Clamp01(1f - dist / ClearRadius);
                    maxRetract = Mathf.Max(maxRetract, prox * (0.35f + 0.55f * timeWeight));
                }
            }

            if (avoid.magnitude > 0.85f)
            {
                avoid = avoid.normalized * 0.85f;
            }

            return (avoid, Mathf.Clamp01(maxRetract));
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
