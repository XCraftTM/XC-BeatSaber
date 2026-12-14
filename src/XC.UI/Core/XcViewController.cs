#nullable enable
using System;
using HMUI;
using UnityEngine;
using UnityEngine.UI;
using XC.UI.Components;
using XC.UI.Layout;
using XC.UI.Overlays;
using Zenject;

namespace XC.UI.Core
{
    /// <summary>
    /// Base <see cref="HMUI.ViewController"/> for all XC.UI screens — 100% BSML-free.
    /// Automatically builds a top-anchored root <see cref="XcVStack"/> on first activation and
    /// provides one-line helpers for modals, confirm dialogs, VR keyboard, and toast banners.
    /// </summary>
    public abstract class XcViewController : ViewController
    {
        private static readonly System.Collections.Generic.List<XcViewController> ActiveControllers =
            new System.Collections.Generic.List<XcViewController>();

        /// <summary>Raised whenever an XC.UI view controller becomes active (used by global error modal routing).</summary>
        public static event Action<XcViewController>? AnyViewActivated;

        private XcVStack? _root;
        private XcToastHost? _toastHost;

        [Inject]
        private void InjectPlatformHelper([InjectOptional] IVRPlatformHelper? platformHelper)
        {
            if (platformHelper != null)
            {
                XcScrollArea.RegisterPlatformHelper(platformHelper);
            }
        }

        /// <summary>
        /// Returns the best currently active <see cref="XcViewController"/> to host a floating modal,
        /// preferring the Center screen over Left/Right side screens.
        /// </summary>
        public static XcViewController? GetPreferredModalHost()
        {
            XcViewController? fallback = null;
            for (int i = ActiveControllers.Count - 1; i >= 0; i--)
            {
                XcViewController vc = ActiveControllers[i];
                if (vc == null || !vc.isActivated || !vc.gameObject.activeInHierarchy)
                {
                    continue;
                }

                if (!vc.IsLeftScreen && !vc.IsRightScreen)
                {
                    return vc;
                }

                fallback ??= vc;
            }

            return fallback;
        }

        /// <summary>Top-anchored root stack filling this view controller's screen.</summary>
        protected XcVStack Root => _root!;

        /// <summary>
        /// Automatic horizontal gutter (in UI units) added on the inner edge of Beat Saber's
        /// Left and Right curved screens so side panels have comfortable breathing room away
        /// from the Center screen. Override to customize (0 = edge-to-edge).
        /// </summary>
        protected virtual float SideScreenGutter => 18f;

        /// <summary>True when this view controller is mounted on Beat Saber's Left screen.</summary>
        protected bool IsLeftScreen =>
            screen != null && screen.name.IndexOf("Left", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>True when this view controller is mounted on Beat Saber's Right screen.</summary>
        protected bool IsRightScreen =>
            screen != null && screen.name.IndexOf("Right", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>
        /// Safe inner content width for whichever Beat Saber screen (Left, Center, or Right)
        /// this view controller is currently mounted on, accounting for <see cref="SideScreenGutter"/>.
        /// </summary>
        protected float SafeContentWidth
        {
            get
            {
                float w = rectTransform != null ? rectTransform.rect.width : 0f;
                float gutter = (IsLeftScreen || IsRightScreen) ? SideScreenGutter : 0f;
                return w > 20f ? Mathf.Max(56f, w - gutter - 6f) : 104f;
            }
        }

        /// <summary>Override to declaratively build this screen's UI once on first activation.</summary>
        protected abstract void BuildUi(XcVStack root);

        /// <summary>Optional hook called every time the screen activates (after <see cref="BuildUi"/>).</summary>
        protected virtual void OnActivated(bool firstActivation)
        {
        }

        /// <summary>Optional hook called when the screen deactivates.</summary>
        protected virtual void OnDeactivated()
        {
        }

        /// <inheritdoc />
        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            base.DidActivate(firstActivation, addedToHierarchy, screenSystemEnabling);
            if (firstActivation)
            {
                _root = new XcVStack(rectTransform, "XcPageRoot")
                    .Spacing(2f)
                    .Padding(0, 0, 2, 0)
                    .Align(TextAnchor.UpperCenter)
                    .ExpandChildren(width: false, height: false);
                _root.FillParent();
                ApplySideScreenGutter();

                _toastHost = gameObject.AddComponent<XcToastHost>();
                BuildUi(_root);
                RebuildAllLayouts();
            }

            ApplySideScreenGutter();
            StartCoroutine(RebuildNextFrame());
            ActiveControllers.Remove(this);
            ActiveControllers.Add(this);
            OnActivated(firstActivation);
            AnyViewActivated?.Invoke(this);
        }

        private void ApplySideScreenGutter()
        {
            if (_root == null)
            {
                return;
            }

            float leftInset = IsRightScreen ? SideScreenGutter : 0f;
            float rightInset = IsLeftScreen ? SideScreenGutter : 0f;
            _root.Rect.offsetMin = new Vector2(leftInset, 0f);
            _root.Rect.offsetMax = new Vector2(-rightInset, 0f);
        }

        /// <summary>Forces TMP mesh updates and full bottom-up layout recalculation for this screen.</summary>
        public void RebuildAllLayouts()
        {
            if (_root == null)
            {
                return;
            }

            foreach (TMPro.TMP_Text tmp in _root.GameObject.GetComponentsInChildren<TMPro.TMP_Text>(includeInactive: false))
            {
                tmp.ForceMeshUpdate(ignoreActiveState: false, forceTextReparsing: false);
            }

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_root.Rect);
        }

        private System.Collections.IEnumerator RebuildNextFrame()
        {
            yield return null;
            RebuildAllLayouts();
        }

        /// <inheritdoc />
        protected override void DidDeactivate(bool removedFromHierarchy, bool screenSystemDisabling)
        {
            ActiveControllers.Remove(this);
            OnDeactivated();
            base.DidDeactivate(removedFromHierarchy, screenSystemDisabling);
        }

        /// <inheritdoc />
        protected override void OnDestroy()
        {
            ActiveControllers.Remove(this);
            base.OnDestroy();
        }

        private Transform OverlayHost => _root != null ? (Transform)_root.Rect : rectTransform;

        /// <summary>Opens a custom floating modal anchored to this screen's guttered content bounds.</summary>
        public XcModal ShowModal(string title, float width = 76f, Assets.XcIconId icon = Assets.XcIconId.None, bool closeOnBackdropClick = true) =>
            new XcModal(OverlayHost, title, width, icon, closeOnBackdropClick);

        /// <summary>Opens a styled confirmation modal anchored to this screen's guttered content bounds.</summary>
        public XcModal ShowConfirm(string title, string message, string confirmLabel, Action onConfirm, bool destructive = false) =>
            XcConfirmDialog.Show(OverlayHost, title, message, confirmLabel, onConfirm, destructive);

        /// <summary>Opens a structured error modal with an XC error code badge anchored to this screen.</summary>
        public XcModal ShowError(string errorCode, string title, string message, string? hint = null, Action? onDismiss = null) =>
            XcErrorModal.Show(OverlayHost, errorCode, title, message, hint, onDismiss);

        /// <summary>Opens XC.UI's built-in VR QWERTY keyboard modal anchored to this screen's guttered content bounds.</summary>
        public XcModal ShowKeyboard(string title, string initialValue, int maxLength, Action<string> onSubmit) =>
            XcKeyboardModal.Show(OverlayHost, title, initialValue, maxLength, onSubmit);

        /// <summary>Displays a non-blocking floating toast notification at the bottom of this screen.</summary>
        public void ShowToast(string message, XcBadgeVariant variant = XcBadgeVariant.Info, float durationSeconds = 2.6f) =>
            _toastHost?.Show(message, variant, durationSeconds);
    }
}
