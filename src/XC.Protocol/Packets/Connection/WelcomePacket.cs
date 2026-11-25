#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Connection
{
    /// <summary>Server → client: Handshake accepted. Carries the server-assigned player id.</summary>
    /// <remarks>
    /// Id: Welcome · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#welcome
    /// </remarks>
    public sealed class WelcomePacket : IXcPacket
    {
        /// <summary>Maximum length of <see cref="ServerVersion"/>.</summary>
        public const int MaxServerVersionLength = 32;

        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 4 + 2 + MaxServerVersionLength * 3 + 8;

        /// <inheritdoc />
        public PacketId Id => PacketId.Welcome;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Id of this connection; used in all room packets.</summary>
        public int PlayerId { get; set; }

        /// <summary>Server build version.</summary>
        public string ServerVersion { get; set; } = string.Empty;

        /// <summary>Server time when sending. Only a first estimate; use Ping/Pong for real sync.</summary>
        public long ServerTimeMs { get; set; }

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteInt(PlayerId);
            writer.WriteString(ServerVersion, MaxServerVersionLength);
            writer.WriteLong(ServerTimeMs);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            PlayerId = reader.ReadInt();
            ServerVersion = reader.ReadString(MaxServerVersionLength);
            ServerTimeMs = reader.ReadLong();
        }
    }
}
