#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.ViewControllers;
using UnityEngine;
using XC.Multiplayer.Session;
using XC.Protocol.Models;
using Zenject;

namespace XC.Multiplayer.UI
{
    /// <summary>
    /// Room settings on the right lobby screen (gear icon next to the title). The host edits
    /// them, everybody else sees them read-only. Kept out of the centre on purpose: these are
    /// not settings one changes between two songs.
    /// </summary>
    [ViewDefinition("XC.Multiplayer.UI.RoomSettingsView.bsml")]
    internal sealed class RoomSettingsViewController : BSMLAutomaticViewController
    {
        private const float ReadOnlyAlpha = 0.6f;

        private static readonly Dictionary<PlayerLayout, string> LayoutNames = new Dictionary<PlayerLayout, string>
        {
            [PlayerLayout.Lanes] = "Lanes",
            [PlayerLayout.Front] = "Front",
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
            nameof(Hint), nameof(IsPublic), nameof(Layout), nameof(ResultsTimeout), nameof(AllowSubmission), nameof(ForbiddenMods),
            nameof(PickMode), nameof(PerPlayerDifficulty), nameof(PerPlayerModifiers), nameof(Countdown), nameof(SkipResults),
        };

        private MultiplayerSession _session = null!;

        [UIObject("controls")]
        private GameObject _controls = null!;

        [Inject]
        public void Construct(MultiplayerSession session) => _session = session;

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
            get => LayoutNames.TryGetValue(_session.Room?.Settings.Layout ?? PlayerLayout.Lanes, out string? label) ? label : LayoutNames[PlayerLayout.Lanes];
            set
            {
                KeyValuePair<PlayerLayout, string> match = LayoutNames.FirstOrDefault(pair => pair.Value == value);
                if (match.Value != null)
                {
                    _session.ChangeSettings(s => s.Layout = match.Key);
                }
            }
        }

        [UIValue("pick-mode-options")]
        public List<object> PickModeOptions => PickModeNames.Values.Cast<object>().ToList();

        [UIValue("pick-mode")]
        public string PickMode
        {
            get => PickModeNames.TryGetValue(_session.Room?.Settings.SongSelection ?? SongPickMode.HostPicks, out string? label) ? label : PickModeNames[SongPickMode.HostPicks];
            set
            {
                KeyValuePair<SongPickMode, string> match = PickModeNames.FirstOrDefault(pair => pair.Value == value);
                if (match.Value != null)
                {
                    _session.ChangeSettings(s => s.SongSelection = match.Key);
                }
            }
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
                    _session.UpdateRules((value ?? string.Empty).Split(',').Select(id => id.Trim()).Where(id => id.Length > 0));
                }
            }
        }

        /// <summary>Re-reads the room (call on room changes while shown).</summary>
        public void Refresh()
        {
            if (!isActivated)
            {
                return;
            }

            foreach (string property in Bound)
            {
                NotifyPropertyChanged(property);
            }

            if (_controls != null)
            {
                if (!_controls.TryGetComponent(out CanvasGroup group))
                {
                    group = _controls.AddComponent<CanvasGroup>();
                }

                bool host = _session.Room?.IsHost == true;
                group.interactable = host;
                group.alpha = host ? 1f : ReadOnlyAlpha;
            }
        }

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            base.DidActivate(firstActivation, addedToHierarchy, screenSystemEnabling);
            Refresh();
        }

        [UIAction("format-seconds")]
        private string FormatSeconds(int seconds) => $"{seconds} s";
    }
}
