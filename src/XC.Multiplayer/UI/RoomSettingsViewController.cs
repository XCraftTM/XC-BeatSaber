#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using BeatSaberMarkupLanguage.ViewControllers;
using IPA.Utilities;
using UnityEngine;
using UnityEngine.UI;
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
        private const float ReadOnlyAlpha = 0.45f;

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
            nameof(Hint), nameof(IsHost), nameof(IsGuest),
            nameof(IsPublic), nameof(Layout), nameof(ResultsTimeout), nameof(AllowSubmission), nameof(ForbiddenMods),
            nameof(PickMode), nameof(PerPlayerDifficulty), nameof(PerPlayerModifiers), nameof(Countdown), nameof(SkipResults),
        };

        private MultiplayerSession _session = null!;
        private BSMLScrollView? _scrollView;
        private RectTransform? _scrollContent;
        private RectTransform? _rowsContainer;

        [UIObject("controls")]
        private GameObject _controls = null!;

        [UIObject("guest-notice-row")]
        private GameObject? _guestNoticeRow = null;

        [Inject]
        public void Construct(MultiplayerSession session) => _session = session;

        [UIValue("hint")]
        public string Hint => IsHost ? "Changes apply to everybody right away" : "Only the host can change these";

        [UIValue("is-host")]
        public bool IsHost => _session.Room?.IsHost == true;

        [UIValue("is-guest")]
        public bool IsGuest => _session.Room != null && !_session.Room.IsHost;

        [UIValue("is-public")]
        public bool IsPublic
        {
            get => _session.Room?.Settings.IsPublic ?? false;
            set
            {
                if (!EnsureHostEditable(nameof(IsPublic)))
                {
                    return;
                }

                _session.ChangeSettings(s => s.IsPublic = value);
            }
        }

        [UIValue("layout-options")]
        public List<object> LayoutOptions => LayoutNames.Values.Cast<object>().ToList();

        [UIValue("layout")]
        public string Layout
        {
            get => LayoutNames.TryGetValue(_session.Room?.Settings.Layout ?? PlayerLayout.Lanes, out string? label) ? label : LayoutNames[PlayerLayout.Lanes];
            set
            {
                if (!EnsureHostEditable(nameof(Layout)))
                {
                    return;
                }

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
                if (!EnsureHostEditable(nameof(PickMode)))
                {
                    return;
                }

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
            set
            {
                if (!EnsureHostEditable(nameof(PerPlayerDifficulty)))
                {
                    return;
                }

                _session.ChangeSettings(s => s.PerPlayerDifficulty = value);
            }
        }

        [UIValue("per-player-modifiers")]
        public bool PerPlayerModifiers
        {
            get => _session.Room?.Settings.PerPlayerModifiers ?? false;
            set
            {
                if (!EnsureHostEditable(nameof(PerPlayerModifiers)))
                {
                    return;
                }

                _session.ChangeSettings(s => s.PerPlayerModifiers = value);
            }
        }

        [UIValue("countdown")]
        public int Countdown
        {
            get => _session.Room?.Settings.CountdownSec ?? RoomSettings.DefaultCountdownSec;
            set
            {
                if (!EnsureHostEditable(nameof(Countdown)))
                {
                    return;
                }

                _session.ChangeSettings(s => s.CountdownSec = (byte)value);
            }
        }

        [UIValue("skip-results")]
        public bool SkipResults
        {
            get => _session.Room?.Settings.SkipResults ?? false;
            set
            {
                if (!EnsureHostEditable(nameof(SkipResults)))
                {
                    return;
                }

                _session.ChangeSettings(s => s.SkipResults = value);
            }
        }

        [UIValue("results-timeout")]
        public int ResultsTimeout
        {
            get => _session.Room?.Settings.ResultsTimeoutSec ?? RoomSettings.DefaultResultsTimeoutSec;
            set
            {
                if (!EnsureHostEditable(nameof(ResultsTimeout)))
                {
                    return;
                }

                _session.ChangeSettings(s => s.ResultsTimeoutSec = (ushort)value);
            }
        }

        [UIValue("allow-submission")]
        public bool AllowSubmission
        {
            get => _session.Room?.Settings.AllowScoreSubmission ?? false;
            set
            {
                if (!EnsureHostEditable(nameof(AllowSubmission)))
                {
                    return;
                }

                _session.ChangeSettings(s => s.AllowScoreSubmission = value);
            }
        }

        [UIValue("forbidden-mods")]
        public string ForbiddenMods
        {
            get => string.Join(", ", _session.Room?.ForbiddenModIds ?? Array.Empty<string>());
            set
            {
                if (!EnsureHostEditable(nameof(ForbiddenMods)))
                {
                    return;
                }

                _session.UpdateRules((value ?? string.Empty).Split(',').Select(id => id.Trim()).Where(id => id.Length > 0));
            }
        }

        private bool? _lastAppliedIsHost;
        private bool _scrollLayoutDirty = true;

        /// <summary>Re-reads the room (call on room changes while shown).</summary>
        public void Refresh()
        {
            if (!isActivated)
            {
                return;
            }

            EnsureScrollContainerResolved();
            foreach (string property in Bound)
            {
                NotifyPropertyChanged(property);
            }

            // Never disable CanvasGroup on the outer controls container (that blocks guests from
            // scrolling); dim and lock only the individual host-only setting rows inside the list,
            // keeping blocksRaycasts = true so hover hints and thumbstick scrolling keep working.
            bool host = IsHost;
            if (_rowsContainer != null)
            {
                for (int i = 0; i < _rowsContainer.childCount; i++)
                {
                    GameObject row = _rowsContainer.GetChild(i).gameObject;
                    if (row == _guestNoticeRow)
                    {
                        continue;
                    }

                    if (!row.TryGetComponent(out CanvasGroup group))
                    {
                        group = row.AddComponent<CanvasGroup>();
                    }

                    group.interactable = host;
                    group.blocksRaycasts = true;
                    group.alpha = host ? 1f : ReadOnlyAlpha;
                }
            }

            if (_lastAppliedIsHost != host)
            {
                _lastAppliedIsHost = host;
                _scrollLayoutDirty = true;
            }

            FlushScrollLayoutIfDirty();
        }

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            base.DidActivate(firstActivation, addedToHierarchy, screenSystemEnabling);
            EnsureScrollContainerResolved();
            Refresh();
        }

        private void OnEnable() => FlushScrollLayoutIfDirty();

        private void FlushScrollLayoutIfDirty()
        {
            if (!_scrollLayoutDirty || _scrollView == null || !_scrollView.isActiveAndEnabled)
            {
                return;
            }

            if (_rowsContainer != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_rowsContainer);
            }

            if (_scrollContent != null && _scrollContent != _rowsContainer)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_scrollContent);
            }

            _scrollView.UpdateContentSize();
            _scrollLayoutDirty = false;
        }

        private void EnsureScrollContainerResolved()
        {
            if (_scrollView == null && _controls != null)
            {
                _scrollView = _controls.GetComponentInChildren<BSMLScrollView>(true);
                if (_scrollView != null)
                {
                    RectTransform? viewport = FieldAccessor<HMUI.ScrollView, RectTransform>.Get(_scrollView, "_viewport");
                    if (viewport != null && viewport.GetComponent<RectMask2D>() == null)
                    {
                        viewport.gameObject.AddComponent<RectMask2D>();
                    }

                    _scrollContent = FieldAccessor<HMUI.ScrollView, RectTransform>.Get(_scrollView, "_contentRectTransform");
                }
            }

            if (_rowsContainer == null)
            {
                if (_guestNoticeRow != null)
                {
                    _rowsContainer = _guestNoticeRow.transform.parent as RectTransform;
                }
                else if (_scrollContent != null)
                {
                    _rowsContainer = _scrollContent.Find("BSMLScrollViewContentContainer") as RectTransform ?? _scrollContent;
                }
            }
        }

        private bool EnsureHostEditable(string propertyName)
        {
            if (IsHost)
            {
                return true;
            }

            NotifyPropertyChanged(propertyName);
            return false;
        }

        [UIAction("format-seconds")]
        private string FormatSeconds(int seconds) => $"{seconds} s";
    }
}
