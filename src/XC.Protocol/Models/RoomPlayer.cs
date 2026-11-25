#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Models
{
    /// <summary>A player inside a room: identity plus lobby state.</summary>
    public sealed class RoomPlayer
    {
        /// <summary>Encoded size upper bound in bytes.</summary>
        public const int MaxSizeBytes = PlayerInfo.MaxSizeBytes + 2;

        /// <summary>Who the player is.</summary>
        public PlayerInfo Info { get; set; } = new PlayerInfo();

        /// <summary>Whether the player pressed "Ready".</summary>
        public bool IsReady { get; set; }

        /// <summary>Whether the selected level is available on the player's PC.</summary>
        public MapAvailability MapAvailability { get; set; }

        /// <summary>Writes this model.</summary>
        public void Write(XcWriter writer)
        {
            Info.Write(writer);
            writer.WriteBool(IsReady);
            writer.WriteByte((byte)MapAvailability);
        }

        /// <summary>Reads a model written by <see cref="Write"/>.</summary>
        public static RoomPlayer Read(XcReader reader)
        {
            return new RoomPlayer
            {
                Info = PlayerInfo.Read(reader),
                IsReady = reader.ReadBool(),
                MapAvailability = reader.ReadEnum<MapAvailability>(),
            };
        }
    }
}
