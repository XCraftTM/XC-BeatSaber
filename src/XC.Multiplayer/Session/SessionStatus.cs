#nullable enable
namespace XC.Multiplayer.Session
{
    /// <summary>What the multiplayer session is doing.</summary>
    internal enum SessionStatus
    {
        /// <summary>Not connected.</summary>
        Offline,

        /// <summary>Talking to the server (REST or UDP handshake).</summary>
        Connecting,

        /// <summary>Connected and inside a room.</summary>
        InRoom
    }
}
