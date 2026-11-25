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

namespace XC.Multiplayer.UI
{
    /// <summary>
    /// Content of the "Multiplayer" tab left of the lobby: room code (stars until pressed),
    /// new code, song search, players/leaderboard switch and all room settings. The host edits
    /// the settings, everybody else sees them read-only.
    /// </summary>
    /// <remarks>
    /// Not a view controller: the adapter hands over the game's own multiplayer tab panel
    /// (Game/V1_40_8), so the tab sits first in the game's tab bar like in vanilla multiplayer.
    /// </remarks>
    internal sealed class RoomOptionsTab : INotifyPropertyChanged
    {
        private const float ReadOnlyAlpha = 0.6f;
        private const string HiddenCode = "*****";

        private static readonly Dictionary<PlayerLayout, string> LayoutNames = new Dictionary<PlayerLayout, string>
        {
            [PlayerLayout.Lanes] = "Lanes",
            [PlayerLayout.Gallery] = "Gallery",
        };

        private static readonly Dictionary<SongPickMode, string> PickModeNames = new Dictionary<SongPickMode, string>
        {
            [SongPickMode.HostPicks] = "Host picks",
            [SongPickMode.Vote] = "Vote",
            [SongPickMode.RoundRobin] = "Round robin",
            [SongPickMode.RandomPlayer] = "Random player",
        };

        private static readonly string[] Bound =
        {
            nameof(HasCode), nameof(CodeText), nameof(CanReroll), nameof(HasLevel), nameof(BoardText), nameof(Hint),
            nameof(IsPublic), nameof(Layout), nameof(ResultsTimeout), nameof(AllowSubmission), nameof(ForbiddenMods),
            nameof(PickMode), nameof(PerPlayerDifficulty), nameof(PerPlayerModifiers), nameof(Countdown), nameof(SkipResults),
        };

        private readonly MultiplayerSession _session;
        private readonly LobbyViewState _view;
        private readonly Game.Abstractions.ISongBrowserMod _songSearch;
        private GameObject? _root;

        [UIObject("controls")]
        private GameObject _controls = null!;

        public RoomOptionsTab(MultiplayerSession session, LobbyViewState view, Game.Abstractions.ISongBrowserMod songSearch)
        {
            _session = session;
            _view = view;
            _songSearch = songSearch;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        [UIValue("has-code")]
        public bool HasCode => _session.Room?.IsQuickPlay == false;

        /// <summary>The code on the button: stars until the player chose to show it.</summary>
        [UIValue("code-text")]
        public string CodeText => _view.CodeVisible ? _session.Room?.Code ?? string.Empty : HiddenCode;

        [UIValue("can-reroll")]
        public bool CanReroll => _session.Room?.IsHost == true && !_session.Room.IsQuickPlay;

        [UIValue("has-song-search")]
        public bool HasSongSearch => _songSearch.IsAvailable;

        [UIValue("has-level")]
        public bool HasLevel => _session.Room?.Selection != null;

        [UIValue("board-text")]
        public string BoardText => _view.ShowsLeaderboard ? "Show players" : "Show leaderboard";

        [UIValue("hint")]
        public string Hint => _session.Room?.IsHost == true ? "Changes apply to everybody right away" : "Only the host can change these";

        [UIValue("is-public")]
        public bool IsPublic
        {
            get => _session.Room?.Settings.IsPublic ?? false;
            set => _session.ChangeSettings(s => s.IsPublic = value);
        }

        [UIValue("layout-options")]
        public List<object> LayoutOptions => LayoutNames.Values.Cast<object>().ToList();

        [UIValue("layout")]
        public string Layout
        {
            get => LayoutNames[_session.Room?.Settings.Layout ?? PlayerLayout.Lanes];
            set => _session.ChangeSettings(s => s.Layout = LayoutNames.First(pair => pair.Value == value).Key);
        }

        [UIValue("pick-mode-options")]
        public List<object> PickModeOptions => PickModeNames.Values.Cast<object>().ToList();

        [UIValue("pick-mode")]
        public string PickMode
        {
            get => PickModeNames[_session.Room?.Settings.SongSelection ?? SongPickMode.HostPicks];
            set => _session.ChangeSettings(s => s.SongSelection = PickModeNames.First(pair => pair.Value == value).Key);
        }

        [UIValue("per-player-difficulty")]
        public bool PerPlayerDifficulty
        {
            get => _session.Room?.Settings.PerPlayerDifficulty ?? false;
            set => _session.ChangeSettings(s => s.PerPlayerDifficulty = value);
        }

        [UIValue("per-player-modifiers")]
        public bool PerPlayerModifiers
        {
            get => _session.Room?.Settings.PerPlayerModifiers ?? false;
            set => _session.ChangeSettings(s => s.PerPlayerModifiers = value);
        }

        [UIValue("countdown")]
        public int Countdown
        {
            get => _session.Room?.Settings.CountdownSec ?? RoomSettings.DefaultCountdownSec;
            set => _session.ChangeSettings(s => s.CountdownSec = (byte)value);
        }

        [UIValue("skip-results")]
        public bool SkipResults
        {
            get => _session.Room?.Settings.SkipResults ?? false;
            set => _session.ChangeSettings(s => s.SkipResults = value);
        }

        [UIValue("results-timeout")]
        public int ResultsTimeout
        {
            get => _session.Room?.Settings.ResultsTimeoutSec ?? RoomSettings.DefaultResultsTimeoutSec;
            set => _session.ChangeSettings(s => s.ResultsTimeoutSec = (ushort)value);
        }

        [UIValue("allow-submission")]
        public bool AllowSubmission
        {
            get => _session.Room?.Settings.AllowScoreSubmission ?? false;
            set => _session.ChangeSettings(s => s.AllowScoreSubmission = value);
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

        /// <summary>Builds the content inside <paramref name="panel"/> (the tab's panel) once.</summary>
        public void AttachTo(RectTransform panel)
        {
            if (_root != null)
            {
                return;
            }

            _root = new GameObject("XcRoomOptions", typeof(RectTransform));
            var rect = (RectTransform)_root.transform;
            rect.SetParent(panel, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;
            _root.AddComponent<LayoutElement>().ignoreLayout = true;   // the panel's own layout must not move it
            BSMLParser.Instance.Parse(Utilities.GetResourceContent(typeof(RoomOptionsTab).Assembly, "XC.Multiplayer.UI.RoomOptionsTabView.bsml"), _root, this);
            _root.SetActive(false);
        }

        /// <summary>Shows the content (only while the XC lobby uses the tab).</summary>
        public void SetVisible(bool visible)
        {
            if (_root != null && _root.activeSelf != visible)
            {
                _root.SetActive(visible);
            }
        }

        /// <summary>Re-reads the room (call on room and view changes).</summary>
        public void Refresh()
        {
            foreach (string property in Bound)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
            }

            if (_controls != null)
            {
                CanvasGroup group = _controls.GetComponent<CanvasGroup>() ?? _controls.AddComponent<CanvasGroup>();
                bool host = _session.Room?.IsHost == true;
                group.interactable = host;
                group.alpha = host ? 1f : ReadOnlyAlpha;
            }
        }

        [UIAction("toggle-code")]
        private void ToggleCode() => _view.ToggleCode();

        [UIAction("reroll-code")]
        private void RerollCode() => _session.RerollCode();

        [UIAction("open-song-search")]
        private void OpenSongSearch() => _songSearch.Open();

        [UIAction("toggle-board")]
        private void ToggleBoard() => _view.ToggleLeaderboard();

        [UIAction("format-seconds")]
        private string FormatSeconds(int seconds) => $"{seconds} s";
    }
}
