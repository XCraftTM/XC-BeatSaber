#nullable enable
using System;
using BeatSaberMarkupLanguage.Attributes;
using XC.Core.Modules;

namespace XC.Core.UI
{
    /// <summary>BSML host for one module page button in the XC menu.</summary>
    internal sealed class MenuPageItem
    {
        private readonly ModuleDescriptor _descriptor;
        private readonly Action<Type> _open;

        public MenuPageItem(ModuleDescriptor descriptor, string title, Type flowCoordinatorType, Action<Type> open)
        {
            _descriptor = descriptor;
            Title = title;
            FlowCoordinatorType = flowCoordinatorType;
            _open = open;
        }

        [UIValue("title")]
        public string Title { get; }

        public Type FlowCoordinatorType { get; }

        [UIValue("visible")]
        public bool Visible => _descriptor.State == ModuleState.Enabled;

        [UIAction("open")]
        public void Open() => _open(FlowCoordinatorType);
    }
}
