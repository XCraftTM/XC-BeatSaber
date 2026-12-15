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

    bool consumeNull() {
        skipWs();
        if (s.compare(pos, 4, "null") == 0) {
            pos += 4;
            return true;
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

std::string toLowerAscii(std::string_view s) {
    std::string out;
    out.reserve(s.size());
    for (unsigned char ch : s) {
        out.push_back(static_cast<char>(std::tolower(ch)));
    }
    return out;
}

bool parsePlayerLayoutValue(JsonCursor& cur, xc::protocol::PlayerLayout& out) {
    std::string str;
    double num = 0.0;
    if (cur.parseString(str)) {
        std::string lower = toLowerAscii(str);
        if (lower == "front") {
            out = xc::protocol::PlayerLayout::Front;
        } else if (lower == "gallery") {
            out = xc::protocol::PlayerLayout::Gallery;
        } else {
            out = xc::protocol::PlayerLayout::Lanes;
        }
        return true;
    }
    if (cur.parseNumber(num)) {
        long v = std::lround(num);
        if (v == static_cast<long>(xc::protocol::PlayerLayout::Front)) {
            out = xc::protocol::PlayerLayout::Front;
        } else if (v == static_cast<long>(xc::protocol::PlayerLayout::Gallery)) {
            out = xc::protocol::PlayerLayout::Gallery;
        } else {
            out = xc::protocol::PlayerLayout::Lanes;
        }
        return true;
    }
    return cur.skipValue();
}

bool parseSongPickModeValue(JsonCursor& cur, xc::protocol::SongPickMode& out) {
    std::string str;
    double num = 0.0;
    if (cur.parseString(str)) {
        std::string lower = toLowerAscii(str);
        if (lower == "vote") {
            out = xc::protocol::SongPickMode::Vote;
        } else if (lower == "roundrobin" || lower == "round robin") {
            out = xc::protocol::SongPickMode::RoundRobin;
        } else if (lower == "randomplayer" || lower == "random player") {
            out = xc::protocol::SongPickMode::RandomPlayer;
        } else {
            out = xc::protocol::SongPickMode::HostPicks;
        }
        return true;
    }
    if (cur.parseNumber(num)) {
        long v = std::lround(num);
        if (v == static_cast<long>(xc::protocol::SongPickMode::Vote)) {
            out = xc::protocol::SongPickMode::Vote;
        } else if (v == static_cast<long>(xc::protocol::SongPickMode::RoundRobin)) {
            out = xc::protocol::SongPickMode::RoundRobin;
        } else if (v == static_cast<long>(xc::protocol::SongPickMode::RandomPlayer)) {
            out = xc::protocol::SongPickMode::RandomPlayer;
        } else {
            out = xc::protocol::SongPickMode::HostPicks;
        }
        return true;
    }
    return cur.skipValue();
}

bool parseRoomDefaultsObject(JsonCursor& cur, std::optional<xc::protocol::RoomSettings>& out) {
    if (cur.consumeNull()) {
        out.reset();
        return true;
    }
    if (!cur.consume('{')) {
        return cur.skipValue();
    }
    xc::protocol::RoomSettings settings;
    if (!cur.consume('}')) {
        while (cur.pos < cur.s.size()) {
            std::string key;
            if (!cur.parseString(key) || !cur.consume(':')) {
                return false;
            }
            if (key == "ResultsTimeoutSec" || key == "resultsTimeoutSec") {
                double num = 0.0;
                if (cur.parseNumber(num)) {
                    long v = std::lround(num);
                    if (v < 0) v = 0;
                    if (v > 65535) v = 65535;
                    settings.resultsTimeoutSec = static_cast<uint16_t>(v);
                } else if (!cur.skipValue()) {
                    return false;
                }
            } else if (key == "AllowScoreSubmission" || key == "allowScoreSubmission") {
                bool b = false;
                if (cur.parseBool(b)) {
                    settings.allowScoreSubmission = b;
                } else if (!cur.skipValue()) {
                    return false;
                }
            } else if (key == "Layout" || key == "layout") {
                if (!parsePlayerLayoutValue(cur, settings.layout)) {
                    return false;
                }
            } else if (key == "CountdownSec" || key == "countdownSec") {
                double num = 0.0;
                if (cur.parseNumber(num)) {
                    long v = std::lround(num);
                    if (v < 0) v = 0;
                    if (v > 255) v = 255;
                    settings.countdownSec = static_cast<uint8_t>(v);
                } else if (!cur.skipValue()) {
                    return false;
                }
            } else if (key == "SkipResults" || key == "skipResults") {
                bool b = false;
                if (cur.parseBool(b)) {
                    settings.skipResults = b;
                } else if (!cur.skipValue()) {
                    return false;
                }
            } else if (key == "SongSelection" || key == "songSelection") {
                if (!parseSongPickModeValue(cur, settings.songSelection)) {
                    return false;
                }
            } else if (key == "PerPlayerDifficulty" || key == "perPlayerDifficulty") {
                bool b = false;
                if (cur.parseBool(b)) {
                    settings.perPlayerDifficulty = b;
                } else if (!cur.skipValue()) {
                    return false;
                }
            } else if (key == "PerPlayerModifiers" || key == "perPlayerModifiers") {
                bool b = false;
                if (cur.parseBool(b)) {
                    settings.perPlayerModifiers = b;
                } else if (!cur.skipValue()) {
                    return false;
                }
            } else {
                if (!cur.skipValue()) {
                    return false;
                }
            }

            if (cur.consume('}')) {
                break;
            }
            if (!cur.consume(',')) {
                return false;
            }
        }
    }
    out = sanitizeRoomDefaultsForStorage(settings);
    return true;
}

bool parseStringArrayOpt(JsonCursor& cur, std::optional<std::vector<std::string>>& out) {
    if (cur.consumeNull()) {
        out.reset();
        return true;
    }
    if (!cur.consume('[')) {
        return cur.skipValue();
    }
    std::vector<std::string> items;
    if (!cur.consume(']')) {
        while (cur.pos < cur.s.size()) {
            std::string item;
            if (cur.parseString(item)) {
                items.push_back(std::move(item));
            } else if (!cur.skipValue()) {
                return false;
            }
            if (cur.consume(']')) {
                break;
            }
            if (!cur.consume(',')) {
                return false;
            }
        }
    }
    out = normalizeForbiddenModIds(items);
    return true;
}

// Names match the PC config (Newtonsoft StringEnumConverter), so one file works on both platforms.
constexpr const char* kLiveRankingFarLeft = "FarLeft";
constexpr const char* kLiveRankingLeft = "Left";
constexpr const char* kLiveRankingRight = "Right";
constexpr const char* kLiveRankingFarRight = "FarRight";
constexpr const char* kLiveRankingTop = "Top";
constexpr const char* kLiveRankingTopLeft = "TopLeft";
constexpr const char* kLiveRankingTopRight = "TopRight";
constexpr const char* kLiveRankingBottomLeft = "BottomLeft";
constexpr const char* kLiveRankingBottomRight = "BottomRight";
constexpr const char* kLiveRankingBelowCombo = "BelowCombo";
constexpr const char* kLiveRankingBelowMultiplier = "BelowMultiplier";
constexpr const char* kLiveRankingFloor = "Floor";
constexpr const char* kLiveRankingFloorLeft = "FloorLeft";
constexpr const char* kLiveRankingFloorRight = "FloorRight";
constexpr const char* kLiveRankingOff = "Off";

}  // namespace

const char* liveRankingPositionName(LiveRankingPosition position) noexcept {
    switch (position) {
        case LiveRankingPosition::Left: return kLiveRankingLeft;
        case LiveRankingPosition::Right: return kLiveRankingRight;
        case LiveRankingPosition::FarRight: return kLiveRankingFarRight;
        case LiveRankingPosition::Top: return kLiveRankingTop;
        case LiveRankingPosition::TopLeft: return kLiveRankingTopLeft;
        case LiveRankingPosition::TopRight: return kLiveRankingTopRight;
        case LiveRankingPosition::BottomLeft: return kLiveRankingBottomLeft;
        case LiveRankingPosition::BottomRight: return kLiveRankingBottomRight;
        case LiveRankingPosition::BelowCombo: return kLiveRankingBelowCombo;
        case LiveRankingPosition::BelowMultiplier: return kLiveRankingBelowMultiplier;
        case LiveRankingPosition::Floor: return kLiveRankingFloor;
        case LiveRankingPosition::FloorLeft: return kLiveRankingFloorLeft;
        case LiveRankingPosition::FloorRight: return kLiveRankingFloorRight;
        case LiveRankingPosition::Off: return kLiveRankingOff;
        case LiveRankingPosition::FarLeft:
        default: return kLiveRankingFarLeft;
    }
}

LiveRankingPosition parseLiveRankingPosition(const std::string& name) noexcept {
    std::string lower;
    lower.reserve(name.size());
    for (char ch : name) {
        if (ch == ' ' || ch == '_' || ch == '-') continue;
        lower.push_back(static_cast<char>(std::tolower(static_cast<unsigned char>(ch))));
    }
    if (lower == "left") return LiveRankingPosition::Left;
    if (lower == "right") return LiveRankingPosition::Right;
    if (lower == "farright") return LiveRankingPosition::FarRight;
    if (lower == "top") return LiveRankingPosition::Top;
    if (lower == "topleft") return LiveRankingPosition::TopLeft;
    if (lower == "topright") return LiveRankingPosition::TopRight;
    if (lower == "bottomleft") return LiveRankingPosition::BottomLeft;
    if (lower == "bottomright") return LiveRankingPosition::BottomRight;
    if (lower == "belowcombo") return LiveRankingPosition::BelowCombo;
    if (lower == "belowmultiplier") return LiveRankingPosition::BelowMultiplier;
    if (lower == "floor") return LiveRankingPosition::Floor;
    if (lower == "floorleft") return LiveRankingPosition::FloorLeft;
    if (lower == "floorright") return LiveRankingPosition::FloorRight;
    if (lower == "off" || lower == "hidden" || lower == "none") return LiveRankingPosition::Off;
    return LiveRankingPosition::FarLeft;
}

bool isFloorLiveRankingPosition(LiveRankingPosition position) noexcept {
    return position == LiveRankingPosition::Floor ||
           position == LiveRankingPosition::FloorLeft ||
           position == LiveRankingPosition::FloorRight;
}

bool isCenteredLiveRankingPosition(LiveRankingPosition position) noexcept {
    return position == LiveRankingPosition::Top || isFloorLiveRankingPosition(position);
}

LiveRankingPose liveRankingPose(LiveRankingPosition position) noexcept {
    // 1:1 parity with PC LiveRankingPlacement.cs.
    LiveRankingPose p{};
    p.scale = 1.0f;
    p.centered = isCenteredLiveRankingPosition(position);
    switch (position) {
        case LiveRankingPosition::Left:            p.xM = -1.75f; p.yM = 1.60f; p.zM = 3.10f; p.pitchDeg =  0.0f; p.yawDeg = -29.0f; break;
        case LiveRankingPosition::Right:           p.xM =  2.40f; p.yM = 1.60f; p.zM = 3.00f; p.pitchDeg =  0.0f; p.yawDeg =  35.0f; break;
        case LiveRankingPosition::FarRight:        p.xM =  2.80f; p.yM = 1.60f; p.zM = 2.60f; p.pitchDeg =  0.0f; p.yawDeg =  47.0f; break;
        case LiveRankingPosition::Top:             p.xM =  0.00f; p.yM = 2.65f; p.zM = 3.60f; p.pitchDeg = -15.0f; p.yawDeg =  0.0f; break;
        case LiveRankingPosition::TopLeft:         p.xM = -1.75f; p.yM = 2.45f; p.zM = 3.30f; p.pitchDeg = -14.0f; p.yawDeg = -26.0f; break;
        case LiveRankingPosition::TopRight:        p.xM =  1.95f; p.yM = 2.45f; p.zM = 3.30f; p.pitchDeg = -14.0f; p.yawDeg =  28.0f; break;
        case LiveRankingPosition::BottomLeft:      p.xM = -1.75f; p.yM = 0.80f; p.zM = 3.00f; p.pitchDeg =  12.0f; p.yawDeg = -28.0f; break;
        case LiveRankingPosition::BottomRight:     p.xM =  1.95f; p.yM = 0.80f; p.zM = 3.00f; p.pitchDeg =  12.0f; p.yawDeg =  30.0f; break;
        case LiveRankingPosition::BelowCombo:      p.xM = -2.05f; p.yM = 0.95f; p.zM = 3.20f; p.pitchDeg =   8.0f; p.yawDeg = -30.0f; break;
        case LiveRankingPosition::BelowMultiplier: p.xM =  2.15f; p.yM = 0.95f; p.zM = 3.20f; p.pitchDeg =   8.0f; p.yawDeg =  30.0f; break;
        case LiveRankingPosition::Floor:           p.xM =  0.00f; p.yM = 0.08f; p.zM = 2.85f; p.pitchDeg =  78.0f; p.yawDeg =   0.0f; break;
        case LiveRankingPosition::FloorLeft:       p.xM = -1.55f; p.yM = 0.08f; p.zM = 2.85f; p.pitchDeg =  75.0f; p.yawDeg = -24.0f; break;
        case LiveRankingPosition::FloorRight:      p.xM =  1.55f; p.yM = 0.08f; p.zM = 2.85f; p.pitchDeg =  75.0f; p.yawDeg =  24.0f; break;
        case LiveRankingPosition::FarLeft:
        default:                                   p.xM = -2.40f; p.yM = 1.60f; p.zM = 3.00f; p.pitchDeg =  0.0f; p.yawDeg = -35.0f; break;
    }
    return p;
}

LiveRankingPose resolveLiveRankingPose(const MultiplayerConfig& config) noexcept {
    LiveRankingPose p = liveRankingPose(config.liveRankingPosition);
    const float ox = std::isfinite(config.liveRankingOffsetX) ? std::clamp(config.liveRankingOffsetX, -2.50f, 2.50f) : 0.0f;
    const float oy = std::isfinite(config.liveRankingOffsetY) ? std::clamp(config.liveRankingOffsetY, -2.00f, 2.00f) : 0.0f;
    const float oz = std::isfinite(config.liveRankingOffsetZ) ? std::clamp(config.liveRankingOffsetZ, -2.00f, 3.00f) : 0.0f;
    const float tilt = std::isfinite(config.liveRankingTiltDeg) ? std::clamp(config.liveRankingTiltDeg, -45.0f, 45.0f) : 0.0f;
    const float rawScale = (std::isfinite(config.liveRankingScale) && config.liveRankingScale > 0.01f) ? config.liveRankingScale : 1.0f;
    const float scale = std::clamp(rawScale, 0.50f, 1.60f);

    p.xM += ox;
    p.yM += oy;
    p.zM = std::max(0.75f, p.zM + oz);
    if (isFloorLiveRankingPosition(config.liveRankingPosition) && p.yM < 0.04f) {
        p.yM = 0.04f;
    }
    p.pitchDeg = std::clamp(p.pitchDeg + tilt, -65.0f, 90.0f);
    p.scale = scale;
    return p;
}

bool hasRememberedRoomSettingsChanged(const xc::protocol::RoomSettings& a,
                                      const xc::protocol::RoomSettings& b) noexcept {
    return a.resultsTimeoutSec != b.resultsTimeoutSec ||
           a.allowScoreSubmission != b.allowScoreSubmission ||
           a.layout != b.layout ||
           a.countdownSec != b.countdownSec ||
           a.skipResults != b.skipResults ||
           a.songSelection != b.songSelection ||
           a.perPlayerDifficulty != b.perPlayerDifficulty ||
           a.perPlayerModifiers != b.perPlayerModifiers;
}

xc::protocol::RoomSettings sanitizeRoomDefaultsForStorage(const xc::protocol::RoomSettings& settings) noexcept {
    xc::protocol::RoomSettings clamped = settings.Clamped(xc::protocol::ProtocolInfo::kMaxPlayersPerRoom);
    clamped.isPublic = false;
    clamped.maxPlayers = static_cast<uint8_t>(xc::protocol::ProtocolInfo::kMaxPlayersPerRoom);
    return clamped;
}

std::vector<std::string> normalizeForbiddenModIds(const std::vector<std::string>& mods) {
    std::vector<std::string> result;
    std::vector<std::string> seenLower;
    result.reserve(std::min(mods.size(), xc::protocol::ProtocolInfo::kMaxForbiddenMods));
    for (const auto& raw : mods) {
        std::string trimmed = trim(raw);
        if (trimmed.empty() || trimmed.size() > xc::protocol::ProtocolInfo::kMaxModIdLength) {
            continue;
        }
        std::string lower = toLowerAscii(trimmed);
        if (std::find(seenLower.begin(), seenLower.end(), lower) == seenLower.end()) {
            seenLower.push_back(std::move(lower));
            result.push_back(std::move(trimmed));
            if (result.size() >= xc::protocol::ProtocolInfo::kMaxForbiddenMods) {
                break;
            }
        }
    }
    return result;
}

std::optional<xc::protocol::RoomSettings> mergeRoomDefaultsForRoom(
    const xc::protocol::RoomSettings& current,
    const std::optional<xc::protocol::RoomSettings>& saved) noexcept {
    if (!saved.has_value()) {
        return std::nullopt;
    }
    xc::protocol::RoomSettings clamped = sanitizeRoomDefaultsForStorage(*saved);
    if (!hasRememberedRoomSettingsChanged(current, clamped)) {
        return std::nullopt;
    }
    xc::protocol::RoomSettings merged = current;
    merged.resultsTimeoutSec = clamped.resultsTimeoutSec;
    merged.allowScoreSubmission = clamped.allowScoreSubmission;
    merged.layout = clamped.layout;
    merged.countdownSec = clamped.countdownSec;
    merged.skipResults = clamped.skipResults;
    merged.songSelection = clamped.songSelection;
    merged.perPlayerDifficulty = clamped.perPlayerDifficulty;
    merged.perPlayerModifiers = clamped.perPlayerModifiers;
    return merged;
}

std::optional<std::vector<std::string>> buildRulesToApplyForRoom(
    const std::vector<std::string>& current,
    const std::optional<std::vector<std::string>>& saved) {
    if (!saved.has_value()) {
        return std::nullopt;
    }
    std::vector<std::string> normalizedSaved = normalizeForbiddenModIds(*saved);
    std::vector<std::string> normalizedCurrent = normalizeForbiddenModIds(current);
    if (normalizedSaved.size() == normalizedCurrent.size()) {
        bool equal = true;
        for (size_t i = 0; i < normalizedSaved.size(); ++i) {
            if (toLowerAscii(normalizedSaved[i]) != toLowerAscii(normalizedCurrent[i])) {
                equal = false;
                break;
            }
        }
        if (equal) {
            return std::nullopt;
        }
    }
    return normalizedSaved;
}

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

    if (static_cast<uint8_t>(liveRankingPosition) > static_cast<uint8_t>(LiveRankingPosition::Off)) {
        liveRankingPosition = LiveRankingPosition::FarLeft;
    }

    if (!std::isfinite(liveRankingOffsetX)) liveRankingOffsetX = 0.0f;
    liveRankingOffsetX = std::clamp(liveRankingOffsetX, -2.50f, 2.50f);

    if (!std::isfinite(liveRankingOffsetY)) liveRankingOffsetY = 0.0f;
    liveRankingOffsetY = std::clamp(liveRankingOffsetY, -2.00f, 2.00f);

    if (!std::isfinite(liveRankingOffsetZ)) liveRankingOffsetZ = 0.0f;
    liveRankingOffsetZ = std::clamp(liveRankingOffsetZ, -2.00f, 3.00f);

    if (!std::isfinite(liveRankingTiltDeg)) liveRankingTiltDeg = 0.0f;
    liveRankingTiltDeg = std::clamp(liveRankingTiltDeg, -45.0f, 45.0f);

    if (!std::isfinite(liveRankingScale) || liveRankingScale <= 0.01f) liveRankingScale = 1.0f;
    liveRankingScale = std::clamp(liveRankingScale, 0.50f, 1.60f);

    if (static_cast<uint8_t>(arenaLayout) > static_cast<uint8_t>(xc::protocol::PlayerLayout::Gallery)) {
        arenaLayout = xc::protocol::PlayerLayout::Front;
    }

    quickPlayDifficulties = static_cast<uint8_t>(quickPlayDifficulties & 0x1Fu);
    if (roomDefaults.has_value()) {
        roomDefaults = sanitizeRoomDefaultsForStorage(*roomDefaults);
    }
    if (roomForbiddenMods.has_value()) {
        roomForbiddenMods = normalizeForbiddenModIds(*roomForbiddenMods);
    }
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
                } else if (key == "CompactMenus" || key == "compactMenus") {
                    bool b = false;
                    if (cur.parseBool(b)) {
                        parsed.compactMenus = b;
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
                } else if (key == "LiveRankingPosition" || key == "liveRankingPosition") {
                    std::string name;
                    double num = 0.0;
                    if (cur.parseString(name)) {
                        parsed.liveRankingPosition = parseLiveRankingPosition(name);
                    } else if (cur.parseNumber(num)) {
                        // sanitize() maps anything outside the enum back to the default.
                        const long v = std::lround(num);
                        parsed.liveRankingPosition = (v >= 0 && v <= static_cast<long>(LiveRankingPosition::Off))
                                                         ? static_cast<LiveRankingPosition>(v)
                                                         : LiveRankingPosition::FarLeft;
                    } else if (!cur.skipValue()) {
                        return defaults;
                    }
                } else if (key == "LiveRankingOffsetX" || key == "liveRankingOffsetX") {
                    double num = 0.0;
                    if (cur.parseNumber(num)) {
                        parsed.liveRankingOffsetX = static_cast<float>(num);
                    } else if (!cur.skipValue()) {
                        return defaults;
                    }
                } else if (key == "LiveRankingOffsetY" || key == "liveRankingOffsetY") {
                    double num = 0.0;
                    if (cur.parseNumber(num)) {
                        parsed.liveRankingOffsetY = static_cast<float>(num);
                    } else if (!cur.skipValue()) {
                        return defaults;
                    }
                } else if (key == "LiveRankingOffsetZ" || key == "liveRankingOffsetZ") {
                    double num = 0.0;
                    if (cur.parseNumber(num)) {
                        parsed.liveRankingOffsetZ = static_cast<float>(num);
                    } else if (!cur.skipValue()) {
                        return defaults;
                    }
                } else if (key == "LiveRankingTiltDeg" || key == "liveRankingTiltDeg") {
                    double num = 0.0;
                    if (cur.parseNumber(num)) {
                        parsed.liveRankingTiltDeg = static_cast<float>(num);
                    } else if (!cur.skipValue()) {
                        return defaults;
                    }
                } else if (key == "LiveRankingScale" || key == "liveRankingScale") {
                    double num = 0.0;
                    if (cur.parseNumber(num)) {
                        parsed.liveRankingScale = static_cast<float>(num);
                    } else if (!cur.skipValue()) {
                        return defaults;
                    }
                } else if (key == "ArenaLayout" || key == "arenaLayout") {
                    if (!parsePlayerLayoutValue(cur, parsed.arenaLayout)) {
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
                } else if (key == "RoomDefaults" || key == "roomDefaults") {
                    if (!parseRoomDefaultsObject(cur, parsed.roomDefaults)) {
                        return defaults;
                    }
                } else if (key == "RoomForbiddenMods" || key == "roomForbiddenMods") {
                    if (!parseStringArrayOpt(cur, parsed.roomForbiddenMods)) {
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
        out << "  \"CompactMenus\": " << (sanitized.compactMenus ? "true" : "false") << ",\n";
        out << "  \"ReplaceOnlineButton\": " << (sanitized.replaceOnlineButton ? "true" : "false") << ",\n";
        out << "  \"SpectateView\": \"" << spectateViewStr << "\",\n";
        out << "  \"HideSpectateAvatars\": " << (sanitized.hideSpectateAvatars ? "true" : "false") << ",\n";
        const char* arenaLayoutStr = "Front";
        if (sanitized.arenaLayout == xc::protocol::PlayerLayout::Lanes) {
            arenaLayoutStr = "Lanes";
        } else if (sanitized.arenaLayout == xc::protocol::PlayerLayout::Gallery) {
            arenaLayoutStr = "Gallery";
        }
        out << "  \"LiveRankingPosition\": \"" << liveRankingPositionName(sanitized.liveRankingPosition) << "\",\n";
        out << "  \"LiveRankingOffsetX\": " << formatFloat(sanitized.liveRankingOffsetX) << ",\n";
        out << "  \"LiveRankingOffsetY\": " << formatFloat(sanitized.liveRankingOffsetY) << ",\n";
        out << "  \"LiveRankingOffsetZ\": " << formatFloat(sanitized.liveRankingOffsetZ) << ",\n";
        out << "  \"LiveRankingTiltDeg\": " << formatFloat(sanitized.liveRankingTiltDeg) << ",\n";
        out << "  \"LiveRankingScale\": " << formatFloat(sanitized.liveRankingScale) << ",\n";
        out << "  \"ArenaLayout\": \"" << arenaLayoutStr << "\",\n";
        out << "  \"QuickPlayDifficulties\": " << static_cast<unsigned>(sanitized.quickPlayDifficulties) << ",\n";
        if (sanitized.roomDefaults.has_value()) {
            const auto& rd = *sanitized.roomDefaults;
            out << "  \"RoomDefaults\": {\n";
            out << "    \"MaxPlayers\": " << static_cast<unsigned>(rd.maxPlayers) << ",\n";
            out << "    \"ResultsTimeoutSec\": " << static_cast<unsigned>(rd.resultsTimeoutSec) << ",\n";
            out << "    \"AllowScoreSubmission\": " << (rd.allowScoreSubmission ? "true" : "false") << ",\n";
            out << "    \"IsPublic\": false,\n";
            out << "    \"Layout\": " << static_cast<unsigned>(rd.layout) << ",\n";
            out << "    \"CountdownSec\": " << static_cast<unsigned>(rd.countdownSec) << ",\n";
            out << "    \"SkipResults\": " << (rd.skipResults ? "true" : "false") << ",\n";
            out << "    \"SongSelection\": " << static_cast<unsigned>(rd.songSelection) << ",\n";
            out << "    \"PerPlayerDifficulty\": " << (rd.perPlayerDifficulty ? "true" : "false") << ",\n";
            out << "    \"PerPlayerModifiers\": " << (rd.perPlayerModifiers ? "true" : "false") << "\n";
            out << "  },\n";
        } else {
            out << "  \"RoomDefaults\": null,\n";
        }
        if (sanitized.roomForbiddenMods.has_value()) {
            out << "  \"RoomForbiddenMods\": [";
            for (size_t i = 0; i < sanitized.roomForbiddenMods->size(); ++i) {
                if (i > 0) out << ", ";
                out << "\"" << escapeJson((*sanitized.roomForbiddenMods)[i]) << "\"";
            }
            out << "]\n";
        } else {
            out << "  \"RoomForbiddenMods\": null\n";
        }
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
