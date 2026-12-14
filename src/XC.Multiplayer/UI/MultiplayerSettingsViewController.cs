#nullable enable
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using XC.Core.Config;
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
        private CancellationTokenSource? _probe;
        private bool _built;
        private bool _suppressCallbacks;
        private int _activeTab;
        private string _probeStatus = "Test the server before joining a room";

        private XcHStack? _headingRow;
        private XcSegmentedTabs? _tabs;
        private XcCard? _generalCard;
        private XcCard? _gameplayCard;
        private XcCard? _serverCard;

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
        private XcChoice? _protocolChoice;
        private XcTextInput? _hostInput;
        private XcTextInput? _portInput;
        private XcText? _probeStatusText;
        private XcButton? _testRestBtn;
        private XcButton? _testEnetBtn;

        [Inject]
        public void Construct(MultiplayerSession session) => _session = session;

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

            // TAB 0: GENERAL
            _generalCard = new XcCard(XcCardVariant.Default, XcRadius.Md, name: "MpGeneralCard")
                .Padding(3, 2)
                .Spacing(1.2f)
                .FitVertical();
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
            _gameplayCard = new XcCard(XcCardVariant.Default, XcRadius.Md, name: "MpGameplayCard")
                .Padding(3, 2)
                .Spacing(1.2f)
                .FitVertical();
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
            _serverCard = new XcCard(XcCardVariant.Default, XcRadius.Md, name: "MpServerCard")
                .Padding(3, 2)
                .Spacing(1.4f)
                .FitVertical();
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

            _serverCard.Add(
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
            if (_built)
            {
                RefreshVisuals();
            }
        }

        /// <inheritdoc />
        protected override void OnDeactivated()
        {
            ResetProbe();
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
            Change(() => _session.Config.ServerUrl = ServerUrlParts.Combine(protocol, host, port));
            RefreshVisuals();
        }

        private async Task ProbeAsync(bool enet)
        {
            if (_probe != null)
            {
                return;
            }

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
