#nullable enable
using IPA;
using IPA.Loader;
using IPA.Utilities;
using SiraUtil.Zenject;
using XC.Core.Config;
using XC.Core.Installers;
using XC.Core.Modules;
using IPALogger = IPA.Logging.Logger;

namespace XC.Core
{
    /// <summary>
    /// BSIPA entry point of XC Core. Registers one SiraUtil hook per location;
    /// the hooks discover XC modules and run their installers.
    /// </summary>
    /// <remarks>
    /// Modules are NOT discovered here: BSIPA initializes XC Core before the modules
    /// that depend on it, so they are not in PluginManager.EnabledPlugins yet
    /// (seen in-game, 1.40.8). The app context is built after all plugins are
    /// initialized, so discovery happens there.
    /// The registry is created here (before any Zenject container exists); this is
    /// the only place without DI (AGENTS.md §5.1).
    /// </remarks>
    [Plugin(RuntimeOptions.SingleStartInit)]
    public sealed class Plugin
    {
        private const string ConfigFolderName = "XC";

        /// <summary>Called by BSIPA with injected services.</summary>
        [Init]
        public Plugin(IPALogger logger, Zenjector zenjector, PluginMetadata metadata)
        {
            var store = new JsonConfigStore(System.IO.Path.Combine(UnityGame.UserDataPath, ConfigFolderName));
            var registry = new ModuleRegistry(store, logger, metadata.Id);

            zenjector.UseLogger(logger);
            zenjector.Install(Location.App, container =>
            {
                registry.EnsureDiscovered();
                container.BindInstance(store).AsSingle();
                container.BindInstance(registry).AsSingle();
                container.Bind<Networking.IXcServerSettings>().To<Networking.XcServerSettings>().AsSingle();
                container.BindInterfacesTo<Networking.XcServerHealthService>().AsSingle();
                container.BindInterfacesTo<Errors.XcErrorService>().AsSingle();
                container.Bind<Api.IXcRoomContext>().To<RoomContext>().AsSingle();
                container.Bind<Api.IXcPlatformUserProvider>().To<Game.GamePlatformUserProvider>().AsSingle();
                registry.BindModuleStates(container);
                registry.RunInstallers(InstallLocation.App, container);
            });
            zenjector.Install<CoreMenuInstaller>(Location.Menu);
            zenjector.Install(Location.Menu, container => registry.RunInstallers(InstallLocation.Menu, container));
            zenjector.Install(Location.StandardPlayer, container => registry.RunInstallers(InstallLocation.Gameplay, container));

            logger.Info($"XC Core {metadata.HVersion} initialized.");
        }
    }
}
