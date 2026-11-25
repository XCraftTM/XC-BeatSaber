#nullable enable
using BeatSaberMarkupLanguage;
using HMUI;
using XC.Core.Api;
using Zenject;

namespace XC.Core.UI
{
    /// <summary>The XC menu: module list with on/off switches.</summary>
    internal sealed class XcFlowCoordinator : FlowCoordinator
    {
        private const string Title = "XC";

        private ModuleListViewController _moduleList = null!;
        private XcPageNavigator _navigator = null!;

        [Inject]
        public void Construct(ModuleListViewController moduleList, XcPageNavigator navigator)
        {
            _moduleList = moduleList;
            _navigator = navigator;
            _moduleList.PageRequested += OpenPage;
        }

        private void OpenPage(System.Type flowCoordinatorType)
        {
            // Module pages are bound by the module's menu installer (see IXcModuleBuilder.AddMenuPage).
            var page = (XcPageFlowCoordinator)_moduleList.MenuContainer.Resolve(flowCoordinatorType);
            _navigator.Open(page, this);
        }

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
