#nullable enable
using System.Collections.Generic;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Connection
{
    /// <summary>Client → server: ids of the client's enabled BSIPA plugins (room rules, #5).</summary>
    /// <remarks>
    /// Id: ClientMods · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#clientmods
    /// Sent once after Welcome. Clients can lie; this is "friend fairness", not anti-cheat.
    /// </remarks>
    public sealed class ClientModsPacket : IXcPacket
    {
        /// <summary>Maximum number of reported mods.</summary>
        public const int MaxMods = 200;

        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 2 + MaxMods * (2 + ProtocolInfo.MaxModIdLength * 3);

        /// <inheritdoc />
        public PacketId Id => PacketId.ClientMods;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>BSIPA plugin ids, e.g. "IntroSkip".</summary>
        public List<string> ModIds { get; } = new List<string>();

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteCount(ModIds.Count, MaxMods);
            foreach (string id in ModIds)
            {
                writer.WriteString(id, ProtocolInfo.MaxModIdLength);
            }
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            ModIds.Clear();
            int count = reader.ReadCount(MaxMods);
            for (int i = 0; i < count; i++)
            {
                ModIds.Add(reader.ReadString(ProtocolInfo.MaxModIdLength));
            }
        }
    }
}
