#nullable enable
namespace XC.Voice.Config
{
    /// <summary>VR controller or keyboard button used for Push-to-Talk / Push-to-Toggle.</summary>
    internal enum VoiceKeybind
    {
        /// <summary>Primary controller button (A / X).</summary>
        PrimaryButton = 0,

        /// <summary>Secondary controller button (B / Y).</summary>
        SecondaryButton = 1,

        /// <summary>Index trigger.</summary>
        Trigger = 2,

        /// <summary>Thumbstick / joystick press.</summary>
        StickPress = 3,

        /// <summary>Desktop keyboard V key only.</summary>
        KeyboardV = 4,
    }
}
