#nullable enable
namespace XC.Protocol.Packets
{
    /// <summary>
    /// How a packet travels. Mapped 1:1 to ENet channel ids and packet flags by the transport.
    /// </summary>
    public enum DeliveryChannel : byte
    {
        /// <summary>Arrives exactly once and in order. Lobby, start, results, note events, voice control.</summary>
        ReliableOrdered = 0,

        /// <summary>Arrives reliably on its own channel (does not block lobby traffic). Ping/Pong.</summary>
        ReliableUnordered = 1,

        /// <summary>May be lost; older packets are dropped. Live scores, poses, download progress.</summary>
        Sequenced = 2,

        /// <summary>Unreliable sequenced voice audio frames on a dedicated channel.</summary>
        Voice = 3
    }
}
