#nullable enable
namespace XC.Core.Modules
{
    /// <summary>Where a module installer runs. Mapped to SiraUtil locations by the plugin.</summary>
    internal enum InstallLocation
    {
        /// <summary>App-wide container.</summary>
        App,

        /// <summary>Main menu.</summary>
        Menu,

        /// <summary>Solo (standard) gameplay.</summary>
        Gameplay
    }
}
