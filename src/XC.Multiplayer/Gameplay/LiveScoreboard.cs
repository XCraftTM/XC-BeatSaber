#nullable enable
using BeatSaberMarkupLanguage;
using HMUI;
using SiraUtil.Logging;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using XC.Core.Api;
using XC.Multiplayer.Config;
using XC.Multiplayer.Session;
using Zenject;

namespace XC.Multiplayer.Gameplay
{
    /// <summary>
    /// Built-in floating live scoreboard shown during multiplayer rounds (and reused as the live 3D
    /// placement preview inside Multiplayer Settings → Scoreboard).
    /// Supports 15 predefined anchor positions (including Floor presets), relative X/Y/Z offsets,
    /// pitch tilt, and scale — completely independent of Counters+.
    /// </summary>
    internal sealed class LiveScoreboard : XcModuleBehaviour<MultiplayerModule>, ITickable
    {
        private const float RefreshIntervalSec = 0.25f;
        private const float FontSize = 3.8f;
        private const int PanelSortingOrder = -500;
        private static readonly Vector2 ScreenSize = new Vector2(58f, 46f);
        private static readonly Vector2 TextSize = new Vector2(54f, 42f);

        private readonly MultiplayerSession _session;
        private readonly SiraLog _log;
        private bool _wanted;
        private GameObject? _screen;
        private TextMeshProUGUI? _text;
        private float _nextRefreshTime;

        public LiveScoreboard(IXcModuleState<MultiplayerModule> state, MultiplayerSession session, SiraLog log) : base(state)
        {
            _session = session;
            _log = log;
        }

        public void Tick()
        {
            if (_wanted && _screen == null)
            {
                CreateScreen();
            }

            if (_text == null || Time.unscaledTime < _nextRefreshTime)
            {
                return;
            }

            _nextRefreshTime = Time.unscaledTime + RefreshIntervalSec;
            _text.text = BuildText();
        }

        protected override void OnModuleEnabled()
        {
            _wanted = _session.Round != null
                && _session.Room != null
                && _session.Config.LiveRankingPosition != LiveRankingPosition.Off;
        }

        private void CreateScreen()
        {
            MultiplayerConfig cfg = _session.Config;
            if (cfg.LiveRankingPosition == LiveRankingPosition.Off)
            {
                _wanted = false;
                return;
            }

            (_screen, _text) = CreatePanel(cfg, "XC.Multiplayer.LiveScoreboard", BuildText());
            _log.Info(
                $"Live ranking panel placed: {cfg.LiveRankingPosition} " +
                $"(offset=({cfg.LiveRankingOffsetX:F2},{cfg.LiveRankingOffsetY:F2},{cfg.LiveRankingOffsetZ:F2}), " +
                $"tilt={cfg.LiveRankingTiltDeg:F0}°, scale={cfg.LiveRankingScale:F2}x).");

            if (_session.Round?.IsSpectating == true)
            {
                GameObject? rig = GameObject.Find(Game.V1_40_8.SpectatorView.RigObjectName);
                if (rig != null)
                {
                    (Vector3 pos, Quaternion rot, _) = LiveRankingPlacement.Resolve(cfg);
                    _screen.transform.SetParent(rig.transform, false);
                    _screen.transform.localPosition = pos;
                    _screen.transform.localRotation = rot;
                }
            }
        }

        /// <summary>
        /// Creates a floating scoreboard panel rendered on a plain WorldSpace Canvas (<c>sortingOrder = -50</c>,
        /// non-blocking) so it always stays cleanly behind Beat Saber's Settings UI during preview while
        /// rendering sharply in front of the 3D stage.
        /// </summary>
        public static (GameObject Root, TextMeshProUGUI Text) CreatePanel(
            MultiplayerConfig cfg,
            string objectName,
            string initialText)
        {
            (GameObject root, RectTransform rt) = CreateOccludedCanvas(objectName, ScreenSize);
            TextMeshProUGUI text = BeatSaberUI.CreateText(rt, string.Empty, Vector2.zero, TextSize);
            text.fontSize = FontSize;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.raycastTarget = false;
            text.text = initialText;
            ApplyPose(root, text, cfg);
            return (root, text);
        }

        /// <summary>Creates a plain WorldSpace Canvas rendered behind Beat Saber's menu screens (<c>sortingOrder = -50</c>).</summary>
        public static (GameObject Root, RectTransform Rect) CreateOccludedCanvas(string objectName, Vector2 size)
        {
            var go = new GameObject(objectName, typeof(RectTransform));
            go.layer = 5; // UI
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = size;
            rt.localScale = new Vector3(0.02f, 0.02f, 0.02f);

            Canvas canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.scaleFactor = 1f;
            canvas.referencePixelsPerUnit = 10f;
            canvas.overrideSorting = true;
            canvas.sortingOrder = PanelSortingOrder;

            go.AddComponent<CanvasRenderer>();
            CanvasScaler scaler = go.AddComponent<CanvasScaler>();
            scaler.referencePixelsPerUnit = 10f;
            scaler.dynamicPixelsPerUnit = 3.44f;

            CurvedCanvasSettings curved = go.AddComponent<CurvedCanvasSettings>();
            curved.SetRadius(0f);

            CanvasGroup group = go.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            return (go, rt);
        }

        /// <summary>Updates an existing scoreboard (or in-menu preview) live to match <paramref name="cfg"/>.</summary>
        public static void ApplyPose(GameObject root, TextMeshProUGUI? text, MultiplayerConfig cfg)
        {
            (Vector3 position, Quaternion rotation, float scale) = LiveRankingPlacement.Resolve(cfg);
            root.transform.localPosition = position;
            root.transform.localRotation = rotation;
            float s = 0.02f * scale;
            root.transform.localScale = new Vector3(s, s, s);
            if (text != null)
            {
                text.alignment = LiveRankingPlacement.IsCenteredPreset(cfg.LiveRankingPosition)
                    ? TextAlignmentOptions.Top
                    : TextAlignmentOptions.TopLeft;
            }
        }

        protected override void OnModuleDisabled()
        {
            _wanted = false;
            if (_screen != null)
            {
                Object.Destroy(_screen.gameObject);
            }

            _screen = null;
            _text = null;
        }

        private string BuildText() => LiveRanking.Build(_session, withHeader: true);
    }
}
