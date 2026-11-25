#nullable enable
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
    }
}
