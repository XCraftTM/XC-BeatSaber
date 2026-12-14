#nullable enable
using System.Collections.Generic;

namespace XC.Core.Config
{
    /// <summary>XC Core settings, stored in UserData/XC/XC.Core.json.</summary>
    public sealed class CoreConfig
    {
        /// <summary>Module id → enabled. Modules missing here are enabled by default.</summary>
        public Dictionary<string, bool> EnabledModules { get; set; } = new Dictionary<string, bool>();

        /// <summary>Default public XC server REST base URL.</summary>
        public const string DefaultServerUrl = "https://xcbsmp.xcrafttm.dev";

        /// <summary>XC server REST base URL, e.g. "https://xcbsmp.xcrafttm.dev".</summary>
        public string ServerUrl { get; set; } = DefaultServerUrl;

        /// <summary>When true (default), XC Voice automatically uses the same server URL as XC Multiplayer.</summary>
        public bool SyncVoiceServer { get; set; } = true;

        /// <summary>True once <see cref="ServerUrl"/> has been migrated from legacy <c>XC.Multiplayer.json</c>.</summary>
        public bool ServerUrlMigrated { get; set; }

        /// <summary>Selected XC.UI accent theme preset id (e.g. "bs-blue", "steel-cyan", "saber-red", "emerald", "graphite").</summary>
        public string UiTheme { get; set; } = "bs-blue";
    }
}
