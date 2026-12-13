#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using IPA.Utilities;
using UnityEngine;
using UnityEngine.UI;
using XC.Core.UI;
using XC.Multiplayer.Session;
using XC.Protocol.Models;

namespace XC.Multiplayer.UI
{
    /// <summary>
    /// Populates Beat Saber's native left-screen <c>MULTIPLAYER</c> tab
    /// (<c>GameplaySetupViewController</c> → <c>MultiplayerSettingsPanelController</c>) with a
    /// transparent full-height scrollable list containing XC Settings + all room settings.
    /// Restores the vanilla connection/spectate widgets whenever XC lobby is inactive.
    /// </summary>
    internal sealed class LobbyMultiplayerTab : INotifyPropertyChanged
    {
        private const float ReadOnlyAlpha = 0.45f;

        /// <summary>Uniform scale that makes 98-unit BSML rows fit the 90-unit native panel.</summary>
        private const float TabScale = 0.80f;

        /// <summary>Unscaled tab size in UI units; 77 x 0.80 fills the 62-unit-high native panel.</summary>
        private const float TabWidth = 98f;
        private const float TabHeight = 77f;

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

        private static readonly string[] BoundProperties =
        {
            nameof(IsHost), nameof(IsGuest),
            nameof(IsPublic), nameof(Layout), nameof(ResultsTimeout), nameof(AllowSubmission),
            nameof(ForbiddenMods), nameof(PickMode), nameof(PerPlayerDifficulty), nameof(PerPlayerModifiers),
            nameof(Countdown), nameof(SkipResults),
        };

        private readonly MultiplayerSession _session;

        private MultiplayerSettingsPanelController? _panel;
        private GameObject? _root;
        private BSMLScrollView? _scrollView;
        private RectTransform? _scrollContent;
        private RectTransform? _rowsContainer;

        [UIObject("xc-settings-row")]
        private GameObject? _xcSettingsRow = null;

        [UIObject("guest-notice-row")]
        private GameObject? _guestNoticeRow = null;

        public LobbyMultiplayerTab(MultiplayerSession session)
        {
            _session = session;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>Raised when the player clicks the XC Settings button to open settings as a normal menu view.</summary>
        public event Action? ModSettingsRequested;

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

        /// <summary>Mounts the XC tab content once inside <paramref name="gameplaySetup"/>'s native Multiplayer panel.</summary>
        public void AttachTo(GameplaySetupViewController gameplaySetup)
        {
            if (_root != null)
            {
                return;
            }

            _panel = FieldAccessor<GameplaySetupViewController, MultiplayerSettingsPanelController>.Get(gameplaySetup, "_multiplayerSettingsPanelController");
            if (_panel == null)
            {
                return;
            }

            _root = new GameObject("XcLobbyMultiplayerTab", typeof(RectTransform));
            var rect = (RectTransform)_root.transform;
            rect.SetParent(_panel.transform, false);
            // BSML setting rows are authored at 90 units (+8 scrollbar = 98). Scaled by 0.80 that is
            // 78.4 units wide, inside the 90-wide native panel. The list starts flush under the
            // MULTIPLAYER | PLAYER OPTIONS | COLORS tab bar and fills the panel's full height.
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(TabWidth, TabHeight);
            rect.anchoredPosition = Vector2.zero;
            rect.localScale = new Vector3(TabScale, TabScale, 1f);
            _root.AddComponent<LayoutElement>().ignoreLayout = true;
            XcEnableRelay enableRelay = _root.AddComponent<XcEnableRelay>();
            enableRelay.Enabled = FlushScrollLayoutIfDirty;

            BSMLParser.Instance.Parse(Utilities.GetResourceContent(typeof(LobbyMultiplayerTab).Assembly, "XC.Multiplayer.UI.LobbyMultiplayerTabView.bsml"), _root, this);
            FixScrollContentPadding(_root);
            _root.SetActive(false);
        }

        /// <summary>
        /// Resolves BSML's real <see cref="BSMLScrollView"/> (skipping the pending-destroy template
        /// <c>TextPageScrollView</c>), enforces viewport clipping via <see cref="RectMask2D"/>, and
        /// fixes padding/alignment on the actual rows container (<c>BSMLScrollViewContentContainer</c>).
        /// </summary>
        private void FixScrollContentPadding(GameObject root)
        {
            _scrollView = root.GetComponentInChildren<BSMLScrollView>(true);
            if (_scrollView == null)
            {
                return;
            }

            XcUiHelpers.ApplyCalmScrolling(_scrollView);

            _scrollContent = FieldAccessor<HMUI.ScrollView, RectTransform>.Get(_scrollView, "_contentRectTransform");
            _rowsContainer = _xcSettingsRow != null ? _xcSettingsRow.transform.parent as RectTransform : null;
            if (_rowsContainer == null && _scrollContent != null)
            {
                _rowsContainer = _scrollContent.Find("BSMLScrollViewContentContainer") as RectTransform ?? _scrollContent;
            }

            if (_scrollContent != null)
            {
                VerticalLayoutGroup? contentLayout = _scrollContent.GetComponent<VerticalLayoutGroup>();
                if (contentLayout != null)
                {
                    contentLayout.childControlWidth = true;
                    contentLayout.childForceExpandWidth = true;
                    contentLayout.padding = new RectOffset(4, 4, 1, 2);
                }
            }

            if (_rowsContainer != null && _rowsContainer != _scrollContent)
            {
                VerticalLayoutGroup? rowsLayout = _rowsContainer.GetComponent<VerticalLayoutGroup>();
                if (rowsLayout != null)
                {
                    rowsLayout.childControlWidth = true;
                    rowsLayout.childForceExpandWidth = true;
                    rowsLayout.padding = new RectOffset(2, 2, 1, 2);
                }
            }

            _scrollLayoutDirty = true;
            FlushScrollLayoutIfDirty();
        }

        /// <summary>Replaces vanilla's multiplayer tab content while in an XC lobby; restores vanilla otherwise.</summary>
        public void SetXcActive(bool active)
        {
            if (_panel == null || _root == null)
            {
                return;
            }

            _panel.HideConnectionSettings(active);
            _panel.HideSpectateSettings(active);
            _root.SetActive(active);
            if (active)
            {
                Refresh();
            }
        }

        private bool? _lastAppliedIsHost;
        private bool _scrollLayoutDirty = true;

        /// <summary>Re-reads all bound values and host editability (call on room/panel changes).</summary>
        public void Refresh()
        {
            if (_root == null)
            {
                return;
            }

            foreach (string property in BoundProperties)
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
            }

            bool host = IsHost;
            if (_rowsContainer != null)
            {
                for (int i = 0; i < _rowsContainer.childCount; i++)
                {
                    GameObject row = _rowsContainer.GetChild(i).gameObject;
                    if (row == _xcSettingsRow || row == _guestNoticeRow)
                    {
                        continue;   // XC client settings button and read-only header notice stay untouched
                    }

                    if (!row.TryGetComponent(out CanvasGroup group))
                    {
                        group = row.AddComponent<CanvasGroup>();
                    }

                    // Keep blocksRaycasts = true so guests retain hover hints and thumbstick scrolling.
                    group.interactable = host;
                    group.blocksRaycasts = true;
                    group.alpha = host ? 1f : ReadOnlyAlpha;
                }
            }

            // Only rebuild scroll content size when host/guest state changes (so live ping/ready
            // refreshes never snap the user's scroll position back to the top), and defer until
            // the scroll view is actually active in hierarchy.
            if (_lastAppliedIsHost != host)
            {
                _lastAppliedIsHost = host;
                _scrollLayoutDirty = true;
            }

            FlushScrollLayoutIfDirty();
        }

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

            if (_scrollContent != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_scrollContent);
            }

            _scrollView.UpdateContentSize();
            _scrollLayoutDirty = false;
        }

        private sealed class XcEnableRelay : MonoBehaviour
        {
            public Action? Enabled;

            private void OnEnable() => Enabled?.Invoke();
        }

        private bool EnsureHostEditable(string propertyName)
        {
            if (IsHost)
            {
                return true;
            }

            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            return false;
        }

        [UIAction("open-mod-settings")]
        private void OpenModSettings() => ModSettingsRequested?.Invoke();

        [UIAction("format-seconds")]
        private string FormatSeconds(int seconds) => $"{seconds} s";
    }
}
