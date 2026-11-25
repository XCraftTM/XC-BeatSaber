#nullable enable
using System.Collections.Generic;
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Gameplay
{
    /// <summary>Server → clients: a participant's note events (spectators, lanes).</summary>
    /// <remarks>Id: PlayerNoteEvents · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#noteevents--playernoteevents</remarks>
    public sealed class PlayerNoteEventsPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 4 + NoteEventsPacket.MaxPayloadSizeBytes;

        /// <inheritdoc />
        public PacketId Id => PacketId.PlayerNoteEvents;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>The player.</summary>
        public int PlayerId { get; set; }

        /// <summary>The events, oldest first.</summary>
        public List<NoteEvent> Events { get; } = new List<NoteEvent>();

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteInt(PlayerId);
            writer.WriteCount(Events.Count, NoteEventsPacket.MaxEvents);
            foreach (NoteEvent e in Events)
            {
                e.Write(writer);
            }
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            PlayerId = reader.ReadInt();
            Events.Clear();
            int count = reader.ReadCount(NoteEventsPacket.MaxEvents);
            for (int i = 0; i < count; i++)
            {
                Events.Add(NoteEvent.Read(reader));
            }
        }
    }
}
