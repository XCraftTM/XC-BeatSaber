#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Connection
{
    /// <summary>Server → client: Tells the client that a request failed or the connection will be closed.</summary>
    /// <remarks>
    /// Id: Error · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#error
    /// </remarks>
    public sealed class ErrorPacket : IXcPacket
    {
        /// <summary>Maximum length of <see cref="Message"/>.</summary>
        public const int MaxMessageLength = 256;

        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 2 + 2 + MaxMessageLength * 3 + 1;

        /// <inheritdoc />
        public PacketId Id => PacketId.Error;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Machine readable reason.</summary>
        public ErrorCode Code { get; set; }

        /// <summary>English text for logs; clients show a localized text based on <see cref="Code"/>.</summary>
        public string Message { get; set; } = string.Empty;

        /// <summary>True if the server closes the connection right after this packet.</summary>
        public bool IsFatal { get; set; }

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteUShort((ushort)Code);
            writer.WriteString(Message, MaxMessageLength);
            writer.WriteBool(IsFatal);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            // Unknown codes are kept so newer servers can add codes.
            Code = (ErrorCode)reader.ReadUShort();
            Message = reader.ReadString(MaxMessageLength);
            IsFatal = reader.ReadBool();
        }
    }
}
