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
        private readonly XcModalEntranceAnimator _entranceAnimator;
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
                bgBtn.onClick.AddListener(() =>
                {
                    XcUiAudio.PlayClick();
                    Close();
                });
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
                .Spacing(2.0f)
                .FitVertical();
            _dialog.Width(width);
            _dialog.Layout.minWidth = width;
            _dialog.Layout.flexibleWidth = 0f;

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

            _entranceAnimator = GameObject.AddComponent<XcModalEntranceAnimator>();
            RegisterTheme(ApplyTheme);
            _entranceAnimator.Play(_backdrop, _dialog.Rect, XcThemeManager.Current.OverlayDim);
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

        private void ApplyTheme(XcPalette p) => _entranceAnimator.SetTargetBackdropColor(p.OverlayDim);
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
    /// Styled error notification modal displaying a structured XC error code badge (e.g. <c>XC-1003</c>),
    /// clear title, wrapped description, optional recovery hint, and a single dismiss action.
    /// </summary>
    public static class XcErrorModal
    {
        /// <summary>Presents a structured error modal over <paramref name="hostRoot"/>.</summary>
        public static XcModal Show(
            Transform hostRoot,
            string errorCode,
            string title,
            string message,
            string? hint = null,
            Action? onDismiss = null,
            string dismissLabel = "OK")
        {
            XcModal modal = new XcModal(
                hostRoot,
                title,
                width: 82f,
                icon: XcIconId.Warning,
                closeOnBackdropClick: true);

            if (onDismiss != null)
            {
                modal.OnDismiss(onDismiss);
            }

            var metaRow = new XcHStack()
                .Spacing(1.6f)
                .Align(TextAnchor.MiddleLeft)
                .ExpandChildren(width: false, height: false);
            metaRow.ExpandWidth();
            metaRow.Add(
                new XcBadge(string.IsNullOrWhiteSpace(errorCode) ? "XC-9000" : errorCode, XcBadgeVariant.Danger, showDot: true),
                new XcText("Error details", XcTextStyle.Caption).Color(p => p.TextMuted));

            var msgText = new XcText(message, XcTextStyle.Body)
                .Wrap(true)
                .Align(TextAlignmentOptions.TopLeft)
                .Color(p => p.TextPrimary);
            msgText.ExpandWidth();

            modal.AddBody(metaRow, msgText);

            if (!string.IsNullOrWhiteSpace(hint))
            {
                var hintCard = new XcCard(XcCardVariant.Outlined, XcRadius.Sm)
                    .Padding(3, 2)
                    .FitVertical();
                hintCard.ExpandWidth();
                var hintText = new XcText(hint!, XcTextStyle.Caption)
                    .Wrap(true)
                    .Color(p => p.TextSecondary);
                hintText.ExpandWidth();
                hintCard.Add(hintText);
                modal.AddBody(hintCard);
            }

            var okBtn = new XcButton(dismissLabel, XcButtonVariant.Primary, XcButtonSize.Md, XcIconId.Check)
                .OnClick(modal.Close);
            okBtn.Width(24f);

            modal.AddFooter(new XcSpacer(), okBtn);
            return modal;
        }
    }

    /// <summary>
    /// Full clean-room VR keyboard modal with square keycaps, large legible characters,
    /// QWERTZ default (with live QWERTZ/QWERTY toggle), German umlauts, and a dedicated
    /// <c>!?#</c> symbols layer for URLs, ports, codes, and passwords. Completely BSML-free.
    /// </summary>
    public static class XcKeyboardModal
    {
        private const float KeySize = 6.4f;
        private const float KeyGap = 0.8f;
        private const float KeyFontSize = 4.1f;

        private static readonly string[] RowNumbers = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "ß" };
        private static readonly string[] RowQwertzTop = { "q", "w", "e", "r", "t", "z", "u", "i", "o", "p", "ü" };
        private static readonly string[] RowQwertyTop = { "q", "w", "e", "r", "t", "y", "u", "i", "o", "p", "-" };
        private static readonly string[] RowQwertzMid = { "a", "s", "d", "f", "g", "h", "j", "k", "l", "ö", "ä" };
        private static readonly string[] RowQwertyMid = { "a", "s", "d", "f", "g", "h", "j", "k", "l", ":", "'" };
        private static readonly string[] RowQwertzBot = { "y", "x", "c", "v", "b", "n", "m", ".", "-", "_", "/" };
        private static readonly string[] RowQwertyBot = { "z", "x", "c", "v", "b", "n", "m", ",", ".", "_", "/" };

        private static readonly string[] RowSymNum = { "!", "@", "#", "$", "%", "^", "&", "*", "(", ")", "=" };
        private static readonly string[] RowSymTop = { "+", "-", "_", ":", ";", "/", "\\", "?", "~", "|", "'" };
        private static readonly string[] RowSymMid = { "\"", "[", "]", "{", "}", "<", ">", ",", ".", "€", "§" };
        private static readonly string[] RowSymBot = { "`", "´", "°", "²", "³", "µ", "ä", "ö", "ü", "ß", "/" };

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
            bool symbols = false;
            bool qwertz = true;

            // Inner width = 96.0 units (104 - 8 horizontal padding), matching Beat Saber's native UIKeyboard proportions.
            XcModal modal = new XcModal(hostRoot, title, width: 104f, icon: XcIconId.Keyboard, closeOnBackdropClick: false);
            modal.Footer.Visible(false);

            var previewCard = new XcCard(XcCardVariant.Default, XcRadius.Sm)
                .Padding(3, 1);
            previewCard.Height(7.2f);
            previewCard.ExpandWidth();

            var previewRow = new XcHStack().Spacing(2f).Align(TextAnchor.MiddleLeft);
            previewRow.ExpandWidth();

            var previewText = new XcText(string.Empty, XcTextStyle.Subtitle).Align(TextAlignmentOptions.MidlineLeft);
            previewText.ExpandWidth();

            var countText = new XcText(string.Empty, XcTextStyle.Caption)
                .Align(TextAlignmentOptions.MidlineRight)
                .Color(p => p.TextMuted);
            countText.Width(12f);

            previewRow.Add(previewText, countText);
            previewCard.Add(previewRow);

            void RefreshPreview()
            {
                string safe = XcUiMath.EscapeRichText(buffer);
                string accentHex = ColorUtility.ToHtmlStringRGB(XcThemeManager.Current.AccentSecondary);
                previewText.Text = string.IsNullOrEmpty(safe)
                    ? "<color=#7D8698>Type here...</color>"
                    : $"{safe}<color=#{accentHex}>|</color>";
                countText.Text = maxLength > 0 ? $"{buffer.Length}/{maxLength}" : string.Empty;
            }

            void Append(string ch)
            {
                if (maxLength > 0 && buffer.Length >= maxLength)
                {
                    return;
                }

                buffer += ch;
                RefreshPreview();
            }

            void Backspace()
            {
                if (buffer.Length > 0)
                {
                    buffer = buffer.Substring(0, buffer.Length - 1);
                    RefreshPreview();
                }
            }

            void Submit()
            {
                string result = buffer;
                modal.Close();
                onSubmit(result);
            }

            var dynamicRows = new System.Collections.Generic.List<XcButton[]>();

            string CurrentChar(int rowIndex, int col)
            {
                string[] src = symbols
                    ? rowIndex switch
                    {
                        0 => RowSymNum,
                        1 => RowSymTop,
                        2 => RowSymMid,
                        _ => RowSymBot,
                    }
                    : rowIndex switch
                    {
                        0 => RowNumbers,
                        1 => qwertz ? RowQwertzTop : RowQwertyTop,
                        2 => qwertz ? RowQwertzMid : RowQwertyMid,
                        _ => qwertz ? RowQwertzBot : RowQwertyBot,
                    };

                string raw = src[col];
                return (!symbols && upper) ? raw.ToUpperInvariant() : raw;
            }

            XcButton MakeKey(string label, float width, XcButtonVariant variant, float fontSize, XcIconId icon = XcIconId.None)
            {
                var btn = new XcButton(label, variant, XcButtonSize.Sm, icon)
                    .FontSize(fontSize)
                    .Radius(XcRadius.Sm);
                btn.Size(width, KeySize);
                btn.Layout.minWidth = width;
                btn.Layout.minHeight = KeySize;
                btn.Layout.flexibleWidth = 0f;
                return btn;
            }

            XcButton[] BuildCharButtons(int rowIndex, string[] initialKeys)
            {
                var btns = new XcButton[initialKeys.Length];
                for (int i = 0; i < initialKeys.Length; i++)
                {
                    int col = i;
                    var btn = MakeKey(initialKeys[i], KeySize, XcButtonVariant.Secondary, KeyFontSize);
                    btn.OnClick(() => Append(CurrentChar(rowIndex, col)));
                    btns[i] = btn;
                }

                dynamicRows.Add(btns);
                return btns;
            }

            void RefreshKeycaps()
            {
                for (int r = 0; r < dynamicRows.Count; r++)
                {
                    for (int c = 0; c < dynamicRows[r].Length; c++)
                    {
                        dynamicRows[r][c].SetText(CurrentChar(r, c));
                    }
                }
            }

            XcHStack MakeKeyRow()
            {
                var row = new XcHStack()
                    .Spacing(KeyGap)
                    .Align(TextAnchor.MiddleLeft)
                    .ExpandChildren(width: false, height: false);
                row.Height(KeySize);
                row.ExpandWidth();
                return row;
            }

            XcSpacer Stagger(float width)
            {
                var sp = new XcSpacer(width);
                sp.Size(width, KeySize);
                sp.Layout.minWidth = width;
                sp.Layout.flexibleWidth = 0f;
                return sp;
            }

            // Row 1 (96.0): [1..ß] (11 * 6.4 + 11 * 0.8 = 79.2) + [DEL] (16.8)
            XcHStack row1 = MakeKeyRow();
            foreach (XcButton k in BuildCharButtons(0, RowNumbers))
            {
                row1.Add(k);
            }

            var bkspBtn = MakeKey("DEL", 16.8f, XcButtonVariant.Secondary, 3.1f, XcIconId.ChevronLeft)
                .OnClick(Backspace);
            row1.Add(bkspBtn);

            // Row 2 (96.0): Stagger (2.6) + [q..ü] (11 * 6.4) + 12 gaps (9.6) + [CLR] (13.4)
            XcHStack row2 = MakeKeyRow();
            row2.Add(Stagger(2.6f));
            foreach (XcButton k in BuildCharButtons(1, RowQwertzTop))
            {
                row2.Add(k);
            }

            var clearBtn = MakeKey("CLR", 13.4f, XcButtonVariant.Danger, 3.0f)
                .OnClick(() =>
                {
                    buffer = string.Empty;
                    RefreshPreview();
                });
            row2.Add(clearBtn);

            // Row 3 (96.0): Stagger (4.6) + [a..ä] (11 * 6.4) + 12 gaps (9.6) + [OK] (11.4, Beat Saber Home-Row Enter!)
            XcHStack row3 = MakeKeyRow();
            row3.Add(Stagger(4.6f));
            foreach (XcButton k in BuildCharButtons(2, RowQwertzMid))
            {
                row3.Add(k);
            }

            var okBtn = MakeKey("OK", 11.4f, XcButtonVariant.Primary, 3.2f, XcIconId.Check)
                .OnClick(Submit);
            row3.Add(okBtn);

            // Row 4 (96.0): [SHIFT] (13.2) + [y.._] (11 * 6.4) + 11 gaps (8.8) + tail fill (3.6)
            XcHStack row4 = MakeKeyRow();
            var shiftBtn = MakeKey("SHIFT", 13.2f, XcButtonVariant.Secondary, 3.0f);
            shiftBtn.OnClick(() =>
            {
                upper = !upper;
                shiftBtn.Variant(upper ? XcButtonVariant.Primary : XcButtonVariant.Secondary);
                RefreshKeycaps();
            });
            row4.Add(shiftBtn);
            foreach (XcButton k in BuildCharButtons(3, RowQwertzBot))
            {
                row4.Add(k);
            }

            // Row 5 (96.0): [!?#] (12.0) + [QWERTZ] (14.8) + [SPACE] (flex) + [Cancel] (17.6)
            XcHStack row5 = MakeKeyRow();
            var symBtn = MakeKey("!?#", 12.0f, XcButtonVariant.Secondary, 3.3f);
            symBtn.OnClick(() =>
            {
                symbols = !symbols;
                symBtn.SetText(symbols ? "ABC" : "!?#");
                symBtn.Variant(symbols ? XcButtonVariant.Primary : XcButtonVariant.Secondary);
                RefreshKeycaps();
            });

            var layoutBtn = MakeKey("QWERTZ", 14.8f, XcButtonVariant.Outline, 2.85f);
            layoutBtn.OnClick(() =>
            {
                qwertz = !qwertz;
                layoutBtn.SetText(qwertz ? "QWERTZ" : "QWERTY");
                RefreshKeycaps();
            });

            var spaceBtn = new XcButton("SPACE", XcButtonVariant.Secondary, XcButtonSize.Sm)
                .FontSize(3.1f)
                .Radius(XcRadius.Sm)
                .OnClick(() => Append(" "));
            spaceBtn.Height(KeySize);
            spaceBtn.Layout.minHeight = KeySize;
            spaceBtn.ExpandWidth();

            var cancelBtn = MakeKey("Cancel", 17.6f, XcButtonVariant.Ghost, 3.1f)
                .OnClick(modal.Close);

            row5.Add(symBtn, layoutBtn, spaceBtn, cancelBtn);

            modal.Body.Spacing(1.2f);
            modal.AddBody(previewCard, row1, row2, row3, row4, row5);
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
