#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Connection
{
    /// <summary>Client → server: the sender's avatar look (vanilla avatars). Sent after Welcome and on changes.</summary>
    /// <remarks>Id: SetAvatarLook · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#setavatarlook</remarks>
    public sealed class SetAvatarLookPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = AvatarLook.MaxSizeBytes;

        /// <inheritdoc />
        public PacketId Id => PacketId.SetAvatarLook;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>The look.</summary>
        public AvatarLook Look { get; set; } = new AvatarLook();

        /// <inheritdoc />
        public void Write(XcWriter writer) => Look.Write(writer);

        /// <inheritdoc />
        public void Read(XcReader reader, byte version) => Look = AvatarLook.Read(reader);
    }
}
