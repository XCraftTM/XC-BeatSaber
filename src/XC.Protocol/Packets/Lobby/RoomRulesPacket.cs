#nullable enable
using System.Collections.Generic;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Host → server (request), server → clients (confirmed): the room's rules (#5).</summary>
    /// <remarks>
    /// Id: RoomRules · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#roomrules
    /// </remarks>
    public sealed class RoomRulesPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 2 + ProtocolInfo.MaxForbiddenMods * (2 + ProtocolInfo.MaxModIdLength * 3);

        /// <inheritdoc />
        public PacketId Id => PacketId.RoomRules;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>BSIPA plugin ids that must not be enabled to get ready (case-insensitive).</summary>
        public List<string> ForbiddenModIds { get; } = new List<string>();

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteCount(ForbiddenModIds.Count, ProtocolInfo.MaxForbiddenMods);
            foreach (string id in ForbiddenModIds)
            {
                writer.WriteString(id, ProtocolInfo.MaxModIdLength);
            }
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            ForbiddenModIds.Clear();
            int count = reader.ReadCount(ProtocolInfo.MaxForbiddenMods);
            for (int i = 0; i < count; i++)
            {
                ForbiddenModIds.Add(reader.ReadString(ProtocolInfo.MaxModIdLength));
            }
        }
    }
}
