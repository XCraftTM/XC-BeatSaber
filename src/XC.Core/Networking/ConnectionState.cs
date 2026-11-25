#nullable enable
namespace XC.Core.Networking
{
    /// <summary>State of an <see cref="XcConnection"/>.</summary>
    public enum ConnectionState
    {
        /// <summary>Not connected.</summary>
        Disconnected,

        /// <summary>UDP connection is being established.</summary>
        Connecting,

        /// <summary>Connected, Hello sent, waiting for Welcome.</summary>
        Handshaking,

        /// <summary>Welcome received; room packets may be sent.</summary>
        Connected
    }
}
