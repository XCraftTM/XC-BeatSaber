#nullable enable
using System;
using System.Collections.Generic;
using HMUI;
using UnityEngine;
using UnityEngine.UI;
using XC.UI.Assets;
using XC.UI.Theme;

namespace XC.UI.Core
{
    /// <summary>
    /// Lightweight reactive state box for declarative two-way bindings in XC.UI.
    /// </summary>
    public sealed class XcState<T>
    {
        private T _value;

        /// <summary>Creates a state container with an initial value.</summary>
        public XcState(T initialValue) => _value = initialValue;

        /// <summary>Raised whenever <see cref="Value"/> changes.</summary>
        public event Action<T>? Changed;

        /// <summary>Current value; assigning a different value notifies all bound UI controls.</summary>
        public T Value
        {
            get => _value;
            set
            {
                if (EqualityComparer<T>.Default.Equals(_value, value))
                {
                    return;
                }

                _value = value;
                Changed?.Invoke(_value);
            }
        }

        /// <summary>Updates the stored value without notifying listeners.</summary>
        public void SetSilent(T value) => _value = value;

        /// <summary>Implicitly reads the current value.</summary>
        public static implicit operator T(XcState<T> state) => state.Value;
    }

    /// <summary>
    /// Internal lifecycle bridge attached to an <see cref="XcElement"/> GameObject so theme callbacks
    /// and state subscriptions automatically unsubscribe when the Unity object is destroyed.
    /// </summary>
    internal sealed class XcLifecycleHook : MonoBehaviour
    {
        private readonly List<Action<XcPalette>> _themeCallbacks = new List<Action<XcPalette>>(2);
        private readonly List<Action> _cleanupActions = new List<Action>(2);
        private bool _subscribed;

        public void AddThemeCallback(Action<XcPalette> callback)
        {
            _themeCallbacks.Add(callback);
            if (!_subscribed)
            {
                _subscribed = true;
                XcThemeManager.ThemeChanged += OnThemeChanged;
            }

            callback(XcThemeManager.Current);
        }

        public void AddCleanup(Action cleanup) => _cleanupActions.Add(cleanup);

        private void OnThemeChanged(XcPalette palette)
        {
            foreach (Action<XcPalette> cb in _themeCallbacks)
            {
                cb(palette);
            }
        }

        private void OnDestroy()
        {
            if (_subscribed)
            {
                XcThemeManager.ThemeChanged -= OnThemeChanged;
                _subscribed = false;
            }

            foreach (Action cleanup in _cleanupActions)
            {
                cleanup();
            }

            _themeCallbacks.Clear();
            _cleanupActions.Clear();
        }
    }

    /// <summary>
    /// Base class of every XC.UI visual element. Wraps a Unity <see cref="GameObject"/> and
    /// <see cref="RectTransform"/> with a fluent, auto-layout-friendly API and automatic live theming.
    /// </summary>
    public abstract class XcElement
    {
        private LayoutElement? _layoutElement;
        private CanvasGroup? _canvasGroup;
        private XcLifecycleHook? _lifecycle;

        /// <summary>Underlying Unity <see cref="GameObject"/>.</summary>
        public GameObject GameObject { get; }

        /// <summary>Underlying <see cref="RectTransform"/>.</summary>
        public RectTransform Rect { get; }

        /// <summary>Creates a new UI element GameObject with a <see cref="RectTransform"/>.</summary>
        protected XcElement(string name, Transform? parent = null)
        {
            GameObject = new GameObject(name, typeof(RectTransform));
            GameObject.layer = 5; // UI layer
            Rect = (RectTransform)GameObject.transform;
            if (parent != null)
            {
                Rect.SetParent(parent, worldPositionStays: false);
            }

            Rect.localScale = Vector3.one;
            Rect.localPosition = Vector3.zero;
            Rect.localRotation = Quaternion.identity;
        }

        /// <summary>Gets or creates the <see cref="LayoutElement"/> for this element.</summary>
        public LayoutElement Layout => _layoutElement ??= GameObject.GetComponent<LayoutElement>() ?? GameObject.AddComponent<LayoutElement>();

        /// <summary>Gets or creates the <see cref="CanvasGroup"/> for opacity/interactable control.</summary>
        public CanvasGroup Group => _canvasGroup ??= GameObject.GetComponent<CanvasGroup>() ?? GameObject.AddComponent<CanvasGroup>();

        /// <summary>Internal lifecycle hook for automatic theme and binding teardown.</summary>
        internal XcLifecycleHook Lifecycle => _lifecycle ??= GameObject.GetComponent<XcLifecycleHook>() ?? GameObject.AddComponent<XcLifecycleHook>();

        /// <summary>Registers a callback that runs immediately and whenever the active XC theme changes.</summary>
        protected void RegisterTheme(Action<XcPalette> apply) => Lifecycle.AddThemeCallback(apply);

        /// <summary>Registers a cleanup action invoked automatically when this element is destroyed.</summary>
        protected void RegisterCleanup(Action cleanup) => Lifecycle.AddCleanup(cleanup);

        /// <summary>Applies <paramref name="configure"/> to this element and returns it for fluent chaining.</summary>
        public T With<T>(Action<T> configure) where T : XcElement
        {
            configure((T)this);
            return (T)this;
        }

        /// <summary>Sets the underlying GameObject name (helpful in hierarchy inspection).</summary>
        public XcElement Name(string name)
        {
            GameObject.name = name;
            return this;
        }

        /// <summary>Sets preferred width and height in Beat Saber UI units.</summary>
        public XcElement Size(float width, float height)
        {
            Layout.preferredWidth = width;
            Layout.preferredHeight = height;
            Rect.sizeDelta = new Vector2(width, height);
            return this;
        }

        /// <summary>Sets preferred width in UI units.</summary>
        public XcElement Width(float width)
        {
            Layout.preferredWidth = width;
            Rect.sizeDelta = new Vector2(width, Rect.sizeDelta.y);
            return this;
        }

        /// <summary>Sets preferred height in UI units.</summary>
        public XcElement Height(float height)
        {
            Layout.preferredHeight = height;
            Rect.sizeDelta = new Vector2(Rect.sizeDelta.x, height);
            return this;
        }

        /// <summary>Sets minimum width and height constraints.</summary>
        public XcElement MinSize(float minWidth, float minHeight)
        {
            Layout.minWidth = minWidth;
            Layout.minHeight = minHeight;
            return this;
        }

        /// <summary>Sets flexible layout weights (<c>0</c> = hug preferred size, <c>1</c> = fill remaining space).</summary>
        public XcElement Flexible(float width = -1f, float height = -1f)
        {
            if (width >= 0f)
            {
                Layout.flexibleWidth = width;
            }

            if (height >= 0f)
            {
                Layout.flexibleHeight = height;
            }

            return this;
        }

        /// <summary>Expands horizontally to fill available space in a parent layout group.</summary>
        public virtual XcElement ExpandWidth()
        {
            Layout.flexibleWidth = 1f;
            return this;
        }

        /// <summary>Expands vertically to fill available space in a parent layout group.</summary>
        public XcElement ExpandHeight()
        {
            Layout.flexibleHeight = 1f;
            return this;
        }

        /// <summary>Excludes this element from parent layout groups (for overlays/badges).</summary>
        public XcElement IgnoreLayout(bool ignore = true)
        {
            Layout.ignoreLayout = ignore;
            return this;
        }

        /// <summary>Stretches this element's <see cref="RectTransform"/> to fill its parent completely.</summary>
        public XcElement FillParent(float inset = 0f)
        {
            Rect.anchorMin = Vector2.zero;
            Rect.anchorMax = Vector2.one;
            Rect.pivot = new Vector2(0.5f, 0.5f);
            Rect.offsetMin = new Vector2(inset, inset);
            Rect.offsetMax = new Vector2(-inset, -inset);
            return this;
        }

        /// <summary>Shows or hides this element.</summary>
        public XcElement Visible(bool visible)
        {
            GameObject.SetActive(visible);
            return this;
        }

        /// <summary>Binds visibility reactively to an <see cref="XcState{T}"/>.</summary>
        public XcElement BindVisible(XcState<bool> state)
        {
            void Apply(bool v) => GameObject.SetActive(v);
            state.Changed += Apply;
            RegisterCleanup(() => state.Changed -= Apply);
            Apply(state.Value);
            return this;
        }

        /// <summary>Sets overall opacity via <see cref="CanvasGroup"/>.</summary>
        public XcElement Alpha(float alpha)
        {
            Group.alpha = alpha;
            return this;
        }

        /// <summary>Attaches a native Beat Saber <see cref="HoverHint"/> tooltip to this element.</summary>
        public XcElement Tooltip(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return this;
            }

            // Unity only dispatches IPointerEnter/Exit to HoverHint when a raycastTarget Graphic is present.
            Graphic? existingGraphic = GameObject.GetComponent<Graphic>();
            if (existingGraphic != null)
            {
                existingGraphic.raycastTarget = true;
            }
            else
            {
                ImageView hit = CreateImageView(GameObject, XcUiAssets.WhiteSquare, Color.clear, Image.Type.Simple);
                hit.raycastTarget = true;
            }

            HoverHint hint = GameObject.GetComponent<HoverHint>() ?? GameObject.AddComponent<HoverHint>();
            hint.text = text;
            HoverHintController? controller = XcUiAssets.HoverHintController;
            if (controller != null)
            {
                var field = typeof(HoverHint).GetField(
                    "_hoverHintController",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                field?.SetValue(hint, controller);
            }

            return this;
        }

        /// <summary>Triggers a layout rebuild on this element's transform hierarchy.</summary>
        public void RebuildLayout() => LayoutRebuilder.ForceRebuildLayoutImmediate(Rect);

        /// <summary>Creates a curved <see cref="ImageView"/> configured with Beat Saber's <c>UINoGlow</c> material.</summary>
        internal static ImageView CreateImageView(GameObject go, Sprite? sprite, Color color, Image.Type imageType = Image.Type.Sliced)
        {
            ImageView img = go.GetComponent<ImageView>() ?? go.AddComponent<ImageView>();
            img.material = XcUiAssets.NoGlowMaterial;
            img.sprite = sprite;
            img.type = imageType;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>Configures a horizontal or vertical 2-color gradient directly on an <see cref="ImageView"/>.</summary>
        internal static void ApplyGradient(ImageView img, Color start, Color end, bool horizontal = true)
        {
            img.color = Color.white;
            var type = typeof(ImageView);
            const System.Reflection.BindingFlags Flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            type.GetField("_gradient", Flags)?.SetValue(img, true);
            type.GetField("_color0", Flags)?.SetValue(img, start);
            type.GetField("_color1", Flags)?.SetValue(img, end);
            type.GetField("_gradientDirection", Flags)?.SetValue(img, horizontal ? ImageView.GradientDirection.Horizontal : ImageView.GradientDirection.Vertical);
            img.SetVerticesDirty();
        }

        /// <summary>Disables gradient rendering on an <see cref="ImageView"/> and restores a solid fill color.</summary>
        internal static void ClearGradient(ImageView img, Color solidColor)
        {
            const System.Reflection.BindingFlags Flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(ImageView).GetField("_gradient", Flags)?.SetValue(img, false);
            img.color = solidColor;
            img.SetVerticesDirty();
        }
    }
}
