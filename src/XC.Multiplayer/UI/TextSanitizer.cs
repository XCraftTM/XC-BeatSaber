#nullable enable

namespace XC.Multiplayer.UI
{
    /// <summary>
    /// Neutralizes TextMeshPro rich-text tags in untrusted strings (player names, song titles)
    /// so a player cannot inject markup like &lt;size=500&gt; into the HUD or lobby.
    /// </summary>
    internal static class TextSanitizer
    {
        private const string SafeTagOpen = "<\u200B";

        /// <summary>Breaks any TMP rich-text tags while keeping visible characters intact.</summary>
        public static string EscapeRichText(string? text) =>
            string.IsNullOrEmpty(text) ? string.Empty : text!.Replace("<", SafeTagOpen);
    }
}
