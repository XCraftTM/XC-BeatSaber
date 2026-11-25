#nullable enable
using BeatSaberMarkupLanguage.Attributes;
using XC.Core.Modules;

namespace XC.Core.UI
{
    /// <summary>
    /// BSML host for one row of the module list (used by the for-each macro).
    /// </summary>
    internal sealed class ModuleListItem : System.ComponentModel.INotifyPropertyChanged
    {
        private readonly ModuleDescriptor _descriptor;
        private readonly ModuleRegistry _registry;
        private readonly System.Action<System.Type> _openPage;
        private readonly System.Action<string, System.Type> _openSettings;
        private readonly Api.IXcModuleStatus? _status;

        public ModuleListItem(ModuleDescriptor descriptor, ModuleRegistry registry, System.Action<System.Type> openPage,
            System.Action<string, System.Type> openSettings, Api.IXcModuleStatus? status)
        {
            _descriptor = descriptor;
            _registry = registry;
            _openPage = openPage;
            _openSettings = openSettings;
            _status = status;
            if (_status != null)
            {
                // Lives as long as the list (rebuilt when the XC menu opens); a stale handler only notifies.
                _status.StatusChanged += () => PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Status)));
            }
        }

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

        /// <summary>Live status line of the module (e.g. connection), empty for none.</summary>
        [UIValue("status")]
        public string Status => _descriptor.State == ModuleState.Enabled ? _status?.StatusText ?? string.Empty : string.Empty;

        [UIValue("has-status")]
        public bool HasStatus => _status != null;

        /// <summary>True if the module has a settings view and is enabled.</summary>
        [UIValue("has-settings")]
        public bool HasSettings => _descriptor.SettingsViews.Count > 0 && _descriptor.State == ModuleState.Enabled;

        [UIAction("open-settings")]
        public void OpenSettings()
        {
            if (_descriptor.SettingsViews.Count > 0)
            {
                _openSettings($"{_descriptor.Module.DisplayName} · {_descriptor.SettingsViews[0].Title}", _descriptor.SettingsViews[0].ViewControllerType);
            }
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
