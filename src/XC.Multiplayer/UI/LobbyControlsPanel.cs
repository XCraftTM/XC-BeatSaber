#nullable enable
using System;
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
    /// XC controls in the middle of the lobby (below the vanilla Start button) plus the 3 quick
    /// icon buttons in the top title bar (show/hide code, reroll code, public/private lock).
    /// </summary>
    /// <remarks>
    /// The icon bar is attached directly to <c>TitleViewController.rectTransform</c> so Beat Saber's
    /// TopScreen <c>VRGraphicRaycaster</c> receives all hover and click events cleanly (parenting
    /// above the main screen's top edge caused TopScreen to swallow raycasts).
    /// </remarks>
    internal sealed class LobbyControlsPanel : INotifyPropertyChanged, ITickable
    {
        private const float StatusRefreshSec = 0.5f;

        private static readonly string[] BoundProperties =
        {
            nameof(ShowCodeLabel), nameof(HasCode), nameof(CanReroll), nameof(StatusText), nameof(HasStatus),
            nameof(CanCancelStart), nameof(CanJoinRound), nameof(CanWatch), nameof(CanStopRound), nameof(HasRunningControls),
            nameof(PublicIcon), nameof(PublicHint), nameof(IsHostCustom),
            nameof(HasLevel),
        };

        private readonly MultiplayerSession _session;
        private readonly Game.Abstractions.ISongBrowserMod _songSearch;

        private const float GapBelowStartUnits = 2f;
        private const float PanelWidthUnits = 110f;
        private const float PanelHeightUnits = 34f;

        // Placed on TitleViewController (TopScreen) right of the centered title text.
        private static readonly Vector2 TitleIconBarOffset = new Vector2(44f, 0f);
        private static readonly Vector2 TitleIconBarSize = new Vector2(28f, 8f);

        private GameObject? _root;
        private GameObject? _icons;
        private RectTransform? _placeBelow;
        private RectTransform? _placeBelowFallback;
        private bool _visible;
        private bool _codeVisible;
        private float _nextStatusRefresh;

        public LobbyControlsPanel(MultiplayerSession session, Game.Abstractions.ISongBrowserMod songSearch)
        {
            _session = session;
            _songSearch = songSearch;
        }

        public bool HasSongSearch => _songSearch.IsAvailable;

        public void OpenSongSearch() => _songSearch.Open();

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>Raised when the player pressed "Leave".</summary>
        public event Action? LeaveRequested;

        /// <summary>Raised when the code was shown or hidden (the title shows it too).</summary>
        public event Action? CodeVisibilityChanged;

        /// <summary>Raised when the right screen should switch (players, leaderboard, settings).</summary>
        public event Action? BoardToggled;

        /// <summary>What the right screen shows.</summary>
        public RightPanel Right { get; private set; } = RightPanel.Players;

        /// <summary>True while the right screen shows the level leaderboard instead of the players.</summary>
        public bool ShowsLeaderboard => Right == RightPanel.Leaderboard;

        /// <summary>True while the right screen shows XC Multiplayer client settings.</summary>
        public bool ShowsModSettings => Right == RightPanel.ModSettings;

        [UIValue("has-level")]
        public bool HasLevel => _session.Room?.Selection != null;

        /// <summary>Back to the player list (e.g. new level, leaving the lobby screen).</summary>
        public void ResetBoard()
        {
            Right = RightPanel.Players;
            Refresh();
        }

        public void ToggleBoard() => Switch(RightPanel.Leaderboard);

        public void ToggleModSettings() => Switch(RightPanel.ModSettings);

        public void SetRightPanel(RightPanel panel)
        {
            if (Right == panel)
            {
                return;
            }

            Right = panel;
            Refresh();
            BoardToggled?.Invoke();
        }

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
                    _ when room.Phase == RoomPhase.Playing && !_session.IsInLevel => "<color=#00E5FF>Round in progress</color>",
                    _ when room.Phase == RoomPhase.Loading && !_session.IsInLevel => "<color=#FFD54F>Players loading level…</color>",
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

        [UIValue("can-cancel-start")]
        public bool CanCancelStart => _session.Room is { IsHost: true, Phase: RoomPhase.Lobby } room && room.StartStage != StartStage.None;

        [UIValue("can-join-round")]
        public bool CanJoinRound => CanEnterLevel && _session.Room is RoomModel room && !room.ViolatesRules(room.LocalPlayerId);

        [UIValue("can-watch")]
        public bool CanWatch => CanEnterLevel && _session.Room is RoomModel room
            && room.CurrentParticipants.Any(id => id != room.LocalPlayerId);

        private bool CanEnterLevel => _session.Room is { Phase: RoomPhase.Playing } room
            && room.LocalPlayer?.MapAvailability == MapAvailability.Ready
            && !_session.IsInLevel && _session.Round == null;

        [UIValue("can-stop-round")]
        public bool CanStopRound => _session.Room is { IsHost: true } room
            && !_session.IsInLevel
            && (room.Phase == RoomPhase.Playing || room.Phase == RoomPhase.Loading);

        [UIValue("has-running-controls")]
        public bool HasRunningControls => CanJoinRound || CanWatch;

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

        /// <summary>
        /// Builds the center panel inside <paramref name="lobbyView"/> below <paramref name="placeBelow"/>
        /// and attaches the 3 quick icon buttons directly onto <paramref name="titleBar"/> (TopScreen).
        /// </summary>
        public void AttachTo(RectTransform lobbyView, RectTransform placeBelow, RectTransform? titleBar, RectTransform? placeBelowFallback = null)
        {
            _placeBelow = placeBelow;
            _placeBelowFallback = placeBelowFallback;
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
            if (titleBar != null)
            {
                icons.SetParent(titleBar, false);
                icons.anchorMin = icons.anchorMax = new Vector2(0.5f, 0.5f);
                icons.pivot = new Vector2(0f, 0.5f);
                icons.anchoredPosition = TitleIconBarOffset;
            }
            else
            {
                icons.SetParent(lobbyView, false);
                icons.anchorMin = icons.anchorMax = new Vector2(0.5f, 1f);
                icons.pivot = new Vector2(0f, 0f);
                icons.anchoredPosition = new Vector2(44f, 1.5f);
            }

            icons.sizeDelta = TitleIconBarSize;
            _icons.AddComponent<LayoutElement>().ignoreLayout = true;
            BSMLParser.Instance.Parse(Utilities.GetResourceContent(typeof(LobbyControlsPanel).Assembly, "XC.Multiplayer.UI.LobbyIconBarView.bsml"), _icons, this);
            EnlargeQuickIcons(_icons);
        }

        private static void EnlargeQuickIcons(GameObject iconBar)
        {
            foreach (Button button in iconBar.GetComponentsInChildren<Button>(true))
            {
                Transform? content = button.transform.Find("Content");
                if (content != null && content.TryGetComponent(out LayoutGroup layout))
                {
                    layout.padding = new RectOffset(1, 1, 1, 1);
                }

                Transform? icon = content != null ? content.Find("Icon") : button.transform.Find("Icon");
                if (icon != null)
                {
                    icon.localScale = new Vector3(1.5f, 1.5f, 1f);
                }
            }
        }

        /// <summary>Shows or hides the panel (only visible while the XC lobby is shown).</summary>
        public void SetVisible(bool visible)
        {
            _visible = visible;
            if (_root == null)
            {
                return;
            }

            _root.SetActive(visible);
            _icons?.SetActive(visible && _root.activeInHierarchy);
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
            RectTransform? anchor = (_placeBelow != null && _placeBelow.gameObject.activeInHierarchy && _placeBelow.rect.height > 0f)
                ? _placeBelow
                : (_placeBelowFallback != null && _placeBelowFallback.gameObject.activeInHierarchy && _placeBelowFallback.rect.height > 0f)
                    ? _placeBelowFallback
                    : null;
            if (_root == null || anchor == null)
            {
                return;
            }

            var rect = (RectTransform)_root.transform;
            var parent = (RectTransform)rect.parent;
            Vector3 bottom = parent.InverseTransformPoint(anchor.TransformPoint(new Vector3(anchor.rect.center.x, anchor.rect.yMin, 0f)));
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
            // Keep title bar icons strictly synced with whether the lobby view is actually visible
            // (so opening song selection, modifiers, BetterSongSearch or results hides them immediately).
            if (_icons != null)
            {
                bool showIcons = _visible && _root != null && _root.activeInHierarchy;
                if (_icons.activeSelf != showIcons)
                {
                    _icons.SetActive(showIcons);
                }
            }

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

        [UIAction("cancel-start")]
        private void CancelStart() => _session.CancelStart();

        [UIAction("join-round")]
        private void JoinRound() => _session.JoinRound();

        [UIAction("spectate")]
        private void Spectate() => _session.Spectate();

        [UIAction("stop-round")]
        private void StopRound() => _session.StopRound();

        [UIAction("leave")]
        private void Leave() => LeaveRequested?.Invoke();
    }
}
