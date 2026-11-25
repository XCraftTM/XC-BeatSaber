#nullable enable
using HMUI;
using XC.Core.Api;
using Zenject;

namespace XC.Multiplayer.UI
{
    /// <summary>XC menu page "Multiplayer": connect/lobby view plus the level picker.</summary>
    internal sealed class MultiplayerFlowCoordinator : XcPageFlowCoordinator
    {
        private const string Title = "<color=#00E5FF>XC</color> Multiplayer";

        private MultiplayerViewController _main = null!;
        private LevelPickerViewController _picker = null!;

        private SiraUtil.Logging.SiraLog _log = null!;

        [Inject]
        public void Construct(MultiplayerViewController main, LevelPickerViewController picker, SiraUtil.Logging.SiraLog log)
        {
            _log = log;
            _main = main;
            _picker = picker;
            _main.PickLevelRequested += () => PresentViewController(_picker);
            _picker.Finished += () => DismissViewController(_picker);
        }

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            _log.Debug($"DidActivate first={firstActivation} added={addedToHierarchy} main={(_main != null ? _main.name : "null")}");
            if (firstActivation)
            {
                SetTitle(Title);
                showBackButton = true;
                ProvideInitialViewControllers(_main);
            }
        }

        protected override void BackButtonWasPressed(ViewController topViewController)
        {
            if (topViewController == _picker)
            {
                DismissViewController(_picker);
                return;
            }

            base.BackButtonWasPressed(topViewController);
        }
    }
}
