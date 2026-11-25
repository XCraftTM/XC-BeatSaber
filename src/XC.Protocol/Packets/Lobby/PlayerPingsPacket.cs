#nullable enable
using System.Collections.Generic;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Server → clients: round-trip time of every player in the room (shown in the player list).</summary>
    /// <remarks>
    /// Id: PlayerPings · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#playerpings
    /// </remarks>
    public sealed class PlayerPingsPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 2 + ProtocolInfo.MaxPlayersPerRoom * (4 + 2);

        /// <inheritdoc />
        public PacketId Id => PacketId.PlayerPings;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Player id and round-trip time in milliseconds (capped at 65535).</summary>
        public List<(int PlayerId, ushort RoundTripMs)> Pings { get; } = new List<(int, ushort)>();

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteCount(Pings.Count, ProtocolInfo.MaxPlayersPerRoom);
            foreach ((int playerId, ushort roundTripMs) in Pings)
            {
                writer.WriteInt(playerId);
                writer.WriteUShort(roundTripMs);
            }
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            Pings.Clear();
            int count = reader.ReadCount(ProtocolInfo.MaxPlayersPerRoom);
            for (int i = 0; i < count; i++)
            {
                Pings.Add((reader.ReadInt(), reader.ReadUShort()));
            }
        }
    }
}
