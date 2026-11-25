#nullable enable
using System.Collections.Generic;
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Gameplay
{
    /// <summary>Participant → server: note events since the last batch (about 10 per second).</summary>
    /// <remarks>Id: NoteEvents · Version: 1 · Channel: ReliableOrdered (every note counts) · Docs: docs/protocol.md#noteevents--playernoteevents</remarks>
    public sealed class NoteEventsPacket : IXcPacket
    {
        /// <summary>Most events per packet (a dense map has ~20 notes per second).</summary>
        public const int MaxEvents = 64;

        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 2 + MaxEvents * NoteEvent.SizeBytes;

        /// <inheritdoc />
        public PacketId Id => PacketId.NoteEvents;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>The events, oldest first.</summary>
        public List<NoteEvent> Events { get; } = new List<NoteEvent>();

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteCount(Events.Count, MaxEvents);
            foreach (NoteEvent e in Events)
            {
                e.Write(writer);
            }
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            Events.Clear();
            int count = reader.ReadCount(MaxEvents);
            for (int i = 0; i < count; i++)
            {
                Events.Add(NoteEvent.Read(reader));
            }
        }
    }
}
