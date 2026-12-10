#nullable enable
using System;

namespace XC.Core.Api
{
    /// <summary>
    /// Shared room context published by a multiplayer module so independent modules
    /// (such as XC.Voice in Multiplayer-Only / Auto-Switch mode) can follow the active
    /// room without referencing XC.Multiplayer directly (AGENTS.md rule 3).
    /// </summary>
    public interface IXcRoomContext
    {
        /// <summary>Code of the active multiplayer room, or null when not in a room.</summary>
        string? ActiveRoomCode { get; }

        /// <summary>Server-issued voice token for the active room, or null when unavailable.</summary>
        string? ActiveVoiceToken { get; }

        /// <summary>Server URL of the active multiplayer room, or null when not in a room.</summary>
        string? ActiveServerUrl { get; }

        /// <summary>Raised whenever the active room or its voice token changed.</summary>
        event Action? RoomChanged;

        /// <summary>Updates the active room context (pass null to clear).</summary>
        void SetRoom(string? roomCode, string? voiceToken = null, string? serverUrl = null);
    }
}
