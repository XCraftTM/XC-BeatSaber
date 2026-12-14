#nullable enable
using UnityEngine;
using UnityEngine.UI;

namespace XC.UI.Core
{
    /// <summary>
    /// Lightweight, zero-idle-cost visual transition component that smoothly interpolates
    /// background color, border color, and subtle hover/press scale using <c>Time.unscaledDeltaTime</c>.
    /// Automatically disables itself (<c>enabled = false</c>) once settled so idle controls cost 0 CPU.
    /// </summary>
    internal sealed class XcVisualAnimator : MonoBehaviour
    {
        private const float ColorRate = 18f;
        private const float ScaleRate = 22f;
        private const float ColorEpsilon = 0.002f;
        private const float ScaleEpsilon = 0.0008f;

        private Graphic? _bg;
        private Graphic? _border;
        private Color _targetBg;
        private Color _targetBorder;
        private bool _hasBg;
        private bool _hasBorder;

        private bool _animateScale;
        private Vector3 _targetScale = Vector3.one;

        /// <summary>Binds the optional background and border graphics managed by this animator.</summary>
        public void Bind(Graphic? bg, Graphic? border = null, bool animateScale = true)
        {
            _bg = bg;
            _border = border;
            _animateScale = animateScale;
            enabled = false;
        }

        /// <summary>Sets target visual colors and optional scale, snapping immediately when <paramref name="instant"/> is true.</summary>
        public void SetTargets(Color? bgColor, Color? borderColor, float scale = 1f, bool instant = false)
        {
            if (bgColor.HasValue && _bg != null)
            {
                _hasBg = true;
                _targetBg = bgColor.Value;
                if (instant || !gameObject.activeInHierarchy)
                {
                    _bg.color = _targetBg;
                }
            }

            if (borderColor.HasValue && _border != null)
            {
                _hasBorder = true;
                _targetBorder = borderColor.Value;
                if (instant || !gameObject.activeInHierarchy)
                {
                    _border.color = _targetBorder;
                }
            }

            if (_animateScale)
            {
                _targetScale = new Vector3(scale, scale, 1f);
                if (instant || !gameObject.activeInHierarchy)
                {
                    transform.localScale = _targetScale;
                }
            }

            if (!instant && gameObject.activeInHierarchy)
            {
                enabled = true;
            }
            else
            {
                enabled = false;
            }
        }

        private void OnDisable()
        {
            // Ensure values never remain stuck mid-transition when a panel is hidden.
            if (_hasBg && _bg != null)
            {
                _bg.color = _targetBg;
            }

            if (_hasBorder && _border != null)
            {
                _border.color = _targetBorder;
            }

            if (_animateScale)
            {
                transform.localScale = _targetScale;
            }
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            float colorT = 1f - Mathf.Exp(-ColorRate * dt);
            float scaleT = 1f - Mathf.Exp(-ScaleRate * dt);
            bool stillMoving = false;

            if (_hasBg && _bg != null)
            {
                Color next = Color.Lerp(_bg.color, _targetBg, colorT);
                if (ColorDistanceSq(next, _targetBg) <= ColorEpsilon * ColorEpsilon)
                {
                    _bg.color = _targetBg;
                }
                else
                {
                    _bg.color = next;
                    stillMoving = true;
                }
            }

            if (_hasBorder && _border != null)
            {
                Color next = Color.Lerp(_border.color, _targetBorder, colorT);
                if (ColorDistanceSq(next, _targetBorder) <= ColorEpsilon * ColorEpsilon)
                {
                    _border.color = _targetBorder;
                }
                else
                {
                    _border.color = next;
                    stillMoving = true;
                }
            }

            if (_animateScale)
            {
                Vector3 next = Vector3.Lerp(transform.localScale, _targetScale, scaleT);
                if ((next - _targetScale).sqrMagnitude <= ScaleEpsilon * ScaleEpsilon)
                {
                    transform.localScale = _targetScale;
                }
                else
                {
                    transform.localScale = next;
                    stillMoving = true;
                }
            }

            if (!stillMoving)
            {
                enabled = false;
            }
        }

        private static float ColorDistanceSq(Color a, Color b)
        {
            float dr = a.r - b.r;
            float dg = a.g - b.g;
            float db = a.b - b.b;
            float da = a.a - b.a;
            return dr * dr + dg * dg + db * db + da * da;
        }
    }

    /// <summary>
    /// Smoothly animates a toggle switch's sliding circular thumb and track/border colors.
    /// Automatically disables itself once settled.
    /// </summary>
    internal sealed class XcToggleAnimator : MonoBehaviour
    {
        private const float SlideRate = 22f;
        private const float ColorRate = 18f;

        private RectTransform? _thumbRect;
        private Graphic? _track;
        private Graphic? _border;
        private float _offX;
        private float _onX;
        private float _currentProgress;
        private float _targetProgress;
        private float _targetThumbScale = 1f;
        private Color _targetTrack;
        private Color _targetBorder;

        public void Bind(RectTransform thumbRect, Graphic track, Graphic border, float offX, float onX, bool initialOn)
        {
            _thumbRect = thumbRect;
            _track = track;
            _border = border;
            _offX = offX;
            _onX = onX;
            _currentProgress = initialOn ? 1f : 0f;
            _targetProgress = _currentProgress;
            ApplyThumbPosition(_currentProgress);
            enabled = false;
        }

        public void SetTargets(bool isOn, Color trackColor, Color borderColor, float thumbScale, bool instant)
        {
            _targetProgress = isOn ? 1f : 0f;
            _targetTrack = trackColor;
            _targetBorder = borderColor;
            _targetThumbScale = thumbScale;

            if (instant || !gameObject.activeInHierarchy)
            {
                _currentProgress = _targetProgress;
                ApplyThumbPosition(_currentProgress);
                if (_thumbRect != null)
                {
                    _thumbRect.localScale = new Vector3(_targetThumbScale, _targetThumbScale, 1f);
                }

                if (_track != null)
                {
                    _track.color = _targetTrack;
                }

                if (_border != null)
                {
                    _border.color = _targetBorder;
                }

                enabled = false;
                return;
            }

            enabled = true;
        }

        private void OnDisable()
        {
            _currentProgress = _targetProgress;
            ApplyThumbPosition(_currentProgress);
            if (_thumbRect != null)
            {
                _thumbRect.localScale = new Vector3(_targetThumbScale, _targetThumbScale, 1f);
            }

            if (_track != null)
            {
                _track.color = _targetTrack;
            }

            if (_border != null)
            {
                _border.color = _targetBorder;
            }
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            float slideT = 1f - Mathf.Exp(-SlideRate * dt);
            float colorT = 1f - Mathf.Exp(-ColorRate * dt);
            bool moving = false;

            if (Mathf.Abs(_currentProgress - _targetProgress) > 0.002f)
            {
                _currentProgress = Mathf.Lerp(_currentProgress, _targetProgress, slideT);
                moving = true;
            }
            else
            {
                _currentProgress = _targetProgress;
            }

            ApplyThumbPosition(_currentProgress);

            if (_thumbRect != null)
            {
                Vector3 targetScale = new Vector3(_targetThumbScale, _targetThumbScale, 1f);
                Vector3 nextScale = Vector3.Lerp(_thumbRect.localScale, targetScale, slideT);
                if ((nextScale - targetScale).sqrMagnitude > 0.0004f)
                {
                    _thumbRect.localScale = nextScale;
                    moving = true;
                }
                else
                {
                    _thumbRect.localScale = targetScale;
                }
            }

            if (_track != null)
            {
                Color next = Color.Lerp(_track.color, _targetTrack, colorT);
                if (ColorDiffSq(next, _targetTrack) > 0.00001f)
                {
                    _track.color = next;
                    moving = true;
                }
                else
                {
                    _track.color = _targetTrack;
                }
            }

            if (_border != null)
            {
                Color next = Color.Lerp(_border.color, _targetBorder, colorT);
                if (ColorDiffSq(next, _targetBorder) > 0.00001f)
                {
                    _border.color = next;
                    moving = true;
                }
                else
                {
                    _border.color = _targetBorder;
                }
            }

            if (!moving)
            {
                enabled = false;
            }
        }

        private void ApplyThumbPosition(float progress)
        {
            if (_thumbRect == null)
            {
                return;
            }

            // Smooth ease-out curve for crisp tactile thumb travel.
            float x = Mathf.Lerp(_offX, _onX, progress);
            _thumbRect.anchoredPosition = new Vector2(x, 0f);
        }

        private static float ColorDiffSq(Color a, Color b)
        {
            float dr = a.r - b.r;
            float dg = a.g - b.g;
            float db = a.b - b.b;
            float da = a.a - b.a;
            return dr * dr + dg * dg + db * db + da * da;
        }
    }

    /// <summary>Smoothly animates a slider's fill bar, knob position, and hover/drag knob scale.</summary>
    internal sealed class XcSliderAnimator : MonoBehaviour
    {
        private const float MoveRate = 24f;

        private RectTransform? _fillRect;
        private RectTransform? _knobRect;
        private float _currentNorm;
        private float _targetNorm;
        private float _targetKnobScale = 1f;

        public void Bind(RectTransform fillRect, RectTransform knobRect, float initialNorm)
        {
            _fillRect = fillRect;
            _knobRect = knobRect;
            _currentNorm = Mathf.Clamp01(initialNorm);
            _targetNorm = _currentNorm;
            ApplyNorm(_currentNorm);
            enabled = false;
        }

        public void SetTarget(float norm, float knobScale, bool instant)
        {
            _targetNorm = Mathf.Clamp01(norm);
            _targetKnobScale = knobScale;

            if (instant || !gameObject.activeInHierarchy)
            {
                _currentNorm = _targetNorm;
                ApplyNorm(_currentNorm);
                if (_knobRect != null)
                {
                    _knobRect.localScale = new Vector3(_targetKnobScale, _targetKnobScale, 1f);
                }

                enabled = false;
                return;
            }

            enabled = true;
        }

        private void OnDisable()
        {
            _currentNorm = _targetNorm;
            ApplyNorm(_currentNorm);
            if (_knobRect != null)
            {
                _knobRect.localScale = new Vector3(_targetKnobScale, _targetKnobScale, 1f);
            }
        }

        private void Update()
        {
            float t = 1f - Mathf.Exp(-MoveRate * Time.unscaledDeltaTime);
            bool moving = false;

            if (Mathf.Abs(_currentNorm - _targetNorm) > 0.001f)
            {
                _currentNorm = Mathf.Lerp(_currentNorm, _targetNorm, t);
                moving = true;
            }
            else
            {
                _currentNorm = _targetNorm;
            }

            ApplyNorm(_currentNorm);

            if (_knobRect != null)
            {
                Vector3 targetScale = new Vector3(_targetKnobScale, _targetKnobScale, 1f);
                Vector3 nextScale = Vector3.Lerp(_knobRect.localScale, targetScale, t);
                if ((nextScale - targetScale).sqrMagnitude > 0.0004f)
                {
                    _knobRect.localScale = nextScale;
                    moving = true;
                }
                else
                {
                    _knobRect.localScale = targetScale;
                }
            }

            if (!moving)
            {
                enabled = false;
            }
        }

        private void ApplyNorm(float norm)
        {
            if (_fillRect != null)
            {
                _fillRect.anchorMax = new Vector2(norm, 1f);
            }

            if (_knobRect != null)
            {
                _knobRect.anchorMin = new Vector2(norm, 0.5f);
                _knobRect.anchorMax = new Vector2(norm, 0.5f);
                _knobRect.anchoredPosition = Vector2.zero;
            }
        }
    }

    /// <summary>Subtle ease-out pop-in animation for <c>XcModal</c> backdrop fade and dialog scale.</summary>
    internal sealed class XcModalEntranceAnimator : MonoBehaviour
    {
        private const float DurationSeconds = 0.14f;

        private Graphic? _backdrop;
        private Transform? _dialog;
        private Color _targetBackdropColor;
        private float _elapsed;

        public void Play(Graphic backdrop, Transform dialog, Color targetBackdropColor)
        {
            _backdrop = backdrop;
            _dialog = dialog;
            _targetBackdropColor = targetBackdropColor;
            _elapsed = 0f;

            _backdrop.color = new Color(targetBackdropColor.r, targetBackdropColor.g, targetBackdropColor.b, 0f);
            _dialog.localScale = new Vector3(0.93f, 0.93f, 1f);
            enabled = true;
        }

        public void SetTargetBackdropColor(Color targetColor)
        {
            _targetBackdropColor = targetColor;
            if (!enabled && _backdrop != null)
            {
                _backdrop.color = targetColor;
            }
        }

        private void Update()
        {
            _elapsed += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(_elapsed / DurationSeconds);
            // Smooth cubic ease-out.
            float eased = 1f - (1f - u) * (1f - u) * (1f - u);

            if (_backdrop != null)
            {
                _backdrop.color = new Color(
                    _targetBackdropColor.r,
                    _targetBackdropColor.g,
                    _targetBackdropColor.b,
                    _targetBackdropColor.a * eased);
            }

            if (_dialog != null)
            {
                float s = Mathf.Lerp(0.93f, 1f, eased);
                _dialog.localScale = new Vector3(s, s, 1f);
            }

            if (u >= 1f)
            {
                enabled = false;
            }
        }
    }
}
