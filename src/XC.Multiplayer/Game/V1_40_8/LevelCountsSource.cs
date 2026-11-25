#nullable enable
using System.Threading;
using System.Threading.Tasks;
using XC.Multiplayer.Game.Abstractions;
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>Notes, walls and bombs of a difficulty, read from its beatmap file.</summary>
    /// <remarks>
    /// Same steps as the game's song browser (StandardLevelDetailView.CalculateAndSetContentAsync):
    /// BeatmapLevelsEntitlementModel.GetLevelDataVersionAsync → BeatmapLevelsModel.LoadBeatmapLevelDataAsync →
    /// BeatmapDataLoader.LoadBasicBeatmapDataAsync. Custom levels store no counts in their basic data
    /// (the lobby card showed 0 notes). Menu context only: the song browser gets these injected there.
    /// See docs/game-hooks.md#h4-level-daten. Verified: 1.40.8.
    /// </remarks>
    internal sealed class LevelCountsSource : ILevelCountsSource
    {
        private readonly LevelCatalog _catalog;
        private readonly BeatmapCharacteristicCollection _characteristics;
        private readonly BeatmapLevelsModel _levelsModel;
        private readonly BeatmapLevelsEntitlementModel _entitlements;
        private readonly BeatmapDataLoader _dataLoader;

        public LevelCountsSource(LevelCatalog catalog, BeatmapCharacteristicCollection characteristics,
            BeatmapLevelsModel levelsModel, BeatmapLevelsEntitlementModel entitlements, BeatmapDataLoader dataLoader)
        {
            _catalog = catalog;
            _characteristics = characteristics;
            _levelsModel = levelsModel;
            _entitlements = entitlements;
            _dataLoader = dataLoader;
        }

        public async Task<LevelCounts?> LoadAsync(LevelRef level)
        {
            BeatmapCharacteristicSO? characteristic = _characteristics.GetBeatmapCharacteristicBySerializedName(level.Characteristic);
            if (characteristic == null || _catalog.Find(level.LevelId) == null)
            {
                return null;
            }

            BeatmapLevelDataVersion version = await _entitlements.GetLevelDataVersionAsync(level.LevelId, CancellationToken.None);
            LoadBeatmapLevelDataResult result = await _levelsModel.LoadBeatmapLevelDataAsync(level.LevelId, version, CancellationToken.None);
            if (result.isError || result.beatmapLevelData == null)
            {
                return null;
            }

            var key = new BeatmapKey(level.LevelId, characteristic, (BeatmapDifficulty)(int)level.Difficulty);
            BeatmapDataBasicInfo? info = await _dataLoader.LoadBasicBeatmapDataAsync(result.beatmapLevelData, key);
            return info == null ? null : new LevelCounts { Notes = info.cuttableNotesCount, Walls = info.obstaclesCount, Bombs = info.bombsCount };
        }
    }
}
