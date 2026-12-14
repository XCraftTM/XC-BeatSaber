#nullable enable
using System;
using System.Collections.Generic;
using HMUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using XC.UI.Assets;
using XC.UI.Core;
using XC.UI.Theme;

namespace XC.UI.Components
{
    /// <summary>Visual style variants for <see cref="XcButton"/>.</summary>
    public enum XcButtonVariant
    {
        /// <summary>Gradient brand accent button for primary call-to-action.</summary>
        Primary,

        /// <summary>Elevated slate surface with crisp border.</summary>
        Secondary,

        /// <summary>Transparent fill with luminous accent outline.</summary>
        Outline,

        /// <summary>Minimal borderless button that highlights on hover.</summary>
        Ghost,

        /// <summary>Destructive crimson button (Kick / Ban / Delete).</summary>
        Danger,

        /// <summary>Positive emerald button (Ready / Confirm / Save).</summary>
        Success,
    }

    /// <summary>Standardized height &amp; typography sizes for <see cref="XcButton"/>.</summary>
    public enum XcButtonSize
    {
        /// <summary>Compact button (5.8 units high).</summary>
        Sm,

        /// <summary>Standard button (7.4 units high).</summary>
        Md,

        /// <summary>Prominent action button (9.2 units high).</summary>
        Lg,
    }

    /// <summary>Visual style variants for <see cref="XcSegmentedTabs"/>.</summary>
    public enum XcTabVariant
    {
        /// <summary>Segmented pill bar with solid accent active pill.</summary>
        Pill,

        /// <summary>Clean underline indicator beneath the active tab.</summary>
        Underline,
    }

    /// <summary>
    /// Full-featured XC.UI button with 6 visual variants, 3 sizes, optional icon, crisp hover/press/disabled
    /// transitions, and full compatibility with Beat Saber VR laser pointers and <c>XC.TestHarness</c>.
    /// </summary>
    public sealed class XcButton : XcElement
    {
        private readonly NoTransitionsButton _button;
        private readonly ImageView _bg;
        private readonly ImageView _border;
        private readonly XcVisualAnimator _animator;
        private readonly XcIcon? _icon;
        private readonly XcText? _label;

        private XcButtonVariant _variant;
        private XcRadius _radius;
        private NoTransitionsButton.SelectionState _state = NoTransitionsButton.SelectionState.Normal;
        private bool _hasRenderedOnce;
        private Action? _onClick;

        /// <summary>Creates a styled XC button.</summary>
        public XcButton(
            string text,
            XcButtonVariant variant = XcButtonVariant.Secondary,
            XcButtonSize size = XcButtonSize.Md,
            XcIconId icon = XcIconId.None,
            Transform? parent = null)
            : base(string.IsNullOrEmpty(text) ? $"XcIconButton_{icon}" : $"XcButton_{text}", parent)
        {
            _variant = variant;
            _radius = size == XcButtonSize.Sm ? XcRadius.Sm : XcRadius.Md;

            _bg = CreateImageView(GameObject, XcUiAssets.GetRoundedRect(_radius), Color.white, Image.Type.Sliced);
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
            _border = CreateImageView(borderGo, XcUiAssets.GetRoundedOutline(_radius), Color.white, Image.Type.Sliced);

            _button = GameObject.AddComponent<NoTransitionsButton>();
            _button.targetGraphic = _bg;
            _button.onClick.AddListener(HandleClick);
            _button.selectionStateDidChangeEvent += HandleStateChanged;

            _animator = GameObject.AddComponent<XcVisualAnimator>();
            _animator.Bind(_bg, _border, animateScale: true);

            HorizontalLayoutGroup hlg = GameObject.AddComponent<HorizontalLayoutGroup>();
            bool iconOnly = string.IsNullOrEmpty(text);
            int padH = iconOnly ? 1 : 3;
            hlg.padding = new RectOffset(padH, padH, 0, 0);
            hlg.spacing = 1.6f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            float height = size switch
            {
                XcButtonSize.Sm => 6.2f,
                XcButtonSize.Lg => 9.4f,
                _ => 7.6f,
            };
            float fontSize = size switch
            {
                XcButtonSize.Sm => 3.45f,
                XcButtonSize.Lg => 4.45f,
                _ => 3.90f,
            };
            float iconSize = size switch
            {
                XcButtonSize.Sm => 3.2f,
                XcButtonSize.Lg => 4.4f,
                _ => 3.7f,
            };

            if (icon != XcIconId.None)
            {
                _icon = new XcIcon(icon, iconSize, Rect);
            }

            if (!iconOnly)
            {
                _label = new XcText(text, XcTextStyle.Label, Rect)
                    .FontSize(fontSize)
                    .Bold()
                    .Align(TextAlignmentOptions.Midline);
                _label.Tmp.enableAutoSizing = true;
                _label.Tmp.fontSizeMax = fontSize;
                _label.Tmp.fontSizeMin = Mathf.Max(2.2f, fontSize * 0.72f);
            }

            Height(height);
            Layout.minHeight = height;
            Layout.flexibleHeight = 0f;
            if (iconOnly)
            {
                Width(height);
                Layout.minWidth = height;
            }

            RegisterTheme(ApplyVisualState);
        }

        /// <summary>Underlying Unity <see cref="Button"/> component.</summary>
        public Button UnityButton => _button;

        /// <summary>Registers a click callback.</summary>
        public XcButton OnClick(Action onClick)
        {
            _onClick = onClick;
            return this;
        }

        /// <summary>Updates the button label text.</summary>
        public XcButton SetText(string text)
        {
            if (_label != null)
            {
                _label.Text = text;
            }

            return this;
        }

        /// <summary>Updates the button icon when an icon slot was created.</summary>
        public XcButton SetIcon(XcIconId icon)
        {
            _icon?.SetIcon(icon);
            return this;
        }

        /// <summary>Overrides the button label font size.</summary>
        public XcButton FontSize(float size)
        {
            if (_label != null)
            {
                _label.FontSize(size);
                _label.Tmp.fontSizeMax = size;
                _label.Tmp.fontSizeMin = Mathf.Max(2.0f, size * 0.72f);
            }

            return this;
        }

        /// <summary>Changes the button visual variant.</summary>
        public XcButton Variant(XcButtonVariant variant)
        {
            _variant = variant;
            ApplyVisualState(XcThemeManager.Current);
            return this;
        }

        /// <summary>Changes the button corner radius (e.g. <see cref="XcRadius.Pill"/>).</summary>
        public XcButton Radius(XcRadius radius)
        {
            _radius = radius;
            _bg.sprite = XcUiAssets.GetRoundedRect(radius);
            _border.sprite = XcUiAssets.GetRoundedOutline(radius);
            return this;
        }

        /// <summary>Enables or disables interaction on this button.</summary>
        public XcButton Interactable(bool interactable)
        {
            _button.interactable = interactable;
            ApplyVisualState(XcThemeManager.Current);
            return this;
        }

        /// <summary>Binds interactable state reactively to an <see cref="XcState{T}"/>.</summary>
        public XcButton BindInteractable(XcState<bool> state)
        {
            void Apply(bool v) => Interactable(v);
            state.Changed += Apply;
            RegisterCleanup(() => state.Changed -= Apply);
            Apply(state.Value);
            return this;
        }

        private void HandleClick()
        {
            XcUiAudio.PlayClick();
            _onClick?.Invoke();
        }

        private void HandleStateChanged(NoTransitionsButton.SelectionState state)
        {
            bool enteringHover = state == NoTransitionsButton.SelectionState.Highlighted
                && _state != NoTransitionsButton.SelectionState.Highlighted
                && _button.interactable;
            _state = state;
            if (enteringHover)
            {
                XcUiAudio.PlayHover();
            }

            ApplyVisualState(XcThemeManager.Current);
        }

        private void ApplyVisualState(XcPalette p)
        {
            bool disabled = !_button.interactable || _state == NoTransitionsButton.SelectionState.Disabled;
            bool hovered = !disabled && _state == NoTransitionsButton.SelectionState.Highlighted;
            bool pressed = !disabled && _state == NoTransitionsButton.SelectionState.Pressed;

            float fgAlpha = disabled ? 0.42f : 1f;
            Color fg = XcPalette.WithAlpha(p.TextPrimary, fgAlpha);
            Color bgTarget;
            Color borderTarget;

            switch (_variant)
            {
                case XcButtonVariant.Primary:
                    if (disabled)
                    {
                        bgTarget = XcPalette.WithAlpha(p.AccentPrimary, 0.25f);
                        borderTarget = XcPalette.WithAlpha(p.Border, 0.4f);
                    }
                    else
                    {
                        float mult = pressed ? 0.80f : (hovered ? 1.14f : 1f);
                        bgTarget = ScaleRgb(p.AccentPrimary, mult);
                        borderTarget = hovered ? XcPalette.WithAlpha(Color.white, 0.45f) : Color.clear;
                    }

                    break;

                case XcButtonVariant.Danger:
                    ComputeSolidVariant(p.Danger, hovered, pressed, disabled, p, out bgTarget, out borderTarget);
                    break;

                case XcButtonVariant.Success:
                    ComputeSolidVariant(p.Success, hovered, pressed, disabled, p, out bgTarget, out borderTarget);
                    break;

                case XcButtonVariant.Outline:
                    bgTarget = disabled
                        ? XcPalette.WithAlpha(p.Surface, 0.2f)
                        : (pressed ? XcPalette.WithAlpha(p.AccentPrimary, 0.28f)
                            : (hovered ? XcPalette.WithAlpha(p.AccentPrimary, 0.16f) : XcPalette.WithAlpha(p.ControlBg, 0.45f)));
                    borderTarget = disabled
                        ? XcPalette.WithAlpha(p.Border, 0.4f)
                        : (hovered ? p.AccentSecondary : XcPalette.WithAlpha(p.AccentPrimary, 0.72f));
                    fg = XcPalette.WithAlpha(hovered ? p.TextPrimary : p.AccentSecondary, fgAlpha);
                    break;

                case XcButtonVariant.Ghost:
                    bgTarget = disabled
                        ? Color.clear
                        : (pressed ? p.ControlPressed : (hovered ? p.ControlHover : Color.clear));
                    borderTarget = Color.clear;
                    fg = XcPalette.WithAlpha(hovered ? p.TextPrimary : p.TextSecondary, fgAlpha);
                    break;

                default: // Secondary
                    bgTarget = disabled
                        ? XcPalette.WithAlpha(p.ControlBg, 0.45f)
                        : (pressed ? p.ControlPressed : (hovered ? p.ControlHover : p.ControlBg));
                    borderTarget = disabled
                        ? Color.clear
                        : (hovered ? p.BorderHighlight : p.Border);
                    break;
            }

            _bg.gradient = false;
            float scale = disabled ? 1f : (pressed ? 0.968f : (hovered ? 1.028f : 1f));
            _animator.SetTargets(bgTarget, borderTarget, scale, instant: !_hasRenderedOnce);
            _hasRenderedOnce = true;

            if (_label != null)
            {
                _label.Color(fg);
            }

            if (_icon != null)
            {
                _icon.Color(fg);
            }
        }

        private static void ComputeSolidVariant(
            Color baseColor,
            bool hovered,
            bool pressed,
            bool disabled,
            XcPalette p,
            out Color bgTarget,
            out Color borderTarget)
        {
            if (disabled)
            {
                bgTarget = XcPalette.WithAlpha(baseColor, 0.22f);
                borderTarget = XcPalette.WithAlpha(p.Border, 0.4f);
                return;
            }

            float mult = pressed ? 0.78f : (hovered ? 1.15f : 0.92f);
            bgTarget = ScaleRgb(baseColor, mult);
            borderTarget = XcPalette.WithAlpha(Color.white, hovered ? 0.55f : 0.22f);
        }

        private static Color ScaleRgb(Color c, float factor) =>
            new Color(Mathf.Clamp01(c.r * factor), Mathf.Clamp01(c.g * factor), Mathf.Clamp01(c.b * factor), c.a);
    }

    /// <summary>
    /// Modern segmented tab bar with Pill or Underline styles, optional icons per tab, and reactive index state.
    /// </summary>
    public sealed class XcSegmentedTabs : XcElement
    {
        private readonly ImageView _bg;
        private readonly ImageView _border;
        private readonly List<TabSlot> _slots = new List<TabSlot>();
        private readonly XcTabVariant _variant;

        private int _selectedIndex;
        private bool _interactable = true;
        private bool _hasRenderedOnce;
        private Action<int>? _onSelected;

        /// <summary>Creates a segmented tab bar.</summary>
        public XcSegmentedTabs(
            IReadOnlyList<string> labels,
            int initialIndex = 0,
            XcTabVariant variant = XcTabVariant.Pill,
            IReadOnlyList<XcIconId>? icons = null,
            Transform? parent = null)
            : base("XcSegmentedTabs", parent)
        {
            _variant = variant;
            _selectedIndex = labels.Count > 0 ? Mathf.Clamp(initialIndex, 0, labels.Count - 1) : 0;

            XcRadius radius = variant == XcTabVariant.Pill ? XcRadius.Sm : XcRadius.Sm;
            _bg = CreateImageView(GameObject, XcUiAssets.GetRoundedRect(radius), Color.white, Image.Type.Sliced);

            var borderGo = new GameObject("Border", typeof(RectTransform));
            borderGo.layer = 5;
            borderGo.transform.SetParent(Rect, false);
            var brt = (RectTransform)borderGo.transform;
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            borderGo.AddComponent<LayoutElement>().ignoreLayout = true;
            _border = CreateImageView(borderGo, XcUiAssets.GetRoundedOutline(radius), Color.white, Image.Type.Sliced);

            HorizontalLayoutGroup hlg = GameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(1, 1, 1, 1);
            hlg.spacing = 1f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            for (int i = 0; i < labels.Count; i++)
            {
                int idx = i;
                XcIconId icon = (icons != null && i < icons.Count) ? icons[i] : XcIconId.None;
                _slots.Add(CreateSlot(labels[i], icon, () => Select(idx)));
            }

            Height(7.2f);
            Layout.minHeight = 7.2f;
            Layout.flexibleHeight = 0f;
            ExpandWidth();
            RegisterTheme(ApplyTheme);
        }

        /// <summary>Currently active tab index.</summary>
        public int SelectedIndex => _selectedIndex;

        /// <summary>Registers a callback invoked when the active tab changes.</summary>
        public XcSegmentedTabs OnSelect(Action<int> callback)
        {
            _onSelected = callback;
            return this;
        }

        /// <summary>Binds active tab index two-way to an <see cref="XcState{T}"/>.</summary>
        public XcSegmentedTabs Bind(XcState<int> state)
        {
            void FromState(int idx) => SelectInternal(idx, notify: false);
            state.Changed += FromState;
            RegisterCleanup(() => state.Changed -= FromState);
            _onSelected = idx => state.Value = idx;
            SelectInternal(state.Value, notify: false);
            return this;
        }

        /// <summary>Selects a tab by index.</summary>
        public void Select(int index) => SelectInternal(index, notify: true);

        /// <summary>Selects a tab by index with optional change notification.</summary>
        public XcSegmentedTabs Select(int index, bool notify)
        {
            SelectInternal(index, notify);
            return this;
        }

        /// <summary>Enables or disables interaction for the entire tab bar.</summary>
        public XcSegmentedTabs Interactable(bool interactable)
        {
            _interactable = interactable;
            for (int i = 0; i < _slots.Count; i++)
            {
                _slots[i].Button.interactable = _interactable && _slots[i].Enabled;
            }

            ApplyTheme(XcThemeManager.Current);
            return this;
        }

        /// <summary>Enables or disables an individual tab item (useful for unavailable difficulties).</summary>
        public XcSegmentedTabs SetItemInteractable(int index, bool interactable)
        {
            if (index < 0 || index >= _slots.Count)
            {
                return this;
            }

            _slots[index].Enabled = interactable;
            _slots[index].Button.interactable = _interactable && interactable;
            ApplyTheme(XcThemeManager.Current);
            return this;
        }

        private void SelectInternal(int index, bool notify)
        {
            if (_slots.Count == 0)
            {
                return;
            }

            int clamped = Mathf.Clamp(index, 0, _slots.Count - 1);
            if (notify && (!_interactable || !_slots[clamped].Enabled))
            {
                return;
            }

            if (_selectedIndex == clamped)
            {
                return;
            }

            _selectedIndex = clamped;
            ApplyTheme(XcThemeManager.Current);
            if (notify)
            {
                _onSelected?.Invoke(_selectedIndex);
            }
        }

        private TabSlot CreateSlot(string text, XcIconId icon, Action onClick)
        {
            var go = new GameObject($"Tab_{text}", typeof(RectTransform));
            go.layer = 5;
            go.transform.SetParent(Rect, false);

            XcRadius radius = _variant == XcTabVariant.Pill ? XcRadius.Sm : XcRadius.Sm;
            ImageView bg = CreateImageView(go, XcUiAssets.GetRoundedRect(radius), Color.clear, Image.Type.Sliced);
            bg.raycastTarget = true;

            NoTransitionsButton btn = go.AddComponent<NoTransitionsButton>();
            btn.targetGraphic = bg;
            btn.onClick.AddListener(() =>
            {
                XcUiAudio.PlayClick();
                onClick();
            });

            HorizontalLayoutGroup hlg = go.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(2, 2, 0, 0);
            hlg.spacing = 1.4f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            XcIcon? iconEl = icon != XcIconId.None ? new XcIcon(icon, 3.2f, go.transform) : null;
            XcText label = new XcText(text, XcTextStyle.Label, go.transform)
                .FontSize(3.55f)
                .Bold()
                .Align(TextAlignmentOptions.Midline);

            ImageView? underline = null;
            if (_variant == XcTabVariant.Underline)
            {
                var lineGo = new GameObject("Underline", typeof(RectTransform));
                lineGo.layer = 5;
                lineGo.transform.SetParent(go.transform, false);
                var lrt = (RectTransform)lineGo.transform;
                lrt.anchorMin = new Vector2(0.12f, 0f);
                lrt.anchorMax = new Vector2(0.88f, 0f);
                lrt.pivot = new Vector2(0.5f, 0f);
                lrt.anchoredPosition = Vector2.zero;
                lrt.sizeDelta = new Vector2(0f, 0.7f);
                lineGo.AddComponent<LayoutElement>().ignoreLayout = true;
                underline = CreateImageView(lineGo, XcUiAssets.WhiteSquare, Color.clear, Image.Type.Simple);
            }

            XcVisualAnimator animator = go.AddComponent<XcVisualAnimator>();
            animator.Bind(bg, underline, animateScale: true);

            var slot = new TabSlot(btn, bg, iconEl, label, underline, animator);
            btn.selectionStateDidChangeEvent += s =>
            {
                bool nowHover = s == NoTransitionsButton.SelectionState.Highlighted;
                if (nowHover && !slot.Hovered && btn.interactable)
                {
                    XcUiAudio.PlayHover();
                }

                slot.Hovered = nowHover;
                ApplyTheme(XcThemeManager.Current);
            };
            return slot;
        }

        private void ApplyTheme(XcPalette p)
        {
            _bg.color = p.Canvas;
            _border.color = p.Border;
            bool instant = !_hasRenderedOnce;

            for (int i = 0; i < _slots.Count; i++)
            {
                TabSlot slot = _slots[i];
                bool active = i == _selectedIndex;
                bool enabled = _interactable && slot.Enabled;
                slot.Bg.gradient = false;

                if (_variant == XcTabVariant.Pill)
                {
                    Color bgTarget = active
                        ? (enabled ? p.AccentPrimary : XcPalette.WithAlpha(p.AccentPrimary, 0.45f))
                        : (enabled && slot.Hovered ? p.ControlHover : Color.clear);
                    Color fg = active
                        ? (enabled ? p.TextPrimary : p.TextMuted)
                        : (!enabled ? XcPalette.WithAlpha(p.TextMuted, 0.45f) : (slot.Hovered ? p.TextPrimary : p.TextSecondary));
                    float scale = enabled && slot.Hovered && !active ? 1.022f : 1f;
                    slot.Animator.SetTargets(bgTarget, null, scale, instant);
                    slot.Label.Color(fg);
                    slot.Icon?.Color(fg);
                }
                else
                {
                    Color bgTarget = enabled && slot.Hovered && !active ? XcPalette.WithAlpha(p.ControlHover, 0.45f) : Color.clear;
                    Color fg = active
                        ? (enabled ? p.AccentSecondary : XcPalette.WithAlpha(p.AccentSecondary, 0.55f))
                        : (!enabled ? XcPalette.WithAlpha(p.TextMuted, 0.40f) : (slot.Hovered ? p.TextPrimary : p.TextSecondary));
                    Color underlineTarget = active
                        ? (enabled ? p.AccentSecondary : XcPalette.WithAlpha(p.AccentSecondary, 0.45f))
                        : Color.clear;
                    float scale = enabled && slot.Hovered && !active ? 1.022f : 1f;
                    slot.Animator.SetTargets(bgTarget, underlineTarget, scale, instant);
                    slot.Label.Color(fg);
                    slot.Icon?.Color(fg);
                }
            }

            _hasRenderedOnce = true;
        }

        private sealed class TabSlot
        {
            public TabSlot(NoTransitionsButton button, ImageView bg, XcIcon? icon, XcText label, ImageView? underline, XcVisualAnimator animator)
            {
                Button = button;
                Bg = bg;
                Icon = icon;
                Label = label;
                Underline = underline;
                Animator = animator;
            }

            public NoTransitionsButton Button { get; }
            public ImageView Bg { get; }
            public XcIcon? Icon { get; }
            public XcText Label { get; }
            public ImageView? Underline { get; }
            public XcVisualAnimator Animator { get; }
            public bool Enabled { get; set; } = true;
            public bool Hovered { get; set; }
        }
    }
}
