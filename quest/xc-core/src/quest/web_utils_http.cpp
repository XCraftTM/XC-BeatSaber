#include "quest/web_utils_http.hpp"

#include <algorithm>
#include <cstdint>
#include <filesystem>
#include <fstream>
#include <span>
#include <string>
#include <vector>

#include "web-utils/shared/WebUtils.hpp"

namespace xc::quest {
namespace {

class FileWriteResponse final : public WebUtils::IResponse {
public:
    FileWriteResponse(std::string tmpPath, uint64_t maxBytes)
        : tmpPath_(std::move(tmpPath)), maxBytes_(maxBytes) {}

    int get_HttpCode() const noexcept override { return httpCode_; }
    void set_HttpCode(int code) noexcept override { httpCode_ = code; }
    int get_CurlStatus() const noexcept override { return curlStatus_; }
    void set_CurlStatus(int status) noexcept override { curlStatus_ = status; }

    bool AcceptHeaders(std::string_view /*headers*/) override { return true; }

    bool AcceptData(std::span<uint8_t const> data) override {
        if (data.size() > maxBytes_) {
            error_ = "Download exceeds max allowed size";
            return false;
        }
        try {
            std::ofstream f(tmpPath_, std::ios::binary | std::ios::trunc);
            if (!f.is_open()) {
                error_ = "Failed opening destination file";
                return false;
            }
            if (!data.empty()) {
                f.write(reinterpret_cast<const char*>(data.data()), static_cast<std::streamsize>(data.size()));
            }
            f.flush();
            if (!f.good()) {
                error_ = "Failed writing downloaded file";
                return false;
            }
            written_ = true;
            return true;
        } catch (...) {
            error_ = "Exception writing downloaded file";
            return false;
        }
    }

    bool DataParsedSuccessful() const noexcept override { return written_; }
    const std::string& error() const noexcept { return error_; }

private:
    std::string tmpPath_;
    uint64_t maxBytes_ = 0;
    int httpCode_ = 0;
    int curlStatus_ = 0;
    bool written_ = false;
    std::string error_;
};

class WebUtilsHttpTransport final : public xc::multiplayer::IHttpTransport {
public:
    xc::multiplayer::HttpResponse getText(const std::string& url, int timeoutSec) noexcept override {
        xc::multiplayer::HttpResponse out;
        try {
            WebUtils::URLOptions opts(url);
            opts.timeOut = std::max(2, timeoutSec);
            opts.userAgent = "XC-BeatSaber-Quest/0.1.0";

            auto res = WebUtils::Get<WebUtils::StringResponse>(opts);
            out.statusCode = res.httpCode;
            if (res.curlStatus != 0) {
                out.error = "curl error " + std::to_string(res.curlStatus);
            }
            if (res.responseData.has_value()) {
                out.body = std::move(res.responseData.value());
            }
        } catch (const std::exception& e) {
            out.error = e.what();
        } catch (...) {
            out.error = "WebUtils GET exception";
        }
        return out;
    }

    xc::multiplayer::HttpResponse postJson(const std::string& url,
                                           const std::string& jsonBody,
                                           int timeoutSec) noexcept override {
        xc::multiplayer::HttpResponse out;
        try {
            WebUtils::URLOptions opts(url);
            opts.timeOut = std::max(2, timeoutSec);
            opts.userAgent = "XC-BeatSaber-Quest/0.1.0";
            opts.headers["Content-Type"] = "application/json";

            std::span<uint8_t const> payload(
                reinterpret_cast<const uint8_t*>(jsonBody.data()),
                jsonBody.size());
            auto res = WebUtils::Post<WebUtils::StringResponse>(opts, payload);
            out.statusCode = res.httpCode;
            if (res.curlStatus != 0) {
                out.error = "curl error " + std::to_string(res.curlStatus);
            }
            if (res.responseData.has_value()) {
                out.body = std::move(res.responseData.value());
            }
        } catch (const std::exception& e) {
            out.error = e.what();
        } catch (...) {
            out.error = "WebUtils POST exception";
        }
        return out;
    }

    xc::multiplayer::HttpResponse downloadToFile(const std::string& url,
                                                 const std::string& destFilePath,
                                                 uint64_t maxBytes,
                                                 xc::multiplayer::ProgressCallback onProgress,
                                                 int timeoutSec,
                                                 const std::atomic<bool>* cancel) noexcept override {
        xc::multiplayer::HttpResponse out;
        try {
            if (cancel && cancel->load(std::memory_order_acquire)) {
                out.error = "Download cancelled";
                return out;
            }

            std::filesystem::path dest(destFilePath);
            if (dest.has_parent_path()) {
                std::error_code ec;
                std::filesystem::create_directories(dest.parent_path(), ec);
            }
            std::string tmpPath = destFilePath + ".part";

            WebUtils::URLOptions opts(url);
            opts.timeOut = std::max(10, timeoutSec);
            opts.userAgent = "XC-BeatSaber-Quest/0.1.0";

            FileWriteResponse resp(tmpPath, maxBytes);
            auto progressWrapper = [onProgress](float frac) {
                if (!onProgress) return;
                uint64_t pct = static_cast<uint64_t>(std::clamp(frac, 0.0f, 1.0f) * 100.0f);
                onProgress(pct, 100);
            };

            WebUtils::downloader.GetInto(opts, &resp, onProgress ? std::function<void(float)>(progressWrapper) : nullptr);
            out.statusCode = resp.get_HttpCode();
            if (resp.get_CurlStatus() != 0) {
                out.error = "curl error " + std::to_string(resp.get_CurlStatus());
            } else if (!resp.error().empty()) {
                out.error = resp.error();
            } else if (!resp.IsSuccessful() || !resp.DataParsedSuccessful()) {
                out.error = "HTTP " + std::to_string(out.statusCode);
            }

            if (out.isSuccess()) {
                std::error_code ec;
                std::filesystem::rename(tmpPath, dest, ec);
                if (ec) {
                    out.error = "Failed finalizing downloaded file";
                    std::filesystem::remove(tmpPath, ec);
                }
            } else {
                std::error_code ec;
                std::filesystem::remove(tmpPath, ec);
            }
        } catch (const std::exception& e) {
            out.error = e.what();
        } catch (...) {
            out.error = "WebUtils download exception";
        }
        return out;
    }

    xc::multiplayer::HttpResponse uploadFile(const std::string& url,
                                             const std::string& srcFilePath,
                                             const std::string& contentType,
                                             int timeoutSec,
                                             const std::atomic<bool>* cancel) noexcept override {
        xc::multiplayer::HttpResponse out;
        try {
            if (cancel && cancel->load(std::memory_order_acquire)) {
                out.error = "Upload cancelled";
                return out;
            }
            std::ifstream f(srcFilePath, std::ios::binary | std::ios::ate);
            if (!f.is_open()) {
                out.error = "Failed opening upload file";
                return out;
            }
            std::streamsize sz = f.tellg();
            if (sz <= 0 || sz > 60 * 1024 * 1024) {
                out.error = "Invalid upload size";
                return out;
            }
            f.seekg(0, std::ios::beg);
            std::vector<uint8_t> buf(static_cast<std::size_t>(sz));
            if (!f.read(reinterpret_cast<char*>(buf.data()), sz)) {
                out.error = "Failed reading upload file";
                return out;
            }

            WebUtils::URLOptions opts(url);
            opts.timeOut = std::max(10, timeoutSec);
            opts.userAgent = "XC-BeatSaber-Quest/0.1.0";
            opts.headers["Content-Type"] = contentType;
            auto res = WebUtils::Post<WebUtils::StringResponse>(opts, buf);
            out.statusCode = res.httpCode;
            if (res.curlStatus != 0) {
                out.error = "curl error " + std::to_string(res.curlStatus);
            }
            if (res.responseData.has_value()) {
                out.body = std::move(res.responseData.value());
            }
        } catch (const std::exception& e) {
            out.error = e.what();
        } catch (...) {
            out.error = "WebUtils upload exception";
        }
        return out;
    }
};

}  // namespace

std::shared_ptr<xc::multiplayer::IHttpTransport> createWebUtilsHttpTransport() noexcept {
    try {
        return std::make_shared<WebUtilsHttpTransport>();
    } catch (...) {
        return nullptr;
    }
}

std::vector<uint8_t> fetchUrlBytes(const std::string& url,
                                   std::size_t maxBytes,
                                   int timeoutSec) noexcept {
    try {
        if (url.empty() || maxBytes == 0) return {};
        WebUtils::URLOptions opts(url);
        opts.timeOut = std::max(2, timeoutSec);
        opts.userAgent = "XC-BeatSaber-Quest/0.1.0";
        auto res = WebUtils::Get<WebUtils::DataResponse>(opts);
        if (res.curlStatus != 0 || res.httpCode < 200 || res.httpCode >= 300 || !res.responseData.has_value()) {
            return {};
        }
        auto& data = res.responseData.value();
        if (data.empty() || data.size() > maxBytes) {
            return {};
        }
        return std::move(data);
    } catch (...) {
        return {};
    }
}

}  // namespace xc::quest
