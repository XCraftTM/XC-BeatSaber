#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using IPA.Utilities;
using UnityEngine;
using XC.Multiplayer.Game.Abstractions;
using XC.Protocol.Models;
using Zenject;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>
    /// The running level for the other players' lanes: notes, bombs and walls
    /// (IReadonlyBeatmapData), the song time (AudioTimeSyncController.songTime), the colours
    /// (ColorManager) and copies of the game's own note models.
    /// </summary>
    /// <remarks>
    /// The vanilla multiplayer has dedicated low-detail note prefabs for other players
    /// (MultiplayerConnectedPlayerInstaller), but they live in the multiplayer scene, which
    /// is not loaded for XC rounds. So the note models are copied from the first note the
    /// local level spawns (BeatmapObjectManager.noteDidStartJumpEvent): every MeshRenderer of
    /// NoteController.noteTransform with its mesh, materials and property block; arrow and
    /// circle renderers come from ColorNoteVisuals._arrowMeshRenderers/_circleMeshRenderers.
    /// Verified: 1.40.8 (docs/game-hooks.md H6c).
    /// </remarks>
    internal sealed class LaneNoteSource : ILaneNoteSource, IInitializable, IDisposable
    {
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int CutoutId = Shader.PropertyToID("_Cutout");
        private const string GlyphPrefix = "Glyph:";

        private readonly IReadonlyBeatmapData _beatmap;
        private readonly AudioTimeSyncController _audio;
        private readonly ColorManager _colors;
        private readonly BeatmapObjectManager _objects;
        private readonly Dictionary<LaneNoteKind, GameObject> _templates = new Dictionary<LaneNoteKind, GameObject>();
        private List<LaneNote>? _notes;
        private List<LaneWall>? _walls;
        private GameObject? _templateRoot;

        public LaneNoteSource(IReadonlyBeatmapData beatmap, AudioTimeSyncController audio, ColorManager colors, BeatmapObjectManager objects)
        {
            _beatmap = beatmap;
            _audio = audio;
            _colors = colors;
            _objects = objects;
        }

        public IReadOnlyList<LaneNote> Notes => _notes ??= _beatmap.GetBeatmapDataItems<NoteData>(0)
            .Where(n => n.gameplayType != NoteData.GameplayType.BurstSliderElement)
            .Select(n => new LaneNote(
                NoteEventSource.Describe(n, NoteResult.GoodCut),
                n.cutDirection.RotationAngle() + n.cutDirectionAngleOffset,
                n.gameplayType == NoteData.GameplayType.Bomb ? LaneNoteKind.Bomb
                    : n.cutDirection == NoteCutDirection.Any || n.cutDirection == NoteCutDirection.None ? LaneNoteKind.Dot : LaneNoteKind.Arrow))
            .OrderBy(n => n.Note.NoteTimeSec)
            .ToList();

        public IReadOnlyList<LaneWall> Walls => _walls ??= _beatmap.GetBeatmapDataItems<ObstacleData>(0)
            .Select(o => new LaneWall(o.time, o.duration, o.lineIndex, o.width, (int)o.lineLayer, o.height))
            .OrderBy(w => w.TimeSec)
            .ToList();

        public float SongTime => _audio.songTime;

        public Color WallColor => _colors.obstaclesColor;

        public Color ColorFor(byte color) => _colors.ColorForType(color == 0 ? ColorType.ColorA : ColorType.ColorB);

        public void Initialize() => _objects.noteDidStartJumpEvent += OnNoteStartedJump;

        public void Dispose()
        {
            _objects.noteDidStartJumpEvent -= OnNoteStartedJump;
            if (_templateRoot != null)
            {
                UnityEngine.Object.Destroy(_templateRoot);
            }
        }

        public ILaneNoteVisual? CreateVisual(LaneNoteKind kind, Transform parent)
        {
            if (!_templates.TryGetValue(kind, out GameObject? template))
            {
                return null;
            }

            GameObject copy = UnityEngine.Object.Instantiate(template, parent, false);
            copy.SetActive(true);
            return new Visual(copy);
        }

        private void OnNoteStartedJump(NoteController note)
        {
            NoteData data = note.noteData;
            LaneNoteKind? kind = data.gameplayType switch
            {
                NoteData.GameplayType.Bomb => LaneNoteKind.Bomb,
                NoteData.GameplayType.Normal => data.cutDirection == NoteCutDirection.Any ? LaneNoteKind.Dot : LaneNoteKind.Arrow,
                _ => null,
            };
            if (kind == null || _templates.ContainsKey(kind.Value))
            {
                return;
            }

            try
            {
                _templates[kind.Value] = Copy(note, kind.Value);
                if (kind == LaneNoteKind.Arrow && !_templates.ContainsKey(LaneNoteKind.Dot))
                {
                    _templates[LaneNoteKind.Dot] = Copy(note, LaneNoteKind.Dot);   // same model, circle instead of arrow
                }
                else if (kind == LaneNoteKind.Dot && !_templates.ContainsKey(LaneNoteKind.Arrow))
                {
                    _templates[LaneNoteKind.Arrow] = Copy(note, LaneNoteKind.Arrow);
                }
            }
            catch (Exception)
            {
                // The lanes fall back to simple cubes for this kind.
            }

            if (_templates.Count == 3)
            {
                _objects.noteDidStartJumpEvent -= OnNoteStartedJump;
            }
        }

        /// <summary>Mesh-only copy of the note model, relative to its note transform (unrotated, unscaled).</summary>
        private GameObject Copy(NoteController note, LaneNoteKind kind)
        {
            _templateRoot ??= new GameObject("XC.LaneNoteTemplates");
            _templateRoot.SetActive(false);
            var root = new GameObject("XC.LaneNote." + kind);
            root.transform.SetParent(_templateRoot.transform, false);

            Transform reference = note.noteTransform;
            Matrix4x4 toReference = Matrix4x4.TRS(reference.position, reference.rotation, Vector3.one).inverse;
            float scale = reference.lossyScale.x > 0f ? reference.lossyScale.x : 1f;
            var visuals = note.GetComponentInChildren<ColorNoteVisuals>(true);
            HashSet<MeshRenderer> arrows = visuals != null ? new HashSet<MeshRenderer>(FieldAccessor<ColorNoteVisuals, MeshRenderer[]>.Get(visuals, "_arrowMeshRenderers")) : new HashSet<MeshRenderer>();
            HashSet<MeshRenderer> circles = visuals != null ? new HashSet<MeshRenderer>(FieldAccessor<ColorNoteVisuals, MeshRenderer[]>.Get(visuals, "_circleMeshRenderers")) : new HashSet<MeshRenderer>();

            foreach (MeshRenderer renderer in reference.GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshFilter? filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null)
                {
                    continue;
                }

                bool show = kind == LaneNoteKind.Bomb || (arrows.Contains(renderer) ? kind == LaneNoteKind.Arrow : !circles.Contains(renderer) || kind == LaneNoteKind.Dot);
                if (!show || (!renderer.enabled && !arrows.Contains(renderer) && !circles.Contains(renderer)))
                {
                    continue;
                }

                Matrix4x4 local = toReference * renderer.transform.localToWorldMatrix;
                // Arrow/circle keep their own (white) colour; the body takes the note colour.
                var part = new GameObject((arrows.Contains(renderer) || circles.Contains(renderer) ? GlyphPrefix : string.Empty) + renderer.name);
                part.transform.SetParent(root.transform, false);
                part.transform.localPosition = (Vector3)local.GetColumn(3) / scale;
                part.transform.localRotation = local.rotation;
                part.transform.localScale = local.lossyScale / scale;
                part.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                MeshRenderer copy = part.AddComponent<MeshRenderer>();
                copy.sharedMaterials = renderer.sharedMaterials;
                copy.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                if (block.HasFloat(CutoutId))
                {
                    block.SetFloat(CutoutId, 0f);   // not dissolved
                }

                copy.SetPropertyBlock(block);
            }

            return root;
        }

        private sealed class Visual : ILaneNoteVisual
        {
            private readonly MeshRenderer[] _renderers;
            private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();

            public Visual(GameObject root)
            {
                Transform = root.transform;
                _renderers = root.GetComponentsInChildren<MeshRenderer>(true).Where(r => !r.name.StartsWith(GlyphPrefix, StringComparison.Ordinal)).ToArray();
            }

            public Transform Transform { get; }

            public void SetColor(Color color)
            {
                foreach (MeshRenderer renderer in _renderers)
                {
                    renderer.GetPropertyBlock(_block);
                    float alpha = _block.HasColor(ColorId) ? _block.GetColor(ColorId).a : 1f;
                    _block.SetColor(ColorId, new Color(color.r, color.g, color.b, alpha));
                    renderer.SetPropertyBlock(_block);
                }
            }
        }
    }
}
