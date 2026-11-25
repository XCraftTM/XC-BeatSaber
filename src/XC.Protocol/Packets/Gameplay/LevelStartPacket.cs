#nullable enable
using System.Collections.Generic;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Gameplay
{
    /// <summary>Server → clients: Synchronized start. Every participant starts the song at exactly this server time.</summary>
    /// <remarks>
    /// Id: LevelStart · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#levelstart
    /// </remarks>
    public sealed class LevelStartPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 8 + 2 + ProtocolInfo.MaxPlayersPerRoom * 4;

        /// <inheritdoc />
        public PacketId Id => PacketId.LevelStart;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Server time at which song time 0 plays.</summary>
        public long StartTimeServerMs { get; set; }

        /// <summary>Players who actually play (loaded in time).</summary>
        public List<int> ParticipantIds { get; } = new List<int>();

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteLong(StartTimeServerMs);
            writer.WriteCount(ParticipantIds.Count, ProtocolInfo.MaxPlayersPerRoom);
            foreach (int item in ParticipantIds)
            {
                writer.WriteInt(item);
            }
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            StartTimeServerMs = reader.ReadLong();
            ParticipantIds.Clear();
            int participantIdsCount = reader.ReadCount(ProtocolInfo.MaxPlayersPerRoom);
            for (int i = 0; i < participantIdsCount; i++)
            {
                ParticipantIds.Add(reader.ReadInt());
            }
        }
    }
}
