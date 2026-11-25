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

        [Inject]
        public void Construct(ModuleRegistry registry) => _registry = registry;

        [UIValue("modules")]
        public List<object> Modules => _registry.Modules.Select(m => (object)new ModuleListItem(m, _registry)).ToList();

        [UIValue("has-no-modules")]
        public bool HasNoModules => _registry.Modules.Count == 0;

        [UIValue("footer")]
        public string Footer => XcTheme.Colored("Changes apply after the next scene change (menu reload or next level).", XcTheme.MutedHex);
    }
}
