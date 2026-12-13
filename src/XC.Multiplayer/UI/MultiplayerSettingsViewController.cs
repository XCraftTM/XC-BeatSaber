#nullable enable
using System.Collections.Generic;
using System.Linq;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.ViewControllers;
using HMUI;
using UnityEngine;
using UnityEngine.UI;
using XC.Core.Config;
using XC.Core.UI;
using XC.Multiplayer.Config;
using XC.Multiplayer.Session;
using Zenject;

namespace XC.Multiplayer.UI
{
    /// <summary>
    /// XC Multiplayer settings, shown left of the multiplayer mode selection or opened from
    /// the XC Settings menu button inside a lobby. Every change is saved right away.
    /// </summary>
    [ViewDefinition("XC.Multiplayer.UI.MultiplayerSettingsView.bsml")]
    internal sealed class MultiplayerSettingsViewController : BSMLAutomaticViewController
    {
        private const float PercentPerUnit = 100f;
        private const float RowWidth = 92f;

        /// <summary>GameObject name of Beat Saber's centre screen, the only one with a title bar.</summary>
        private const string MainScreenName = "MainScreen";
        private const float RowHeight = 7.0f;
        private static readonly string[] TabLabels = { "General", "Gameplay", "Server" };
        private static readonly string[] SpectateViewLabels = { "Right", "Left", "Back", "POV" };

        // Index = value of LiveRankingPosition; same labels and order as on Quest.
        private static readonly string[] LiveRankingLabels = { "Far left", "Left", "Right", "Far right", "Top" };

        private MultiplayerSession _session = null!;
        private int _activeTab;
        private bool _updatingTab;

        [UIComponent("tabs")]
        private TextSegmentedControl _tabs = null!;

        [UIObject("tab-content")]
        private GameObject _tabContent = null!;

        [Inject]
        public void Construct(MultiplayerSession session) => _session = session;

        public event System.Action? LayoutChanged;

        /// <summary>
        /// Whether the "XC settings" heading is shown. The main screen names the page in its title
        /// bar already; on a side screen (left of the mode selection) nothing else says what this is.
        /// </summary>
        [UIValue("show-heading")]
        public bool ShowHeading { get; private set; }

        [UIValue("tab-names")]
        public List<object> TabNames => TabLabels.Cast<object>().ToList();

        [UIValue("tab-general")]
        public bool TabGeneral => _activeTab == 0;

        [UIValue("tab-gameplay")]
        public bool TabGameplay => _activeTab == 1;

        [UIValue("tab-server")]
        public bool TabServer => _activeTab == 2;

        [UIAction("tab-selected")]
        private void OnTabSelected(SegmentedControl _, int index)
        {
            if (_updatingTab || index < 0 || index >= TabLabels.Length || _activeTab == index)
            {
                return;
            }

            _activeTab = index;
            NotifyTabProperties();
            RebuildTabLayout();
        }

        [UIValue("compact-menus")]
        public bool CompactMenus
        {
            get => _session.Config.CompactMenus;
            set
            {
                if (CompactMenus == value) return;
                Change(() => _session.Config.CompactMenus = value);
                LayoutChanged?.Invoke();
            }
        }

        [UIValue("replace-online")]
        public bool ReplaceOnline
        {
            get => _session.Config.ReplaceOnlineButton;
            set => Change(() => _session.Config.ReplaceOnlineButton = value);
        }

        [UIValue("show-avatars")]
        public bool ShowAvatars
        {
            get => _session.Config.ShowAvatars;
            set => Change(() => _session.Config.ShowAvatars = value);
        }

        [UIValue("show-notes")]
        public bool ShowNotes
        {
            get => _session.Config.ShowOtherPlayersNotes;
            set => Change(() => _session.Config.ShowOtherPlayersNotes = value);
        }

        [UIValue("music-volume")]
        public int MusicVolume
        {
            get => (int)(_session.Config.LobbyMusicVolume * PercentPerUnit + 0.5f);
            set => Change(() => _session.Config.LobbyMusicVolume = value / PercentPerUnit);
        }

        [UIValue("live-ranking-options")]
        public List<object> LiveRankingOptions => LiveRankingLabels.Cast<object>().ToList();

        [UIValue("live-ranking")]
        public string LiveRanking
        {
            get
            {
                int index = (int)_session.Config.LiveRankingPosition;
                return LiveRankingLabels[index >= 0 && index < LiveRankingLabels.Length ? index : 0];
            }

            set => Change(() => _session.Config.LiveRankingPosition =
                (LiveRankingPosition)System.Math.Max(0, System.Array.IndexOf(LiveRankingLabels, value)));
        }

        [UIValue("spectate-view-options")]
        public List<object> SpectateViewOptions => SpectateViewLabels.Cast<object>().ToList();

        [UIValue("spectate-view")]
        public string SpectateView
        {
            get => _session.Config.SpectateView switch
            {
                SpectateViewMode.FromLeft => SpectateViewLabels[1],
                SpectateViewMode.Behind => SpectateViewLabels[2],
                SpectateViewMode.Pov => SpectateViewLabels[3],
                _ => SpectateViewLabels[0],
            };
            set => Change(() => _session.Config.SpectateView = value == SpectateViewLabels[1]
                ? SpectateViewMode.FromLeft
                : value == SpectateViewLabels[2]
                    ? SpectateViewMode.Behind
                    : value == SpectateViewLabels[3]
                        ? SpectateViewMode.Pov
                        : SpectateViewMode.FromRight);
        }

        [UIValue("hide-spectate-avatars")]
        public bool HideSpectateAvatars
        {
            get => _session.Config.HideSpectateAvatars;
            set => Change(() => _session.Config.HideSpectateAvatars = value);
        }

        [UIValue("protocol-options")]
        public List<object> ProtocolOptions => ServerUrlParts.Protocols.Cast<object>().ToList();

        [UIValue("server-protocol")]
        public string ServerProtocol
        {
            get => ServerUrlParts.Parse(_session.Config.ServerUrl).Protocol;
            set
            {
                (_, string host, string port) = ServerUrlParts.Parse(_session.Config.ServerUrl);
                UpdateServerUrl(value, host, port);
            }
        }

        [UIValue("server-host")]
        public string ServerHost
        {
            get => ServerUrlParts.Parse(_session.Config.ServerUrl).Host;
            set
            {
                (string protocol, _, string port) = ServerUrlParts.Parse(_session.Config.ServerUrl);
                UpdateServerUrl(protocol, value, port);
            }
        }

        [UIValue("server-port")]
        public string ServerPort
        {
            get => ServerUrlParts.Parse(_session.Config.ServerUrl).Port;
            set
            {
                (string protocol, string host, _) = ServerUrlParts.Parse(_session.Config.ServerUrl);
                UpdateServerUrl(protocol, host, value);
            }
        }

        private System.Threading.CancellationTokenSource? _probe;

        [UIValue("probe-status")]
        public string ProbeStatus { get; private set; } = "Test the server before joining a room";

        [UIAction("test-rest")]
        private void TestRest() => _ = ProbeAsync(false);

        [UIAction("test-enet")]
        private void TestEnet() => _ = ProbeAsync(true);

        private async System.Threading.Tasks.Task ProbeAsync(bool enet)
        {
            if (_probe != null) return;
            using var probe = new System.Threading.CancellationTokenSource();
            _probe = probe;
            ProbeStatus = enet ? "Connecting to ENet…" : "Checking REST…";
            NotifyPropertyChanged(nameof(ProbeStatus));
            try
            {
                string message = await _session.ProbeServerAsync(enet, probe.Token);
                if (!probe.IsCancellationRequested) ProbeStatus = message;
            }
            catch (System.Exception)
            {
                if (!probe.IsCancellationRequested) ProbeStatus = "Connection failed. Check the server address.";
            }
            finally
            {
                if (_probe == probe)
                {
                    _probe = null;
                    NotifyPropertyChanged(nameof(ProbeStatus));
                }
            }
        }

        private void ResetProbe()
        {
            _probe?.Cancel();
            _probe = null;
            ProbeStatus = "Test the server before joining a room";
            NotifyPropertyChanged(nameof(ProbeStatus));
        }

        protected override void DidDeactivate(bool removedFromHierarchy, bool screenSystemDisabling)
        {
            ResetProbe();
            base.DidDeactivate(removedFromHierarchy, screenSystemDisabling);
        }

        [UIAction("format-percent")]
        private string FormatPercent(int percent) => percent == 0 ? "Off" : $"{percent} %";

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            base.DidActivate(firstActivation, addedToHierarchy, screenSystemEnabling);
            ShowHeading = screen == null || screen.name != MainScreenName;
            if (firstActivation)
            {
                _updatingTab = true;
                XcUiHelpers.ApplyPillTabStyle(_tabs, TabLabels, _activeTab);
                _updatingTab = false;
                if (_tabContent != null)
                {
                    XcUiHelpers.FitSettingRowsToWidth(_tabContent.transform, RowWidth, RowHeight);
                }
            }
            else if (_tabs != null)
            {
                _updatingTab = true;
                _tabs.SelectCellWithNumber(_activeTab);
                _updatingTab = false;
            }

            RefreshBindings();
            RebuildTabLayout();
        }

        private void NotifyTabProperties()
        {
            NotifyPropertyChanged(nameof(TabGeneral));
            NotifyPropertyChanged(nameof(TabGameplay));
            NotifyPropertyChanged(nameof(TabServer));
        }

        /// <summary>
        /// Re-flows the page from its layout root: the panel hugs the active tab, so switching
        /// tabs (or revealing rows) changes its height.
        /// </summary>
        private void RebuildTabLayout()
        {
            if (_tabContent != null && _tabContent.transform is RectTransform panel)
            {
                LayoutRebuilder.MarkLayoutForRebuild(panel);
            }
        }

        private void UpdateServerUrl(string protocol, string host, string port)
        {
            ResetProbe();
            Change(() => _session.Config.ServerUrl = ServerUrlParts.Combine(protocol, host, port));
            NotifyPropertyChanged(nameof(ServerProtocol));
            NotifyPropertyChanged(nameof(ServerHost));
            NotifyPropertyChanged(nameof(ServerPort));
        }

        private void RefreshBindings()
        {
            NotifyTabProperties();
            NotifyPropertyChanged(nameof(ShowHeading));
            NotifyPropertyChanged(nameof(CompactMenus));
            NotifyPropertyChanged(nameof(ReplaceOnline));
            NotifyPropertyChanged(nameof(ShowAvatars));
            NotifyPropertyChanged(nameof(ShowNotes));
            NotifyPropertyChanged(nameof(MusicVolume));
            NotifyPropertyChanged(nameof(LiveRanking));
            NotifyPropertyChanged(nameof(SpectateView));
            NotifyPropertyChanged(nameof(HideSpectateAvatars));
            NotifyPropertyChanged(nameof(ServerProtocol));
            NotifyPropertyChanged(nameof(ServerHost));
            NotifyPropertyChanged(nameof(ServerPort));
        }

        private void Change(System.Action change)
        {
            change();
            _session.SaveConfig();
        }
    }
}
