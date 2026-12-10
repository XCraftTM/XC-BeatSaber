#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.ViewControllers;
using XC.Voice.Audio;
using XC.Voice.Config;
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

        private VoiceSession _session = null!;
        private VoiceStatus _status = null!;
        private List<object> _deviceOptions = new List<object> { MicrophoneCapture.SystemDefaultLabel };

        [Inject]
        public void Construct(VoiceSession session, VoiceStatus status)
        {
            _session = session;
            _status = status;
        }

        [UIValue("status-line")]
        public string StatusLine => _status.StatusText;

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

        [UIValue("is-muted")]
        public bool IsMuted
        {
            get => _session.IsMuted;
            set => _session.SetMuted(value);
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

        [UIValue("server-url")]
        public string ServerUrl
        {
            get => _session.Config.ServerUrl;
            set
            {
                _session.Config.ServerUrl = (value ?? string.Empty).Trim();
                _session.ApplyConfig();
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

        [UIAction("format-percent")]
        private string FormatPercent(int percent) => percent == 0 ? "Off" : $"{percent} %";

        [UIAction("format-vad")]
        private string FormatVad(int value) => value == 0 ? "Always on" : $"{value / 10f:F1} %";

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            base.DidActivate(firstActivation, addedToHierarchy, screenSystemEnabling);
            RefreshDeviceList();
            _session.Changed += OnSessionChanged;
            RefreshBindings();
        }

        protected override void DidDeactivate(bool removedFromHierarchy, bool screenSystemDisabling)
        {
            _session.Changed -= OnSessionChanged;
            base.DidDeactivate(removedFromHierarchy, screenSystemDisabling);
        }

        private void OnSessionChanged() => RefreshBindings();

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
            NotifyPropertyChanged(nameof(HasPeers));
            NotifyPropertyChanged(nameof(PeersLine));
            NotifyPropertyChanged(nameof(IsMuted));
            NotifyPropertyChanged(nameof(VoiceModeValue));
            NotifyPropertyChanged(nameof(ChannelCode));
            NotifyPropertyChanged(nameof(ServerUrl));
            NotifyPropertyChanged(nameof(InputDevice));
            NotifyPropertyChanged(nameof(MasterVolume));
            NotifyPropertyChanged(nameof(MicGain));
            NotifyPropertyChanged(nameof(VadThreshold));
            NotifyPropertyChanged(nameof(StartMuted));
            NotifyPropertyChanged(nameof(ShowHud));
        }
    }
}
