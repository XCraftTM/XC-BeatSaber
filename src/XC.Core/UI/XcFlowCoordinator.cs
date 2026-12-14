#nullable enable
using BeatSaberMarkupLanguage;
using HMUI;
using XC.Core.Api;
using XC.UI.Showcase;
using XC.UI.Showcase.MultiplayerLobby;
using Zenject;

namespace XC.Core.UI
{
    /// <summary>The XC menu: module list with on/off switches.</summary>
    internal sealed class XcFlowCoordinator : FlowCoordinator
    {
        private const string Title = "XC";

        private ModuleListViewController _moduleList = null!;
        private XcPageNavigator _navigator = null!;
        private XcUiShowcaseFlowCoordinator _showcaseFlow = null!;
        private XcMpLobbyPreviewFlowCoordinator _mpPreviewFlow = null!;

        [Inject]
        public void Construct(
            ModuleListViewController moduleList,
            XcPageNavigator navigator,
            XcUiShowcaseFlowCoordinator showcaseFlow,
            XcMpLobbyPreviewFlowCoordinator mpPreviewFlow,
            GameplaySetupViewController gameplaySetup)
        {
            _moduleList = moduleList;
            _navigator = navigator;
            _showcaseFlow = showcaseFlow;
            _mpPreviewFlow = mpPreviewFlow;
            _mpPreviewFlow.UseNativeLeftScreen(
                gameplaySetup,
                () => gameplaySetup.Setup(
                    showModifiers: true,
                    showEnvironmentOverrideSettings: true,
                    showColorSchemesSettings: true,
                    showMultiplayer: false,
                    playerSettingsPanelLayout: PlayerSettingsPanelController.PlayerSettingsPanelLayout.Singleplayer));
            _moduleList.PageRequested += OpenPage;
            _moduleList.SettingsRequested += OpenSettings;
            _moduleList.ShowcaseRequested += OpenShowcase;
            _moduleList.MpLobbyPreviewRequested += OpenMpPreview;
            _showcaseFlow.DismissRequested += CloseShowcase;
            _mpPreviewFlow.DismissRequested += CloseMpPreview;
        }

        private void OpenShowcase()
        {
            if (!isInTransition)
            {
                PresentFlowCoordinator(_showcaseFlow);
            }
        }

        private void CloseShowcase()
        {
            if (!isInTransition)
            {
                DismissFlowCoordinator(_showcaseFlow);
            }
        }

        private void OpenMpPreview()
        {
            if (!isInTransition)
            {
                PresentFlowCoordinator(_mpPreviewFlow);
            }
        }

        private void CloseMpPreview()
        {
            if (!isInTransition)
            {
                DismissFlowCoordinator(_mpPreviewFlow);
            }
        }

        private void OpenPage(System.Type flowCoordinatorType)
        {
            if (isInTransition)
            {
                return;
            }

            try
            {
                // Module pages are bound by the module's menu installer (see IXcModuleBuilder.AddMenuPage).
                var page = (XcPageFlowCoordinator)_moduleList.MenuContainer.Resolve(flowCoordinatorType);
                _navigator.Open(page, this);
            }
            catch (System.Exception ex)
            {
                _moduleList.Registry.ReportFailureForType(flowCoordinatorType, "open page", ex);
            }
        }

        /// <summary>Shows a module's settings view inside the XC menu; back returns to the list.</summary>
        private void OpenSettings(string title, System.Type viewControllerType)
        {
            if (isInTransition)
            {
                return;
            }

            try
            {
                if (_moduleList.MenuContainer.TryResolve(viewControllerType) is ViewController settings)
                {
                    _settingsView = settings;
                    PresentViewController(settings, () => SetTitle(title));
                }
            }
            catch (System.Exception ex)
            {
                _settingsView = null;
                _moduleList.Registry.ReportFailureForType(viewControllerType, "open settings", ex);
            }
        }

        private ViewController? _settingsView;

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
            if (isInTransition)
            {
                return;
            }

            if (_settingsView != null && topViewController == _settingsView)
            {
                ViewController closing = _settingsView;
                SetTitle(XcTheme.Colored(Title, XcTheme.AquaHex));
                DismissViewController(closing, ViewController.AnimationDirection.Horizontal, () => _settingsView = null);
                return;
            }

            if (!BeatSaberUI.MainFlowCoordinator.isInTransition)
            {
                BeatSaberUI.MainFlowCoordinator.DismissFlowCoordinator(this);
            }
        }

        private void OnDestroy()
        {
            if (_moduleList != null)
            {
                _moduleList.PageRequested -= OpenPage;
                _moduleList.SettingsRequested -= OpenSettings;
                _moduleList.ShowcaseRequested -= OpenShowcase;
                _moduleList.MpLobbyPreviewRequested -= OpenMpPreview;
            }

            if (_showcaseFlow != null)
            {
                _showcaseFlow.DismissRequested -= CloseShowcase;
            }

            if (_mpPreviewFlow != null)
            {
                _mpPreviewFlow.DismissRequested -= CloseMpPreview;
            }
        }
    }
}
