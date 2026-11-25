#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Models
{
    /// <summary>What happened to one note of the map (live replay for spectators, lanes, later replays).</summary>
    public enum NoteResult : byte
    {
        /// <summary>Cut correctly.</summary>
        GoodCut = 0,

        /// <summary>Cut, but wrong colour/direction or too slow.</summary>
        BadCut = 1,

        /// <summary>Not cut.</summary>
        Miss = 2,

        /// <summary>A bomb was hit.</summary>
        BombHit = 3,
    }

    /// <summary>
    /// One note event. The note is identified by its map time and grid position, which every
    /// client has, because all play the same map locally.
    /// </summary>
    public sealed class NoteEvent
    {
        /// <summary>Encoded size in bytes.</summary>
        public const int SizeBytes = 4 + 1 + 1 + 1 + 1 + 2;

        /// <summary>The note's time in the map (seconds, as in the game's NoteData.time).</summary>
        public float NoteTimeSec { get; set; }

        /// <summary>Column 0–3 (Mapping Extensions values outside are clamped to a byte).</summary>
        public byte LineIndex { get; set; }

        /// <summary>Row 0–2.</summary>
        public byte LineLayer { get; set; }

        /// <summary>0 = left/red, 1 = right/blue, 255 = bomb.</summary>
        public byte Color { get; set; }

        /// <summary>What happened.</summary>
        public NoteResult Result { get; set; }

        /// <summary>Points for this note (0–115), 0 for misses.</summary>
        public ushort Score { get; set; }

        /// <summary>Writes this model.</summary>
        public void Write(XcWriter writer)
        {
            writer.WriteFloat(NoteTimeSec);
            writer.WriteByte(LineIndex);
            writer.WriteByte(LineLayer);
            writer.WriteByte(Color);
            writer.WriteByte((byte)Result);
            writer.WriteUShort(Score);
        }

        /// <summary>Reads a model written by <see cref="Write"/>.</summary>
        public static NoteEvent Read(XcReader reader) => new NoteEvent
        {
            NoteTimeSec = reader.ReadFloat(),
            LineIndex = reader.ReadByte(),
            LineLayer = reader.ReadByte(),
            Color = reader.ReadByte(),
            Result = reader.ReadEnum<NoteResult>(),
            Score = reader.ReadUShort(),
        };
    }
}
