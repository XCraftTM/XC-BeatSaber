#nullable enable
using System.Linq;
using HMUI;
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
    /// Follows <see cref="Camera.main"/> at configurable viewport coordinates (default bottom-right) with smooth
    /// color/opacity transitions between active (green MicOn) and muted / PTT-idle (red MicOff).
    /// Pure non-interactive icon — never a floating menu or raycast blocker.
    /// </summary>
    internal sealed class VoiceHudIndicator : XcModuleBehaviour<VoiceModule>, ITickable
    {
        private const float IconWorldScale = 0.0005f;
        private const float TransitionSpeed = 10f;

        // Angled gently inward from the bottom-right corner toward the player's eyes.
        private static readonly Quaternion BaseRotation = Quaternion.Euler(12f, 15f, 0f);
        private static readonly Color ColorActive = new Color(46f / 255f, 204f / 255f, 113f / 255f, 1f);
        private static readonly Color ColorMuted = new Color(231f / 255f, 76f / 255f, 60f / 255f, 1f);

        private readonly VoiceSession _session;

        private GameObject? _root;
        private CanvasGroup? _canvasGroup;
        private Image? _iconImage;
        private Camera? _mainCamera;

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

            bool shouldShow = _session.Config.ShowHudIndicator
                && (_session.Status == VoiceConnectionStatus.Connected || _session.IsHudPreviewActive);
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
        }

        protected override void OnModuleEnabled()
        {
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

            _root.transform.localScale = new Vector3(IconWorldScale, IconWorldScale, IconWorldScale);
            _mainCamera = Camera.main;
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
                targetOpacity = maxOpacity * 0.5f;
                targetColor = ColorMuted;
                targetSprite = VoiceSprites.MicOff;
            }
            else if (_session.IsLocalSpeaking)
            {
                targetOpacity = maxOpacity;
                targetColor = ColorActive;
                targetSprite = VoiceSprites.MicOn;
            }
            else
            {
                targetOpacity = maxOpacity * 0.75f;
                targetColor = ColorActive;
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
            _mainCamera = null;
        }
    }
}
