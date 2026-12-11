#nullable enable
using System.Collections.Generic;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using HMUI;
using IPA.Utilities;
using UnityEngine;
using UnityEngine.UI;
using XC.Multiplayer.Session;
using Zenject;

namespace XC.Multiplayer.UI
{
    /// <summary>
    /// Tab switcher ("Lobby" | "Global") anchored at the bottom of the active right lobby
    /// <see cref="ViewController"/> so Beat Saber's native <c>VRGraphicRaycaster</c> handles
    /// all VR laser pointer hover, haptic, and click events cleanly. While hosted on
    /// <see cref="PlatformLeaderboardViewController"/> inside the XC lobby, the leaderboard's
    /// bottom <see cref="LevelStatsView"/> footer is temporarily hidden so the switcher sits
    /// in that exact footer slot without clipping BeatLeader or vanilla stats.
    /// </summary>
    internal sealed class LobbyRightTabBar : ITickable
    {
        private static readonly Vector2 OffsetFromBottom = new Vector2(0f, 1.5f);
        private static readonly Vector2 BarSize = new Vector2(64f, 7.5f);

        private readonly MultiplayerSession _session;
        private readonly LobbyControlsPanel _controls;

        private GameObject? _root;
        private GameObject? _lobbyView;
        private RectTransform? _leaderboardHost;
        private GameObject? _leaderboardStatsFooter;
        private bool _visible;
        private bool _updatingSelection;

        [UIComponent("tabs")]
        private TextSegmentedControl _tabs = null!;

        public LobbyRightTabBar(MultiplayerSession session, LobbyControlsPanel controls)
        {
            _session = session;
            _controls = controls;
        }

        [UIValue("tab-names")]
        private List<object> TabNames => new List<object> { "Lobby", "Global" };

        /// <summary>
        /// Mounts the switcher once at the bottom of <paramref name="hostView"/>, styling it
        /// with the exact pill-tab prefabs from <paramref name="tabTemplate"/> (e.g. GameplaySetup's top tabs).
        /// </summary>
        public void AttachTo(RectTransform hostView, PlatformLeaderboardViewController leaderboard, GameObject lobbyView, TextSegmentedControl? tabTemplate)
        {
            _lobbyView = lobbyView;
            _leaderboardHost = leaderboard.rectTransform;
            LevelStatsView? statsView = FieldAccessor<PlatformLeaderboardViewController, LevelStatsView>.Get(leaderboard, "_levelStatsView");
            _leaderboardStatsFooter = statsView != null ? statsView.gameObject : null;
            if (_root != null)
            {
                SetHost(hostView);
                return;
            }

            _root = new GameObject("XcLobbyRightTabs", typeof(RectTransform));
            _root.layer = hostView.gameObject.layer;
            _root.AddComponent<LayoutElement>().ignoreLayout = true;
            SetHost(hostView);

            BSMLParser.Instance.Parse(Utilities.GetResourceContent(typeof(LobbyRightTabBar).Assembly, "XC.Multiplayer.UI.LobbyRightTabBarView.bsml"), _root, this);
            ApplyTabStyle(tabTemplate);
            _root.transform.SetAsLastSibling();
            _root.SetActive(false);
            SyncLeaderboardFooter();
        }

        /// <summary>
        /// Reparents the switcher onto the currently active right-screen <see cref="ViewController"/>
        /// so it inherits that controller's native <c>Canvas</c>, <c>CurvedCanvasSettings</c>, and
        /// <c>VRGraphicRaycaster</c>.
        /// </summary>
        public void SetHost(RectTransform hostView)
        {
            if (_root == null || hostView == null)
            {
                return;
            }

            var rect = (RectTransform)_root.transform;
            if (rect.parent != hostView)
            {
                rect.SetParent(hostView, false);
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
                rect.pivot = new Vector2(0.5f, 0f);
                rect.anchoredPosition = OffsetFromBottom;
                rect.sizeDelta = BarSize;
                rect.localScale = Vector3.one;
                rect.localRotation = Quaternion.identity;
            }

            rect.SetAsLastSibling();
            SyncLeaderboardFooter();
        }

        private void SyncLeaderboardFooter()
        {
            if (_leaderboardStatsFooter == null)
            {
                return;
            }

            bool barOnLeaderboard = _root != null
                && _root.activeSelf
                && _leaderboardHost != null
                && _root.transform.parent == _leaderboardHost;
            bool wantFooter = !barOnLeaderboard;
            if (_leaderboardStatsFooter.activeSelf != wantFooter)
            {
                _leaderboardStatsFooter.SetActive(wantFooter);
            }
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

            SyncLeaderboardFooter();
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
                IReadOnlyList<SegmentedControlCell> cells = _tabs.cells;
                if (cells.Count > 0)
                {
                    cells[0].interactable = true;
                }

                if (cells.Count > 1)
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

            SyncLeaderboardFooter();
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
