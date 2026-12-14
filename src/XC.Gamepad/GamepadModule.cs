#nullable enable
using XC.Core.Api;
using XC.Gamepad.Installers;
using XC.Gamepad.UI;

namespace XC.Gamepad
{
    /// <summary>Registers the PC-only XC Gamepad module with XC Core.</summary>
    public sealed class GamepadModule : IXcModule
    {
        /// <inheritdoc />
        public string Id => "XC.Gamepad";

        /// <inheritdoc />
        public string DisplayName => "Gamepad";

        /// <inheritdoc />
        public string Description => "Play Beat Saber without VR using a gamepad or mouse and keyboard (PC only).";

        /// <inheritdoc />
        public void Configure(IXcModuleBuilder builder)
        {
            builder.InstallInApp<GamepadAppInstaller>();
            builder.InstallInMenu<GamepadMenuInstaller>();
            builder.InstallInGameplay<GamepadGameplayInstaller>();
            builder.AddSettingsView<GamepadSettingsViewController>("Settings");
            builder.SetStatusProvider<GamepadStatus>();
        }
    }
}
