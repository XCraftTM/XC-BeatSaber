#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Models
{
    /// <summary>
    /// A player's own difficulty and modifiers for the room's level (only used when the room
    /// allows it: <see cref="RoomSettings.PerPlayerDifficulty"/>, <see cref="RoomSettings.PerPlayerModifiers"/>).
    /// Song speed always stays the room's (it would break the sync).
    /// </summary>
    public sealed class PlayerOptions
    {
        /// <summary>Encoded size in bytes.</summary>
        public const int SizeBytes = 1 + 1 + 1 + 4;

        /// <summary>True if <see cref="Difficulty"/> is set.</summary>
        public bool HasDifficulty { get; set; }

        /// <summary>Own difficulty.</summary>
        public Difficulty Difficulty { get; set; }

        /// <summary>True if <see cref="Modifiers"/> is set.</summary>
        public bool HasModifiers { get; set; }

        /// <summary>Own modifiers (without song speed).</summary>
        public ModifierFlags Modifiers { get; set; }

        /// <summary>True if nothing is set (the room's choice applies).</summary>
        public bool IsEmpty => !HasDifficulty && !HasModifiers;

        /// <summary>Writes this model.</summary>
        public void Write(XcWriter writer)
        {
            writer.WriteBool(HasDifficulty);
            writer.WriteByte((byte)Difficulty);
            writer.WriteBool(HasModifiers);
            writer.WriteUInt((uint)Modifiers);
        }

        /// <summary>Reads a model written by <see cref="Write"/>.</summary>
        public static PlayerOptions Read(XcReader reader) => new PlayerOptions
        {
            HasDifficulty = reader.ReadBool(),
            Difficulty = reader.ReadEnum<Difficulty>(),
            HasModifiers = reader.ReadBool(),
            Modifiers = (ModifierFlags)reader.ReadUInt(),
        };
    }
}
