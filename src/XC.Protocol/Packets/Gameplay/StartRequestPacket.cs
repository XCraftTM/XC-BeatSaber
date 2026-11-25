#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Gameplay
{
    /// <summary>Host → server: Start the round. Without force, every player must be ready.</summary>
    /// <remarks>
    /// Id: StartRequest · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#startrequest
    /// </remarks>
    public sealed class StartRequestPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 1;

        /// <inheritdoc />
        public PacketId Id => PacketId.StartRequest;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Force start (#1): start with everybody who has the map, ready or not.</summary>
        public bool Force { get; set; }

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteBool(Force);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            Force = reader.ReadBool();
        }
    }
}
