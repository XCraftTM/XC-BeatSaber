#nullable enable
using System;
using XC.Core.Api;
using XC.Multiplayer.Session;

namespace XC.Multiplayer.UI
{
    /// <summary>
    /// Connection status line of XC Multiplayer in the XC menu, e.g.
    /// "● Online · private room · 3 players · 12 ms". The room code is not shown (streams).
    /// </summary>
    internal sealed class MultiplayerStatus : IXcModuleStatus, IDisposable
    {
        private readonly MultiplayerSession _session;
        private string _last = string.Empty;

        public MultiplayerStatus(MultiplayerSession session)
        {
            _session = session;
            _session.Changed += OnChanged;
        }

        public event Action? StatusChanged;

        public string StatusText
        {
            get
            {
                RoomModel? room = _session.Room;
                switch (_session.Status)
                {
                    case SessionStatus.Connecting:
                        return "<color=#FFD54F>Connecting...</color>";
                    case SessionStatus.InRoom when room != null:
                        string kind = room.IsQuickPlay ? "Quick Play" : room.Settings.IsPublic ? "public room" : "private room";
                        int ping = _session.Connection?.PingMs ?? 0;
                        return $"<color=#7CFC8A>Online</color> - {kind} - {room.PlayerCount} player(s) - {ping} ms";
                    default:
                        return string.IsNullOrEmpty(_session.LastError) ? "<color=#9AA5AD>Offline</color>" : $"<color=#FF6B6B>Error:</color> {TextSanitizer.EscapeRichText(_session.LastError)}";
                }
            }
        }

        public void Dispose() => _session.Changed -= OnChanged;

        private void OnChanged()
        {
            // Session changes are frequent (live scores); only real text changes are passed on.
            string text = StatusText;
            if (text != _last)
            {
                _last = text;
                StatusChanged?.Invoke();
            }
        }
    }
}
