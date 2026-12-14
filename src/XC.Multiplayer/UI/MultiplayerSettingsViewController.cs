#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using XC.Core.Config;
using XC.Core.Networking;
using XC.Multiplayer.Config;
using XC.Multiplayer.Session;
using XC.Protocol.Models;
using XC.UI.Assets;
using XC.UI.Components;
using XC.UI.Core;
using XC.UI.Layout;
using XC.UI.Theme;
using Zenject;

namespace XC.Multiplayer.UI
{
    /// <summary>
    /// BSML-free XC.UI Multiplayer settings view, mounted either on the Left Screen next to
    /// Mode Selection (with automatic <see cref="XcViewController.SideScreenGutter"/>) or on
    /// the Center Screen when opened from the Lobby's XC Settings button.
    /// </summary>
    internal sealed class MultiplayerSettingsViewController : XcViewController
    {
        private const float PercentPerUnit = 100f;
        private const string MainScreenName = "MainScreen";

        private static readonly string[] TabLabels = { "General", "Gameplay", "Server" };
        private static readonly PlayerLayout[] ArenaLayouts = { PlayerLayout.Front, PlayerLayout.Lanes, PlayerLayout.Gallery };
        private static readonly string[] ArenaLabels = { "Front", "Lanes", "Gallery" };
        private static readonly string[] SpectateViewLabels = { "Right", "Left", "Back", "POV" };
        private static readonly string[] LiveRankingLabels = { "Far left", "Left", "Right", "Far right", "Top" };

        private MultiplayerSession _session = null!;
        private IXcServerSettings _serverSettings = null!;
        private IXcServerHealthService _health = null!;
        private IDisposable? _healthWatch;
        private CancellationTokenSource? _probe;
        private bool _built;
        private bool _suppressCallbacks;
        private int _activeTab;
        private string _probeStatus = "Auto-checking server every 12s";

        private XcHStack? _headingRow;
        private XcSegmentedTabs? _tabs;
        private XcScrollArea? _generalCard;
        private XcScrollArea? _gameplayCard;
        private XcScrollArea? _serverCard;

        // General controls
        private XcToggle? _compactMenus;
        private XcToggle? _replaceOnline;
        private XcToggle? _showAvatars;
        private XcToggle? _showNotes;
        private XcSlider? _musicVolume;

        // Gameplay controls
        private XcChoice? _arenaLayout;
        private XcChoice? _liveRanking;
        private XcChoice? _spectateView;
        private XcToggle? _hideSpectateAvatars;

        // Server controls
        private XcServerHealthStrip? _serverHealthStrip;
        private XcChoice? _protocolChoice;
        private XcTextInput? _hostInput;
        private XcTextInput? _portInput;
        private XcText? _probeStatusText;
        private XcText? _syncInfoText;
        private XcButton? _testRestBtn;
        private XcButton? _testEnetBtn;

        [Inject]
        public void Construct(MultiplayerSession session, IXcServerSettings serverSettings, IXcServerHealthService health)
        {
            _session = session;
            _serverSettings = serverSettings;
            _health = health;
        }

        /// <summary>Raised when Compact Menus is toggled so the active flow coordinator updates screen rig scale.</summary>
        public event Action? LayoutChanged;

        /// <inheritdoc />
        protected override void BuildUi(XcVStack root)
        {
            float panelWidth = Mathf.Min(SafeContentWidth, 98f);
            root.Spacing(1.5f).Padding(0, 0, 1, 0);

            // Heading (shown only on side screens where Beat Saber's TopScreen title bar doesn't name it)
            _headingRow = new XcHStack(name: "MpSettingsHeading")
                .Spacing(1.6f)
                .Align(TextAnchor.MiddleLeft);
            _headingRow.Size(panelWidth, 5.8f);
            _headingRow.Layout.minHeight = 5.8f;
            _headingRow.Layout.flexibleHeight = 0f;
            _headingRow.Add(
                new XcIcon(XcIconId.Sliders, 3.8f).Color(p => p.AccentSecondary),
                new XcText("XC Settings", XcTextStyle.Subtitle).Bold());

            // Pill Tab Bar
            _tabs = new XcSegmentedTabs(TabLabels, _activeTab, XcTabVariant.Pill)
                .OnSelect(idx =>
                {
                    _activeTab = idx;
                    ApplyActiveTab();
                });
            _tabs.Size(panelWidth, 6.2f);
            _tabs.Layout.minHeight = 6.2f;
            _tabs.Layout.flexibleHeight = 0f;

            // TAB 0: GENERAL (auto-hugs content and becomes scrollable if wrapped descriptions exceed height)
            _generalCard = new XcScrollArea(height: 55f, showBackground: true, autoHeight: true);
            _generalCard.Content.Spacing(1.2f);
            _generalCard.Width(panelWidth);

            _compactMenus = new XcToggle(false).OnChange(v =>
            {
                if (_suppressCallbacks || _session.Config.CompactMenus == v) return;
                Change(() => _session.Config.CompactMenus = v);
                LayoutChanged?.Invoke();
            });
            _replaceOnline = new XcToggle(true).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                Change(() => _session.Config.ReplaceOnlineButton = v);
            });
            _showAvatars = new XcToggle(true).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                Change(() => _session.Config.ShowAvatars = v);
            });
            _showNotes = new XcToggle(true).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                Change(() => _session.Config.ShowOtherPlayersNotes = v);
            });
            _musicVolume = new XcSlider(0f, 100f, 80f, step: 5f, integerOnly: true, v => v <= 0.1f ? "Off" : $"{v:0} %")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    Change(() => _session.Config.LobbyMusicVolume = v / PercentPerUnit);
                });

            _generalCard.Add(
                new XcSettingRow("Compact menus", _compactMenus, "Shrink and move multiplayer screens closer"),
                new XcSettingRow("Online button", _replaceOnline, "Open XC Multiplayer from the main menu Online button"),
                new XcSettingRow("Show players", _showAvatars, "Display other players' avatars in lobby and levels"),
                new XcSettingRow("Others' notes", _showNotes, "Show remote players' lane notes and miss pulses"),
                new XcSettingRow("Lobby music", _musicVolume, "Play the running round's song while waiting in lobby"));

            // TAB 1: GAMEPLAY
            _gameplayCard = new XcScrollArea(height: 55f, showBackground: true, autoHeight: true);
            _gameplayCard.Content.Spacing(1.2f);
            _gameplayCard.Width(panelWidth);

            _arenaLayout = new XcChoice(ArenaLabels, 0).OnChange((idx, _) =>
            {
                if (_suppressCallbacks || idx < 0 || idx >= ArenaLayouts.Length) return;
                _session.SetArenaLayout(ArenaLayouts[idx]);
            });
            _arenaLayout.Width(30f);

            _liveRanking = new XcChoice(LiveRankingLabels, 0).OnChange((idx, _) =>
            {
                if (_suppressCallbacks || idx < 0 || idx >= LiveRankingLabels.Length) return;
                Change(() => _session.Config.LiveRankingPosition = (LiveRankingPosition)idx);
            });
            _liveRanking.Width(30f);

            _spectateView = new XcChoice(SpectateViewLabels, 0).OnChange((idx, _) =>
            {
                if (_suppressCallbacks) return;
                SpectateViewMode mode = idx switch
                {
                    1 => SpectateViewMode.FromLeft,
                    2 => SpectateViewMode.Behind,
                    3 => SpectateViewMode.Pov,
                    _ => SpectateViewMode.FromRight,
                };
                Change(() => _session.Config.SpectateView = mode);
            });
            _spectateView.Width(30f);

            _hideSpectateAvatars = new XcToggle(false).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                Change(() => _session.Config.HideSpectateAvatars = v);
            });

            _gameplayCard.Add(
                new XcSettingRow("My arena view", _arenaLayout, "Personal avatar arrangement during levels"),
                new XcSettingRow("Live ranking", _liveRanking, "Floating live scoreboard position (when Counters+ is off)"),
                new XcSettingRow("Spectator view", _spectateView, "Camera angle while spectating another player"),
                new XcSettingRow("Hide avatars (spectate)", _hideSpectateAvatars, "Hide multiplayer avatars while spectating"));

            // TAB 2: SERVER
            _serverCard = new XcScrollArea(height: 55f, showBackground: true, autoHeight: true);
            _serverCard.Content.Spacing(1.4f);
            _serverCard.Width(panelWidth);

            _protocolChoice = new XcChoice(ServerUrlParts.Protocols.ToArray(), 0).OnChange((idx, val) =>
            {
                if (_suppressCallbacks) return;
                (string _, string host, string port) = ServerUrlParts.Parse(_session.Config.ServerUrl);
                UpdateServerUrl(val, host, port);
            });
            _protocolChoice.Width(26f);

            _hostInput = new XcTextInput(string.Empty, "xcbsmp.xcrafttm.dev", "Server Host", 96, XcIconId.Keyboard)
                .WithKeyboardHost((t, v, max, cb) => ShowKeyboard(t, v, max, cb))
                .OnChange(val =>
                {
                    if (_suppressCallbacks) return;
                    (string protocol, _, string port) = ServerUrlParts.Parse(_session.Config.ServerUrl);
                    UpdateServerUrl(protocol, val, port);
                });

            _portInput = new XcTextInput(string.Empty, "default", "Server Port", 8, XcIconId.Sliders)
                .WithKeyboardHost((t, v, max, cb) => ShowKeyboard(t, v, max, cb))
                .OnChange(val =>
                {
                    if (_suppressCallbacks) return;
                    (string protocol, string host, _) = ServerUrlParts.Parse(_session.Config.ServerUrl);
                    UpdateServerUrl(protocol, host, val);
                });

            var probeRow = new XcHStack().Spacing(2f).Align(TextAnchor.MiddleCenter).ExpandChildren(width: true, height: false);
            probeRow.Height(7.4f);
            probeRow.ExpandWidth();
            _testRestBtn = new XcButton("Test REST", XcButtonVariant.Secondary, XcButtonSize.Md, XcIconId.Search)
                .OnClick(() => _ = ProbeAsync(enet: false));
            _testEnetBtn = new XcButton("Test ENet", XcButtonVariant.Primary, XcButtonSize.Md, XcIconId.Play)
                .OnClick(() => _ = ProbeAsync(enet: true));
            probeRow.Add(_testRestBtn, _testEnetBtn);

            _probeStatusText = new XcText(_probeStatus, XcTextStyle.Body)
                .Align(TextAlignmentOptions.Midline)
                .Color(p => p.TextSecondary);
            _probeStatusText.ExpandWidth();

            var healthRow = new XcHStack()
                .Spacing(1.6f)
                .Align(TextAnchor.MiddleLeft)
                .ExpandChildren(width: false, height: false);
            healthRow.ExpandWidth();
            healthRow.Height(5.4f);
            var healthLbl = new XcText("Live status", XcTextStyle.Label).Bold();
            _serverHealthStrip = new XcServerHealthStrip();
            healthRow.Add(healthLbl, new XcSpacer(), _serverHealthStrip);

            _syncInfoText = new XcText(string.Empty, XcTextStyle.Caption)
                .Align(TextAlignmentOptions.MidlineLeft)
                .Wrap(true)
                .Color(p => p.TextMuted);
            _syncInfoText.ExpandWidth();

            _serverCard.Add(
                healthRow,
                _syncInfoText,
                new XcDivider(),
                new XcSettingRow("Protocol", _protocolChoice),
                new XcSettingRow("Server host", _hostInput),
                new XcSettingRow("Port", _portInput, "Leave empty for default HTTPS/HTTP port"),
                new XcDivider(),
                probeRow,
                _probeStatusText);

            root.Add(_headingRow, _tabs, _generalCard, _gameplayCard, _serverCard);

            _built = true;
            RefreshVisuals();
        }

        /// <inheritdoc />
        protected override void OnActivated(bool firstActivation)
        {
            _health.Changed -= OnHealthChanged;
            _health.Changed += OnHealthChanged;
            _serverSettings.SyncVoiceServerChanged -= OnSyncChanged;
            _serverSettings.SyncVoiceServerChanged += OnSyncChanged;
            _healthWatch?.Dispose();
            _healthWatch = _health.Watch(() => _session.Config.ServerUrl);
            ApplyHealthSnapshot(_health.GetSnapshot(_session.Config.ServerUrl));

            if (_built)
            {
                RefreshVisuals();
            }
        }

        /// <inheritdoc />
        protected override void OnDeactivated()
        {
            _health.Changed -= OnHealthChanged;
            _serverSettings.SyncVoiceServerChanged -= OnSyncChanged;
            _healthWatch?.Dispose();
            _healthWatch = null;
            ResetProbe();
        }

        private void OnSyncChanged(bool _)
        {
            if (_built)
            {
                RefreshSyncInfo();
            }
        }

        private void OnHealthChanged(XcServerHealthSnapshot snapshot)
        {
            if (string.Equals(snapshot.ServerUrl, _session.Config.ServerUrl, StringComparison.OrdinalIgnoreCase))
            {
                ApplyHealthSnapshot(snapshot);
            }
        }

        private void ApplyHealthSnapshot(XcServerHealthSnapshot snapshot)
        {
            _serverHealthStrip?.UpdateStatus(
                snapshot.Rest,
                snapshot.RestDetail,
                snapshot.Enet,
                snapshot.EnetDetail,
                snapshot.RestLatencyMs,
                snapshot.EnetLatencyMs);
        }

        private void RefreshSyncInfo()
        {
            if (_syncInfoText != null)
            {
                _syncInfoText.Text = _serverSettings.SyncVoiceServer
                    ? "Synced with XC Voice - changes apply to both Multiplayer and Voice."
                    : "Multiplayer only (XC Voice uses a custom server in Voice -> Server).";
            }
        }

        private void ApplyActiveTab()
        {
            _generalCard?.Visible(_activeTab == 0);
            _gameplayCard?.Visible(_activeTab == 1);
            _serverCard?.Visible(_activeTab == 2);
            RebuildAllLayouts();
        }

        private void RefreshVisuals()
        {
            if (!_built)
            {
                return;
            }

            _suppressCallbacks = true;
            try
            {
                bool showHeading = screen == null || !string.Equals(screen.name, MainScreenName, StringComparison.Ordinal);
                _headingRow?.Visible(showHeading);

                _tabs?.Select(_activeTab, notify: false);

                _compactMenus?.SetValue(_session.Config.CompactMenus, notify: false);
                _replaceOnline?.SetValue(_session.Config.ReplaceOnlineButton, notify: false);
                _showAvatars?.SetValue(_session.Config.ShowAvatars, notify: false);
                _showNotes?.SetValue(_session.Config.ShowOtherPlayersNotes, notify: false);
                _musicVolume?.SetValue(Mathf.Round(_session.Config.LobbyMusicVolume * PercentPerUnit), notify: false);

                int arenaIdx = Array.IndexOf(ArenaLayouts, _session.Config.ArenaLayout);
                _arenaLayout?.Select(arenaIdx >= 0 ? arenaIdx : 0, notify: false);

                int rankIdx = (int)_session.Config.LiveRankingPosition;
                _liveRanking?.Select(rankIdx >= 0 && rankIdx < LiveRankingLabels.Length ? rankIdx : 0, notify: false);

                int specIdx = _session.Config.SpectateView switch
                {
                    SpectateViewMode.FromLeft => 1,
                    SpectateViewMode.Behind => 2,
                    SpectateViewMode.Pov => 3,
                    _ => 0,
                };
                _spectateView?.Select(specIdx, notify: false);
                _hideSpectateAvatars?.SetValue(_session.Config.HideSpectateAvatars, notify: false);

                (string protocol, string host, string port) = ServerUrlParts.Parse(_session.Config.ServerUrl);
                int protoIdx = Array.FindIndex(ServerUrlParts.Protocols, p => string.Equals(p, protocol, StringComparison.OrdinalIgnoreCase));
                _protocolChoice?.Select(protoIdx >= 0 ? protoIdx : 0, notify: false);
                _hostInput?.SetValue(host, notify: false);
                _portInput?.SetValue(port, notify: false);
                RefreshSyncInfo();

                if (_probeStatusText != null)
                {
                    _probeStatusText.Text = _probeStatus;
                }
            }
            finally
            {
                _suppressCallbacks = false;
            }

            ApplyActiveTab();
        }

        private void UpdateServerUrl(string protocol, string host, string port)
        {
            ResetProbe();
            string combined = ServerUrlParts.Combine(protocol, host, port);
            _session.SetServerUrl(combined);
            _health.ProbeNow(combined);
            RefreshVisuals();
        }

        private async Task ProbeAsync(bool enet)
        {
            if (_probe != null)
            {
                return;
            }

            _health.ProbeNow(_session.Config.ServerUrl);

            using var probe = new CancellationTokenSource();
            _probe = probe;
            SetProbeStatus(enet ? "Connecting to ENet..." : "Checking REST...", p => p.Info);
            _testRestBtn?.Interactable(false);
            _testEnetBtn?.Interactable(false);

            try
            {
                string message = await _session.ProbeServerAsync(enet, probe.Token);
                if (!probe.IsCancellationRequested)
                {
                    bool ok = message.IndexOf("OK", StringComparison.OrdinalIgnoreCase) >= 0;
                    SetProbeStatus(message, ok ? (Func<XcPalette, Color>)(p => p.Success) : (p => p.Warning));
                }
            }
            catch (Exception)
            {
                if (!probe.IsCancellationRequested)
                {
                    SetProbeStatus("Connection failed. Check the server address.", p => p.Danger);
                }
            }
            finally
            {
                if (_probe == probe)
                {
                    _probe = null;
                    _testRestBtn?.Interactable(true);
                    _testEnetBtn?.Interactable(true);
                }
            }
        }

        private void ResetProbe()
        {
            _probe?.Cancel();
            _probe = null;
            _testRestBtn?.Interactable(true);
            _testEnetBtn?.Interactable(true);
            SetProbeStatus("Test the server before joining a room", p => p.TextSecondary);
        }

        private void SetProbeStatus(string text, Func<XcPalette, Color> color)
        {
            _probeStatus = text;
            if (_probeStatusText != null)
            {
                _probeStatusText.Text = text;
                _probeStatusText.Color(color);
            }
        }

        private void Change(Action change)
        {
            change();
            _session.SaveConfig();
        }
    }
}
