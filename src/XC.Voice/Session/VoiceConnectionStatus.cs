#nullable enable

namespace XC.Voice.Session
{
    /// <summary>Connection lifecycle state of <see cref="VoiceSession"/>.</summary>
    internal enum VoiceConnectionStatus
    {
        Disabled = 0,
        Idle = 1,
        Connecting = 2,
        Connected = 3,
        Error = 4,
    }
}
