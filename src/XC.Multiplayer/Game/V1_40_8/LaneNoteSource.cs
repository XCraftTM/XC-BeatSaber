#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using IPA.Utilities;
using SiraUtil.Logging;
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
        private readonly SiraLog _log;
        private readonly Dictionary<LaneNoteKind, TemplateEntry> _templates = new Dictionary<LaneNoteKind, TemplateEntry>();
        private List<LaneNote>? _notes;
        private List<LaneWall>? _walls;
        private GameObject? _templateRoot;
        private GameObject? _wallTemplate;
        private bool _subscribedObstacle;

        public LaneNoteSource(IReadonlyBeatmapData beatmap, AudioTimeSyncController audio, ColorManager colors, BeatmapObjectManager objects, SiraLog log)
        {
            _beatmap = beatmap;
            _audio = audio;
            _colors = colors;
            _objects = objects;
            _log = log;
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

        public bool HasWallTemplate => _wallTemplate != null;

        public Color ColorFor(byte color) => _colors.ColorForType(color == 0 ? ColorType.ColorA : ColorType.ColorB);

        public void Initialize()
        {
            _objects.noteDidStartJumpEvent += OnNoteStartedJump;
            TryCaptureWallTemplateFromPool();
            if (_wallTemplate == null)
            {
                _objects.obstacleWasSpawnedEvent += OnObstacleSpawned;
                _subscribedObstacle = true;
            }
        }

        public void Dispose()
        {
            _objects.noteDidStartJumpEvent -= OnNoteStartedJump;
            if (_subscribedObstacle)
            {
                _objects.obstacleWasSpawnedEvent -= OnObstacleSpawned;
                _subscribedObstacle = false;
            }

            _wallTemplate = null;
            if (_templateRoot != null)
            {
                UnityEngine.Object.Destroy(_templateRoot);
            }
        }

        public ILaneNoteVisual? CreateVisual(LaneNoteKind kind, Transform parent)
        {
            if (!_templates.TryGetValue(kind, out TemplateEntry? template) || template.Root == null)
            {
                return null;
            }

            GameObject copy = UnityEngine.Object.Instantiate(template.Root, parent, false);
            // Unity does not copy MaterialPropertyBlocks on Instantiate, so re-apply them here.
            MeshRenderer[] renderers = copy.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length && i < template.Blocks.Count; i++)
            {
                renderers[i].SetPropertyBlock(template.Blocks[i]);
            }

            copy.SetActive(true);
            return new Visual(copy, renderers);
        }

        public ILaneWallVisual? CreateWallVisual(Transform parent)
        {
            if (_wallTemplate == null)
            {
                return null;
            }

            GameObject copy = UnityEngine.Object.Instantiate(_wallTemplate, parent, false);
            StretchableObstacle? stretchable = copy.GetComponentInChildren<StretchableObstacle>(true);
            if (stretchable == null)
            {
                UnityEngine.Object.Destroy(copy);
                return null;
            }

            foreach (MeshRenderer renderer in copy.GetComponentsInChildren<MeshRenderer>(true))
            {
                renderer.SetPropertyBlock(null);
                renderer.enabled = true;
            }

            copy.SetActive(true);
            return new WallVisual(copy, stretchable);
        }

        private void TryCaptureWallTemplateFromPool()
        {
            try
            {
                ObstacleController[] all = Resources.FindObjectsOfTypeAll<ObstacleController>();
                ObstacleController? fallback = null;
                foreach (ObstacleController obs in all)
                {
                    if (obs == null || obs.GetType() != typeof(ObstacleController))
                    {
                        continue;
                    }

                    if (!obs.gameObject.scene.IsValid())
                    {
                        continue;
                    }

                    if (fallback == null)
                    {
                        fallback = obs;
                    }

                    // Prefer a pooled scene instance whose ObstacleMaterialSetter.Init already ran.
                    if (CaptureWallTemplate(obs))
                    {
                        return;
                    }
                }

                if (fallback != null)
                {
                    CaptureWallTemplate(fallback);
                }
            }
            catch (Exception ex)
            {
                _log.Warn($"Could not scan pooled obstacle model: {ex.Message}");
            }
        }

        private void OnObstacleSpawned(ObstacleController obstacle)
        {
            if (_wallTemplate != null || obstacle == null)
            {
                return;
            }

            if (CaptureWallTemplate(obstacle) && _subscribedObstacle)
            {
                _objects.obstacleWasSpawnedEvent -= OnObstacleSpawned;
                _subscribedObstacle = false;
            }
        }

        private bool CaptureWallTemplate(ObstacleController obstacle)
        {
            try
            {
                StretchableObstacle? sourceStretchable = FieldAccessor<ObstacleController, StretchableObstacle>.Get(obstacle, "_stretchableObstacle");
                if (sourceStretchable == null)
                {
                    sourceStretchable = obstacle.GetComponentInChildren<StretchableObstacle>(true);
                }

                if (sourceStretchable == null)
                {
                    return false;
                }

                if (_templateRoot == null)
                {
                    _templateRoot = new GameObject("XC.LaneNoteTemplates");
                    _templateRoot.SetActive(false);
                }

                // Instantiating under inactive _templateRoot prevents Awake() on stripped scripts.
                GameObject copy = UnityEngine.Object.Instantiate(sourceStretchable.gameObject, _templateRoot.transform, false);
                copy.name = "XC.LaneWallTemplate";
                copy.transform.localPosition = Vector3.zero;
                copy.transform.localRotation = Quaternion.identity;
                copy.transform.localScale = Vector3.one;

                foreach (Collider col in copy.GetComponentsInChildren<Collider>(true))
                {
                    UnityEngine.Object.DestroyImmediate(col);
                }

                foreach (MonoBehaviour mb in copy.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb == null
                        || mb is StretchableObstacle
                        || mb is ParametricBoxFrameController
                        || mb is ParametricBoxFakeGlowController
                        || mb is MaterialPropertyBlockController)
                    {
                        continue;
                    }

                    UnityEngine.Object.DestroyImmediate(mb);
                }

                StretchableObstacle? clonedStretchable = copy.GetComponentInChildren<StretchableObstacle>(true);
                if (clonedStretchable == null)
                {
                    UnityEngine.Object.DestroyImmediate(copy);
                    return false;
                }

                // Activate visual chains and undo any ObstacleScaleUp (0,0,1) zero-scaling on wrappers.
                Transform? core = FieldAccessor<StretchableObstacle, Transform>.Get(clonedStretchable, "_obstacleCore");
                ParametricBoxFrameController? frame = FieldAccessor<StretchableObstacle, ParametricBoxFrameController>.Get(clonedStretchable, "_obstacleFrame");
                ParametricBoxFakeGlowController? fakeGlow = FieldAccessor<StretchableObstacle, ParametricBoxFakeGlowController>.Get(clonedStretchable, "_obstacleFakeGlow");
                ActivateVisualChain(copy.transform, core);
                ActivateVisualChain(copy.transform, frame != null ? frame.transform : null);
                ActivateVisualChain(copy.transform, fakeGlow != null ? fakeGlow.transform : null);

                foreach (MeshRenderer renderer in copy.GetComponentsInChildren<MeshRenderer>(true))
                {
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.SetPropertyBlock(null);
                    renderer.enabled = true;
                }

                copy.SetActive(false);
                _wallTemplate = copy;
                _log.Debug("Captured Beat Saber StretchableObstacle template for remote player lanes.");
                return true;
            }
            catch (Exception ex)
            {
                _log.Warn($"Could not copy obstacle wall model: {ex.Message}");
                return false;
            }
        }

        private static void ActivateVisualChain(Transform root, Transform? leaf)
        {
            if (leaf == null)
            {
                return;
            }

            leaf.gameObject.SetActive(true);
            for (Transform? cur = leaf.parent; cur != null && cur != root; cur = cur.parent)
            {
                cur.gameObject.SetActive(true);
                cur.localPosition = Vector3.zero;
                cur.localRotation = Quaternion.identity;
                cur.localScale = Vector3.one;
            }
        }

        private void OnNoteStartedJump(NoteController note)
        {
            NoteData data = note.noteData;
            LaneNoteKind? kind = data.gameplayType switch
            {
                NoteData.GameplayType.Bomb => LaneNoteKind.Bomb,
                NoteData.GameplayType.Normal => data.cutDirection == NoteCutDirection.Any || data.cutDirection == NoteCutDirection.None ? LaneNoteKind.Dot : LaneNoteKind.Arrow,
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
            catch (Exception ex)
            {
                // The lanes fall back to simple cubes for this kind.
                _log.Warn($"Could not copy note model ({kind}): {ex.Message}");
            }

            if (_templates.Count == 3)
            {
                _objects.noteDidStartJumpEvent -= OnNoteStartedJump;
            }
        }

        /// <summary>Mesh-only copy of the note model, relative to its note transform (unrotated, unscaled).</summary>
        private TemplateEntry Copy(NoteController note, LaneNoteKind kind)
        {
            if (_templateRoot == null)
            {
                _templateRoot = new GameObject("XC.LaneNoteTemplates");
                _templateRoot.SetActive(false);
            }

            var root = new GameObject("XC.LaneNote." + kind);
            root.transform.SetParent(_templateRoot.transform, false);
            var blocks = new List<MaterialPropertyBlock>();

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
                blocks.Add(block);
            }

            return new TemplateEntry(root, blocks);
        }

        private sealed class TemplateEntry
        {
            public TemplateEntry(GameObject root, List<MaterialPropertyBlock> blocks)
            {
                Root = root;
                Blocks = blocks;
            }

            public GameObject Root { get; }

            public List<MaterialPropertyBlock> Blocks { get; }
        }

        private sealed class Visual : ILaneNoteVisual
        {
            private readonly MeshRenderer[] _renderers;
            private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();

            public Visual(GameObject root, MeshRenderer[] allRenderers)
            {
                Transform = root.transform;
                _renderers = allRenderers.Where(r => !r.name.StartsWith(GlyphPrefix, StringComparison.Ordinal)).ToArray();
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

        private sealed class WallVisual : ILaneWallVisual
        {
            private readonly StretchableObstacle _stretchable;
            private bool _initialized;
            private float _lastWidth;
            private float _lastHeight;
            private float _lastLength;
            private float _lastOffset;

            public WallVisual(GameObject root, StretchableObstacle stretchable)
            {
                Transform = root.transform;
                _stretchable = stretchable;
            }

            public Transform Transform { get; }

            public void SetLayout(float width, float height, float length, Color color, float manualUvOffset)
            {
                if (!_initialized
                    || Mathf.Abs(width - _lastWidth) > 0.001f
                    || Mathf.Abs(height - _lastHeight) > 0.001f)
                {
                    _stretchable.SetAllProperties(width, height, length, color, manualUvOffset);
                    _initialized = true;
                    _lastWidth = width;
                    _lastHeight = height;
                    _lastLength = length;
                    _lastOffset = manualUvOffset;
                }
                else if (Mathf.Abs(length - _lastLength) > 0.002f
                    || Mathf.Abs(manualUvOffset - _lastOffset) > 0.002f)
                {
                    _stretchable.SetSizeAndOffset(width, height, length, manualUvOffset);
                    _lastLength = length;
                    _lastOffset = manualUvOffset;
                }
            }
        }
    }
}
