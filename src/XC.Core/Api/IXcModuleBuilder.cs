#nullable enable
using Zenject;

namespace XC.Core.Api
{
    /// <summary>
    /// Collects a module's Zenject installers. XC Core runs them only while the
    /// module is enabled, so a disabled module binds and patches nothing.
    /// </summary>
    public interface IXcModuleBuilder
    {
        /// <summary>Installer for the app-wide container (lives for the whole game session).</summary>
        void InstallInApp<TInstaller>() where TInstaller : Installer;

        /// <summary>Installer for the main menu container.</summary>
        void InstallInMenu<TInstaller>() where TInstaller : Installer;

        /// <summary>Installer for solo gameplay (the level XC Multiplayer plays as well).</summary>
        void InstallInGameplay<TInstaller>() where TInstaller : Installer;
    }
}
