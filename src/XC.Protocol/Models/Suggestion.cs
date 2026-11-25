#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Models
{
    /// <summary>
    /// A player's suggestion for the host (vanilla-style): a level and/or modifiers.
    /// </summary>
    public sealed class Suggestion
    {
        /// <summary>Encoded size upper bound in bytes.</summary>
        public const int MaxSizeBytes = 1 + LevelSelection.MaxSizeBytes + 1 + 4 + 1;

        /// <summary>Suggested level (with display texts), or null.</summary>
        public LevelSelection? Level { get; set; }

        /// <summary>True if <see cref="Modifiers"/>/<see cref="SongSpeed"/> are a suggestion.</summary>
        public bool HasModifiers { get; set; }

        /// <summary>Suggested on/off modifiers.</summary>
        public ModifierFlags Modifiers { get; set; }

        /// <summary>Suggested song speed.</summary>
        public SongSpeed SongSpeed { get; set; }

        /// <summary>True if nothing is suggested.</summary>
        public bool IsEmpty => Level == null && !HasModifiers;

        /// <summary>Writes this model.</summary>
        public void Write(XcWriter writer)
        {
            writer.WriteBool(Level != null);
            Level?.Write(writer);
            writer.WriteBool(HasModifiers);
            writer.WriteUInt((uint)Modifiers);
            writer.WriteByte((byte)SongSpeed);
        }

        /// <summary>Reads a model written by <see cref="Write"/>.</summary>
        public static Suggestion Read(XcReader reader) => new Suggestion
        {
            Level = reader.ReadBool() ? LevelSelection.Read(reader) : null,
            HasModifiers = reader.ReadBool(),
            Modifiers = (ModifierFlags)reader.ReadUInt(),
            SongSpeed = reader.ReadEnum<SongSpeed>(),
        };
    }
}
