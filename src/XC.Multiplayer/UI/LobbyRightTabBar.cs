#nullable enable
using System.Collections.Generic;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using HMUI;
using UnityEngine;
using UnityEngine.UI;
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
        private static readonly Vector2 OffsetFromBottom = new Vector2(0f, -2f);
        private static readonly Vector2 BarSize = new Vector2(54f, 7f);

        private readonly MultiplayerSession _session;
        private readonly LobbyControlsPanel _controls;

        private GameObject? _root;
        private GameObject? _lobbyView;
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

        /// <summary>Mounts the switcher once at the bottom of <paramref name="rightScreen"/>.</summary>
        public void AttachTo(RectTransform rightScreen, GameObject lobbyView)
        {
            _lobbyView = lobbyView;
            if (_root != null)
            {
                return;
            }

            _root = new GameObject("XcLobbyRightTabs", typeof(RectTransform));
            var rect = (RectTransform)_root.transform;
            rect.SetParent(rightScreen, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = OffsetFromBottom;
            rect.sizeDelta = BarSize;
            _root.AddComponent<LayoutElement>().ignoreLayout = true;

            BSMLParser.Instance.Parse(Utilities.GetResourceContent(typeof(LobbyRightTabBar).Assembly, "XC.Multiplayer.UI.LobbyRightTabBarView.bsml"), _root, this);
            _root.SetActive(false);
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
