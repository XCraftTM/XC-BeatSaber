#nullable enable
using XC.Core.Api;
using XC.Voice.Installers;
using XC.Voice.UI;

namespace XC.Voice
{
    /// <summary>Registers XC Voice Chat with XC Core.</summary>
    public sealed class VoiceModule : IXcModule
    {
        /// <inheritdoc />
        public string Id => "XC.Voice";

        /// <inheritdoc />
        public string DisplayName => "Voice Chat";

        /// <inheritdoc />
        public string Description => "Standalone lobby-code and multiplayer voice chat.";

        /// <inheritdoc />
        public void Configure(IXcModuleBuilder builder)
        {
            builder.InstallInApp<VoiceAppInstaller>();
            builder.InstallInMenu<VoiceMenuInstaller>();
            builder.InstallInGameplay<VoiceGameplayInstaller>();
            builder.AddSettingsView<VoiceSettingsViewController>("Settings");
            builder.SetStatusProvider<VoiceStatus>();
        }
    }
}
