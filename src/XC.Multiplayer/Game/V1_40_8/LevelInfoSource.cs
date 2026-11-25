#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using XC.Multiplayer.Game.Abstractions;
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>Level data from BeatmapLevel/BeatmapBasicData (no beatmap loading).</summary>
    /// <remarks>
    /// Uses BeatmapLevel.GetDifficultyBeatmapData(characteristic, difficulty), GetDifficulties(characteristic),
    /// previewMediaData.GetCoverSpriteAsync(); see docs/game-hooks.md#h4-level-daten. Verified: 1.40.8.
    /// Custom levels have no object counts here; <see cref="LevelCountsSource"/> reads them.
    /// </remarks>
    internal sealed class LevelInfoSource : ILevelInfoSource
    {
        private readonly LevelCatalog _catalog;
        private readonly BeatmapCharacteristicCollection _characteristics;

        public LevelInfoSource(LevelCatalog catalog, BeatmapCharacteristicCollection characteristics)
        {
            _catalog = catalog;
            _characteristics = characteristics;
        }

        public LevelDetails? Get(LevelRef level)
        {
            BeatmapLevel? found = _catalog.Find(level.LevelId);
            BeatmapCharacteristicSO? characteristic = _characteristics.GetBeatmapCharacteristicBySerializedName(level.Characteristic);
            if (found == null || characteristic == null)
            {
                return null;
            }

            var details = new LevelDetails
            {
                SongName = found.songName,
                SongSubName = found.songSubName,
                Author = found.songAuthorName,
                Mappers = string.Join(", ", found.allMappers),
                DurationSec = found.songDuration,
                Bpm = found.beatsPerMinute,
                CharacteristicIcon = characteristic.icon,
            };
            BeatmapBasicData? data = found.GetDifficultyBeatmapData(characteristic, (BeatmapDifficulty)(int)level.Difficulty);
            if (data != null)
            {
                details.Notes = data.notesCount;
                details.Walls = data.obstaclesCount;
                details.Bombs = data.bombsCount;
                // OST levels store 0: the game then uses its default NJS of the difficulty.
                details.Njs = data.noteJumpMovementSpeed > 0f
                    ? data.noteJumpMovementSpeed
                    : ((BeatmapDifficulty)(int)level.Difficulty).DefaultNoteJumpMovementSpeed();
                details.Offset = data.noteJumpStartBeatOffset;
                if (data.mappers.Length > 0)
                {
                    details.Mappers = string.Join(", ", data.mappers);
                }
            }

            return details;
        }

        public IReadOnlyList<Difficulty> Difficulties(string levelId, string characteristic)
        {
            BeatmapLevel? found = _catalog.Find(levelId);
            BeatmapCharacteristicSO? so = _characteristics.GetBeatmapCharacteristicBySerializedName(characteristic);
            return found == null || so == null
                ? new List<Difficulty>()
                : found.GetDifficulties(so).Select(d => (Difficulty)(int)d).OrderBy(d => d).ToList();
        }

        public async Task<Sprite?> GetCoverAsync(string levelId)
        {
            BeatmapLevel? found = _catalog.Find(levelId);
            return found == null ? null : await found.previewMediaData.GetCoverSpriteAsync();
        }
    }
}
