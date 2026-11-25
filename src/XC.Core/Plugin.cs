#nullable enable
using System.Linq;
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
    /// BSIPA entry point of XC Core. Discovers XC modules and hands their
    /// installers to SiraUtil; everything else lives in Zenject installers.
    /// </summary>
    /// <remarks>
    /// The registry is created here (before any Zenject container exists) and then
    /// bound into the app container. This is the only place without DI (AGENTS.md §5.1).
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
            var registry = new ModuleRegistry(store, logger);

            // BSIPA has loaded every plugin assembly by now, so modules can be discovered.
            registry.Discover(PluginManager.EnabledPlugins.Where(p => p.Id != metadata.Id));

            zenjector.UseLogger(logger);
            zenjector.Install(Location.App, container =>
            {
                container.BindInstance(store).AsSingle();
                container.BindInstance(registry).AsSingle();
            });
            zenjector.Install<CoreMenuInstaller>(Location.Menu);

            ModuleInstallerBridge.Register(zenjector, registry);
            logger.Info($"XC Core {metadata.HVersion} started with {registry.Modules.Count} module(s).");
        }
    }
}
