#nullable enable
namespace XC.Protocol.Packets
{
    /// <summary>
    /// How a packet travels. Mapped to a LiteNetLib DeliveryMethod by the transport.
    /// </summary>
    public enum DeliveryChannel : byte
    {
        /// <summary>Arrives exactly once and in order. Lobby, start, results.</summary>
        ReliableOrdered = 0,

        /// <summary>Arrives exactly once, order not guaranteed. Note events (later).</summary>
        ReliableUnordered = 1,

        /// <summary>May be lost; older packets are dropped. Live scores, poses.</summary>
        Sequenced = 2
    }
}
