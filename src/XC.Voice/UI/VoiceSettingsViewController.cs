#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using BeatSaberMarkupLanguage.ViewControllers;
using HMUI;
using IPA.Utilities;
using UnityEngine;
using UnityEngine.UI;
using XC.Core.Config;
using XC.Voice.Audio;
using XC.Voice.Config;
using XC.Voice.Input;
using XC.Voice.Session;
using Zenject;

namespace XC.Voice.UI
{
    /// <summary>
    /// Settings view for XC.Voice (opened via the gear icon in the XC menu).
    /// Changes are saved and applied immediately.
    /// </summary>
    [ViewDefinition("XC.Voice.UI.VoiceSettingsView.bsml")]
    internal sealed class VoiceSettingsViewController : BSMLAutomaticViewController
    {
        private const float PercentPerUnit = 100f;
        private const float VadScale = 1000f;

        private static readonly Dictionary<VoiceMode, string> ModeLabels = new Dictionary<VoiceMode, string>
        {
            [VoiceMode.LobbyCode] = "Lobby code",
            [VoiceMode.MultiplayerOnly] = "Multiplayer only",
            [VoiceMode.AutoSwitch] = "Auto switch",
        };

        private static readonly Dictionary<VoiceActivationMode, string> ActivationLabels = new Dictionary<VoiceActivationMode, string>
        {
            [VoiceActivationMode.VoiceActivity] = "Voice activity",
            [VoiceActivationMode.Hold] = "Hold (Push to talk)",
            [VoiceActivationMode.Toggle] = "Toggle (Mute / Unmute)",
        };

        private static readonly Dictionary<VoiceKeybind, string> KeybindLabels = new Dictionary<VoiceKeybind, string>
        {
            [VoiceKeybind.PrimaryButton] = "Primary (A / X)",
            [VoiceKeybind.SecondaryButton] = "Secondary (B / Y)",
            [VoiceKeybind.Trigger] = "Trigger",
            [VoiceKeybind.StickPress] = "Stick press",
            [VoiceKeybind.KeyboardV] = "Keyboard V",
        };

        private static readonly Dictionary<VoiceKeybindController, string> ControllerLabels = new Dictionary<VoiceKeybindController, string>
        {
            [VoiceKeybindController.Either] = "Either controller",
            [VoiceKeybindController.Left] = "Left controller",
            [VoiceKeybindController.Right] = "Right controller",
        };

        private VoiceSession _session = null!;
        private VoiceStatus _status = null!;
        private List<object> _deviceOptions = new List<object> { MicrophoneCapture.SystemDefaultLabel };
        private bool _paddingFixed;

        [Inject]
        public void Construct(VoiceSession session, VoiceStatus status)
        {
            _session = session;
            _status = status;
        }

        [UIValue("status-line")]
        public string StatusLine => _status.StatusText;

        [UIValue("activation-hint")]
        public string ActivationHint => VoiceInputController.DescribeKeybind(_session.Config);

        [UIValue("has-peers")]
        public bool HasPeers => _session.Status == VoiceConnectionStatus.Connected && _session.Peers.Count > 0;

        [UIValue("peers-line")]
        public string PeersLine
        {
            get
            {
                if (_session.Status != VoiceConnectionStatus.Connected || _session.Peers.Count == 0)
                {
                    return string.Empty;
                }

                IEnumerable<string> names = _session.Peers.Select(p =>
                {
                    string safe = VoiceTextSanitizer.EscapeRichText(p.DisplayName);
                    return p.IsMuted ? $"{safe} (muted)" : safe;
                });
                return "In channel: " + string.Join(", ", names);
            }
        }

        private bool _advanced;

        [UIValue("advanced")]
        public bool Advanced
        {
            get => _advanced;
            set
            {
                if (_advanced == value) return;
                _advanced = value;
                NotifyPropertyChanged(nameof(Advanced));
                RebuildScrollContent();
            }
        }

        [UIValue("show-code")]
        public bool ShowCode => _session.Config.Mode != VoiceMode.MultiplayerOnly;

        [UIValue("show-binding")]
        public bool ShowBinding => _session.Config.ActivationMode != VoiceActivationMode.VoiceActivity;

        [UIValue("cleanup")]
        public bool Cleanup
        {
            get => _session.Config.VoiceCleanup;
            set
            {
                _session.Config.VoiceCleanup = value;
                _session.ApplyConfig();
            }
        }

        [UIValue("is-muted")]
        public bool IsMuted
        {
            get => _session.IsMuted;
            set => _session.SetMuted(value);
        }

        [UIValue("activation-mode-options")]
        public List<object> ActivationModeOptions => ActivationLabels.Values.Cast<object>().ToList();

        [UIValue("activation-mode")]
        public string ActivationModeValue
        {
            get => ActivationLabels.TryGetValue(_session.Config.ActivationMode, out string? label)
                ? label
                : ActivationLabels[VoiceActivationMode.VoiceActivity];
            set
            {
                KeyValuePair<VoiceActivationMode, string> match = ActivationLabels.FirstOrDefault(p => p.Value == value);
                if (match.Value != null)
                {
                    _session.Config.ActivationMode = match.Key;
                    _session.ApplyConfig();
                    RebuildScrollContent();
                }
            }
        }

        [UIValue("keybind-options")]
        public List<object> KeybindOptions => KeybindLabels.Values.Cast<object>().ToList();

        [UIValue("keybind")]
        public string KeybindValue
        {
            get => KeybindLabels.TryGetValue(_session.Config.Keybind, out string? label)
                ? label
                : KeybindLabels[VoiceKeybind.PrimaryButton];
            set
            {
                KeyValuePair<VoiceKeybind, string> match = KeybindLabels.FirstOrDefault(p => p.Value == value);
                if (match.Value != null)
                {
                    _session.Config.Keybind = match.Key;
                    _session.ApplyConfig();
                }
            }
        }

        [UIValue("keybind-controller-options")]
        public List<object> KeybindControllerOptions => ControllerLabels.Values.Cast<object>().ToList();

        [UIValue("keybind-controller")]
        public string KeybindControllerValue
        {
            get => ControllerLabels.TryGetValue(_session.Config.KeybindController, out string? label)
                ? label
                : ControllerLabels[VoiceKeybindController.Either];
            set
            {
                KeyValuePair<VoiceKeybindController, string> match = ControllerLabels.FirstOrDefault(p => p.Value == value);
                if (match.Value != null)
                {
                    _session.Config.KeybindController = match.Key;
                    _session.ApplyConfig();
                }
            }
        }

        [UIValue("voice-mode-options")]
        public List<object> VoiceModeOptions => ModeLabels.Values.Cast<object>().ToList();

        [UIValue("voice-mode")]
        public string VoiceModeValue
        {
            get => ModeLabels.TryGetValue(_session.Config.Mode, out string? label) ? label : ModeLabels[VoiceMode.LobbyCode];
            set
            {
                KeyValuePair<VoiceMode, string> match = ModeLabels.FirstOrDefault(p => p.Value == value);
                if (match.Value != null)
                {
                    _session.Config.Mode = match.Key;
                    _session.ApplyConfig();
                    RebuildScrollContent();
                }
            }
        }

        [UIValue("channel-code")]
        public string ChannelCode
        {
            get => _session.Config.ChannelCode;
            set
            {
                _session.Config.ChannelCode = (value ?? string.Empty).Trim();
                _session.ApplyConfig();
            }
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

        [UIValue("input-device-options")]
        public List<object> InputDeviceOptions => _deviceOptions;

        [UIValue("input-device")]
        public string InputDevice
        {
            get => string.IsNullOrEmpty(_session.Config.InputDevice) ? MicrophoneCapture.SystemDefaultLabel : _session.Config.InputDevice;
            set
            {
                _session.Config.InputDevice = string.Equals(value, MicrophoneCapture.SystemDefaultLabel, StringComparison.Ordinal)
                    ? string.Empty
                    : value;
                _session.ApplyConfig(restartMicrophone: true);
            }
        }

        [UIValue("master-volume")]
        public int MasterVolume
        {
            get => (int)(_session.Config.MasterVolume * PercentPerUnit + 0.5f);
            set
            {
                _session.Config.MasterVolume = value / PercentPerUnit;
                _session.ApplyConfig();
            }
        }

        [UIValue("mic-gain")]
        public int MicGain
        {
            get => (int)(_session.Config.MicGain * PercentPerUnit + 0.5f);
            set
            {
                _session.Config.MicGain = value / PercentPerUnit;
                _session.ApplyConfig();
            }
        }

        [UIValue("vad-threshold")]
        public int VadThreshold
        {
            get => (int)(_session.Config.VadThreshold * VadScale + 0.5f);
            set
            {
                _session.Config.VadThreshold = value / VadScale;
                _session.ApplyConfig();
            }
        }

        [UIValue("start-muted")]
        public bool StartMuted
        {
            get => _session.Config.StartMuted;
            set
            {
                _session.Config.StartMuted = value;
                _session.ApplyConfig();
            }
        }

        [UIValue("show-hud")]
        public bool ShowHud
        {
            get => _session.Config.ShowHudIndicator;
            set
            {
                _session.Config.ShowHudIndicator = value;
                _session.ApplyConfig();
            }
        }

        [UIValue("hud-opacity")]
        public int HudOpacity
        {
            get => (int)(_session.Config.HudOpacity * PercentPerUnit + 0.5f);
            set
            {
                _session.Config.HudOpacity = value / PercentPerUnit;
                _session.ApplyConfig();
            }
        }

        [UIValue("hud-offset-x")]
        public float HudOffsetX
        {
            get => _session.Config.HudOffsetCamX;
            set
            {
                _session.Config.HudOffsetCamX = value;
                _session.ApplyConfig();
            }
        }

        [UIValue("hud-offset-y")]
        public float HudOffsetY
        {
            get => _session.Config.HudOffsetCamY;
            set
            {
                _session.Config.HudOffsetCamY = value;
                _session.ApplyConfig();
            }
        }

        [UIValue("hud-offset-z")]
        public float HudOffsetZ
        {
            get => _session.Config.HudOffsetCamZ;
            set
            {
                _session.Config.HudOffsetCamZ = value;
                _session.ApplyConfig();
            }
        }

        [UIAction("reconnect")]
        private void Reconnect() => _session.Reconnect();

        [UIAction("reset-hud")]
        private void OnResetHud()
        {
            _session.Config.HudOpacity = VoiceConfig.DefaultHudOpacity;
            _session.Config.HudOffsetCamX = VoiceConfig.DefaultHudOffsetCamX;
            _session.Config.HudOffsetCamY = VoiceConfig.DefaultHudOffsetCamY;
            _session.Config.HudOffsetCamZ = VoiceConfig.DefaultHudOffsetCamZ;
            _session.ApplyConfig();
        }

        [UIAction("format-percent")]
        private string FormatPercent(int percent) => percent == 0 ? "Off" : $"{percent} %";

        [UIAction("format-vad")]
        private string FormatVad(int value) => value == 0 ? "Always on" : $"{value / 10f:F1} %";

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            base.DidActivate(firstActivation, addedToHierarchy, screenSystemEnabling);
            FixScrollContentPadding();
            RefreshDeviceList();
            _session.IsHudPreviewActive = true;
            _session.Changed += OnSessionChanged;
            RefreshBindings();
        }

        protected override void DidDeactivate(bool removedFromHierarchy, bool screenSystemDisabling)
        {
            _session.IsHudPreviewActive = false;
            _session.Changed -= OnSessionChanged;
            base.DidDeactivate(removedFromHierarchy, screenSystemDisabling);
        }

        private void UpdateServerUrl(string protocol, string host, string port)
        {
            _session.Config.ServerUrl = ServerUrlParts.Combine(protocol, host, port);
            _session.ApplyConfig();
        }

        private void OnSessionChanged() => RefreshBindings();

        private void FixScrollContentPadding()
        {
            ScrollView? scroll = GetComponentInChildren<BSMLScrollView>(true) as ScrollView ?? GetComponentInChildren<ScrollView>(true);
            if (scroll == null || scroll.contentTransform == null)
            {
                return;
            }

            if (!_paddingFixed)
            {
                RectTransform? viewport = FieldAccessor<ScrollView, RectTransform>.Get(scroll, "_viewport");
                if (viewport != null && viewport.GetComponent<RectMask2D>() == null)
                {
                    viewport.gameObject.AddComponent<RectMask2D>();
                }

                VerticalLayoutGroup? vlg = scroll.contentTransform.GetComponent<VerticalLayoutGroup>();
                if (vlg != null)
                {
                    vlg.childControlWidth = true;
                    vlg.childForceExpandWidth = true;
                    vlg.padding = new RectOffset(5, 3, 1, 2);
                }

                RectTransform? rows = scroll.contentTransform.Find("BSMLScrollViewContentContainer") as RectTransform;
                if (rows != null && rows.TryGetComponent(out VerticalLayoutGroup rowsLayout))
                {
                    rowsLayout.childControlWidth = true;
                    rowsLayout.childForceExpandWidth = true;
                    rowsLayout.padding = new RectOffset(2, 2, 1, 2);
                }

                _paddingFixed = true;
            }

            RebuildScrollContent();
        }

        private void RebuildScrollContent()
        {
            ScrollView? scroll = GetComponentInChildren<BSMLScrollView>(true) as ScrollView ?? GetComponentInChildren<ScrollView>(true);
            if (scroll == null || scroll.contentTransform == null || !scroll.isActiveAndEnabled)
            {
                return;
            }

            RectTransform? rows = scroll.contentTransform.Find("BSMLScrollViewContentContainer") as RectTransform;
            if (rows != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(rows);
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.contentTransform);
            scroll.UpdateContentSize();
        }

        private void RefreshDeviceList()
        {
            List<string> devices = MicrophoneCapture.GetAvailableDevices();
            if (!string.IsNullOrEmpty(_session.Config.InputDevice) && !devices.Contains(_session.Config.InputDevice))
            {
                devices.Add(_session.Config.InputDevice);
            }

            _deviceOptions = devices.Cast<object>().ToList();
            NotifyPropertyChanged(nameof(InputDeviceOptions));
        }

        private void RefreshBindings()
        {
            NotifyPropertyChanged(nameof(StatusLine));
            NotifyPropertyChanged(nameof(ActivationHint));
            NotifyPropertyChanged(nameof(HasPeers));
            NotifyPropertyChanged(nameof(PeersLine));
            NotifyPropertyChanged(nameof(IsMuted));
            NotifyPropertyChanged(nameof(ShowBinding));
            NotifyPropertyChanged(nameof(ShowCode));
            NotifyPropertyChanged(nameof(Cleanup));
            NotifyPropertyChanged(nameof(ActivationModeValue));
            NotifyPropertyChanged(nameof(KeybindValue));
            NotifyPropertyChanged(nameof(KeybindControllerValue));
            NotifyPropertyChanged(nameof(VoiceModeValue));
            NotifyPropertyChanged(nameof(ChannelCode));
            NotifyPropertyChanged(nameof(ServerProtocol));
            NotifyPropertyChanged(nameof(ServerHost));
            NotifyPropertyChanged(nameof(ServerPort));
            NotifyPropertyChanged(nameof(InputDevice));
            NotifyPropertyChanged(nameof(MasterVolume));
            NotifyPropertyChanged(nameof(MicGain));
            NotifyPropertyChanged(nameof(VadThreshold));
            NotifyPropertyChanged(nameof(StartMuted));
            NotifyPropertyChanged(nameof(ShowHud));
            NotifyPropertyChanged(nameof(HudOpacity));
            NotifyPropertyChanged(nameof(HudOffsetX));
            NotifyPropertyChanged(nameof(HudOffsetY));
            NotifyPropertyChanged(nameof(HudOffsetZ));
        }
    }
}
