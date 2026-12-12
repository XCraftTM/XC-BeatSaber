#include "xc/multiplayer/rest_client.hpp"

#include <algorithm>
#include <cctype>
#include <chrono>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <sstream>
#include <thread>

#if defined(__linux__) && !defined(__ANDROID__)
#include <cerrno>
#include <fcntl.h>
#include <signal.h>
#include <sys/stat.h>
#include <sys/types.h>
#include <sys/wait.h>
#include <unistd.h>
#endif

namespace xc::multiplayer {
namespace {

#if !defined(__ANDROID__) && !defined(_WIN32)
constexpr const char* kUserAgent = "XC-BeatSaber-Quest/0.1";
#endif

bool iequals(std::string_view a, std::string_view b) noexcept {
    if (a.size() != b.size()) return false;
    for (size_t i = 0; i < a.size(); ++i) {
        if (std::tolower(static_cast<unsigned char>(a[i])) !=
            std::tolower(static_cast<unsigned char>(b[i]))) {
            return false;
        }
    }
    return true;
}

std::string toLowerCopy(std::string_view s) {
    std::string out(s);
    for (char& ch : out) {
        ch = static_cast<char>(std::tolower(static_cast<unsigned char>(ch)));
    }
    return out;
}

bool parseBeatSaverDifficulty(std::string_view text, xc::protocol::Difficulty& out) noexcept {
    if (iequals(text, "Easy")) {
        out = xc::protocol::Difficulty::Easy;
        return true;
    }
    if (iequals(text, "Normal")) {
        out = xc::protocol::Difficulty::Normal;
        return true;
    }
    if (iequals(text, "Hard")) {
        out = xc::protocol::Difficulty::Hard;
        return true;
    }
    if (iequals(text, "Expert")) {
        out = xc::protocol::Difficulty::Expert;
        return true;
    }
    if (iequals(text, "ExpertPlus") || iequals(text, "Expert+")) {
        out = xc::protocol::Difficulty::ExpertPlus;
        return true;
    }
    return false;
}

// Bounds-checked zero-dependency JSON cursor for XC Server & BeatSaver responses.
struct JsonCursor {
    const std::string& s;
    std::size_t pos = 0;

    void skipWs() noexcept {
        while (pos < s.size() && std::isspace(static_cast<unsigned char>(s[pos]))) {
            ++pos;
        }
    }

    char peek() noexcept {
        skipWs();
        return pos < s.size() ? s[pos] : '\0';
    }

    bool consume(char expected) noexcept {
        skipWs();
        if (pos < s.size() && s[pos] == expected) {
            ++pos;
            return true;
        }
        return false;
    }

    bool consumeNull() noexcept {
        skipWs();
        if (s.compare(pos, 4, "null") == 0) {
            pos += 4;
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

    bool parseNullableString(std::string& out) {
        if (consumeNull()) {
            out.clear();
            return true;
        }
        return parseString(out);
    }

    bool parseInt64(int64_t& out) noexcept {
        skipWs();
        if (pos >= s.size()) return false;
        const char* start = s.c_str() + pos;
        char* end = nullptr;
        errno = 0;
        long long val = std::strtoll(start, &end, 10);
        if (end == start || errno == ERANGE) {
            return false;
        }
        // Reject fractional part if someone passed a float where int is expected, unless we fall back.
        pos = static_cast<std::size_t>(end - s.c_str());
        out = static_cast<int64_t>(val);
        return true;
    }

    bool parseNumber(double& out) noexcept {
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

    bool skipValue(int depth = 0) {
        if (depth > 32) return false;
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
        bool b = false;
        if (parseBool(b) || consumeNull()) {
            return true;
        }
        double num = 0.0;
        return parseNumber(num);
    }
};

#if defined(__linux__) && !defined(__ANDROID__)

// Safe POSIX fork/exec curl transport for native Linux testing (no shell invocation).
class CurlCliHttpTransport final : public IHttpTransport {
public:
    HttpResponse getText(const std::string& url, int timeoutSec) noexcept override {
        return runTextRequest("GET", url, std::nullopt, timeoutSec);
    }

    HttpResponse postJson(const std::string& url,
                          const std::string& jsonBody,
                          int timeoutSec) noexcept override {
        return runTextRequest("POST", url, jsonBody, timeoutSec);
    }

    HttpResponse downloadToFile(const std::string& url,
                                const std::string& destFilePath,
                                uint64_t maxBytes,
                                ProgressCallback onProgress,
                                int timeoutSec,
                                const std::atomic<bool>* cancel) noexcept override {
        HttpResponse resp;
        try {
            if (cancel && cancel->load(std::memory_order_acquire)) {
                resp.error = "Download cancelled";
                return resp;
            }

            std::filesystem::path target(destFilePath);
            if (target.has_parent_path()) {
                std::error_code ec;
                std::filesystem::create_directories(target.parent_path(), ec);
            }
            std::string tmpPath = destFilePath + ".part";
            std::string hdrPath = destFilePath + ".hdr";
            {
                std::error_code ec;
                std::filesystem::remove(tmpPath, ec);
                std::filesystem::remove(hdrPath, ec);
            }

            std::vector<std::string> args = {
                "curl",
                "--silent",
                "--show-error",
                "--location",
                "--max-time", std::to_string(std::max(1, timeoutSec)),
                "--user-agent", kUserAgent,
                "--dump-header", hdrPath,
                "--output", tmpPath,
                "--write-out", "%{http_code}",
            };
            if (maxBytes > 0) {
                args.push_back("--max-filesize");
                args.push_back(std::to_string(maxBytes));
            }
            args.push_back(url);

            std::string stdoutStr;
            std::string stderrStr;
            bool abortedForSize = false;
            bool abortedForCancel = false;
            int exitCode = runCurlStreaming(
                args, nullptr, stdoutStr, stderrStr, cancel,
                [&](pid_t childPid) {
                    if (cancel && cancel->load(std::memory_order_acquire)) {
                        abortedForCancel = true;
                        kill(childPid, SIGTERM);
                        return;
                    }
                    std::error_code ec;
                    uint64_t currentBytes = 0;
                    if (std::filesystem::exists(tmpPath, ec)) {
                        currentBytes = std::filesystem::file_size(tmpPath, ec);
                    }
                    if (maxBytes > 0 && currentBytes > maxBytes) {
                        abortedForSize = true;
                        kill(childPid, SIGTERM);
                        return;
                    }
                    if (onProgress && currentBytes > 0) {
                        uint64_t totalBytes = parseContentLengthFromHeaderFile(hdrPath);
                        try {
                            onProgress(currentBytes, totalBytes);
                        } catch (...) {
                        }
                    }
                });

            uint64_t finalSize = 0;
            {
                std::error_code ec;
                if (std::filesystem::exists(tmpPath, ec)) {
                    finalSize = std::filesystem::file_size(tmpPath, ec);
                }
            }
            uint64_t totalBytes = parseContentLengthFromHeaderFile(hdrPath);
            {
                std::error_code ec;
                std::filesystem::remove(hdrPath, ec);
            }

            if (abortedForCancel) {
                std::error_code ec;
                std::filesystem::remove(tmpPath, ec);
                resp.error = "Download cancelled";
                return resp;
            }
            if (abortedForSize || (maxBytes > 0 && finalSize > maxBytes)) {
                std::error_code ec;
                std::filesystem::remove(tmpPath, ec);
                resp.error = "Downloaded file exceeds maximum size limit";
                return resp;
            }

            resp.statusCode = parseHttpCode(stdoutStr);
            if (exitCode != 0) {
                std::error_code ec;
                std::filesystem::remove(tmpPath, ec);
                resp.error = stderrStr.empty() ? ("curl failed with exit code " + std::to_string(exitCode)) : stderrStr;
                return resp;
            }

            if (resp.statusCode < 200 || resp.statusCode >= 300) {
                std::error_code ec;
                std::filesystem::remove(tmpPath, ec);
                resp.error = "HTTP " + std::to_string(resp.statusCode);
                return resp;
            }

            std::error_code ec;
            std::filesystem::rename(tmpPath, target, ec);
            if (ec) {
                std::filesystem::remove(tmpPath, ec);
                resp.error = "Failed to move downloaded file into place";
                return resp;
            }

            if (onProgress) {
                try {
                    onProgress(finalSize, totalBytes > 0 ? totalBytes : finalSize);
                } catch (...) {
                }
            }
            return resp;
        } catch (const std::exception& ex) {
            resp.error = ex.what();
            return resp;
        } catch (...) {
            resp.error = "Unknown error during downloadToFile";
            return resp;
        }
    }

    HttpResponse uploadFile(const std::string& url,
                            const std::string& srcFilePath,
                            const std::string& contentType,
                            int timeoutSec,
                            const std::atomic<bool>* cancel) noexcept override {
        HttpResponse resp;
        try {
            std::error_code ec;
            if (!std::filesystem::exists(srcFilePath, ec)) {
                resp.error = "Upload source file does not exist";
                return resp;
            }
            if (cancel && cancel->load(std::memory_order_acquire)) {
                resp.error = "Upload cancelled";
                return resp;
            }

            std::string bodyTmp = srcFilePath + ".upload-resp.tmp";
            std::filesystem::remove(bodyTmp, ec);

            std::vector<std::string> args = {
                "curl",
                "--silent",
                "--show-error",
                "--max-time", std::to_string(std::max(1, timeoutSec)),
                "--user-agent", kUserAgent,
                "-X", "PUT",
                "-H", "Content-Type: " + (contentType.empty() ? std::string("application/octet-stream") : contentType),
                "--upload-file", srcFilePath,
                "--output", bodyTmp,
                "--write-out", "%{http_code}",
                url,
            };

            std::string stdoutStr;
            std::string stderrStr;
            bool abortedForCancel = false;
            int exitCode = runCurlStreaming(
                args, nullptr, stdoutStr, stderrStr, cancel,
                [&](pid_t childPid) {
                    if (cancel && cancel->load(std::memory_order_acquire)) {
                        abortedForCancel = true;
                        kill(childPid, SIGTERM);
                    }
                });

            if (std::filesystem::exists(bodyTmp, ec)) {
                std::ifstream bf(bodyTmp, std::ios::binary);
                std::ostringstream ss;
                ss << bf.rdbuf();
                resp.body = ss.str();
                std::filesystem::remove(bodyTmp, ec);
            }

            if (abortedForCancel) {
                resp.error = "Upload cancelled";
                return resp;
            }
            resp.statusCode = parseHttpCode(stdoutStr);
            if (exitCode != 0) {
                resp.error = stderrStr.empty() ? ("curl failed with exit code " + std::to_string(exitCode)) : stderrStr;
            }
            return resp;
        } catch (const std::exception& ex) {
            resp.error = ex.what();
            return resp;
        } catch (...) {
            resp.error = "Unknown error during uploadFile";
            return resp;
        }
    }

private:
    static int parseHttpCode(const std::string& codeText) noexcept {
        if (codeText.empty()) return 0;
        char* end = nullptr;
        long code = std::strtol(codeText.c_str(), &end, 10);
        if (end == codeText.c_str() || code < 0 || code > 999) return 0;
        return static_cast<int>(code);
    }

    static uint64_t parseContentLengthFromHeaderFile(const std::string& hdrPath) noexcept {
        try {
            std::ifstream in(hdrPath);
            if (!in.is_open()) return 0;
            uint64_t len = 0;
            std::string line;
            while (std::getline(in, line)) {
                constexpr std::string_view kPrefix = "content-length:";
                if (line.size() >= kPrefix.size() && iequals(std::string_view(line.data(), kPrefix.size()), kPrefix)) {
                    const char* p = line.c_str() + kPrefix.size();
                    while (*p && std::isspace(static_cast<unsigned char>(*p))) ++p;
                    char* end = nullptr;
                    unsigned long long v = std::strtoull(p, &end, 10);
                    if (end != p) {
                        len = static_cast<uint64_t>(v);
                    }
                }
            }
            return len;
        } catch (...) {
            return 0;
        }
    }

    HttpResponse runTextRequest(const std::string& method,
                                const std::string& url,
                                const std::optional<std::string>& body,
                                int timeoutSec) noexcept {
        HttpResponse resp;
        try {
            // Use a sentinel marker to separate body from trailing %{http_code}.
            static constexpr const char* kMarker = "\n__XC_HTTP_CODE__:";
            std::vector<std::string> args = {
                "curl",
                "--silent",
                "--show-error",
                "--location",
                "--max-time", std::to_string(std::max(1, timeoutSec)),
                "--user-agent", kUserAgent,
                "-X", method,
                "--write-out", std::string(kMarker) + "%{http_code}",
            };
            if (body.has_value()) {
                if (!body->empty()) {
                    args.push_back("-H");
                    args.push_back("Content-Type: application/json");
                    args.push_back("--data-binary");
                    args.push_back("@-");
                } else {
                    args.push_back("-H");
                    args.push_back("Content-Length: 0");
                }
            }
            args.push_back(url);

            const std::string* stdinPtr = (body.has_value() && !body->empty()) ? &(*body) : nullptr;
            std::string stdoutStr;
            std::string stderrStr;
            int exitCode = runCurlStreaming(args, stdinPtr, stdoutStr, stderrStr, nullptr, nullptr);

            auto markerPos = stdoutStr.rfind(kMarker);
            if (markerPos != std::string::npos) {
                resp.body = stdoutStr.substr(0, markerPos);
                resp.statusCode = parseHttpCode(stdoutStr.substr(markerPos + std::strlen(kMarker)));
            } else {
                resp.body = std::move(stdoutStr);
            }

            if (exitCode != 0) {
                resp.error = stderrStr.empty() ? ("curl failed with exit code " + std::to_string(exitCode)) : stderrStr;
            }
            return resp;
        } catch (const std::exception& ex) {
            resp.error = ex.what();
            return resp;
        } catch (...) {
            resp.error = "Unknown error during HTTP request";
            return resp;
        }
    }

    static int runCurlStreaming(const std::vector<std::string>& args,
                                const std::string* stdinData,
                                std::string& stdoutOut,
                                std::string& stderrOut,
                                const std::atomic<bool>* cancel,
                                std::function<void(pid_t)> pollHook) {
        int outPipe[2] = {-1, -1};
        int errPipe[2] = {-1, -1};
        int inPipe[2] = {-1, -1};

        if (pipe(outPipe) != 0) return -1;
        if (pipe(errPipe) != 0) {
            close(outPipe[0]);
            close(outPipe[1]);
            return -1;
        }
        if (stdinData && pipe(inPipe) != 0) {
            close(outPipe[0]);
            close(outPipe[1]);
            close(errPipe[0]);
            close(errPipe[1]);
            return -1;
        }

        pid_t pid = fork();
        if (pid < 0) {
            close(outPipe[0]); close(outPipe[1]);
            close(errPipe[0]); close(errPipe[1]);
            if (stdinData) { close(inPipe[0]); close(inPipe[1]); }
            return -1;
        }

        if (pid == 0) {
            dup2(outPipe[1], STDOUT_FILENO);
            dup2(errPipe[1], STDERR_FILENO);
            if (stdinData) {
                dup2(inPipe[0], STDIN_FILENO);
            }
            close(outPipe[0]); close(outPipe[1]);
            close(errPipe[0]); close(errPipe[1]);
            if (stdinData) { close(inPipe[0]); close(inPipe[1]); }

            std::vector<char*> cArgs;
            cArgs.reserve(args.size() + 1);
            for (const auto& a : args) {
                cArgs.push_back(const_cast<char*>(a.c_str()));
            }
            cArgs.push_back(nullptr);
            execvp("curl", cArgs.data());
            _exit(127);
        }

        close(outPipe[1]);
        close(errPipe[1]);
        if (stdinData) {
            close(inPipe[0]);
            const char* p = stdinData->data();
            size_t rem = stdinData->size();
            while (rem > 0) {
                ssize_t w = write(inPipe[1], p, rem);
                if (w <= 0) break;
                p += w;
                rem -= static_cast<size_t>(w);
            }
            close(inPipe[1]);
        }

        fcntl(outPipe[0], F_SETFL, O_NONBLOCK);
        fcntl(errPipe[0], F_SETFL, O_NONBLOCK);

        auto drainFd = [](int fd, std::string& dst) {
            char buf[4096];
            for (;;) {
                ssize_t n = read(fd, buf, sizeof(buf));
                if (n > 0) {
                    if (dst.size() < 2 * 1024 * 1024) {
                        dst.append(buf, static_cast<size_t>(n));
                    }
                } else {
                    break;
                }
            }
        };

        int status = 0;
        bool exited = false;
        while (!exited) {
            drainFd(outPipe[0], stdoutOut);
            drainFd(errPipe[0], stderrOut);

            pid_t w = waitpid(pid, &status, WNOHANG);
            if (w == pid) {
                exited = true;
                break;
            }
            if (w < 0 && errno != EINTR) {
                break;
            }
            if (pollHook) {
                pollHook(pid);
            } else if (cancel && cancel->load(std::memory_order_acquire)) {
                kill(pid, SIGTERM);
            }
            std::this_thread::sleep_for(std::chrono::milliseconds(15));
        }

        drainFd(outPipe[0], stdoutOut);
        drainFd(errPipe[0], stderrOut);
        close(outPipe[0]);
        close(errPipe[0]);

        if (exited && WIFEXITED(status)) {
            return WEXITSTATUS(status);
        }
        return -1;
    }
};

#endif

}  // namespace

std::shared_ptr<IHttpTransport> createDefaultHttpTransport() noexcept {
#if defined(__linux__) && !defined(__ANDROID__)
    try {
        return std::make_shared<CurlCliHttpTransport>();
    } catch (...) {
        return nullptr;
    }
#else
    return nullptr;
#endif
}

RestClient::RestClient(std::shared_ptr<IHttpTransport> transport) noexcept
    : transport_(transport ? std::move(transport) : createDefaultHttpTransport()) {}

void RestClient::setTransport(std::shared_ptr<IHttpTransport> transport) noexcept {
    transport_ = std::move(transport);
}

std::string RestClient::combineUrl(const std::string& baseUrl, const std::string& path) noexcept {
    try {
        std::string b = baseUrl;
        while (!b.empty() && b.back() == '/') {
            b.pop_back();
        }
        std::string p = path;
        while (!p.empty() && p.front() == '/') {
            p.erase(p.begin());
        }
        return b + "/" + p;
    } catch (...) {
        return {};
    }
}

std::string RestClient::urlEncode(const std::string& value) noexcept {
    try {
        std::string out;
        out.reserve(value.size() * 2);
        static constexpr char kHex[] = "0123456789ABCDEF";
        for (unsigned char c : value) {
            if (std::isalnum(c) || c == '-' || c == '_' || c == '.' || c == '~') {
                out.push_back(static_cast<char>(c));
            } else {
                out.push_back('%');
                out.push_back(kHex[(c >> 4) & 0x0F]);
                out.push_back(kHex[c & 0x0F]);
            }
        }
        return out;
    } catch (...) {
        return {};
    }
}

std::string RestClient::buildBeatSaverFolderName(const BeatSaverMapInfo& info) noexcept {
    try {
        std::string raw = info.id + " (" + info.songName + " - " + info.levelAuthorName + ")";
        std::string cleaned;
        cleaned.reserve(raw.size());
        for (unsigned char c : raw) {
            if (c < 0x20 || c == '/' || c == '\\' || c == ':' || c == '*' ||
                c == '?' || c == '"' || c == '<' || c == '>' || c == '|') {
                cleaned.push_back('_');
            } else {
                cleaned.push_back(static_cast<char>(c));
            }
        }
        while (!cleaned.empty() && (cleaned.front() == ' ' || cleaned.front() == '.')) {
            cleaned.erase(cleaned.begin());
        }
        while (!cleaned.empty() && (cleaned.back() == ' ' || cleaned.back() == '.')) {
            cleaned.pop_back();
        }
        if (cleaned.size() > 100) {
            cleaned.resize(100);
        }
        if (cleaned.empty()) {
            cleaned = info.hash.empty() ? "XC_Map" : ("XC_" + info.hash.substr(0, 16));
        }
        return cleaned;
    } catch (...) {
        return "XC_Map";
    }
}

RestResult<ServerStatus> RestClient::parseStatusJson(const std::string& json) noexcept {
    try {
        JsonCursor cur{json, 0};
        if (!cur.consume('{')) {
            return RestResult<ServerStatus>::failure("Invalid JSON object in /status response");
        }
        ServerStatus out;
        if (!cur.consume('}')) {
            while (cur.pos < json.size()) {
                std::string key;
                if (!cur.parseString(key) || !cur.consume(':')) {
                    return RestResult<ServerStatus>::failure("Malformed /status JSON");
                }
                if (key == "name") {
                    if (!cur.parseNullableString(out.name)) return RestResult<ServerStatus>::failure("Invalid name");
                } else if (key == "version") {
                    if (!cur.parseNullableString(out.version)) return RestResult<ServerStatus>::failure("Invalid version");
                } else if (key == "protocolVersion") {
                    int64_t v = 0;
                    if (!cur.parseInt64(v)) return RestResult<ServerStatus>::failure("Invalid protocolVersion");
                    out.protocolVersion = static_cast<int>(v);
                } else if (key == "udpPort") {
                    int64_t v = 0;
                    if (!cur.parseInt64(v) || v <= 0 || v > 65535) return RestResult<ServerStatus>::failure("Invalid udpPort");
                    out.udpPort = static_cast<uint16_t>(v);
                } else if (key == "rooms") {
                    int64_t v = 0;
                    if (!cur.parseInt64(v)) return RestResult<ServerStatus>::failure("Invalid rooms");
                    out.rooms = static_cast<int>(v);
                } else if (key == "players") {
                    int64_t v = 0;
                    if (!cur.parseInt64(v)) return RestResult<ServerStatus>::failure("Invalid players");
                    out.players = static_cast<int>(v);
                } else {
                    if (!cur.skipValue()) return RestResult<ServerStatus>::failure("Failed skipping field in /status");
                }
                if (cur.consume('}')) break;
                if (!cur.consume(',')) return RestResult<ServerStatus>::failure("Expected comma in /status JSON");
            }
        }
        if (out.protocolVersion <= 0 || out.udpPort == 0) {
            return RestResult<ServerStatus>::failure("Missing required fields in /status response");
        }
        return RestResult<ServerStatus>::success(std::move(out));
    } catch (...) {
        return RestResult<ServerStatus>::failure("Exception parsing /status JSON");
    }
}

RestResult<CreateRoomResponse> RestClient::parseCreateRoomJson(const std::string& json) noexcept {
    try {
        JsonCursor cur{json, 0};
        if (!cur.consume('{')) {
            return RestResult<CreateRoomResponse>::failure("Invalid JSON object in POST /rooms response");
        }
        CreateRoomResponse out;
        if (!cur.consume('}')) {
            while (cur.pos < json.size()) {
                std::string key;
                if (!cur.parseString(key) || !cur.consume(':')) {
                    return RestResult<CreateRoomResponse>::failure("Malformed POST /rooms JSON");
                }
                if (key == "code") {
                    if (!cur.parseString(out.code)) return RestResult<CreateRoomResponse>::failure("Invalid code");
                } else if (key == "hostKey") {
                    if (!cur.parseString(out.hostKey)) return RestResult<CreateRoomResponse>::failure("Invalid hostKey");
                } else if (key == "udpPort") {
                    int64_t v = 0;
                    if (!cur.parseInt64(v) || v <= 0 || v > 65535) return RestResult<CreateRoomResponse>::failure("Invalid udpPort");
                    out.udpPort = static_cast<uint16_t>(v);
                } else {
                    if (!cur.skipValue()) return RestResult<CreateRoomResponse>::failure("Failed skipping field in POST /rooms");
                }
                if (cur.consume('}')) break;
                if (!cur.consume(',')) return RestResult<CreateRoomResponse>::failure("Expected comma in POST /rooms JSON");
            }
        }
        if (out.code.empty() || out.hostKey.empty() || out.udpPort == 0) {
            return RestResult<CreateRoomResponse>::failure("Missing code/hostKey/udpPort in POST /rooms response");
        }
        return RestResult<CreateRoomResponse>::success(std::move(out), 201);
    } catch (...) {
        return RestResult<CreateRoomResponse>::failure("Exception parsing POST /rooms JSON");
    }
}

RestResult<QuickPlayResponse> RestClient::parseQuickPlayJson(const std::string& json) noexcept {
    try {
        JsonCursor cur{json, 0};
        if (!cur.consume('{')) {
            return RestResult<QuickPlayResponse>::failure("Invalid JSON object in POST /quickplay response");
        }
        QuickPlayResponse out;
        if (!cur.consume('}')) {
            while (cur.pos < json.size()) {
                std::string key;
                if (!cur.parseString(key) || !cur.consume(':')) {
                    return RestResult<QuickPlayResponse>::failure("Malformed POST /quickplay JSON");
                }
                if (key == "code") {
                    if (!cur.parseString(out.code)) return RestResult<QuickPlayResponse>::failure("Invalid code");
                } else if (key == "udpPort") {
                    int64_t v = 0;
                    if (!cur.parseInt64(v) || v <= 0 || v > 65535) return RestResult<QuickPlayResponse>::failure("Invalid udpPort");
                    out.udpPort = static_cast<uint16_t>(v);
                } else {
                    if (!cur.skipValue()) return RestResult<QuickPlayResponse>::failure("Failed skipping field in POST /quickplay");
                }
                if (cur.consume('}')) break;
                if (!cur.consume(',')) return RestResult<QuickPlayResponse>::failure("Expected comma in POST /quickplay JSON");
            }
        }
        if (out.code.empty() || out.udpPort == 0) {
            return RestResult<QuickPlayResponse>::failure("Missing code/udpPort in POST /quickplay response");
        }
        return RestResult<QuickPlayResponse>::success(std::move(out));
    } catch (...) {
        return RestResult<QuickPlayResponse>::failure("Exception parsing POST /quickplay JSON");
    }
}

RestResult<std::vector<PublicRoomInfo>> RestClient::parsePublicRoomsJson(const std::string& json) noexcept {
    try {
        JsonCursor cur{json, 0};
        if (!cur.consume('[')) {
            return RestResult<std::vector<PublicRoomInfo>>::failure("Invalid JSON array in GET /rooms response");
        }
        std::vector<PublicRoomInfo> rooms;
        if (cur.consume(']')) {
            return RestResult<std::vector<PublicRoomInfo>>::success(std::move(rooms));
        }

        while (cur.pos < json.size()) {
            if (!cur.consume('{')) {
                return RestResult<std::vector<PublicRoomInfo>>::failure("Expected object in GET /rooms array");
            }
            PublicRoomInfo info;
            if (!cur.consume('}')) {
                while (cur.pos < json.size()) {
                    std::string key;
                    if (!cur.parseString(key) || !cur.consume(':')) {
                        return RestResult<std::vector<PublicRoomInfo>>::failure("Malformed room entry in GET /rooms");
                    }
                    if (key == "code") {
                        if (!cur.parseNullableString(info.code)) return RestResult<std::vector<PublicRoomInfo>>::failure("Invalid code");
                    } else if (key == "name") {
                        if (!cur.parseNullableString(info.name)) return RestResult<std::vector<PublicRoomInfo>>::failure("Invalid name");
                    } else if (key == "kind") {
                        std::string kindStr;
                        if (cur.parseNullableString(kindStr)) {
                            info.isQuickPlay = iequals(kindStr, "QuickPlay");
                        } else {
                            int64_t kindInt = 0;
                            if (!cur.parseInt64(kindInt)) return RestResult<std::vector<PublicRoomInfo>>::failure("Invalid kind");
                            info.isQuickPlay = (kindInt == static_cast<int64_t>(xc::protocol::RoomKind::QuickPlay));
                        }
                    } else if (key == "playerCount") {
                        int64_t v = 0;
                        if (!cur.parseInt64(v)) return RestResult<std::vector<PublicRoomInfo>>::failure("Invalid playerCount");
                        info.playerCount = static_cast<int>(v);
                    } else if (key == "maxPlayers") {
                        int64_t v = 0;
                        if (!cur.parseInt64(v)) return RestResult<std::vector<PublicRoomInfo>>::failure("Invalid maxPlayers");
                        info.maxPlayers = static_cast<int>(v);
                    } else if (key == "phase") {
                        if (!cur.parseNullableString(info.phase)) return RestResult<std::vector<PublicRoomInfo>>::failure("Invalid phase");
                    } else if (key == "songName") {
                        if (!cur.parseNullableString(info.songName)) return RestResult<std::vector<PublicRoomInfo>>::failure("Invalid songName");
                    } else if (key == "difficulties") {
                        int64_t v = 0;
                        if (!cur.parseInt64(v)) return RestResult<std::vector<PublicRoomInfo>>::failure("Invalid difficulties");
                        info.difficulties = static_cast<xc::protocol::DifficultyMask>(static_cast<uint8_t>(v & 0xFF));
                    } else {
                        if (!cur.skipValue()) return RestResult<std::vector<PublicRoomInfo>>::failure("Failed skipping room field");
                    }
                    if (cur.consume('}')) break;
                    if (!cur.consume(',')) return RestResult<std::vector<PublicRoomInfo>>::failure("Expected comma in room object");
                }
            }
            rooms.push_back(std::move(info));
            if (cur.consume(']')) break;
            if (!cur.consume(',')) return RestResult<std::vector<PublicRoomInfo>>::failure("Expected comma in GET /rooms array");
        }
        return RestResult<std::vector<PublicRoomInfo>>::success(std::move(rooms));
    } catch (...) {
        return RestResult<std::vector<PublicRoomInfo>>::failure("Exception parsing GET /rooms JSON");
    }
}

RestResult<BeatSaverMapInfo> RestClient::parseBeatSaverMapJson(const std::string& json,
                                                               const std::string& expectedHash) noexcept {
    try {
        JsonCursor cur{json, 0};
        if (!cur.consume('{')) {
            return RestResult<BeatSaverMapInfo>::failure("Invalid JSON object in BeatSaver response");
        }

        BeatSaverMapInfo info;
        struct VersionEntry {
            std::string hash;
            std::string downloadUrl;
            std::string coverUrl;
            std::vector<BeatSaverDiffStats> diffs;
        };
        std::vector<VersionEntry> versions;

        if (!cur.consume('}')) {
            while (cur.pos < json.size()) {
                std::string key;
                if (!cur.parseString(key) || !cur.consume(':')) {
                    return RestResult<BeatSaverMapInfo>::failure("Malformed BeatSaver JSON");
                }
                if (key == "id") {
                    if (!cur.parseNullableString(info.id)) return RestResult<BeatSaverMapInfo>::failure("Invalid BeatSaver id");
                } else if (key == "metadata") {
                    if (cur.consume('{')) {
                        if (!cur.consume('}')) {
                            while (cur.pos < json.size()) {
                                std::string mKey;
                                if (!cur.parseString(mKey) || !cur.consume(':')) {
                                    return RestResult<BeatSaverMapInfo>::failure("Malformed BeatSaver metadata");
                                }
                                if (mKey == "songName") {
                                    if (!cur.parseNullableString(info.songName)) return RestResult<BeatSaverMapInfo>::failure("Invalid songName");
                                } else if (mKey == "songSubName") {
                                    if (!cur.parseNullableString(info.songSubName)) return RestResult<BeatSaverMapInfo>::failure("Invalid songSubName");
                                } else if (mKey == "songAuthorName") {
                                    if (!cur.parseNullableString(info.songAuthorName)) return RestResult<BeatSaverMapInfo>::failure("Invalid songAuthorName");
                                } else if (mKey == "levelAuthorName") {
                                    if (!cur.parseNullableString(info.levelAuthorName)) return RestResult<BeatSaverMapInfo>::failure("Invalid levelAuthorName");
                                } else if (mKey == "bpm") {
                                    double bpmVal = 0.0;
                                    if (cur.parseNumber(bpmVal)) {
                                        info.bpm = static_cast<float>(bpmVal);
                                    } else if (!cur.consumeNull()) {
                                        return RestResult<BeatSaverMapInfo>::failure("Invalid bpm");
                                    }
                                } else if (mKey == "duration") {
                                    double durVal = 0.0;
                                    if (cur.parseNumber(durVal)) {
                                        info.durationSec = static_cast<int>(durVal);
                                    } else if (!cur.consumeNull()) {
                                        return RestResult<BeatSaverMapInfo>::failure("Invalid duration");
                                    }
                                } else {
                                    if (!cur.skipValue()) return RestResult<BeatSaverMapInfo>::failure("Failed skipping metadata field");
                                }
                                if (cur.consume('}')) break;
                                if (!cur.consume(',')) return RestResult<BeatSaverMapInfo>::failure("Expected comma in metadata");
                            }
                        }
                    } else if (!cur.skipValue()) {
                        return RestResult<BeatSaverMapInfo>::failure("Invalid metadata field");
                    }
                } else if (key == "versions") {
                    if (cur.consume('[')) {
                        if (!cur.consume(']')) {
                            while (cur.pos < json.size()) {
                                if (!cur.consume('{')) {
                                    return RestResult<BeatSaverMapInfo>::failure("Expected version object");
                                }
                                VersionEntry ve;
                                if (!cur.consume('}')) {
                                    while (cur.pos < json.size()) {
                                        std::string vKey;
                                        if (!cur.parseString(vKey) || !cur.consume(':')) {
                                            return RestResult<BeatSaverMapInfo>::failure("Malformed version object");
                                        }
                                        if (vKey == "hash") {
                                            if (!cur.parseNullableString(ve.hash)) return RestResult<BeatSaverMapInfo>::failure("Invalid version hash");
                                        } else if (vKey == "downloadURL") {
                                            if (!cur.parseNullableString(ve.downloadUrl)) return RestResult<BeatSaverMapInfo>::failure("Invalid downloadURL");
                                        } else if (vKey == "coverURL") {
                                            if (!cur.parseNullableString(ve.coverUrl)) return RestResult<BeatSaverMapInfo>::failure("Invalid coverURL");
                                        } else if (vKey == "diffs") {
                                            if (cur.consume('[')) {
                                                if (!cur.consume(']')) {
                                                    while (cur.pos < json.size()) {
                                                        if (!cur.consume('{')) {
                                                            return RestResult<BeatSaverMapInfo>::failure("Expected diff object");
                                                        }
                                                        BeatSaverDiffStats ds;
                                                        bool hasDiff = false;
                                                        if (!cur.consume('}')) {
                                                            while (cur.pos < json.size()) {
                                                                std::string dKey;
                                                                if (!cur.parseString(dKey) || !cur.consume(':')) {
                                                                    return RestResult<BeatSaverMapInfo>::failure("Malformed diff object");
                                                                }
                                                                if (dKey == "characteristic") {
                                                                    if (!cur.parseNullableString(ds.characteristic)) return RestResult<BeatSaverMapInfo>::failure("Invalid diff characteristic");
                                                                } else if (dKey == "difficulty") {
                                                                    std::string diffStr;
                                                                    if (!cur.parseNullableString(diffStr)) return RestResult<BeatSaverMapInfo>::failure("Invalid diff difficulty");
                                                                    hasDiff = parseBeatSaverDifficulty(diffStr, ds.difficulty);
                                                                } else if (dKey == "nps") {
                                                                    double val = 0.0;
                                                                    if (cur.parseNumber(val)) {
                                                                        ds.nps = static_cast<float>(val);
                                                                    } else if (!cur.consumeNull()) {
                                                                        return RestResult<BeatSaverMapInfo>::failure("Invalid diff nps");
                                                                    }
                                                                } else if (dKey == "njs") {
                                                                    double val = 0.0;
                                                                    if (cur.parseNumber(val)) {
                                                                        ds.njs = static_cast<float>(val);
                                                                    } else if (!cur.consumeNull()) {
                                                                        return RestResult<BeatSaverMapInfo>::failure("Invalid diff njs");
                                                                    }
                                                                } else if (dKey == "offset") {
                                                                    double val = 0.0;
                                                                    if (cur.parseNumber(val)) {
                                                                        ds.offset = static_cast<float>(val);
                                                                    } else if (!cur.consumeNull()) {
                                                                        return RestResult<BeatSaverMapInfo>::failure("Invalid diff offset");
                                                                    }
                                                                } else if (dKey == "notes") {
                                                                    double val = 0.0;
                                                                    if (cur.parseNumber(val)) {
                                                                        ds.notes = static_cast<int>(val);
                                                                    } else if (!cur.consumeNull()) {
                                                                        return RestResult<BeatSaverMapInfo>::failure("Invalid diff notes");
                                                                    }
                                                                } else if (dKey == "obstacles") {
                                                                    double val = 0.0;
                                                                    if (cur.parseNumber(val)) {
                                                                        ds.obstacles = static_cast<int>(val);
                                                                    } else if (!cur.consumeNull()) {
                                                                        return RestResult<BeatSaverMapInfo>::failure("Invalid diff obstacles");
                                                                    }
                                                                } else if (dKey == "bombs") {
                                                                    double val = 0.0;
                                                                    if (cur.parseNumber(val)) {
                                                                        ds.bombs = static_cast<int>(val);
                                                                    } else if (!cur.consumeNull()) {
                                                                        return RestResult<BeatSaverMapInfo>::failure("Invalid diff bombs");
                                                                    }
                                                                } else {
                                                                    if (!cur.skipValue()) return RestResult<BeatSaverMapInfo>::failure("Failed skipping diff field");
                                                                }
                                                                if (cur.consume('}')) break;
                                                                if (!cur.consume(',')) return RestResult<BeatSaverMapInfo>::failure("Expected comma in diff");
                                                            }
                                                        }
                                                        if (hasDiff) {
                                                            ve.diffs.push_back(std::move(ds));
                                                        }
                                                        if (cur.consume(']')) break;
                                                        if (!cur.consume(',')) return RestResult<BeatSaverMapInfo>::failure("Expected comma in diffs array");
                                                    }
                                                }
                                            } else if (!cur.skipValue()) {
                                                return RestResult<BeatSaverMapInfo>::failure("Invalid diffs field");
                                            }
                                        } else {
                                            if (!cur.skipValue()) return RestResult<BeatSaverMapInfo>::failure("Failed skipping version field");
                                        }
                                        if (cur.consume('}')) break;
                                        if (!cur.consume(',')) return RestResult<BeatSaverMapInfo>::failure("Expected comma in version");
                                    }
                                }
                                versions.push_back(std::move(ve));
                                if (cur.consume(']')) break;
                                if (!cur.consume(',')) return RestResult<BeatSaverMapInfo>::failure("Expected comma in versions array");
                            }
                        }
                    } else if (!cur.skipValue()) {
                        return RestResult<BeatSaverMapInfo>::failure("Invalid versions field");
                    }
                } else {
                    if (!cur.skipValue()) return RestResult<BeatSaverMapInfo>::failure("Failed skipping BeatSaver field");
                }
                if (cur.consume('}')) break;
                if (!cur.consume(',')) return RestResult<BeatSaverMapInfo>::failure("Expected comma in BeatSaver JSON");
            }
        }

        VersionEntry* matched = nullptr;
        if (!expectedHash.empty()) {
            for (auto& v : versions) {
                if (iequals(v.hash, expectedHash)) {
                    matched = &v;
                    break;
                }
            }
            if (!matched) {
                return RestResult<BeatSaverMapInfo>::failure("BeatSaver response has no version matching hash");
            }
        } else if (!versions.empty()) {
            matched = &versions.front();
        }

        if (!matched || matched->downloadUrl.empty()) {
            return RestResult<BeatSaverMapInfo>::failure("BeatSaver response missing downloadURL");
        }

        info.hash = std::move(matched->hash);
        info.downloadUrl = std::move(matched->downloadUrl);
        info.coverUrl = std::move(matched->coverUrl);
        info.diffs = std::move(matched->diffs);
        return RestResult<BeatSaverMapInfo>::success(std::move(info));
    } catch (...) {
        return RestResult<BeatSaverMapInfo>::failure("Exception parsing BeatSaver JSON");
    }
}

RestResult<ServerStatus> RestClient::getStatus(const std::string& baseUrl) const noexcept {
    if (!transport_) {
        return RestResult<ServerStatus>::failure("HTTP transport not configured");
    }
    HttpResponse resp = transport_->getText(combineUrl(baseUrl, "status"), 10);
    if (!resp.isSuccess()) {
        std::string err = !resp.error.empty() ? resp.error : ("HTTP " + std::to_string(resp.statusCode) + ": " + resp.body);
        return RestResult<ServerStatus>::failure(std::move(err), resp.statusCode);
    }
    auto parsed = parseStatusJson(resp.body);
    parsed.httpStatus = resp.statusCode;
    return parsed;
}

RestResult<CreateRoomResponse> RestClient::createRoom(const std::string& baseUrl) const noexcept {
    if (!transport_) {
        return RestResult<CreateRoomResponse>::failure("HTTP transport not configured");
    }
    HttpResponse resp = transport_->postJson(combineUrl(baseUrl, "rooms"), "", 10);
    if (!resp.isSuccess()) {
        std::string err = !resp.error.empty() ? resp.error : ("HTTP " + std::to_string(resp.statusCode) + ": " + resp.body);
        return RestResult<CreateRoomResponse>::failure(std::move(err), resp.statusCode);
    }
    auto parsed = parseCreateRoomJson(resp.body);
    parsed.httpStatus = resp.statusCode;
    return parsed;
}

RestResult<QuickPlayResponse> RestClient::quickPlay(const std::string& baseUrl,
                                                    xc::protocol::DifficultyMask difficulties) const noexcept {
    if (!transport_) {
        return RestResult<QuickPlayResponse>::failure("HTTP transport not configured");
    }
    std::string path = "quickplay?difficulties=" + std::to_string(static_cast<unsigned>(difficulties));
    HttpResponse resp = transport_->postJson(combineUrl(baseUrl, path), "", 10);
    if (!resp.isSuccess()) {
        std::string err = !resp.error.empty() ? resp.error : ("HTTP " + std::to_string(resp.statusCode) + ": " + resp.body);
        return RestResult<QuickPlayResponse>::failure(std::move(err), resp.statusCode);
    }
    auto parsed = parseQuickPlayJson(resp.body);
    parsed.httpStatus = resp.statusCode;
    return parsed;
}

RestResult<std::vector<PublicRoomInfo>> RestClient::getPublicRooms(const std::string& baseUrl) const noexcept {
    if (!transport_) {
        return RestResult<std::vector<PublicRoomInfo>>::failure("HTTP transport not configured");
    }
    HttpResponse resp = transport_->getText(combineUrl(baseUrl, "rooms"), 10);
    if (!resp.isSuccess()) {
        std::string err = !resp.error.empty() ? resp.error : ("HTTP " + std::to_string(resp.statusCode) + ": " + resp.body);
        return RestResult<std::vector<PublicRoomInfo>>::failure(std::move(err), resp.statusCode);
    }
    auto parsed = parsePublicRoomsJson(resp.body);
    parsed.httpStatus = resp.statusCode;
    return parsed;
}

RestResult<void> RestClient::downloadSharedMap(const std::string& baseUrl,
                                               const std::string& hash,
                                               const std::string& destZipPath,
                                               ProgressCallback onProgress,
                                               const std::atomic<bool>* cancel,
                                               uint64_t maxBytes) const noexcept {
    if (!transport_) {
        return RestResult<void>::failure("HTTP transport not configured");
    }
    if (!xc::protocol::LevelRef::IsValidCustomHash(hash)) {
        return RestResult<void>::failure("Invalid beatmap hash");
    }
    HttpResponse resp = transport_->downloadToFile(
        combineUrl(baseUrl, "maps/" + hash), destZipPath, maxBytes, std::move(onProgress), 120, cancel);
    if (!resp.isSuccess()) {
        std::string err = !resp.error.empty() ? resp.error : ("HTTP " + std::to_string(resp.statusCode));
        return RestResult<void>::failure(std::move(err), resp.statusCode);
    }
    return RestResult<void>::success(resp.statusCode);
}

RestResult<void> RestClient::uploadSharedMap(const std::string& baseUrl,
                                             const std::string& hash,
                                             const std::string& token,
                                             const std::string& srcZipPath,
                                             const std::atomic<bool>* cancel) const noexcept {
    if (!transport_) {
        return RestResult<void>::failure("HTTP transport not configured");
    }
    if (!xc::protocol::LevelRef::IsValidCustomHash(hash)) {
        return RestResult<void>::failure("Invalid beatmap hash");
    }
    if (token.empty()) {
        return RestResult<void>::failure("Missing MapShare upload token");
    }
    std::string url = combineUrl(baseUrl, "maps/" + hash + "?token=" + urlEncode(token));
    HttpResponse resp = transport_->uploadFile(url, srcZipPath, "application/zip", 120, cancel);
    if (!resp.isSuccess()) {
        std::string err = !resp.error.empty() ? resp.error : ("HTTP " + std::to_string(resp.statusCode) + ": " + resp.body);
        return RestResult<void>::failure(std::move(err), resp.statusCode);
    }
    return RestResult<void>::success(resp.statusCode);
}

RestResult<BeatSaverMapInfo> RestClient::getBeatSaverMapByHash(const std::string& hash) const noexcept {
    if (!transport_) {
        return RestResult<BeatSaverMapInfo>::failure("HTTP transport not configured");
    }
    if (!xc::protocol::LevelRef::IsValidCustomHash(hash)) {
        return RestResult<BeatSaverMapInfo>::failure("Invalid beatmap hash");
    }
    std::string url = std::string(kBeatSaverApiBase) + "/maps/hash/" + toLowerCopy(hash);
    HttpResponse resp = transport_->getText(url, 30);
    if (!resp.isSuccess()) {
        std::string err = !resp.error.empty() ? resp.error : ("HTTP " + std::to_string(resp.statusCode));
        return RestResult<BeatSaverMapInfo>::failure(std::move(err), resp.statusCode);
    }
    auto parsed = parseBeatSaverMapJson(resp.body, hash);
    parsed.httpStatus = resp.statusCode;
    return parsed;
}

RestResult<void> RestClient::downloadBeatSaverZip(const std::string& downloadUrl,
                                                  const std::string& destZipPath,
                                                  ProgressCallback onProgress,
                                                  const std::atomic<bool>* cancel,
                                                  uint64_t maxBytes) const noexcept {
    if (!transport_) {
        return RestResult<void>::failure("HTTP transport not configured");
    }
    if (downloadUrl.empty()) {
        return RestResult<void>::failure("Empty BeatSaver download URL");
    }
    HttpResponse resp = transport_->downloadToFile(
        downloadUrl, destZipPath, maxBytes, std::move(onProgress), 120, cancel);
    if (!resp.isSuccess()) {
        std::string err = !resp.error.empty() ? resp.error : ("HTTP " + std::to_string(resp.statusCode));
        return RestResult<void>::failure(std::move(err), resp.statusCode);
    }
    return RestResult<void>::success(resp.statusCode);
}

}  // namespace xc::multiplayer
