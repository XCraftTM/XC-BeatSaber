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
        private const string HiddenCode = "• • • • •";

        /// <summary>Visible name of the room code text when hidden (harness checks it).</summary>
        public const string HiddenCodeText = HiddenCode;
        private const float StatusRefreshSec = 0.5f;

        private static readonly string[] BoundProperties =
        {
            nameof(CodeText), nameof(ShowCodeLabel), nameof(HasCode), nameof(CanReroll), nameof(StatusText), nameof(CanJoinRound),
            nameof(ShowSettings), nameof(ShowSummary), nameof(SettingsSummary), nameof(ResultsTimeout), nameof(AllowSubmission),
            nameof(Layout), nameof(ForbiddenMods), nameof(PublicIcon), nameof(PublicHint), nameof(IsHostCustom),
            nameof(HasLevel), nameof(BoardIcon),
        };

        private static readonly Dictionary<PlayerLayout, string> LayoutNames = new Dictionary<PlayerLayout, string>
        {
            [PlayerLayout.Lanes] = "Lanes",
            [PlayerLayout.Gallery] = "Gallery",
        };

        private readonly MultiplayerSession _session;
        private const float GapBelowStartUnits = 2f;
        private const float PanelWidthUnits = 110f;
        private const float PanelHeightUnits = 40f;

        private GameObject? _root;
        private RectTransform? _placeBelow;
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

        /// <summary>Raised when the right screen should switch between players and leaderboard.</summary>
        public event Action? BoardToggled;

        /// <summary>True while the right screen shows the level leaderboard instead of the players.</summary>
        public bool ShowsLeaderboard { get; private set; }

        [UIValue("has-level")]
        public bool HasLevel => _session.Room?.Selection != null;

        // BSML binds hover hints only once, so the tooltip names both directions.
        [UIValue("board-icon")]
        public string BoardIcon => ShowsLeaderboard ? "#FriendsIcon" : "#ScoresIcon";

        /// <summary>Back to the player list (e.g. new level, leaving the lobby screen).</summary>
        public void ResetBoard()
        {
            ShowsLeaderboard = false;
            Refresh();
        }

        [UIAction("toggle-board")]
        private void ToggleBoard()
        {
            ShowsLeaderboard = !ShowsLeaderboard;
            Refresh();
            BoardToggled?.Invoke();
        }

        /// <summary>True if the room code may be shown (title bar).</summary>
        public bool CodeVisible => _codeVisible;

        [UIValue("code-text")]
        public string CodeText => _session.Room switch
        {
            null => string.Empty,
            RoomModel { IsQuickPlay: true } room => $"<color=#00E5FF>{DifficultyText(room.Difficulties)}</color>",
            RoomModel room => $"<color=#00E5FF>{(_codeVisible ? room.Code : HiddenCode)}</color>",
        };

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
                if (room == null || _session.Connection == null)
                {
                    return string.Empty;
                }

                long secondsLeft = Math.Max(0, (room.CountdownEndServerMs - _session.ServerTimeMs + 999) / 1000);
                string countdown = room.StartStage switch
                {
                    StartStage.WaitingForMaps => $"<color=#FFD54F>Waiting for downloads ({secondsLeft} s)</color> · ",
                    StartStage.Countdown => $"<color=#FFD54F>Starting in {secondsLeft} s</color> · ",
                    _ => room.IsQuickPlay && room.Phase == RoomPhase.Lobby ? "Suggest a level and press Ready · " : string.Empty,
                };
                return $"{countdown}ping {_session.Connection.PingMs} ms · clock ±{_session.Connection.Clock.SpreadMs} ms";
            }
        }

        [UIValue("can-join-round")]
        public bool CanJoinRound => _session.Room?.Phase == RoomPhase.Playing && _session.Round == null;

        [UIValue("show-settings")]
        public bool ShowSettings => _session.Room?.IsHost == true;

        [UIValue("show-summary")]
        public bool ShowSummary => _session.Room != null && !ShowSettings;

        [UIValue("settings-summary")]
        public string SettingsSummary
        {
            get
            {
                RoomModel? room = _session.Room;
                if (room == null)
                {
                    return string.Empty;
                }

                string rules = room.ForbiddenModIds.Count == 0 ? "no forbidden mods" : "forbidden: " + string.Join(", ", room.ForbiddenModIds);
                return $"Players: {LayoutNames[room.Settings.Layout]} · results {room.Settings.ResultsTimeoutSec} s · " +
                       $"upload {(room.Settings.AllowScoreSubmission ? "on" : "off")} · {rules}";
            }
        }

        [UIValue("results-timeout")]
        public int ResultsTimeout
        {
            get => _session.Room?.Settings.ResultsTimeoutSec ?? RoomSettings.DefaultResultsTimeoutSec;
            set => ChangeSettings(s => s.ResultsTimeoutSec = (ushort)value);
        }

        [UIValue("allow-submission")]
        public bool AllowSubmission
        {
            get => _session.Room?.Settings.AllowScoreSubmission ?? false;
            set => ChangeSettings(s => s.AllowScoreSubmission = value);
        }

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

        [UIAction("format-seconds")]
        private string FormatSeconds(int seconds) => $"{seconds} s";

        [UIAction("toggle-public")]
        private void TogglePublic() => ChangeSettings(s => s.IsPublic = !s.IsPublic);

        [UIValue("layout-options")]
        public List<object> LayoutOptions => LayoutNames.Values.Cast<object>().ToList();

        [UIValue("layout")]
        public string Layout
        {
            get => LayoutNames[_session.Room?.Settings.Layout ?? PlayerLayout.Lanes];
            set => ChangeSettings(s => s.Layout = LayoutNames.First(pair => pair.Value == value).Key);
        }

        [UIValue("forbidden-mods")]
        public string ForbiddenMods
        {
            get => string.Join(", ", _session.Room?.ForbiddenModIds ?? Array.Empty<string>());
            set
            {
                if (_session.Room?.IsHost == true)
                {
                    _session.UpdateRules(value.Split(',').Select(id => id.Trim()).Where(id => id.Length > 0));
                }
            }
        }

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
        }

        /// <summary>Shows or hides the panel (only visible while the XC lobby is shown).</summary>
        public void SetVisible(bool visible)
        {
            if (_root == null)
            {
                return;
            }

            _root.SetActive(visible);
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

        private void ChangeSettings(Action<RoomSettings> change)
        {
            RoomSettings? current = _session.Room?.Settings;
            if (current == null || _session.Room?.IsHost != true)
            {
                return;
            }

            RoomSettings updated = current.Copy();
            change(updated);
            if (updated.ResultsTimeoutSec != current.ResultsTimeoutSec || updated.AllowScoreSubmission != current.AllowScoreSubmission
                || updated.IsPublic != current.IsPublic || updated.Layout != current.Layout)
            {
                _session.UpdateSettings(updated);
            }
        }

        private static string DifficultyText(DifficultyMask mask) => mask == DifficultyMask.All
            ? "All difficulties"
            : string.Join(", ", Enum.GetValues(typeof(Difficulty)).Cast<Difficulty>().Where(d => mask.Contains(d)).Select(d => d == Difficulty.ExpertPlus ? "Expert+" : d.ToString()));
    }
}
