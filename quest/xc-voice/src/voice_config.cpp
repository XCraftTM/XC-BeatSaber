#include "xc/voice/voice_config.hpp"

#include <algorithm>
#include <cctype>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <locale>
#include <sstream>
#include <vector>

#include "xc/protocol/voice_channel_key.hpp"

namespace xc::voice {
namespace {

std::string trimCopy(std::string s) {
    auto notSpace = [](unsigned char ch) { return !std::isspace(ch); };
    s.erase(s.begin(), std::find_if(s.begin(), s.end(), notSpace));
    s.erase(std::find_if(s.rbegin(), s.rend(), notSpace).base(), s.end());
    return s;
}

float clampFloat(float value, float minVal, float maxVal) noexcept {
    if (std::isnan(value) || std::isinf(value)) {
        return minVal;
    }
    return std::max(minVal, std::min(maxVal, value));
}

std::string toLowerAscii(std::string_view input) {
    std::string out;
    out.reserve(input.size());
    for (unsigned char c : input) {
        out.push_back(static_cast<char>(std::tolower(c)));
    }
    return out;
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

std::string formatFloatC(float value) {
    char buf[32];
    std::snprintf(buf, sizeof(buf), "%.4g", static_cast<double>(value));
    // Ensure locale-independent decimal separator if somehow non-dot.
    for (char& ch : buf) {
        if (ch == ',') {
            ch = '.';
        }
    }
    return std::string(buf);
}

// Bounds-checked, dependency-free JSON cursor for XC.Voice.json.
struct JsonCursor {
    const std::string& s;
    std::size_t pos = 0;

    void skipWs() noexcept {
        while (pos < s.size() && std::isspace(static_cast<unsigned char>(s[pos]))) {
            ++pos;
        }
    }

    bool consume(char expected) noexcept {
        skipWs();
        if (pos < s.size() && s[pos] == expected) {
            ++pos;
            return true;
        }
        return false;
    }

    bool peekIs(char expected) noexcept {
        skipWs();
        return pos < s.size() && s[pos] == expected;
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
                if (pos >= s.size()) {
                    return false;
                }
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
                        if (pos + 4 > s.size()) {
                            return false;
                        }
                        unsigned code = 0;
                        for (int i = 0; i < 4; ++i) {
                            char h = s[pos++];
                            code <<= 4;
                            if (h >= '0' && h <= '9') {
                                code |= static_cast<unsigned>(h - '0');
                            } else if (h >= 'a' && h <= 'f') {
                                code |= static_cast<unsigned>(10 + (h - 'a'));
                            } else if (h >= 'A' && h <= 'F') {
                                code |= static_cast<unsigned>(10 + (h - 'A'));
                            } else {
                                return false;
                            }
                        }
                        if (code <= 0x7F) {
                            out.push_back(static_cast<char>(code));
                        } else {
                            out.push_back('?');
                        }
                        break;
                    }
                    default: out.push_back(esc); break;
                }
            } else {
                out.push_back(c);
            }
        }
        return false;
    }

    bool parseBool(bool& out) noexcept {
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

    bool parseFloat(float& out) {
        skipWs();
        if (pos >= s.size()) {
            return false;
        }
        const std::size_t start = pos;
        if (s[pos] == '-' || s[pos] == '+') {
            ++pos;
        }
        bool sawDigit = false;
        while (pos < s.size() && std::isdigit(static_cast<unsigned char>(s[pos]))) {
            sawDigit = true;
            ++pos;
        }
        if (pos < s.size() && s[pos] == '.') {
            ++pos;
            while (pos < s.size() && std::isdigit(static_cast<unsigned char>(s[pos]))) {
                sawDigit = true;
                ++pos;
            }
        }
        if (!sawDigit) {
            pos = start;
            return false;
        }
        if (pos < s.size() && (s[pos] == 'e' || s[pos] == 'E')) {
            ++pos;
            if (pos < s.size() && (s[pos] == '-' || s[pos] == '+')) {
                ++pos;
            }
            bool expDigit = false;
            while (pos < s.size() && std::isdigit(static_cast<unsigned char>(s[pos]))) {
                expDigit = true;
                ++pos;
            }
            if (!expDigit) {
                pos = start;
                return false;
            }
        }
        std::string token = s.substr(start, pos - start);
        char* endPtr = nullptr;
        float parsed = std::strtof(token.c_str(), &endPtr);
        if (endPtr == token.c_str() || std::isnan(parsed) || std::isinf(parsed)) {
            pos = start;
            return false;
        }
        out = parsed;
        return true;
    }

    bool parseInt(int& out) {
        skipWs();
        if (pos >= s.size()) {
            return false;
        }
        const std::size_t start = pos;
        if (s[pos] == '-') {
            ++pos;
        }
        bool sawDigit = false;
        while (pos < s.size() && std::isdigit(static_cast<unsigned char>(s[pos]))) {
            sawDigit = true;
            ++pos;
        }
        if (!sawDigit) {
            pos = start;
            return false;
        }
        // Reject float decimals for strict int parsing.
        if (pos < s.size() && (s[pos] == '.' || s[pos] == 'e' || s[pos] == 'E')) {
            pos = start;
            return false;
        }
        std::string token = s.substr(start, pos - start);
        char* endPtr = nullptr;
        long val = std::strtol(token.c_str(), &endPtr, 10);
        if (endPtr == token.c_str()) {
            pos = start;
            return false;
        }
        out = static_cast<int>(val);
        return true;
    }

    bool skipValue(int depth = 0) {
        if (depth > 16) {
            return false;
        }
        skipWs();
        if (pos >= s.size()) {
            return false;
        }
        char c = s[pos];
        if (c == '"') {
            std::string dummy;
            return parseString(dummy);
        }
        if (c == '{') {
            ++pos;
            if (consume('}')) {
                return true;
            }
            while (pos < s.size()) {
                std::string key;
                if (!parseString(key) || !consume(':') || !skipValue(depth + 1)) {
                    return false;
                }
                if (consume('}')) {
                    return true;
                }
                if (!consume(',')) {
                    return false;
                }
            }
            return false;
        }
        if (c == '[') {
            ++pos;
            if (consume(']')) {
                return true;
            }
            while (pos < s.size()) {
                if (!skipValue(depth + 1)) {
                    return false;
                }
                if (consume(']')) {
                    return true;
                }
                if (!consume(',')) {
                    return false;
                }
            }
            return false;
        }
        const std::size_t start = pos;
        while (pos < s.size() && s[pos] != ',' && s[pos] != '}' && s[pos] != ']' &&
               !std::isspace(static_cast<unsigned char>(s[pos]))) {
            ++pos;
        }
        return pos > start;
    }
};

}  // namespace

void VoiceConfig::clamp() noexcept {
    try {
        channelCode = trimCopy(channelCode);
        if (channelCode.size() > xc::protocol::VoiceChannelKey::kMaxCodeLength) {
            channelCode.resize(xc::protocol::VoiceChannelKey::kMaxCodeLength);
        }

        serverUrl = trimCopy(serverUrl);
        xc::core::ParsedServerUrl parsed;
        if (serverUrl.empty() || !xc::core::parseServerUrl(serverUrl, parsed)) {
            serverUrl = xc::core::kDefaultServerUrl;
        }

        masterVolume = clampFloat(masterVolume, kMinMasterVolume, kMaxMasterVolume);
        micGain = clampFloat(micGain, kMinMicGain, kMaxMicGain);
        vadThreshold = clampFloat(vadThreshold, kMinVadThreshold, kMaxVadThreshold);
        hudOpacity = clampFloat(hudOpacity, 0.0f, 1.0f);
        hudOffsetCamX = clampFloat(hudOffsetCamX, 0.0f, 1.0f);
        hudOffsetCamY = clampFloat(hudOffsetCamY, 0.0f, 1.0f);
        hudOffsetCamZ = clampFloat(hudOffsetCamZ, kMinHudOffsetCamZ, kMaxHudOffsetCamZ);

        for (auto& [_, vol] : perUserVolume) {
            vol = clampFloat(vol, 0.0f, 2.0f);
        }
    } catch (...) {
    }
}

const char* toString(VoiceMode mode) noexcept {
    switch (mode) {
        case VoiceMode::LobbyCode: return "LobbyCode";
        case VoiceMode::MultiplayerOnly: return "MultiplayerOnly";
        case VoiceMode::AutoSwitch: return "AutoSwitch";
    }
    return "LobbyCode";
}

const char* toString(VoiceActivationMode mode) noexcept {
    switch (mode) {
        case VoiceActivationMode::VoiceActivity: return "VoiceActivity";
        case VoiceActivationMode::Hold: return "Hold";
        case VoiceActivationMode::Toggle: return "Toggle";
    }
    return "VoiceActivity";
}

const char* toString(VoiceKeybind keybind) noexcept {
    switch (keybind) {
        case VoiceKeybind::PrimaryButton: return "PrimaryButton";
        case VoiceKeybind::SecondaryButton: return "SecondaryButton";
        case VoiceKeybind::Trigger: return "Trigger";
        case VoiceKeybind::StickPress: return "StickPress";
        case VoiceKeybind::KeyboardV: return "KeyboardV";
    }
    return "PrimaryButton";
}

const char* toString(VoiceKeybindController controller) noexcept {
    switch (controller) {
        case VoiceKeybindController::Either: return "Either";
        case VoiceKeybindController::Left: return "Left";
        case VoiceKeybindController::Right: return "Right";
    }
    return "Either";
}

bool parseVoiceMode(std::string_view text, VoiceMode& out) noexcept {
    try {
        std::string lower = toLowerAscii(text);
        if (lower == "lobbycode" || lower == "0") {
            out = VoiceMode::LobbyCode;
            return true;
        }
        if (lower == "multiplayeronly" || lower == "1") {
            out = VoiceMode::MultiplayerOnly;
            return true;
        }
        if (lower == "autoswitch" || lower == "2") {
            out = VoiceMode::AutoSwitch;
            return true;
        }
        return false;
    } catch (...) {
        return false;
    }
}

bool parseVoiceActivationMode(std::string_view text, VoiceActivationMode& out) noexcept {
    try {
        std::string lower = toLowerAscii(text);
        if (lower == "voiceactivity" || lower == "0") {
            out = VoiceActivationMode::VoiceActivity;
            return true;
        }
        if (lower == "hold" || lower == "1") {
            out = VoiceActivationMode::Hold;
            return true;
        }
        if (lower == "toggle" || lower == "2") {
            out = VoiceActivationMode::Toggle;
            return true;
        }
        return false;
    } catch (...) {
        return false;
    }
}

bool parseVoiceKeybind(std::string_view text, VoiceKeybind& out) noexcept {
    try {
        std::string lower = toLowerAscii(text);
        if (lower == "primarybutton" || lower == "0") {
            out = VoiceKeybind::PrimaryButton;
            return true;
        }
        if (lower == "secondarybutton" || lower == "1") {
            out = VoiceKeybind::SecondaryButton;
            return true;
        }
        if (lower == "trigger" || lower == "2") {
            out = VoiceKeybind::Trigger;
            return true;
        }
        if (lower == "stickpress" || lower == "3") {
            out = VoiceKeybind::StickPress;
            return true;
        }
        if (lower == "keyboardv" || lower == "4") {
            out = VoiceKeybind::KeyboardV;
            return true;
        }
        return false;
    } catch (...) {
        return false;
    }
}

bool parseVoiceKeybindController(std::string_view text, VoiceKeybindController& out) noexcept {
    try {
        std::string lower = toLowerAscii(text);
        if (lower == "either" || lower == "0") {
            out = VoiceKeybindController::Either;
            return true;
        }
        if (lower == "left" || lower == "1") {
            out = VoiceKeybindController::Left;
            return true;
        }
        if (lower == "right" || lower == "2") {
            out = VoiceKeybindController::Right;
            return true;
        }
        return false;
    } catch (...) {
        return false;
    }
}

VoiceConfig loadVoiceConfig(const std::string& filePath) noexcept {
    VoiceConfig cfg;
    try {
        std::ifstream in(filePath, std::ios::binary);
        if (!in.is_open()) {
            cfg.clamp();
            return cfg;
        }
        std::ostringstream ss;
        ss << in.rdbuf();
        std::string text = ss.str();
        if (text.size() > 128 * 1024) {
            cfg.clamp();
            return cfg;
        }

        JsonCursor cur{text, 0};
        if (!cur.consume('{')) {
            return VoiceConfig{};
        }
        if (cur.consume('}')) {
            cfg.clamp();
            return cfg;
        }

        while (cur.pos < text.size()) {
            std::string key;
            if (!cur.parseString(key) || !cur.consume(':')) {
                return VoiceConfig{};
            }
            const std::string lk = toLowerAscii(key);

            if (lk == "mode") {
                std::string strVal;
                int intVal = 0;
                if (cur.parseString(strVal)) {
                    VoiceMode m = cfg.mode;
                    if (parseVoiceMode(strVal, m)) cfg.mode = m;
                } else if (cur.parseInt(intVal)) {
                    if (intVal >= 0 && intVal <= 2) cfg.mode = static_cast<VoiceMode>(intVal);
                } else if (!cur.skipValue()) {
                    return VoiceConfig{};
                }
            } else if (lk == "channelcode") {
                std::string val;
                if (cur.parseString(val)) {
                    cfg.channelCode = std::move(val);
                } else if (!cur.skipValue()) {
                    return VoiceConfig{};
                }
            } else if (lk == "serverurl") {
                std::string val;
                if (cur.parseString(val)) {
                    cfg.serverUrl = std::move(val);
                } else if (!cur.skipValue()) {
                    return VoiceConfig{};
                }
            } else if (lk == "inputdevice") {
                std::string val;
                if (cur.parseString(val)) {
                    cfg.inputDevice = std::move(val);
                } else if (!cur.skipValue()) {
                    return VoiceConfig{};
                }
            } else if (lk == "mastervolume") {
                float val = 0.0f;
                if (cur.parseFloat(val)) {
                    cfg.masterVolume = val;
                } else if (!cur.skipValue()) {
                    return VoiceConfig{};
                }
            } else if (lk == "micgain") {
                float val = 0.0f;
                if (cur.parseFloat(val)) {
                    cfg.micGain = val;
                } else if (!cur.skipValue()) {
                    return VoiceConfig{};
                }
            } else if (lk == "vadthreshold") {
                float val = 0.0f;
                if (cur.parseFloat(val)) {
                    cfg.vadThreshold = val;
                } else if (!cur.skipValue()) {
                    return VoiceConfig{};
                }
            } else if (lk == "voicecleanup") {
                bool val = true;
                if (cur.parseBool(val)) {
                    cfg.voiceCleanup = val;
                } else if (!cur.skipValue()) {
                    return VoiceConfig{};
                }
            } else if (lk == "startmuted") {
                bool val = false;
                if (cur.parseBool(val)) {
                    cfg.startMuted = val;
                } else if (!cur.skipValue()) {
                    return VoiceConfig{};
                }
            } else if (lk == "showhudindicator") {
                bool val = true;
                if (cur.parseBool(val)) {
                    cfg.showHudIndicator = val;
                } else if (!cur.skipValue()) {
                    return VoiceConfig{};
                }
            } else if (lk == "hudopacity") {
                float val = 0.0f;
                if (cur.parseFloat(val)) {
                    cfg.hudOpacity = val;
                } else if (!cur.skipValue()) {
                    return VoiceConfig{};
                }
            } else if (lk == "hudoffsetcamx") {
                float val = 0.0f;
                if (cur.parseFloat(val)) {
                    cfg.hudOffsetCamX = val;
                } else if (!cur.skipValue()) {
                    return VoiceConfig{};
                }
            } else if (lk == "hudoffsetcamy") {
                float val = 0.0f;
                if (cur.parseFloat(val)) {
                    cfg.hudOffsetCamY = val;
                } else if (!cur.skipValue()) {
                    return VoiceConfig{};
                }
            } else if (lk == "hudoffsetcamz") {
                float val = 0.0f;
                if (cur.parseFloat(val)) {
                    cfg.hudOffsetCamZ = val;
                } else if (!cur.skipValue()) {
                    return VoiceConfig{};
                }
            } else if (lk == "activationmode") {
                std::string strVal;
                int intVal = 0;
                if (cur.parseString(strVal)) {
                    VoiceActivationMode m = cfg.activationMode;
                    if (parseVoiceActivationMode(strVal, m)) cfg.activationMode = m;
                } else if (cur.parseInt(intVal)) {
                    if (intVal >= 0 && intVal <= 2) cfg.activationMode = static_cast<VoiceActivationMode>(intVal);
                } else if (!cur.skipValue()) {
                    return VoiceConfig{};
                }
            } else if (lk == "keybind") {
                std::string strVal;
                int intVal = 0;
                if (cur.parseString(strVal)) {
                    VoiceKeybind kb = cfg.keybind;
                    if (parseVoiceKeybind(strVal, kb)) cfg.keybind = kb;
                } else if (cur.parseInt(intVal)) {
                    if (intVal >= 0 && intVal <= 4) cfg.keybind = static_cast<VoiceKeybind>(intVal);
                } else if (!cur.skipValue()) {
                    return VoiceConfig{};
                }
            } else if (lk == "keybindcontroller") {
                std::string strVal;
                int intVal = 0;
                if (cur.parseString(strVal)) {
                    VoiceKeybindController ctrl = cfg.keybindController;
                    if (parseVoiceKeybindController(strVal, ctrl)) cfg.keybindController = ctrl;
                } else if (cur.parseInt(intVal)) {
                    if (intVal >= 0 && intVal <= 2) cfg.keybindController = static_cast<VoiceKeybindController>(intVal);
                } else if (!cur.skipValue()) {
                    return VoiceConfig{};
                }
            } else if (lk == "peruservolume") {
                if (cur.consume('{')) {
                    if (!cur.consume('}')) {
                        while (cur.pos < text.size()) {
                            std::string userName;
                            float vol = 1.0f;
                            if (!cur.parseString(userName) || !cur.consume(':')) {
                                return VoiceConfig{};
                            }
                            if (cur.parseFloat(vol)) {
                                cfg.perUserVolume[userName] = vol;
                            } else if (!cur.skipValue()) {
                                return VoiceConfig{};
                            }
                            if (cur.consume('}')) {
                                break;
                            }
                            if (!cur.consume(',')) {
                                return VoiceConfig{};
                            }
                        }
                    }
                } else if (!cur.skipValue()) {
                    return VoiceConfig{};
                }
            } else {
                if (!cur.skipValue()) {
                    return VoiceConfig{};
                }
            }

            if (cur.consume('}')) {
                break;
            }
            if (!cur.consume(',')) {
                return VoiceConfig{};
            }
        }
    } catch (...) {
        return VoiceConfig{};
    }

    cfg.clamp();
    return cfg;
}

bool saveVoiceConfig(const std::string& filePath, const VoiceConfig& config) noexcept {
    try {
        VoiceConfig clamped = config;
        clamped.clamp();

        std::filesystem::path target(filePath);
        if (target.has_parent_path()) {
            std::error_code ec;
            std::filesystem::create_directories(target.parent_path(), ec);
        }

        std::filesystem::path tmp = target;
        tmp += ".tmp";

        std::ostringstream out;
        out.imbue(std::locale::classic());
        out << "{\n";
        out << "  \"Mode\": \"" << toString(clamped.mode) << "\",\n";
        out << "  \"ChannelCode\": \"" << escapeJson(clamped.channelCode) << "\",\n";
        out << "  \"ServerUrl\": \"" << escapeJson(clamped.serverUrl) << "\",\n";
        out << "  \"InputDevice\": \"" << escapeJson(clamped.inputDevice) << "\",\n";
        out << "  \"MasterVolume\": " << formatFloatC(clamped.masterVolume) << ",\n";
        out << "  \"MicGain\": " << formatFloatC(clamped.micGain) << ",\n";
        out << "  \"VadThreshold\": " << formatFloatC(clamped.vadThreshold) << ",\n";
        out << "  \"VoiceCleanup\": " << (clamped.voiceCleanup ? "true" : "false") << ",\n";
        out << "  \"StartMuted\": " << (clamped.startMuted ? "true" : "false") << ",\n";
        out << "  \"ShowHudIndicator\": " << (clamped.showHudIndicator ? "true" : "false") << ",\n";
        out << "  \"HudOpacity\": " << formatFloatC(clamped.hudOpacity) << ",\n";
        out << "  \"HudOffsetCamX\": " << formatFloatC(clamped.hudOffsetCamX) << ",\n";
        out << "  \"HudOffsetCamY\": " << formatFloatC(clamped.hudOffsetCamY) << ",\n";
        out << "  \"HudOffsetCamZ\": " << formatFloatC(clamped.hudOffsetCamZ) << ",\n";
        out << "  \"ActivationMode\": \"" << toString(clamped.activationMode) << "\",\n";
        out << "  \"Keybind\": \"" << toString(clamped.keybind) << "\",\n";
        out << "  \"KeybindController\": \"" << toString(clamped.keybindController) << "\",\n";
        out << "  \"PerUserVolume\": {";

        std::vector<std::string> keys;
        keys.reserve(clamped.perUserVolume.size());
        for (const auto& [k, _] : clamped.perUserVolume) {
            keys.push_back(k);
        }
        std::sort(keys.begin(), keys.end());

        for (std::size_t i = 0; i < keys.size(); ++i) {
            if (i > 0) {
                out << ",";
            }
            const auto& k = keys[i];
            out << "\n    \"" << escapeJson(k) << "\": " << formatFloatC(clamped.perUserVolume.at(k));
        }
        if (!keys.empty()) {
            out << "\n  ";
        }
        out << "}\n";
        out << "}\n";

        {
            std::ofstream f(tmp, std::ios::binary | std::ios::trunc);
            if (!f.is_open()) {
                return false;
            }
            const std::string body = out.str();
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

}  // namespace xc::voice
