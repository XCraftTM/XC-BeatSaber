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

        /// <summary>Encoded size of the fields added later (<see cref="WriteExtras"/>) in bytes.</summary>
        public const int ExtrasSizeBytes = 1 + 1;

        /// <summary>Encoded size of the second group of later fields (<see cref="WriteExtras2"/>).</summary>
        public const int Extras2SizeBytes = 1 + 1 + 1 + 1 + 1;

        /// <summary>Default lobby countdown before a round, seconds.</summary>
        public const int DefaultCountdownSec = 5;

        /// <summary>Longest lobby countdown, seconds.</summary>
        public const int MaxCountdownSec = 30;

        /// <summary>Maximum number of players in the room.</summary>
        public byte MaxPlayers { get; set; } = ProtocolInfo.MaxPlayersPerRoom;

        /// <summary>
        /// After the first participant finished, how long the server waits for the
        /// others before it ends the round anyway.
        /// </summary>
        public ushort ResultsTimeoutSec { get; set; } = DefaultResultsTimeoutSec;

        /// <summary>Whether leaderboard mods may submit scores of normal rounds (E4).</summary>
        public bool AllowScoreSubmission { get; set; }

        /// <summary>Later field: listed in the public room browser.</summary>
        public bool IsPublic { get; set; }

        /// <summary>Later field: how the other players are placed during a level.</summary>
        public PlayerLayout Layout { get; set; } = PlayerLayout.Lanes;

        /// <summary>Later field (2): lobby countdown before the round, seconds (0–30).</summary>
        public byte CountdownSec { get; set; } = DefaultCountdownSec;

        /// <summary>Later field (2): go straight back to the lobby instead of showing the results screen.</summary>
        public bool SkipResults { get; set; }

        /// <summary>Later field (2): who chooses the level.</summary>
        public SongPickMode SongSelection { get; set; } = SongPickMode.HostPicks;

        /// <summary>Later field (2): every player may play another difficulty of the level.</summary>
        public bool PerPlayerDifficulty { get; set; }

        /// <summary>Later field (2): every player may use own modifiers (never song speed, it would break the sync).</summary>
        public bool PerPlayerModifiers { get; set; }

        /// <summary>Returns a copy with every value forced into its allowed range.</summary>
        public RoomSettings Clamped(int serverMaxPlayers)
        {
            int maxPlayers = Math.Min(serverMaxPlayers, ProtocolInfo.MaxPlayersPerRoom);
            return new RoomSettings
            {
                MaxPlayers = (byte)Math.Max(MinMaxPlayers, Math.Min((int)MaxPlayers, maxPlayers)),
                ResultsTimeoutSec = (ushort)Math.Max(MinResultsTimeoutSec, Math.Min((int)ResultsTimeoutSec, MaxResultsTimeoutSec)),
                AllowScoreSubmission = AllowScoreSubmission,
                IsPublic = IsPublic,
                Layout = Enum.IsDefined(typeof(PlayerLayout), Layout) ? Layout : PlayerLayout.Lanes,
                CountdownSec = (byte)Math.Min((int)CountdownSec, MaxCountdownSec),
                SkipResults = SkipResults,
                SongSelection = Enum.IsDefined(typeof(SongPickMode), SongSelection) ? SongSelection : SongPickMode.HostPicks,
                PerPlayerDifficulty = PerPlayerDifficulty,
                PerPlayerModifiers = PerPlayerModifiers,
            };
        }

        /// <summary>Returns a field-by-field copy.</summary>
        public RoomSettings Copy() => new RoomSettings
        {
            MaxPlayers = MaxPlayers,
            ResultsTimeoutSec = ResultsTimeoutSec,
            AllowScoreSubmission = AllowScoreSubmission,
            IsPublic = IsPublic,
            Layout = Layout,
            CountdownSec = CountdownSec,
            SkipResults = SkipResults,
            SongSelection = SongSelection,
            PerPlayerDifficulty = PerPlayerDifficulty,
            PerPlayerModifiers = PerPlayerModifiers,
        };

        /// <summary>
        /// Writes the fields added after v1. The packets that carry settings append them
        /// at their end (their own version tells the reader whether they are present).
        /// </summary>
        public void WriteExtras(XcWriter writer)
        {
            writer.WriteBool(IsPublic);
            writer.WriteByte((byte)Layout);
        }

        /// <summary>Writes the second group of later fields (packets append it after <see cref="WriteExtras"/> data).</summary>
        public void WriteExtras2(XcWriter writer)
        {
            writer.WriteByte(CountdownSec);
            writer.WriteBool(SkipResults);
            writer.WriteByte((byte)SongSelection);
            writer.WriteBool(PerPlayerDifficulty);
            writer.WriteBool(PerPlayerModifiers);
        }

        /// <summary>Reads what <see cref="WriteExtras2"/> wrote.</summary>
        public void ReadExtras2(XcReader reader)
        {
            CountdownSec = reader.ReadByte();
            SkipResults = reader.ReadBool();
            SongSelection = reader.ReadEnum<SongPickMode>();
            PerPlayerDifficulty = reader.ReadBool();
            PerPlayerModifiers = reader.ReadBool();
        }

        /// <summary>Reads what <see cref="WriteExtras"/> wrote.</summary>
        public void ReadExtras(XcReader reader)
        {
            IsPublic = reader.ReadBool();
            Layout = reader.ReadEnum<PlayerLayout>();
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
