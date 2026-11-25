#nullable enable
using System;
using SiraUtil.Zenject;

namespace XC.Core.Modules
{
    /// <summary>
    /// Registers one SiraUtil install hook per declared module installer. The hook
    /// asks the registry at context build time, which is what makes the in-game
    /// on/off switch work without restarting (PLAN.md §3.2).
    /// </summary>
    internal static class ModuleInstallerBridge
    {
        public static void Register(Zenjector zenjector, ModuleRegistry registry)
        {
            foreach (ModuleDescriptor descriptor in registry.Modules)
            {
                foreach ((InstallLocation location, Type installerType) in descriptor.Installers)
                {
                    zenjector.Install(ToSiraLocation(location), container => registry.RunInstaller(descriptor, installerType, container));
                }
            }
        }

        private static Location ToSiraLocation(InstallLocation location) => location switch
        {
            InstallLocation.App => Location.App,
            InstallLocation.Menu => Location.Menu,
            InstallLocation.Gameplay => Location.StandardPlayer,
            _ => throw new ArgumentOutOfRangeException(nameof(location), location, null),
        };
    }
}
