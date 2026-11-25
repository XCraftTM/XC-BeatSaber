#nullable enable
namespace XC.Core.Modules
{
    /// <summary>Runtime state of a module as shown in the XC menu.</summary>
    public enum ModuleState
    {
        /// <summary>Enabled; installers run on the next context build.</summary>
        Enabled,

        /// <summary>Disabled by the player.</summary>
        Disabled,

        /// <summary>Threw an exception during Configure or installation; off until restart.</summary>
        Failed
    }
}
