#nullable enable
using System.Collections.Generic;
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Gameplay
{
    /// <summary>Server → clients: Load the level now. Players not in <see cref="ParticipantIds"/> stay in the lobby.</summary>
    /// <remarks>
    /// Id: LoadLevel · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#loadlevel
    /// </remarks>
    public sealed class LoadLevelPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = LevelSelection.MaxSizeBytes + 2 + ProtocolInfo.MaxPlayersPerRoom * 4 + 8 + 1;

        /// <inheritdoc />
        public PacketId Id => PacketId.LoadLevel;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Level and forced modifiers.</summary>
        public LevelSelection Selection { get; set; } = new LevelSelection();

        /// <summary>Players who take part in this round.</summary>
        public List<int> ParticipantIds { get; } = new List<int>();

        /// <summary>Participants that have not reported LevelLoaded by then are dropped from the round.</summary>
        public long LoadDeadlineServerMs { get; set; }

        /// <summary>Whether leaderboard mods may submit the score (E4).</summary>
        public bool AllowScoreSubmission { get; set; }

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            Selection.Write(writer);
            writer.WriteCount(ParticipantIds.Count, ProtocolInfo.MaxPlayersPerRoom);
            foreach (int item in ParticipantIds)
            {
                writer.WriteInt(item);
            }
            writer.WriteLong(LoadDeadlineServerMs);
            writer.WriteBool(AllowScoreSubmission);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            Selection = LevelSelection.Read(reader);
            ParticipantIds.Clear();
            int participantIdsCount = reader.ReadCount(ProtocolInfo.MaxPlayersPerRoom);
            for (int i = 0; i < participantIdsCount; i++)
            {
                ParticipantIds.Add(reader.ReadInt());
            }
            LoadDeadlineServerMs = reader.ReadLong();
            AllowScoreSubmission = reader.ReadBool();
        }
    }
}
