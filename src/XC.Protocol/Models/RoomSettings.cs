#nullable enable
using System;
using XC.Protocol.Serialization;

namespace XC.Protocol.Models
{
    /// <summary>Host-adjustable room settings. The server clamps every value.</summary>
    public sealed class RoomSettings
    {
        /// <summary>Smallest allowed results timeout in seconds.</summary>
        public const int MinResultsTimeoutSec = 0;

        /// <summary>Largest allowed results timeout in seconds.</summary>
        public const int MaxResultsTimeoutSec = 120;

        /// <summary>
        /// Default results timeout. BeatTogether uses 20 s; we use less because
        /// "quickly back to the lobby" (#2) is a core wish.
        /// </summary>
        public const int DefaultResultsTimeoutSec = 10;

        /// <summary>Smallest allowed player limit.</summary>
        public const int MinMaxPlayers = 2;

        /// <summary>Encoded size in bytes.</summary>
        public const int SizeBytes = 1 + 2 + 1;

        /// <summary>Maximum number of players in the room.</summary>
        public byte MaxPlayers { get; set; } = ProtocolInfo.MaxPlayersPerRoom;

        /// <summary>
        /// After the first participant finished, how long the server waits for the
        /// others before it ends the round anyway.
        /// </summary>
        public ushort ResultsTimeoutSec { get; set; } = DefaultResultsTimeoutSec;

        /// <summary>Whether leaderboard mods may submit scores of normal rounds (E4).</summary>
        public bool AllowScoreSubmission { get; set; }

        /// <summary>Returns a copy with every value forced into its allowed range.</summary>
        public RoomSettings Clamped(int serverMaxPlayers)
        {
            int maxPlayers = Math.Min(serverMaxPlayers, ProtocolInfo.MaxPlayersPerRoom);
            return new RoomSettings
            {
                MaxPlayers = (byte)Math.Max(MinMaxPlayers, Math.Min((int)MaxPlayers, maxPlayers)),
                ResultsTimeoutSec = (ushort)Math.Max(MinResultsTimeoutSec, Math.Min((int)ResultsTimeoutSec, MaxResultsTimeoutSec)),
                AllowScoreSubmission = AllowScoreSubmission,
            };
        }

        /// <summary>Writes this model.</summary>
        public void Write(XcWriter writer)
        {
            writer.WriteByte(MaxPlayers);
            writer.WriteUShort(ResultsTimeoutSec);
            writer.WriteBool(AllowScoreSubmission);
        }

        /// <summary>Reads a model written by <see cref="Write"/>.</summary>
        public static RoomSettings Read(XcReader reader)
        {
            return new RoomSettings
            {
                MaxPlayers = reader.ReadByte(),
                ResultsTimeoutSec = reader.ReadUShort(),
                AllowScoreSubmission = reader.ReadBool(),
            };
        }
    }
}
