#nullable enable
using HMUI;
using XC.Core.Api;
using Zenject;

namespace XC.Core.Modules
{
    /// <summary>Records the installers a module declares in <see cref="IXcModule.Configure"/>.</summary>
    internal sealed class ModuleBuilder : IXcModuleBuilder
    {
        private readonly ModuleDescriptor _descriptor;

        public ModuleBuilder(ModuleDescriptor descriptor) => _descriptor = descriptor;

        public void InstallInApp<TInstaller>() where TInstaller : Installer =>
            _descriptor.AddInstaller(InstallLocation.App, typeof(TInstaller));

        public void InstallInMenu<TInstaller>() where TInstaller : Installer =>
            _descriptor.AddInstaller(InstallLocation.Menu, typeof(TInstaller));

        public void InstallInGameplay<TInstaller>() where TInstaller : Installer =>
            _descriptor.AddInstaller(InstallLocation.Gameplay, typeof(TInstaller));

        public void AddMenuPage<TFlowCoordinator>(string title) where TFlowCoordinator : XcPageFlowCoordinator =>
            _descriptor.MenuPages.Add((title, typeof(TFlowCoordinator)));

        public void AddSettingsView<TViewController>(string title) where TViewController : ViewController =>
            _descriptor.SettingsViews.Add((title, typeof(TViewController)));

        public void SetStatusProvider<TStatus>() where TStatus : IXcModuleStatus =>
            _descriptor.StatusProviderType = typeof(TStatus);
    }
}
