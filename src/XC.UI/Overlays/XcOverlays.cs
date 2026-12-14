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
    /// Full clean-room VR keyboard modal with square keycaps, large legible characters,
    /// QWERTZ default (with live QWERTZ/QWERTY toggle), German umlauts, and a dedicated
    /// <c>!?#</c> symbols layer for URLs, ports, codes, and passwords. Completely BSML-free.
    /// </summary>
    public static class XcKeyboardModal
    {
        private const float KeySize = 6.8f;
        private const float KeyFontSize = 4.5f;

        private static readonly string[] RowNumbers = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "ß" };
        private static readonly string[] RowQwertzTop = { "q", "w", "e", "r", "t", "z", "u", "i", "o", "p", "ü" };
        private static readonly string[] RowQwertyTop = { "q", "w", "e", "r", "t", "y", "u", "i", "o", "p", "ü" };
        private static readonly string[] RowAlphaMid = { "a", "s", "d", "f", "g", "h", "j", "k", "l", "ö", "ä" };
        private static readonly string[] RowQwertzBot = { "y", "x", "c", "v", "b", "n", "m", ".", "-", "_", "/" };
        private static readonly string[] RowQwertyBot = { "z", "x", "c", "v", "b", "n", "m", ".", "-", "_", "/" };

        private static readonly string[] RowSymTop = { "!", "@", "#", "$", "%", "^", "&", "*", "(", ")", "=" };
        private static readonly string[] RowSymMid = { "+", "-", "_", ":", ";", "/", "\\", "?", "~", "|", "'" };
        private static readonly string[] RowSymBot = { "\"", "[", "]", "{", "}", "<", ">", ",", ".", "€", "§" };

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

            // 11 square keys * 6.8 + 10 * 1.0 spacing + 8 padding = 92.8 units wide
            XcModal modal = new XcModal(hostRoot, title, width: 94f, icon: XcIconId.Keyboard, closeOnBackdropClick: false);

            var previewCard = new XcCard(XcCardVariant.Default, XcRadius.Sm)
                .Padding(3, 1);
            previewCard.Height(7.4f);
            previewCard.ExpandWidth();

            var previewText = new XcText(string.Empty, XcTextStyle.Title).Align(TextAlignmentOptions.MidlineLeft);
            previewText.ExpandWidth();
            previewCard.Add(previewText);

            void RefreshPreview()
            {
                string safe = XcUiMath.EscapeRichText(buffer);
                previewText.Text = string.IsNullOrEmpty(safe)
                    ? "<color=#7D8698>Eingabe...</color>"
                    : safe + "<color=#38C0FF>|</color>";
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

            var dynamicRows = new System.Collections.Generic.List<XcButton[]>();

            XcHStack BuildSquareRow(string[] initialKeys, bool trackDynamic)
            {
                var row = new XcHStack()
                    .Spacing(1.0f)
                    .Align(TextAnchor.MiddleCenter)
                    .ExpandChildren(width: false, height: false);
                row.Height(KeySize);
                row.ExpandWidth();

                var btns = new XcButton[initialKeys.Length];
                for (int i = 0; i < initialKeys.Length; i++)
                {
                    int col = i;
                    int rowIndex = dynamicRows.Count;
                    var btn = new XcButton(initialKeys[i], XcButtonVariant.Secondary, XcButtonSize.Sm)
                        .FontSize(KeyFontSize)
                        .Radius(XcRadius.Sm);
                    btn.Size(KeySize, KeySize);
                    btn.Layout.minWidth = KeySize;
                    btn.Layout.minHeight = KeySize;
                    btn.OnClick(() =>
                    {
                        string ch = trackDynamic ? CurrentChar(rowIndex, col) : initialKeys[col];
                        Append(ch);
                    });
                    btns[i] = btn;
                    row.Add(btn);
                }

                if (trackDynamic)
                {
                    dynamicRows.Add(btns);
                }

                return row;
            }

            string CurrentChar(int rowIndex, int col)
            {
                string[] src = symbols
                    ? (rowIndex == 0 ? RowSymTop : (rowIndex == 1 ? RowSymMid : RowSymBot))
                    : (rowIndex == 0
                        ? (qwertz ? RowQwertzTop : RowQwertyTop)
                        : (rowIndex == 1 ? RowAlphaMid : (qwertz ? RowQwertzBot : RowQwertyBot)));

                string raw = src[col];
                return (!symbols && upper) ? raw.ToUpperInvariant() : raw;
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

            XcHStack numRow = BuildSquareRow(RowNumbers, trackDynamic: false);
            XcHStack topRow = BuildSquareRow(RowQwertzTop, trackDynamic: true);
            XcHStack midRow = BuildSquareRow(RowAlphaMid, trackDynamic: true);
            XcHStack botRow = BuildSquareRow(RowQwertzBot, trackDynamic: true);

            var shiftBtn = new XcButton("SHIFT", XcButtonVariant.Secondary, XcButtonSize.Sm).FontSize(3.1f);
            shiftBtn.Size(12.5f, KeySize);
            shiftBtn.OnClick(() =>
            {
                upper = !upper;
                shiftBtn.Variant(upper ? XcButtonVariant.Primary : XcButtonVariant.Secondary);
                RefreshKeycaps();
            });

            var symBtn = new XcButton("!?#", XcButtonVariant.Secondary, XcButtonSize.Sm).FontSize(3.4f);
            symBtn.Size(10.5f, KeySize);
            symBtn.OnClick(() =>
            {
                symbols = !symbols;
                symBtn.SetText(symbols ? "ABC" : "!?#");
                symBtn.Variant(symbols ? XcButtonVariant.Primary : XcButtonVariant.Secondary);
                RefreshKeycaps();
            });

            var layoutBtn = new XcButton("QWERTZ", XcButtonVariant.Ghost, XcButtonSize.Sm).FontSize(2.9f);
            layoutBtn.Size(12.5f, KeySize);
            layoutBtn.OnClick(() =>
            {
                qwertz = !qwertz;
                layoutBtn.SetText(qwertz ? "QWERTZ" : "QWERTY");
                RefreshKeycaps();
            });

            var spaceBtn = new XcButton("SPACE", XcButtonVariant.Secondary, XcButtonSize.Sm).FontSize(3.1f)
                .OnClick(() => Append(" "));
            spaceBtn.Height(KeySize);
            spaceBtn.ExpandWidth();

            var bkspBtn = new XcButton("DEL", XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.ChevronLeft).FontSize(3.1f)
                .OnClick(() =>
                {
                    if (buffer.Length > 0)
                    {
                        buffer = buffer.Substring(0, buffer.Length - 1);
                        RefreshPreview();
                    }
                });
            bkspBtn.Size(12.5f, KeySize);

            var clearBtn = new XcButton("CLR", XcButtonVariant.Danger, XcButtonSize.Sm).FontSize(3.1f)
                .OnClick(() =>
                {
                    buffer = string.Empty;
                    RefreshPreview();
                });
            clearBtn.Size(9.5f, KeySize);

            var actionRow = new XcHStack().Spacing(1.0f).Align(TextAnchor.MiddleCenter);
            actionRow.Height(KeySize);
            actionRow.ExpandWidth();
            actionRow.Add(shiftBtn, symBtn, layoutBtn, spaceBtn, bkspBtn, clearBtn);

            modal.AddBody(previewCard, numRow, topRow, midRow, botRow, actionRow);

            var cancelBtn = new XcButton("Cancel", XcButtonVariant.Secondary, XcButtonSize.Md).OnClick(modal.Close);
            cancelBtn.Width(20f);
            var okBtn = new XcButton("Apply", XcButtonVariant.Primary, XcButtonSize.Md, XcIconId.Check)
                .OnClick(() =>
                {
                    string result = buffer;
                    modal.Close();
                    onSubmit(result);
                });
            okBtn.Width(22f);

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
