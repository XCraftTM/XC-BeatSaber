#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Models
{
    /// <summary>Identity of a connected player as seen by everybody in a room.</summary>
    public sealed class PlayerInfo
    {
        /// <summary>Encoded size upper bound in bytes (used by size tests).</summary>
        public const int MaxSizeBytes = 4 + 2 + ProtocolInfo.MaxUserIdLength * 3 + 2 + ProtocolInfo.MaxPlayerNameLength * 3 + 1;

        /// <summary>Server-assigned id of the connection. Unique while the server runs.</summary>
        public int PlayerId { get; set; }

        /// <summary>Platform user id as reported by the client (not verified in the MVP, see E7).</summary>
        public string UserId { get; set; } = string.Empty;

        /// <summary>Display name.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Platform of <see cref="UserId"/>.</summary>
        public Platform Platform { get; set; }

        /// <summary>Writes this model.</summary>
        public void Write(XcWriter writer)
        {
            writer.WriteInt(PlayerId);
            writer.WriteString(UserId, ProtocolInfo.MaxUserIdLength);
            writer.WriteString(Name, ProtocolInfo.MaxPlayerNameLength);
            writer.WriteByte((byte)Platform);
        }

        /// <summary>Reads a model written by <see cref="Write"/>.</summary>
        public static PlayerInfo Read(XcReader reader)
        {
            return new PlayerInfo
            {
                PlayerId = reader.ReadInt(),
                UserId = reader.ReadString(ProtocolInfo.MaxUserIdLength),
                Name = reader.ReadString(ProtocolInfo.MaxPlayerNameLength),
                Platform = reader.ReadEnum<Platform>(),
            };
        }
    }
}
