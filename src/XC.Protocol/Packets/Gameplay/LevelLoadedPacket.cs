#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Gameplay
{
    /// <summary>Client → server: The client finished loading (or could not load) the level and waits for LevelStart.</summary>
    /// <remarks>
    /// Id: LevelLoaded · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#levelloaded
    /// </remarks>
    public sealed class LevelLoadedPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 1;

        /// <inheritdoc />
        public PacketId Id => PacketId.LevelLoaded;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>False if loading failed; the player is dropped from the round.</summary>
        public bool Success { get; set; }

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteBool(Success);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            Success = reader.ReadBool();
        }
    }
}
