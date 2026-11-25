#nullable enable
using XC.Core.Api;
using XC.Multiplayer.Installers;
using XC.Multiplayer.Game.V1_40_8.Ui;

namespace XC.Multiplayer
{
    /// <summary>Registers XC Multiplayer with XC Core. Contains no gameplay logic itself.</summary>
    /// <remarks>Installers are named Mp*: the game has a global type MultiplayerMenuInstaller that would shadow ours.</remarks>
    public sealed class MultiplayerModule : IXcModule
    {
        /// <inheritdoc />
        public string Id => "XC.Multiplayer";

        /// <inheritdoc />
        public string DisplayName => "Multiplayer";

        /// <inheritdoc />
        public string Description => "Play together on XC servers.";

        /// <inheritdoc />
        public void Configure(IXcModuleBuilder builder)
        {
            builder.InstallInApp<MpAppInstaller>();
            builder.InstallInMenu<MpMenuInstaller>();
            builder.InstallInGameplay<MpGameplayInstaller>();
            builder.AddMenuPage<XcLobbyFlowCoordinator>("Multiplayer");
            builder.AddSettingsView<UI.MultiplayerSettingsViewController>("Settings");
            builder.SetStatusProvider<UI.MultiplayerStatus>();
        }
    }
}
