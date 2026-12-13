#nullable enable
using System.Collections.Generic;
using System.Linq;
using BeatSaberMarkupLanguage.Components.Settings;
using HMUI;
using IPA.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace XC.Core.UI
{
    /// <summary>
    /// Shared Beat Saber UI polish helpers used by XC.Multiplayer and XC.Voice:
    /// calmer, slower scroll views, native pill-styled segmented tabs, and bounded BSML row widths.
    /// </summary>
    public static class XcUiHelpers
    {
        /// <summary>Thumbstick hold speed in UI units/sec (vanilla BSML default is 60, ~3x too fast).</summary>
        public const float CalmJoystickScrollSpeed = 20f;

        /// <summary>Short thumbstick flick threshold in seconds (vanilla default is 0.7s, causing jump-to-end snaps).</summary>
        public const float CalmJoystickQuickSnapMaxTime = 0.18f;

        /// <summary>Step fraction of the viewport on quick flicks and Up/Down arrow clicks (vanilla default is 0.7).</summary>
        public const float CalmPageStepNormalizedSize = 0.25f;

        /// <summary>Lerp smoothing factor for scroll animations.</summary>
        public const float CalmScrollSmooth = 8f;

        /// <summary>
        /// Applies calm, slower scrolling and viewport width containment to an <see cref="HMUI.ScrollView"/>
        /// (identical tuning to Quest's <c>applyCalmScrollTuning</c>).
        /// </summary>
        public static void ApplyCalmScrolling(ScrollView? scroll)
        {
            if (scroll == null)
            {
                return;
            }

            scroll._scrollType = ScrollView.ScrollType.PageSize;
            scroll._pageStepNormalizedSize = CalmPageStepNormalizedSize;
            FieldAccessor<ScrollView, float>.Set(scroll, "_joystickScrollSpeed", CalmJoystickScrollSpeed);
            FieldAccessor<ScrollView, float>.Set(scroll, "_joystickQuickSnapMaxTime", CalmJoystickQuickSnapMaxTime);
            FieldAccessor<ScrollView, float>.Set(scroll, "_smooth", CalmScrollSmooth);

            RectTransform? viewport = FieldAccessor<ScrollView, RectTransform>.Get(scroll, "_viewport");
            if (viewport != null && viewport.GetComponent<RectMask2D>() == null)
            {
                viewport.gameObject.AddComponent<RectMask2D>();
            }

            // BSML's ScrollViewTag puts ContentSizeFitter.horizontalFit = PreferredSize on BSMLScrollViewContent,
            // which expands content to 90+padding units even when the viewport is narrower and causes RectMask2D
            // to clip setting labels on the left/right edges. Stretch horizontally to match the viewport instead.
            RectTransform? content = FieldAccessor<ScrollView, RectTransform>.Get(scroll, "_contentRectTransform");
            if (content != null)
            {
                if (content.TryGetComponent(out ContentSizeFitter fitter))
                {
                    fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
                }

                content.anchorMin = new Vector2(0f, 1f);
                content.anchorMax = new Vector2(1f, 1f);
                content.pivot = new Vector2(0.5f, 1f);
                content.anchoredPosition = new Vector2(0f, content.anchoredPosition.y);
                content.sizeDelta = new Vector2(0f, content.sizeDelta.y);
            }
        }

        /// <summary>
        /// Applies a calmer thumbstick scroll speed to an <see cref="HMUI.TableView"/>'s internal
        /// <see cref="HMUI.ScrollView"/> without changing its <c>FixedCellSize</c> cell-recycling mode.
        /// Returns the previous speed so shared vanilla views can restore it on deactivate.
        /// </summary>
        public static float? ApplyCalmTableScrolling(TableView? tableView, float speed = CalmJoystickScrollSpeed)
        {
            if (tableView == null)
            {
                return null;
            }

            ScrollView? scroll = FieldAccessor<TableView, ScrollView>.Get(tableView, "_scrollView");
            if (scroll == null)
            {
                return null;
            }

            float previous = FieldAccessor<ScrollView, float>.Get(scroll, "_joystickScrollSpeed");
            FieldAccessor<ScrollView, float>.Set(scroll, "_joystickScrollSpeed", speed);
            return previous;
        }

        /// <summary>
        /// Clones Beat Saber's native pill-tab prefabs from <see cref="GameplaySetupViewController"/> onto
        /// a BSML <see cref="TextSegmentedControl"/> so XC tabs match vanilla tabs (MULTIPLAYER | PLAYER OPTIONS).
        /// </summary>
        public static void ApplyPillTabStyle(
            TextSegmentedControl? tabs,
            IReadOnlyList<string> labels,
            int selectedIndex = 0,
            TextSegmentedControl? template = null)
        {
            if (tabs == null)
            {
                return;
            }

            if (template == null)
            {
                GameplaySetupViewController? gameplaySetup = Resources.FindObjectsOfTypeAll<GameplaySetupViewController>().FirstOrDefault();
                if (gameplaySetup != null)
                {
                    template = FieldAccessor<GameplaySetupViewController, TextSegmentedControl>.Get(gameplaySetup, "_selectionSegmentedControl");
                }
            }

            FieldAccessor<TextSegmentedControl, bool>.Set(tabs, "_hideCellBackground", false);
            if (template != null)
            {
                FieldAccessor<TextSegmentedControl, TextSegmentedControlCell>.Set(tabs, "_firstCellPrefab",
                    FieldAccessor<TextSegmentedControl, TextSegmentedControlCell>.Get(template, "_firstCellPrefab"));
                FieldAccessor<TextSegmentedControl, TextSegmentedControlCell>.Set(tabs, "_middleCellPrefab",
                    FieldAccessor<TextSegmentedControl, TextSegmentedControlCell>.Get(template, "_middleCellPrefab"));
                FieldAccessor<TextSegmentedControl, TextSegmentedControlCell>.Set(tabs, "_lastCellPrefab",
                    FieldAccessor<TextSegmentedControl, TextSegmentedControlCell>.Get(template, "_lastCellPrefab"));
                FieldAccessor<TextSegmentedControl, TextSegmentedControlCell>.Set(tabs, "_singleCellPrefab",
                    FieldAccessor<TextSegmentedControl, TextSegmentedControlCell>.Get(template, "_singleCellPrefab"));
                FieldAccessor<SegmentedControl, Transform>.Set(tabs, "_separatorPrefab",
                    FieldAccessor<SegmentedControl, Transform>.Get(template, "_separatorPrefab"));
                FieldAccessor<TextSegmentedControl, float>.Set(tabs, "_fontSize",
                    FieldAccessor<TextSegmentedControl, float>.Get(template, "_fontSize"));
                FieldAccessor<TextSegmentedControl, float>.Set(tabs, "_padding",
                    FieldAccessor<TextSegmentedControl, float>.Get(template, "_padding"));
            }

            List<SegmentedControlCell>? cells = FieldAccessor<SegmentedControl, List<SegmentedControlCell>>.Get(tabs, "_cells");
            if (cells != null)
            {
                foreach (SegmentedControlCell cell in cells)
                {
                    if (cell != null)
                    {
                        Object.DestroyImmediate(cell.gameObject);
                    }
                }

                cells.Clear();
            }

            List<GameObject>? separators = FieldAccessor<SegmentedControl, List<GameObject>>.Get(tabs, "_separators");
            if (separators != null)
            {
                foreach (GameObject sep in separators)
                {
                    if (sep != null)
                    {
                        Object.DestroyImmediate(sep);
                    }
                }

                separators.Clear();
            }

            ClearDictionaryField(tabs, "_reusableCellPools");
            ClearDictionaryField(tabs, "_cellToPrefabMap");

            tabs.SetTexts(labels);
            if (labels.Count > 0)
            {
                int clamped = Mathf.Clamp(selectedIndex, 0, labels.Count - 1);
                tabs.SelectCellWithNumber(clamped);
            }
        }

        private static void ClearDictionaryField(SegmentedControl control, string fieldName)
        {
            var field = typeof(SegmentedControl).GetField(
                fieldName,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            (field?.GetValue(control) as System.Collections.IDictionary)?.Clear();
        }

        /// <summary>
        /// Caps BSML setting row prefabs (whose tags hardcode <c>LayoutElement.preferredWidth = 90</c>
        /// and tall default heights) so they fit cleanly inside bounded cards without horizontal clipping
        /// or vertical overflow into Beat Saber's top title bar.
        /// </summary>
        public static void FitSettingRowsToWidth(Transform? container, float width, float? rowHeight = null)
        {
            if (container == null)
            {
                return;
            }

            GenericSetting[] settings = container.GetComponentsInChildren<GenericSetting>(true);
            foreach (GenericSetting setting in settings)
            {
                if (setting == null)
                {
                    continue;
                }

                if (setting.TryGetComponent(out LayoutElement layout))
                {
                    layout.preferredWidth = width;
                    if (layout.minWidth > width)
                    {
                        layout.minWidth = width;
                    }

                    if (rowHeight.HasValue)
                    {
                        float h = rowHeight.Value;
                        layout.minHeight = h;
                        layout.preferredHeight = h;
                        layout.flexibleHeight = 0f;
                    }
                }

                if (setting.transform is RectTransform rect)
                {
                    rect.sizeDelta = new Vector2(width, rowHeight ?? rect.sizeDelta.y);
                }
            }
        }
    }
}
