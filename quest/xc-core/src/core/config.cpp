#include "xc/core/config.hpp"

#include <algorithm>
#include <cctype>
#include <cstdio>
#include <filesystem>
#include <fstream>
#include <sstream>

namespace xc::core {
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

// Minimal, bounds-checked JSON cursor for XC.Core.json so CoreConfig has zero external deps
// and can be ASan/UBSan-tested directly on Linux without RapidJSON/Android headers.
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
                    default: out.push_back(esc); break;
                }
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
        while (pos < s.size() && s[pos] != ',' && s[pos] != '}' && s[pos] != ']' &&
               !std::isspace(static_cast<unsigned char>(s[pos]))) {
            ++pos;
        }
        return true;
    }
};

}  // namespace

std::string normalizeUiTheme(const std::string& rawTheme) noexcept {
    try {
        std::string t = trim(rawTheme);
        std::transform(t.begin(), t.end(), t.begin(),
                       [](unsigned char c) { return static_cast<char>(std::tolower(c)); });
        if (t == "bs-blue" || t == "beat saber blue" || t == "blue") return "bs-blue";
        if (t == "steel-cyan" || t == "steel cyan" || t == "cyan") return "steel-cyan";
        if (t == "saber-red" || t == "saber red" || t == "red") return "saber-red";
        if (t == "emerald" || t == "green") return "emerald";
        if (t == "graphite" || t == "mono" || t == "silver") return "graphite";
    } catch (...) {
    }
    return kDefaultUiTheme;
}

bool parseServerUrl(const std::string& rawUrl, ParsedServerUrl& out) noexcept {
    try {
        std::string trimmed = trim(rawUrl);
        if (trimmed.empty()) {
            return false;
        }

        std::string scheme = "https";
        std::string authority = trimmed;
        auto schemePos = trimmed.find("://");
        if (schemePos != std::string::npos) {
            scheme = trimmed.substr(0, schemePos);
            std::transform(scheme.begin(), scheme.end(), scheme.begin(),
                           [](unsigned char c) { return static_cast<char>(std::tolower(c)); });
            if (scheme != "http" && scheme != "https") {
                return false;
            }
            authority = trimmed.substr(schemePos + 3);
        }

        auto slashPos = authority.find('/');
        if (slashPos != std::string::npos) {
            authority = authority.substr(0, slashPos);
        }
        authority = trim(authority);
        if (authority.empty()) {
            return false;
        }

        std::string host = authority;
        uint16_t port = (scheme == "https") ? 443 : 80;
        bool hasPort = false;

        auto colonPos = authority.rfind(':');
        if (colonPos != std::string::npos && authority.front() != '[') {
            std::string portStr = authority.substr(colonPos + 1);
            host = authority.substr(0, colonPos);
            if (portStr.empty()) {
                return false;
            }
            unsigned long parsed = 0;
            for (char ch : portStr) {
                if (!std::isdigit(static_cast<unsigned char>(ch))) {
                    return false;
                }
                parsed = parsed * 10 + static_cast<unsigned long>(ch - '0');
                if (parsed > 65535) {
                    return false;
                }
            }
            if (parsed == 0) {
                return false;
            }
            port = static_cast<uint16_t>(parsed);
            hasPort = true;
        }

        if (host.empty()) {
            return false;
        }

        out.scheme = std::move(scheme);
        out.host = std::move(host);
        out.httpPort = port;
        out.hasExplicitPort = hasPort;
        return true;
    } catch (...) {
        return false;
    }
}

CoreConfig loadCoreConfig(const std::string& filePath) noexcept {
    CoreConfig cfg;
    try {
        std::ifstream in(filePath, std::ios::binary);
        if (!in.is_open()) {
            return cfg;
        }
        std::ostringstream ss;
        ss << in.rdbuf();
        std::string text = ss.str();
        if (text.size() > 64 * 1024) {
            return cfg;
        }

        JsonCursor cur{text, 0};
        if (!cur.consume('{')) {
            return cfg;
        }
        if (cur.consume('}')) {
            return cfg;
        }

        while (cur.pos < text.size()) {
            std::string key;
            if (!cur.parseString(key) || !cur.consume(':')) {
                return cfg;
            }
            if (key == "ServerUrl" || key == "serverUrl") {
                std::string val;
                if (cur.parseString(val)) {
                    ParsedServerUrl parsed;
                    if (parseServerUrl(val, parsed)) {
                        cfg.serverUrl = trim(val);
                    }
                } else if (!cur.skipValue()) {
                    return cfg;
                }
            } else if (key == "UiTheme" || key == "uiTheme") {
                std::string val;
                if (cur.parseString(val)) {
                    cfg.uiTheme = normalizeUiTheme(val);
                } else if (!cur.skipValue()) {
                    return cfg;
                }
            } else if (key == "SyncVoiceServer" || key == "syncVoiceServer") {
                bool val = true;
                if (cur.parseBool(val)) {
                    cfg.syncVoiceServer = val;
                } else if (!cur.skipValue()) {
                    return cfg;
                }
            } else if (key == "ServerUrlMigrated" || key == "serverUrlMigrated") {
                bool val = false;
                if (cur.parseBool(val)) {
                    cfg.serverUrlMigrated = val;
                } else if (!cur.skipValue()) {
                    return cfg;
                }
            } else if (key == "EnabledModules" || key == "enabledModules") {
                if (cur.consume('{')) {
                    if (!cur.consume('}')) {
                        while (cur.pos < text.size()) {
                            std::string modId;
                            bool enabled = true;
                            if (!cur.parseString(modId) || !cur.consume(':')) {
                                return cfg;
                            }
                            if (cur.parseBool(enabled)) {
                                cfg.enabledModules[modId] = enabled;
                            } else if (!cur.skipValue()) {
                                return cfg;
                            }
                            if (cur.consume('}')) break;
                            if (!cur.consume(',')) return cfg;
                        }
                    }
                } else if (!cur.skipValue()) {
                    return cfg;
                }
            } else {
                if (!cur.skipValue()) {
                    return cfg;
                }
            }

            if (cur.consume('}')) {
                break;
            }
            if (!cur.consume(',')) {
                break;
            }
        }
    } catch (...) {
        return CoreConfig{};
    }
    return cfg;
}

bool saveCoreConfig(const std::string& filePath, const CoreConfig& config) noexcept {
    try {
        std::filesystem::path target(filePath);
        if (target.has_parent_path()) {
            std::error_code ec;
            std::filesystem::create_directories(target.parent_path(), ec);
        }

        std::filesystem::path tmp = target;
        tmp += ".tmp";

        std::ostringstream out;
        out << "{\n";
        out << "  \"ServerUrl\": \"" << escapeJson(config.serverUrl.empty() ? std::string(kDefaultServerUrl) : config.serverUrl) << "\",\n";
        out << "  \"UiTheme\": \"" << escapeJson(normalizeUiTheme(config.uiTheme)) << "\",\n";
        out << "  \"SyncVoiceServer\": " << (config.syncVoiceServer ? "true" : "false") << ",\n";
        out << "  \"ServerUrlMigrated\": " << (config.serverUrlMigrated ? "true" : "false") << ",\n";
        out << "  \"EnabledModules\": {";
        bool first = true;
        for (const auto& [modId, enabled] : config.enabledModules) {
            if (!first) out << ",";
            first = false;
            out << "\n    \"" << escapeJson(modId) << "\": " << (enabled ? "true" : "false");
        }
        if (!first) out << "\n  ";
        out << "}\n";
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
        return !ec;
    } catch (...) {
        return false;
    }
}

}  // namespace xc::core
