#nullable enable
using System.Collections.Generic;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using HMUI;
using UnityEngine;
using UnityEngine.UI;

namespace XC.Multiplayer.UI
{
    /// <summary>
    /// "Lobby" / "Global" tabs below the right lobby screen: the room's player list or the
    /// leaderboard of the selected level (BeatLeader/ScoreSaber hook into the game's leaderboard).
    /// </summary>
    /// <remarks>
    /// Parsed into the right screen itself, not into one of its views, so it stays while the
    /// screen switches between the player list and the leaderboard.
    /// </remarks>
    internal sealed class RightScreenSwitcher
    {
        private const int LobbyTab = 0;
        private const int GlobalTab = 1;
        private const float GapAboveBottomUnits = 1f;
        private static readonly Vector2 Size = new Vector2(60f, 7f);

        /// <summary>Height the tabs take at the bottom of the screen; the leaderboard moves up by this much.</summary>
        public const float ReservedHeightUnits = 9f;

        private readonly LobbyViewState _view;
        private GameObject? _root;

        [UIComponent("segments")]
        private TextSegmentedControl _segments = null!;

        public RightScreenSwitcher(LobbyViewState view) => _view = view;

        [UIValue("tabs")]
        private List<object> Tabs => new List<object> { "Lobby", "Global" };

        /// <summary>Builds the tabs at the bottom of <paramref name="rightScreen"/> once.</summary>
        public void AttachTo(RectTransform rightScreen)
        {
            if (_root != null)
            {
                return;
            }

            _root = new GameObject("XcRightScreenTabs", typeof(RectTransform));
            var rect = (RectTransform)_root.transform;
            rect.SetParent(rightScreen, false);
            rect.SetAsLastSibling();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);   // inside the bottom edge: below it the tabs would lie on the floor
            rect.anchoredPosition = new Vector2(0f, GapAboveBottomUnits);
            rect.sizeDelta = Size;
            _root.AddComponent<LayoutElement>().ignoreLayout = true;
            BSMLParser.Instance.Parse(Utilities.GetResourceContent(typeof(RightScreenSwitcher).Assembly, "XC.Multiplayer.UI.RightScreenSwitcherView.bsml"), _root, this);
            _root.SetActive(false);
        }

        /// <summary>Shown in the lobby while a level is selected (the leaderboard needs one).</summary>
        public void SetVisible(bool visible)
        {
            if (_root == null)
            {
                return;
            }

            if (_root.activeSelf != visible)
            {
                _root.SetActive(visible);
            }

            if (visible && _segments != null)
            {
                int wanted = _view.ShowsLeaderboard ? GlobalTab : LobbyTab;
                if (_segments.selectedCellNumber != wanted)
                {
                    _segments.SelectCellWithNumber(wanted);
                }
            }
        }

        [UIAction("tab-selected")]
        private void TabSelected(SegmentedControl control, int index) => _view.SetShowsLeaderboard(index == GlobalTab);
    }
}
