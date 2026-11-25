#nullable enable
using System.Collections.Generic;
using XC.Protocol.Models;

namespace XC.Server.Configuration
{
    /// <summary>One song of the server's Quick Play pool (<see cref="XcServerOptions.SongPool"/>).</summary>
    public sealed class PoolSong
    {
        /// <summary>Level id, e.g. "custom_level_&lt;hash&gt;" (clients download it from BeatSaver).</summary>
        public string LevelId { get; set; } = string.Empty;

        /// <summary>Shown in the lobby.</summary>
        public string SongName { get; set; } = string.Empty;

        /// <summary>Shown in the lobby.</summary>
        public string SongAuthor { get; set; } = string.Empty;

        /// <summary>Shown in the lobby.</summary>
        public string Mapper { get; set; } = string.Empty;

        /// <summary>Difficulties of the Standard characteristic the map has.</summary>
        public List<Difficulty> Difficulties { get; set; } = new List<Difficulty>();
    }
}
