#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using IPALogger = IPA.Logging.Logger;

namespace XC.Gamepad.Patches
{
    /// <summary>
    /// Defensive startup patch for <see cref="PlayerData"/> on Beat Saber <c>1.40.8</c> (and <c>1.44.1</c>).
    /// Beat Saber 1.40.8's <see cref="PlayerData"/> constructor throws <see cref="ArgumentException"/>
    /// ("An item with the same key has already been added. Key: BeatmapKey") whenever two saved
    /// <see cref="PlayerLevelStatsData"/> entries resolve to the same <see cref="BeatmapKey"/> (for example,
    /// when a custom characteristic such as <c>Standard-XC_Gamepad</c> wasn't registered yet and SongCore
    /// mapped multiple saved entries to <c>MissingCharacteristic</c>). Beat Saber catches that exception in
    /// <c>PlayerDataFileModel.LoadFromJSONString</c>, discards the entire save file, and falls back to a
    /// brand-new default profile (triggering the "Would you like to play tutorial first?" prompt).
    ///
    /// Beat Games fixed this in Beat Saber 1.44.1 by deduplicating entries in <c>PlayerData..ctor</c>.
    /// This prefix brings the exact same protection to 1.40.8 and is installed early during BSIPA
    /// plugin init so it is active before <c>PCAppInit</c> / <c>MainSystemInit</c> loads <c>PlayerData.dat</c>.
    /// </summary>
    internal static class PlayerDataSafeLoadPatch
    {
        private static IPALogger? _logger;
        private static bool _applied;

        public static void TryApply(Harmony harmony, IPALogger logger)
        {
            if (_applied)
            {
                return;
            }

            _logger = logger;

            try
            {
                ConstructorInfo? targetCtor = typeof(PlayerData)
                    .GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                    .FirstOrDefault(ctor => ctor.GetParameters().Any(p =>
                        p.ParameterType == typeof(List<PlayerLevelStatsData>)
                        && string.Equals(p.Name, "levelsStatsData", StringComparison.Ordinal)));

                if (targetCtor == null)
                {
                    logger.Warn("XC.Gamepad: PlayerDataSafeLoadPatch could not locate PlayerData(levelsStatsData) constructor.");
                    return;
                }

                MethodInfo? prefix = AccessTools.Method(typeof(PlayerDataSafeLoadPatch), nameof(DeduplicateLevelsStatsPrefix));
                if (prefix == null)
                {
                    return;
                }

                harmony.Patch(targetCtor, prefix: new HarmonyMethod(prefix));
                _applied = true;
                logger.Debug("XC.Gamepad: PlayerDataSafeLoadPatch armed.");
            }
            catch (Exception ex)
            {
                logger.Warn($"XC.Gamepad: PlayerDataSafeLoadPatch skipped: {ex.Message}");
            }
        }

        private static void DeduplicateLevelsStatsPrefix(ref List<PlayerLevelStatsData>? levelsStatsData)
        {
            if (levelsStatsData == null || levelsStatsData.Count <= 1)
            {
                return;
            }

            var indexByKey = new Dictionary<BeatmapKey, int>(levelsStatsData.Count);
            List<PlayerLevelStatsData>? deduped = null;
            int duplicateCount = 0;

            for (int i = 0; i < levelsStatsData.Count; i++)
            {
                PlayerLevelStatsData? entry = levelsStatsData[i];
                if (entry == null)
                {
                    continue;
                }

                BeatmapKey key = entry.GetBeatmapKey();
                if (!indexByKey.TryGetValue(key, out int existingIndex))
                {
                    int targetIndex = deduped?.Count ?? i;
                    indexByKey[key] = targetIndex;
                    deduped?.Add(entry);
                    continue;
                }

                if (deduped == null)
                {
                    deduped = new List<PlayerLevelStatsData>(levelsStatsData.Count);
                    for (int j = 0; j < i; j++)
                    {
                        PlayerLevelStatsData? prior = levelsStatsData[j];
                        if (prior != null)
                        {
                            deduped.Add(prior);
                        }
                    }

                    // Re-index in case any null entries preceded index i.
                    indexByKey.Clear();
                    for (int j = 0; j < deduped.Count; j++)
                    {
                        indexByKey[deduped[j].GetBeatmapKey()] = j;
                    }

                    existingIndex = indexByKey[key];
                }

                deduped[existingIndex] = MergeStats(deduped[existingIndex], entry);
                duplicateCount++;
            }

            if (deduped != null)
            {
                levelsStatsData = deduped;
                _logger?.Warn(
                    $"XC.Gamepad: Merged {duplicateCount} duplicate BeatmapKey entry(ies) while loading PlayerData " +
                    $"({deduped.Count} unique entries preserved; prevented profile reset).");
            }
        }

        private static PlayerLevelStatsData MergeStats(PlayerLevelStatsData existing, PlayerLevelStatsData incoming)
        {
            return new PlayerLevelStatsData(
                existing.levelID,
                existing.difficulty,
                existing.beatmapCharacteristic,
                System.Math.Max(existing.highScore, incoming.highScore),
                System.Math.Max(existing.maxCombo, incoming.maxCombo),
                existing.fullCombo || incoming.fullCombo,
                (RankModel.Rank)System.Math.Max((int)existing.maxRank, (int)incoming.maxRank),
                existing.validScore || incoming.validScore,
                System.Math.Max(existing.playCount, incoming.playCount));
        }
    }
}
