#nullable enable
using BeatSaberMarkupLanguage.Attributes;
using XC.Core.Modules;

namespace XC.Core.UI
{
    /// <summary>
    /// BSML host for one row of the module list (used by the for-each macro).
    /// </summary>
    internal sealed class ModuleListItem
    {
        private readonly ModuleDescriptor _descriptor;
        private readonly ModuleRegistry _registry;
        private readonly System.Action<System.Type> _openPage;

        public ModuleListItem(ModuleDescriptor descriptor, ModuleRegistry registry, System.Action<System.Type> openPage)
        {
            _descriptor = descriptor;
            _registry = registry;
            _openPage = openPage;
        }

        [UIValue("label")]
        public string Label => _descriptor.State == ModuleState.Failed
            ? $"{_descriptor.Module.DisplayName} {XcTheme.Colored("(error)", XcTheme.ErrorHex)}"
            : $"{_descriptor.Module.DisplayName} {XcTheme.Colored(_descriptor.Version, XcTheme.MutedHex)}";

        [UIValue("hint")]
        public string Hint => _descriptor.FailureReason ?? _descriptor.Module.Description;

        [UIValue("description")]
        public string Description => XcTheme.Colored(Hint, _descriptor.State == ModuleState.Failed ? XcTheme.ErrorHex : XcTheme.MutedHex);

        /// <summary>True if the module has a page and is enabled.</summary>
        [UIValue("has-page")]
        public bool HasPage => _descriptor.MenuPages.Count > 0 && _descriptor.State == ModuleState.Enabled;

        /// <summary>Keeps the columns aligned for modules without a page.</summary>
        [UIValue("has-no-page")]
        public bool HasNoPage => !HasPage;

        [UIValue("page-title")]
        public string PageTitle => _descriptor.MenuPages.Count > 0 ? _descriptor.MenuPages[0].Title : string.Empty;

        [UIAction("open")]
        public void Open()
        {
            if (_descriptor.MenuPages.Count > 0)
            {
                _openPage(_descriptor.MenuPages[0].FlowCoordinatorType);
            }
        }

        [UIValue("interactable")]
        public bool Interactable => _descriptor.State != ModuleState.Failed;

        [UIValue("enabled")]
        public bool Enabled
        {
            get => _descriptor.State == ModuleState.Enabled;
            set => _registry.SetEnabled(_descriptor.Module.Id, value);
        }
    }
}
