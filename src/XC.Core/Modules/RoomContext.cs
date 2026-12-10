#nullable enable
using System;
using XC.Core.Api;

namespace XC.Core.Modules
{
    /// <summary>Default in-process implementation of <see cref="IXcRoomContext"/>.</summary>
    internal sealed class RoomContext : IXcRoomContext
    {
        public string? ActiveRoomCode { get; private set; }

        public string? ActiveVoiceToken { get; private set; }

        public string? ActiveServerUrl { get; private set; }

        public event Action? RoomChanged;

        public void SetRoom(string? roomCode, string? voiceToken = null, string? serverUrl = null)
        {
            if (string.Equals(ActiveRoomCode, roomCode, StringComparison.Ordinal)
                && string.Equals(ActiveVoiceToken, voiceToken, StringComparison.Ordinal)
                && string.Equals(ActiveServerUrl, serverUrl, StringComparison.Ordinal))
            {
                return;
            }

            ActiveRoomCode = roomCode;
            ActiveVoiceToken = voiceToken;
            ActiveServerUrl = serverUrl;
            RoomChanged?.Invoke();
        }
    }
}
