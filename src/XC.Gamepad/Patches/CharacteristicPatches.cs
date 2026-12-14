#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SongCore;
using XC.Gamepad.Characteristics;
using XC.Gamepad.Core;
using XC.Gamepad.Math;

namespace XC.Gamepad.Patches
{
    /// <summary>
    /// Injects <c>-XC_Gamepad</c> characteristics into custom songs while Gamepad mode is active,
    /// routes beatmap/lightshow file loading back to the base characteristic, and keeps SongCore
    /// difficulty metadata (custom labels, colors, requirements) intact.
    /// </summary>
    internal static class CharacteristicPatches
    {
        [HarmonyPatch(
            typeof(StandardLevelDetailView),
            nameof(StandardLevelDetailView.SetContent),
            new[]
            {
                typeof(BeatmapLevel),
                typeof(BeatmapDifficultyMask),
                typeof(HashSet<BeatmapCharacteristicSO>),
                typeof(BeatmapDifficulty),
                typeof(BeatmapCharacteristicSO),
                typeof(PlayerData),
            })]
        private static class StandardLevelDetailViewPatch
        {
            private static void Prefix(
                BeatmapLevel? level,
                ref BeatmapCharacteristicSO? defaultBeatmapCharacteristic)
            {
                GamepadRuntime? runtime = GamepadRuntime.Current;
                GamepadCharacteristicRegistry? registry = GamepadCharacteristicRegistry.Current;
                if (level == null || runtime == null || registry == null)
                {
                    return;
                }

                bool showGamepadChar = runtime.IsActive && runtime.Config.UseCustomCharacteristic;
                registry.SyncLevelCharacteristics(level, showGamepadChar);

                if (showGamepadChar && defaultBeatmapCharacteristic != null
                    && !GamepadMath.IsGamepadCharacteristicName(defaultBeatmapCharacteristic.serializedName))
                {
                    BeatmapCharacteristicSO? gpChar = registry.GetOrCreateGamepadCharacteristic(defaultBeatmapCharacteristic);
                    if (gpChar != null && level.GetCharacteristics().Contains(gpChar))
                    {
                        defaultBeatmapCharacteristic = gpChar;
                    }
                }
                else if (!showGamepadChar && defaultBeatmapCharacteristic != null
                    && registry.TryGetOriginalCharacteristic(defaultBeatmapCharacteristic, out BeatmapCharacteristicSO? original)
                    && original != null)
                {
                    defaultBeatmapCharacteristic = original;
                }
            }
        }

        [HarmonyPatch(
            typeof(BeatmapCharacteristicSegmentedControlController),
            nameof(BeatmapCharacteristicSegmentedControlController.SetData))]
        private static class CharacteristicSegmentedControlPatch
        {
            private static void Prefix(
                ref IEnumerable<BeatmapCharacteristicSO>? beatmapCharacteristics,
                ref BeatmapCharacteristicSO? selectedBeatmapCharacteristic,
                HashSet<BeatmapCharacteristicSO>? notAllowedCharacteristics)
            {
                if (beatmapCharacteristics == null)
                {
                    return;
                }

                List<BeatmapCharacteristicSO> all = beatmapCharacteristics.Where(c => c != null).ToList();
                if (all.Count == 0)
                {
                    return;
                }

                bool hasGamepadChars = all.Any(c =>
                    GamepadMath.IsGamepadCharacteristicName(c.serializedName)
                    && (notAllowedCharacteristics == null || !notAllowedCharacteristics.Contains(c)));
                if (!hasGamepadChars)
                {
                    // OST / DLC songs (no -XC_Gamepad variants) stay completely untouched.
                    return;
                }

                GamepadRuntime? runtime = GamepadRuntime.Current;
                bool showGamepadOnly = runtime != null && runtime.IsActive && runtime.Config.UseCustomCharacteristic;

                List<BeatmapCharacteristicSO> filtered = all
                    .Where(c => showGamepadOnly
                        ? GamepadMath.IsGamepadCharacteristicName(c.serializedName)
                        : !GamepadMath.IsGamepadCharacteristicName(c.serializedName))
                    .Where(c => notAllowedCharacteristics == null || !notAllowedCharacteristics.Contains(c))
                    .ToList();

                if (filtered.Count == 0)
                {
                    return;
                }

                beatmapCharacteristics = filtered;

                if (selectedBeatmapCharacteristic == null || !filtered.Contains(selectedBeatmapCharacteristic))
                {
                    GamepadCharacteristicRegistry? registry = GamepadCharacteristicRegistry.Current;
                    BeatmapCharacteristicSO? remapped = null;
                    if (selectedBeatmapCharacteristic != null && registry != null)
                    {
                        if (showGamepadOnly)
                        {
                            remapped = registry.GetOrCreateGamepadCharacteristic(selectedBeatmapCharacteristic);
                        }
                        else if (registry.TryGetOriginalCharacteristic(selectedBeatmapCharacteristic, out BeatmapCharacteristicSO? orig))
                        {
                            remapped = orig;
                        }
                    }

                    selectedBeatmapCharacteristic = (remapped != null && filtered.Contains(remapped))
                        ? remapped
                        : filtered[0];
                }
            }
        }

        [HarmonyPatch(typeof(FileSystemBeatmapLevelData), "GetDifficultyBeatmap")]
        private static class FileSystemBeatmapLevelDataPatch
        {
            private static void Prefix(
                ref BeatmapKey beatmapKey,
                Dictionary<(BeatmapCharacteristicSO beatmapCharacteristic, BeatmapDifficulty difficulty), FileDifficultyBeatmap>? ____difficultyBeatmaps)
            {
                if (beatmapKey.beatmapCharacteristic == null
                    || !GamepadMath.IsGamepadCharacteristicName(beatmapKey.beatmapCharacteristic.serializedName))
                {
                    return;
                }

                if (____difficultyBeatmaps != null
                    && ____difficultyBeatmaps.ContainsKey((beatmapKey.beatmapCharacteristic, beatmapKey.difficulty)))
                {
                    return;
                }

                GamepadCharacteristicRegistry? registry = GamepadCharacteristicRegistry.Current;
                if (registry != null
                    && registry.TryGetOriginalCharacteristic(beatmapKey.beatmapCharacteristic, out BeatmapCharacteristicSO? original)
                    && original != null)
                {
                    beatmapKey = new BeatmapKey(beatmapKey.levelId, original, beatmapKey.difficulty);
                    return;
                }

                if (____difficultyBeatmaps != null
                    && GamepadMath.TryStripGamepadSuffix(beatmapKey.beatmapCharacteristic.serializedName, out string baseName))
                {
                    BeatmapCharacteristicSO? matched = ____difficultyBeatmaps.Keys
                        .Select(k => k.beatmapCharacteristic)
                        .FirstOrDefault(c => c != null && string.Equals(c.serializedName, baseName, StringComparison.Ordinal));
                    if (matched != null)
                    {
                        beatmapKey = new BeatmapKey(beatmapKey.levelId, matched, beatmapKey.difficulty);
                    }
                }
            }
        }

        [HarmonyPatch(typeof(Collections), nameof(Collections.RetrieveDifficultyData), typeof(BeatmapLevel), typeof(BeatmapKey))]
        private static class SongCoreRetrieveDifficultyDataPatch
        {
            private static void Prefix(ref BeatmapKey beatmapKey) => RemapKeyToOriginal(ref beatmapKey);
        }

        [HarmonyPatch(typeof(Collections), nameof(Collections.GetCustomLevelSongDifficultyData), typeof(BeatmapKey))]
        private static class SongCoreGetCustomLevelSongDifficultyDataPatch
        {
            private static void Prefix(ref BeatmapKey beatmapKey) => RemapKeyToOriginal(ref beatmapKey);
        }

        private static void RemapKeyToOriginal(ref BeatmapKey beatmapKey)
        {
            if (beatmapKey.beatmapCharacteristic == null
                || !GamepadMath.IsGamepadCharacteristicName(beatmapKey.beatmapCharacteristic.serializedName))
            {
                return;
            }

            GamepadCharacteristicRegistry? registry = GamepadCharacteristicRegistry.Current;
            if (registry != null
                && registry.TryGetOriginalCharacteristic(beatmapKey.beatmapCharacteristic, out BeatmapCharacteristicSO? original)
                && original != null)
            {
                beatmapKey = new BeatmapKey(beatmapKey.levelId, original, beatmapKey.difficulty);
            }
        }
    }
}
