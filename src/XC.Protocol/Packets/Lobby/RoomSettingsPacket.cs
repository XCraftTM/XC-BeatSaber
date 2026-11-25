#nullable enable
using XC.Protocol.Models;
using XC.Protocol.Serialization;

namespace XC.Protocol.Packets.Lobby
{
    /// <summary>Host → server (request), server → clients (clamped, confirmed): Room settings change.</summary>
    /// <remarks>
    /// Id: RoomSettings · Version: 3 · Channel: ReliableOrdered · Docs: docs/protocol.md#roomsettings
    /// </remarks>
    public sealed class RoomSettingsPacket : IXcPacket
    {
        /// <summary>Upper bound of the encoded payload in bytes (checked by tests).</summary>
        public const int MaxPayloadSizeBytes = RoomSettings.SizeBytes + RoomSettings.ExtrasSizeBytes + RoomSettings.Extras2SizeBytes;

        /// <inheritdoc />
        public PacketId Id => PacketId.RoomSettings;

        /// <inheritdoc />
        public byte Version => 3;

        /// <inheritdoc />
        public DeliveryChannel Channel => DeliveryChannel.ReliableOrdered;

        /// <summary>New settings.</summary>
        public RoomSettings Settings { get; set; } = new RoomSettings();

        /// <inheritdoc />
        public void Write(XcWriter writer)
        {
            Settings.Write(writer);
            Settings.WriteExtras(writer);   // v2
            Settings.WriteExtras2(writer);  // v3
        }

        /// <inheritdoc />
        public void Read(XcReader reader, byte version)
        {
            Settings = RoomSettings.Read(reader);
            if (version >= 2)
            {
                Settings.ReadExtras(reader);
            }

            if (version >= 3)
            {
                Settings.ReadExtras2(reader);
            }
        }
    }
}
