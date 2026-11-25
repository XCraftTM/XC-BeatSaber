#nullable enable
using System.Collections.Generic;
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>A locally installed level (our type, version independent).</summary>
    internal sealed class InstalledLevel
    {
        public InstalledLevel(string levelId, string songName, string songAuthor, string mapper, IReadOnlyList<Difficulty> standardDifficulties)
        {
            LevelId = levelId;
            SongName = songName;
            SongAuthor = songAuthor;
            Mapper = mapper;
            StandardDifficulties = standardDifficulties;
        }

        public string LevelId { get; }

        public string SongName { get; }

        public string SongAuthor { get; }

        public string Mapper { get; }

        /// <summary>Difficulties available for the "Standard" characteristic.</summary>
        public IReadOnlyList<Difficulty> StandardDifficulties { get; }
    }
}
