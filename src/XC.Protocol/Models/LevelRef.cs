#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Models
{
    /// <summary>
    /// Identifies one playable beatmap: level + characteristic + difficulty.
    /// </summary>
    /// <remarks>
    /// <see cref="LevelId"/> uses the game's level id format, e.g.
    /// "custom_level_&lt;SHA1 HASH&gt;" for custom maps (SongCore convention) or the
    /// official id for OST/DLC levels. The client adapter resolves it to the game type.
    /// </remarks>
    public sealed class LevelRef
    {
        /// <summary>Maximum length of <see cref="LevelId"/>.</summary>
        public const int MaxLevelIdLength = 128;

        /// <summary>Maximum length of <see cref="Characteristic"/>.</summary>
        public const int MaxCharacteristicLength = 32;

        /// <summary>Encoded size upper bound in bytes.</summary>
        public const int MaxSizeBytes = 2 + MaxLevelIdLength * 3 + 2 + MaxCharacteristicLength * 3 + 1;

        /// <summary>Prefix SongCore uses for custom levels.</summary>
        public const string CustomLevelPrefix = "custom_level_";

        /// <summary>Expected SHA-1 hex length of a SongCore custom level hash.</summary>
        public const int CustomHashLength = 40;

        /// <summary>Game level id.</summary>
        public string LevelId { get; set; } = string.Empty;

        /// <summary>Characteristic serialized name, e.g. "Standard", "OneSaber", "Lawless".</summary>
        public string Characteristic { get; set; } = "Standard";

        /// <summary>Difficulty.</summary>
        public Difficulty Difficulty { get; set; }

        /// <summary>
        /// The beatmap hash for custom levels (40 upper-case hex chars), or null for official
        /// or malformed level ids. Used to download missing maps from BeatSaver or map sharing.
        /// </summary>
        public string? CustomLevelHash
        {
            get
            {
                if (!LevelId.StartsWith(CustomLevelPrefix, System.StringComparison.Ordinal))
                {
                    return null;
                }

                string hash = LevelId.Substring(CustomLevelPrefix.Length);
                return IsValidCustomHash(hash) ? hash.ToUpperInvariant() : null;
            }
        }

        /// <summary>True if <paramref name="hash"/> is a valid 40-character hexadecimal SHA-1 hash.</summary>
        public static bool IsValidCustomHash(string? hash)
        {
            if (hash == null || hash.Length != CustomHashLength)
            {
                return false;
            }

            for (int i = 0; i < hash.Length; i++)
            {
                char c = hash[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Writes this model.</summary>
        public void Write(XcWriter writer)
        {
            writer.WriteString(LevelId, MaxLevelIdLength);
            writer.WriteString(Characteristic, MaxCharacteristicLength);
            writer.WriteByte((byte)Difficulty);
        }

        /// <summary>Reads a model written by <see cref="Write"/>.</summary>
        public static LevelRef Read(XcReader reader)
        {
            return new LevelRef
            {
                LevelId = reader.ReadString(MaxLevelIdLength),
                Characteristic = reader.ReadString(MaxCharacteristicLength),
                Difficulty = reader.ReadEnum<Difficulty>(),
            };
        }
    }
}
