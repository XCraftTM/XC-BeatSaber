#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Connection
{
    /// <summary>Client → server: Clock sync request (NTP-like). The server answers immediately with Pong.</summary>
    /// <remarks>
    /// Id: Ping · Version: 1 · Channel: ReliableUnordered · Docs: docs/protocol.md#ping
    /// Reliable but unordered: a lost ping would only cost one sample, but resending keeps the sample count predictable; RTT samples of resent pings are filtered out by the estimator because their RTT is large.
    /// </remarks>
    public sealed class PingPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 8;

        /// <inheritdoc />
        public PacketId Id => PacketId.Ping;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableUnordered;

        /// <summary>Client's local monotonic time when sending.</summary>
        public long ClientTimeMs { get; set; }

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteLong(ClientTimeMs);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            ClientTimeMs = reader.ReadLong();
        }
    }
}
