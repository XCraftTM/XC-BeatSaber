#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using HMUI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using XC.UI.Assets;
using XC.UI.Core;
using XC.UI.Layout;
using XC.UI.Math;
using XC.UI.Theme;

namespace XC.UI.Components
{
    /// <summary>Modern pill toggle switch with sliding circular thumb and luminous accent track.</summary>
    public sealed class XcToggle : XcElement
    {
        private readonly NoTransitionsButton _button;
        private readonly ImageView _track;
        private readonly ImageView _border;
        private readonly RectTransform _thumbRect;
        private readonly ImageView _thumb;
        private readonly XcToggleAnimator _animator;

        private bool _value;
        private bool _hovered;
        private bool _hasRenderedOnce;
        private Action<bool>? _onChanged;

        /// <summary>Creates a pill toggle switch.</summary>
        public XcToggle(bool initialValue = false, Transform? parent = null)
            : base("XcToggle", parent)
        {
            _value = initialValue;

            _track = CreateImageView(GameObject, XcUiAssets.GetRoundedRect(XcRadius.Pill), Color.white, Image.Type.Sliced);
            _track.raycastTarget = true;

            var borderGo = new GameObject("Border", typeof(RectTransform));
            borderGo.layer = 5;
            borderGo.transform.SetParent(Rect, false);
            var brt = (RectTransform)borderGo.transform;
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            _border = CreateImageView(borderGo, XcUiAssets.GetRoundedOutline(XcRadius.Pill), Color.white, Image.Type.Sliced);

            var thumbGo = new GameObject("Thumb", typeof(RectTransform));
            thumbGo.layer = 5;
            thumbGo.transform.SetParent(Rect, false);
            _thumbRect = (RectTransform)thumbGo.transform;
            _thumbRect.anchorMin = new Vector2(0f, 0.5f);
            _thumbRect.anchorMax = new Vector2(0f, 0.5f);
            _thumbRect.pivot = new Vector2(0.5f, 0.5f);
            _thumbRect.sizeDelta = new Vector2(3.8f, 3.8f);
            _thumb = CreateImageView(thumbGo, XcUiAssets.Circle, Color.white, Image.Type.Simple);

            _animator = GameObject.AddComponent<XcToggleAnimator>();
            _animator.Bind(_thumbRect, _track, _border, offX: 2.75f, onX: 8.75f, initialOn: initialValue);

            _button = GameObject.AddComponent<NoTransitionsButton>();
            _button.targetGraphic = _track;
            _button.onClick.AddListener(() =>
            {
                XcUiAudio.PlayClick();
                SetValue(!_value, notify: true);
            });
            _button.selectionStateDidChangeEvent += s =>
            {
                bool nowHover = s == NoTransitionsButton.SelectionState.Highlighted;
                if (nowHover && !_hovered && _button.interactable)
                {
                    XcUiAudio.PlayHover();
                }

                _hovered = nowHover;
                ApplyVisual(XcThemeManager.Current);
            };

            Size(11.5f, 5.4f);
            RegisterTheme(ApplyVisual);
        }

        /// <summary>Current boolean value.</summary>
        public bool Value => _value;

        /// <summary>Registers a value-change callback.</summary>
        public XcToggle OnChange(Action<bool> callback)
        {
            _onChanged = callback;
            return this;
        }

        /// <summary>Enables or disables user interaction.</summary>
        public XcToggle Interactable(bool interactable)
        {
            _button.interactable = interactable;
            ApplyVisual(XcThemeManager.Current);
            return this;
        }

        /// <summary>Sets the toggle state programmatically.</summary>
        public XcToggle SetValue(bool value, bool notify = false)
        {
            if (_value == value)
            {
                return this;
            }

            _value = value;
            ApplyVisual(XcThemeManager.Current);
            if (notify)
            {
                _onChanged?.Invoke(_value);
            }

            return this;
        }

        /// <summary>Two-way binds this toggle to an <see cref="XcState{T}"/>.</summary>
        public XcToggle Bind(XcState<bool> state)
        {
            void FromState(bool v) => SetValue(v, notify: false);
            state.Changed += FromState;
            RegisterCleanup(() => state.Changed -= FromState);
            _onChanged = v => state.Value = v;
            SetValue(state.Value, notify: false);
            return this;
        }

        private void ApplyVisual(XcPalette p)
        {
            bool disabled = !_button.interactable;
            float alpha = disabled ? 0.42f : 1f;
            _track.gradient = false;

            Color trackTarget = _value
                ? (disabled ? XcPalette.WithAlpha(p.AccentPrimary, 0.35f) : p.AccentPrimary)
                : XcPalette.WithAlpha(_hovered ? p.ControlHover : p.ControlBg, alpha);
            Color borderTarget = _value
                ? (_hovered && !disabled ? XcPalette.WithAlpha(Color.white, 0.45f) : Color.clear)
                : XcPalette.WithAlpha(_hovered && !disabled ? p.BorderHighlight : p.Border, alpha);
            float thumbScale = !disabled && _hovered ? 1.10f : 1f;

            _animator.SetTargets(_value, trackTarget, borderTarget, thumbScale, instant: !_hasRenderedOnce);
            _hasRenderedOnce = true;
            _thumb.color = XcPalette.WithAlpha(p.TextPrimary, alpha);
        }
    }

    /// <summary>Internal drag/click/hover handler for <see cref="XcSlider"/> track.</summary>
    internal sealed class XcSliderTrackHandler : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public Action<float>? OnNormalizedInput;
        public Action<bool>? OnHoverOrDragChanged;

        private bool _hovered;
        private bool _dragging;

        public void OnPointerEnter(PointerEventData eventData)
        {
            _hovered = true;
            OnHoverOrDragChanged?.Invoke(true);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _hovered = false;
            if (!_dragging)
            {
                OnHoverOrDragChanged?.Invoke(false);
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _dragging = true;
            OnHoverOrDragChanged?.Invoke(true);
            Emit(eventData);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _dragging = false;
            OnHoverOrDragChanged?.Invoke(_hovered);
        }

        public void OnDrag(PointerEventData eventData) => Emit(eventData);

        private void Emit(PointerEventData eventData)
        {
            if (OnNormalizedInput == null || transform is not RectTransform rt)
            {
                return;
            }

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, eventData.position, eventData.pressEventCamera, out Vector2 local))
            {
                float w = rt.rect.width;
                if (w > 1e-4f)
                {
                    float norm = (local.x - rt.rect.xMin) / w;
                    OnNormalizedInput(XcUiMath.Clamp01(norm));
                }
            }
        }
    }

    /// <summary>
    /// Precision VR slider with clickable/draggable gradient bar, circular knob, <c>-</c>/<c>+</c> nudge
    /// buttons, custom value formatting, and two-way <see cref="XcState{T}"/> binding.
    /// </summary>
    public sealed class XcSlider : XcElement
    {
        private readonly float _min;
        private readonly float _max;
        private readonly float _step;
        private readonly bool _integerOnly;
        private readonly ImageView _trackBg;
        private readonly RectTransform _fillRect;
        private readonly ImageView _fill;
        private readonly RectTransform _knobRect;
        private readonly ImageView _knob;
        private readonly XcText _valueText;
        private readonly XcButton _decBtn;
        private readonly XcButton _incBtn;
        private readonly XcSliderTrackHandler _trackHandler;
        private readonly XcSliderAnimator _sliderAnimator;

        private float _value;
        private bool _interactable = true;
        private bool _trackActive;
        private bool _hasRenderedOnce;
        private Func<float, string>? _formatter;
        private Action<float>? _onChanged;

        /// <summary>Creates a custom XC slider.</summary>
        public XcSlider(
            float min,
            float max,
            float initialValue,
            float step = 1f,
            bool integerOnly = false,
            Func<float, string>? formatter = null,
            Transform? parent = null)
            : base("XcSlider", parent)
        {
            _min = min;
            _max = max;
            _step = step;
            _integerOnly = integerOnly;
            _formatter = formatter;
            _value = XcUiMath.SnapSliderValue(initialValue, min, max, step, integerOnly);

            HorizontalLayoutGroup hlg = GameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 1.2f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            _decBtn = new XcButton(string.Empty, XcButtonVariant.Ghost, XcButtonSize.Sm, XcIconId.Minus, Rect)
                .OnClick(() => StepBy(-1));
            _decBtn.Size(5.0f, 5.4f);

            // Track container
            var trackGo = new GameObject("Track", typeof(RectTransform));
            trackGo.layer = 5;
            trackGo.transform.SetParent(Rect, false);
            LayoutElement trackLe = trackGo.AddComponent<LayoutElement>();
            trackLe.flexibleWidth = 1f;
            trackLe.preferredHeight = 5.4f;
            var trackRt = (RectTransform)trackGo.transform;

            ImageView hitArea = CreateImageView(trackGo, XcUiAssets.WhiteSquare, Color.clear, Image.Type.Simple);
            hitArea.raycastTarget = true;
            _trackHandler = trackGo.AddComponent<XcSliderTrackHandler>();
            _trackHandler.OnNormalizedInput = norm =>
            {
                if (_interactable)
                {
                    float prev = _value;
                    SetValue(XcUiMath.NormalizedToValue(norm, _min, _max, _step, _integerOnly), notify: true);
                    if (Mathf.Abs(_value - prev) > 1e-5f)
                    {
                        XcUiAudio.PlaySliderTick(XcUiMath.ValueToNormalized(_value, _min, _max));
                    }
                }
            };
            _trackHandler.OnHoverOrDragChanged = active =>
            {
                if (active && !_trackActive && _interactable)
                {
                    XcUiAudio.PlayHover();
                }

                _trackActive = active;
                UpdateGeometry();
            };

            var barGo = new GameObject("Bar", typeof(RectTransform));
            barGo.layer = 5;
            barGo.transform.SetParent(trackRt, false);
            var barRt = (RectTransform)barGo.transform;
            barRt.anchorMin = new Vector2(0f, 0.5f);
            barRt.anchorMax = new Vector2(1f, 0.5f);
            barRt.sizeDelta = new Vector2(0f, 1.8f);
            _trackBg = CreateImageView(barGo, XcUiAssets.GetRoundedRect(XcRadius.Pill), Color.white, Image.Type.Sliced);

            var fillGo = new GameObject("Fill", typeof(RectTransform));
            fillGo.layer = 5;
            fillGo.transform.SetParent(barRt, false);
            _fillRect = (RectTransform)fillGo.transform;
            _fillRect.anchorMin = new Vector2(0f, 0f);
            _fillRect.anchorMax = new Vector2(0.5f, 1f);
            _fillRect.offsetMin = Vector2.zero;
            _fillRect.offsetMax = Vector2.zero;
            _fill = CreateImageView(fillGo, XcUiAssets.GetRoundedRect(XcRadius.Pill), Color.white, Image.Type.Sliced);

            var knobGo = new GameObject("Knob", typeof(RectTransform));
            knobGo.layer = 5;
            knobGo.transform.SetParent(barRt, false);
            _knobRect = (RectTransform)knobGo.transform;
            _knobRect.sizeDelta = new Vector2(3.6f, 3.6f);
            _knob = CreateImageView(knobGo, XcUiAssets.Circle, Color.white, Image.Type.Simple);

            _sliderAnimator = GameObject.AddComponent<XcSliderAnimator>();
            _sliderAnimator.Bind(_fillRect, _knobRect, XcUiMath.ValueToNormalized(_value, _min, _max));

            _incBtn = new XcButton(string.Empty, XcButtonVariant.Ghost, XcButtonSize.Sm, XcIconId.Plus, Rect)
                .OnClick(() => StepBy(1));
            _incBtn.Size(5.0f, 5.4f);

            _valueText = new XcText(FormatValue(_value), XcTextStyle.Label, Rect)
                .FontSize(3.0f)
                .Bold()
                .Align(TextAlignmentOptions.MidlineRight);
            _valueText.Width(12f);

            Size(44f, 5.8f);
            RegisterTheme(ApplyVisual);
        }

        /// <summary>Current slider value.</summary>
        public float Value => _value;

        /// <summary>Registers a value-change callback.</summary>
        public XcSlider OnChange(Action<float> callback)
        {
            _onChanged = callback;
            return this;
        }

        /// <summary>Sets a custom value formatter (e.g. <c>v => $"{v:0}°"</c>).</summary>
        public XcSlider Formatter(Func<float, string> formatter)
        {
            _formatter = formatter;
            _valueText.Text = FormatValue(_value);
            return this;
        }

        /// <summary>Enables or disables user interaction.</summary>
        public XcSlider Interactable(bool interactable)
        {
            _interactable = interactable;
            _decBtn.Interactable(interactable);
            _incBtn.Interactable(interactable);
            ApplyVisual(XcThemeManager.Current);
            return this;
        }

        /// <summary>Sets the slider value programmatically.</summary>
        public XcSlider SetValue(float value, bool notify = false)
        {
            float snapped = XcUiMath.SnapSliderValue(value, _min, _max, _step, _integerOnly);
            bool changed = Mathf.Abs(snapped - _value) > 1e-5f;
            _value = snapped;
            UpdateGeometry();
            if (changed && notify)
            {
                _onChanged?.Invoke(_value);
            }

            return this;
        }

        /// <summary>Two-way binds this slider to a float <see cref="XcState{T}"/>.</summary>
        public XcSlider Bind(XcState<float> state)
        {
            void FromState(float v) => SetValue(v, notify: false);
            state.Changed += FromState;
            RegisterCleanup(() => state.Changed -= FromState);
            _onChanged = v => state.Value = v;
            SetValue(state.Value, notify: false);
            return this;
        }

        private void StepBy(int direction)
        {
            if (!_interactable)
            {
                return;
            }

            float delta = (_step > 1e-6f ? _step : (_max - _min) * 0.05f) * direction;
            SetValue(_value + delta, notify: true);
        }

        private string FormatValue(float v)
        {
            if (_formatter != null)
            {
                return _formatter(v);
            }

            return _integerOnly
                ? Mathf.RoundToInt(v).ToString(CultureInfo.InvariantCulture)
                : v.ToString("0.00", CultureInfo.InvariantCulture);
        }

        private void UpdateGeometry()
        {
            float norm = XcUiMath.ValueToNormalized(_value, _min, _max);
            float knobScale = _interactable && _trackActive ? 1.18f : 1f;
            _sliderAnimator.SetTarget(norm, knobScale, instant: !_hasRenderedOnce);
            _hasRenderedOnce = true;
            _valueText.Text = FormatValue(_value);
        }

        private void ApplyVisual(XcPalette p)
        {
            float alpha = _interactable ? 1f : 0.42f;
            _trackBg.color = XcPalette.WithAlpha(p.ControlBg, alpha);
            ClearGradient(_fill, _interactable ? p.AccentPrimary : XcPalette.WithAlpha(p.AccentPrimary, 0.35f));
            _knob.color = XcPalette.WithAlpha(p.TextPrimary, alpha);
            _valueText.Color(XcPalette.WithAlpha(p.TextPrimary, alpha));
            UpdateGeometry();
        }
    }

    /// <summary>Compact horizontal option stepper (<c>&lt; Option &gt;</c>) for enums, presets, and lists.</summary>
    public sealed class XcChoice : XcElement
    {
        private readonly List<string> _options;
        private readonly ImageView _bg;
        private readonly ImageView _border;
        private readonly XcButton _prevBtn;
        private readonly XcButton _nextBtn;
        private readonly XcText _valueText;

        private int _index;
        private bool _interactable = true;
        private Action<int, string>? _onChanged;

        /// <summary>Creates an option selector stepper.</summary>
        public XcChoice(IReadOnlyList<string> options, int initialIndex = 0, Transform? parent = null)
            : base("XcChoice", parent)
        {
            _options = new List<string>(options);
            _index = _options.Count > 0 ? Mathf.Clamp(initialIndex, 0, _options.Count - 1) : 0;

            _bg = CreateImageView(GameObject, XcUiAssets.GetRoundedRect(XcRadius.Sm), Color.white, Image.Type.Sliced);

            var borderGo = new GameObject("Border", typeof(RectTransform));
            borderGo.layer = 5;
            borderGo.transform.SetParent(Rect, false);
            var brt = (RectTransform)borderGo.transform;
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            borderGo.AddComponent<LayoutElement>().ignoreLayout = true;
            _border = CreateImageView(borderGo, XcUiAssets.GetRoundedOutline(XcRadius.Sm), Color.white, Image.Type.Sliced);

            HorizontalLayoutGroup hlg = GameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(1, 1, 0, 0);
            hlg.spacing = 1f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            _prevBtn = new XcButton(string.Empty, XcButtonVariant.Ghost, XcButtonSize.Sm, XcIconId.ChevronLeft, Rect)
                .OnClick(() => Step(-1));
            _prevBtn.Size(5.2f, 5.2f);

            _valueText = new XcText(CurrentLabel, XcTextStyle.Label, Rect)
                .FontSize(3.55f)
                .Bold()
                .Wrap(false)
                .Align(TextAlignmentOptions.Midline);
            _valueText.ExpandWidth();
            _valueText.Layout.minWidth = 0f;
            _valueText.Layout.preferredWidth = 0f;

            _nextBtn = new XcButton(string.Empty, XcButtonVariant.Ghost, XcButtonSize.Sm, XcIconId.ChevronRight, Rect)
                .OnClick(() => Step(1));
            _nextBtn.Size(5.2f, 5.2f);

            Size(40f, 5.8f);
            RegisterTheme(ApplyTheme);
        }

        /// <summary>Current selected index.</summary>
        public int SelectedIndex => _index;

        /// <summary>Current selected label.</summary>
        public string CurrentLabel => _options.Count > 0 ? _options[_index] : string.Empty;

        /// <summary>Registers a selection change callback.</summary>
        public XcChoice OnChange(Action<int, string> callback)
        {
            _onChanged = callback;
            return this;
        }

        /// <summary>Enables or disables user interaction.</summary>
        public XcChoice Interactable(bool interactable)
        {
            _interactable = interactable;
            _prevBtn.Interactable(interactable);
            _nextBtn.Interactable(interactable);
            ApplyTheme(XcThemeManager.Current);
            return this;
        }

        /// <summary>Replaces the selectable options list and updates the displayed label.</summary>
        public XcChoice SetOptions(IReadOnlyList<string> options, int selectedIndex = 0)
        {
            _options.Clear();
            if (options != null)
            {
                for (int i = 0; i < options.Count; i++)
                {
                    _options.Add(options[i]);
                }
            }

            _index = _options.Count > 0 ? Mathf.Clamp(selectedIndex, 0, _options.Count - 1) : 0;
            _valueText.Text = CurrentLabel;
            return this;
        }

        /// <summary>Selects an index programmatically.</summary>
        public XcChoice Select(int index, bool notify = false)
        {
            if (_options.Count == 0)
            {
                return this;
            }

            int clamped = Mathf.Clamp(index, 0, _options.Count - 1);
            bool changed = clamped != _index;
            _index = clamped;
            _valueText.Text = CurrentLabel;
            if (changed && notify)
            {
                _onChanged?.Invoke(_index, CurrentLabel);
            }

            return this;
        }

        /// <summary>Two-way binds selected index to an <see cref="XcState{T}"/>.</summary>
        public XcChoice BindIndex(XcState<int> state)
        {
            void FromState(int v) => Select(v, notify: false);
            state.Changed += FromState;
            RegisterCleanup(() => state.Changed -= FromState);
            _onChanged = (idx, _) => state.Value = idx;
            Select(state.Value, notify: false);
            return this;
        }

        private void Step(int delta)
        {
            if (!_interactable || _options.Count == 0)
            {
                return;
            }

            int next = XcUiMath.StepIndex(_index, delta, _options.Count, wrap: true);
            Select(next, notify: true);
        }

        private void ApplyTheme(XcPalette p)
        {
            float alpha = _interactable ? 1f : 0.42f;
            _bg.color = XcPalette.WithAlpha(p.ControlBg, alpha);
            _border.color = XcPalette.WithAlpha(p.Border, p.Border.a * alpha);
            _valueText.Color(XcPalette.WithAlpha(p.TextPrimary, alpha));
        }
    }

    /// <summary>
    /// Clickable text input field that opens XC.UI's built-in BSML-free VR QWERTY keyboard modal.
    /// </summary>
    public sealed class XcTextInput : XcElement
    {
        private readonly ImageView _bg;
        private readonly ImageView _border;
        private readonly NoTransitionsButton _button;
        private readonly XcText _text;
        private readonly XcButton _clearBtn;
        private readonly string _placeholder;
        private readonly string _keyboardTitle;
        private readonly int _maxLength;

        private string _value;
        private bool _hovered;
        private bool _interactable = true;
        private Action<string>? _onChanged;
        private Action<string, string, int, Action<string>>? _openKeyboard;

        /// <summary>Creates a clickable text input field.</summary>
        public XcTextInput(
            string initialValue = "",
            string placeholder = "Tap to type...",
            string keyboardTitle = "Enter text",
            int maxLength = 48,
            XcIconId leadingIcon = XcIconId.None,
            Transform? parent = null)
            : base("XcTextInput", parent)
        {
            _value = initialValue ?? string.Empty;
            _placeholder = placeholder;
            _keyboardTitle = keyboardTitle;
            _maxLength = maxLength;

            _bg = CreateImageView(GameObject, XcUiAssets.GetRoundedRect(XcRadius.Sm), Color.white, Image.Type.Sliced);
            _bg.raycastTarget = true;

            var borderGo = new GameObject("Border", typeof(RectTransform));
            borderGo.layer = 5;
            borderGo.transform.SetParent(Rect, false);
            var brt = (RectTransform)borderGo.transform;
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            borderGo.AddComponent<LayoutElement>().ignoreLayout = true;
            _border = CreateImageView(borderGo, XcUiAssets.GetRoundedOutline(XcRadius.Sm), Color.white, Image.Type.Sliced);

            _button = GameObject.AddComponent<NoTransitionsButton>();
            _button.targetGraphic = _bg;
            _button.onClick.AddListener(TriggerKeyboard);
            _button.selectionStateDidChangeEvent += s =>
            {
                bool nowHover = s == NoTransitionsButton.SelectionState.Highlighted;
                if (nowHover && !_hovered && _interactable)
                {
                    XcUiAudio.PlayHover();
                }

                _hovered = nowHover;
                ApplyTheme(XcThemeManager.Current);
            };

            HorizontalLayoutGroup hlg = GameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(2, 1, 0, 0);
            hlg.spacing = 1.4f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            if (leadingIcon != XcIconId.None)
            {
                new XcIcon(leadingIcon, 3.2f, Rect).Color(p => p.TextMuted);
            }

            _text = new XcText(string.Empty, XcTextStyle.Body, Rect).Wrap(false);
            _text.ExpandWidth();
            _text.Layout.minWidth = 0f;
            _text.Layout.preferredWidth = 0f;

            _clearBtn = new XcButton(string.Empty, XcButtonVariant.Ghost, XcButtonSize.Sm, XcIconId.Close, Rect)
                .OnClick(() => SetValue(string.Empty, notify: true));
            _clearBtn.Size(4.8f, 4.8f);

            new XcIcon(XcIconId.Keyboard, 3.2f, Rect).Color(p => p.AccentSecondary);

            Size(42f, 6.2f);
            RefreshText(XcThemeManager.Current);
            RegisterTheme(ApplyTheme);
        }

        /// <summary>Current string value.</summary>
        public string Value => _value;

        /// <summary>Sets the callback used to present the VR keyboard modal (typically <c>ShowKeyboard</c>).</summary>
        public XcTextInput WithKeyboardHost(Action<string, string, int, Action<string>> openKeyboard)
        {
            _openKeyboard = openKeyboard;
            return this;
        }

        /// <summary>Registers a value-change callback.</summary>
        public XcTextInput OnChange(Action<string> callback)
        {
            _onChanged = callback;
            return this;
        }

        /// <summary>Updates the value programmatically.</summary>
        public XcTextInput SetValue(string value, bool notify = false)
        {
            string clean = value ?? string.Empty;
            if (_maxLength > 0 && clean.Length > _maxLength)
            {
                clean = clean.Substring(0, _maxLength);
            }

            bool changed = !string.Equals(_value, clean, StringComparison.Ordinal);
            _value = clean;
            RefreshText(XcThemeManager.Current);
            if (changed && notify)
            {
                _onChanged?.Invoke(_value);
            }

            return this;
        }

        /// <summary>Two-way binds this input to an <see cref="XcState{T}"/>.</summary>
        public XcTextInput Bind(XcState<string> state)
        {
            void FromState(string v) => SetValue(v, notify: false);
            state.Changed += FromState;
            RegisterCleanup(() => state.Changed -= FromState);
            _onChanged = v => state.Value = v;
            SetValue(state.Value, notify: false);
            return this;
        }

        /// <summary>Enables or disables user interaction.</summary>
        public XcTextInput Interactable(bool interactable)
        {
            _interactable = interactable;
            _button.interactable = interactable;
            _clearBtn.Interactable(interactable);
            ApplyTheme(XcThemeManager.Current);
            return this;
        }

        private void TriggerKeyboard()
        {
            if (_interactable)
            {
                XcUiAudio.PlayClick();
                _openKeyboard?.Invoke(_keyboardTitle, _value, _maxLength, submitted => SetValue(submitted, notify: true));
            }
        }

        private void RefreshText(XcPalette p)
        {
            bool empty = string.IsNullOrEmpty(_value);
            float alpha = _interactable ? 1f : 0.45f;
            _text.Text = empty ? _placeholder : XcUiMath.EscapeRichText(_value);
            _text.Color(XcPalette.WithAlpha(empty ? p.TextMuted : p.TextPrimary, alpha));
            _clearBtn.Visible(!empty && _interactable);
        }

        private void ApplyTheme(XcPalette p)
        {
            float alpha = _interactable ? 1f : 0.45f;
            _bg.color = XcPalette.WithAlpha(_hovered && _interactable ? p.ControlHover : p.ControlBg, alpha);
            _border.color = XcPalette.WithAlpha(_hovered && _interactable ? p.BorderHighlight : p.Border, (_hovered && _interactable ? p.BorderHighlight.a : p.Border.a) * alpha);
            RefreshText(p);
        }
    }

    /// <summary>Compact color-preset picker row with circular clickable swatches and active ring.</summary>
    public sealed class XcColorSwatchRow : XcElement
    {
        private readonly List<(Color Color, ImageView Ring)> _swatches = new List<(Color, ImageView)>();
        private int _selectedIndex;
        private Action<int, Color>? _onChanged;

        /// <summary>Creates a horizontal row of clickable color swatches.</summary>
        public XcColorSwatchRow(IReadOnlyList<Color> colors, int initialIndex = 0, Transform? parent = null)
            : base("XcColorSwatchRow", parent)
        {
            _selectedIndex = colors.Count > 0 ? Mathf.Clamp(initialIndex, 0, colors.Count - 1) : 0;

            HorizontalLayoutGroup hlg = GameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 1.8f;
            hlg.childAlignment = TextAnchor.MiddleRight;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            for (int i = 0; i < colors.Count; i++)
            {
                int idx = i;
                Color swatchColor = colors[i];

                var go = new GameObject($"Swatch_{i}", typeof(RectTransform));
                go.layer = 5;
                go.transform.SetParent(Rect, false);
                LayoutElement le = go.AddComponent<LayoutElement>();
                le.preferredWidth = 5.2f;
                le.preferredHeight = 5.2f;

                ImageView dot = CreateImageView(go, XcUiAssets.Circle, swatchColor, Image.Type.Simple);
                dot.raycastTarget = true;

                var ringGo = new GameObject("Ring", typeof(RectTransform));
                ringGo.layer = 5;
                ringGo.transform.SetParent(go.transform, false);
                var rrt = (RectTransform)ringGo.transform;
                rrt.anchorMin = Vector2.zero;
                rrt.anchorMax = Vector2.one;
                rrt.offsetMin = new Vector2(-0.5f, -0.5f);
                rrt.offsetMax = new Vector2(0.5f, 0.5f);
                ImageView ring = CreateImageView(ringGo, XcUiAssets.Ring, Color.white, Image.Type.Simple);

                NoTransitionsButton btn = go.AddComponent<NoTransitionsButton>();
                btn.targetGraphic = dot;
                btn.onClick.AddListener(() =>
                {
                    XcUiAudio.PlayClick();
                    Select(idx, notify: true);
                });
                btn.selectionStateDidChangeEvent += s =>
                {
                    if (s == NoTransitionsButton.SelectionState.Highlighted)
                    {
                        XcUiAudio.PlayHover();
                    }
                };

                _swatches.Add((swatchColor, ring));
            }

            Height(5.8f);
            RegisterTheme(ApplyTheme);
        }

        /// <summary>Registers a swatch selection callback.</summary>
        public XcColorSwatchRow OnChange(Action<int, Color> callback)
        {
            _onChanged = callback;
            return this;
        }

        /// <summary>Selects a swatch by index.</summary>
        public XcColorSwatchRow Select(int index, bool notify = false)
        {
            if (_swatches.Count == 0)
            {
                return this;
            }

            int clamped = Mathf.Clamp(index, 0, _swatches.Count - 1);
            bool changed = clamped != _selectedIndex;
            _selectedIndex = clamped;
            ApplyTheme(XcThemeManager.Current);
            if (changed && notify)
            {
                _onChanged?.Invoke(_selectedIndex, _swatches[_selectedIndex].Color);
            }

            return this;
        }

        private void ApplyTheme(XcPalette p)
        {
            for (int i = 0; i < _swatches.Count; i++)
            {
                _swatches[i].Ring.color = i == _selectedIndex ? p.TextPrimary : Color.clear;
            }
        }
    }

    /// <summary>
    /// Standardized horizontal setting row with label, optional muted subtitle, optional locked/host-only
    /// badge, and a right-aligned interactive control. Guarantees consistent rhythm and zero overflow.
    /// </summary>
    public sealed class XcSettingRow : XcElement
    {
        private readonly ImageView _bg;
        private readonly XcIcon? _lockIcon;

        /// <summary>Creates a standardized setting row.</summary>
        public XcSettingRow(
            string label,
            XcElement control,
            string? subtitle = null,
            bool locked = false,
            Transform? parent = null)
            : base($"XcSettingRow_{label}", parent)
        {
            _bg = CreateImageView(GameObject, XcUiAssets.GetRoundedRect(XcRadius.Sm), Color.clear, Image.Type.Sliced);

            HorizontalLayoutGroup hlg = GameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(2, 2, 1, 1);
            hlg.spacing = 2.4f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            // Strict 50:50 split: left half holds label + multi-line wrapping description; right
            // half holds the control at full width (or right-aligned for compact controls like XcToggle).
            var left = new XcVStack(Rect, "Labels")
                .Spacing(-0.2f)
                .Align(TextAnchor.MiddleLeft)
                .ExpandChildren(width: true, height: false);
            left.Layout.minWidth = 0f;
            left.Layout.preferredWidth = 0f;
            left.Layout.flexibleWidth = 1f;

            var titleRow = new XcHStack(left.Rect, "TitleRow")
                .Spacing(1.4f)
                .Align(TextAnchor.MiddleLeft);
            titleRow.Height(4.8f);
            titleRow.Layout.minWidth = 0f;
            titleRow.Layout.preferredWidth = 0f;
            titleRow.Layout.flexibleWidth = 1f;

            if (locked)
            {
                _lockIcon = new XcIcon(XcIconId.Lock, 2.8f, titleRow.Rect).Color(p => p.Warning);
            }

            var titleText = new XcText(label, XcTextStyle.Label)
                .Wrap(false)
                .Color(p => locked ? p.TextMuted : p.TextPrimary);
            titleText.ExpandWidth();
            titleText.Layout.minWidth = 0f;
            titleText.Layout.preferredWidth = 0f;
            titleRow.Add(titleText);

            if (!string.IsNullOrWhiteSpace(subtitle))
            {
                var subText = new XcText(subtitle!, XcTextStyle.Caption)
                    .Wrap(true)
                    .Color(p => p.TextMuted);
                subText.ExpandWidth();
                subText.Layout.minWidth = 0f;
                subText.Layout.preferredWidth = 0f;
                subText.Layout.minHeight = 3.6f;
                subText.Layout.preferredHeight = -1f;
                left.Add(subText);
            }

            bool stretchControl = control is XcSlider || control is XcChoice || control is XcTextInput || control is XcButton;
            var right = new XcHStack(Rect, "ControlSlot")
                .Spacing(0f)
                .Align(TextAnchor.MiddleRight)
                .ExpandChildren(width: stretchControl, height: false);
            right.Layout.minWidth = 0f;
            right.Layout.preferredWidth = 0f;
            right.Layout.flexibleWidth = 1f;

            control.Rect.SetParent(right.Rect, worldPositionStays: false);
            if (stretchControl)
            {
                control.Layout.minWidth = 0f;
                control.Layout.preferredWidth = 0f;
                control.Layout.flexibleWidth = 1f;
            }

            Layout.minHeight = 6.8f;
            Layout.preferredHeight = -1f;
            Layout.flexibleHeight = 0f;
            ExpandWidth();
            RegisterTheme(ApplyTheme);
        }

        private void ApplyTheme(XcPalette p)
        {
            _bg.color = XcPalette.WithAlpha(p.SurfaceElevated, 0.26f);
            _lockIcon?.Color(p.Warning);
        }
    }
}
