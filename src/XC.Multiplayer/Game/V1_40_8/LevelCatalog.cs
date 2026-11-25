#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using XC.Multiplayer.Game.Abstractions;
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>
    /// Lists every loaded level pack (OST, extras, installed DLC, custom levels) plus
    /// SongCore's custom levels. "Loaded" packs only contain levels the game can play.
    /// </summary>
    /// <remarks>Verified: 1.40.8 (docs/game-hooks.md H4).</remarks>
    internal sealed class LevelCatalog : ILevelCatalog
    {
        private const string StandardCharacteristic = "Standard";

        private readonly BeatmapLevelsModel _levelsModel;

        public LevelCatalog(BeatmapLevelsModel levelsModel) => _levelsModel = levelsModel;

        public async Task<IReadOnlyList<InstalledLevel>> GetLevelsAsync()
        {
            var owned = new List<InstalledLevel>();
            foreach (BeatmapLevel level in AllLevels())
            {
                InstalledLevel info = ToInfo(level);
                if (info.StandardDifficulties.Count > 0 && await IsOwnedAsync(level.levelID))
                {
                    owned.Add(info);
                }
            }

            return owned.OrderBy(i => i.SongName, System.StringComparer.OrdinalIgnoreCase).ToList();
        }

        public async Task<bool> IsAvailableAsync(LevelRef level)
        {
            BeatmapLevel? found = Find(level.LevelId);
            bool hasDifficulty = found != null && found.GetBeatmapKeys().Any(k =>
                k.beatmapCharacteristic.serializedName == level.Characteristic && (int)k.difficulty == (int)level.Difficulty);
            return hasDifficulty && await IsOwnedAsync(level.LevelId);
        }

        /// <summary>Synchronous check without the ownership test (used right before starting).</summary>
        internal bool HasDifficulty(LevelRef level)
        {
            BeatmapLevel? found = Find(level.LevelId);
            return found != null && found.GetBeatmapKeys().Any(k =>
                k.beatmapCharacteristic.serializedName == level.Characteristic && (int)k.difficulty == (int)level.Difficulty);
        }

        private async Task<bool> IsOwnedAsync(string levelId)
        {
            // Custom levels are files on disk; there is nothing to own.
            if (levelId.StartsWith(LevelRef.CustomLevelPrefix, System.StringComparison.Ordinal))
            {
                return true;
            }

            // DLC levels are "loaded" (metadata) even when not owned; custom levels report Owned.
            EntitlementStatus status = await _levelsModel.entitlements.GetLevelEntitlementStatusAsync(levelId, CancellationToken.None);
            return status == EntitlementStatus.Owned;
        }

        private IEnumerable<BeatmapLevel> AllLevels()
        {
            // ostAndExtrasBeatmapLevelsRepository stays empty in 1.40.8 (seen in-game); GetAllPacks() is filled.
            IEnumerable<BeatmapLevel> ost = _levelsModel.GetAllPacks().SelectMany(p => p.AllBeatmapLevels());
            IEnumerable<BeatmapLevel> custom = SongCore.Loader.CustomLevels.Values;
            return ost.Concat(custom).GroupBy(l => l.levelID).Select(g => g.First());
        }

        /// <summary>Looks a level up in the game model, then in SongCore.</summary>
        internal BeatmapLevel? Find(string levelId) =>
            _levelsModel.GetBeatmapLevel(levelId) ?? SongCore.Loader.GetLevelById(levelId);

        private static InstalledLevel ToInfo(BeatmapLevel level)
        {
            List<Difficulty> difficulties = level.GetBeatmapKeys()
                .Where(k => k.beatmapCharacteristic.serializedName == StandardCharacteristic)
                .Select(k => (Difficulty)(int)k.difficulty)   // same order, see game-hooks H4
                .Distinct().OrderBy(d => d).ToList();
            string mapper = level.allMappers.Length > 0 ? string.Join(", ", level.allMappers) : string.Empty;
            return new InstalledLevel(level.levelID, level.songName, level.songAuthorName, mapper, difficulties);
        }
    }
}
