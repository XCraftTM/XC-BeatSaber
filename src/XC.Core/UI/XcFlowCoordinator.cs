#nullable enable
using BeatSaberMarkupLanguage;
using HMUI;
using Zenject;

namespace XC.Core.UI
{
    /// <summary>The XC menu: module list with on/off switches.</summary>
    internal sealed class XcFlowCoordinator : FlowCoordinator
    {
        private const string Title = "XC";

        private ModuleListViewController _moduleList = null!;

        [Inject]
        public void Construct(ModuleListViewController moduleList) => _moduleList = moduleList;

        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
        {
            if (firstActivation)
            {
                SetTitle(XcTheme.Colored(Title, XcTheme.AquaHex));
                showBackButton = true;
                ProvideInitialViewControllers(_moduleList);
            }
        }

        protected override void BackButtonWasPressed(ViewController topViewController)
        {
            BeatSaberUI.MainFlowCoordinator.DismissFlowCoordinator(this);
        }
    }
}
