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

        public ModuleListItem(ModuleDescriptor descriptor, ModuleRegistry registry)
        {
            _descriptor = descriptor;
            _registry = registry;
        }

        [UIValue("label")]
        public string Label => _descriptor.State == ModuleState.Failed
            ? $"{_descriptor.Module.DisplayName} {XcTheme.Colored("(error)", XcTheme.ErrorHex)}"
            : $"{_descriptor.Module.DisplayName} {XcTheme.Colored(_descriptor.Version, XcTheme.MutedHex)}";

        [UIValue("hint")]
        public string Hint => _descriptor.FailureReason ?? _descriptor.Module.Description;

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
