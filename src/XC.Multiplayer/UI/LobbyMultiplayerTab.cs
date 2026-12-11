#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using IPA.Utilities;
using UnityEngine;
using UnityEngine.UI;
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

        private static readonly string[] BoundProperties =
        {
            nameof(ModSettingsLabel),
            nameof(IsPublic), nameof(Layout), nameof(ResultsTimeout), nameof(AllowSubmission),
            nameof(ForbiddenMods), nameof(PickMode), nameof(PerPlayerDifficulty), nameof(PerPlayerModifiers),
            nameof(Countdown), nameof(SkipResults),
        };

        private readonly MultiplayerSession _session;
        private readonly LobbyControlsPanel _controls;

        private MultiplayerSettingsPanelController? _panel;
        private GameObject? _root;
        private RectTransform? _scrollContent;

        [UIObject("xc-settings-row")]
        private GameObject? _xcSettingsRow = null;

        public LobbyMultiplayerTab(MultiplayerSession session, LobbyControlsPanel controls)
        {
            _session = session;
            _controls = controls;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        [UIValue("mod-settings-label")]
        public string ModSettingsLabel => _controls.ShowsModSettings ? "Close" : "Open";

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
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            _root.AddComponent<LayoutElement>().ignoreLayout = true;

            BSMLParser.Instance.Parse(Utilities.GetResourceContent(typeof(LobbyMultiplayerTab).Assembly, "XC.Multiplayer.UI.LobbyMultiplayerTabView.bsml"), _root, this);
            FixScrollContentPadding(_root);
            _root.SetActive(false);
        }

        /// <summary>
        /// Ensures every BSML setting row inside the ScrollView content stays strictly inside the
        /// viewport width with clean left/right padding so no label letters are ever clipped.
        /// </summary>
        private void FixScrollContentPadding(GameObject root)
        {
            HMUI.ScrollView? scrollView = root.GetComponentInChildren<HMUI.ScrollView>(true);
            if (scrollView == null)
            {
                return;
            }

            _scrollContent = FieldAccessor<HMUI.ScrollView, RectTransform>.Get(scrollView, "_contentRectTransform");
            if (_scrollContent == null)
            {
                return;
            }

            VerticalLayoutGroup? vlg = _scrollContent.GetComponent<VerticalLayoutGroup>();
            if (vlg != null)
            {
                vlg.childControlWidth = true;
                vlg.childForceExpandWidth = true;
                vlg.padding = new RectOffset(5, 3, 1, 2);
            }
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

            if (_scrollContent != null)
            {
                bool host = _session.Room?.IsHost == true;
                for (int i = 0; i < _scrollContent.childCount; i++)
                {
                    GameObject row = _scrollContent.GetChild(i).gameObject;
                    if (row == _xcSettingsRow)
                    {
                        continue;   // XC client settings stay editable for guests too
                    }

                    if (!row.TryGetComponent(out CanvasGroup group))
                    {
                        group = row.AddComponent<CanvasGroup>();
                    }

                    group.interactable = host;
                    group.alpha = host ? 1f : ReadOnlyAlpha;
                }
            }
        }

        [UIAction("toggle-mod-settings")]
        private void ToggleModSettings()
        {
            _controls.ToggleModSettings();
            Refresh();
        }

        [UIAction("format-seconds")]
        private string FormatSeconds(int seconds) => $"{seconds} s";
    }
}
