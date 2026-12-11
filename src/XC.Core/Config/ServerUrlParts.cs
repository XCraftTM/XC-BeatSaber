#nullable enable
using System;
using System.Text;

namespace XC.Core.Config
{
    /// <summary>
    /// Splits and recombines REST server URLs (e.g. <c>https://xcbsmp.xcrafttm.dev</c> or <c>http://127.0.0.1:5180</c>) into
    /// Protocol (<c>http</c> / <c>https</c>), Host, and Port so VR users can edit each part cleanly
    /// while keeping the single <c>ServerUrl</c> field in JSON configs backwards-compatible.
    /// </summary>
    public static class ServerUrlParts
    {
        /// <summary>Plain HTTP scheme.</summary>
        public const string Http = "http";

        /// <summary>TLS HTTPS scheme.</summary>
        public const string Https = "https";

        /// <summary>Selectable protocols for settings dropdowns.</summary>
        public static readonly string[] Protocols = { Http, Https };

        /// <summary>Parses a server URL into (protocol, host, port). Port is empty if omitted.</summary>
        public static (string Protocol, string Host, string Port) Parse(string? rawUrl)
        {
            string trimmed = (rawUrl ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                return Parse(CoreConfig.DefaultServerUrl);
            }

            if (Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri)
                && (string.Equals(uri.Scheme, Http, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(uri.Scheme, Https, StringComparison.OrdinalIgnoreCase)))
            {
                string protocol = string.Equals(uri.Scheme, Https, StringComparison.OrdinalIgnoreCase) ? Https : Http;
                string host = uri.Host;
                string port = HasExplicitPort(trimmed, uri) ? uri.Port.ToString() : string.Empty;
                return (protocol, host, port);
            }

            // Handle partial strings without scheme (e.g. "xcbsmp.xcrafttm.dev" or "127.0.0.1:5180").
            if (Uri.TryCreate(Http + "://" + trimmed, UriKind.Absolute, out Uri? fallback))
            {
                string port = HasExplicitPort(Http + "://" + trimmed, fallback) ? fallback.Port.ToString() : string.Empty;
                return (Http, fallback.Host, port);
            }

            return (Http, trimmed, string.Empty);
        }

        /// <summary>Combines protocol, host, and optional port into a normalized REST base URL.</summary>
        public static string Combine(string? protocol, string? host, string? port)
        {
            string scheme = string.Equals((protocol ?? string.Empty).Trim(), Https, StringComparison.OrdinalIgnoreCase)
                ? Https
                : Http;

            string cleanHost = (host ?? string.Empty).Trim();
            string cleanPort = SanitizePort(port);

            // If someone pasted a full URL into the Host field, extract scheme/host/port gracefully.
            if (cleanHost.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || cleanHost.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                (string parsedScheme, string parsedHost, string parsedPort) = Parse(cleanHost);
                scheme = parsedScheme;
                cleanHost = parsedHost;
                if (cleanPort.Length == 0)
                {
                    cleanPort = parsedPort;
                }
            }
            else if (cleanHost.Contains(":") && !cleanHost.StartsWith("[", StringComparison.Ordinal))
            {
                int colon = cleanHost.LastIndexOf(':');
                string maybePort = SanitizePort(cleanHost.Substring(colon + 1));
                if (maybePort.Length > 0)
                {
                    cleanHost = cleanHost.Substring(0, colon).Trim();
                    if (cleanPort.Length == 0)
                    {
                        cleanPort = maybePort;
                    }
                }
            }

            cleanHost = cleanHost.TrimEnd('/');
            if (cleanHost.Length == 0)
            {
                return CoreConfig.DefaultServerUrl;
            }

            return cleanPort.Length > 0
                ? $"{scheme}://{cleanHost}:{cleanPort}"
                : $"{scheme}://{cleanHost}";
        }

        private static bool HasExplicitPort(string fullUrl, Uri uri)
        {
            int schemeEnd = fullUrl.IndexOf("://", StringComparison.Ordinal);
            if (schemeEnd < 0)
            {
                return false;
            }

            string authority = fullUrl.Substring(schemeEnd + 3);
            int slash = authority.IndexOf('/');
            if (slash >= 0)
            {
                authority = authority.Substring(0, slash);
            }

            int colon = authority.LastIndexOf(':');
            return colon >= 0 && !authority.EndsWith("]", StringComparison.Ordinal) && uri.Port > 0;
        }

        private static string SanitizePort(string? rawPort)
        {
            if (string.IsNullOrWhiteSpace(rawPort))
            {
                return string.Empty;
            }

            var sb = new StringBuilder(5);
            for (int i = 0; i < rawPort!.Length; i++)
            {
                if (char.IsDigit(rawPort[i]))
                {
                    sb.Append(rawPort[i]);
                }
            }

            if (int.TryParse(sb.ToString(), out int port) && port >= 1 && port <= 65535)
            {
                return port.ToString();
            }

            return string.Empty;
        }
    }
}
