#include "xc/multiplayer/multiplayer_config.hpp"

#include <algorithm>
#include <cctype>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <sstream>

namespace xc::multiplayer {
namespace {

std::string trim(std::string s) {
    auto notSpace = [](unsigned char ch) { return !std::isspace(ch); };
    s.erase(s.begin(), std::find_if(s.begin(), s.end(), notSpace));
    s.erase(std::find_if(s.rbegin(), s.rend(), notSpace).base(), s.end());
    return s;
}

std::string escapeJson(const std::string& input) {
    std::string out;
    out.reserve(input.size() + 8);
    for (unsigned char c : input) {
        switch (c) {
            case '"': out += "\\\""; break;
            case '\\': out += "\\\\"; break;
            case '\b': out += "\\b"; break;
            case '\f': out += "\\f"; break;
            case '\n': out += "\\n"; break;
            case '\r': out += "\\r"; break;
            case '\t': out += "\\t"; break;
            default:
                if (c < 0x20) {
                    char buf[8];
                    std::snprintf(buf, sizeof(buf), "\\u%04x", static_cast<unsigned>(c));
                    out += buf;
                } else {
                    out.push_back(static_cast<char>(c));
                }
                break;
        }
    }
    return out;
}

struct JsonCursor {
    const std::string& s;
    std::size_t pos = 0;

    void skipWs() {
        while (pos < s.size() && std::isspace(static_cast<unsigned char>(s[pos]))) {
            ++pos;
        }
    }

    bool consume(char expected) {
        skipWs();
        if (pos < s.size() && s[pos] == expected) {
            ++pos;
            return true;
        }
        return false;
    }

    bool parseString(std::string& out) {
        skipWs();
        if (pos >= s.size() || s[pos] != '"') {
            return false;
        }
        ++pos;
        out.clear();
        while (pos < s.size()) {
            char c = s[pos++];
            if (c == '"') {
                return true;
            }
            if (c == '\\') {
                if (pos >= s.size()) return false;
                char esc = s[pos++];
                switch (esc) {
                    case '"': out.push_back('"'); break;
                    case '\\': out.push_back('\\'); break;
                    case '/': out.push_back('/'); break;
                    case 'b': out.push_back('\b'); break;
                    case 'f': out.push_back('\f'); break;
                    case 'n': out.push_back('\n'); break;
                    case 'r': out.push_back('\r'); break;
                    case 't': out.push_back('\t'); break;
                    case 'u': {
                        if (pos + 4 > s.size()) return false;
                        unsigned code = 0;
                        for (int i = 0; i < 4; ++i) {
                            char h = s[pos++];
                            code <<= 4;
                            if (h >= '0' && h <= '9') code |= static_cast<unsigned>(h - '0');
                            else if (h >= 'a' && h <= 'f') code |= static_cast<unsigned>(h - 'a' + 10);
                            else if (h >= 'A' && h <= 'F') code |= static_cast<unsigned>(h - 'A' + 10);
                            else return false;
                        }
                        if (code < 0x80) {
                            out.push_back(static_cast<char>(code));
                        } else if (code < 0x800) {
                            out.push_back(static_cast<char>(0xC0 | (code >> 6)));
                            out.push_back(static_cast<char>(0x80 | (code & 0x3F)));
                        } else {
                            out.push_back(static_cast<char>(0xE0 | (code >> 12)));
                            out.push_back(static_cast<char>(0x80 | ((code >> 6) & 0x3F)));
                            out.push_back(static_cast<char>(0x80 | (code & 0x3F)));
                        }
                        break;
                    }
                    default:
                        return false;
                }
            } else if (static_cast<unsigned char>(c) < 0x20) {
                return false;
            } else {
                out.push_back(c);
            }
        }
        return false;
    }

    bool parseBool(bool& out) {
        skipWs();
        if (s.compare(pos, 4, "true") == 0) {
            pos += 4;
            out = true;
            return true;
        }
        if (s.compare(pos, 5, "false") == 0) {
            pos += 5;
            out = false;
            return true;
        }
        return false;
    }

    bool parseNumber(double& out) {
        skipWs();
        if (pos >= s.size()) return false;
        const char* start = s.c_str() + pos;
        char* end = nullptr;
        double val = std::strtod(start, &end);
        if (end == start || !std::isfinite(val)) {
            return false;
        }
        pos = static_cast<std::size_t>(end - s.c_str());
        out = val;
        return true;
    }

    bool skipValue(int depth = 0) {
        if (depth > 16) return false;
        skipWs();
        if (pos >= s.size()) return false;
        char c = s[pos];
        if (c == '"') {
            std::string dummy;
            return parseString(dummy);
        }
        if (c == '{') {
            ++pos;
            if (consume('}')) return true;
            while (pos < s.size()) {
                std::string key;
                if (!parseString(key) || !consume(':') || !skipValue(depth + 1)) return false;
                if (consume('}')) return true;
                if (!consume(',')) return false;
            }
            return false;
        }
        if (c == '[') {
            ++pos;
            if (consume(']')) return true;
            while (pos < s.size()) {
                if (!skipValue(depth + 1)) return false;
                if (consume(']')) return true;
                if (!consume(',')) return false;
            }
            return false;
        }
        if (s.compare(pos, 4, "true") == 0) {
            pos += 4;
            return true;
        }
        if (s.compare(pos, 5, "false") == 0) {
            pos += 5;
            return true;
        }
        if (s.compare(pos, 4, "null") == 0) {
            pos += 4;
            return true;
        }
        double num = 0.0;
        return parseNumber(num);
    }
};

}  // namespace

void MultiplayerConfig::sanitize() noexcept {
    try {
        std::string trimmed = trim(serverUrl);
        xc::core::ParsedServerUrl parsed;
        if (trimmed.empty() || !xc::core::parseServerUrl(trimmed, parsed)) {
            serverUrl = xc::core::kDefaultServerUrl;
        } else {
            serverUrl = std::move(trimmed);
        }
    } catch (...) {
        serverUrl = xc::core::kDefaultServerUrl;
    }

    scoreSendRateHz = std::clamp(scoreSendRateHz, 1, 20);
    poseSendRateHz = std::clamp(poseSendRateHz, 5, 60);

    if (!std::isfinite(jumpInLoadBufferSec)) jumpInLoadBufferSec = 1.5f;
    jumpInLoadBufferSec = std::clamp(jumpInLoadBufferSec, 0.0f, 30.0f);

    if (!std::isfinite(replayDelaySec)) replayDelaySec = 0.35f;
    replayDelaySec = std::clamp(replayDelaySec, 0.0f, 5.0f);

    if (!std::isfinite(lobbyMusicVolume)) lobbyMusicVolume = 0.8f;
    lobbyMusicVolume = std::clamp(lobbyMusicVolume, 0.0f, 1.0f);

    if (static_cast<uint8_t>(spectateView) > static_cast<uint8_t>(SpectateViewMode::Pov)) {
        spectateView = SpectateViewMode::FromRight;
    }

    quickPlayDifficulties = static_cast<uint8_t>(quickPlayDifficulties & 0x1Fu);
}

MultiplayerConfig loadMultiplayerConfig(const std::string& filePath) noexcept {
    MultiplayerConfig defaults;
    try {
        std::ifstream in(filePath, std::ios::binary);
        if (!in.is_open()) {
            return defaults;
        }
        std::ostringstream ss;
        ss << in.rdbuf();
        std::string text = ss.str();
        if (text.empty() || text.size() > 64 * 1024) {
            return defaults;
        }

        JsonCursor cur{text, 0};
        if (!cur.consume('{')) {
            return defaults;
        }

        MultiplayerConfig parsed;
        if (!cur.consume('}')) {
            while (cur.pos < text.size()) {
                std::string key;
                if (!cur.parseString(key) || !cur.consume(':')) {
                    return defaults;
                }

                if (key == "ServerUrl" || key == "serverUrl") {
                    std::string val;
                    if (cur.parseString(val)) {
                        parsed.serverUrl = std::move(val);
                    } else if (!cur.skipValue()) {
                        return defaults;
                    }
                } else if (key == "ScoreSendRateHz" || key == "scoreSendRateHz") {
                    double num = 0.0;
                    if (cur.parseNumber(num)) {
                        parsed.scoreSendRateHz = static_cast<int>(std::lround(num));
                    } else if (!cur.skipValue()) {
                        return defaults;
                    }
                } else if (key == "JumpInLoadBufferSec" || key == "jumpInLoadBufferSec") {
                    double num = 0.0;
                    if (cur.parseNumber(num)) {
                        parsed.jumpInLoadBufferSec = static_cast<float>(num);
                    } else if (!cur.skipValue()) {
                        return defaults;
                    }
                } else if (key == "ReplayDelaySec" || key == "replayDelaySec") {
                    double num = 0.0;
                    if (cur.parseNumber(num)) {
                        parsed.replayDelaySec = static_cast<float>(num);
                    } else if (!cur.skipValue()) {
                        return defaults;
                    }
                } else if (key == "LobbyMusicVolume" || key == "lobbyMusicVolume") {
                    double num = 0.0;
                    if (cur.parseNumber(num)) {
                        parsed.lobbyMusicVolume = static_cast<float>(num);
                    } else if (!cur.skipValue()) {
                        return defaults;
                    }
                } else if (key == "PoseSendRateHz" || key == "poseSendRateHz") {
                    double num = 0.0;
                    if (cur.parseNumber(num)) {
                        parsed.poseSendRateHz = static_cast<int>(std::lround(num));
                    } else if (!cur.skipValue()) {
                        return defaults;
                    }
                } else if (key == "ShowAvatars" || key == "showAvatars") {
                    bool b = true;
                    if (cur.parseBool(b)) {
                        parsed.showAvatars = b;
                    } else if (!cur.skipValue()) {
                        return defaults;
                    }
                } else if (key == "ShowOtherPlayersNotes" || key == "showOtherPlayersNotes") {
                    bool b = true;
                    if (cur.parseBool(b)) {
                        parsed.showOtherPlayersNotes = b;
                    } else if (!cur.skipValue()) {
                        return defaults;
                    }
                } else if (key == "ReplaceOnlineButton" || key == "replaceOnlineButton") {
                    bool b = true;
                    if (cur.parseBool(b)) {
                        parsed.replaceOnlineButton = b;
                    } else if (!cur.skipValue()) {
                        return defaults;
                    }
                } else if (key == "SpectateView" || key == "spectateView") {
                    std::string sv;
                    double num = 0.0;
                    if (cur.parseString(sv)) {
                        std::string lower;
                        lower.reserve(sv.size());
                        for (char ch : sv) {
                            lower.push_back(static_cast<char>(std::tolower(static_cast<unsigned char>(ch))));
                        }
                        if (lower == "fromleft" || lower == "from left" || lower == "left") {
                            parsed.spectateView = SpectateViewMode::FromLeft;
                        } else if (lower == "behind" || lower == "back") {
                            parsed.spectateView = SpectateViewMode::Behind;
                        } else if (lower == "pov" || lower == "firstperson" || lower == "first person") {
                            parsed.spectateView = SpectateViewMode::Pov;
                        } else {
                            parsed.spectateView = SpectateViewMode::FromRight;
                        }
                    } else if (cur.parseNumber(num)) {
                        long v = std::lround(num);
                        if (v == 1) {
                            parsed.spectateView = SpectateViewMode::FromLeft;
                        } else if (v == 2) {
                            parsed.spectateView = SpectateViewMode::Behind;
                        } else if (v == 3) {
                            parsed.spectateView = SpectateViewMode::Pov;
                        } else {
                            parsed.spectateView = SpectateViewMode::FromRight;
                        }
                    } else if (!cur.skipValue()) {
                        return defaults;
                    }
                } else if (key == "HideSpectateAvatars" || key == "hideSpectateAvatars") {
                    bool b = false;
                    if (cur.parseBool(b)) {
                        parsed.hideSpectateAvatars = b;
                    } else if (!cur.skipValue()) {
                        return defaults;
                    }
                } else if (key == "QuickPlayDifficulties" || key == "quickPlayDifficulties") {
                    double num = 0.0;
                    if (cur.parseNumber(num)) {
                        long v = std::lround(num);
                        if (v >= 0 && v <= 255) {
                            parsed.quickPlayDifficulties = static_cast<uint8_t>(v);
                        }
                    } else if (!cur.skipValue()) {
                        return defaults;
                    }
                } else {
                    if (!cur.skipValue()) {
                        return defaults;
                    }
                }

                if (cur.consume('}')) {
                    break;
                }
                if (!cur.consume(',')) {
                    return defaults;
                }
            }
        }

        cur.skipWs();
        if (cur.pos != text.size()) {
            return defaults;
        }

        // Migrate legacy un-tuned defaults from older XC configs to the snappier timings
        // (1:1 parity with PC MultiplayerSession.cs).
        if (std::fabs(parsed.jumpInLoadBufferSec - 6.0f) < 0.01f) {
            parsed.jumpInLoadBufferSec = 1.5f;
        }
        if (std::fabs(parsed.replayDelaySec - 0.75f) < 0.01f) {
            parsed.replayDelaySec = 0.35f;
        }

        parsed.sanitize();
        return parsed;
    } catch (...) {
        return defaults;
    }
}

bool saveMultiplayerConfig(const std::string& filePath, const MultiplayerConfig& config) noexcept {
    try {
        MultiplayerConfig sanitized = config;
        sanitized.sanitize();

        std::filesystem::path target(filePath);
        if (target.has_parent_path()) {
            std::error_code ec;
            std::filesystem::create_directories(target.parent_path(), ec);
        }

        std::filesystem::path tmp = target;
        tmp += ".tmp";

        auto formatFloat = [](float v) {
            char buf[32];
            std::snprintf(buf, sizeof(buf), "%.4g", static_cast<double>(v));
            return std::string(buf);
        };

        std::ostringstream out;
        out << "{\n";
        out << "  \"ServerUrl\": \"" << escapeJson(sanitized.serverUrl) << "\",\n";
        out << "  \"ScoreSendRateHz\": " << sanitized.scoreSendRateHz << ",\n";
        out << "  \"JumpInLoadBufferSec\": " << formatFloat(sanitized.jumpInLoadBufferSec) << ",\n";
        out << "  \"ReplayDelaySec\": " << formatFloat(sanitized.replayDelaySec) << ",\n";
        out << "  \"LobbyMusicVolume\": " << formatFloat(sanitized.lobbyMusicVolume) << ",\n";
        out << "  \"PoseSendRateHz\": " << sanitized.poseSendRateHz << ",\n";
        out << "  \"ShowAvatars\": " << (sanitized.showAvatars ? "true" : "false") << ",\n";
        out << "  \"ShowOtherPlayersNotes\": " << (sanitized.showOtherPlayersNotes ? "true" : "false") << ",\n";
        const char* spectateViewStr = "FromRight";
        if (sanitized.spectateView == SpectateViewMode::FromLeft) {
            spectateViewStr = "FromLeft";
        } else if (sanitized.spectateView == SpectateViewMode::Behind) {
            spectateViewStr = "Behind";
        } else if (sanitized.spectateView == SpectateViewMode::Pov) {
            spectateViewStr = "Pov";
        }
        out << "  \"ReplaceOnlineButton\": " << (sanitized.replaceOnlineButton ? "true" : "false") << ",\n";
        out << "  \"SpectateView\": \"" << spectateViewStr << "\",\n";
        out << "  \"HideSpectateAvatars\": " << (sanitized.hideSpectateAvatars ? "true" : "false") << ",\n";
        out << "  \"QuickPlayDifficulties\": " << static_cast<unsigned>(sanitized.quickPlayDifficulties) << "\n";
        out << "}\n";

        {
            std::ofstream f(tmp, std::ios::binary | std::ios::trunc);
            if (!f.is_open()) {
                return false;
            }
            std::string body = out.str();
            f.write(body.data(), static_cast<std::streamsize>(body.size()));
            f.flush();
            if (!f.good()) {
                return false;
            }
        }

        std::error_code ec;
        std::filesystem::rename(tmp, target, ec);
        if (ec) {
            std::filesystem::remove(tmp, ec);
            return false;
        }
        return true;
    } catch (...) {
        return false;
    }
}

}  // namespace xc::multiplayer
