#nullable enable
using System;
using XC.Core.Api;
using XC.Voice.Config;
using XC.Voice.Session;

namespace XC.Voice.UI
{
    /// <summary>
    /// Live status line for XC Voice in the XC menu (never shows the raw lobby code for stream safety).
    /// </summary>
    internal sealed class VoiceStatus : IXcModuleStatus, IDisposable
    {
        private readonly VoiceSession _session;
        private string _last = string.Empty;

        public VoiceStatus(VoiceSession session)
        {
            _session = session;
            _session.Changed += OnChanged;
        }

        public event Action? StatusChanged;

        public string StatusText
        {
            get
            {
                switch (_session.Status)
                {
                    case VoiceConnectionStatus.Connecting:
                        return "<color=#FFD54F>Connecting...</color>";
                    case VoiceConnectionStatus.Connected:
                        string micPart;
                        if (_session.IsMuted)
                        {
                            micPart = " - <color=#FFB74D>Muted</color>";
                        }
                        else if (_session.Config.ActivationMode == VoiceActivationMode.Hold)
                        {
                            micPart = _session.IsPushToTalkHeld
                                ? " - <color=#00E5FF>Talking</color>"
                                : " - <color=#9AA5AD>PTT</color>";
                        }
                        else if (_session.Config.ActivationMode == VoiceActivationMode.Toggle)
                        {
                            micPart = " - Toggle";
                        }
                        else
                        {
                            micPart = string.Empty;
                        }

                        string label = string.IsNullOrEmpty(_session.ActiveChannelLabel) ? "Voice" : _session.ActiveChannelLabel;
                        int count = _session.Peers.Count;
                        return $"<color=#7CFC8A>Connected</color> - {label} - {count} user(s) - {_session.PingMs} ms{micPart}";
                    case VoiceConnectionStatus.Error:
                        return $"<color=#FF6B6B>Error:</color> {VoiceTextSanitizer.EscapeRichText(_session.LastError ?? "Error")}";
                    case VoiceConnectionStatus.Idle:
                        return _session.Config.Mode == VoiceMode.MultiplayerOnly
                            ? "<color=#9AA5AD>Waiting for multiplayer room</color>"
                            : "<color=#9AA5AD>Set a lobby code (4+ chars) in Settings</color>";
                    default:
                        return "<color=#9AA5AD>Off</color>";
                }
            }
        }

        public void Dispose() => _session.Changed -= OnChanged;

        private void OnChanged()
        {
            string text = StatusText;
            if (text != _last)
            {
                _last = text;
                StatusChanged?.Invoke();
            }
        }
    }
}
