#nullable enable
using System;

namespace XC.Core.Api
{
    /// <summary>
    /// Optional voice-chat control bridge exposed by <c>XC.Voice</c> so other modules
    /// (such as <c>XC.Multiplayer</c>'s lobby header &amp; player modal) can toggle local mute
    /// and adjust per-player voice volume without taking a direct assembly reference.
    /// </summary>
    public interface IXcVoiceControl
    {
        /// <summary>True when the Voice module is enabled and ready.</summary>
        bool IsAvailable { get; }

        /// <summary>True when currently connected to a voice channel.</summary>
        bool IsConnected { get; }

        /// <summary>True when the local microphone is muted.</summary>
        bool IsMuted { get; }

        /// <summary>Raised whenever mute, connection, or per-user volume state changes.</summary>
        event Action? Changed;

        /// <summary>Toggles local microphone mute.</summary>
        void ToggleMute();

        /// <summary>Returns the playback volume multiplier for <paramref name="displayName"/> (0.0 – 2.0, default 1.0).</summary>
        float GetUserVolume(string displayName);

        /// <summary>Sets and persists the playback volume multiplier for <paramref name="displayName"/> (0.0 – 2.0).</summary>
        void SetUserVolume(string displayName, float volume);

        /// <summary>True if <paramref name="displayName"/> is locally muted (volume 0).</summary>
        bool IsUserMuted(string displayName);

        /// <summary>Locally mutes or unmutes <paramref name="displayName"/> while remembering their previous non-zero volume.</summary>
        void SetUserMuted(string displayName, bool muted);
    }
}
