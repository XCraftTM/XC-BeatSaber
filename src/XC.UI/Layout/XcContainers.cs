#nullable enable
using System;
using HMUI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using XC.UI.Assets;
using XC.UI.Components;
using XC.UI.Core;
using XC.UI.Theme;

namespace XC.UI.Layout
{
    /// <summary>Visual style variants for <see cref="XcCard"/>.</summary>
    public enum XcCardVariant
    {
        /// <summary>Standard dark surface with subtle border.</summary>
        Default,

        /// <summary>Elevated slightly brighter surface (nested cards, popovers).</summary>
        Elevated,

        /// <summary>Transparent fill with crisp outline border.</summary>
        Outlined,

        /// <summary>Brand accent glow surface with luminous border.</summary>
        Accent,

        /// <summary>Translucent dark glass surface.</summary>
        Glass,

        /// <summary>Positive green-tinted highlight card.</summary>
        Success,

        /// <summary>Destructive crimson-tinted alert card.</summary>
        Danger,
    }

    /// <summary>Base container for vertical and horizontal auto-layout stacks.</summary>
    public abstract class XcStackBase<TSelf> : XcElement where TSelf : XcStackBase<TSelf>
    {
        /// <summary>Underlying Unity <see cref="HorizontalOrVerticalLayoutGroup"/>.</summary>
        protected HorizontalOrVerticalLayoutGroup GroupLayout { get; }

        /// <summary>Creates a stack container and attaches its layout group.</summary>
        protected XcStackBase(string name, bool vertical, Transform? parent)
            : base(name, parent)
        {
            GroupLayout = vertical
                ? (HorizontalOrVerticalLayoutGroup)GameObject.AddComponent<VerticalLayoutGroup>()
                : GameObject.AddComponent<HorizontalLayoutGroup>();
            GroupLayout.childControlWidth = true;
            GroupLayout.childControlHeight = true;
            GroupLayout.childForceExpandWidth = false;
            GroupLayout.childForceExpandHeight = false;
            GroupLayout.spacing = XcSpacing.Sm;
        }

        /// <summary>Sets spacing between children in UI units.</summary>
        public TSelf Spacing(float spacing)
        {
            GroupLayout.spacing = spacing;
            return (TSelf)this;
        }

        /// <summary>Sets uniform padding on all four sides.</summary>
        public TSelf Padding(int all) => Padding(all, all, all, all);

        /// <summary>Sets horizontal and vertical padding.</summary>
        public TSelf Padding(int horizontal, int vertical) => Padding(horizontal, horizontal, vertical, vertical);

        /// <summary>Sets explicit padding for left, right, top, and bottom.</summary>
        public TSelf Padding(int left, int right, int top, int bottom)
        {
            GroupLayout.padding = new RectOffset(left, right, top, bottom);
            return (TSelf)this;
        }

        /// <summary>Sets child alignment inside the stack.</summary>
        public TSelf Align(TextAnchor alignment)
        {
            GroupLayout.childAlignment = alignment;
            return (TSelf)this;
        }

        /// <summary>Controls whether children are forced to expand along width/height.</summary>
        public TSelf ExpandChildren(bool width = false, bool height = false)
        {
            GroupLayout.childForceExpandWidth = width;
            GroupLayout.childForceExpandHeight = height;
            return (TSelf)this;
        }

        /// <summary>Configures a <see cref="ContentSizeFitter"/> on this stack.</summary>
        public TSelf FitContent(bool horizontal = false, bool vertical = true)
        {
            ContentSizeFitter fitter = GameObject.GetComponent<ContentSizeFitter>() ?? GameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = horizontal ? ContentSizeFitter.FitMode.PreferredSize : ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = vertical ? ContentSizeFitter.FitMode.PreferredSize : ContentSizeFitter.FitMode.Unconstrained;
            return (TSelf)this;
        }

        /// <summary>Parents one or more <see cref="XcElement"/> children into this stack.</summary>
        public TSelf Add(params XcElement?[] children)
        {
            foreach (XcElement? child in children)
            {
                if (child != null)
                {
                    child.Rect.SetParent(Rect, worldPositionStays: false);
                }
            }

            return (TSelf)this;
        }

        /// <summary>Destroys all children inside this stack.</summary>
        public TSelf ClearChildren()
        {
            for (int i = Rect.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.Destroy(Rect.GetChild(i).gameObject);
            }

            return (TSelf)this;
        }
    }

    /// <summary>Vertical auto-layout container (stacks children top-to-bottom).</summary>
    public sealed class XcVStack : XcStackBase<XcVStack>
    {
        /// <summary>Creates a vertical stack.</summary>
        public XcVStack(Transform? parent = null, string name = "XcVStack")
            : base(name, vertical: true, parent)
        {
            GroupLayout.childAlignment = TextAnchor.UpperCenter;
        }
    }

    /// <summary>Horizontal auto-layout container (arranges children left-to-right).</summary>
    public sealed class XcHStack : XcStackBase<XcHStack>
    {
        /// <summary>Creates a horizontal stack.</summary>
        public XcHStack(Transform? parent = null, string name = "XcHStack")
            : base(name, vertical: false, parent)
        {
            GroupLayout.childAlignment = TextAnchor.MiddleLeft;
        }
    }

    /// <summary>Fixed-column responsive grid layout container.</summary>
    public sealed class XcGrid : XcElement
    {
        private readonly GridLayoutGroup _grid;

        /// <summary>Creates a grid layout container.</summary>
        public XcGrid(int columns = 2, float cellWidth = 44f, float cellHeight = 12f, Transform? parent = null)
            : base("XcGrid", parent)
        {
            _grid = GameObject.AddComponent<GridLayoutGroup>();
            _grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            _grid.constraintCount = System.Math.Max(1, columns);
            _grid.cellSize = new Vector2(cellWidth, cellHeight);
            _grid.spacing = new Vector2(XcSpacing.Sm, XcSpacing.Sm);
            _grid.childAlignment = TextAnchor.UpperCenter;
        }

        /// <summary>Sets column count and cell dimensions.</summary>
        public XcGrid Columns(int count, float cellWidth, float cellHeight)
        {
            _grid.constraintCount = System.Math.Max(1, count);
            _grid.cellSize = new Vector2(cellWidth, cellHeight);
            return this;
        }

        /// <summary>Sets inter-cell spacing.</summary>
        public XcGrid Spacing(float x, float y)
        {
            _grid.spacing = new Vector2(x, y);
            return this;
        }

        /// <summary>Sets grid padding.</summary>
        public XcGrid Padding(int horizontal, int vertical)
        {
            _grid.padding = new RectOffset(horizontal, horizontal, vertical, vertical);
            return this;
        }

        /// <summary>Enables vertical content fitting so the grid grows to hug its rows.</summary>
        public XcGrid FitVertical()
        {
            ContentSizeFitter fitter = GameObject.GetComponent<ContentSizeFitter>() ?? GameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return this;
        }

        /// <summary>Adds child elements into the grid.</summary>
        public XcGrid Add(params XcElement?[] children)
        {
            foreach (XcElement? child in children)
            {
                if (child != null)
                {
                    child.Rect.SetParent(Rect, worldPositionStays: false);
                }
            }

            return this;
        }
    }

    /// <summary>
    /// Styled rounded container card with luminous border, 7 visual variants, optional header row,
    /// and built-in vertical auto-layout for its children.
    /// </summary>
    public sealed class XcCard : XcElement
    {
        private readonly ImageView _bg;
        private readonly ImageView _border;
        private readonly VerticalLayoutGroup _vlg;
        private XcCardVariant _variant;
        private XcRadius _radius;

        /// <summary>Creates a styled XC card container.</summary>
        public XcCard(
            XcCardVariant variant = XcCardVariant.Default,
            XcRadius radius = XcRadius.Md,
            Transform? parent = null,
            string name = "XcCard")
            : base(name, parent)
        {
            _variant = variant;
            _radius = radius;

            _bg = CreateImageView(GameObject, XcUiAssets.GetRoundedRect(radius), Color.white, Image.Type.Sliced);

            var borderGo = new GameObject("Border", typeof(RectTransform));
            borderGo.layer = 5;
            borderGo.transform.SetParent(Rect, false);
            var borderRt = (RectTransform)borderGo.transform;
            borderRt.anchorMin = Vector2.zero;
            borderRt.anchorMax = Vector2.one;
            borderRt.offsetMin = Vector2.zero;
            borderRt.offsetMax = Vector2.zero;
            borderGo.AddComponent<LayoutElement>().ignoreLayout = true;
            _border = CreateImageView(borderGo, XcUiAssets.GetRoundedOutline(radius), Color.white, Image.Type.Sliced);

            _vlg = GameObject.AddComponent<VerticalLayoutGroup>();
            _vlg.padding = new RectOffset(3, 3, 2, 2);
            _vlg.spacing = XcSpacing.Sm;
            _vlg.childAlignment = TextAnchor.UpperCenter;
            _vlg.childControlWidth = true;
            _vlg.childControlHeight = true;
            _vlg.childForceExpandWidth = true;
            _vlg.childForceExpandHeight = false;

            RegisterTheme(ApplyTheme);
        }

        /// <summary>Changes the card visual variant.</summary>
        public XcCard Variant(XcCardVariant variant)
        {
            _variant = variant;
            ApplyTheme(XcThemeManager.Current);
            return this;
        }

        /// <summary>Changes the card corner radius.</summary>
        public XcCard Radius(XcRadius radius)
        {
            _radius = radius;
            _bg.sprite = XcUiAssets.GetRoundedRect(radius);
            _border.sprite = XcUiAssets.GetRoundedOutline(radius);
            return this;
        }

        /// <summary>Sets internal spacing between card children.</summary>
        public XcCard Spacing(float spacing)
        {
            _vlg.spacing = spacing;
            return this;
        }

        /// <summary>Sets uniform card padding.</summary>
        public XcCard Padding(int all) => Padding(all, all, all, all);

        /// <summary>Sets horizontal and vertical card padding.</summary>
        public XcCard Padding(int horizontal, int vertical) => Padding(horizontal, horizontal, vertical, vertical);

        /// <summary>Sets explicit card padding.</summary>
        public XcCard Padding(int left, int right, int top, int bottom)
        {
            _vlg.padding = new RectOffset(left, right, top, bottom);
            return this;
        }

        /// <summary>Sets child alignment inside the card.</summary>
        public XcCard Align(TextAnchor alignment)
        {
            _vlg.childAlignment = alignment;
            return this;
        }

        /// <summary>Controls child width/height force-expansion inside the card.</summary>
        public XcCard ExpandChildren(bool width = true, bool height = false)
        {
            _vlg.childForceExpandWidth = width;
            _vlg.childForceExpandHeight = height;
            return this;
        }

        /// <summary>Makes the card hug its children vertically.</summary>
        public XcCard FitVertical()
        {
            ContentSizeFitter fitter = GameObject.GetComponent<ContentSizeFitter>() ?? GameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return this;
        }

        /// <summary>Adds a standardized card header row (optional icon, title, and trailing element).</summary>
        public XcCard Header(string title, XcIconId icon = XcIconId.None, XcElement? trailing = null)
        {
            var row = new XcHStack(Rect, "CardHeader")
                .Spacing(2f)
                .Align(TextAnchor.MiddleLeft);
            row.Height(4.8f);
            row.Layout.minHeight = 4.8f;
            row.Layout.flexibleHeight = 0f;
            row.ExpandWidth();

            if (icon != XcIconId.None)
            {
                row.Add(new XcIcon(icon, 3.8f).Color(p => p.AccentSecondary));
            }

            row.Add(new XcText(title, XcTextStyle.Subtitle).ExpandWidth());
            if (trailing != null)
            {
                row.Add(trailing);
            }

            return this;
        }

        /// <summary>Adds child elements inside this card.</summary>
        public XcCard Add(params XcElement?[] children)
        {
            foreach (XcElement? child in children)
            {
                if (child != null)
                {
                    child.Rect.SetParent(Rect, worldPositionStays: false);
                }
            }

            return this;
        }

        /// <summary>Destroys all content children (preserving the border overlay).</summary>
        public XcCard ClearChildren()
        {
            for (int i = Rect.childCount - 1; i >= 0; i--)
            {
                Transform child = Rect.GetChild(i);
                if (child.gameObject != _border.gameObject)
                {
                    UnityEngine.Object.Destroy(child.gameObject);
                }
            }

            return this;
        }

        private void ApplyTheme(XcPalette p)
        {
            switch (_variant)
            {
                case XcCardVariant.Elevated:
                    ClearGradient(_bg, p.SurfaceElevated);
                    _border.color = p.Border;
                    break;
                case XcCardVariant.Outlined:
                    ClearGradient(_bg, XcPalette.WithAlpha(p.Surface, 0.35f));
                    _border.color = p.BorderHighlight;
                    break;
                case XcCardVariant.Accent:
                    ClearGradient(_bg, p.SurfaceElevated);
                    _border.color = XcPalette.WithAlpha(p.AccentPrimary, 0.65f);
                    break;
                case XcCardVariant.Glass:
                    ClearGradient(_bg, XcPalette.WithAlpha(p.Canvas, 0.82f));
                    _border.color = XcPalette.WithAlpha(p.Border, p.Border.a * 1.1f);
                    break;
                case XcCardVariant.Success:
                    ClearGradient(_bg, XcPalette.WithAlpha(p.Success, 0.14f));
                    _border.color = XcPalette.WithAlpha(p.Success, 0.55f);
                    break;
                case XcCardVariant.Danger:
                    ClearGradient(_bg, XcPalette.WithAlpha(p.Danger, 0.14f));
                    _border.color = XcPalette.WithAlpha(p.Danger, 0.55f);
                    break;
                default:
                    ClearGradient(_bg, p.Surface);
                    _border.color = p.Border;
                    break;
            }
        }
    }

    /// <summary>Fixed or flexible spacer element for stack layouts.</summary>
    public sealed class XcSpacer : XcElement
    {
        /// <summary>Creates a flexible spacer (fills remaining space) when <paramref name="size"/> is 0, or a fixed gap otherwise.</summary>
        public XcSpacer(float size = 0f, Transform? parent = null)
            : base("XcSpacer", parent)
        {
            if (size > 0f)
            {
                Size(size, size);
            }
            else
            {
                Flexible(1f, 1f);
            }
        }
    }

    /// <summary>Subtle 1-unit horizontal separator line with optional centered section caption.</summary>
    public sealed class XcDivider : XcElement
    {
        private readonly ImageView _leftLine;
        private readonly ImageView? _rightLine;

        /// <summary>Creates a horizontal divider line, optionally with centered text.</summary>
        public XcDivider(string? label = null, Transform? parent = null)
            : base("XcDivider", parent)
        {
            HorizontalLayoutGroup hlg = GameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 2f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            _leftLine = CreateLine(Rect);

            if (!string.IsNullOrWhiteSpace(label))
            {
                new XcText(label!, XcTextStyle.Caption, Rect).Color(p => p.TextMuted);
                _rightLine = CreateLine(Rect);
                Height(3.6f);
            }
            else
            {
                Height(1.2f);
            }

            ExpandWidth();
            RegisterTheme(ApplyTheme);
        }

        private static ImageView CreateLine(RectTransform parent)
        {
            var go = new GameObject("Line", typeof(RectTransform));
            go.layer = 5;
            go.transform.SetParent(parent, false);
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.preferredHeight = 0.35f;
            le.minHeight = 0.35f;
            return CreateImageView(go, XcUiAssets.WhiteSquare, Color.white, Image.Type.Simple);
        }

        private void ApplyTheme(XcPalette p)
        {
            Color c = XcPalette.WithAlpha(p.Border, p.Border.a * 0.85f);
            _leftLine.color = c;
            if (_rightLine != null)
            {
                _rightLine.color = c;
            }
        }
    }

    /// <summary>
    /// Vanilla-faithful smooth masked vertical scroll container modeled after Beat Saber's native
    /// <see cref="HMUI.ScrollView"/>: supports VR thumbsticks and Gamepad D-pad via <see cref="IVRPlatformHelper"/>,
    /// smooth mouse-wheel scrolling, animated Up/Down page buttons with a live scroll position indicator,
    /// and optional <c>autoHeight</c> content hugging. Zero BSML dependency and never interferes with clicks/sliders.
    /// </summary>
    public sealed class XcScrollArea : XcElement
    {
        private static IVRPlatformHelper? _sharedPlatformHelper;
        private static float _lastPlatformLookupTime = -10f;

        private readonly XcVStack _content;
        private readonly ImageView _bg;
        private readonly ImageView _border;
        private readonly XcVStack _rail;
        private readonly XcButton _upButton;
        private readonly XcButton _downButton;
        private readonly ImageView _indicatorTrack;
        private readonly ImageView _indicatorThumb;
        private readonly XcSmoothScrollDriver _driver;

        /// <summary>Registers Beat Saber's active <see cref="IVRPlatformHelper"/> for native VR/gamepad thumbstick scrolling.</summary>
        public static void RegisterPlatformHelper(IVRPlatformHelper platformHelper)
        {
            if (platformHelper != null)
            {
                _sharedPlatformHelper = platformHelper;
            }
        }

        internal static IVRPlatformHelper? ResolvePlatformHelper()
        {
            if (_sharedPlatformHelper != null)
            {
                if (_sharedPlatformHelper is UnityEngine.Object uo && uo == null)
                {
                    _sharedPlatformHelper = null;
                }
                else
                {
                    return _sharedPlatformHelper;
                }
            }

            float now = Time.unscaledTime;
            if (now - _lastPlatformLookupTime < 1.5f)
            {
                return null;
            }

            _lastPlatformLookupTime = now;
            try
            {
                MonoBehaviour[] all = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>(includeInactive: true);
                IVRPlatformHelper? fallback = null;
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] is IVRPlatformHelper helper)
                    {
                        if (all[i].isActiveAndEnabled)
                        {
                            _sharedPlatformHelper = helper;
                            return helper;
                        }

                        fallback ??= helper;
                    }
                }

                _sharedPlatformHelper = fallback;
            }
            catch
            {
                // Keep mouse-wheel and button scrolling functional even if platform helper lookup fails.
            }

            return _sharedPlatformHelper;
        }

        /// <summary>Inner vertical stack where scrollable children are added.</summary>
        public XcVStack Content => _content;

        /// <summary>Creates a bounded scrollable area.</summary>
        public XcScrollArea(
            float height = 42f,
            bool showBackground = true,
            Transform? parent = null,
            bool autoHeight = false,
            bool alwaysShowRail = false)
            : base("XcScrollArea", parent)
        {
            _bg = CreateImageView(GameObject, XcUiAssets.GetRoundedRect(XcRadius.Md), Color.clear, Image.Type.Sliced);
            _bg.enabled = showBackground;

            var borderGo = new GameObject("Border", typeof(RectTransform));
            borderGo.layer = 5;
            borderGo.transform.SetParent(Rect, false);
            var borderRt = (RectTransform)borderGo.transform;
            borderRt.anchorMin = Vector2.zero;
            borderRt.anchorMax = Vector2.one;
            borderRt.offsetMin = Vector2.zero;
            borderRt.offsetMax = Vector2.zero;
            borderGo.AddComponent<LayoutElement>().ignoreLayout = true;
            _border = CreateImageView(borderGo, XcUiAssets.GetRoundedOutline(XcRadius.Md), Color.clear, Image.Type.Sliced);
            _border.enabled = showBackground;

            HorizontalLayoutGroup rootHlg = GameObject.AddComponent<HorizontalLayoutGroup>();
            rootHlg.padding = new RectOffset(2, 2, 2, 2);
            rootHlg.spacing = 1.5f;
            rootHlg.childControlWidth = true;
            rootHlg.childControlHeight = true;
            rootHlg.childForceExpandWidth = false;
            rootHlg.childForceExpandHeight = true;

            // Masked viewport
            var vpGo = new GameObject("Viewport", typeof(RectTransform));
            vpGo.layer = 5;
            vpGo.transform.SetParent(Rect, false);
            var vpRt = (RectTransform)vpGo.transform;
            LayoutElement vpLe = vpGo.AddComponent<LayoutElement>();
            vpLe.flexibleWidth = 1f;
            vpLe.flexibleHeight = 1f;
            vpGo.AddComponent<RectMask2D>();
            ImageView vpRay = CreateImageView(vpGo, XcUiAssets.WhiteSquare, Color.clear, Image.Type.Simple);
            vpRay.raycastTarget = true;

            // Content stack anchored to top, stretched horizontally to match viewport width
            _content = new XcVStack(vpRt, "ScrollContent")
                .Spacing(XcSpacing.Sm)
                .Padding(1, 1)
                .ExpandChildren(width: true, height: false)
                .FitContent(horizontal: false, vertical: true);
            _content.Rect.anchorMin = new Vector2(0f, 1f);
            _content.Rect.anchorMax = new Vector2(1f, 1f);
            _content.Rect.pivot = new Vector2(0.5f, 1f);
            _content.Rect.anchoredPosition = Vector2.zero;
            _content.Rect.sizeDelta = Vector2.zero;

            // Right-hand scroll rail: smooth Up/Down page buttons + vanilla-style vertical progress indicator
            _rail = new XcVStack(Rect, "ScrollRail")
                .Spacing(1.2f)
                .Align(TextAnchor.MiddleCenter);
            _rail.Width(5.5f);
            _rail.Layout.minWidth = 5.5f;
            _rail.Layout.flexibleWidth = 0f;

            _driver = GameObject.AddComponent<XcSmoothScrollDriver>();

            _upButton = new XcButton(string.Empty, XcButtonVariant.Ghost, XcButtonSize.Sm, XcIconId.ChevronUp)
                .OnClick(() => _driver.PageStep(-1));
            _upButton.Size(5.5f, 6.2f);

            // Vertical scroll indicator track + dynamic thumb
            var indicatorGo = new GameObject("ScrollIndicator", typeof(RectTransform));
            indicatorGo.layer = 5;
            indicatorGo.transform.SetParent(_rail.Rect, false);
            LayoutElement indLe = indicatorGo.AddComponent<LayoutElement>();
            indLe.minWidth = 1.3f;
            indLe.preferredWidth = 1.3f;
            indLe.flexibleWidth = 0f;
            indLe.flexibleHeight = 1f;
            _indicatorTrack = CreateImageView(indicatorGo, XcUiAssets.GetRoundedRect(XcRadius.Pill), Color.white, Image.Type.Sliced);

            var thumbGo = new GameObject("Thumb", typeof(RectTransform));
            thumbGo.layer = 5;
            thumbGo.transform.SetParent(indicatorGo.transform, false);
            var thumbRt = (RectTransform)thumbGo.transform;
            thumbRt.anchorMin = new Vector2(0f, 0f);
            thumbRt.anchorMax = new Vector2(1f, 1f);
            thumbRt.offsetMin = Vector2.zero;
            thumbRt.offsetMax = Vector2.zero;
            _indicatorThumb = CreateImageView(thumbGo, XcUiAssets.GetRoundedRect(XcRadius.Pill), Color.white, Image.Type.Sliced);

            _downButton = new XcButton(string.Empty, XcButtonVariant.Ghost, XcButtonSize.Sm, XcIconId.ChevronDown)
                .OnClick(() => _driver.PageStep(1));
            _downButton.Size(5.5f, 6.2f);

            _upButton.Rect.SetParent(_rail.Rect, false);
            indicatorGo.transform.SetParent(_rail.Rect, false);
            _downButton.Rect.SetParent(_rail.Rect, false);
            _upButton.Rect.SetSiblingIndex(0);
            indicatorGo.transform.SetSiblingIndex(1);
            _downButton.Rect.SetSiblingIndex(2);

            Height(height);
            ExpandWidth();

            if (!alwaysShowRail)
            {
                _rail.GameObject.SetActive(false);
            }

            _driver.Init(
                vpRt,
                _content.Rect,
                _rail.GameObject,
                _upButton,
                _downButton,
                thumbRt,
                Layout,
                height,
                autoHeight,
                alwaysShowRail);

            RegisterTheme(ApplyTheme);
        }

        /// <summary>Adds children directly into the scrollable content stack.</summary>
        public XcScrollArea Add(params XcElement?[] children)
        {
            _content.Add(children);
            return this;
        }

        /// <summary>Scrolls cleanly back to the top.</summary>
        public void ScrollToTop(bool animated = false) => _driver.ScrollToTop(animated);

        private void ApplyTheme(XcPalette p)
        {
            if (_bg.enabled)
            {
                ClearGradient(_bg, p.Surface);
                _border.color = p.Border;
            }

            _indicatorTrack.color = XcPalette.WithAlpha(p.ControlBg, 0.72f);
            _indicatorThumb.color = XcPalette.WithAlpha(p.AccentSecondary, 0.80f);
        }

        /// <summary>
        /// Drives vanilla Beat Saber <c>HMUI.ScrollView</c>-style smooth scrolling (damping rate 8,
        /// joystick scroll speed 60 units/s, 70% page button step, smooth mouse wheel, live thumb indicator,
        /// and automatic rail visibility / auto-height sizing).
        /// </summary>
        private sealed class XcSmoothScrollDriver : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IScrollHandler
        {
            private const float VerticalChrome = 4f; // Root HLG top + bottom padding (2 + 2)
            private const float SmoothRate = 8f; // Matches HMUI.ScrollView._smooth
            private const float JoystickScrollSpeed = 60f; // Matches HMUI.ScrollView._joystickScrollSpeed
            private const float PageStepNormalized = 0.70f; // Matches HMUI.ScrollView._pageStepNormalizedSize
            private const float MouseWheelStepUnits = 11f;

            private RectTransform? _viewport;
            private RectTransform? _content;
            private GameObject? _rail;
            private XcButton? _upButton;
            private XcButton? _downButton;
            private RectTransform? _thumbRect;
            private LayoutElement? _layout;

            private float _maxHeight;
            private bool _autoHeight;
            private bool _alwaysShowRail;
            private bool _railVisible;
            private bool _canScroll;
            private bool _hovered;

            private float _currentPos;
            private float _destinationPos;
            private float _lastContentH = -1f;
            private float _lastViewportW = -1f;
            private float _lastViewportH = -1f;
            private int _lastJoystickScrollFrame = -1;

            public void Init(
                RectTransform viewport,
                RectTransform content,
                GameObject rail,
                XcButton upButton,
                XcButton downButton,
                RectTransform thumbRect,
                LayoutElement layout,
                float maxHeight,
                bool autoHeight,
                bool alwaysShowRail)
            {
                _viewport = viewport;
                _content = content;
                _rail = rail;
                _upButton = upButton;
                _downButton = downButton;
                _thumbRect = thumbRect;
                _layout = layout;
                _maxHeight = maxHeight;
                _autoHeight = autoHeight;
                _alwaysShowRail = alwaysShowRail;
                _railVisible = rail.activeSelf;
            }

            public void ScrollToTop(bool animated)
            {
                _destinationPos = 0f;
                if (!animated)
                {
                    _currentPos = 0f;
                    ApplyContentPosition();
                }

                RefreshButtonsAndIndicator();
            }

            public void PageStep(int direction)
            {
                if (!_canScroll || _viewport == null)
                {
                    return;
                }

                float page = Mathf.Max(8f, _viewport.rect.height);
                SetDestination(_destinationPos + direction * page * PageStepNormalized);
            }

            public void OnPointerEnter(PointerEventData eventData) => _hovered = true;

            public void OnPointerExit(PointerEventData eventData) => _hovered = false;

            public void OnScroll(PointerEventData eventData)
            {
                if (!_canScroll)
                {
                    return;
                }

                // Avoid double-scrolling when XC.Gamepad already forwarded mouse wheel via IVRPlatformHelper.
                if (_lastJoystickScrollFrame == Time.frameCount)
                {
                    return;
                }

                float dy = eventData.scrollDelta.y;
                if (Mathf.Abs(dy) > 1e-4f)
                {
                    SetDestination(_destinationPos - dy * MouseWheelStepUnits);
                }
            }

            private void OnEnable()
            {
                _lastContentH = -1f;
                _lastViewportW = -1f;
                _lastViewportH = -1f;
            }

            private void OnDisable()
            {
                _hovered = false;
            }

            private void Update()
            {
                if (!_canScroll || _content == null || _viewport == null)
                {
                    return;
                }

                float dt = Time.unscaledDeltaTime;

                if (_hovered)
                {
                    IVRPlatformHelper? helper = ResolvePlatformHelper();
                    if (helper != null && helper.hasInputFocus)
                    {
                        Vector2 axis = helper.GetAnyJoystickMaxAxis();
                        if (Mathf.Abs(axis.y) > 0.04f)
                        {
                            _lastJoystickScrollFrame = Time.frameCount;
                            SetDestination(_destinationPos - axis.y * dt * JoystickScrollSpeed);
                        }
                    }
                }

                float diff = _destinationPos - _currentPos;
                if (Mathf.Abs(diff) > 0.02f)
                {
                    float t = 1f - Mathf.Exp(-SmoothRate * dt);
                    _currentPos = Mathf.Lerp(_currentPos, _destinationPos, t);
                    if (Mathf.Abs(_destinationPos - _currentPos) <= 0.04f)
                    {
                        _currentPos = _destinationPos;
                    }

                    ApplyContentPosition();
                    RefreshButtonsAndIndicator();
                }
            }

            private void LateUpdate()
            {
                if (_viewport == null || _content == null || _rail == null || _layout == null)
                {
                    return;
                }

                float contentH = _content.rect.height;
                float viewportW = _viewport.rect.width;
                float viewportH = _viewport.rect.height;
                if (contentH <= 0.1f)
                {
                    return;
                }

                if (Mathf.Abs(contentH - _lastContentH) < 0.2f
                    && Mathf.Abs(viewportW - _lastViewportW) < 0.2f
                    && Mathf.Abs(viewportH - _lastViewportH) < 0.2f)
                {
                    return;
                }

                _lastContentH = contentH;
                _lastViewportW = viewportW;
                _lastViewportH = viewportH;

                float neededTotalH = contentH + VerticalChrome;
                float effectiveLimit = _autoHeight ? _maxHeight : (viewportH + VerticalChrome);

                // Small hysteresis prevents rail toggle oscillation when narrowing wraps text onto one extra line.
                bool wantScroll = _railVisible
                    ? neededTotalH > effectiveLimit - 1.8f
                    : neededTotalH > effectiveLimit + 0.5f;

                _canScroll = wantScroll;
                bool changed = false;

                if (!_alwaysShowRail && wantScroll != _railVisible)
                {
                    _railVisible = wantScroll;
                    _rail.SetActive(wantScroll);
                    changed = true;
                }

                if (_autoHeight)
                {
                    float targetH = wantScroll ? _maxHeight : Mathf.Clamp(neededTotalH, 10f, _maxHeight);
                    if (Mathf.Abs(_layout.preferredHeight - targetH) > 0.25f)
                    {
                        _layout.preferredHeight = targetH;
                        _layout.minHeight = targetH;
                        changed = true;
                    }
                }

                // Re-clamp current scroll position against updated scrollable range.
                float maxScroll = GetScrollableSize();
                _destinationPos = Mathf.Clamp(_destinationPos, 0f, maxScroll);
                _currentPos = Mathf.Clamp(_currentPos, 0f, maxScroll);
                ApplyContentPosition();
                RefreshButtonsAndIndicator();

                if (changed)
                {
                    RectTransform? parentRt = transform.parent as RectTransform;
                    LayoutRebuilder.MarkLayoutForRebuild(parentRt != null ? parentRt : (RectTransform)transform);
                }
            }

            private float GetScrollableSize()
            {
                if (_content == null || _viewport == null)
                {
                    return 0f;
                }

                return Mathf.Max(0f, _content.rect.height - _viewport.rect.height);
            }

            private void SetDestination(float value)
            {
                _destinationPos = Mathf.Clamp(value, 0f, GetScrollableSize());
                RefreshButtonsAndIndicator();
            }

            private void ApplyContentPosition()
            {
                if (_content != null)
                {
                    _content.anchoredPosition = new Vector2(0f, _currentPos);
                }
            }

            private void RefreshButtonsAndIndicator()
            {
                float maxScroll = GetScrollableSize();
                bool scrollable = maxScroll > 0.25f;

                _upButton?.Interactable(scrollable && _destinationPos > 0.25f);
                _downButton?.Interactable(scrollable && _destinationPos < maxScroll - 0.25f);

                if (_thumbRect != null && _content != null && _viewport != null)
                {
                    float contentH = Mathf.Max(0.1f, _content.rect.height);
                    float pageRatio = scrollable ? Mathf.Clamp(_viewport.rect.height / contentH, 0.14f, 1f) : 1f;
                    float progress = scrollable ? Mathf.Clamp01(_currentPos / maxScroll) : 0f;
                    float topAnchor = 1f - progress * (1f - pageRatio);
                    float bottomAnchor = Mathf.Clamp01(topAnchor - pageRatio);

                    _thumbRect.anchorMin = new Vector2(0f, bottomAnchor);
                    _thumbRect.anchorMax = new Vector2(1f, topAnchor);
                    _thumbRect.offsetMin = Vector2.zero;
                    _thumbRect.offsetMax = Vector2.zero;
                }
            }
        }
    }
}
