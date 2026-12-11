#nullable enable
namespace XC.Voice.Config
{
    /// <summary>How outgoing microphone transmission is activated.</summary>
    internal enum VoiceActivationMode
    {
        /// <summary>Continuous voice activity detection gated by the noise threshold.</summary>
        VoiceActivity = 0,

        /// <summary>Push-to-Talk: transmit while holding the configured button.</summary>
        Hold = 1,

        /// <summary>Push-to-Toggle: press the configured button to mute or unmute.</summary>
        Toggle = 2,
    }
}
