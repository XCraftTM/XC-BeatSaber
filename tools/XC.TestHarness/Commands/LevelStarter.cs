#nullable enable
using System;
using Newtonsoft.Json.Linq;
using SiraUtil.Logging;
using Zenject;

namespace XC.TestHarness.Commands
{
    /// <summary>
    /// Starts a solo level directly via MenuTransitionsHelper (game-hooks H2), the same
    /// call the game's own level selection makes. Args: levelId, characteristic
    /// (default "Standard"), difficulty (Easy..ExpertPlus, default Normal),
    /// startTimeSec (practice start, optional), noFail (default true).
    /// </summary>
    internal sealed class LevelStarter
    {
        private readonly HarnessHost _host;
        private readonly SiraLog _log;

        public LevelStarter(HarnessHost host, SiraLog log)
        {
            _host = host;
            _log = log;
        }

        public JObject Start(HarnessCommand command)
        {
            if (!_host.Contexts.TryGetValue(HarnessHost.MenuContext, out DiContainer? menu))
            {
                throw new InvalidOperationException("Not in the main menu.");
            }

            string levelId = command.Text("levelId");
            BeatmapLevel level = menu.Resolve<BeatmapLevelsModel>().GetBeatmapLevel(levelId)
                ?? throw new InvalidOperationException($"Level '{levelId}' not found.");
            BeatmapCharacteristicSO characteristic = menu.Resolve<BeatmapCharacteristicCollection>()
                .GetBeatmapCharacteristicBySerializedName(command.Text("characteristic", "Standard"))
                ?? throw new InvalidOperationException("Unknown characteristic.");
            var difficulty = (BeatmapDifficulty)Enum.Parse(typeof(BeatmapDifficulty), command.Text("difficulty", "Normal"), true);
            var key = new BeatmapKey(levelId, characteristic, difficulty);

            PlayerData playerData = menu.Resolve<PlayerDataModel>().playerData;
            float? startTimeSec = command.Args.Value<float?>("startTimeSec");
            PracticeSettings? practice = startTimeSec == null ? null : new PracticeSettings(startTimeSec.Value, 1f);
            bool noFail = command.Args.Value<bool?>("noFail") ?? true;

            _host.LastLevelResult = null;
#if BS_1_44_1
            menu.Resolve<MenuTransitionsHelper>().StartStandardLevel(
                "Solo", key, level,
                playerData.overrideEnvironmentSettings,
                playerData.colorSchemesSettings.GetOverrideColorScheme(),
                playerData.colorSchemesSettings.ShouldOverrideLightshowColors(),
                new GameplayModifiers().CopyWith(noFailOn0Energy: noFail),
                playerData.playerSpecificSettings,
                practice,
                menu.Resolve<EnvironmentsListModel>(),
                new GameplayAdditionalInformation("Menu", false, false, PlaymodeOptions.Default, null),
                null,
                null,
                OnLevelFinished,
                null,
                null,
                null);
#else
            menu.Resolve<MenuTransitionsHelper>().StartStandardLevel(
                "Solo", key, level,
                playerData.overrideEnvironmentSettings,
                playerData.colorSchemesSettings.GetOverrideColorScheme(),
                playerData.colorSchemesSettings.ShouldOverrideLightshowColors(),
                level.GetColorScheme(characteristic, difficulty),
                new GameplayModifiers().CopyWith(noFailOn0Energy: noFail),
                playerData.playerSpecificSettings,
                practice,
                menu.Resolve<EnvironmentsListModel>(),
                "Menu",
                false,
                false,
                null,
                null,
                OnLevelFinished,
                null,
                null);
#endif
            return new JObject { ["starting"] = levelId, ["difficulty"] = difficulty.ToString() };
        }

        private void OnLevelFinished(StandardLevelScenesTransitionSetupDataSO setupData, LevelCompletionResults results)
        {
            _host.LastLevelResult = new JObject
            {
                ["endState"] = results.levelEndStateType.ToString(),
                ["endAction"] = results.levelEndAction.ToString(),
                ["modifiedScore"] = results.modifiedScore,
                ["maxCombo"] = results.maxCombo,
                ["missed"] = results.missedCount,
                ["endSongTime"] = results.endSongTime,
            };
            _log.Info($"Level finished: {_host.LastLevelResult.ToString(Newtonsoft.Json.Formatting.None)}");
        }
    }
}
