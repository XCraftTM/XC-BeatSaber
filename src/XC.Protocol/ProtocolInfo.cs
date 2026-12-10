#nullable enable
namespace XC.Protocol
{
    /// <summary>
    /// Protocol-wide constants shared by client and server.
    /// </summary>
    /// <remarks>
    /// Bump <see cref="ProtocolVersion"/> only for changes that older peers cannot
    /// understand at all (e.g. a changed frame layout). Adding fields to a packet
    /// is handled per packet via its own version byte and does NOT bump this value.
    /// </remarks>
    public static class ProtocolInfo
    {
        /// <summary>Version of the frame layout and handshake. Must match exactly.</summary>
        public const ushort ProtocolVersion = 1;

        /// <summary>Legacy connection key string (kept for documentation and reference).</summary>
        public const string ConnectionKey = "XC-Protocol";

        /// <summary>
        /// 32-bit ENet connect data magic ("XCP1"); filters out unrelated UDP traffic
        /// before a session is allocated. Shared across PC (C#), Quest (C++) and Server.
        /// </summary>
        public const uint EnetConnectionMagic = 0x58435031u;

        /// <summary>Number of ENet channels (maps 1:1 to <see cref="Packets.DeliveryChannel"/>).</summary>
        public const int ChannelCount = 4;

        /// <summary>
        /// Upper bound for one encoded packet (frame header included). Large enough for
        /// a worst-case ClientMods list (200 mod ids at their limit, 3-byte UTF-8).
        /// ENet fragments reliable packets above the MTU automatically.
        /// </summary>
        public const int MaxPacketSizeBytes = 32768;

        /// <summary>Maximum length of a BSIPA plugin id (room rules, mod lists).</summary>
        public const int MaxModIdLength = 48;

        /// <summary>Maximum number of mods forbidden by a room's rules.</summary>
        public const int MaxForbiddenMods = 32;

        /// <summary>Size of the frame header: ushort packet id + byte packet version.</summary>
        public const int FrameHeaderSizeBytes = 3;

        /// <summary>Maximum number of players a room may ever hold (server may use less).</summary>
        public const int MaxPlayersPerRoom = 10;

        /// <summary>Maximum length of a display name in characters.</summary>
        public const int MaxPlayerNameLength = 32;

        /// <summary>Maximum length of a platform user id in characters.</summary>
        public const int MaxUserIdLength = 64;

        /// <summary>Length of a room code (characters from <see cref="RoomCodeAlphabet"/>).</summary>
        public const int RoomCodeLength = 5;

        /// <summary>
        /// Characters used for room codes. Ambiguous characters (0/O, 1/I/L) are left out
        /// because codes are read aloud and typed on a VR keyboard.
        /// </summary>
        public const string RoomCodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

        /// <summary>Default UDP port of an XC server.</summary>
        public const int DefaultUdpPort = 7650;

        /// <summary>Default HTTP port of an XC server (behind the reverse proxy).</summary>
        public const int DefaultHttpPort = 5180;
    }
}
