#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using IPA.Loader;
using XC.Core.Api;
using XC.Core.Config;
using XC.UI.Theme;
using Zenject;
using IPALogger = IPA.Logging.Logger;

namespace XC.Core.Modules
{
    /// <summary>
    /// Knows every XC module, whether it is enabled, and runs its installers.
    /// See docs/module-system.md.
    /// </summary>
    public sealed class ModuleRegistry
    {
        private const string ConfigName = "XC.Core";

        private readonly List<ModuleDescriptor> _modules = new List<ModuleDescriptor>();
        private readonly JsonConfigStore _store;
        private readonly IPALogger _logger;
        private readonly CoreConfig _config;
        private readonly string _ownPluginId;
        private bool _discovered;

        internal ModuleRegistry(JsonConfigStore store, IPALogger logger, string ownPluginId)
        {
            _store = store;
            _logger = logger;
            _ownPluginId = ownPluginId;
            _config = store.Load<CoreConfig>(ConfigName);
            if (store.LastError != null)
            {
                logger.Warn(store.LastError);
            }

            XcThemeManager.SetTheme(_config.UiTheme);
        }

        /// <summary>Updates and persists the active XC.UI accent theme preset.</summary>
        public void SetUiTheme(string themeId)
        {
            XcPalette resolved = XcThemePresets.Find(themeId);
            XcThemeManager.SetTheme(resolved);
            if (!string.Equals(_config.UiTheme, resolved.Id, StringComparison.OrdinalIgnoreCase))
            {
                _config.UiTheme = resolved.Id;
                if (!_store.Save(ConfigName, _config))
                {
                    _logger.Warn(_store.LastError ?? "Could not save XC.Core.json.");
                }
            }
        }

        /// <summary>Raised after a module's state changed (for the UI).</summary>
        public event Action? Changed;

        /// <summary>All discovered modules in discovery order.</summary>
        public IReadOnlyList<ModuleDescriptor> Modules => _modules;

        /// <summary>Core settings (server URL etc.).</summary>
        public CoreConfig Config => _config;

        /// <summary>Enables or disables a module immediately (no scene change needed).</summary>
        public void SetEnabled(string moduleId, bool enabled)
        {
            ModuleDescriptor? descriptor = _modules.FirstOrDefault(m => m.Module.Id == moduleId);
            ModuleState target = enabled ? ModuleState.Enabled : ModuleState.Disabled;

            // UI toggles may push their current value when they are created; ignore no-ops.
            if (descriptor == null || descriptor.State == ModuleState.Failed || descriptor.State == target)
            {
                return;
            }

            descriptor.State = target;
            _config.EnabledModules[moduleId] = enabled;
            if (!_store.Save(ConfigName, _config))
            {
                _logger.Warn(_store.LastError ?? "Saving the XC config failed.");
            }

            _logger.Info($"Module {moduleId} {(enabled ? "enabled" : "disabled")}.");
            Exception? toggleError = null;
            descriptor.RaiseEnabledChanged(ex => toggleError ??= ex);
            if (toggleError != null)
            {
                ReportFailure(descriptor, enabled ? "enable" : "disable", toggleError);
                return;
            }

            Changed?.Invoke();
        }

        /// <summary>Reports a failure for the module owning <paramref name="type"/> (e.g. when opening its UI fails).</summary>
        internal void ReportFailureForType(Type type, string where, Exception exception)
        {
            ModuleDescriptor? descriptor = _modules.FirstOrDefault(m => m.Module.GetType().Assembly == type.Assembly);
            if (descriptor != null)
            {
                ReportFailure(descriptor, where, exception);
            }
            else
            {
                _logger.Error($"UI error in {where}: {exception.Message}");
                _logger.Error(exception);
            }
        }

        /// <summary>
        /// Finds IXcModule implementations in all enabled plugins and configures them.
        /// Runs once; must be called after BSIPA initialized every plugin.
        /// </summary>
        internal void EnsureDiscovered()
        {
            if (_discovered)
            {
                return;
            }

            _discovered = true;
            foreach (PluginMetadata plugin in PluginManager.EnabledPlugins.Where(p => p.Id != _ownPluginId))
            {
                if (plugin.Assembly == null)
                {
                    continue;
                }

                foreach (Type type in FindModuleTypes(plugin.Assembly))
                {
                    AddModule(type, plugin);
                }
            }

            _logger.Info($"Found {_modules.Count} XC module(s).");
        }

        /// <summary>
        /// Binds <see cref="IXcModuleState{TModule}"/> for every module into the app
        /// container; menu and gameplay contexts inherit it.
        /// </summary>
        internal void BindModuleStates(DiContainer container)
        {
            foreach (ModuleDescriptor descriptor in _modules)
            {
                Type moduleType = descriptor.Module.GetType();
                Type handleType = typeof(ModuleStateHandle<>).MakeGenericType(moduleType);
                Type contractType = typeof(IXcModuleState<>).MakeGenericType(moduleType);
                object handle = Activator.CreateInstance(handleType, descriptor, this);
                container.Bind(contractType).FromInstance(handle).AsSingle();
            }
        }

        /// <summary>Called by module code (via IXcModuleState) after an unrecoverable error.</summary>
        internal void ReportFailure(ModuleDescriptor descriptor, string where, Exception exception)
        {
            _logger.Error(exception);
            MarkFailed(descriptor, $"{where} failed: {exception.Message}");
        }

        /// <summary>Runs every installer declared for <paramref name="location"/>.</summary>
        internal void RunInstallers(InstallLocation location, DiContainer container)
        {
            EnsureDiscovered();
            foreach (ModuleDescriptor descriptor in _modules)
            {
                foreach ((InstallLocation installerLocation, Type installerType) in descriptor.Installers)
                {
                    if (installerLocation == location)
                    {
                        RunInstaller(descriptor, installerType, container);
                    }
                }
            }
        }

        /// <summary>
        /// Runs one module installer in <paramref name="container"/>. Disabled modules are
        /// installed too (their behaviours stay idle) so they can be switched on live;
        /// failed modules are skipped. Exceptions disable only this module (AGENTS.md rule 11).
        /// </summary>
        private void RunInstaller(ModuleDescriptor descriptor, Type installerType, DiContainer container)
        {
            if (descriptor.State == ModuleState.Failed)
            {
                return;
            }

            try
            {
                var installer = (InstallerBase)container.Instantiate(installerType);
                installer.InstallBindings();
            }
            catch (Exception ex)
            {
                // Bindings made before the exception stay in this container until it is
                // rebuilt; the module is not installed again anywhere after this.
                MarkFailed(descriptor, $"installer {installerType.Name} failed: {ex.Message}");
                _logger.Error(ex);
            }
        }

        private void AddModule(Type type, PluginMetadata plugin)
        {
            IXcModule module;
            try
            {
                module = (IXcModule)Activator.CreateInstance(type);
            }
            catch (Exception ex)
            {
                _logger.Error($"Module type {type.FullName} in {plugin.Id} could not be created: {ex.Message}");
                return;
            }

            if (_modules.Any(m => string.Equals(m.Module.Id, module.Id, StringComparison.OrdinalIgnoreCase)))
            {
                _logger.Warn($"Duplicate XC module id '{module.Id}' in {plugin.Id}; ignoring.");
                return;
            }

            var descriptor = new ModuleDescriptor(module, plugin.HVersion.ToString());
            _modules.Add(descriptor);
            if (module.Id != plugin.Id)
            {
                _logger.Warn($"Module id {module.Id} differs from its plugin id {plugin.Id}.");
            }

            bool enabled = !_config.EnabledModules.TryGetValue(module.Id, out bool stored) || stored;
            descriptor.State = enabled ? ModuleState.Enabled : ModuleState.Disabled;

            try
            {
                module.Configure(new ModuleBuilder(descriptor));
                _logger.Info($"Module {module.Id} {descriptor.Version}: {descriptor.State}, {descriptor.Installers.Count} installer(s).");
            }
            catch (Exception ex)
            {
                MarkFailed(descriptor, $"Configure failed: {ex.Message}");
                _logger.Error(ex);
            }
        }

        private void MarkFailed(ModuleDescriptor descriptor, string reason)
        {
            if (descriptor.State == ModuleState.Failed)
            {
                return;
            }

            descriptor.FailureReason = reason;
            descriptor.State = ModuleState.Failed;
            descriptor.RaiseEnabledChanged(ex => _logger.Error(ex));
            _logger.Error($"Module {descriptor.Module.Id} disabled: {reason}");
            Changed?.Invoke();
        }

        private static IEnumerable<Type> FindModuleTypes(Assembly assembly)
        {
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                // Some types may reference missing optional mods; use the ones that loaded.
                types = ex.Types.Where(t => t != null).ToArray();
            }

            return types.Where(t => typeof(IXcModule).IsAssignableFrom(t)
                && !t.IsAbstract && !t.IsInterface && t.GetConstructor(Type.EmptyTypes) != null);
        }
    }
}
