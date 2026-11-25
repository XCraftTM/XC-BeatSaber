#nullable enable
namespace XC.Core.Api
{
    /// <summary>
    /// Entry point of an XC module. Implement it once per module plugin; XC Core
    /// finds the class automatically in every enabled BSIPA plugin.
    /// </summary>
    /// <remarks>
    /// The class needs a public parameterless constructor and must not contain
    /// gameplay logic itself (AGENTS.md §5.5). See docs/module-system.md.
    /// </remarks>
    public interface IXcModule
    {
        /// <summary>Stable id, equal to the BSIPA plugin id, e.g. "XC.Multiplayer".</summary>
        string Id { get; }

        /// <summary>Name shown in the XC menu.</summary>
        string DisplayName { get; }

        /// <summary>One sentence shown in the XC menu.</summary>
        string Description { get; }

        /// <summary>
        /// Declares what the module installs. Called once at game start, regardless of
        /// whether the module is enabled; installers only run while it is enabled.
        /// </summary>
        void Configure(IXcModuleBuilder builder);
    }
}
