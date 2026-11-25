#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Models
{
    /// <summary>Final result of one player in a round.</summary>
    public sealed class PlayerResult
    {
        /// <summary>Encoded size upper bound in bytes.</summary>
        public const int MaxSizeBytes = 4 + 2 + ProtocolInfo.MaxPlayerNameLength * 3 + 1 + 4 + 2 + 4 + 4;

        /// <summary>Player id. Set by the server, never taken from the client.</summary>
        public int PlayerId { get; set; }

        /// <summary>Name at the time of the round, so results stay readable after a disconnect.</summary>
        public string PlayerName { get; set; } = string.Empty;

        /// <summary>How the round ended for this player.</summary>
        public LevelEndReason EndReason { get; set; }

        /// <summary>Final score (with modifiers).</summary>
        public int Score { get; set; }

        /// <summary>Final accuracy in basis points (0..10000).</summary>
        public ushort AccuracyBasisPoints { get; set; }

        /// <summary>Misses + bad cuts.</summary>
        public int Misses { get; set; }

        /// <summary>Highest combo.</summary>
        public int MaxCombo { get; set; }

        /// <summary>True if every value is in its allowed range (server-side validation).</summary>
        public bool IsValid() =>
            Score >= 0 && Misses >= 0 && MaxCombo >= 0
            && AccuracyBasisPoints <= ScoreSnapshot.MaxAccuracyBasisPoints;

        /// <summary>Writes this model.</summary>
        public void Write(XcWriter writer)
        {
            writer.WriteInt(PlayerId);
            writer.WriteString(PlayerName, ProtocolInfo.MaxPlayerNameLength);
            writer.WriteByte((byte)EndReason);
            writer.WriteInt(Score);
            writer.WriteUShort(AccuracyBasisPoints);
            writer.WriteInt(Misses);
            writer.WriteInt(MaxCombo);
        }

        /// <summary>Reads a model written by <see cref="Write"/>.</summary>
        public static PlayerResult Read(XcReader reader)
        {
            return new PlayerResult
            {
                PlayerId = reader.ReadInt(),
                PlayerName = reader.ReadString(ProtocolInfo.MaxPlayerNameLength),
                EndReason = reader.ReadEnum<LevelEndReason>(),
                Score = reader.ReadInt(),
                AccuracyBasisPoints = reader.ReadUShort(),
                Misses = reader.ReadInt(),
                MaxCombo = reader.ReadInt(),
            };
        }
    }
}
