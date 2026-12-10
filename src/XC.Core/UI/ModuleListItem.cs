#nullable enable
using System;
using System.ComponentModel;
using BeatSaberMarkupLanguage.Attributes;
using XC.Core.Modules;

namespace XC.Core.UI
{
    /// <summary>
    /// BSML host for one row of the module list (used by the for-each macro).
    /// </summary>
    internal sealed class ModuleListItem : INotifyPropertyChanged, IDisposable
    {
        private readonly ModuleDescriptor _descriptor;
        private readonly ModuleRegistry _registry;
        private readonly Action<Type> _openPage;
        private readonly Action<string, Type> _openSettings;
        private readonly Api.IXcModuleStatus? _status;
        private bool _disposed;

        public ModuleListItem(ModuleDescriptor descriptor, ModuleRegistry registry, Action<Type> openPage,
            Action<string, Type> openSettings, Api.IXcModuleStatus? status)
        {
            _descriptor = descriptor;
            _registry = registry;
            _openPage = openPage;
            _openSettings = openSettings;
            _status = status;
            _registry.Changed += OnRegistryChanged;
            if (_status != null)
            {
                _status.StatusChanged += OnStatusChanged;
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>Live status line of the module (e.g. connection), empty for none.</summary>
        [UIValue("status")]
        public string Status => _descriptor.State == ModuleState.Enabled ? _status?.StatusText ?? string.Empty : string.Empty;

        [UIValue("has-status")]
        public bool HasStatus => _status != null;

        /// <summary>True if the module has a settings view and is enabled.</summary>
        [UIValue("has-settings")]
        public bool HasSettings => _descriptor.SettingsViews.Count > 0 && _descriptor.State == ModuleState.Enabled;

        /// <summary>Keeps the columns aligned for modules without a settings view.</summary>
        [UIValue("has-no-settings")]
        public bool HasNoSettings => !HasSettings;

        /// <summary>Hover tooltip for the module settings button.</summary>
        [UIValue("settings-hint")]
        public string SettingsHint => $"Module settings: {_descriptor.Module.DisplayName}";

        [UIAction("open-settings")]
        public void OpenSettings()
        {
            if (_descriptor.State == ModuleState.Enabled && _descriptor.SettingsViews.Count > 0)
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
            if (_descriptor.State == ModuleState.Enabled && _descriptor.MenuPages.Count > 0)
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

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _registry.Changed -= OnRegistryChanged;
            if (_status != null)
            {
                _status.StatusChanged -= OnStatusChanged;
            }
        }

        private void OnStatusChanged() => Notify(nameof(Status));

        private void OnRegistryChanged()
        {
            Notify(nameof(Status));
            Notify(nameof(HasSettings));
            Notify(nameof(HasNoSettings));
            Notify(nameof(HasPage));
            Notify(nameof(HasNoPage));
            Notify(nameof(Label));
            Notify(nameof(Hint));
            Notify(nameof(Description));
            Notify(nameof(Interactable));
            Notify(nameof(Enabled));
        }

        private void Notify(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
