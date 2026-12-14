#nullable enable
using System;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading.Tasks;
using XC.Protocol.Models;

namespace XC.Core.Errors
{
    /// <summary>Structured XC client error codes displayed in error modal popups.</summary>
    public static class XcErrorCode
    {
        // Connection / Server (XC-1xxx)
        /// <summary>REST/HTTP endpoint unreachable (DNS, refused, TLS, offline).</summary>
        public const string ServerUnreachable = "XC-1001";

        /// <summary>Connection or health check timed out.</summary>
        public const string ConnectionTimedOut = "XC-1002";

        /// <summary>Active server connection dropped unexpectedly.</summary>
        public const string ConnectionLost = "XC-1003";

        /// <summary>Server shut down or restarted.</summary>
        public const string ServerShutdown = "XC-1004";

        /// <summary>Client and server protocol versions do not match.</summary>
        public const string ProtocolMismatch = "XC-1005";

        /// <summary>ENet UDP transport blocked or unreachable.</summary>
        public const string EnetBlocked = "XC-1006";

        /// <summary>Server at maximum capacity.</summary>
        public const string ServerFull = "XC-1007";

        // Room / Moderation (XC-2xxx)
        /// <summary>Requested room code does not exist.</summary>
        public const string RoomNotFound = "XC-2001";

        /// <summary>Target lobby is full.</summary>
        public const string RoomFull = "XC-2002";

        /// <summary>Player was kicked by the room host.</summary>
        public const string KickedByHost = "XC-2003";

        /// <summary>Player was banned by the room host.</summary>
        public const string BannedByHost = "XC-2004";

        /// <summary>Session replaced by another connection with the same account.</summary>
        public const string SessionReplaced = "XC-2005";

        /// <summary>One or more installed mods are forbidden by the room.</summary>
        public const string ForbiddenMods = "XC-2006";

        // Maps / Gameplay (XC-3xxx)
        /// <summary>Downloading a beatmap failed.</summary>
        public const string MapDownloadFailed = "XC-3001";

        /// <summary>Required custom-map mods are missing locally.</summary>
        public const string MissingRequiredMods = "XC-3002";

        // Voice Chat (XC-4xxx)
        /// <summary>Voice server could not be reached.</summary>
        public const string VoiceUnreachable = "XC-4001";

        /// <summary>Voice chat connection dropped.</summary>
        public const string VoiceDisconnected = "XC-4002";

        /// <summary>Microphone capture could not be opened.</summary>
        public const string MicrophoneUnavailable = "XC-4003";

        // Fallback (XC-9xxx)
        /// <summary>Unexpected / uncategorized error.</summary>
        public const string Unexpected = "XC-9000";
    }

    /// <summary>Structured error notification payload for <see cref="IXcErrorNotifier"/>.</summary>
    public sealed class XcErrorNotice
    {
        /// <summary>Creates a structured error notice.</summary>
        public XcErrorNotice(
            string code,
            string title,
            string message,
            string? hint = null,
            bool critical = false)
        {
            Code = code;
            Title = title;
            Message = message;
            Hint = hint;
            Critical = critical;
        }

        /// <summary>Structured code such as <c>XC-1003</c>.</summary>
        public string Code { get; }

        /// <summary>Short dialog title.</summary>
        public string Title { get; }

        /// <summary>Human-readable error explanation.</summary>
        public string Message { get; }

        /// <summary>Optional recovery hint shown in an outlined callout box.</summary>
        public string? Hint { get; }

        /// <summary>Critical notices bypass global cross-code rate limits and queue while in gameplay.</summary>
        public bool Critical { get; }
    }

    /// <summary>Maps protocol errors and exceptions to clean <see cref="XcErrorNotice"/> instances.</summary>
    public static class XcErrorCatalog
    {
        /// <summary>Maps a server <see cref="ErrorCode"/> to a structured user-facing error notice.</summary>
        public static XcErrorNotice FromServerError(ErrorCode code, string? serverMessage)
        {
            string msg = string.IsNullOrWhiteSpace(serverMessage) ? string.Empty : serverMessage!.Trim();

            if (msg.IndexOf("shutdown", StringComparison.OrdinalIgnoreCase) >= 0
                || msg.IndexOf("shutting down", StringComparison.OrdinalIgnoreCase) >= 0
                || msg.IndexOf("restarting", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new XcErrorNotice(
                    XcErrorCode.ServerShutdown,
                    "Server Shutdown",
                    string.IsNullOrEmpty(msg) ? "The XC server is shutting down or restarting." : msg,
                    "Wait a few seconds and reconnect once the server is back online.",
                    critical: true);
            }

            return code switch
            {
                ErrorCode.IncompatibleProtocol => new XcErrorNotice(
                    XcErrorCode.ProtocolMismatch,
                    "Update Required",
                    string.IsNullOrEmpty(msg) ? "Your XC mod version does not match the server protocol." : msg,
                    "Update XC-BeatSaber to the latest compatible release.",
                    critical: true),
                ErrorCode.ServerFull => new XcErrorNotice(
                    XcErrorCode.ServerFull,
                    "Server Full",
                    string.IsNullOrEmpty(msg) ? "The XC server has reached its maximum capacity." : msg,
                    "Try again shortly or switch to another XC server.",
                    critical: false),
                ErrorCode.RoomNotFound => new XcErrorNotice(
                    XcErrorCode.RoomNotFound,
                    "Room Not Found",
                    string.IsNullOrEmpty(msg) ? "No active lobby matches that room code." : msg,
                    "Double-check the room code or browse open rooms in Server Browser.",
                    critical: false),
                ErrorCode.RoomFull => new XcErrorNotice(
                    XcErrorCode.RoomFull,
                    "Room Full",
                    string.IsNullOrEmpty(msg) ? "This lobby is already at its player limit." : msg,
                    "Try joining another lobby or create a new server.",
                    critical: false),
                ErrorCode.Kicked => new XcErrorNotice(
                    XcErrorCode.KickedByHost,
                    "Kicked by Host",
                    string.IsNullOrEmpty(msg) ? "You were removed from the lobby by the host." : msg,
                    null,
                    critical: true),
                ErrorCode.Banned => new XcErrorNotice(
                    XcErrorCode.BannedByHost,
                    "Banned from Room",
                    string.IsNullOrEmpty(msg) ? "You were banned from this lobby by the host." : msg,
                    null,
                    critical: true),
                ErrorCode.Replaced => new XcErrorNotice(
                    XcErrorCode.SessionReplaced,
                    "Session Replaced",
                    string.IsNullOrEmpty(msg) ? "Another device signed in with your account." : msg,
                    "Only one active session per account is allowed at a time.",
                    critical: true),
                ErrorCode.Timeout => new XcErrorNotice(
                    XcErrorCode.ConnectionTimedOut,
                    "Connection Timed Out",
                    string.IsNullOrEmpty(msg) ? "Lost contact with the server (20s health check timeout)." : msg,
                    "Check your Wi-Fi / internet connection and try reconnecting.",
                    critical: true),
                ErrorCode.ForbiddenMods => new XcErrorNotice(
                    XcErrorCode.ForbiddenMods,
                    "Blocked Mods Active",
                    string.IsNullOrEmpty(msg) ? "One or more installed mods are disallowed by this room." : msg,
                    "Disable the blocked mod or ask the host to update room rules.",
                    critical: false),
                _ => new XcErrorNotice(
                    XcErrorCode.Unexpected,
                    "Server Error",
                    string.IsNullOrEmpty(msg) ? $"The server reported an error ({code})." : msg,
                    null,
                    critical: false),
            };
        }

        /// <summary>Maps an exception or connection failure to a structured notice.</summary>
        public static XcErrorNotice FromException(Exception ex, bool isVoice = false)
        {
            Exception root = ex is AggregateException agg && agg.InnerException != null ? agg.InnerException : ex;
            while (root.InnerException != null)
            {
                root = root.InnerException;
            }

            if (root.Message.IndexOf("protocol", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new XcErrorNotice(
                    XcErrorCode.ProtocolMismatch,
                    "Protocol Mismatch",
                    root.Message,
                    "Update your XC mod so client and server versions match.",
                    critical: true);
            }

            if (root is TaskCanceledException || root is TimeoutException
                || root.Message.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new XcErrorNotice(
                    XcErrorCode.ConnectionTimedOut,
                    isVoice ? "Voice Connection Timed Out" : "Connection Timed Out",
                    "The server did not respond in time.",
                    "Check the server address in Settings and verify the server is online.",
                    critical: !isVoice);
            }

            if (root is HttpRequestException || root is SocketException)
            {
                return new XcErrorNotice(
                    isVoice ? XcErrorCode.VoiceUnreachable : XcErrorCode.ServerUnreachable,
                    isVoice ? "Voice Server Unreachable" : "Server Unreachable",
                    $"Could not connect to the XC server: {root.Message}",
                    "Verify your internet connection and the Server Host / Port in XC Settings.",
                    critical: !isVoice);
            }

            return new XcErrorNotice(
                isVoice ? XcErrorCode.VoiceDisconnected : XcErrorCode.Unexpected,
                isVoice ? "Voice Chat Error" : "Connection Error",
                root.Message,
                null,
                critical: false);
        }

        /// <summary>Builds a connection-lost notice (e.g. unexpected ENet drop or server shutdown).</summary>
        public static XcErrorNotice ConnectionLost(string? detail = null, bool isVoice = false)
        {
            if (!string.IsNullOrWhiteSpace(detail)
                && (detail!.IndexOf("shutdown", StringComparison.OrdinalIgnoreCase) >= 0
                    || detail.IndexOf("restart", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                return new XcErrorNotice(
                    XcErrorCode.ServerShutdown,
                    "Server Shutdown",
                    detail,
                    "Wait a moment and reconnect once the server restarts.",
                    critical: true);
            }

            if (!string.IsNullOrWhiteSpace(detail)
                && detail!.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return new XcErrorNotice(
                    XcErrorCode.ConnectionTimedOut,
                    isVoice ? "Voice Timed Out" : "Connection Timed Out",
                    detail,
                    "Check your network connection or firewall (UDP/ENet).",
                    critical: !isVoice);
            }

            return new XcErrorNotice(
                isVoice ? XcErrorCode.VoiceDisconnected : XcErrorCode.ConnectionLost,
                isVoice ? "Voice Connection Lost" : "Connection Lost",
                string.IsNullOrWhiteSpace(detail)
                    ? "The connection to the XC server was unexpectedly closed."
                    : detail!,
                "Check the live REST / ENet status dots and try reconnecting.",
                critical: !isVoice);
        }
    }
}
