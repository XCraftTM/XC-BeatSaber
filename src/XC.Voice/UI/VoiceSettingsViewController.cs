#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using XC.Core.Config;
using XC.Core.Networking;
using XC.UI.Assets;
using XC.UI.Components;
using XC.UI.Core;
using XC.UI.Layout;
using XC.UI.Theme;
using XC.Voice.Audio;
using XC.Voice.Config;
using XC.Voice.Input;
using XC.Voice.Session;
using Zenject;

namespace XC.Voice.UI
{
    /// <summary>
    /// BSML-free XC.UI settings screen for XC.Voice (General | Audio | HUD | Server) with a live
    /// voice channel status card and instant HUD preview while open.
    /// </summary>
    internal sealed class VoiceSettingsViewController : XcViewController
    {
        private const float PageWidth = 104f;
        private const float PercentPerUnit = 100f;
        private const float VadScale = 1000f;

        private static readonly string[] TabLabels = { "General", "Audio", "HUD", "Server" };

        private static readonly VoiceMode[] Modes = { VoiceMode.LobbyCode, VoiceMode.MultiplayerOnly, VoiceMode.AutoSwitch };
        private static readonly string[] ModeLabels = { "Lobby code", "Multiplayer only", "Auto switch" };

        private static readonly VoiceActivationMode[] ActivationModes =
        {
            VoiceActivationMode.VoiceActivity,
            VoiceActivationMode.Hold,
            VoiceActivationMode.Toggle,
        };

        private static readonly string[] ActivationLabels = { "Voice activity", "Hold (PTT)", "Toggle mute" };

        private static readonly VoiceKeybind[] Keybinds =
        {
            VoiceKeybind.PrimaryButton,
            VoiceKeybind.SecondaryButton,
            VoiceKeybind.Trigger,
            VoiceKeybind.StickPress,
            VoiceKeybind.KeyboardV,
        };

        private static readonly string[] KeybindLabels = { "Primary (A / X)", "Secondary (B / Y)", "Trigger", "Stick press", "Keyboard V" };

        private static readonly VoiceKeybindController[] Controllers =
        {
            VoiceKeybindController.Either,
            VoiceKeybindController.Left,
            VoiceKeybindController.Right,
        };

        private static readonly string[] ControllerLabels = { "Either controller", "Left controller", "Right controller" };

        private VoiceSession _session = null!;
        private VoiceStatus _status = null!;
        private IXcServerHealthService _health = null!;
        private IDisposable? _healthWatch;
        private List<string> _deviceOptions = new List<string> { MicrophoneCapture.SystemDefaultLabel };
        private bool _built;
        private bool _suppressCallbacks;
        private int _activeTab;

        // Status banner
        private XcIcon? _statusIcon;
        private XcText? _statusLineText;
        private XcText? _detailLineText;
        private XcServerHealthStrip? _bannerHealthStrip;
        private XcButton? _quickMuteBtn;

        // Tabs & panels
        private XcSegmentedTabs? _tabs;
        private XcScrollArea? _generalScroll;
        private XcScrollArea? _audioScroll;
        private XcScrollArea? _hudScroll;
        private XcScrollArea? _serverCard;

        // General controls
        private XcChoice? _modeChoice;
        private XcSettingRow? _codeRow;
        private XcTextInput? _codeInput;
        private XcToggle? _mutedToggle;
        private XcToggle? _startMutedToggle;
        private XcChoice? _activationChoice;
        private XcSettingRow? _keybindRow;
        private XcChoice? _keybindChoice;
        private XcSettingRow? _controllerRow;
        private XcChoice? _controllerChoice;

        // Audio controls
        private XcChoice? _deviceChoice;
        private XcSlider? _masterVolSlider;
        private XcSlider? _micGainSlider;
        private XcToggle? _cleanupToggle;
        private XcSlider? _vadSlider;

        // HUD controls
        private XcToggle? _showHudToggle;
        private XcSlider? _hudOpacitySlider;
        private XcSlider? _hudXSlider;
        private XcSlider? _hudYSlider;
        private XcSlider? _hudZSlider;

        // Server controls
        private XcServerHealthStrip? _serverHealthStrip;
        private XcToggle? _syncMpToggle;
        private XcChoice? _protocolChoice;
        private XcTextInput? _hostInput;
        private XcTextInput? _portInput;

        [Inject]
        public void Construct(VoiceSession session, VoiceStatus status, IXcServerHealthService health)
        {
            _session = session;
            _status = status;
            _health = health;
        }

        /// <inheritdoc />
        protected override void BuildUi(XcVStack root)
        {
            root.Spacing(1.5f).Padding(0, 0, 1, 0);

            // 1. LIVE STATUS CARD
            var statusCard = new XcCard(XcCardVariant.Default, XcRadius.Md, name: "VoiceStatusCard")
                .Padding(3, 2)
                .Spacing(0f)
                .FitVertical();
            statusCard.Width(PageWidth);

            var statusRow = new XcHStack()
                .Spacing(2.0f)
                .Align(TextAnchor.MiddleLeft)
                .ExpandChildren(width: false, height: false);
            statusRow.ExpandWidth();

            _statusIcon = new XcIcon(XcIconId.Mic, 4.4f).Color(p => p.AccentSecondary);

            var statusCol = new XcVStack().Spacing(0.2f).Align(TextAnchor.MiddleLeft).ExpandChildren(width: true, height: false);
            statusCol.ExpandWidth();
            _statusLineText = new XcText(string.Empty, XcTextStyle.Label).Bold().Wrap(false);
            _statusLineText.ExpandWidth();
            _detailLineText = new XcText(string.Empty, XcTextStyle.Caption).Wrap(false).Color(p => p.TextSecondary);
            _detailLineText.ExpandWidth();
            statusCol.Add(_statusLineText, _detailLineText);

            _bannerHealthStrip = new XcServerHealthStrip();
            _quickMuteBtn = new XcButton("Mute", XcButtonVariant.Secondary, XcButtonSize.Sm, XcIconId.Mic)
                .OnClick(() => _session.ToggleMute());
            _quickMuteBtn.Width(19f);

            statusRow.Add(_statusIcon, statusCol, _bannerHealthStrip, _quickMuteBtn);
            statusCard.Add(statusRow);

            // 2. TAB BAR
            _tabs = new XcSegmentedTabs(TabLabels, _activeTab, XcTabVariant.Pill)
                .OnSelect(idx =>
                {
                    _activeTab = idx;
                    ApplyActiveTab();
                });
            _tabs.Size(PageWidth, 6.2f);
            _tabs.Layout.minHeight = 6.2f;
            _tabs.Layout.flexibleHeight = 0f;

            // TAB 0: GENERAL (ScrollArea so showing keybind rows never overflows 80-unit height)
            _generalScroll = new XcScrollArea(height: 50f, showBackground: true, autoHeight: true);
            _generalScroll.Width(PageWidth);

            _modeChoice = new XcChoice(ModeLabels, 0).OnChange((idx, _) =>
            {
                if (_suppressCallbacks || idx < 0 || idx >= Modes.Length) return;
                _session.Config.Mode = Modes[idx];
                _session.ApplyConfig();
                RefreshVisuals();
            });
            _modeChoice.Width(32f);

            _codeInput = new XcTextInput(string.Empty, "Enter lobby code", "Voice Lobby Code", 32, XcIconId.Lock)
                .WithKeyboardHost((t, v, max, cb) => ShowKeyboard(t, v, max, cb))
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _session.Config.ChannelCode = (v ?? string.Empty).Trim();
                    _session.ApplyConfig();
                });

            _mutedToggle = new XcToggle(false).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _session.SetMuted(v);
            });

            _startMutedToggle = new XcToggle(false).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _session.Config.StartMuted = v;
                _session.ApplyConfig();
            });

            _activationChoice = new XcChoice(ActivationLabels, 0).OnChange((idx, _) =>
            {
                if (_suppressCallbacks || idx < 0 || idx >= ActivationModes.Length) return;
                _session.Config.ActivationMode = ActivationModes[idx];
                _session.ApplyConfig();
                RefreshVisuals();
            });
            _activationChoice.Width(32f);

            _keybindChoice = new XcChoice(KeybindLabels, 0).OnChange((idx, _) =>
            {
                if (_suppressCallbacks || idx < 0 || idx >= Keybinds.Length) return;
                _session.Config.Keybind = Keybinds[idx];
                _session.ApplyConfig();
            });
            _keybindChoice.Width(32f);

            _controllerChoice = new XcChoice(ControllerLabels, 0).OnChange((idx, _) =>
            {
                if (_suppressCallbacks || idx < 0 || idx >= Controllers.Length) return;
                _session.Config.KeybindController = Controllers[idx];
                _session.ApplyConfig();
            });
            _controllerChoice.Width(32f);

            _codeRow = new XcSettingRow("Lobby code", _codeInput, "Shared code to join the same voice channel (4-32 chars)");
            _keybindRow = new XcSettingRow("Button", _keybindChoice);
            _controllerRow = new XcSettingRow("Controller", _controllerChoice);

            _generalScroll.Add(
                new XcSettingRow("Mode", _modeChoice, "Lobby code, Multiplayer only, or Auto switch"),
                _codeRow,
                new XcSettingRow("Mute microphone", _mutedToggle),
                new XcSettingRow("Start muted", _startMutedToggle),
                new XcSettingRow("Activation", _activationChoice),
                _keybindRow,
                _controllerRow);

            // TAB 1: AUDIO
            _audioScroll = new XcScrollArea(height: 50f, showBackground: true, autoHeight: true);
            _audioScroll.Width(PageWidth);

            _deviceChoice = new XcChoice(_deviceOptions, 0).OnChange((_, val) =>
            {
                if (_suppressCallbacks) return;
                _session.Config.InputDevice = string.Equals(val, MicrophoneCapture.SystemDefaultLabel, StringComparison.Ordinal)
                    ? string.Empty
                    : val;
                _session.ApplyConfig(restartMicrophone: true);
            });
            _deviceChoice.Width(42f);

            _masterVolSlider = new XcSlider(0f, 200f, 100f, step: 5f, integerOnly: true, v => v <= 0.1f ? "Off" : $"{v:0} %")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _session.Config.MasterVolume = v / PercentPerUnit;
                    _session.ApplyConfig();
                });

            _micGainSlider = new XcSlider(20f, 300f, 100f, step: 10f, integerOnly: true, v => $"{v:0} %")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _session.Config.MicGain = v / PercentPerUnit;
                    _session.ApplyConfig();
                });

            _cleanupToggle = new XcToggle(true).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _session.Config.VoiceCleanup = v;
                _session.ApplyConfig();
            });

            _vadSlider = new XcSlider(0f, 100f, 20f, step: 5f, integerOnly: true, v => v <= 0.1f ? "Always on" : $"{v / 10f:0.0} %")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _session.Config.VadThreshold = v / VadScale;
                    _session.ApplyConfig();
                });

            _audioScroll.Add(
                new XcSettingRow("Microphone", _deviceChoice),
                new XcSettingRow("Playback volume", _masterVolSlider, "Overall volume of other players"),
                new XcSettingRow("Mic gain", _micGainSlider, "Outgoing microphone boost"),
                new XcSettingRow("Noise & echo cleanup", _cleanupToggle, "3-band noise suppression and voice echo reduction"),
                new XcSettingRow("Voice gate (VAD)", _vadSlider, "Suppress quiet room noise below threshold"));

            // TAB 2: HUD
            _hudScroll = new XcScrollArea(height: 50f, showBackground: true, autoHeight: true);
            _hudScroll.Width(PageWidth);

            _showHudToggle = new XcToggle(true).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _session.Config.ShowHudIndicator = v;
                _session.ApplyConfig();
            });
            _hudOpacitySlider = new XcSlider(0f, 100f, 75f, step: 5f, integerOnly: true, v => v <= 0.1f ? "Off" : $"{v:0} %")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _session.Config.HudOpacity = v / PercentPerUnit;
                    _session.ApplyConfig();
                });
            _hudXSlider = new XcSlider(0f, 1f, VoiceConfig.DefaultHudOffsetCamX, step: 0.02f, integerOnly: false, v => v.ToString("0.00", CultureInfo.InvariantCulture))
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _session.Config.HudOffsetCamX = v;
                    _session.ApplyConfig();
                });
            _hudYSlider = new XcSlider(0f, 1f, VoiceConfig.DefaultHudOffsetCamY, step: 0.02f, integerOnly: false, v => v.ToString("0.00", CultureInfo.InvariantCulture))
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _session.Config.HudOffsetCamY = v;
                    _session.ApplyConfig();
                });
            _hudZSlider = new XcSlider(0.30f, 1.20f, VoiceConfig.DefaultHudOffsetCamZ, step: 0.05f, integerOnly: false, v => $"{v.ToString("0.00", CultureInfo.InvariantCulture)} m")
                .OnChange(v =>
                {
                    if (_suppressCallbacks) return;
                    _session.Config.HudOffsetCamZ = v;
                    _session.ApplyConfig();
                });

            var resetHudBtn = new XcButton("Reset HUD", XcButtonVariant.Secondary, XcButtonSize.Sm)
                .OnClick(() =>
                {
                    _session.Config.HudOpacity = VoiceConfig.DefaultHudOpacity;
                    _session.Config.HudOffsetCamX = VoiceConfig.DefaultHudOffsetCamX;
                    _session.Config.HudOffsetCamY = VoiceConfig.DefaultHudOffsetCamY;
                    _session.Config.HudOffsetCamZ = VoiceConfig.DefaultHudOffsetCamZ;
                    _session.ApplyConfig();
                    RefreshVisuals();
                    ShowToast("Reset HUD position to defaults", XcBadgeVariant.Info, 1.5f);
                });
            resetHudBtn.Width(24f);

            _hudScroll.Add(
                new XcSettingRow("Show HUD icon", _showHudToggle, "Head-locked mic status icon in menus and gameplay"),
                new XcSettingRow("HUD opacity", _hudOpacitySlider),
                new XcSettingRow("Horizontal (X)", _hudXSlider),
                new XcSettingRow("Vertical (Y)", _hudYSlider),
                new XcSettingRow("Distance (Z)", _hudZSlider),
                new XcSettingRow("Position defaults", resetHudBtn));

            // TAB 3: SERVER
            _serverCard = new XcScrollArea(height: 50f, showBackground: true, autoHeight: true);
            _serverCard.Content.Spacing(1.4f);
            _serverCard.Width(PageWidth);

            _protocolChoice = new XcChoice(ServerUrlParts.Protocols, 0).OnChange((idx, val) =>
            {
                if (_suppressCallbacks) return;
                (string _, string host, string port) = ServerUrlParts.Parse(_session.Config.ServerUrl);
                UpdateServerUrl(val, host, port);
            });
            _protocolChoice.Width(26f);

            _hostInput = new XcTextInput(string.Empty, "xcbsmp.xcrafttm.dev", "Voice Server Host", 96, XcIconId.Keyboard)
                .WithKeyboardHost((t, v, max, cb) => ShowKeyboard(t, v, max, cb))
                .OnChange(val =>
                {
                    if (_suppressCallbacks) return;
                    (string protocol, _, string port) = ServerUrlParts.Parse(_session.Config.ServerUrl);
                    UpdateServerUrl(protocol, val, port);
                });

            _portInput = new XcTextInput(string.Empty, "default", "Voice Server Port", 8, XcIconId.Sliders)
                .WithKeyboardHost((t, v, max, cb) => ShowKeyboard(t, v, max, cb))
                .OnChange(val =>
                {
                    if (_suppressCallbacks) return;
                    (string protocol, string host, _) = ServerUrlParts.Parse(_session.Config.ServerUrl);
                    UpdateServerUrl(protocol, host, val);
                });

            var reconnectBtn = new XcButton("Reconnect", XcButtonVariant.Primary, XcButtonSize.Md, XcIconId.Play)
                .OnClick(() =>
                {
                    _session.Reconnect();
                    ShowToast("Reconnecting voice channel...", XcBadgeVariant.Info, 1.5f);
                });
            reconnectBtn.Width(30f);

            var healthRow = new XcHStack()
                .Spacing(1.6f)
                .Align(TextAnchor.MiddleLeft)
                .ExpandChildren(width: false, height: false);
            healthRow.ExpandWidth();
            healthRow.Height(5.4f);
            healthRow.Add(
                new XcText("Server health", XcTextStyle.Label).Bold(),
                new XcSpacer(),
                _serverHealthStrip = new XcServerHealthStrip());

            _syncMpToggle = new XcToggle(true).OnChange(v =>
            {
                if (_suppressCallbacks) return;
                _session.SetSyncWithMultiplayer(v);
                _health.ProbeNow(_session.Config.ServerUrl);
                RefreshVisuals();
            });

            _serverCard.Add(
                healthRow,
                new XcDivider(),
                new XcSettingRow("Sync with Multiplayer", _syncMpToggle, "Use the same XC server as XC Multiplayer (recommended)"),
                new XcSettingRow("Protocol", _protocolChoice),
                new XcSettingRow("Server host", _hostInput),
                new XcSettingRow("Port", _portInput),
                new XcDivider(),
                new XcSettingRow("Connection", reconnectBtn, "Drop and reconnect to the active voice channel"));

            root.Add(statusCard, _tabs, _generalScroll, _audioScroll, _hudScroll, _serverCard);

            _built = true;
            RefreshDeviceList();
            RefreshVisuals();
        }

        /// <inheritdoc />
        protected override void OnActivated(bool firstActivation)
        {
            RefreshDeviceList();
            _session.IsHudPreviewActive = true;
            _session.Changed -= OnSessionChanged;
            _session.Changed += OnSessionChanged;
            _health.Changed -= OnHealthChanged;
            _health.Changed += OnHealthChanged;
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
            _session.IsHudPreviewActive = false;
            _session.Changed -= OnSessionChanged;
            _health.Changed -= OnHealthChanged;
            _healthWatch?.Dispose();
            _healthWatch = null;
        }

        /// <inheritdoc />
        protected override void OnDestroy()
        {
            _health.Changed -= OnHealthChanged;
            _healthWatch?.Dispose();
            _healthWatch = null;
            if (_session != null)
            {
                _session.IsHudPreviewActive = false;
                _session.Changed -= OnSessionChanged;
            }

            base.OnDestroy();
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
            _bannerHealthStrip?.UpdateStatus(
                snapshot.Rest,
                snapshot.RestDetail,
                snapshot.Enet,
                snapshot.EnetDetail,
                snapshot.RestLatencyMs,
                snapshot.EnetLatencyMs);
            _serverHealthStrip?.UpdateStatus(
                snapshot.Rest,
                snapshot.RestDetail,
                snapshot.Enet,
                snapshot.EnetDetail,
                snapshot.RestLatencyMs,
                snapshot.EnetLatencyMs);
        }

        private void OnSessionChanged()
        {
            if (_built)
            {
                RefreshVisuals();
            }
        }

        private void ApplyActiveTab()
        {
            _generalScroll?.Visible(_activeTab == 0);
            _audioScroll?.Visible(_activeTab == 1);
            _hudScroll?.Visible(_activeTab == 2);
            _serverCard?.Visible(_activeTab == 3);
            RebuildAllLayouts();
        }

        private void RefreshDeviceList()
        {
            List<string> devices = MicrophoneCapture.GetAvailableDevices();
            if (!string.IsNullOrEmpty(_session.Config.InputDevice) && !devices.Contains(_session.Config.InputDevice))
            {
                devices.Add(_session.Config.InputDevice);
            }

            _deviceOptions = devices;
            if (_deviceChoice != null)
            {
                string current = string.IsNullOrEmpty(_session.Config.InputDevice)
                    ? MicrophoneCapture.SystemDefaultLabel
                    : _session.Config.InputDevice;
                int idx = _deviceOptions.FindIndex(d => string.Equals(d, current, StringComparison.Ordinal));
                _deviceChoice.SetOptions(_deviceOptions, idx >= 0 ? idx : 0);
            }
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
                bool muted = _session.IsMuted;
                _statusIcon?.SetIcon(muted ? XcIconId.MicOff : XcIconId.Mic);
                _statusIcon?.Color(muted ? (Func<XcPalette, Color>)(p => p.Danger) : (p => p.AccentSecondary));
                if (_statusLineText != null) _statusLineText.Text = _status.StatusText;
                if (_detailLineText != null) _detailLineText.Text = BuildDetailLine();

                _quickMuteBtn?.SetText(muted ? "Unmute" : "Mute");
                _quickMuteBtn?.SetIcon(muted ? XcIconId.MicOff : XcIconId.Mic);
                _quickMuteBtn?.Variant(muted ? XcButtonVariant.Danger : XcButtonVariant.Secondary);

                _tabs?.Select(_activeTab, notify: false);

                // General
                int modeIdx = Array.IndexOf(Modes, _session.Config.Mode);
                _modeChoice?.Select(modeIdx >= 0 ? modeIdx : 0, notify: false);
                _codeRow?.Visible(_session.Config.Mode != VoiceMode.MultiplayerOnly);
                _codeInput?.SetValue(_session.Config.ChannelCode, notify: false);
                _mutedToggle?.SetValue(_session.IsMuted, notify: false);
                _startMutedToggle?.SetValue(_session.Config.StartMuted, notify: false);

                int actIdx = Array.IndexOf(ActivationModes, _session.Config.ActivationMode);
                _activationChoice?.Select(actIdx >= 0 ? actIdx : 0, notify: false);
                bool showBinding = _session.Config.ActivationMode != VoiceActivationMode.VoiceActivity;
                _keybindRow?.Visible(showBinding);
                _controllerRow?.Visible(showBinding);

                int keyIdx = Array.IndexOf(Keybinds, _session.Config.Keybind);
                _keybindChoice?.Select(keyIdx >= 0 ? keyIdx : 0, notify: false);
                int ctrlIdx = Array.IndexOf(Controllers, _session.Config.KeybindController);
                _controllerChoice?.Select(ctrlIdx >= 0 ? ctrlIdx : 0, notify: false);

                // Audio
                string dev = string.IsNullOrEmpty(_session.Config.InputDevice) ? MicrophoneCapture.SystemDefaultLabel : _session.Config.InputDevice;
                int devIdx = _deviceOptions.FindIndex(d => string.Equals(d, dev, StringComparison.Ordinal));
                _deviceChoice?.Select(devIdx >= 0 ? devIdx : 0, notify: false);
                _masterVolSlider?.SetValue(Mathf.Round(_session.Config.MasterVolume * PercentPerUnit), notify: false);
                _micGainSlider?.SetValue(Mathf.Round(_session.Config.MicGain * PercentPerUnit), notify: false);
                _cleanupToggle?.SetValue(_session.Config.VoiceCleanup, notify: false);
                _vadSlider?.SetValue(Mathf.Round(_session.Config.VadThreshold * VadScale), notify: false);

                // HUD
                _showHudToggle?.SetValue(_session.Config.ShowHudIndicator, notify: false);
                _hudOpacitySlider?.SetValue(Mathf.Round(_session.Config.HudOpacity * PercentPerUnit), notify: false);
                _hudXSlider?.SetValue(_session.Config.HudOffsetCamX, notify: false);
                _hudYSlider?.SetValue(_session.Config.HudOffsetCamY, notify: false);
                _hudZSlider?.SetValue(_session.Config.HudOffsetCamZ, notify: false);

                // Server
                _syncMpToggle?.SetValue(_session.IsSyncedWithMultiplayer, notify: false);
                (string protocol, string host, string port) = ServerUrlParts.Parse(_session.Config.ServerUrl);
                int protoIdx = Array.FindIndex(ServerUrlParts.Protocols, p => string.Equals(p, protocol, StringComparison.OrdinalIgnoreCase));
                _protocolChoice?.Select(protoIdx >= 0 ? protoIdx : 0, notify: false);
                _hostInput?.SetValue(host, notify: false);
                _portInput?.SetValue(port, notify: false);
                ApplyHealthSnapshot(_health.GetSnapshot(_session.Config.ServerUrl));
            }
            finally
            {
                _suppressCallbacks = false;
            }

            ApplyActiveTab();
        }

        private string BuildDetailLine()
        {
            if (_session.Status != VoiceConnectionStatus.Connected || _session.Peers.Count == 0)
            {
                return VoiceInputController.DescribeKeybind(_session.Config);
            }

            IEnumerable<string> names = _session.Peers.Select(p =>
            {
                string safe = VoiceTextSanitizer.EscapeRichText(p.DisplayName);
                return p.IsMuted ? $"{safe} (muted)" : safe;
            });
            return "In channel: " + string.Join(", ", names);
        }

        private void UpdateServerUrl(string protocol, string host, string port)
        {
            string combined = ServerUrlParts.Combine(protocol, host, port);
            _session.SetServerUrl(combined);
            _health.ProbeNow(combined);
            RefreshVisuals();
        }
    }
}
