#nullable enable
using System;
using System.Collections.Generic;
using HMUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using XC.UI.Assets;
using XC.UI.Core;
using XC.UI.Layout;
using XC.UI.Theme;

namespace XC.UI.Components
{
    /// <summary>Column definition for <see cref="XcTable"/>.</summary>
    public sealed class XcTableColumn
    {
        /// <summary>Creates a table column with either fixed <paramref name="width"/> or flexible weight.</summary>
        public XcTableColumn(
            string header,
            float width = 0f,
            float flex = 0f,
            TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft)
        {
            Header = header;
            Width = width;
            Flex = width <= 0f && flex <= 0f ? 1f : flex;
            Alignment = alignment;
        }

        /// <summary>Column header label.</summary>
        public string Header { get; }

        /// <summary>Fixed column width in UI units (0 = flexible).</summary>
        public float Width { get; }

        /// <summary>Flexible width weight when <see cref="Width"/> is 0.</summary>
        public float Flex { get; }

        /// <summary>Horizontal text alignment for header and text cells in this column.</summary>
        public TextAlignmentOptions Alignment { get; }
    }

    /// <summary>
    /// Full-featured structured data table for large VR screens (Right-Screen Lobby Scoreboard,
    /// Server Browser, Post-Round Results): sticky column header bar, aligned fixed/flexible columns,
    /// calm scrollable body, alternating row shading, hover highlight, custom cell elements, and row click events.
    /// </summary>
    public sealed class XcTable : XcElement
    {
        private readonly IReadOnlyList<XcTableColumn> _columns;
        private readonly ImageView _bg;
        private readonly ImageView _border;
        private readonly ImageView _headerBg;
        private readonly XcScrollArea _scroll;
        private readonly List<RowVisual> _rows = new List<RowVisual>();
        private readonly XcText _emptyText;
        private readonly float _rowHeight;

        private int _selectedRow = -1;

        /// <summary>Creates a structured table with sticky header and scrollable rows.</summary>
        public XcTable(
            IReadOnlyList<XcTableColumn> columns,
            float bodyHeight = 46f,
            float rowHeight = 6.8f,
            string emptyMessage = "No entries.",
            Transform? parent = null)
            : base("XcTable", parent)
        {
            _columns = columns;
            _rowHeight = rowHeight;

            _bg = CreateImageView(GameObject, XcUiAssets.GetRoundedRect(XcRadius.Md), Color.white, Image.Type.Sliced);

            var borderGo = new GameObject("Border", typeof(RectTransform));
            borderGo.layer = 5;
            borderGo.transform.SetParent(Rect, false);
            var brt = (RectTransform)borderGo.transform;
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;
            borderGo.AddComponent<LayoutElement>().ignoreLayout = true;
            _border = CreateImageView(borderGo, XcUiAssets.GetRoundedOutline(XcRadius.Md), Color.white, Image.Type.Sliced);

            VerticalLayoutGroup vlg = GameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(2, 2, 2, 2);
            vlg.spacing = 1.0f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Sticky header row (offset on right by scroll rail width so columns align 1:1 with body!)
            var headerGo = new GameObject("TableHeader", typeof(RectTransform));
            headerGo.layer = 5;
            headerGo.transform.SetParent(Rect, false);
            LayoutElement headerLe = headerGo.AddComponent<LayoutElement>();
            headerLe.minHeight = 5.4f;
            headerLe.preferredHeight = 5.4f;
            headerLe.flexibleHeight = 0f;
            _headerBg = CreateImageView(headerGo, XcUiAssets.GetRoundedRect(XcRadius.Sm), Color.white, Image.Type.Sliced);

            HorizontalLayoutGroup headerHlg = headerGo.AddComponent<HorizontalLayoutGroup>();
            // Right padding reserves space for XcScrollArea's 5.5-unit scroll rail + padding/spacing
            headerHlg.padding = new RectOffset(4, 11, 0, 0);
            headerHlg.spacing = 1.6f;
            headerHlg.childAlignment = TextAnchor.MiddleLeft;
            headerHlg.childControlWidth = true;
            headerHlg.childControlHeight = true;
            headerHlg.childForceExpandWidth = false;
            headerHlg.childForceExpandHeight = false;

            foreach (XcTableColumn col in _columns)
            {
                var cell = new XcText(col.Header, XcTextStyle.Caption, headerGo.transform)
                    .Bold()
                    .Align(col.Alignment)
                    .Wrap(false)
                    .Color(p => p.TextMuted);
                ApplyColumnSizing(cell, col);
            }

            _scroll = new XcScrollArea(height: bodyHeight, showBackground: false, parent: Rect, alwaysShowRail: true);
            _scroll.Content.Spacing(0.6f).Padding(0, 2);

            _emptyText = new XcText(emptyMessage, XcTextStyle.Body, _scroll.Content.Rect)
                .Align(TextAlignmentOptions.Midline)
                .Wrap(true)
                .Color(p => p.TextMuted);
            _emptyText.Height(18f);
            _emptyText.ExpandWidth();

            ExpandWidth();
            RegisterTheme(ApplyTheme);
        }

        /// <summary>Number of data rows currently in the table.</summary>
        public int RowCount => _rows.Count;

        /// <summary>Removes all rows from the table.</summary>
        public XcTable ClearRows()
        {
            foreach (RowVisual row in _rows)
            {
                if (row.RowGo != null)
                {
                    UnityEngine.Object.Destroy(row.RowGo);
                }
            }

            _rows.Clear();
            _selectedRow = -1;
            _emptyText.Visible(true);
            return this;
        }

        /// <summary>Adds a data row composed of plain strings or custom <see cref="XcElement"/> cells.</summary>
        public XcTable AddRow(IReadOnlyList<object?> cells, Action? onClick = null, bool highlighted = false)
        {
            _emptyText.Visible(false);
            int rowIndex = _rows.Count;

            var rowGo = new GameObject($"Row_{rowIndex}", typeof(RectTransform));
            rowGo.layer = 5;
            rowGo.transform.SetParent(_scroll.Content.Rect, false);

            LayoutElement rowLe = rowGo.AddComponent<LayoutElement>();
            rowLe.minHeight = _rowHeight;
            rowLe.preferredHeight = _rowHeight;
            rowLe.flexibleWidth = 1f;
            rowLe.flexibleHeight = 0f;

            ImageView rowBg = CreateImageView(rowGo, XcUiAssets.GetRoundedRect(XcRadius.Sm), Color.clear, Image.Type.Sliced);

            HorizontalLayoutGroup hlg = rowGo.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(2, 2, 0, 0);
            hlg.spacing = 1.6f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            XcVisualAnimator? rowAnimator = null;
            if (onClick != null)
            {
                rowAnimator = rowGo.AddComponent<XcVisualAnimator>();
                rowAnimator.Bind(rowBg, null, animateScale: false);
            }

            var visual = new RowVisual(rowIndex, rowGo, rowBg, rowAnimator, highlighted);
            _rows.Add(visual);

            if (onClick != null)
            {
                rowBg.raycastTarget = true;
                NoTransitionsButton btn = rowGo.AddComponent<NoTransitionsButton>();
                btn.targetGraphic = rowBg;
                btn.onClick.AddListener(() =>
                {
                    XcUiAudio.PlayClick();
                    _selectedRow = rowIndex;
                    ApplyTheme(XcThemeManager.Current);
                    onClick();
                });
                btn.selectionStateDidChangeEvent += s =>
                {
                    bool nowHover = s == NoTransitionsButton.SelectionState.Highlighted;
                    if (nowHover && !visual.Hovered)
                    {
                        XcUiAudio.PlayHover();
                    }

                    visual.Hovered = nowHover;
                    ApplyRowColor(visual, XcThemeManager.Current);
                };
            }

            for (int c = 0; c < _columns.Count; c++)
            {
                XcTableColumn col = _columns[c];
                object? val = c < cells.Count ? cells[c] : null;

                if (val is XcElement customElement)
                {
                    customElement.Rect.SetParent(rowGo.transform, worldPositionStays: false);
                    ApplyColumnSizing(customElement, col);
                }
                else
                {
                    string text = val?.ToString() ?? string.Empty;
                    var textEl = new XcText(text, XcTextStyle.Body, rowGo.transform)
                        .Align(col.Alignment)
                        .Wrap(false)
                        .Color(p => c == 0 ? p.TextPrimary : p.TextSecondary);
                    if (c == 0)
                    {
                        textEl.Bold();
                    }

                    ApplyColumnSizing(textEl, col);
                }
            }

            ApplyRowColor(visual, XcThemeManager.Current);
            return this;
        }

        /// <summary>Updates the message shown when the table has zero rows.</summary>
        public XcTable SetEmptyMessage(string message)
        {
            _emptyText.Text = message;
            return this;
        }

        /// <summary>Scrolls cleanly back to the top of the table.</summary>
        public void ScrollToTop() => _scroll.ScrollToTop();

        private static void ApplyColumnSizing(XcElement el, XcTableColumn col)
        {
            if (col.Width > 0f)
            {
                el.Width(col.Width);
                el.Layout.minWidth = col.Width;
                el.Layout.flexibleWidth = 0f;
            }
            else
            {
                el.Layout.minWidth = 6f;
                el.Layout.preferredWidth = 6f;
                el.Layout.flexibleWidth = col.Flex > 0f ? col.Flex : 1f;
            }
        }

        private void ApplyTheme(XcPalette p)
        {
            ClearGradient(_bg, p.Surface);
            _border.color = p.Border;
            _headerBg.color = XcPalette.WithAlpha(p.ControlBg, 0.55f);

            foreach (RowVisual row in _rows)
            {
                ApplyRowColor(row, p);
            }
        }

        private void ApplyRowColor(RowVisual row, XcPalette p)
        {
            if (row.RowBg == null)
            {
                return;
            }

            Color target;
            if (row.Index == _selectedRow || row.Highlighted)
            {
                target = XcPalette.WithAlpha(p.AccentPrimary, row.Hovered ? 0.30f : 0.20f);
            }
            else if (row.Hovered)
            {
                target = XcPalette.WithAlpha(p.ControlHover, 0.55f);
            }
            else
            {
                target = (row.Index % 2 == 0)
                    ? XcPalette.WithAlpha(p.SurfaceElevated, 0.22f)
                    : XcPalette.WithAlpha(p.Canvas, 0.12f);
            }

            if (row.Animator != null)
            {
                row.Animator.SetTargets(target, null, 1f, instant: !row.HasRenderedOnce);
                row.HasRenderedOnce = true;
            }
            else
            {
                row.RowBg.color = target;
            }
        }

        private sealed class RowVisual
        {
            public RowVisual(int index, GameObject rowGo, ImageView rowBg, XcVisualAnimator? animator, bool highlighted)
            {
                Index = index;
                RowGo = rowGo;
                RowBg = rowBg;
                Animator = animator;
                Highlighted = highlighted;
            }

            public int Index { get; }
            public GameObject RowGo { get; }
            public ImageView RowBg { get; }
            public XcVisualAnimator? Animator { get; }
            public bool Highlighted { get; }
            public bool Hovered { get; set; }
            public bool HasRenderedOnce { get; set; }
        }
    }
}
