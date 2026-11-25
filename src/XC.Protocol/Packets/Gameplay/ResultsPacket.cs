#nullable enable
using System.Collections.Generic;
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Gameplay
{
    /// <summary>Server → clients: Round results. When this arrives, the room is already back in the Lobby phase (#2).</summary>
    /// <remarks>
    /// Id: Results · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#results
    /// </remarks>
    public sealed class ResultsPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 2 + ProtocolInfo.MaxPlayersPerRoom * PlayerResult.MaxSizeBytes;

        /// <inheritdoc />
        public PacketId Id => PacketId.Results;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>One entry per participant, best score first.</summary>
        public List<PlayerResult> Results { get; } = new List<PlayerResult>();

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteCount(Results.Count, ProtocolInfo.MaxPlayersPerRoom);
            foreach (PlayerResult item in Results)
            {
                item.Write(writer);
            }
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            Results.Clear();
            int resultsCount = reader.ReadCount(ProtocolInfo.MaxPlayersPerRoom);
            for (int i = 0; i < resultsCount; i++)
            {
                Results.Add(PlayerResult.Read(reader));
            }
        }
    }
}
