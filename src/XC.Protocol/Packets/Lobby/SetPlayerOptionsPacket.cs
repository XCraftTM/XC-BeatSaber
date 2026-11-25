#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Client → server: own difficulty/modifiers for the room's level (per-player options).</summary>
    /// <remarks>Id: SetPlayerOptions · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#setplayeroptions--playeroptions</remarks>
    public sealed class SetPlayerOptionsPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = PlayerOptions.SizeBytes;

        /// <inheritdoc />
        public PacketId Id => PacketId.SetPlayerOptions;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>The options (empty = use the room's).</summary>
        public PlayerOptions Options { get; set; } = new PlayerOptions();

        /// <inheritdoc />
        public void Write(XcWriter writer) => Options.Write(writer);

        /// <inheritdoc />
        public void Read(XcReader reader, byte version) => Options = PlayerOptions.Read(reader);
    }
}
