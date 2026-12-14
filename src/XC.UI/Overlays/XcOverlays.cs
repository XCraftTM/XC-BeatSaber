#nullable enable
using System;
using System.Collections;
using HMUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using XC.UI.Assets;
using XC.UI.Components;
using XC.UI.Core;
using XC.UI.Layout;
using XC.UI.Math;
using XC.UI.Theme;

namespace XC.UI.Overlays
{
    /// <summary>
    /// Self-contained floating modal dialog anchored to a <see cref="ViewController"/> root,
    /// with dimmed backdrop, elevated glowing-border card, title bar, body slot, and footer buttons.
    /// Zero BSML dependency.
    /// </summary>
    public sealed class XcModal : XcElement
    {
        private readonly ImageView _backdrop;
        private readonly XcCard _dialog;
        private readonly XcVStack _body;
        private readonly XcHStack _footer;
        private Action? _onDismiss;

        /// <summary>Body container where arbitrary modal content is added.</summary>
        public XcVStack Body => _body;

        /// <summary>Footer horizontal row for dialog action buttons.</summary>
        public XcHStack Footer => _footer;

        /// <summary>Creates a floating modal overlay inside <paramref name="hostRoot"/>.</summary>
        public XcModal(
            Transform hostRoot,
            string title,
            float width = 76f,
            XcIconId icon = XcIconId.None,
            bool closeOnBackdropClick = true)
            : base("XcModalOverlay", hostRoot)
        {
            FillParent();
            IgnoreLayout();
            Rect.SetAsLastSibling();

            _backdrop = CreateImageView(GameObject, XcUiAssets.WhiteSquare, Color.black, Image.Type.Simple);
            _backdrop.raycastTarget = true;

            if (closeOnBackdropClick)
            {
                NoTransitionsButton bgBtn = GameObject.AddComponent<NoTransitionsButton>();
                bgBtn.targetGraphic = _backdrop;
                bgBtn.onClick.AddListener(Close);
            }

            // Center the dialog card cleanly
            VerticalLayoutGroup centerLayout = GameObject.AddComponent<VerticalLayoutGroup>();
            centerLayout.childAlignment = TextAnchor.MiddleCenter;
            centerLayout.childControlWidth = true;
            centerLayout.childControlHeight = true;
            centerLayout.childForceExpandWidth = false;
            centerLayout.childForceExpandHeight = false;

            _dialog = new XcCard(XcCardVariant.Elevated, XcRadius.Lg, Rect, "XcModalDialog")
                .Padding(4, 3)
                .Spacing(2.5f)
                .FitVertical();
            _dialog.Width(width);

            // Prevent clicks inside the card from passing through to the backdrop
            ImageView cardRay = _dialog.GameObject.GetComponent<ImageView>();
            if (cardRay != null)
            {
                cardRay.raycastTarget = true;
            }

            var closeBtn = new XcButton(string.Empty, XcButtonVariant.Ghost, XcButtonSize.Sm, XcIconId.Close)
                .OnClick(Close);
            closeBtn.Size(5.5f, 5.5f);

            _dialog.Header(title, icon, closeBtn);
            _dialog.Add(new XcDivider());

            _body = new XcVStack(_dialog.Rect, "ModalBody")
                .Spacing(2f)
                .ExpandChildren(width: true, height: false);
            _body.ExpandWidth();

            _footer = new XcHStack(_dialog.Rect, "ModalFooter")
                .Spacing(2f)
                .Align(TextAnchor.MiddleRight);
            _footer.Height(7.8f);
            _footer.ExpandWidth();

            RegisterTheme(ApplyTheme);
        }

        /// <summary>Registers a callback invoked when the modal is dismissed.</summary>
        public XcModal OnDismiss(Action onDismiss)
        {
            _onDismiss = onDismiss;
            return this;
        }

        /// <summary>Adds content elements into the modal body.</summary>
        public XcModal AddBody(params XcElement?[] elements)
        {
            _body.Add(elements);
            return this;
        }

        /// <summary>Adds action buttons into the modal footer.</summary>
        public XcModal AddFooter(params XcElement?[] elements)
        {
            _footer.Add(elements);
            return this;
        }

        /// <summary>Closes and destroys the modal overlay.</summary>
        public void Close()
        {
            Action? cb = _onDismiss;
            _onDismiss = null;
            if (GameObject != null)
            {
                UnityEngine.Object.Destroy(GameObject);
            }

            cb?.Invoke();
        }

        private void ApplyTheme(XcPalette p) => _backdrop.color = p.OverlayDim;
    }

    /// <summary>One-line confirmation dialog builder (Info / Warning / Danger).</summary>
    public static class XcConfirmDialog
    {
        /// <summary>Presents a styled confirmation modal over <paramref name="hostRoot"/>.</summary>
        public static XcModal Show(
            Transform hostRoot,
            string title,
            string message,
            string confirmLabel,
            Action onConfirm,
            bool destructive = false,
            string cancelLabel = "Cancel")
        {
            XcModal modal = new XcModal(
                hostRoot,
                title,
                width: 72f,
                icon: destructive ? XcIconId.Warning : XcIconId.Info);

            var msgText = new XcText(message, XcTextStyle.Body)
                .Wrap()
                .Align(TextAlignmentOptions.TopLeft);
            msgText.ExpandWidth();

            var cancelBtn = new XcButton(cancelLabel, XcButtonVariant.Secondary, XcButtonSize.Md)
                .OnClick(modal.Close);
            cancelBtn.Width(22f);

            var confirmBtn = new XcButton(
                    confirmLabel,
                    destructive ? XcButtonVariant.Danger : XcButtonVariant.Primary,
                    XcButtonSize.Md,
                    destructive ? XcIconId.Warning : XcIconId.Check)
                .OnClick(() =>
                {
                    modal.Close();
                    onConfirm();
                });
            confirmBtn.Width(26f);

            modal.AddBody(msgText);
            modal.AddFooter(new XcSpacer(), cancelBtn, confirmBtn);
            return modal;
        }
    }

    /// <summary>
    /// Full clean-room VR QWERTY keyboard modal with Shift, numbers, symbols, Backspace, Clear,
    /// Space, live preview bar, and max-length clamping. Completely BSML-free.
    /// </summary>
    public static class XcKeyboardModal
    {
        private static readonly string[] RowNumbers = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0" };
        private static readonly string[] RowTop = { "q", "w", "e", "r", "t", "y", "u", "i", "o", "p" };
        private static readonly string[] RowMid = { "a", "s", "d", "f", "g", "h", "j", "k", "l", "-" };
        private static readonly string[] RowBot = { "z", "x", "c", "v", "b", "n", "m", ".", "_", "/" };

        /// <summary>Opens the built-in VR keyboard modal over <paramref name="hostRoot"/>.</summary>
        public static XcModal Show(
            Transform hostRoot,
            string title,
            string initialValue,
            int maxLength,
            Action<string> onSubmit)
        {
            string buffer = initialValue ?? string.Empty;
            bool upper = false;

            XcModal modal = new XcModal(hostRoot, title, width: 92f, icon: XcIconId.Keyboard, closeOnBackdropClick: false);

            var previewCard = new XcCard(XcCardVariant.Default, XcRadius.Sm)
                .Padding(3, 1);
            previewCard.Height(7.2f);
            previewCard.ExpandWidth();

            var previewText = new XcText(string.Empty, XcTextStyle.Subtitle).Align(TextAlignmentOptions.MidlineLeft);
            previewText.ExpandWidth();
            previewCard.Add(previewText);

            void RefreshPreview()
            {
                string safe = XcUiMath.EscapeRichText(buffer);
                previewText.Text = string.IsNullOrEmpty(safe) ? "<color=#7482A6>Type below...</color>" : safe + "<color=#00D4FF>|</color>";
            }

            void Append(string ch)
            {
                if (maxLength > 0 && buffer.Length >= maxLength)
                {
                    return;
                }

                buffer += upper ? ch.ToUpperInvariant() : ch;
                RefreshPreview();
            }

            var letterButtons = new System.Collections.Generic.List<(XcButton Btn, string Raw)>();

            XcHStack BuildRow(string[] keys, bool trackCase)
            {
                var row = new XcHStack().Spacing(1f).ExpandChildren(width: true, height: false);
                row.Height(6.4f);
                row.ExpandWidth();

                foreach (string key in keys)
                {
                    string k = key;
                    var btn = new XcButton(k, XcButtonVariant.Secondary, XcButtonSize.Sm)
                        .OnClick(() => Append(k));
                    btn.Height(6.2f);
                    if (trackCase)
                    {
                        letterButtons.Add((btn, k));
                    }

                    row.Add(btn);
                }

                return row;
            }

            var shiftBtn = new XcButton("SHIFT", XcButtonVariant.Outline, XcButtonSize.Sm);
            shiftBtn.Size(16f, 6.4f);
            shiftBtn.OnClick(() =>
            {
                upper = !upper;
                shiftBtn.Variant(upper ? XcButtonVariant.Primary : XcButtonVariant.Outline);
                foreach ((XcButton btn, string raw) in letterButtons)
                {
                    btn.SetText(upper ? raw.ToUpperInvariant() : raw);
                }
            });

            var spaceBtn = new XcButton("SPACE", XcButtonVariant.Secondary, XcButtonSize.Sm)
                .OnClick(() => Append(" "));
            spaceBtn.Height(6.4f);
            spaceBtn.ExpandWidth();

            var bkspBtn = new XcButton("DEL", XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.ChevronLeft)
                .OnClick(() =>
                {
                    if (buffer.Length > 0)
                    {
                        buffer = buffer.Substring(0, buffer.Length - 1);
                        RefreshPreview();
                    }
                });
            bkspBtn.Size(15f, 6.4f);

            var clearBtn = new XcButton("CLR", XcButtonVariant.Danger, XcButtonSize.Sm, XcIconId.Trash)
                .OnClick(() =>
                {
                    buffer = string.Empty;
                    RefreshPreview();
                });
            clearBtn.Size(14f, 6.4f);

            var actionRow = new XcHStack().Spacing(1.2f);
            actionRow.Height(6.6f);
            actionRow.ExpandWidth();
            actionRow.Add(shiftBtn, spaceBtn, bkspBtn, clearBtn);

            modal.AddBody(
                previewCard,
                BuildRow(RowNumbers, trackCase: false),
                BuildRow(RowTop, trackCase: true),
                BuildRow(RowMid, trackCase: true),
                BuildRow(RowBot, trackCase: true),
                actionRow);

            var cancelBtn = new XcButton("Cancel", XcButtonVariant.Secondary, XcButtonSize.Md).OnClick(modal.Close);
            cancelBtn.Width(22f);
            var okBtn = new XcButton("Apply", XcButtonVariant.Primary, XcButtonSize.Md, XcIconId.Check)
                .OnClick(() =>
                {
                    string result = buffer;
                    modal.Close();
                    onSubmit(result);
                });
            okBtn.Width(24f);

            modal.AddFooter(new XcSpacer(), cancelBtn, okBtn);
            RefreshPreview();
            return modal;
        }
    }

    /// <summary>Non-blocking floating toast notification banner anchored at the bottom of a screen.</summary>
    public sealed class XcToastHost : MonoBehaviour
    {
        private XcCard? _activeToast;
        private Coroutine? _hideRoutine;

        /// <summary>Shows a floating toast message that dismisses automatically.</summary>
        public void Show(string message, XcBadgeVariant variant = XcBadgeVariant.Info, float durationSeconds = 2.6f)
        {
            if (_hideRoutine != null)
            {
                StopCoroutine(_hideRoutine);
                _hideRoutine = null;
            }

            if (_activeToast != null)
            {
                Destroy(_activeToast.GameObject);
                _activeToast = null;
            }

            XcCardVariant cardVariant = variant switch
            {
                XcBadgeVariant.Success => XcCardVariant.Success,
                XcBadgeVariant.Danger => XcCardVariant.Danger,
                XcBadgeVariant.Accent => XcCardVariant.Accent,
                _ => XcCardVariant.Elevated,
            };

            XcIconId icon = variant switch
            {
                XcBadgeVariant.Success => XcIconId.Check,
                XcBadgeVariant.Danger => XcIconId.Warning,
                XcBadgeVariant.Warning => XcIconId.Warning,
                _ => XcIconId.Info,
            };

            _activeToast = new XcCard(cardVariant, XcRadius.Pill, transform, "XcToast")
                .Padding(4, 1)
                .Align(TextAnchor.MiddleCenter);
            _activeToast.IgnoreLayout();
            _activeToast.Rect.anchorMin = new Vector2(0.5f, 0f);
            _activeToast.Rect.anchorMax = new Vector2(0.5f, 0f);
            _activeToast.Rect.pivot = new Vector2(0.5f, 0f);
            _activeToast.Rect.anchoredPosition = new Vector2(0f, 3.5f);
            _activeToast.Size(68f, 6.8f);
            _activeToast.Rect.SetAsLastSibling();

            var row = new XcHStack(_activeToast.Rect, "ToastRow")
                .Spacing(2f)
                .Align(TextAnchor.MiddleCenter);
            row.Add(
                new XcIcon(icon, 3.4f).Color(p => variant switch
                {
                    XcBadgeVariant.Success => p.Success,
                    XcBadgeVariant.Danger => p.Danger,
                    XcBadgeVariant.Warning => p.Warning,
                    _ => p.AccentSecondary,
                }),
                new XcText(message, XcTextStyle.Label).Align(TextAlignmentOptions.Center));

            _hideRoutine = StartCoroutine(AutoHide(durationSeconds));
        }

        private IEnumerator AutoHide(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            if (_activeToast != null)
            {
                Destroy(_activeToast.GameObject);
                _activeToast = null;
            }

            _hideRoutine = null;
        }
    }
}
