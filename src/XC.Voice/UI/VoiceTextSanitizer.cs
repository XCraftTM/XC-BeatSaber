#nullable enable
using System.Text;

namespace XC.Voice.UI
{
    /// <summary>Escapes TextMeshPro rich-text tags so peer names and error messages render literally.</summary>
    internal static class VoiceTextSanitizer
    {
        public static string EscapeRichText(string? value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            if (value!.IndexOf('<') < 0 && value.IndexOf('>') < 0)
            {
                return value;
            }

            var sb = new StringBuilder(value.Length + 8);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '<')
                {
                    sb.Append("<noparse><</noparse>");
                }
                else if (c == '>')
                {
                    sb.Append("<noparse>></noparse>");
                }
                else
                {
                    sb.Append(c);
                }
            }

            return sb.ToString();
        }
    }
}
