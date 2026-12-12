#nullable enable
using System;
using System.Linq;
using HMUI;
using Zenject;

namespace XC.Multiplayer.Game.V1_40_8.Ui
{
    /// <summary>
    /// The game's own song browser for the host (vanilla look, custom songs included),
    /// showing the global leaderboard on the right screen for every selected song/difficulty.
    /// </summary>
    /// <remarks>
    /// Subclass of LevelSelectionFlowCoordinator instead of reusing
    /// MultiplayerLevelSelectionFlowCoordinator, which closes itself without a vanilla
    /// lobby session and hides custom levels. Verified: 1.40.8.
    /// </remarks>
    internal sealed class XcLevelSelectionFlowCoordinator : LevelSelectionFlowCoordinator
    {
        [Inject]
        private PlatformLeaderboardViewController _leaderboard = null!;

        private bool _hasPreselection;

        /// <summary>Raised with the chosen level (key + level) when the host presses "Select".</summary>
        public event Action<BeatmapKey, BeatmapLevel>? LevelChosen;

        /// <summary>Raised when the browser is closed without choosing.</summary>
        public event Action? Cancelled;

        protected override bool showBackButtonForMainViewController => true;

        protected override bool hidePracticeButton => true;

        protected override bool enableCustomLevels => true;

        protected override string actionButtonText => "Select";

        protected override string mainTitle => "Select Song";

        protected override ViewController? initialRightScreenViewController =>
            _hasPreselection && selectedBeatmapKey != default ? _leaderboard : null;

        /// <summary>Synchronously clears the right-screen leaderboard before dismissing this flow coordinator.</summary>
        public void ClearRightScreen() => SetRightScreenViewController(null, ViewController.AnimationType.None);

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
            _hasPreselection = preselected != null && key != default;
            Setup(new State(SelectLevelCategoryViewController.LevelCategory.All, pack!, in key, preselected!));
        }

        private const string CustomLevelPrefix = "custom_level_";

        protected override void LevelSelectionFlowCoordinatorDidActivate(bool firstActivation, bool addedToHierarchy)
        {
            if (IsMainViewController(topViewController) && selectedBeatmapKey != default)
            {
                _leaderboard.SetData(selectedBeatmapKey);
                if (rightScreenViewController != _leaderboard)
                {
                    SetRightScreenViewController(_leaderboard, ViewController.AnimationType.None);
                }
            }
        }

        protected override void LevelSelectionFlowCoordinatorTopViewControllerWillChange(ViewController oldViewController, ViewController newViewController, ViewController.AnimationType animationType)
        {
            if (IsMainViewController(newViewController))
            {
                showBackButton = showBackButtonForMainViewController;
                SetLeftScreenViewController(null, animationType);
                if (selectedBeatmapKey != default)
                {
                    _leaderboard.SetData(selectedBeatmapKey);
                    SetRightScreenViewController(_leaderboard, animationType);
                }
                else
                {
                    SetRightScreenViewController(null, animationType);
                }

                SetBottomScreenViewController(null, animationType);
                SetTitle(mainTitle, animationType);
                return;
            }

            base.LevelSelectionFlowCoordinatorTopViewControllerWillChange(oldViewController, newViewController, animationType);
        }

        protected override void SelectionDidChange(BeatmapLevelPack pack, in BeatmapKey beatmapKey)
        {
            if (beatmapKey == default)
            {
                if (rightScreenViewController != null)
                {
                    SetRightScreenViewController(null, ViewController.AnimationType.Out);
                }

                return;
            }

            _leaderboard.SetData(in beatmapKey);
            if (rightScreenViewController != _leaderboard)
            {
                SetRightScreenViewController(_leaderboard, ViewController.AnimationType.In);
            }
        }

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
