#nullable enable
using System.Collections.Generic;

namespace XC.Voice.Config
{
    /// <summary>Persisted settings of XC.Voice (UserData/XC/XC.Voice.json).</summary>
    internal sealed class VoiceConfig
    {
        public const string FileName = "XC.Voice";
        public const float MinMasterVolume = 0f;
        public const float MaxMasterVolume = 2f;
        public const float MinMicGain = 0.2f;
        public const float MaxMicGain = 3f;
        public const float MinVadThreshold = 0f;
        public const float MaxVadThreshold = 0.1f;

        /// <summary>Operating mode (standalone LobbyCode, MultiplayerOnly, or AutoSwitch).</summary>
        public VoiceMode Mode { get; set; } = VoiceMode.LobbyCode;

        /// <summary>Shared voice lobby code (min 4, max 32 chars) used in LobbyCode / AutoSwitch modes.</summary>
        public string ChannelCode { get; set; } = string.Empty;

        /// <summary>XC server REST base URL (same server as XC.Multiplayer).</summary>
        public string ServerUrl { get; set; } = "http://127.0.0.1:5180";

        /// <summary>Microphone device name (empty = system default).</summary>
        public string InputDevice { get; set; } = string.Empty;

        /// <summary>Global playback volume multiplier (0.0 to 2.0).</summary>
        public float MasterVolume { get; set; } = 1.0f;

        /// <summary>Microphone gain multiplier (0.2 to 3.0).</summary>
        public float MicGain { get; set; } = 1.0f;

        /// <summary>RMS voice activity threshold (0.0 disables gate, ~0.02 suppresses room noise).</summary>
        public float VadThreshold { get; set; } = 0.02f;

        /// <summary>Start with microphone muted when Beat Saber launches.</summary>
        public bool StartMuted { get; set; }

        /// <summary>Show a subtle floating voice indicator in menu and gameplay.</summary>
        public bool ShowHudIndicator { get; set; } = true;

        /// <summary>Optional per-speaker volume overrides keyed by display name (0.0 = locally muted).</summary>
        public Dictionary<string, float> PerUserVolume { get; set; } = new Dictionary<string, float>();
    }
}
