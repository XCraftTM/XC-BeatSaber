#pragma once

#include <atomic>
#include <cstdint>
#include <functional>
#include <memory>
#include <string>

namespace xc::multiplayer {

/// Result of an HTTP request.
struct HttpResponse {
    int statusCode = 0;  ///< HTTP status code, or 0 on transport/network error.
    std::string body;    ///< Response body (empty for streaming file downloads on success).
    std::string error;   ///< Non-empty on transport/network/cancellation error.

    bool isSuccess() const noexcept {
        return error.empty() && statusCode >= 200 && statusCode < 300;
    }
};

/// Streaming transfer progress callback: (bytesTransferred, totalBytesOrZero).
using ProgressCallback = std::function<void(uint64_t bytesTransferred, uint64_t totalBytes)>;

/// Platform-agnostic HTTP transport interface.
/// On Quest, the Unity adapter implements this using WebUtils.
/// On Linux tests, createDefaultHttpTransport() provides a safe fork/exec curl transport.
class IHttpTransport {
public:
    virtual ~IHttpTransport() = default;

    /// Performs an HTTP GET and returns the UTF-8 response body.
    virtual HttpResponse getText(const std::string& url, int timeoutSec = 10) noexcept = 0;

    /// Performs an HTTP POST with an optional JSON payload and returns the response body.
    virtual HttpResponse postJson(const std::string& url,
                                  const std::string& jsonBody,
                                  int timeoutSec = 10) noexcept = 0;

    /// Streams an HTTP GET response directly to `destFilePath` on disk (never buffers the whole
    /// archive in RAM). Enforces `maxBytes` strictly and supports optional progress + cancellation.
    virtual HttpResponse downloadToFile(const std::string& url,
                                        const std::string& destFilePath,
                                        uint64_t maxBytes,
                                        ProgressCallback onProgress = nullptr,
                                        int timeoutSec = 120,
                                        const std::atomic<bool>* cancel = nullptr) noexcept = 0;

    /// Streams `srcFilePath` from disk in an HTTP PUT request (used for XC MapShare uploads).
    virtual HttpResponse uploadFile(const std::string& url,
                                    const std::string& srcFilePath,
                                    const std::string& contentType = "application/zip",
                                    int timeoutSec = 120,
                                    const std::atomic<bool>* cancel = nullptr) noexcept = 0;
};

/// Creates a default HTTP transport for the current platform (POSIX curl CLI on Linux).
/// Returns nullptr on platforms where an external transport (e.g., Quest WebUtils) must be injected.
std::shared_ptr<IHttpTransport> createDefaultHttpTransport() noexcept;

}  // namespace xc::multiplayer
