#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Voice
{
    /// <summary>Client → server: join (or switch to) a voice channel by its 32-byte key.</summary>
    /// <remarks>
    /// Id: JoinVoiceChannel (90) · Version: 1 · Channel: ReliableOrdered · Docs: docs/features/voice-chat.md
    /// </remarks>
    public sealed class JoinVoiceChannelPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 2 + VoiceChannelKey.KeyLengthBytes + 2 + ProtocolInfo.MaxPlayerNameLength * 3 + 1;

        /// <inheritdoc />
        public PacketId Id => PacketId.JoinVoiceChannel;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>32-byte SHA-256 channel key (<see cref="VoiceChannelKey"/>).</summary>
        public byte[] ChannelKey { get; set; } = new byte[VoiceChannelKey.KeyLengthBytes];

        /// <summary>Display name shown to other peers in the voice channel.</summary>
        public string DisplayName { get; set; } = string.Empty;

        /// <summary>Initial microphone mute state.</summary>
        public bool IsMuted { get; set; }

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteBytes(ChannelKey, VoiceChannelKey.KeyLengthBytes);
            writer.WriteString(DisplayName, ProtocolInfo.MaxPlayerNameLength);
            writer.WriteBool(IsMuted);
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            ChannelKey = reader.ReadBytes(VoiceChannelKey.KeyLengthBytes);
            DisplayName = reader.ReadString(ProtocolInfo.MaxPlayerNameLength);
            IsMuted = reader.ReadBool();
        }
    }
}
