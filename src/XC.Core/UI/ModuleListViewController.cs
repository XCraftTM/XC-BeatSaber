#nullable enable
using System.Collections.Generic;
using System.Linq;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.ViewControllers;
using XC.Core.Modules;
using Zenject;

namespace XC.Core.UI
{
    /// <summary>Lists all XC modules with an on/off toggle each.</summary>
    [ViewDefinition("XC.Core.UI.ModuleListView.bsml")]
    internal sealed class ModuleListViewController : BSMLAutomaticViewController
    {
        private readonly List<ModuleListItem> _items = new List<ModuleListItem>();
        private ModuleRegistry _registry = null!;
        private DiContainer _container = null!;

        /// <summary>Raised when a module page button was pressed (flow coordinator type).</summary>
        public event System.Action<System.Type>? PageRequested;

        /// <summary>Raised when a module's settings (gear) button was pressed (title, view controller type).</summary>
        public event System.Action<string, System.Type>? SettingsRequested;

        /// <summary>Raised when the user clicks "UI Kit Showcase" to open the 3-screen XC.UI playground.</summary>
        public event System.Action? ShowcaseRequested;

        /// <summary>Raised when the user clicks "MP Lobby UI" to preview the redesigned 3-screen Multiplayer Lobby.</summary>
        public event System.Action? MpLobbyPreviewRequested;

        [Inject]
        public void Construct(ModuleRegistry registry, DiContainer container)
        {
            _registry = registry;
            _container = container;
        }

        /// <summary>The menu container, used to resolve module flow coordinators.</summary>
        public DiContainer MenuContainer => _container;

        /// <summary>Registry backing the list (for error reporting).</summary>
        public ModuleRegistry Registry => _registry;

        [UIValue("modules")]
        public List<object> Modules
        {
            get
            {
                DisposeItems();
                foreach (ModuleDescriptor m in _registry.Modules)
                {
                    _items.Add(new ModuleListItem(m, _registry, t => PageRequested?.Invoke(t), (title, t) => SettingsRequested?.Invoke(title, t), StatusOf(m)));
                }

                return _items.Cast<object>().ToList();
            }
        }

        protected override void OnDestroy()
        {
            DisposeItems();
            base.OnDestroy();
        }

        private void DisposeItems()
        {
            foreach (ModuleListItem item in _items)
            {
                item.Dispose();
            }

            _items.Clear();
        }

        // Status providers live in the app container (parent of the menu container).
        private Api.IXcModuleStatus? StatusOf(ModuleDescriptor module) =>
            module.StatusProviderType == null ? null : _container.TryResolve(module.StatusProviderType) as Api.IXcModuleStatus;

        [UIValue("has-no-modules")]
        public bool HasNoModules => _registry.Modules.Count == 0;

        [UIValue("footer")]
        public string Footer => XcTheme.Colored("Switching a module on or off applies immediately.", XcTheme.MutedHex);

        [UIAction("open-showcase")]
        private void OpenShowcase() =>
            ShowcaseRequested?.Invoke();

        [UIAction("open-mp-preview")]
        private void OpenMpPreview() =>
            MpLobbyPreviewRequested?.Invoke();
    }
}
