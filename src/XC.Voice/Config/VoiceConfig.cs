#nullable enable
using System.Collections.Generic;
using XC.Core.Config;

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
        public const float DefaultHudOpacity = 0.75f;
        public const float DefaultHudOffsetCamX = 0.68f;
        public const float DefaultHudOffsetCamY = 0.30f;
        public const float DefaultHudOffsetCamZ = 0.50f;

        /// <summary>Operating mode (standalone LobbyCode, MultiplayerOnly, or AutoSwitch).</summary>
        public VoiceMode Mode { get; set; } = VoiceMode.LobbyCode;

        /// <summary>Shared voice lobby code (min 4, max 32 chars) used in LobbyCode / AutoSwitch modes.</summary>
        public string ChannelCode { get; set; } = string.Empty;

        /// <summary>XC server REST base URL (same server as XC.Multiplayer).</summary>
        public string ServerUrl { get; set; } = CoreConfig.DefaultServerUrl;

        /// <summary>Microphone device name (empty = system default).</summary>
        public string InputDevice { get; set; } = string.Empty;

        /// <summary>Global playback volume multiplier (0.0 to 2.0).</summary>
        public float MasterVolume { get; set; } = 1.0f;

        /// <summary>Microphone gain multiplier (0.2 to 3.0).</summary>
        public float MicGain { get; set; } = 1.0f;

        /// <summary>RMS voice activity threshold (0.0 disables gate, ~0.02 suppresses room noise).</summary>
        public float VadThreshold { get; set; } = 0.02f;

        /// <summary>Reduce steady noise and correlated remote voice before encoding.</summary>
        public bool VoiceCleanup { get; set; } = true;

        /// <summary>Start with microphone muted when Beat Saber launches.</summary>
        public bool StartMuted { get; set; }

        /// <summary>Show the head-locked microphone HUD icon in the player's view (menu and gameplay).</summary>
        public bool ShowHudIndicator { get; set; } = true;

        /// <summary>Maximum opacity of the head-locked microphone HUD icon (0.0 to 1.0).</summary>
        public float HudOpacity { get; set; } = DefaultHudOpacity;

        /// <summary>Viewport X position of the microphone HUD icon (0.0 left to 1.0 right).</summary>
        public float HudOffsetCamX { get; set; } = DefaultHudOffsetCamX;

        /// <summary>Viewport Y position of the microphone HUD icon (0.0 bottom to 1.0 top).</summary>
        public float HudOffsetCamY { get; set; } = DefaultHudOffsetCamY;

        /// <summary>Distance in front of the player's camera in meters (0.3 to 1.2).</summary>
        public float HudOffsetCamZ { get; set; } = DefaultHudOffsetCamZ;

        /// <summary>How outgoing voice is activated (VoiceActivity, Hold / Push-to-Talk, or Toggle).</summary>
        public VoiceActivationMode ActivationMode { get; set; } = VoiceActivationMode.VoiceActivity;

        /// <summary>VR controller / keyboard button used for Hold or Toggle activation.</summary>
        public VoiceKeybind Keybind { get; set; } = VoiceKeybind.PrimaryButton;

        /// <summary>Which VR controller the activation button applies to.</summary>
        public VoiceKeybindController KeybindController { get; set; } = VoiceKeybindController.Either;

        /// <summary>Optional per-speaker volume overrides keyed by display name (0.0 = locally muted).</summary>
        public Dictionary<string, float> PerUserVolume { get; set; } = new Dictionary<string, float>();
    }
}
