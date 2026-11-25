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
        private ModuleRegistry _registry = null!;
        private DiContainer _container = null!;

        /// <summary>Raised when a module page button was pressed (flow coordinator type).</summary>
        public event System.Action<System.Type>? PageRequested;

        [Inject]
        public void Construct(ModuleRegistry registry, DiContainer container)
        {
            _registry = registry;
            _container = container;
        }

        /// <summary>The menu container, used to resolve module flow coordinators.</summary>
        public DiContainer MenuContainer => _container;

        [UIValue("pages")]
        public List<object> Pages => _registry.Modules
            .SelectMany(m => m.MenuPages.Select(p => (object)new MenuPageItem(m, p.Title, p.FlowCoordinatorType, t => PageRequested?.Invoke(t))))
            .ToList();

        [UIValue("modules")]
        public List<object> Modules => _registry.Modules.Select(m => (object)new ModuleListItem(m, _registry)).ToList();

        [UIValue("has-no-modules")]
        public bool HasNoModules => _registry.Modules.Count == 0;

        [UIValue("footer")]
        public string Footer => XcTheme.Colored("Switches apply immediately. Module pages appear once the XC menu is reopened.", XcTheme.MutedHex);
    }
}
