#nullable enable
using System.Collections.Generic;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using HMUI;
using IPA.Utilities;
using UnityEngine;
using UnityEngine.UI;
using VRUIControls;
using XC.Multiplayer.Session;
using Zenject;

namespace XC.Multiplayer.UI
{
    /// <summary>
    /// Tab switcher ("Lobby" | "Global") anchored at the bottom of the right lobby screen
    /// underneath the player list / leaderboard.
    /// </summary>
    internal sealed class LobbyRightTabBar : ITickable
    {
        private static readonly Vector2 OffsetFromBottom = new Vector2(0f, 0f);
        private static readonly Vector2 BarSize = new Vector2(64f, 8f);

        private readonly MultiplayerSession _session;
        private readonly LobbyControlsPanel _controls;
        private readonly DiContainer _container;

        private GameObject? _root;
        private GameObject? _lobbyView;
        private bool _visible;
        private bool _updatingSelection;

        [UIComponent("tabs")]
        private TextSegmentedControl _tabs = null!;

        public LobbyRightTabBar(MultiplayerSession session, LobbyControlsPanel controls, DiContainer container)
        {
            _session = session;
            _controls = controls;
            _container = container;
        }

        [UIValue("tab-names")]
        private List<object> TabNames => new List<object> { "Lobby", "Global" };

        /// <summary>
        /// Mounts the switcher once at the bottom of <paramref name="rightScreen"/>, styling it
        /// with the exact pill-tab prefabs from <paramref name="tabTemplate"/> (e.g. GameplaySetup's top tabs).
        /// </summary>
        public void AttachTo(RectTransform rightScreen, GameObject lobbyView, TextSegmentedControl? tabTemplate)
        {
            _lobbyView = lobbyView;
            if (_root != null)
            {
                return;
            }

            _root = new GameObject("XcLobbyRightTabs", typeof(RectTransform));
            _root.layer = 5; // UI
            var rect = (RectTransform)_root.transform;
            rect.SetParent(rightScreen, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = OffsetFromBottom;
            rect.sizeDelta = BarSize;
            _root.AddComponent<LayoutElement>().ignoreLayout = true;

            // RightScreen (HMUI.Screen) has no VRGraphicRaycaster of its own (only ViewControllers do).
            // Give the tab bar its own Canvas + CurvedCanvasSettings + Zenject-injected VRGraphicRaycaster
            // so VR laser pointers hover and click Lobby / Global reliably regardless of active right ViewController.
            Canvas canvas = _root.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 5;
            CurvedCanvasSettings? parentCurve = rightScreen.GetComponentInParent<CurvedCanvasSettings>();
            CurvedCanvasSettings curve = _root.AddComponent<CurvedCanvasSettings>();
            if (parentCurve != null)
            {
                curve.SetRadius(parentCurve.radius);
            }

            _container.InstantiateComponent<VRGraphicRaycaster>(_root);

            BSMLParser.Instance.Parse(Utilities.GetResourceContent(typeof(LobbyRightTabBar).Assembly, "XC.Multiplayer.UI.LobbyRightTabBarView.bsml"), _root, this);
            ApplyTabStyle(tabTemplate);
            _root.SetActive(false);
        }

        private void ApplyTabStyle(TextSegmentedControl? template)
        {
            if (_tabs == null)
            {
                return;
            }

            // Copy the exact dark pill-tab cell prefabs from GameplaySetupViewController (PLAYER OPTIONS | COLORS | MULTIPLAYER)
            // and make sure cell backgrounds are visible instead of BSML's flat difficulty-selector style.
            FieldAccessor<TextSegmentedControl, bool>.Set(_tabs, "_hideCellBackground", false);
            if (template != null)
            {
                FieldAccessor<TextSegmentedControl, TextSegmentedControlCell>.Set(_tabs, "_firstCellPrefab",
                    FieldAccessor<TextSegmentedControl, TextSegmentedControlCell>.Get(template, "_firstCellPrefab"));
                FieldAccessor<TextSegmentedControl, TextSegmentedControlCell>.Set(_tabs, "_middleCellPrefab",
                    FieldAccessor<TextSegmentedControl, TextSegmentedControlCell>.Get(template, "_middleCellPrefab"));
                FieldAccessor<TextSegmentedControl, TextSegmentedControlCell>.Set(_tabs, "_lastCellPrefab",
                    FieldAccessor<TextSegmentedControl, TextSegmentedControlCell>.Get(template, "_lastCellPrefab"));
                FieldAccessor<TextSegmentedControl, TextSegmentedControlCell>.Set(_tabs, "_singleCellPrefab",
                    FieldAccessor<TextSegmentedControl, TextSegmentedControlCell>.Get(template, "_singleCellPrefab"));
                FieldAccessor<SegmentedControl, Transform>.Set(_tabs, "_separatorPrefab",
                    FieldAccessor<SegmentedControl, Transform>.Get(template, "_separatorPrefab"));
                FieldAccessor<TextSegmentedControl, float>.Set(_tabs, "_fontSize",
                    FieldAccessor<TextSegmentedControl, float>.Get(template, "_fontSize"));
                FieldAccessor<TextSegmentedControl, float>.Set(_tabs, "_padding",
                    FieldAccessor<TextSegmentedControl, float>.Get(template, "_padding"));
            }

            // Clear any flat cells created during initial BSML parse so SetTexts instantiates the pill prefabs cleanly.
            var cells = FieldAccessor<SegmentedControl, List<SegmentedControlCell>>.Get(_tabs, "_cells");
            if (cells != null)
            {
                foreach (SegmentedControlCell cell in cells)
                {
                    if (cell != null)
                    {
                        UnityEngine.Object.DestroyImmediate(cell.gameObject);
                    }
                }

                cells.Clear();
            }

            var separators = FieldAccessor<SegmentedControl, List<GameObject>>.Get(_tabs, "_separators");
            if (separators != null)
            {
                foreach (GameObject sep in separators)
                {
                    if (sep != null)
                    {
                        UnityEngine.Object.DestroyImmediate(sep);
                    }
                }

                separators.Clear();
            }

            ClearDictionaryField(_tabs, "_reusableCellPools");
            ClearDictionaryField(_tabs, "_cellToPrefabMap");
            _tabs.SetTexts(new[] { "Lobby", "Global" });
        }

        private static void ClearDictionaryField(SegmentedControl control, string fieldName)
        {
            var field = typeof(SegmentedControl).GetField(fieldName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            (field?.GetValue(control) as System.Collections.IDictionary)?.Clear();
        }

        public void SetVisible(bool visible)
        {
            _visible = visible;
            if (_root != null)
            {
                _root.SetActive(visible && _lobbyView != null && _lobbyView.activeInHierarchy);
            }

            if (visible)
            {
                Refresh();
            }
        }

        public void Refresh()
        {
            if (_root == null || _tabs == null)
            {
                return;
            }

            bool hasLevel = _session.Room?.Selection != null;
            int wanted = _controls.ShowsLeaderboard && hasLevel ? 1 : 0;

            _updatingSelection = true;
            try
            {
                if (_tabs.selectedCellNumber != wanted)
                {
                    _tabs.SelectCellWithNumber(wanted);
                }

                // Disable the "Global" cell until a level is selected.
                Selectable[] cells = _tabs.GetComponentsInChildren<Selectable>(true);
                if (cells.Length > 1)
                {
                    cells[1].interactable = hasLevel;
                }
            }
            finally
            {
                _updatingSelection = false;
            }
        }

        public void Tick()
        {
            if (_root == null)
            {
                return;
            }

            bool show = _visible && _lobbyView != null && _lobbyView.activeInHierarchy;
            if (_root.activeSelf != show)
            {
                _root.SetActive(show);
            }
        }

        [UIAction("tab-selected")]
        private void OnTabSelected(SegmentedControl control, int index)
        {
            if (_updatingSelection)
            {
                return;
            }

            if (index == 1)
            {
                if (_session.Room?.Selection != null)
                {
                    _controls.SetRightPanel(RightPanel.Leaderboard);
                }
                else
                {
                    Refresh();
                }
            }
            else
            {
                _controls.SetRightPanel(RightPanel.Players);
            }
        }
    }
}
