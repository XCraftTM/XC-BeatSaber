#nullable enable
using XC.Protocol.Models;

namespace XC.Multiplayer.Session
{
    /// <summary>One entry of the public room list (GET /rooms).</summary>
    internal sealed class PublicRoom
    {
        public PublicRoom(string code, string name, bool isQuickPlay, int playerCount, int maxPlayers, string phase, string? songName, DifficultyMask difficulties)
        {
            Code = code;
            Name = name;
            IsQuickPlay = isQuickPlay;
            PlayerCount = playerCount;
            MaxPlayers = maxPlayers;
            Phase = phase;
            SongName = songName;
            Difficulties = difficulties;
        }

        public string Code { get; }

        public string Name { get; }

        public bool IsQuickPlay { get; }

        public int PlayerCount { get; }

        public int MaxPlayers { get; }

        /// <summary>Lobby, Loading or Playing.</summary>
        public string Phase { get; }

        public string? SongName { get; }

        public DifficultyMask Difficulties { get; }
    }
}
