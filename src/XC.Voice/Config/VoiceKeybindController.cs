#nullable enable
namespace XC.Voice.Config
{
    /// <summary>Which VR controller the voice activation button applies to.</summary>
    internal enum VoiceKeybindController
    {
        /// <summary>Either left or right VR controller.</summary>
        Either = 0,

        /// <summary>Left VR controller only.</summary>
        Left = 1,

        /// <summary>Right VR controller only.</summary>
        Right = 2,
    }
}
