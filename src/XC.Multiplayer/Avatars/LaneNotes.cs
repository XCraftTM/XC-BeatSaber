#nullable enable
using System.Collections.Generic;
using UnityEngine;
using XC.Multiplayer.Game.Abstractions;
using XC.Protocol.Models;

namespace XC.Multiplayer.Avatars
{
    /// <summary>
    /// The level of a remote player on their lane, like the lanes of the vanilla multiplayer:
    /// the map is played locally (same level and difficulty) a little behind real time with the
    /// game's own note models and the walls, and the player's note events decide what happens
    /// at the end of the lane: good cuts vanish, bad cuts and misses turn red and fly past.
    /// </summary>
    internal sealed class LaneNotes
    {
        // Real playfield measures: 4 lines of 0.6 m (the lane is 2.4 m wide), 3 layers.
        private const float LineSpacingMetres = 0.6f;
        private const float LayerSpacingMetres = 0.55f;
        private const float BottomMetres = 0.5f;

        // Visual flight: speed (m/s), where notes reach the player and where they appear/leave.
        private const float SpeedMetresPerSec = 10f;
        private const float HitZMetres = 0.9f;
        private const float FarZMetres = 16f;
        private const float PastZMetres = -1.5f;

        private const float FallbackSizeMetres = 0.4f;
        private const float VanishSec = 0.12f;

        // No event this long after the note's time: treat it as unknown and hide it.
        private const float UnknownAfterSec = 0.5f;
        private const float TimeMatchSec = 0.05f;

        // Glow knobs (the game's bloom uses alpha).
        private const float FallbackGlow = 0.5f;
        private const float WallGlow = 0.15f;
        private static readonly Color MistakeColor = new Color(1f, 0.1f, 0.1f, 0.8f);
        private static readonly Color FallbackBombColor = new Color(0.25f, 0.25f, 0.28f, 0.1f);

        private const int MaxResultsKept = 512;
        private const int TrimmedResultsCount = 256;
        private const float BackwardSeekThresholdSec = 0.05f;

        private readonly Transform _root;
        private readonly Material _material;
        private readonly ILaneNoteSource _source;
        private readonly Dictionary<int, Shown> _shown = new Dictionary<int, Shown>();
        private readonly Dictionary<int, ShownWall> _walls = new Dictionary<int, ShownWall>();
        private readonly Dictionary<LaneNoteKind, Stack<Shown>> _pool = new Dictionary<LaneNoteKind, Stack<Shown>>();
        private readonly Stack<ShownWall> _wallPool = new Stack<ShownWall>();
        private readonly List<NoteEvent> _results = new List<NoteEvent>();
        private readonly List<Material> _ownedMaterials = new List<Material>();
        private Material? _wallMaterial;
        private int _first;
        private int _firstWall;
        private float _lastTime = float.NegativeInfinity;

        public LaneNotes(Transform lane, Material material, ILaneNoteSource source)
        {
            _root = new GameObject("XC.LaneNotes").transform;
            _root.SetParent(lane, false);
            _material = material;
            _source = source;
        }

        /// <summary>True once at least one note is drawn with the game's note model.</summary>
        public bool UsesGameModels { get; private set; }

        /// <summary>Remembers what the player did with a note (from their note events).</summary>
        public void Add(IReadOnlyList<NoteEvent> events)
        {
            _results.AddRange(events);
            if (_results.Count > MaxResultsKept)
            {
                _results.RemoveRange(0, _results.Count - TrimmedResultsCount);
            }
        }

        public void SetVisible(bool visible) => _root.gameObject.SetActive(visible);

        /// <summary>Places notes and walls for song time <paramref name="time"/>.</summary>
        public void Update(float time)
        {
            if (time + BackwardSeekThresholdSec < _lastTime)
            {
                // Rewind cursors after a backward audio resync so skipped notes/walls reappear.
                _first = 0;
                _firstWall = 0;
            }

            _lastTime = time;
            UpdateNotes(_source.Notes, time);
            UpdateWalls(_source.Walls, time);
        }

        public void Destroy()
        {
            if (_wallMaterial != null)
            {
                Object.Destroy(_wallMaterial);
                _wallMaterial = null;
            }

            for (int i = 0; i < _ownedMaterials.Count; i++)
            {
                if (_ownedMaterials[i] != null)
                {
                    Object.Destroy(_ownedMaterials[i]);
                }
            }

            _ownedMaterials.Clear();
            if (_root != null)
            {
                Object.Destroy(_root.gameObject);
            }
        }

        private void UpdateNotes(IReadOnlyList<LaneNote> notes, float time)
        {
            float lookAhead = (FarZMetres - HitZMetres) / SpeedMetresPerSec;
            float lookBack = (HitZMetres - PastZMetres) / SpeedMetresPerSec;
            while (_first < notes.Count && notes[_first].Note.NoteTimeSec < time - lookBack)
            {
                Hide(_first++);
            }

            for (int i = _first; i < notes.Count && notes[i].Note.NoteTimeSec <= time + lookAhead; i++)
            {
                LaneNote lane = notes[i];
                float until = lane.Note.NoteTimeSec - time;   // > 0: still coming
                NoteResult? result = until <= 0f ? ResultOf(lane.Note) : null;
                if (until <= 0f && (result == NoteResult.GoodCut ? -until > VanishSec : result == null && -until > UnknownAfterSec))
                {
                    Hide(i);
                    continue;
                }

                if (!_shown.TryGetValue(i, out Shown? shown))
                {
                    shown = Take(lane.Kind);
                    _shown[i] = shown;
                    shown.Transform.localRotation = Quaternion.Euler(0f, 0f, lane.Kind == LaneNoteKind.Bomb ? 0f : lane.RotationDeg);
                    shown.SetColor(lane.Kind == LaneNoteKind.Bomb ? (Color?)null : _source.ColorFor(lane.Note.Color));
                    shown.Scale = 1f;
                }

                shown.Transform.localPosition = new Vector3(
                    (Mathf.Clamp(lane.Note.LineIndex, 0, 3) - 1.5f) * LineSpacingMetres,
                    BottomMetres + Mathf.Clamp(lane.Note.LineLayer, 0, 2) * LayerSpacingMetres,
                    HitZMetres + until * SpeedMetresPerSec);
                if (result == NoteResult.GoodCut)
                {
                    shown.Scale = Mathf.Clamp01(1f + until / VanishSec);
                }
                else if (result != null && !shown.Marked && !(lane.Kind == LaneNoteKind.Bomb && shown.Visual != null))
                {
                    shown.Marked = true;
                    shown.SetColor(MistakeColor);
                }
            }
        }

        private void UpdateWalls(IReadOnlyList<LaneWall> walls, float time)
        {
            float lookAhead = (FarZMetres - HitZMetres) / SpeedMetresPerSec;
            float lookBack = (HitZMetres - PastZMetres) / SpeedMetresPerSec;
            while (_firstWall < walls.Count && walls[_firstWall].TimeSec + walls[_firstWall].DurationSec < time - lookBack)
            {
                HideWall(_firstWall++);
            }

            for (int i = _firstWall; i < walls.Count && walls[i].TimeSec <= time + lookAhead; i++)
            {
                LaneWall wall = walls[i];
                if (wall.DurationSec <= 0f || wall.Width <= 0 || wall.TimeSec + wall.DurationSec < time - lookBack)
                {
                    HideWall(i);
                    continue;
                }

                if (!_walls.TryGetValue(i, out ShownWall? shownWall))
                {
                    shownWall = TakeWall();
                    _walls[i] = shownWall;
                }

                // Clipped to the visible part of the lane.
                float rawNear = HitZMetres + (wall.TimeSec - time) * SpeedMetresPerSec;
                float near = Mathf.Max(PastZMetres, rawNear);
                float far = Mathf.Min(FarZMetres, HitZMetres + (wall.TimeSec + wall.DurationSec - time) * SpeedMetresPerSec);
                int line = Mathf.Clamp(wall.LineIndex, 0, 3);
                int width = Mathf.Clamp(wall.Width, 1, 4 - line);
                float bottom = wall.LineLayer <= 0 ? 0f : BottomMetres + (Mathf.Clamp(wall.LineLayer, 0, 2) - 0.5f) * LayerSpacingMetres;
                float height = Mathf.Max(0.2f, Mathf.Min(wall.Height, 5) * LayerSpacingMetres);
                float centerX = (line + width / 2f - 2f) * LineSpacingMetres;
                float length = Mathf.Max(0.05f, far - near);

                if (shownWall.Visual != null)
                {
                    // StretchableObstacle origin is (centerX, bottomY, nearZ).
                    shownWall.Transform.localScale = Vector3.one;
                    shownWall.Transform.localPosition = new Vector3(centerX, bottom, near);
                    float clippedFront = Mathf.Max(0f, near - rawNear);
                    shownWall.Visual.SetLayout(width * LineSpacingMetres * 0.98f, height, length, _source.WallColor, clippedFront);
                }
                else
                {
                    shownWall.Transform.localScale = new Vector3(width * LineSpacingMetres - 0.05f, height, length);
                    shownWall.Transform.localPosition = new Vector3(centerX, bottom + height / 2f, (near + far) / 2f);
                }
            }
        }

        private NoteResult? ResultOf(NoteEvent note)
        {
            for (int i = _results.Count - 1; i >= 0; i--)
            {
                NoteEvent r = _results[i];
                if (Mathf.Abs(r.NoteTimeSec - note.NoteTimeSec) < TimeMatchSec && r.LineIndex == note.LineIndex
                    && r.LineLayer == note.LineLayer && r.Color == note.Color)
                {
                    return r.Result;
                }
            }

            return null;
        }

        private Shown Take(LaneNoteKind kind)
        {
            if (_pool.TryGetValue(kind, out Stack<Shown>? pool) && pool.Count > 0)
            {
                Shown pooled = pool.Pop();
                pooled.Transform.gameObject.SetActive(true);
                pooled.Marked = false;
                return pooled;
            }

            ILaneNoteVisual? visual = _source.CreateVisual(kind, _root);
            if (visual != null)
            {
                UsesGameModels = true;
                return new Shown(kind, visual, null);
            }

            // The level has not shown such a note yet (or no model): a simple cube.
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Note";
            Object.Destroy(cube.GetComponent<Collider>());
            cube.transform.SetParent(_root, false);
            Renderer renderer = cube.GetComponent<Renderer>();
            var cubeMaterial = new Material(_material);
            _ownedMaterials.Add(cubeMaterial);
            renderer.sharedMaterial = cubeMaterial;
            return new Shown(kind, null, cubeMaterial, cube.transform);
        }

        private void Hide(int index)
        {
            if (_shown.TryGetValue(index, out Shown? shown))
            {
                _shown.Remove(index);
                shown.Transform.gameObject.SetActive(false);
                if (!_pool.TryGetValue(shown.Kind, out Stack<Shown>? pool))
                {
                    pool = new Stack<Shown>();
                    _pool[shown.Kind] = pool;
                }

                // Cubes are dropped once the game's models are there.
                if (shown.Visual != null || !UsesGameModels)
                {
                    pool.Push(shown);
                }
                else
                {
                    if (shown.CubeMaterial != null)
                    {
                        _ownedMaterials.Remove(shown.CubeMaterial);
                        Object.Destroy(shown.CubeMaterial);
                    }

                    Object.Destroy(shown.Transform.gameObject);
                }
            }
        }

        private ShownWall TakeWall()
        {
            while (_wallPool.Count > 0)
            {
                ShownWall pooled = _wallPool.Pop();
                // Upgrade fallback cubes once Beat Saber's own StretchableObstacle template is ready.
                if (pooled.Visual == null && _source.HasWallTemplate)
                {
                    Object.Destroy(pooled.Transform.gameObject);
                    continue;
                }

                pooled.Transform.gameObject.SetActive(true);
                return pooled;
            }

            ILaneWallVisual? visual = _source.CreateWallVisual(_root);
            if (visual != null)
            {
                return new ShownWall(visual, visual.Transform);
            }

            if (_wallMaterial == null)
            {
                Color color = _source.WallColor;
                _wallMaterial = new Material(_material) { color = new Color(color.r, color.g, color.b, WallGlow) };
            }

            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "Wall";
            Object.Destroy(box.GetComponent<Collider>());
            box.transform.SetParent(_root, false);
            box.GetComponent<Renderer>().sharedMaterial = _wallMaterial;
            return new ShownWall(null, box.transform);
        }

        private void HideWall(int index)
        {
            if (_walls.TryGetValue(index, out ShownWall? wall))
            {
                _walls.Remove(index);
                wall.Transform.gameObject.SetActive(false);
                if (wall.Visual != null || !_source.HasWallTemplate)
                {
                    _wallPool.Push(wall);
                }
                else
                {
                    Object.Destroy(wall.Transform.gameObject);
                }
            }
        }

        private sealed class ShownWall
        {
            public ShownWall(ILaneWallVisual? visual, Transform transform)
            {
                Visual = visual;
                Transform = transform;
            }

            public ILaneWallVisual? Visual { get; }

            public Transform Transform { get; }
        }

        /// <summary>A shown note: the game's model, or a cube as fallback.</summary>
        private sealed class Shown
        {
            public Shown(LaneNoteKind kind, ILaneNoteVisual? visual, Material? cubeMaterial, Transform? fallbackTransform = null)
            {
                Kind = kind;
                Visual = visual;
                CubeMaterial = cubeMaterial;
                Transform = visual?.Transform ?? fallbackTransform!;
            }

            public LaneNoteKind Kind { get; }

            public ILaneNoteVisual? Visual { get; }

            public Material? CubeMaterial { get; }

            public Transform Transform { get; }

            /// <summary>True once coloured as a mistake.</summary>
            public bool Marked { get; set; }

            public float Scale
            {
                set => Transform.localScale = Vector3.one * (Visual != null ? value : value * FallbackSizeMetres);
            }

            /// <summary>Note colour; null = the model's own (bombs).</summary>
            public void SetColor(Color? color)
            {
                if (Visual != null)
                {
                    if (color != null)
                    {
                        Visual.SetColor(color.Value);
                    }
                }
                else if (CubeMaterial != null)
                {
                    Color c = color ?? FallbackBombColor;
                    CubeMaterial.color = color == null ? c : new Color(c.r, c.g, c.b, FallbackGlow);
                }
            }
        }
    }
}
