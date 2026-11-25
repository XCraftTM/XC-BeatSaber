#nullable enable
using System.Collections.Generic;
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Server → client: Full snapshot of a room. Sent to a player right after joining.</summary>
    /// <remarks>
    /// Id: RoomState · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#roomstate
    /// </remarks>
    public sealed class RoomStatePacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 2 + ProtocolInfo.RoomCodeLength * 3 + 1 + 4 + RoomSettings.SizeBytes + 1 + LevelSelection.MaxSizeBytes + 2 + ProtocolInfo.MaxPlayersPerRoom * RoomPlayer.MaxSizeBytes + 8;

        /// <inheritdoc />
        public PacketId Id => PacketId.RoomState;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Room code.</summary>
        public string RoomCode { get; set; } = string.Empty;

        /// <summary>Current phase.</summary>
        public RoomPhase Phase { get; set; }

        /// <summary>Player id of the host.</summary>
        public int HostPlayerId { get; set; }

        /// <summary>Room settings.</summary>
        public RoomSettings Settings { get; set; } = new RoomSettings();

        /// <summary>Selected level, or null if the host has not picked one.</summary>
        public LevelSelection? Selection { get; set; }

        /// <summary>Everybody in the room, including the receiver.</summary>
        public List<RoomPlayer> Players { get; } = new List<RoomPlayer>();

        /// <summary>Start time of the running round (Playing phase), otherwise 0. Needed later for jump-in (#6) and lobby music (#4).</summary>
        public long RoundStartTimeServerMs { get; set; }

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteString(RoomCode, ProtocolInfo.RoomCodeLength);
            writer.WriteByte((byte)Phase);
            writer.WriteInt(HostPlayerId);
            Settings.Write(writer);
            writer.WriteBool(Selection != null);
            Selection?.Write(writer);
            writer.WriteCount(Players.Count, ProtocolInfo.MaxPlayersPerRoom);
            foreach (RoomPlayer item in Players)
            {
                item.Write(writer);
            }
            writer.WriteLong(RoundStartTimeServerMs);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            RoomCode = reader.ReadString(ProtocolInfo.RoomCodeLength);
            Phase = reader.ReadEnum<RoomPhase>();
            HostPlayerId = reader.ReadInt();
            Settings = RoomSettings.Read(reader);
            Selection = reader.ReadBool() ? LevelSelection.Read(reader) : null;
            Players.Clear();
            int playersCount = reader.ReadCount(ProtocolInfo.MaxPlayersPerRoom);
            for (int i = 0; i < playersCount; i++)
            {
                Players.Add(RoomPlayer.Read(reader));
            }
            RoundStartTimeServerMs = reader.ReadLong();
        }
    }
}
