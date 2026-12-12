#pragma once

#include <atomic>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

#include "xc/multiplayer/http_transport.hpp"
#include "xc/protocol/models.hpp"

namespace xc::multiplayer {

template <typename T>
struct RestResult {
    bool ok = false;
    int httpStatus = 0;
    std::string error;
    T value{};

    explicit operator bool() const noexcept { return ok; }

    static RestResult<T> success(T val, int status = 200) noexcept {
        RestResult<T> r;
        r.ok = true;
        r.httpStatus = status;
        r.value = std::move(val);
        return r;
    }

    static RestResult<T> failure(std::string err, int status = 0) noexcept {
        RestResult<T> r;
        r.ok = false;
        r.httpStatus = status;
        r.error = std::move(err);
        return r;
    }
};

template <>
struct RestResult<void> {
    bool ok = false;
    int httpStatus = 0;
    std::string error;

    explicit operator bool() const noexcept { return ok; }

    static RestResult<void> success(int status = 200) noexcept {
        RestResult<void> r;
        r.ok = true;
        r.httpStatus = status;
        return r;
    }

    static RestResult<void> failure(std::string err, int status = 0) noexcept {
        RestResult<void> r;
        r.ok = false;
        r.httpStatus = status;
        r.error = std::move(err);
        return r;
    }
};

/// Response from GET /status.
struct ServerStatus {
    std::string name;
    std::string version;
    int protocolVersion = 0;
    uint16_t udpPort = 0;
    int rooms = 0;
    int players = 0;
};

/// Response from POST /rooms.
struct CreateRoomResponse {
    std::string code;
    std::string hostKey;
    uint16_t udpPort = 0;
};

/// Response from POST /quickplay?difficulties=<mask>.
struct QuickPlayResponse {
    std::string code;
    uint16_t udpPort = 0;
};

/// Entry from GET /rooms (public room browser).
struct PublicRoomInfo {
    std::string code;
    std::string name;
    bool isQuickPlay = false;
    int playerCount = 0;
    int maxPlayers = 0;
    std::string phase;
    std::string songName;
    xc::protocol::DifficultyMask difficulties = xc::protocol::DifficultyMask::None;
};

/// Per-difficulty beatmap metrics parsed from BeatSaver API response.
struct BeatSaverDiffStats {
    std::string characteristic;
    xc::protocol::Difficulty difficulty = xc::protocol::Difficulty::Normal;
    float nps = 0.0f;
    float njs = 0.0f;
    float offset = 0.0f;
    int notes = 0;
    int obstacles = 0;
    int bombs = 0;
};

/// Parsed metadata from GET https://api.beatsaver.com/maps/hash/{hash}.
struct BeatSaverMapInfo {
    std::string id;
    std::string songName;
    std::string songSubName;
    std::string songAuthorName;
    std::string levelAuthorName;
    std::string hash;
    std::string downloadUrl;
    std::string coverUrl;
    float bpm = 0.0f;
    int durationSec = 0;
    std::vector<BeatSaverDiffStats> diffs;
};

/// Pure-C++20 REST client for XC Server and BeatSaver endpoints.
/// Uses an injected IHttpTransport and a zero-dependency bounds-checked JSON parser.
class RestClient {
public:
    static constexpr const char* kBeatSaverApiBase = "https://api.beatsaver.com";
    static constexpr uint64_t kDefaultMaxSharedMapBytes = 60ULL * 1024 * 1024;
    static constexpr uint64_t kDefaultMaxBeatSaverZipBytes = 200ULL * 1024 * 1024;

    explicit RestClient(std::shared_ptr<IHttpTransport> transport = nullptr) noexcept;

    void setTransport(std::shared_ptr<IHttpTransport> transport) noexcept;
    std::shared_ptr<IHttpTransport> transport() const noexcept { return transport_; }

    /// GET /status
    RestResult<ServerStatus> getStatus(const std::string& baseUrl) const noexcept;

    /// POST /rooms
    RestResult<CreateRoomResponse> createRoom(const std::string& baseUrl) const noexcept;

    /// POST /quickplay?difficulties=<mask>
    RestResult<QuickPlayResponse> quickPlay(const std::string& baseUrl,
                                            xc::protocol::DifficultyMask difficulties) const noexcept;

    /// GET /rooms
    RestResult<std::vector<PublicRoomInfo>> getPublicRooms(const std::string& baseUrl) const noexcept;

    /// GET /maps/{hash} (streaming directly to destZipPath on disk).
    RestResult<void> downloadSharedMap(const std::string& baseUrl,
                                       const std::string& hash,
                                       const std::string& destZipPath,
                                       ProgressCallback onProgress = nullptr,
                                       const std::atomic<bool>* cancel = nullptr,
                                       uint64_t maxBytes = kDefaultMaxSharedMapBytes) const noexcept;

    /// PUT /maps/{hash}?token=<token> (streaming directly from srcZipPath on disk).
    RestResult<void> uploadSharedMap(const std::string& baseUrl,
                                     const std::string& hash,
                                     const std::string& token,
                                     const std::string& srcZipPath,
                                     const std::atomic<bool>* cancel = nullptr) const noexcept;

    /// GET https://api.beatsaver.com/maps/hash/{hash}
    RestResult<BeatSaverMapInfo> getBeatSaverMapByHash(const std::string& hash) const noexcept;

    /// Streams a BeatSaver map zip from `downloadUrl` directly to `destZipPath` on disk.
    RestResult<void> downloadBeatSaverZip(const std::string& downloadUrl,
                                          const std::string& destZipPath,
                                          ProgressCallback onProgress = nullptr,
                                          const std::atomic<bool>* cancel = nullptr,
                                          uint64_t maxBytes = kDefaultMaxBeatSaverZipBytes) const noexcept;

    // --- Pure JSON parsers (exposed for unit testing) ---

    static RestResult<ServerStatus> parseStatusJson(const std::string& json) noexcept;
    static RestResult<CreateRoomResponse> parseCreateRoomJson(const std::string& json) noexcept;
    static RestResult<QuickPlayResponse> parseQuickPlayJson(const std::string& json) noexcept;
    static RestResult<std::vector<PublicRoomInfo>> parsePublicRoomsJson(const std::string& json) noexcept;
    static RestResult<BeatSaverMapInfo> parseBeatSaverMapJson(const std::string& json,
                                                              const std::string& expectedHash = {}) noexcept;

    /// Builds a filesystem-safe folder name "<id> (<songName> - <levelAuthorName>)" <= 100 chars.
    static std::string buildBeatSaverFolderName(const BeatSaverMapInfo& info) noexcept;

    /// Percent-encodes a query parameter value.
    static std::string urlEncode(const std::string& value) noexcept;

private:
    static std::string combineUrl(const std::string& baseUrl, const std::string& path) noexcept;

    std::shared_ptr<IHttpTransport> transport_;
};

}  // namespace xc::multiplayer
