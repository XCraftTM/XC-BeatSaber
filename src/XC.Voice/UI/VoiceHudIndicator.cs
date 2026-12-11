#nullable enable
using System.Linq;
using System.Text;
using BeatSaberMarkupLanguage;
using HMUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using XC.Core.Api;
using XC.Voice.Config;
using XC.Voice.Session;
using Zenject;

namespace XC.Voice.UI
{
    /// <summary>
    /// Head-locked helmet-visor microphone HUD icon modeled after BeatSaberMultiplayerChat's HudVoiceIndicator.
    /// Follows <see cref="Camera.main"/> at configurable viewport coordinates (X, Y, Z) with smooth color/opacity
    /// transitions between active (green MicOn) and muted / PTT-idle (red MicOff), plus subtle speaker names when
    /// remote peers talk. Pure non-interactive HUD — never a floating menu or raycast blocker.
    /// </summary>
    internal sealed class VoiceHudIndicator : XcModuleBehaviour<VoiceModule>, ITickable
    {
        private const float IconWorldScale = 0.0005f;
        private const float TransitionSpeed = 10f;
        private const float SpeakerRefreshIntervalSec = 0.15f;
        private const int MaxDisplayedSpeakers = 3;
        private const int MaxPeerNameChars = 16;

        private static readonly Quaternion BaseRotation = Quaternion.Euler(15f, -15f, 0f);
        private static readonly Color ColorActive = new Color(46f / 255f, 204f / 255f, 113f / 255f, 1f);
        private static readonly Color ColorIdleOpen = new Color(46f / 255f, 204f / 255f, 113f / 255f, 1f);
        private static readonly Color ColorMuted = new Color(231f / 255f, 76f / 255f, 60f / 255f, 1f);

        private readonly VoiceSession _session;

        private GameObject? _root;
        private CanvasGroup? _canvasGroup;
        private Image? _iconImage;
        private TextMeshProUGUI? _speakersText;
        private Camera? _mainCamera;
        private float _nextSpeakerRefresh;

        public VoiceHudIndicator(IXcModuleState<VoiceModule> state, VoiceSession session)
            : base(state)
        {
            _session = session;
        }

        public void Tick()
        {
            if (!State.IsEnabled)
            {
                return;
            }

            bool shouldShow = _session.Config.ShowHudIndicator && _session.Status == VoiceConnectionStatus.Connected;
            if (!shouldShow)
            {
                if (_root != null)
                {
                    FadeOutOrDestroy();
                }

                return;
            }

            if (_root == null)
            {
                CreateHud();
            }

            UpdateTransform();
            UpdateVisualState();
            UpdateSpeakersIfDue();
        }

        protected override void OnModuleEnabled()
        {
            _nextSpeakerRefresh = 0f;
        }

        protected override void OnModuleDisabled() => DestroyHud();

        private void CreateHud()
        {
            _root = new GameObject("XC.Voice.HelmetHud");
            _root.layer = 5; // UI

            Canvas canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.scaleFactor = 1f;
            canvas.referencePixelsPerUnit = 1f;
            canvas.planeDistance = 100f;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 50;

            _root.AddComponent<CanvasRenderer>();
            _root.AddComponent<CanvasScaler>();
            _root.AddComponent<CurvedCanvasSettings>();

            _canvasGroup = _root.AddComponent<CanvasGroup>();
            _canvasGroup.alpha = 0f;
            _canvasGroup.blocksRaycasts = false;
            _canvasGroup.interactable = false;

            Material? noGlow = Resources.FindObjectsOfTypeAll<Material>().FirstOrDefault(m => m != null && m.name == "UINoGlow");

            // Microphone icon (same scale & geometry as BeatSaberMultiplayerChat's HudVoiceIndicator).
            var iconObj = new GameObject("MicIcon");
            iconObj.layer = 5;
            iconObj.transform.SetParent(_root.transform, false);
            iconObj.AddComponent<CanvasRenderer>();
            var iconRect = iconObj.AddComponent<RectTransform>();
            iconRect.sizeDelta = new Vector2(100f, 100f);
            iconRect.anchoredPosition = Vector2.zero;

            _iconImage = iconObj.AddComponent<Image>();
            _iconImage.raycastTarget = false;
            if (noGlow != null)
            {
                _iconImage.material = noGlow;
            }

            _iconImage.sprite = VoiceSprites.MicOff ?? VoiceSprites.MicOn;
            _iconImage.color = ColorMuted;

            // Subtle speaker name label directly beneath the mic icon (empty when nobody else speaks).
            _speakersText = BeatSaberUI.CreateText((RectTransform)_root.transform, string.Empty, new Vector2(0f, -72f), new Vector2(360f, 90f));
            _speakersText.fontSize = 26f;
            _speakersText.alignment = TextAlignmentOptions.Top;
            _speakersText.richText = true;
            _speakersText.enableWordWrapping = false;
            _speakersText.overflowMode = TextOverflowModes.Ellipsis;
            _speakersText.raycastTarget = false;

            _root.transform.localScale = new Vector3(IconWorldScale, IconWorldScale, IconWorldScale);
            _mainCamera = Camera.main;
            _nextSpeakerRefresh = 0f;
        }

        private void UpdateTransform()
        {
            if (_root == null)
            {
                return;
            }

            if (_mainCamera == null || !_mainCamera.isActiveAndEnabled)
            {
                _mainCamera = Camera.main;
                if (_mainCamera == null)
                {
                    return;
                }
            }

            VoiceConfig cfg = _session.Config;
            Transform t = _root.transform;
            t.position = _mainCamera.ViewportToWorldPoint(new Vector3(cfg.HudOffsetCamX, cfg.HudOffsetCamY, cfg.HudOffsetCamZ));
            t.rotation = _mainCamera.transform.rotation * BaseRotation;
        }

        private void UpdateVisualState()
        {
            if (_canvasGroup == null || _iconImage == null)
            {
                return;
            }

            float maxOpacity = _session.Config.HudOpacity;
            float targetOpacity;
            Color targetColor;
            Sprite? targetSprite;

            if (_session.IsEffectivelyMuted)
            {
                // Muted or Push-to-Talk idle: red MicOff at half opacity (exact BeatSaberMultiplayerChat cue).
                targetOpacity = maxOpacity * 0.5f;
                targetColor = ColorMuted;
                targetSprite = VoiceSprites.MicOff;
            }
            else if (_session.IsLocalSpeaking)
            {
                // Actively transmitting voice: bright green MicOn at full configured opacity.
                targetOpacity = maxOpacity;
                targetColor = ColorActive;
                targetSprite = VoiceSprites.MicOn;
            }
            else
            {
                // Unmuted & listening (VoiceActivity / Toggle open): green MicOn slightly softer.
                targetOpacity = maxOpacity * 0.75f;
                targetColor = ColorIdleOpen;
                targetSprite = VoiceSprites.MicOn;
            }

            float step = Mathf.Clamp01(Time.unscaledDeltaTime * TransitionSpeed);
            _canvasGroup.alpha = Mathf.Lerp(_canvasGroup.alpha, targetOpacity, step);
            _iconImage.color = Color.Lerp(_iconImage.color, targetColor, step);

            if (targetSprite != null && _iconImage.sprite != targetSprite)
            {
                _iconImage.sprite = targetSprite;
            }
        }

        private void UpdateSpeakersIfDue()
        {
            if (_speakersText == null || Time.unscaledTime < _nextSpeakerRefresh)
            {
                return;
            }

            _nextSpeakerRefresh = Time.unscaledTime + SpeakerRefreshIntervalSec;
            _speakersText.text = BuildSpeakersText();
        }

        private void FadeOutOrDestroy()
        {
            if (_canvasGroup == null || _canvasGroup.alpha <= 0.01f)
            {
                DestroyHud();
                return;
            }

            UpdateTransform();
            float step = Mathf.Clamp01(Time.unscaledDeltaTime * TransitionSpeed);
            _canvasGroup.alpha = Mathf.Lerp(_canvasGroup.alpha, 0f, step);
        }

        private void DestroyHud()
        {
            if (_root != null)
            {
                Object.Destroy(_root);
                _root = null;
            }

            _canvasGroup = null;
            _iconImage = null;
            _speakersText = null;
            _mainCamera = null;
        }

        private string BuildSpeakersText()
        {
            var sb = new StringBuilder();
            int shown = 0;
            int hidden = 0;
            for (int i = 0; i < _session.Peers.Count; i++)
            {
                VoicePeerState peer = _session.Peers[i];
                if (peer.PeerId == _session.LocalPeerId || !_session.IsPeerSpeaking(peer.PeerId))
                {
                    continue;
                }

                if (shown < MaxDisplayedSpeakers)
                {
                    if (shown > 0)
                    {
                        sb.Append('\n');
                    }

                    string name = peer.DisplayName.Length <= MaxPeerNameChars
                        ? peer.DisplayName
                        : peer.DisplayName.Substring(0, MaxPeerNameChars - 1) + "...";
                    sb.Append("<color=#7CFC8A>></color> ");
                    sb.Append(VoiceTextSanitizer.EscapeRichText(name));
                    shown++;
                }
                else
                {
                    hidden++;
                }
            }

            if (hidden > 0)
            {
                sb.Append($"\n<color=#9AA5AD>+{hidden} more</color>");
            }

            return sb.ToString();
        }
    }
}
