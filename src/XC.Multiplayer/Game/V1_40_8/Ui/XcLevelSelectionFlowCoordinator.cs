#nullable enable
using System;
using System.Linq;
using HMUI;

namespace XC.Multiplayer.Game.V1_40_8.Ui
{
    /// <summary>
    /// The game's own song browser for the host (vanilla look, custom songs included).
    /// </summary>
    /// <remarks>
    /// Subclass of LevelSelectionFlowCoordinator instead of reusing
    /// MultiplayerLevelSelectionFlowCoordinator, which closes itself without a vanilla
    /// lobby session and hides custom levels. Verified: 1.40.8.
    /// </remarks>
    internal sealed class XcLevelSelectionFlowCoordinator : LevelSelectionFlowCoordinator
    {
        /// <summary>Raised with the chosen level (key + level) when the host presses "Select".</summary>
        public event Action<BeatmapKey, BeatmapLevel>? LevelChosen;

        /// <summary>Raised when the browser is closed without choosing.</summary>
        public event Action? Cancelled;

        protected override bool showBackButtonForMainViewController => true;

        protected override bool hidePracticeButton => true;

        protected override bool enableCustomLevels => true;

        protected override string actionButtonText => "Select";

        /// <summary>Title while the browser is open; the lobby sets its own title (code, status) here.</summary>
        public string Title { get; set; } = "Select Song";

        protected override string mainTitle => Title;

        /// <summary>Shows a new title right away (e.g. the code was shown or hidden).</summary>
        public void ShowTitle(string title)
        {
            Title = title;
            SetTitle(title, ViewController.AnimationType.None);
        }

        /// <summary>Opens the browser on "All songs", optionally with a level preselected.</summary>
        /// <remarks>
        /// A custom level is only preselected together with SongCore's custom levels pack and a
        /// concrete beatmap key (same as BetterSongSearch does for the vanilla song browser).
        /// </remarks>
        public void Open(BeatmapLevel? preselected)
        {
            BeatmapLevelPack? pack = preselected != null && preselected.levelID.StartsWith(CustomLevelPrefix, StringComparison.Ordinal)
                ? SongCore.Loader.CustomLevelsPack
                : null;
            BeatmapKey key = preselected?.GetBeatmapKeys().FirstOrDefault() ?? default;
            Setup(new State(SelectLevelCategoryViewController.LevelCategory.All, pack!, in key, preselected!));
        }

        private const string CustomLevelPrefix = "custom_level_";

        protected override void ActionButtonWasPressed() => LevelChosen?.Invoke(selectedBeatmapKey, selectedBeatmapLevel);

        protected override void BackButtonWasPressed(ViewController topViewController)
        {
            if (isInRootViewController)
            {
                Cancelled?.Invoke();
                return;
            }

            base.BackButtonWasPressed(topViewController);
        }
    }
}
