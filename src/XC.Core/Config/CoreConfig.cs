#nullable enable
using System.Collections.Generic;

namespace XC.Core.Config
{
    /// <summary>XC Core settings, stored in UserData/XC/XC.Core.json.</summary>
    public sealed class CoreConfig
    {
        /// <summary>Module id → enabled. Modules missing here are enabled by default.</summary>
        public Dictionary<string, bool> EnabledModules { get; set; } = new Dictionary<string, bool>();

        /// <summary>XC server REST base URL, e.g. "http://192.168.178.100:5180".</summary>
        public string ServerUrl { get; set; } = "http://127.0.0.1:5180";
    }
}
