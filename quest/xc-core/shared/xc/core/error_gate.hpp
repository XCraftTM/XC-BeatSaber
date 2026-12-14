#pragma once

#include <algorithm>
#include <cctype>
#include <cmath>
#include <limits>
#include <string>
#include <string_view>
#include <unordered_map>

#include "xc/protocol/models.hpp"

namespace xc::core {

/// Structured XC client error codes displayed in error modal popups (1:1 parity with PC XC.Core.Errors.XcErrorCode).
namespace XcErrorCode {
inline constexpr const char* kServerUnreachable = "XC-1001";
inline constexpr const char* kConnectionTimedOut = "XC-1002";
inline constexpr const char* kConnectionLost = "XC-1003";
inline constexpr const char* kServerShutdown = "XC-1004";
inline constexpr const char* kProtocolMismatch = "XC-1005";
inline constexpr const char* kEnetBlocked = "XC-1006";
inline constexpr const char* kServerFull = "XC-1007";

inline constexpr const char* kRoomNotFound = "XC-2001";
inline constexpr const char* kRoomFull = "XC-2002";
inline constexpr const char* kKickedByHost = "XC-2003";
inline constexpr const char* kBannedByHost = "XC-2004";
inline constexpr const char* kSessionReplaced = "XC-2005";
inline constexpr const char* kForbiddenMods = "XC-2006";

inline constexpr const char* kMapDownloadFailed = "XC-3001";
inline constexpr const char* kMissingRequiredMods = "XC-3002";

inline constexpr const char* kVoiceUnreachable = "XC-4001";
inline constexpr const char* kVoiceDisconnected = "XC-4002";
inline constexpr const char* kMicrophoneUnavailable = "XC-4003";

inline constexpr const char* kUnexpected = "XC-9000";
}  // namespace XcErrorCode

/// Structured error notification payload for error modal popups.
struct XcErrorNotice {
    std::string code = XcErrorCode::kUnexpected;
    std::string title;
    std::string message;
    std::string hint;
    bool critical = false;
};

/// Pure anti-spam rate limiter for XC error modal popups (zero Unity/Android dependencies so it
/// can be ASan/UBSan-tested directly on Linux). Mirrors PC XC.Core.Errors.XcErrorGate 1:1.
class XcErrorGate {
public:
    explicit XcErrorGate(double perCodeCooldownSec = 20.0, double globalCooldownSec = 8.0) noexcept
        : perCodeCooldownSec_(perCodeCooldownSec < 0.0 ? 0.0 : perCodeCooldownSec),
          globalCooldownSec_(globalCooldownSec < 0.0 ? 0.0 : globalCooldownSec) {}

    bool isModalOpen() const noexcept { return modalOpen_; }
    int suppressedWhileOpen() const noexcept { return suppressedWhileOpen_; }

    bool tryAcquire(std::string_view errorCode, double nowSec, bool critical = false) {
        std::string key = normalizeKey(errorCode);
        if (modalOpen_) {
            ++suppressedWhileOpen_;
            return false;
        }
        auto it = lastShownByCode_.find(key);
        if (it != lastShownByCode_.end() && (nowSec - it->second) < perCodeCooldownSec_) {
            return false;
        }
        if (!critical && (nowSec - lastGlobalShownSec_) < globalCooldownSec_) {
            return false;
        }
        modalOpen_ = true;
        suppressedWhileOpen_ = 0;
        lastShownByCode_[key] = nowSec;
        lastGlobalShownSec_ = nowSec;
        return true;
    }

    void releaseModal() noexcept {
        modalOpen_ = false;
        suppressedWhileOpen_ = 0;
    }

    void reset() noexcept {
        modalOpen_ = false;
        suppressedWhileOpen_ = 0;
        lastGlobalShownSec_ = -std::numeric_limits<double>::infinity();
        lastShownByCode_.clear();
    }

private:
    static std::string normalizeKey(std::string_view raw) {
        std::string out;
        out.reserve(raw.size());
        for (unsigned char c : raw) {
            if (!std::isspace(c)) {
                out.push_back(static_cast<char>(std::toupper(c)));
            }
        }
        return out.empty() ? std::string(XcErrorCode::kUnexpected) : out;
    }

    double perCodeCooldownSec_ = 20.0;
    double globalCooldownSec_ = 8.0;
    std::unordered_map<std::string, double> lastShownByCode_;
    double lastGlobalShownSec_ = -std::numeric_limits<double>::infinity();
    bool modalOpen_ = false;
    int suppressedWhileOpen_ = 0;
};

/// Maps protocol errors and transport messages to structured XcErrorNotice instances (1:1 parity with PC).
namespace XcErrorCatalog {

inline bool containsInsensitive(std::string_view haystack, std::string_view needle) noexcept {
    if (needle.empty() || haystack.size() < needle.size()) return false;
    auto it = std::search(haystack.begin(), haystack.end(), needle.begin(), needle.end(),
                          [](char a, char b) {
                              return std::tolower(static_cast<unsigned char>(a)) ==
                                     std::tolower(static_cast<unsigned char>(b));
                          });
    return it != haystack.end();
}

inline std::string trimCopy(std::string_view s) {
    size_t b = 0;
    while (b < s.size() && std::isspace(static_cast<unsigned char>(s[b]))) ++b;
    size_t e = s.size();
    while (e > b && std::isspace(static_cast<unsigned char>(s[e - 1]))) --e;
    return std::string(s.substr(b, e - b));
}

inline XcErrorNotice fromServerError(xc::protocol::ErrorCode code, std::string_view serverMessage) {
    std::string msg = trimCopy(serverMessage);

    if (containsInsensitive(msg, "shutdown") ||
        containsInsensitive(msg, "shutting down") ||
        containsInsensitive(msg, "restarting")) {
        return {XcErrorCode::kServerShutdown,
                "Server Shutdown",
                msg.empty() ? "The XC server is shutting down or restarting." : msg,
                "Wait a few seconds and reconnect once the server is back online.",
                true};
    }

    switch (code) {
        case xc::protocol::ErrorCode::IncompatibleProtocol:
            return {XcErrorCode::kProtocolMismatch,
                    "Update Required",
                    msg.empty() ? "Your XC mod version does not match the server protocol." : msg,
                    "Update XC-BeatSaber to the latest compatible release.",
                    true};
        case xc::protocol::ErrorCode::ServerFull:
            return {XcErrorCode::kServerFull,
                    "Server Full",
                    msg.empty() ? "The XC server has reached its maximum capacity." : msg,
                    "Try again shortly or switch to another XC server.",
                    false};
        case xc::protocol::ErrorCode::RoomNotFound:
            return {XcErrorCode::kRoomNotFound,
                    "Room Not Found",
                    msg.empty() ? "No active lobby matches that room code." : msg,
                    "Double-check the room code or browse open rooms in Server Browser.",
                    false};
        case xc::protocol::ErrorCode::RoomFull:
            return {XcErrorCode::kRoomFull,
                    "Room Full",
                    msg.empty() ? "This lobby is already at its player limit." : msg,
                    "Try joining another lobby or create a new server.",
                    false};
        case xc::protocol::ErrorCode::Kicked:
            return {XcErrorCode::kKickedByHost,
                    "Kicked by Host",
                    msg.empty() ? "You were removed from the lobby by the host." : msg,
                    "",
                    true};
        case xc::protocol::ErrorCode::Banned:
            return {XcErrorCode::kBannedByHost,
                    "Banned from Room",
                    msg.empty() ? "You were banned from this lobby by the host." : msg,
                    "",
                    true};
        case xc::protocol::ErrorCode::Replaced:
            return {XcErrorCode::kSessionReplaced,
                    "Session Replaced",
                    msg.empty() ? "Another device signed in with your account." : msg,
                    "Only one active session per account is allowed at a time.",
                    true};
        case xc::protocol::ErrorCode::Timeout:
            return {XcErrorCode::kConnectionTimedOut,
                    "Connection Timed Out",
                    msg.empty() ? "Lost contact with the server (20s health check timeout)." : msg,
                    "Check your Wi-Fi / internet connection and try reconnecting.",
                    true};
        case xc::protocol::ErrorCode::ForbiddenMods:
            return {XcErrorCode::kForbiddenMods,
                    "Blocked Mods Active",
                    msg.empty() ? "One or more installed mods are disallowed by this room." : msg,
                    "Disable the blocked mod or ask the host to update room rules.",
                    false};
        default:
            return {XcErrorCode::kUnexpected,
                    "Server Error",
                    msg.empty() ? ("The server reported an error (" + std::to_string(static_cast<int>(code)) + ").") : msg,
                    "",
                    false};
    }
}

inline XcErrorNotice fromMessage(std::string_view detail, bool isVoice = false) {
    std::string msg = trimCopy(detail);
    if (containsInsensitive(msg, "protocol")) {
        return {XcErrorCode::kProtocolMismatch,
                "Protocol Mismatch",
                msg.empty() ? "Client and server protocol versions do not match." : msg,
                "Update your XC mod so client and server versions match.",
                true};
    }
    if (containsInsensitive(msg, "shutdown") || containsInsensitive(msg, "restart")) {
        return {XcErrorCode::kServerShutdown,
                "Server Shutdown",
                msg.empty() ? "The XC server is shutting down or restarting." : msg,
                "Wait a moment and reconnect once the server restarts.",
                true};
    }
    if (containsInsensitive(msg, "timed out") || containsInsensitive(msg, "timeout")) {
        return {XcErrorCode::kConnectionTimedOut,
                isVoice ? "Voice Connection Timed Out" : "Connection Timed Out",
                msg.empty() ? "The server did not respond in time." : msg,
                "Check the server address in Settings and verify the server is online.",
                !isVoice};
    }
    if (containsInsensitive(msg, "unreachable") || containsInsensitive(msg, "resolve") ||
        containsInsensitive(msg, "refused") || containsInsensitive(msg, "connect") ||
        containsInsensitive(msg, "dns") || containsInsensitive(msg, "http")) {
        return {isVoice ? XcErrorCode::kVoiceUnreachable : XcErrorCode::kServerUnreachable,
                isVoice ? "Voice Server Unreachable" : "Server Unreachable",
                msg.empty() ? "Could not reach the XC server." : msg,
                "Verify your internet connection and the Server URL in XC Settings.",
                !isVoice};
    }
    return {isVoice ? XcErrorCode::kVoiceDisconnected : XcErrorCode::kUnexpected,
            isVoice ? "Voice Chat Error" : "Connection Error",
            msg.empty() ? "An unexpected connection error occurred." : msg,
            "",
            false};
}

inline XcErrorNotice connectionLost(std::string_view detail = "", bool isVoice = false) {
    std::string msg = trimCopy(detail);
    if (containsInsensitive(msg, "shutdown") || containsInsensitive(msg, "restart")) {
        return {XcErrorCode::kServerShutdown,
                "Server Shutdown",
                msg,
                "Wait a moment and reconnect once the server restarts.",
                true};
    }
    if (containsInsensitive(msg, "timed out") || containsInsensitive(msg, "timeout")) {
        return {XcErrorCode::kConnectionTimedOut,
                isVoice ? "Voice Timed Out" : "Connection Timed Out",
                msg,
                "Check your Wi-Fi connection or firewall (UDP/ENet).",
                !isVoice};
    }
    return {isVoice ? XcErrorCode::kVoiceDisconnected : XcErrorCode::kConnectionLost,
            isVoice ? "Voice Connection Lost" : "Connection Lost",
            msg.empty() ? "The connection to the XC server was unexpectedly closed." : msg,
            "Check the live REST / ENet status dots and try reconnecting.",
            !isVoice};
}

}  // namespace XcErrorCatalog
}  // namespace xc::core
