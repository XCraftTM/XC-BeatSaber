#nullable enable
using System.Collections.Generic;
using XC.Protocol.Serialization;

namespace XC.Protocol.Models
{
    /// <summary>
    /// The level chosen by the host plus display metadata, forced modifiers, and required mod capabilities.
    /// </summary>
    /// <remarks>
    /// Display fields and required capabilities exist so players who do not have the map yet can still
    /// see what was picked and immediately check whether they have the required mods (Vivify, Chroma,
    /// Noodle Extensions, Mapping Extensions, etc.) before downloading.
    /// </remarks>
    public sealed class LevelSelection
    {
        /// <summary>Maximum length of each display text.</summary>
        public const int MaxDisplayTextLength = 96;

        /// <summary>Maximum number of SongCore required capabilities attached to a level selection.</summary>
        public const int MaxRequiredCapabilities = 16;

        /// <summary>Maximum length of one capability name in characters.</summary>
        public const int MaxCapabilityLength = 64;

        /// <summary>Encoded size upper bound in bytes for the v1 fields.</summary>
        public const int MaxSizeBytes = LevelRef.MaxSizeBytes + 3 * (2 + MaxDisplayTextLength * 3) + 4 + 1;

        /// <summary>Encoded size upper bound in bytes for the v2 required-capabilities extension.</summary>
        public const int MaxRequiredCapabilitiesBytes = 2 + MaxRequiredCapabilities * (2 + MaxCapabilityLength * 3);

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

        /// <summary>SongCore mod capabilities required to play this difficulty (e.g. Chroma, Noodle Extensions, Mapping Extensions, Vivify).</summary>
        public List<string> RequiredCapabilities { get; set; } = new List<string>();

        /// <summary>Writes the v1 fields of this model.</summary>
        public void Write(XcWriter writer)
        {
            Level.Write(writer);
            writer.WriteString(SongName, MaxDisplayTextLength);
            writer.WriteString(SongAuthor, MaxDisplayTextLength);
            writer.WriteString(Mapper, MaxDisplayTextLength);
            writer.WriteUInt((uint)Modifiers);
            writer.WriteByte((byte)SongSpeed);
        }

        /// <summary>Writes the v2 required-capabilities list.</summary>
        public void WriteRequirements(XcWriter writer)
        {
            int count = RequiredCapabilities.Count > MaxRequiredCapabilities ? MaxRequiredCapabilities : RequiredCapabilities.Count;
            writer.WriteCount(count, MaxRequiredCapabilities);
            for (int i = 0; i < count; i++)
            {
                writer.WriteString(RequiredCapabilities[i], MaxCapabilityLength);
            }
        }

        /// <summary>Reads the v1 fields written by <see cref="Write"/>.</summary>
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

        /// <summary>Reads the v2 required-capabilities list written by <see cref="WriteRequirements"/>.</summary>
        public void ReadRequirements(XcReader reader)
        {
            RequiredCapabilities.Clear();
            int count = reader.ReadCount(MaxRequiredCapabilities);
            for (int i = 0; i < count; i++)
            {
                string capability = reader.ReadString(MaxCapabilityLength);
                if (capability.Length > 0)
                {
                    RequiredCapabilities.Add(capability);
                }
            }
        }
    }
}
