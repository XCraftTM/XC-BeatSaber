#nullable enable
using Newtonsoft.Json.Linq;

namespace XC.TestHarness
{
    /// <summary>One command file: { "id": "...", "action": "click", "args": { ... } }.</summary>
    internal sealed class HarnessCommand
    {
        public string Id { get; set; } = string.Empty;

        public string Action { get; set; } = string.Empty;

        public JObject Args { get; set; } = new JObject();

        public string Text(string name, string fallback = "") => Args.Value<string>(name) ?? fallback;
    }
}
