#nullable enable
using System;
using HMUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using XC.UI.Assets;
using XC.UI.Core;
using XC.UI.Math;
using XC.UI.Theme;

namespace XC.UI.Components
{
    /// <summary>Semantic badge visual style.</summary>
    public enum XcBadgeVariant
    {
        /// <summary>Neutral slate pill.</summary>
        Neutral,

        /// <summary>Brand accent pill.</summary>
        Accent,

        /// <summary>Success / ready green pill.</summary>
        Success,

        /// <summary>Warning / host amber pill.</summary>
        Warning,

        /// <summary>Danger / error crimson pill.</summary>
        Danger,

        /// <summary>Info sky-blue pill.</summary>
        Info,
    }

    /// <summary>Curved VR TextMeshPro label with typography presets and live theming.</summary>
    public sealed class XcText : XcElement
    {
        private readonly CurvedTextMeshPro _tmp;
        private Func<XcPalette, Color> _colorSelector;

        /// <summary>Creates a styled curved text element.</summary>
        public XcText(string text = "", XcTextStyle style = XcTextStyle.Body, Transform? parent = null)
            : base("XcText", parent)
        {
            GameObject.SetActive(false);
            _tmp = GameObject.AddComponent<CurvedTextMeshPro>();
            if (XcUiAssets.MainFont != null)
            {
                _tmp.font = XcUiAssets.MainFont;
            }

            if (XcUiAssets.MainFontMaterial != null)
            {
                _tmp.fontSharedMaterial = XcUiAssets.MainFontMaterial;
            }

            _tmp.text = text;
            _tmp.richText = true;
            _tmp.enableWordWrapping = false;
            _tmp.overflowMode = TextOverflowModes.Overflow;
            _tmp.alignment = TextAlignmentOptions.MidlineLeft;
            _tmp.margin = Vector4.zero;
            _tmp.raycastTarget = false;
            _colorSelector = style == XcTextStyle.Caption
                ? (Func<XcPalette, Color>)(p => p.TextMuted)
                : (style == XcTextStyle.Body ? p => p.TextSecondary : p => p.TextPrimary);

            Style(style);
            GameObject.SetActive(true);
            RegisterTheme(ApplyTheme);
        }

        /// <summary>Underlying <see cref="CurvedTextMeshPro"/> component.</summary>
        public CurvedTextMeshPro Tmp => _tmp;

        /// <summary>Gets or sets the displayed text.</summary>
        public string Text
        {
            get => _tmp.text;
            set
            {
                _tmp.text = value;
                SyncMetrics();
            }
        }

        /// <summary>Applies a semantic <see cref="XcTextStyle"/>.</summary>
        public XcText Style(XcTextStyle style)
        {
            _tmp.fontSize = XcPalette.FontSizeFor(style);
            _tmp.fontStyle = style is XcTextStyle.Hero or XcTextStyle.Title or XcTextStyle.Subtitle
                ? FontStyles.Bold
                : FontStyles.Normal;
            SyncMetrics();
            return this;
        }

        /// <summary>Sets an explicit font size.</summary>
        public XcText FontSize(float size)
        {
            _tmp.fontSize = size;
            SyncMetrics();
            return this;
        }

        /// <summary>Sets bold styling.</summary>
        public XcText Bold(bool bold = true)
        {
            _tmp.fontStyle = bold ? (_tmp.fontStyle | FontStyles.Bold) : (_tmp.fontStyle & ~FontStyles.Bold);
            return this;
        }

        /// <summary>Sets italic styling.</summary>
        public XcText Italic(bool italic = true)
        {
            _tmp.fontStyle = italic ? (_tmp.fontStyle | FontStyles.Italic) : (_tmp.fontStyle & ~FontStyles.Italic);
            return this;
        }

        /// <summary>Sets text alignment.</summary>
        public XcText Align(TextAlignmentOptions alignment)
        {
            _tmp.alignment = alignment;
            return this;
        }

        /// <summary>Enables or disables multi-line word wrapping.</summary>
        public XcText Wrap(bool wrap = true)
        {
            _tmp.enableWordWrapping = wrap;
            _tmp.overflowMode = wrap ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis;
            SyncMetrics();
            return this;
        }

        /// <summary>Sets a fixed text color (overrides theme text color).</summary>
        public XcText Color(Color color)
        {
            _colorSelector = _ => color;
            _tmp.color = color;
            return this;
        }

        /// <summary>Sets a theme-reactive text color selector.</summary>
        public XcText Color(Func<XcPalette, Color> selector)
        {
            _colorSelector = selector;
            _tmp.color = selector(XcThemeManager.Current);
            return this;
        }

        /// <summary>Binds displayed text reactively to an <see cref="XcState{T}"/>.</summary>
        public XcText Bind(XcState<string> state)
        {
            void Apply(string v) => _tmp.text = v;
            state.Changed += Apply;
            RegisterCleanup(() => state.Changed -= Apply);
            Apply(state.Value);
            return this;
        }

        /// <inheritdoc />
        public override XcElement ExpandWidth()
        {
            base.ExpandWidth();
            SyncMetrics();
            return this;
        }

        private void SyncMetrics()
        {
            // Beat Saber's Teko-Medium SDF has ~1.45 line-height ratio; giving 1.48 ensures
            // single-line TextOverflowModes.Ellipsis never drops a line due to tight rect height.
            float lineHeight = Mathf.Max(3.2f, _tmp.fontSize * 1.48f);
            bool stretchedX = Mathf.Abs(Rect.anchorMax.x - Rect.anchorMin.x) > 0.01f;
            bool stretchedY = Mathf.Abs(Rect.anchorMax.y - Rect.anchorMin.y) > 0.01f;
            if (!stretchedX || !stretchedY)
            {
                float w = stretchedX
                    ? Rect.sizeDelta.x
                    : (Rect.sizeDelta.x > 1f && Rect.sizeDelta.x < 190f ? Rect.sizeDelta.x : 40f);
                float h = stretchedY
                    ? Rect.sizeDelta.y
                    : (_tmp.enableWordWrapping ? lineHeight * 2f : lineHeight);
                Rect.sizeDelta = new Vector2(w, h);
            }

            // Only constrain LayoutElement height if a LayoutElement was already attached (e.g. ExpandWidth/Width),
            // otherwise let CurvedTextMeshPro's own ILayoutElement report exact glyph width and height.
            if (GameObject.TryGetComponent(out LayoutElement le))
            {
                le.minHeight = lineHeight;
                le.preferredHeight = _tmp.enableWordWrapping ? -1f : lineHeight;
            }
        }

        private void ApplyTheme(XcPalette palette) => _tmp.color = _colorSelector(palette);
    }

    /// <summary>Crisp tintable vector SDF icon rendered via <see cref="ImageView"/>.</summary>
    public sealed class XcIcon : XcElement
    {
        private readonly ImageView _image;
        private Func<XcPalette, Color> _colorSelector = p => p.TextPrimary;

        /// <summary>Creates a tintable icon element.</summary>
        public XcIcon(XcIconId icon, float size = 4f, Transform? parent = null)
            : base($"XcIcon_{icon}", parent)
        {
            _image = CreateImageView(GameObject, XcUiAssets.GetIcon(icon), UnityEngine.Color.white, Image.Type.Simple);
            _image.preserveAspect = true;
            Size(size, size);
            Layout.minWidth = size;
            Layout.minHeight = size;
            Layout.flexibleWidth = 0f;
            Layout.flexibleHeight = 0f;
            RegisterTheme(ApplyTheme);
        }

        /// <summary>Changes the displayed icon.</summary>
        public XcIcon SetIcon(XcIconId icon)
        {
            _image.sprite = XcUiAssets.GetIcon(icon);
            return this;
        }

        /// <summary>Sets a fixed tint color.</summary>
        public XcIcon Color(Color color)
        {
            _colorSelector = _ => color;
            _image.color = color;
            return this;
        }

        /// <summary>Sets a theme-reactive tint color.</summary>
        public XcIcon Color(Func<XcPalette, Color> selector)
        {
            _colorSelector = selector;
            _image.color = selector(XcThemeManager.Current);
            return this;
        }

        private void ApplyTheme(XcPalette palette) => _image.color = _colorSelector(palette);
    }

    /// <summary>Compact pill status badge (e.g. <c>READY</c>, <c>HOST</c>, <c>PC</c>, <c>QUEST</c>).</summary>
    public sealed class XcBadge : XcElement
    {
        private readonly ImageView _bg;
        private readonly ImageView _border;
        private readonly XcText _label;
        private readonly ImageView? _dot;
        private readonly XcIcon? _icon;
        private XcBadgeVariant _variant;
        private Color? _customAccent;

        /// <summary>Creates a pill status badge.</summary>
        public XcBadge(string text, XcBadgeVariant variant = XcBadgeVariant.Neutral, bool showDot = false, Transform? parent = null, XcIconId icon = XcIconId.None)
            : base("XcBadge", parent)
        {
            _variant = variant;
            _bg = CreateImageView(GameObject, XcUiAssets.GetRoundedRect(XcRadius.Pill), UnityEngine.Color.white, Image.Type.Sliced);

            var borderGo = new GameObject("Border", typeof(RectTransform));
            borderGo.layer = 5;
            borderGo.transform.SetParent(Rect, false);
            var borderRt = (RectTransform)borderGo.transform;
            borderRt.anchorMin = Vector2.zero;
            borderRt.anchorMax = Vector2.one;
            borderRt.offsetMin = Vector2.zero;
            borderRt.offsetMax = Vector2.zero;
            borderGo.AddComponent<LayoutElement>().ignoreLayout = true;
            _border = CreateImageView(borderGo, XcUiAssets.GetRoundedOutline(XcRadius.Pill), UnityEngine.Color.white, Image.Type.Sliced);

            HorizontalLayoutGroup hlg = GameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(2, 2, 0, 0);
            hlg.spacing = 1.2f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            ContentSizeFitter fitter = GameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

            if (showDot)
            {
                var dotGo = new GameObject("Dot", typeof(RectTransform));
                dotGo.layer = 5;
                dotGo.transform.SetParent(Rect, false);
                LayoutElement dotLe = dotGo.AddComponent<LayoutElement>();
                dotLe.preferredWidth = 1.6f;
                dotLe.preferredHeight = 1.6f;
                _dot = CreateImageView(dotGo, XcUiAssets.Circle, UnityEngine.Color.white, Image.Type.Simple);
            }

            if (icon != XcIconId.None)
            {
                _icon = new XcIcon(icon, 2.5f, Rect);
            }

            _label = new XcText(text, XcTextStyle.Caption, Rect)
                .Bold()
                .Align(TextAlignmentOptions.Midline);

            Height(4.6f);
            Layout.minHeight = 4.6f;
            Layout.flexibleHeight = 0f;
            RegisterTheme(ApplyTheme);
        }

        /// <summary>Updates badge text and visual variant.</summary>
        public XcBadge Set(string text, XcBadgeVariant? variant = null)
        {
            _label.Text = text;
            if (variant.HasValue)
            {
                _variant = variant.Value;
                ApplyTheme(XcThemeManager.Current);
            }

            return this;
        }

        /// <summary>Overrides the badge color with an explicit custom accent (e.g. BeatLeader magenta / ScoreSaber gold).</summary>
        public XcBadge CustomColor(Color accent)
        {
            _customAccent = accent;
            ApplyTheme(XcThemeManager.Current);
            return this;
        }

        private void ApplyTheme(XcPalette p)
        {
            Color accent = _customAccent ?? (_variant switch
            {
                XcBadgeVariant.Accent => p.AccentSecondary,
                XcBadgeVariant.Success => p.Success,
                XcBadgeVariant.Warning => p.Warning,
                XcBadgeVariant.Danger => p.Danger,
                XcBadgeVariant.Info => p.Info,
                _ => p.TextSecondary,
            });

            _bg.color = XcPalette.WithAlpha(accent, _customAccent.HasValue ? 0.22f : (_variant == XcBadgeVariant.Neutral ? 0.14f : 0.18f));
            _border.color = _customAccent.HasValue ? XcPalette.WithAlpha(accent, 0.45f) : Color.clear;
            _label.Color(_customAccent.HasValue ? Color.Lerp(accent, Color.white, 0.35f) : accent);
            if (_dot != null)
            {
                _dot.color = accent;
            }

            if (_icon != null)
            {
                _icon.Color(_customAccent.HasValue ? Color.Lerp(accent, Color.white, 0.35f) : accent);
            }
        }
    }

    /// <summary>
    /// Rounded artwork container (e.g. SongCore / BeatSaver album cover) with automatic fallback icon
    /// when no sprite is loaded yet.
    /// </summary>
    public sealed class XcImage : XcElement
    {
        private readonly ImageView _bg;
        private readonly ImageView _image;
        private readonly XcIcon _fallback;

        /// <summary>Creates a square or rectangular artwork container.</summary>
        public XcImage(float width, float height, Sprite? initialSprite = null, XcIconId fallbackIcon = XcIconId.Play, Transform? parent = null)
            : base("XcImage", parent)
        {
            _bg = CreateImageView(GameObject, XcUiAssets.GetRoundedRect(XcRadius.Sm), Color.white, Image.Type.Sliced);

            var imgGo = new GameObject("Artwork", typeof(RectTransform));
            imgGo.layer = 5;
            imgGo.transform.SetParent(Rect, false);
            var irt = (RectTransform)imgGo.transform;
            irt.anchorMin = Vector2.zero;
            irt.anchorMax = Vector2.one;
            irt.offsetMin = new Vector2(0.4f, 0.4f);
            irt.offsetMax = new Vector2(-0.4f, -0.4f);
            _image = CreateImageView(imgGo, initialSprite, Color.white, Image.Type.Simple);
            _image.preserveAspect = true;

            _fallback = new XcIcon(fallbackIcon, Mathf.Min(width, height) * 0.42f, Rect)
                .Color(p => p.AccentSecondary);
            _fallback.Rect.anchorMin = new Vector2(0.5f, 0.5f);
            _fallback.Rect.anchorMax = new Vector2(0.5f, 0.5f);
            _fallback.Rect.anchoredPosition = Vector2.zero;

            Size(width, height);
            Layout.minWidth = width;
            Layout.minHeight = height;
            Layout.flexibleWidth = 0f;
            Layout.flexibleHeight = 0f;

            SetSprite(initialSprite);
            RegisterTheme(ApplyTheme);
        }

        /// <summary>Updates the displayed sprite (null shows the fallback emblem).</summary>
        public XcImage SetSprite(Sprite? sprite)
        {
            bool has = sprite != null;
            _image.sprite = sprite;
            _image.enabled = has;
            _fallback.Visible(!has);
            return this;
        }

        private void ApplyTheme(XcPalette p) => _bg.color = p.SurfaceElevated;
    }

    /// <summary>Smooth horizontal gradient progress bar with optional caption label.</summary>
    public sealed class XcProgressBar : XcElement
    {
        private readonly ImageView _track;
        private readonly RectTransform _fillRect;
        private readonly ImageView _fill;
        private readonly XcText? _caption;
        private float _progress;
        private XcBadgeVariant _variant;

        /// <summary>Creates a horizontal progress bar (<c>0..1</c>).</summary>
        public XcProgressBar(float initialProgress = 0f, XcBadgeVariant variant = XcBadgeVariant.Accent, bool showPercent = true, Transform? parent = null)
            : base("XcProgressBar", parent)
        {
            _progress = XcUiMath.Clamp01(initialProgress);
            _variant = variant;

            _track = CreateImageView(GameObject, XcUiAssets.GetRoundedRect(XcRadius.Pill), UnityEngine.Color.white, Image.Type.Sliced);

            var fillGo = new GameObject("Fill", typeof(RectTransform));
            fillGo.layer = 5;
            fillGo.transform.SetParent(Rect, false);
            _fillRect = (RectTransform)fillGo.transform;
            _fillRect.anchorMin = new Vector2(0f, 0f);
            _fillRect.anchorMax = new Vector2(_progress, 1f);
            _fillRect.offsetMin = Vector2.zero;
            _fillRect.offsetMax = Vector2.zero;
            _fill = CreateImageView(fillGo, XcUiAssets.GetRoundedRect(XcRadius.Pill), UnityEngine.Color.white, Image.Type.Sliced);

            if (showPercent)
            {
                _caption = new XcText($"{Mathf.RoundToInt(_progress * 100f)}%", XcTextStyle.Caption, Rect)
                    .FontSize(2.85f)
                    .Bold()
                    .Color(UnityEngine.Color.white)
                    .Align(TextAlignmentOptions.Center);
                _caption.FillParent();
            }

            Height(showPercent ? 4.4f : 2.2f);
            ExpandWidth();
            RegisterTheme(ApplyTheme);
        }

        /// <summary>Updates progress (<c>0..1</c>) and optional custom caption.</summary>
        public XcProgressBar SetProgress(float progress, string? customLabel = null)
        {
            _progress = XcUiMath.Clamp01(progress);
            _fillRect.anchorMax = new Vector2(_progress, 1f);
            if (_caption != null)
            {
                _caption.Text = customLabel ?? $"{Mathf.RoundToInt(_progress * 100f)}%";
            }

            return this;
        }

        /// <summary>Binds progress reactively to an <see cref="XcState{T}"/> (<c>0..1</c>).</summary>
        public XcProgressBar Bind(XcState<float> state)
        {
            void Apply(float v) => SetProgress(v);
            state.Changed += Apply;
            RegisterCleanup(() => state.Changed -= Apply);
            Apply(state.Value);
            return this;
        }

        private void ApplyTheme(XcPalette p)
        {
            _track.color = XcPalette.WithAlpha(p.ControlBg, 0.95f);
            Color c = _variant switch
            {
                XcBadgeVariant.Accent => p.AccentPrimary,
                XcBadgeVariant.Success => p.Success,
                XcBadgeVariant.Warning => p.Warning,
                XcBadgeVariant.Danger => p.Danger,
                XcBadgeVariant.Info => p.Info,
                _ => p.TextSecondary,
            };
            ClearGradient(_fill, c);
        }
    }

    /// <summary>Compact KPI metric tile (label + big value + optional accent bar) for Results and Dashboards.</summary>
    public sealed class XcStatTile : XcElement
    {
        private readonly ImageView _bg;
        private readonly ImageView _border;
        private readonly XcText _valueText;
        private readonly XcText _labelText;
        private Func<XcPalette, Color> _accentSelector;

        /// <summary>Creates a stat tile.</summary>
        public XcStatTile(string label, string value, Func<XcPalette, Color>? accent = null, Transform? parent = null)
            : base("XcStatTile", parent)
        {
            _accentSelector = accent ?? (p => p.AccentSecondary);
            _bg = CreateImageView(GameObject, XcUiAssets.GetRoundedRect(XcRadius.Md), UnityEngine.Color.white, Image.Type.Sliced);

            var borderGo = new GameObject("Border", typeof(RectTransform));
            borderGo.layer = 5;
            borderGo.transform.SetParent(Rect, false);
            var brt = (RectTransform)borderGo.transform;
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            borderGo.AddComponent<LayoutElement>().ignoreLayout = true;
            _border = CreateImageView(borderGo, XcUiAssets.GetRoundedOutline(XcRadius.Md), UnityEngine.Color.white, Image.Type.Sliced);

            VerticalLayoutGroup vlg = GameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(2, 2, 1, 1);
            vlg.spacing = 0.2f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            _valueText = new XcText(value, XcTextStyle.Title, Rect).Align(TextAlignmentOptions.Midline);
            _labelText = new XcText(label, XcTextStyle.Caption, Rect).Align(TextAlignmentOptions.Midline);

            Height(10.2f);
            Layout.minHeight = 10.2f;
            Layout.flexibleHeight = 0f;
            ExpandWidth();
            RegisterTheme(ApplyTheme);
        }

        /// <summary>Updates the displayed metric value.</summary>
        public XcStatTile SetValue(string value)
        {
            _valueText.Text = value;
            return this;
        }

        private void ApplyTheme(XcPalette p)
        {
            Color accent = _accentSelector(p);
            _bg.color = p.ControlBg;
            _border.color = p.Border;
            _valueText.Color(accent);
            _labelText.Color(p.TextMuted);
        }
    }
}
