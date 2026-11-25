#nullable enable
namespace XC.Core.UI
{
    /// <summary>XC "Aqua" theme colors (PLAN.md §3.2), as BSML/TextMeshPro hex strings.</summary>
    public static class XcTheme
    {
        /// <summary>Main accent color.</summary>
        public const string AquaHex = "#00E5FF";

        /// <summary>Color for errors.</summary>
        public const string ErrorHex = "#FF5A5A";

        /// <summary>Color for disabled/secondary text.</summary>
        public const string MutedHex = "#9AA5AD";

        /// <summary>Wraps text in a TextMeshPro color tag.</summary>
        public static string Colored(string text, string hex) => $"<color={hex}>{text}</color>";
    }
}
