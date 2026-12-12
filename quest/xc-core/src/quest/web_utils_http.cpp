#include "quest/web_utils_http.hpp"

#include <algorithm>
#include <cstdint>
#include <filesystem>
#include <fstream>
#include <span>
#include <string>
#include <vector>

#include <jni.h>

#include "scotland2/shared/modloader.h"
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
            if (!modloader_jvm) {
                out.error = "Android JVM unavailable for HTTP PUT";
                return out;
            }

            std::ifstream f(srcFilePath, std::ios::binary | std::ios::ate);
            if (!f.is_open()) {
                out.error = "Failed opening upload file";
                return out;
            }
            std::streamoff szOff = f.tellg();
            if (szOff <= 0 || szOff > 60LL * 1024 * 1024) {
                out.error = "Invalid upload size";
                return out;
            }
            const int64_t totalBytes = static_cast<int64_t>(szOff);
            f.seekg(0, std::ios::beg);

            JNIEnv* env = nullptr;
            bool attached = false;
            jint getRes = modloader_jvm->GetEnv(reinterpret_cast<void**>(&env), JNI_VERSION_1_6);
            if (getRes == JNI_EDETACHED) {
                if (modloader_jvm->AttachCurrentThread(&env, nullptr) != JNI_OK || !env) {
                    out.error = "Failed attaching JVM thread for HTTP PUT";
                    return out;
                }
                attached = true;
            } else if (getRes != JNI_OK || !env) {
                out.error = "Failed acquiring JNIEnv for HTTP PUT";
                return out;
            }

            struct JniGuard {
                bool didAttach = false;
                ~JniGuard() {
                    if (didAttach && modloader_jvm) {
                        modloader_jvm->DetachCurrentThread();
                    }
                }
            } jniGuard{attached};

            auto checkJniError = [&](const char* stage) -> bool {
                if (!env->ExceptionCheck()) return false;
                env->ExceptionClear();
                out.error = std::string("Android HTTP PUT failed at ") + stage;
                return true;
            };

            if (env->PushLocalFrame(32) != 0) {
                out.error = "JNI PushLocalFrame failed";
                return out;
            }
            struct FrameGuard {
                JNIEnv* e;
                ~FrameGuard() { if (e) e->PopLocalFrame(nullptr); }
            } frameGuard{env};

            jclass urlCls = env->FindClass("java/net/URL");
            jclass httpCls = env->FindClass("java/net/HttpURLConnection");
            jclass outCls = env->FindClass("java/io/OutputStream");
            if (!urlCls || !httpCls || !outCls || checkJniError("FindClass")) {
                if (out.error.empty()) out.error = "JNI HTTP classes unavailable";
                return out;
            }

            jmethodID urlCtor = env->GetMethodID(urlCls, "<init>", "(Ljava/lang/String;)V");
            jmethodID openConn = env->GetMethodID(urlCls, "openConnection", "()Ljava/net/URLConnection;");
            jmethodID setMethod = env->GetMethodID(httpCls, "setRequestMethod", "(Ljava/lang/String;)V");
            jmethodID setDoOutput = env->GetMethodID(httpCls, "setDoOutput", "(Z)V");
            jmethodID setDoInput = env->GetMethodID(httpCls, "setDoInput", "(Z)V");
            jmethodID setConnTimeout = env->GetMethodID(httpCls, "setConnectTimeout", "(I)V");
            jmethodID setReadTimeout = env->GetMethodID(httpCls, "setReadTimeout", "(I)V");
            jmethodID setHeader = env->GetMethodID(httpCls, "setRequestProperty", "(Ljava/lang/String;Ljava/lang/String;)V");
            jmethodID setFixedLen = env->GetMethodID(httpCls, "setFixedLengthStreamingMode", "(J)V");
            jmethodID getOutStream = env->GetMethodID(httpCls, "getOutputStream", "()Ljava/io/OutputStream;");
            jmethodID getRespCode = env->GetMethodID(httpCls, "getResponseCode", "()I");
            jmethodID disconnectMid = env->GetMethodID(httpCls, "disconnect", "()V");
            jmethodID osWrite = env->GetMethodID(outCls, "write", "([BII)V");
            jmethodID osFlush = env->GetMethodID(outCls, "flush", "()V");
            jmethodID osClose = env->GetMethodID(outCls, "close", "()V");
            if (!urlCtor || !openConn || !setMethod || !setDoOutput || !setDoInput ||
                !setConnTimeout || !setReadTimeout || !setHeader || !setFixedLen ||
                !getOutStream || !getRespCode || !disconnectMid || !osWrite || !osFlush || !osClose ||
                checkJniError("GetMethodID")) {
                if (out.error.empty()) out.error = "JNI HTTP method lookup failed";
                return out;
            }

            jstring jUrl = env->NewStringUTF(url.c_str());
            jobject urlObj = env->NewObject(urlCls, urlCtor, jUrl);
            if (!urlObj || checkJniError("URL.ctor")) return out;

            jobject conn = env->CallObjectMethod(urlObj, openConn);
            if (!conn || checkJniError("openConnection")) return out;

            struct ConnGuard {
                JNIEnv* e;
                jobject c;
                jmethodID mid;
                ~ConnGuard() {
                    if (e && c && mid) {
                        e->CallVoidMethod(c, mid);
                        if (e->ExceptionCheck()) e->ExceptionClear();
                    }
                }
            } connGuard{env, conn, disconnectMid};

            const jint timeoutMs = static_cast<jint>(std::max(10, timeoutSec) * 1000);
            jstring jPut = env->NewStringUTF("PUT");
            jstring jCtKey = env->NewStringUTF("Content-Type");
            jstring jCtVal = env->NewStringUTF(contentType.c_str());
            jstring jUaKey = env->NewStringUTF("User-Agent");
            jstring jUaVal = env->NewStringUTF("XC-BeatSaber-Quest/0.1.0");

            env->CallVoidMethod(conn, setMethod, jPut);
            env->CallVoidMethod(conn, setDoOutput, JNI_TRUE);
            env->CallVoidMethod(conn, setDoInput, JNI_TRUE);
            env->CallVoidMethod(conn, setConnTimeout, timeoutMs);
            env->CallVoidMethod(conn, setReadTimeout, timeoutMs);
            env->CallVoidMethod(conn, setHeader, jCtKey, jCtVal);
            env->CallVoidMethod(conn, setHeader, jUaKey, jUaVal);
            env->CallVoidMethod(conn, setFixedLen, static_cast<jlong>(totalBytes));
            if (checkJniError("configure")) return out;

            jobject os = env->CallObjectMethod(conn, getOutStream);
            if (!os || checkJniError("getOutputStream")) return out;

            constexpr std::size_t kChunk = 64 * 1024;
            std::vector<char> chunk(kChunk);
            jbyteArray jBuf = env->NewByteArray(static_cast<jsize>(kChunk));
            if (!jBuf || checkJniError("NewByteArray")) {
                env->CallVoidMethod(os, osClose);
                if (env->ExceptionCheck()) env->ExceptionClear();
                return out;
            }

            int64_t sent = 0;
            while (sent < totalBytes) {
                if (cancel && cancel->load(std::memory_order_acquire)) {
                    env->CallVoidMethod(os, osClose);
                    if (env->ExceptionCheck()) env->ExceptionClear();
                    out.error = "Upload cancelled";
                    return out;
                }
                std::streamsize want = static_cast<std::streamsize>(
                    std::min<int64_t>(static_cast<int64_t>(kChunk), totalBytes - sent));
                f.read(chunk.data(), want);
                std::streamsize got = f.gcount();
                if (got <= 0) {
                    env->CallVoidMethod(os, osClose);
                    if (env->ExceptionCheck()) env->ExceptionClear();
                    out.error = "Unexpected EOF reading upload file";
                    return out;
                }
                env->SetByteArrayRegion(jBuf, 0, static_cast<jsize>(got),
                                        reinterpret_cast<const jbyte*>(chunk.data()));
                env->CallVoidMethod(os, osWrite, jBuf, static_cast<jint>(0), static_cast<jint>(got));
                if (checkJniError("OutputStream.write")) {
                    env->CallVoidMethod(os, osClose);
                    if (env->ExceptionCheck()) env->ExceptionClear();
                    return out;
                }
                sent += static_cast<int64_t>(got);
            }

            env->CallVoidMethod(os, osFlush);
            env->CallVoidMethod(os, osClose);
            if (checkJniError("OutputStream.close")) return out;

            jint code = env->CallIntMethod(conn, getRespCode);
            if (checkJniError("getResponseCode")) return out;
            out.statusCode = static_cast<int>(code);
            if (out.statusCode < 200 || out.statusCode >= 300) {
                out.error = "HTTP " + std::to_string(out.statusCode);
            }
        } catch (const std::exception& e) {
            out.error = e.what();
        } catch (...) {
            out.error = "Android HTTP PUT exception";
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
