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
#ifndef XC_BS_1_45_3
#include "web-utils/shared/WebUtils.hpp"
#endif

namespace xc::quest {
namespace {

#ifdef XC_BS_1_45_3

struct JniThreadGuard {
    JNIEnv* env = nullptr;
    bool didAttach = false;
    bool hasFrame = false;

    bool acquire(std::string& errOut) noexcept {
        if (!modloader_jvm) {
            errOut = "Android JVM unavailable for HTTP";
            return false;
        }
        jint res = modloader_jvm->GetEnv(reinterpret_cast<void**>(&env), JNI_VERSION_1_6);
        if (res == JNI_EDETACHED) {
            if (modloader_jvm->AttachCurrentThread(&env, nullptr) != JNI_OK || !env) {
                errOut = "Failed attaching JVM thread for HTTP";
                env = nullptr;
                return false;
            }
            didAttach = true;
        } else if (res != JNI_OK || !env) {
            errOut = "Failed acquiring JNIEnv for HTTP";
            env = nullptr;
            return false;
        }
        if (env->PushLocalFrame(64) != 0) {
            errOut = "JNI PushLocalFrame failed";
            return false;
        }
        hasFrame = true;
        return true;
    }

    ~JniThreadGuard() {
        if (hasFrame && env) {
            env->PopLocalFrame(nullptr);
        }
        if (didAttach && modloader_jvm) {
            modloader_jvm->DetachCurrentThread();
        }
    }
};

bool clearJniException(JNIEnv* env, const char* stage, std::string& errOut) noexcept {
    if (!env || !env->ExceptionCheck()) return false;
    env->ExceptionClear();
    errOut = std::string("Android HTTP failed at ") + stage;
    return true;
}

std::string jstringToStdString(JNIEnv* env, jstring jstr) {
    if (!env || !jstr) return {};
    const char* chars = env->GetStringUTFChars(jstr, nullptr);
    if (!chars) return {};
    std::string out(chars);
    env->ReleaseStringUTFChars(jstr, chars);
    return out;
}

struct JniHttpResult {
    int statusCode = 0;
    std::vector<uint8_t> bytes;
    std::string error;
};

// Performs GET or POST via Android java.net.HttpURLConnection, following up to 5 redirects
// (including HTTP <-> HTTPS) and optionally streaming directly into a file on disk.
JniHttpResult performJniHttpRequest(const std::string& initialUrl,
                                    const char* method,
                                    const std::string* requestBody,
                                    const char* contentType,
                                    int timeoutSec,
                                    uint64_t maxBytes,
                                    const std::string* destFilePath,
                                    xc::multiplayer::ProgressCallback onProgress,
                                    const std::atomic<bool>* cancel) noexcept {
    JniHttpResult res;
    try {
        if (initialUrl.empty()) {
            res.error = "Empty URL";
            return res;
        }
        if (cancel && cancel->load(std::memory_order_acquire)) {
            res.error = "Request cancelled";
            return res;
        }

        JniThreadGuard jni;
        if (!jni.acquire(res.error)) {
            return res;
        }
        JNIEnv* env = jni.env;

        jclass urlCls = env->FindClass("java/net/URL");
        jclass httpCls = env->FindClass("java/net/HttpURLConnection");
        jclass inCls = env->FindClass("java/io/InputStream");
        jclass outCls = env->FindClass("java/io/OutputStream");
        if (!urlCls || !httpCls || !inCls || !outCls || clearJniException(env, "FindClass", res.error)) {
            if (res.error.empty()) res.error = "JNI HTTP classes unavailable";
            return res;
        }

        jmethodID urlCtor = env->GetMethodID(urlCls, "<init>", "(Ljava/lang/String;)V");
        jmethodID urlRelCtor = env->GetMethodID(urlCls, "<init>", "(Ljava/net/URL;Ljava/lang/String;)V");
        jmethodID urlToString = env->GetMethodID(urlCls, "toString", "()Ljava/lang/String;");
        jmethodID openConn = env->GetMethodID(urlCls, "openConnection", "()Ljava/net/URLConnection;");
        jmethodID setMethod = env->GetMethodID(httpCls, "setRequestMethod", "(Ljava/lang/String;)V");
        jmethodID setDoOutput = env->GetMethodID(httpCls, "setDoOutput", "(Z)V");
        jmethodID setDoInput = env->GetMethodID(httpCls, "setDoInput", "(Z)V");
        jmethodID setFollowRedirects = env->GetMethodID(httpCls, "setInstanceFollowRedirects", "(Z)V");
        jmethodID setConnTimeout = env->GetMethodID(httpCls, "setConnectTimeout", "(I)V");
        jmethodID setReadTimeout = env->GetMethodID(httpCls, "setReadTimeout", "(I)V");
        jmethodID setHeader = env->GetMethodID(httpCls, "setRequestProperty", "(Ljava/lang/String;Ljava/lang/String;)V");
        jmethodID getHeader = env->GetMethodID(httpCls, "getHeaderField", "(Ljava/lang/String;)Ljava/lang/String;");
        jmethodID getContentLen = env->GetMethodID(httpCls, "getContentLengthLong", "()J");
        jmethodID getOutStream = env->GetMethodID(httpCls, "getOutputStream", "()Ljava/io/OutputStream;");
        jmethodID getInStream = env->GetMethodID(httpCls, "getInputStream", "()Ljava/io/InputStream;");
        jmethodID getErrStream = env->GetMethodID(httpCls, "getErrorStream", "()Ljava/io/InputStream;");
        jmethodID getRespCode = env->GetMethodID(httpCls, "getResponseCode", "()I");
        jmethodID disconnectMid = env->GetMethodID(httpCls, "disconnect", "()V");
        jmethodID isRead = env->GetMethodID(inCls, "read", "([B)I");
        jmethodID isClose = env->GetMethodID(inCls, "close", "()V");
        jmethodID osWrite = env->GetMethodID(outCls, "write", "([BII)V");
        jmethodID osFlush = env->GetMethodID(outCls, "flush", "()V");
        jmethodID osClose = env->GetMethodID(outCls, "close", "()V");
        if (!urlCtor || !urlRelCtor || !urlToString || !openConn || !setMethod || !setDoOutput || !setDoInput ||
            !setFollowRedirects || !setConnTimeout || !setReadTimeout || !setHeader || !getHeader || !getContentLen ||
            !getOutStream || !getInStream || !getErrStream || !getRespCode || !disconnectMid ||
            !isRead || !isClose || !osWrite || !osFlush || !osClose ||
            clearJniException(env, "GetMethodID", res.error)) {
            if (res.error.empty()) res.error = "JNI HTTP method lookup failed";
            return res;
        }

        const jint timeoutMs = static_cast<jint>(std::max(2, timeoutSec) * 1000);
        std::string currentUrl = initialUrl;
        std::string currentMethod = method ? method : "GET";
        const std::string* currentBody = requestBody;

        for (int redirectHop = 0; redirectHop <= 5; ++redirectHop) {
            if (cancel && cancel->load(std::memory_order_acquire)) {
                res.error = "Request cancelled";
                return res;
            }
            if (env->PushLocalFrame(32) != 0) {
                res.error = "JNI PushLocalFrame failed";
                return res;
            }
            struct HopFrameGuard {
                JNIEnv* e;
                ~HopFrameGuard() { if (e) e->PopLocalFrame(nullptr); }
            } hopFrame{env};

            jstring jUrl = env->NewStringUTF(currentUrl.c_str());
            jobject urlObj = env->NewObject(urlCls, urlCtor, jUrl);
            if (!urlObj || clearJniException(env, "URL.ctor", res.error)) return res;

            jobject conn = env->CallObjectMethod(urlObj, openConn);
            if (!conn || clearJniException(env, "openConnection", res.error)) return res;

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

            jstring jMethod = env->NewStringUTF(currentMethod.c_str());
            jstring jUaKey = env->NewStringUTF("User-Agent");
            jstring jUaVal = env->NewStringUTF("XC-BeatSaber-Quest/" VERSION);
            env->CallVoidMethod(conn, setMethod, jMethod);
            env->CallVoidMethod(conn, setDoInput, JNI_TRUE);
            env->CallVoidMethod(conn, setFollowRedirects, JNI_FALSE);
            env->CallVoidMethod(conn, setConnTimeout, timeoutMs);
            env->CallVoidMethod(conn, setReadTimeout, timeoutMs);
            env->CallVoidMethod(conn, setHeader, jUaKey, jUaVal);

            if (contentType && contentType[0] != '\0') {
                jstring jCtKey = env->NewStringUTF("Content-Type");
                jstring jCtVal = env->NewStringUTF(contentType);
                env->CallVoidMethod(conn, setHeader, jCtKey, jCtVal);
            }
            if (currentBody != nullptr) {
                env->CallVoidMethod(conn, setDoOutput, JNI_TRUE);
            }
            if (clearJniException(env, "configure", res.error)) return res;

            if (currentBody != nullptr) {
                jobject os = env->CallObjectMethod(conn, getOutStream);
                if (!os || clearJniException(env, "getOutputStream", res.error)) return res;
                if (!currentBody->empty()) {
                    const jsize len = static_cast<jsize>(currentBody->size());
                    jbyteArray jPayload = env->NewByteArray(len);
                    if (!jPayload || clearJniException(env, "NewByteArray", res.error)) {
                        env->CallVoidMethod(os, osClose);
                        if (env->ExceptionCheck()) env->ExceptionClear();
                        return res;
                    }
                    env->SetByteArrayRegion(jPayload, 0, len,
                                            reinterpret_cast<const jbyte*>(currentBody->data()));
                    env->CallVoidMethod(os, osWrite, jPayload, static_cast<jint>(0), len);
                    if (clearJniException(env, "OutputStream.write", res.error)) {
                        env->CallVoidMethod(os, osClose);
                        if (env->ExceptionCheck()) env->ExceptionClear();
                        return res;
                    }
                }
                env->CallVoidMethod(os, osFlush);
                env->CallVoidMethod(os, osClose);
                if (clearJniException(env, "OutputStream.close", res.error)) return res;
            }

            jint code = env->CallIntMethod(conn, getRespCode);
            if (clearJniException(env, "getResponseCode", res.error)) return res;
            res.statusCode = static_cast<int>(code);

            if ((code == 301 || code == 302 || code == 303 || code == 307 || code == 308) && redirectHop < 5) {
                jstring jLocKey = env->NewStringUTF("Location");
                auto jLoc = static_cast<jstring>(env->CallObjectMethod(conn, getHeader, jLocKey));
                if (!clearJniException(env, "getHeaderField(Location)", res.error) && jLoc) {
                    jobject resolvedUrlObj = env->NewObject(urlCls, urlRelCtor, urlObj, jLoc);
                    if (resolvedUrlObj && !clearJniException(env, "URL(base, rel)", res.error)) {
                        auto jResolved = static_cast<jstring>(env->CallObjectMethod(resolvedUrlObj, urlToString));
                        std::string nextUrl = jstringToStdString(env, jResolved);
                        if (!nextUrl.empty()) {
                            currentUrl = std::move(nextUrl);
                            if (code == 303) {
                                currentMethod = "GET";
                                currentBody = nullptr;
                            }
                            continue;
                        }
                    }
                }
            }

            jlong contentLen = env->CallLongMethod(conn, getContentLen);
            if (env->ExceptionCheck()) {
                env->ExceptionClear();
                contentLen = -1;
            }
            if (contentLen > 0 && static_cast<uint64_t>(contentLen) > maxBytes) {
                res.error = "Download exceeds max allowed size";
                return res;
            }

            jobject is = nullptr;
            if (code >= 400) {
                is = env->CallObjectMethod(conn, getErrStream);
            } else {
                is = env->CallObjectMethod(conn, getInStream);
            }
            if (clearJniException(env, "getInputStream", res.error)) return res;
            if (!is) {
                if (code < 200 || code >= 300) {
                    res.error = "HTTP " + std::to_string(code);
                }
                return res;
            }

            struct InGuard {
                JNIEnv* e;
                jobject s;
                jmethodID mid;
                ~InGuard() {
                    if (e && s && mid) {
                        e->CallVoidMethod(s, mid);
                        if (e->ExceptionCheck()) e->ExceptionClear();
                    }
                }
            } inGuard{env, is, isClose};

            std::ofstream fileOut;
            std::string tmpPath;
            if (destFilePath != nullptr) {
                if (code < 200 || code >= 300) {
                    res.error = "HTTP " + std::to_string(code);
                    return res;
                }
                std::filesystem::path dest(*destFilePath);
                if (dest.has_parent_path()) {
                    std::error_code ec;
                    std::filesystem::create_directories(dest.parent_path(), ec);
                }
                tmpPath = *destFilePath + ".part";
                fileOut.open(tmpPath, std::ios::binary | std::ios::trunc);
                if (!fileOut.is_open()) {
                    res.error = "Failed opening destination file";
                    return res;
                }
            }

            constexpr jsize kChunk = 64 * 1024;
            jbyteArray jBuf = env->NewByteArray(kChunk);
            if (!jBuf || clearJniException(env, "NewByteArray", res.error)) return res;
            std::vector<uint8_t> chunk(static_cast<std::size_t>(kChunk));
            uint64_t totalRead = 0;

            while (true) {
                if (cancel && cancel->load(std::memory_order_acquire)) {
                    res.error = "Download cancelled";
                    if (fileOut.is_open()) {
                        fileOut.close();
                        std::error_code ec;
                        std::filesystem::remove(tmpPath, ec);
                    }
                    return res;
                }
                jint n = env->CallIntMethod(is, isRead, jBuf);
                if (clearJniException(env, "InputStream.read", res.error)) {
                    if (fileOut.is_open()) {
                        fileOut.close();
                        std::error_code ec;
                        std::filesystem::remove(tmpPath, ec);
                    }
                    return res;
                }
                if (n <= 0) break;

                totalRead += static_cast<uint64_t>(n);
                if (totalRead > maxBytes) {
                    res.error = "Download exceeds max allowed size";
                    if (fileOut.is_open()) {
                        fileOut.close();
                        std::error_code ec;
                        std::filesystem::remove(tmpPath, ec);
                    }
                    return res;
                }

                env->GetByteArrayRegion(jBuf, 0, n, reinterpret_cast<jbyte*>(chunk.data()));
                if (destFilePath != nullptr) {
                    fileOut.write(reinterpret_cast<const char*>(chunk.data()), static_cast<std::streamsize>(n));
                    if (!fileOut.good()) {
                        res.error = "Failed writing downloaded file";
                        fileOut.close();
                        std::error_code ec;
                        std::filesystem::remove(tmpPath, ec);
                        return res;
                    }
                } else {
                    res.bytes.insert(res.bytes.end(), chunk.begin(), chunk.begin() + n);
                }

                if (onProgress) {
                    if (contentLen > 0) {
                        onProgress(totalRead, static_cast<uint64_t>(contentLen));
                    } else {
                        onProgress(totalRead, 0);
                    }
                }
            }

            if (destFilePath != nullptr) {
                fileOut.flush();
                bool ok = fileOut.good();
                fileOut.close();
                if (!ok) {
                    res.error = "Failed finalizing downloaded file";
                    std::error_code ec;
                    std::filesystem::remove(tmpPath, ec);
                    return res;
                }
                std::error_code ec;
                std::filesystem::rename(tmpPath, *destFilePath, ec);
                if (ec) {
                    res.error = "Failed renaming downloaded file";
                    std::filesystem::remove(tmpPath, ec);
                    return res;
                }
            } else if (code < 200 || code >= 300) {
                res.error = "HTTP " + std::to_string(code);
            }
            return res;
        }
        res.error = "Too many HTTP redirects";
    } catch (const std::exception& e) {
        res.error = e.what();
    } catch (...) {
        res.error = "Android HTTP exception";
    }
    return res;
}

#else  // Beat Saber 1.40.8 (WebUtils)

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

#endif  // !XC_BS_1_45_3

class WebUtilsHttpTransport final : public xc::multiplayer::IHttpTransport {
public:
    xc::multiplayer::HttpResponse getText(const std::string& url, int timeoutSec) noexcept override {
#ifdef XC_BS_1_45_3
        xc::multiplayer::HttpResponse out;
        auto res = performJniHttpRequest(url, "GET", nullptr, nullptr, timeoutSec, 16ULL * 1024 * 1024, nullptr, nullptr, nullptr);
        out.statusCode = res.statusCode;
        out.error = std::move(res.error);
        if (!res.bytes.empty()) {
            out.body.assign(reinterpret_cast<const char*>(res.bytes.data()), res.bytes.size());
        }
        return out;
#else
        xc::multiplayer::HttpResponse out;
        try {
            WebUtils::URLOptions opts(url);
            opts.timeOut = std::max(2, timeoutSec);
            opts.userAgent = "XC-BeatSaber-Quest/" VERSION;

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
#endif
    }

    xc::multiplayer::HttpResponse postJson(const std::string& url,
                                           const std::string& jsonBody,
                                           int timeoutSec) noexcept override {
#ifdef XC_BS_1_45_3
        xc::multiplayer::HttpResponse out;
        auto res = performJniHttpRequest(url, "POST", &jsonBody, "application/json", timeoutSec, 16ULL * 1024 * 1024, nullptr, nullptr, nullptr);
        out.statusCode = res.statusCode;
        out.error = std::move(res.error);
        if (!res.bytes.empty()) {
            out.body.assign(reinterpret_cast<const char*>(res.bytes.data()), res.bytes.size());
        }
        return out;
#else
        xc::multiplayer::HttpResponse out;
        try {
            WebUtils::URLOptions opts(url);
            opts.timeOut = std::max(2, timeoutSec);
            opts.userAgent = "XC-BeatSaber-Quest/" VERSION;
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
#endif
    }

    xc::multiplayer::HttpResponse downloadToFile(const std::string& url,
                                                 const std::string& destFilePath,
                                                 uint64_t maxBytes,
                                                 xc::multiplayer::ProgressCallback onProgress,
                                                 int timeoutSec,
                                                 const std::atomic<bool>* cancel) noexcept override {
#ifdef XC_BS_1_45_3
        xc::multiplayer::HttpResponse out;
        auto res = performJniHttpRequest(url, "GET", nullptr, nullptr, std::max(10, timeoutSec),
                                         maxBytes, &destFilePath, std::move(onProgress), cancel);
        out.statusCode = res.statusCode;
        out.error = std::move(res.error);
        return out;
#else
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
            opts.userAgent = "XC-BeatSaber-Quest/" VERSION;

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
#endif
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
            jstring jUaVal = env->NewStringUTF("XC-BeatSaber-Quest/" VERSION);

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
#ifdef XC_BS_1_45_3
    auto res = performJniHttpRequest(url, "GET", nullptr, nullptr, timeoutSec, maxBytes, nullptr, nullptr, nullptr);
    if (!res.error.empty() || res.statusCode < 200 || res.statusCode >= 300 || res.bytes.empty()) {
        return {};
    }
    return std::move(res.bytes);
#else
    try {
        if (url.empty() || maxBytes == 0) return {};
        WebUtils::URLOptions opts(url);
        opts.timeOut = std::max(2, timeoutSec);
        opts.userAgent = "XC-BeatSaber-Quest/" VERSION;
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
#endif
}

}  // namespace xc::quest
