#nullable enable
using XC.Core.Api;

namespace XC.Sample
{
    /// <summary>Registers the sample module with XC Core.</summary>
    public sealed class SampleModule : IXcModule
    {
        /// <inheritdoc />
        public string Id => "XC.Sample";

        /// <inheritdoc />
        public string DisplayName => "Sample";

        /// <inheritdoc />
        public string Description => "Writes a log line in the menu and in solo levels. Test module.";

        /// <inheritdoc />
        public void Configure(IXcModuleBuilder builder)
        {
            builder.InstallInMenu<SampleInstaller>();
            builder.InstallInGameplay<SampleInstaller>();
        }
    }
}
