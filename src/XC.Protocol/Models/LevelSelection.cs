#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Models
{
    /// <summary>
    /// The level chosen by the host plus display metadata and forced modifiers.
    /// </summary>
    /// <remarks>
    /// Display fields exist so players who do not have the map yet can still see
    /// what was picked while it downloads.
    /// </remarks>
    public sealed class LevelSelection
    {
        /// <summary>Maximum length of each display text.</summary>
        public const int MaxDisplayTextLength = 96;

        /// <summary>Encoded size upper bound in bytes.</summary>
        public const int MaxSizeBytes = LevelRef.MaxSizeBytes + 3 * (2 + MaxDisplayTextLength * 3) + 4 + 1;

        /// <summary>The beatmap.</summary>
        public LevelRef Level { get; set; } = new LevelRef();

        /// <summary>Song name for display.</summary>
        public string SongName { get; set; } = string.Empty;

        /// <summary>Song author for display.</summary>
        public string SongAuthor { get; set; } = string.Empty;

        /// <summary>Mapper name for display.</summary>
        public string Mapper { get; set; } = string.Empty;

        /// <summary>On/off modifiers forced for everybody.</summary>
        public ModifierFlags Modifiers { get; set; }

        /// <summary>Forced song speed.</summary>
        public SongSpeed SongSpeed { get; set; }

        /// <summary>Writes this model.</summary>
        public void Write(XcWriter writer)
        {
            Level.Write(writer);
            writer.WriteString(SongName, MaxDisplayTextLength);
            writer.WriteString(SongAuthor, MaxDisplayTextLength);
            writer.WriteString(Mapper, MaxDisplayTextLength);
            writer.WriteUInt((uint)Modifiers);
            writer.WriteByte((byte)SongSpeed);
        }

        /// <summary>Reads a model written by <see cref="Write"/>.</summary>
        public static LevelSelection Read(XcReader reader)
        {
            return new LevelSelection
            {
                Level = LevelRef.Read(reader),
                SongName = reader.ReadString(MaxDisplayTextLength),
                SongAuthor = reader.ReadString(MaxDisplayTextLength),
                Mapper = reader.ReadString(MaxDisplayTextLength),
                // Unknown bits are kept: a newer client may know more modifiers.
                Modifiers = (ModifierFlags)reader.ReadUInt(),
                SongSpeed = reader.ReadEnum<SongSpeed>(),
            };
        }
    }
}
