#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Models
{
    /// <summary>Live score state of one player during a round.</summary>
    public sealed class ScoreSnapshot
    {
        /// <summary>Accuracy is sent in basis points: 10000 = 100.00 %.</summary>
        public const int MaxAccuracyBasisPoints = 10000;

        /// <summary>Encoded size in bytes.</summary>
        public const int SizeBytes = 4 + 2 + 4 + 4 + 4 + 1;

        /// <summary>Score including modifier multipliers.</summary>
        public int Score { get; set; }

        /// <summary>Accuracy in basis points (0..10000).</summary>
        public ushort AccuracyBasisPoints { get; set; }

        /// <summary>Current combo.</summary>
        public int Combo { get; set; }

        /// <summary>Misses + bad cuts so far.</summary>
        public int Misses { get; set; }

        /// <summary>Song position this snapshot belongs to, in milliseconds.</summary>
        public int SongTimeMs { get; set; }

        /// <summary>Energy 0..100 (percent); lets others see who is close to failing.</summary>
        public byte EnergyPercent { get; set; }

        /// <summary>True if every value is in its allowed range (server-side validation).</summary>
        public bool IsValid() =>
            Score >= 0 && Combo >= 0 && Misses >= 0 && SongTimeMs >= 0
            && AccuracyBasisPoints <= MaxAccuracyBasisPoints && EnergyPercent <= 100;

        /// <summary>Writes this model.</summary>
        public void Write(XcWriter writer)
        {
            writer.WriteInt(Score);
            writer.WriteUShort(AccuracyBasisPoints);
            writer.WriteInt(Combo);
            writer.WriteInt(Misses);
            writer.WriteInt(SongTimeMs);
            writer.WriteByte(EnergyPercent);
        }

        /// <summary>Reads a model written by <see cref="Write"/>.</summary>
        public static ScoreSnapshot Read(XcReader reader)
        {
            return new ScoreSnapshot
            {
                Score = reader.ReadInt(),
                AccuracyBasisPoints = reader.ReadUShort(),
                Combo = reader.ReadInt(),
                Misses = reader.ReadInt(),
                SongTimeMs = reader.ReadInt(),
                EnergyPercent = reader.ReadByte(),
            };
        }
    }
}
