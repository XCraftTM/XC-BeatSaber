#nullable enable
namespace XC.Server.Hub
{
    /// <summary>Public, non-sensitive room information (no user ids).</summary>
    public sealed class RoomSummary
    {
        /// <summary>Creates the summary.</summary>
        public RoomSummary(string code, int playerCount, int maxPlayers, string phase, string? songName,
            string name = "", string kind = "Custom", int difficulties = 0)
        {
            Name = name;
            Kind = kind;
            Difficulties = difficulties;
            Code = code;
            PlayerCount = playerCount;
            MaxPlayers = maxPlayers;
            Phase = phase;
            SongName = songName;
        }

        /// <summary>Room code.</summary>
        public string Code { get; }

        /// <summary>Players currently inside.</summary>
        public int PlayerCount { get; }

        /// <summary>Player limit.</summary>
        public int MaxPlayers { get; }

        /// <summary>Room phase name (Lobby, Loading, Playing).</summary>
        public string Phase { get; }

        /// <summary>Display name ("Erik's room", "Quick Play").</summary>
        public string Name { get; }

        /// <summary>Room kind name (Custom, QuickPlay).</summary>
        public string Kind { get; }

        /// <summary>Allowed difficulties as bit mask (Easy = 1 … Expert+ = 16).</summary>
        public int Difficulties { get; }

        /// <summary>Selected song name, if any.</summary>
        public string? SongName { get; }
    }
}
