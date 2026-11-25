#nullable enable
using HMUI;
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

        /// <summary>
        /// Adds a button to the XC menu that opens <typeparamref name="TFlowCoordinator"/>.
        /// The module's menu installer must bind the flow coordinator
        /// (e.g. <c>Container.Bind&lt;T&gt;().FromNewComponentOnNewGameObject().AsSingle()</c>).
        /// The button is only shown while the module is enabled.
        /// </summary>
        void AddMenuPage<TFlowCoordinator>(string title) where TFlowCoordinator : XcPageFlowCoordinator;

        /// <summary>
        /// Adds a settings button (gear) to the module's row in the XC menu that shows
        /// <typeparamref name="TViewController"/>. The module's menu installer must bind it
        /// (e.g. <c>Container.Bind&lt;T&gt;().FromNewComponentAsViewController().AsSingle()</c>).
        /// </summary>
        void AddSettingsView<TViewController>(string title) where TViewController : ViewController;

        /// <summary>
        /// Shows a live status line for the module in the XC menu. <typeparamref name="TStatus"/>
        /// must be bound as itself in the module's app installer.
        /// </summary>
        void SetStatusProvider<TStatus>() where TStatus : IXcModuleStatus;
    }
}
