#nullable enable
using System;
using SiraUtil.Logging;
using XC.Multiplayer.Game.Abstractions;
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>
    /// Starts a solo level with MenuTransitionsHelper.StartStandardLevel, exactly like
    /// the game's own level selection does.
    /// </summary>
    /// <remarks>Verified: 1.40.8 (docs/game-hooks.md H2/H3).</remarks>
    internal sealed class LevelLauncher : ILevelLauncher
    {
        private const string GameMode = "Solo";
        private const string BackButtonText = "Menu";

        private readonly MenuTransitionsHelper _transitions;
        private readonly LevelCatalog _catalog;
        private readonly BeatmapCharacteristicCollection _characteristics;
        private readonly PlayerDataModel _playerDataModel;
        private readonly EnvironmentsListModel _environments;
        private readonly SiraLog _log;

        public LevelLauncher(MenuTransitionsHelper transitions, LevelCatalog catalog, BeatmapCharacteristicCollection characteristics,
            PlayerDataModel playerDataModel, EnvironmentsListModel environments, SiraLog log)
        {
            _transitions = transitions;
            _catalog = catalog;
            _characteristics = characteristics;
            _playerDataModel = playerDataModel;
            _environments = environments;
            _log = log;
        }

        public bool Start(LevelSelection selection, float startTimeSec, Action<LevelOutcome> finished)
        {
            BeatmapLevel? level = _catalog.Find(selection.Level.LevelId);
            BeatmapCharacteristicSO? characteristic = _characteristics.GetBeatmapCharacteristicBySerializedName(selection.Level.Characteristic);
            if (level == null || characteristic == null || !_catalog.HasDifficulty(selection.Level))
            {
                _log.Warn($"Level {selection.Level.LevelId} ({selection.Level.Difficulty}) is not installed.");
                return false;
            }

            var difficulty = (BeatmapDifficulty)(int)selection.Level.Difficulty;
            var key = new BeatmapKey(level.levelID, characteristic, difficulty);
            PlayerData playerData = _playerDataModel.playerData;
            _transitions.StartStandardLevel(
                GameMode, key, level,
                playerData.overrideEnvironmentSettings,
                playerData.colorSchemesSettings.GetOverrideColorScheme(),
                playerData.colorSchemesSettings.ShouldOverrideLightshowColors(),
                level.GetColorScheme(characteristic, difficulty),
                ModifierMapper.ToGame(selection.Modifiers, selection.SongSpeed),
                playerData.playerSpecificSettings,
                // Joining mid-song uses the practice start; speed comes from the room modifiers.
                startTimeSec > 0f ? new PracticeSettings(startTimeSec, 1f) : null,
                _environments,
                BackButtonText,
                false,
                false,
                null,
                null,
                (_, results) => finished(ToOutcome(results)),
                null,
                null);
            return true;
        }

        private static LevelOutcome ToOutcome(LevelCompletionResults results)
        {
            LevelEndReason reason = results.levelEndStateType switch
            {
                LevelCompletionResults.LevelEndStateType.Cleared => LevelEndReason.Cleared,
                LevelCompletionResults.LevelEndStateType.Failed => LevelEndReason.Failed,
                _ => LevelEndReason.Quit,
            };
            return new LevelOutcome(reason, Math.Max(0, results.modifiedScore), results.missedCount + results.badCutsCount, results.maxCombo);
        }
    }
}
