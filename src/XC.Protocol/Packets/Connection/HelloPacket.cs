#nullable enable
using System.Collections.Generic;
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Connection
{
    /// <summary>Client → server: First packet after connecting: who the client is and what it can do.</summary>
    /// <remarks>
    /// Id: Hello · Version: 1 · Channel: ReliableOrdered · Docs: docs/protocol.md#hello
    /// </remarks>
    public sealed class HelloPacket : IXcPacket
    {
        /// <summary>Maximum length of <see cref="ModVersion"/>.</summary>
        public const int MaxModVersionLength = 32;

        /// <summary>Maximum number of capability entries.</summary>
        public const int MaxCapabilities = 16;

        /// <summary>Maximum length of one capability id.</summary>
        public const int MaxCapabilityLength = 64;

        /// <summary>Encoded size of the two identity strings.</summary>
        public const int PlayerInfoStrings = 2 + ProtocolInfo.MaxUserIdLength * 3 + 2 + ProtocolInfo.MaxPlayerNameLength * 3;

        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = 2 + (2 + MaxModVersionLength * 3) + PlayerInfoStrings + 1 + 2 + MaxCapabilities * (2 + MaxCapabilityLength * 3);

        /// <inheritdoc />
        public PacketId Id => PacketId.Hello;

        /// <inheritdoc />
        public byte Version => 1;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>Must equal <see cref="ProtocolInfo.ProtocolVersion"/> of the server.</summary>
        public ushort ProtocolVersion { get; set; }

        /// <summary>Version of the sending mod or tool (e.g. "0.1.0").</summary>
        public string ModVersion { get; set; } = string.Empty;

        /// <summary>Platform user id (not verified in the MVP, see PLAN.md E7).</summary>
        public string UserId { get; set; } = string.Empty;

        /// <summary>Display name.</summary>
        public string UserName { get; set; } = string.Empty;

        /// <summary>Platform of <see cref="UserId"/>.</summary>
        public Platform Platform { get; set; }

        /// <summary>Ids of enabled XC modules/features, e.g. "XC.Multiplayer".</summary>
        public List<string> Capabilities { get; } = new List<string>();

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            writer.WriteUShort(ProtocolVersion);
            writer.WriteString(ModVersion, MaxModVersionLength);
            writer.WriteString(UserId, ProtocolInfo.MaxUserIdLength);
            writer.WriteString(UserName, ProtocolInfo.MaxPlayerNameLength);
            writer.WriteByte((byte)Platform);
            writer.WriteCount(Capabilities.Count, MaxCapabilities);
            foreach (string item in Capabilities)
            {
                writer.WriteString(item, MaxCapabilityLength);
            }
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            ProtocolVersion = reader.ReadUShort();
            ModVersion = reader.ReadString(MaxModVersionLength);
            UserId = reader.ReadString(ProtocolInfo.MaxUserIdLength);
            UserName = reader.ReadString(ProtocolInfo.MaxPlayerNameLength);
            Platform = reader.ReadEnum<Platform>();
            Capabilities.Clear();
            int capabilitiesCount = reader.ReadCount(MaxCapabilities);
            for (int i = 0; i < capabilitiesCount; i++)
            {
                Capabilities.Add(reader.ReadString(MaxCapabilityLength));
            }
        }
    }
}
