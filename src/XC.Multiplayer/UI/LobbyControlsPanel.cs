#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using UnityEngine;
using UnityEngine.UI;
using XC.Multiplayer.Session;
using XC.Protocol.Models;
using Zenject;

namespace XC.Multiplayer.UI
{
    /// <summary>
    /// XC controls in the middle of the lobby, below the vanilla Start button: room code
    /// (hidden by default), new code, leave, jump in (#6) / spectate (#3) and the host's
    /// room settings, all directly editable (no sub-menus).
    /// </summary>
    /// <remarks>
    /// Not a view controller: it is parsed into the vanilla lobby view, so it stays on the
    /// same screen plane (the bottom screen lies on the floor in VR).
    /// </remarks>
    internal sealed class LobbyControlsPanel : INotifyPropertyChanged, ITickable
    {
        private const float StatusRefreshSec = 0.5f;

        private static readonly string[] BoundProperties =
        {
            nameof(ShowCodeLabel), nameof(HasCode), nameof(CanReroll), nameof(StatusText), nameof(HasStatus), nameof(CanJoinRound),
            nameof(PublicIcon), nameof(PublicHint), nameof(IsHostCustom),
            nameof(HasLevel), nameof(BoardIcon), nameof(SettingsIcon),
        };

        private readonly MultiplayerSession _session;
        private const float GapBelowStartUnits = 2f;
        private const float PanelWidthUnits = 110f;
        private const float PanelHeightUnits = 30f;

        private GameObject? _root;
        private GameObject? _icons;
        private RectTransform? _placeBelow;

        // Icon bar right of the title bar (title text is ~ ±45 units wide around the centre).
        private static readonly Vector2 IconBarOffset = new Vector2(39f, 1.5f);
        private static readonly Vector2 IconBarSize = new Vector2(46f, 8f);
        private bool _codeVisible;
        private float _nextStatusRefresh;

        private readonly Game.Abstractions.ISongBrowserMod _songSearch;

        public LobbyControlsPanel(MultiplayerSession session, Game.Abstractions.ISongBrowserMod songSearch)
        {
            _session = session;
            _songSearch = songSearch;
        }

        [UIValue("has-song-search")]
        public bool HasSongSearch => _songSearch.IsAvailable;

        [UIAction("open-song-search")]
        private void OpenSongSearch() => _songSearch.Open();

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>Raised when the player pressed "Leave".</summary>
        public event Action? LeaveRequested;

        /// <summary>Raised when the code was shown or hidden (the title shows it too).</summary>
        public event Action? CodeVisibilityChanged;

        /// <summary>Raised when the right screen should switch (players, leaderboard, room settings).</summary>
        public event Action? BoardToggled;

        /// <summary>What the right screen shows.</summary>
        public RightPanel Right { get; private set; } = RightPanel.Players;

        /// <summary>True while the right screen shows the level leaderboard instead of the players.</summary>
        public bool ShowsLeaderboard => Right == RightPanel.Leaderboard;

        [UIValue("has-level")]
        public bool HasLevel => _session.Room?.Selection != null;

        // BSML binds hover hints only once, so the tooltip names both directions.
        [UIValue("board-icon")]
        public string BoardIcon => ShowsLeaderboard ? "#FriendsIcon" : "#ScoresIcon";

        [UIValue("settings-icon")]
        public string SettingsIcon => Right == RightPanel.Settings ? "#FriendsIcon" : "#SettingsIcon";

        /// <summary>Back to the player list (e.g. new level, leaving the lobby screen).</summary>
        public void ResetBoard()
        {
            Right = RightPanel.Players;
            Refresh();
        }

        [UIAction("toggle-board")]
        private void ToggleBoard() => Switch(RightPanel.Leaderboard);

        [UIAction("toggle-settings")]
        private void ToggleSettings() => Switch(RightPanel.Settings);

        private void Switch(RightPanel panel)
        {
            Right = Right == panel ? RightPanel.Players : panel;
            Refresh();
            BoardToggled?.Invoke();
        }

        /// <summary>True if the room code may be shown (title bar).</summary>
        public bool CodeVisible => _codeVisible;

        /// <summary>Label of the show/hide action (kept for tests and logs).</summary>
        public string ShowCodeLabel => _codeVisible ? "Hide" : "Show";

        [UIValue("has-code")]
        public bool HasCode => _session.Room?.IsQuickPlay == false;

        [UIValue("can-reroll")]
        public bool CanReroll => _session.Room?.IsHost == true && !_session.Room.IsQuickPlay;

        [UIValue("status-text")]
        public string StatusText
        {
            get
            {
                RoomModel? room = _session.Room;
                if (room == null)
                {
                    return string.Empty;
                }

                long secondsLeft = Math.Max(0, (room.CountdownEndServerMs - _session.ServerTimeMs + 999) / 1000);
                return room.StartStage switch
                {
                    StartStage.WaitingForMaps => $"<color=#FFD54F>Waiting for downloads ({secondsLeft} s)</color>",
                    StartStage.Countdown => $"<color=#FFD54F>Starting in {secondsLeft} s</color>",
                    _ when room.IsQuickPlay && room.Phase == RoomPhase.Lobby => "Suggest a level and press Ready",
                    _ when room.Phase == RoomPhase.Lobby && room.PickerPlayerId == room.LocalPlayerId && !room.IsHost => "<color=#00E5FF>Your turn: pick the song</color>",
                    _ when room.Phase == RoomPhase.Lobby && room.PickerPlayerId != room.HostPlayerId && room.PickerPlayerId != 0 => $"{room.NameOf(room.PickerPlayerId)} picks the song",
                    _ when room.Phase == RoomPhase.Lobby && room.Settings.SongSelection == SongPickMode.Vote => "Vote: suggest a song, the most wanted one is played",
                    _ => string.Empty,
                };
            }
        }

        [UIValue("has-status")]
        public bool HasStatus => StatusText.Length > 0;

        [UIValue("can-join-round")]
        public bool CanJoinRound => _session.Room?.Phase == RoomPhase.Playing && _session.Round == null;

        [UIValue("is-host-custom")]
        public bool IsHostCustom => CanReroll;

        [UIValue("public-icon")]
        public string PublicIcon => _session.Room?.Settings.IsPublic == true ? "#GlobalIcon" : "#LockIcon";

        [UIValue("public-hint")]
        public string PublicHint => _session.Room?.Settings.IsPublic == true
            ? "Public: listed in the server browser. Click to make it private."
            : "Private: only joinable with the code. Click to list it in the server browser.";

        /// <summary>Short room status for the title bar ("Public", "Private", "Quick Play").</summary>
        public string RoomStatus => _session.Room switch
        {
            null => string.Empty,
            RoomModel { IsQuickPlay: true } => "Quick Play",
            RoomModel room => room.Settings.IsPublic ? "Public" : "Private",
        };

        [UIAction("toggle-public")]
        private void TogglePublic() => _session.ChangeSettings(s => s.IsPublic = !s.IsPublic);

        /// <summary>Builds the panel inside <paramref name="lobbyView"/> once, below <paramref name="placeBelow"/>.</summary>
        public void AttachTo(RectTransform lobbyView, RectTransform placeBelow)
        {
            _placeBelow = placeBelow;
            if (_root != null)
            {
                return;
            }

            _root = new GameObject("XcLobbyControls", typeof(RectTransform));
            var rect = (RectTransform)_root.transform;
            rect.SetParent(lobbyView, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(PanelWidthUnits, PanelHeightUnits);
            _root.AddComponent<LayoutElement>().ignoreLayout = true;   // vanilla layout groups must not move it

            BSMLParser.Instance.Parse(Utilities.GetResourceContent(typeof(LobbyControlsPanel).Assembly, "XC.Multiplayer.UI.LobbyControlsView.bsml"), _root, this);

            _icons = new GameObject("XcLobbyIcons", typeof(RectTransform));
            var icons = (RectTransform)_icons.transform;
            icons.SetParent(lobbyView, false);
            icons.anchorMin = icons.anchorMax = new Vector2(0.5f, 1f);
            icons.pivot = new Vector2(0f, 0f);
            icons.anchoredPosition = IconBarOffset;
            icons.sizeDelta = IconBarSize;
            _icons.AddComponent<LayoutElement>().ignoreLayout = true;
            BSMLParser.Instance.Parse(Utilities.GetResourceContent(typeof(LobbyControlsPanel).Assembly, "XC.Multiplayer.UI.LobbyIconBarView.bsml"), _icons, this);
        }

        /// <summary>Shows or hides the panel (only visible while the XC lobby is shown).</summary>
        public void SetVisible(bool visible)
        {
            if (_root == null)
            {
                return;
            }

            _root.SetActive(visible);
            _icons?.SetActive(visible);
            if (visible)
            {
                Place();
            }
        }

        /// <summary>
        /// Below the Start/Ready button. The vanilla layout settles only after the view is
        /// shown (and the button hides during countdowns), so this runs again while visible;
        /// the last good position is kept while the button is hidden.
        /// </summary>
        private void Place()
        {
            if (_root == null || _placeBelow == null || !_placeBelow.gameObject.activeInHierarchy || _placeBelow.rect.height <= 0f)
            {
                return;
            }

            var rect = (RectTransform)_root.transform;
            var parent = (RectTransform)rect.parent;
            Vector3 bottom = parent.InverseTransformPoint(_placeBelow.TransformPoint(new Vector3(_placeBelow.rect.center.x, _placeBelow.rect.yMin, 0f)));
            rect.localPosition = new Vector3(0f, bottom.y - GapBelowStartUnits, 0f);
        }

        /// <summary>Re-reads all bound values (call on room changes).</summary>
        public void Refresh()
        {
            foreach (string property in BoundProperties)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
            }
        }

        public void Tick()
        {
            // The countdown and ping change without room events.
            if (_root != null && _root.activeInHierarchy && Time.unscaledTime >= _nextStatusRefresh)
            {
                _nextStatusRefresh = Time.unscaledTime + StatusRefreshSec;
                Place();
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusText)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasStatus)));
            }
        }

        /// <summary>Hides the code again (new room).</summary>
        public void ResetCodeVisibility() => _codeVisible = false;

        [UIAction("toggle-code")]
        private void ToggleCode()
        {
            _codeVisible = !_codeVisible;
            Refresh();
            CodeVisibilityChanged?.Invoke();
        }

        [UIAction("reroll-code")]
        private void RerollCode() => _session.RerollCode();

        [UIAction("join-round")]
        private void JoinRound() => _session.JoinRound();

        [UIAction("spectate")]
        private void Spectate() => _session.Spectate();

        [UIAction("leave")]
        private void Leave() => LeaveRequested?.Invoke();
    }
}
