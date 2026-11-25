#nullable enable
namespace XC.Server.Hub
{
    /// <summary>Public, non-sensitive room information (no user ids).</summary>
    public sealed class RoomSummary
    {
        /// <summary>Creates the summary.</summary>
        public RoomSummary(string code, int playerCount, int maxPlayers, string phase, string? songName)
        {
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

        /// <summary>Selected song name, if any.</summary>
        public string? SongName { get; }
    }
}
