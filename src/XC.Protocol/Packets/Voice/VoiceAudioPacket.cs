#nullable enable
using System;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Voice
{
    /// <summary>
    /// Client → server and server → clients: one encoded Opus voice frame (48 kHz mono, 20 ms).
    /// </summary>
    /// <remarks>
    /// Id: VoiceAudio (96) · Version: 1 · Channel: Voice (unreliable sequenced) · Docs: docs/features/voice-chat.md
    /// The server never decodes audio; it overwrites <see cref="SenderId"/> and relays the Opus bytes.
    /// </remarks>
    public sealed class VoiceAudioPacket : IXcPacket
    {
        /// <summary>Maximum encoded size of one 20-ms Opus voice frame in bytes.</summary>
        public const int MaxOpusFrameBytes = 512;

        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 4 + 2 + 2 + MaxOpusFrameBytes;

        /// <inheritdoc />
        public PacketId Id => PacketId.VoiceAudio;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.Voice;

        /// <summary>Peer id of the speaker (filled by the server).</summary>
        public int SenderId { get; set; }

        /// <summary>Wrapping 16-bit frame sequence number for jitter/loss handling.</summary>
        public ushort Sequence { get; set; }

        /// <summary>Encoded Opus frame bytes (1..512 bytes).</summary>
        public byte[] OpusFrame { get; set; } = Array.Empty<byte>();

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteInt(SenderId);
            writer.WriteUShort(Sequence);
            writer.WriteBytes(OpusFrame, MaxOpusFrameBytes);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            SenderId = reader.ReadInt();
            Sequence = reader.ReadUShort();
            OpusFrame = reader.ReadBytes(MaxOpusFrameBytes);
        }
    }
}
