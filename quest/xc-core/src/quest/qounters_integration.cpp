#include "quest/qounters_integration.hpp"

#include <cstddef>
#include <cstring>
#include <exception>
#include <filesystem>
#include <fstream>
#include <iterator>
#include <string_view>
#include <system_error>
#include <utility>

#include <dlfcn.h>

#include "paper2_scotland2/shared/logger.hpp"
#include "scotland2/shared/modloader.h"

#ifdef XC_HAS_QOUNTERS_BRIDGE
#include "xc/qounters/bridge_api.h"

extern "C" {
// libxc-qounters.so, embedded by qounters_bridge_blob.S.
extern const unsigned char xc_qounters_bridge_begin[];
extern const unsigned char xc_qounters_bridge_end[];
}
#endif

namespace xc::quest {
namespace {

constexpr auto QLog = Paper::ConstLoggerContext("XC.Multiplayer");

std::string gStatus = "not attached";

#ifdef XC_HAS_QOUNTERS_BRIDGE

/// File name of the Qounters++ mod library, as Scotland2 lists it.
constexpr std::string_view kQountersLibraryName = "libqountersplusplus.so";
/// Qounters++ versions whose headers the bridge was built against and that were tested on
/// a headset. Another version may lay out its option structs differently, so it is refused.
constexpr std::string_view kVerifiedQountersVersions[] = {"1.1.5"};
/// Where the bridge is unpacked, below the game's private files directory (the only place
/// an app may load libraries from; /sdcard is mounted noexec).
constexpr std::string_view kBridgeDirectoryName = "xc-core";
constexpr std::string_view kBridgeFileName = "libxc-qounters.so";
/// First guess for the size of a text read from the bridge; longer texts are read again.
constexpr std::size_t kTextBufferBytes = 2048;

QountersIntegration::RankingTextProvider gProvider;
XcQountersBridgeApi gBridge{};
bool gAttached = false;

/// Copies `text` out through the "fill buffer, return full length" contract of bridge_api.h.
std::size_t copyOut(const std::string& text, char* buffer, std::size_t capacity) noexcept {
    if (buffer && capacity > 0) {
        const std::size_t copied = text.size() < capacity ? text.size() : capacity - 1;
        std::memcpy(buffer, text.data(), copied);
        buffer[copied] = '\0';
    }
    return text.size();
}

std::size_t hostCopyLiveRankingText(char* buffer, std::size_t capacity, bool preview) {
    std::string text;
    try {
        if (gProvider) text = gProvider(preview);
    } catch (const std::exception& e) {
        QLog.warn("Qounters++ live ranking text failed: {}", e.what());
    } catch (...) {
    }
    return copyOut(text, buffer, capacity);
}

void hostLog(int32_t level, const char* message) {
    if (!message) return;
    if (level == XcQountersLogLevel_Warn) {
        QLog.warn("[Qounters] {}", message);
    } else {
        QLog.info("[Qounters] {}", message);
    }
}

const XcQountersHostApi kHostApi{XC_QOUNTERS_BRIDGE_ABI_VERSION, hostCopyLiveRankingText, hostLog};

/// Version of the loaded Qounters++, or an empty string when it is not installed.
std::string loadedQountersVersion() {
    std::string version;
    CModResults loaded = modloader_get_loaded();
    for (std::size_t i = 0; loaded.array && i < loaded.size; ++i) {
        const CModResult& mod = loaded.array[i];
        if (!mod.path || std::filesystem::path(mod.path).filename() != kQountersLibraryName) continue;
        version = mod.info.version ? mod.info.version : "unknown";
        break;
    }
    modloader_free_results(&loaded);
    return version;
}

bool isVerifiedQountersVersion(std::string_view version) noexcept {
    for (std::string_view verified : kVerifiedQountersVersions) {
        if (version == verified) return true;
    }
    return false;
}

bool fileHasContent(const std::filesystem::path& path, std::string_view content) {
    std::error_code ec;
    if (std::filesystem::file_size(path, ec) != content.size() || ec) return false;
    std::ifstream in(path, std::ios::binary);
    const std::string existing((std::istreambuf_iterator<char>(in)), std::istreambuf_iterator<char>());
    return existing == content;
}

/// Writes the embedded bridge to the game's files directory (unless that exact file is
/// already there) and returns its path, or an empty path on failure.
std::filesystem::path unpackBridge() {
    const char* filesDir = modloader_get_files_dir();
    if (!filesDir || !*filesDir) return {};
    const std::string_view blob(reinterpret_cast<const char*>(xc_qounters_bridge_begin),
                                static_cast<std::size_t>(xc_qounters_bridge_end - xc_qounters_bridge_begin));
    const std::filesystem::path dir = std::filesystem::path(filesDir) / kBridgeDirectoryName;
    const std::filesystem::path target = dir / kBridgeFileName;

    std::error_code ec;
    std::filesystem::create_directories(dir, ec);
    if (fileHasContent(target, blob)) return target;

    // Write next to the target and rename, so a half-written library is never loaded.
    const std::filesystem::path temp = dir / (std::string(kBridgeFileName) + ".tmp");
    {
        std::ofstream out(temp, std::ios::binary | std::ios::trunc);
        out.write(blob.data(), static_cast<std::streamsize>(blob.size()));
        if (!out.good()) return {};
    }
    std::filesystem::rename(temp, target, ec);
    return ec ? std::filesystem::path{} : target;
}

/// Loads the bridge and lets it register with Qounters++. Returns the reason on failure.
std::string loadBridge() {
    const std::filesystem::path path = unpackBridge();
    if (path.empty()) return "the bridge library could not be unpacked";

    // Its dependencies (Qounters++, MetaCore, BSML) are already loaded, so this either
    // resolves every symbol now or fails cleanly without touching the game.
    void* handle = dlopen(path.c_str(), RTLD_NOW | RTLD_LOCAL);
    if (!handle) {
        const char* error = dlerror();
        return std::string("the bridge library did not load: ") + (error ? error : "unknown error");
    }
    auto attach = reinterpret_cast<XcQountersAttachFn>(dlsym(handle, XC_QOUNTERS_ATTACH_SYMBOL));
    if (!attach) return "the bridge library has no " XC_QOUNTERS_ATTACH_SYMBOL;
    if (!attach(&kHostApi, &gBridge) || gBridge.abiVersion != XC_QOUNTERS_BRIDGE_ABI_VERSION) {
        gBridge = {};
        return "Qounters++ refused the registration";
    }
    return {};
}

#endif  // XC_HAS_QOUNTERS_BRIDGE

}  // namespace

QountersIntegration& QountersIntegration::instance() noexcept {
    static QountersIntegration integration;
    return integration;
}

void QountersIntegration::attach([[maybe_unused]] RankingTextProvider provider) noexcept {
#ifdef XC_HAS_QOUNTERS_BRIDGE
    if (gAttached) return;
    try {
        const std::string version = loadedQountersVersion();
        if (version.empty()) {
            gStatus = "Qounters++ is not installed";
            QLog.info("Qounters++ is not installed: the live ranking uses the floating panel");
            return;
        }
        if (!isVerifiedQountersVersion(version)) {
            gStatus = "Qounters++ " + version + " is not a verified version";
            QLog.warn("XC.Multiplayer/Qounters disabled: Qounters++ {} is not a verified version", version);
            return;
        }
        gProvider = std::move(provider);
        const std::string failure = loadBridge();
        if (!failure.empty()) {
            gProvider = nullptr;
            gStatus = failure;
            QLog.warn("XC.Multiplayer/Qounters disabled: {}", failure);
            return;
        }
        gAttached = true;
        gStatus = "attached (Qounters++ " + version + ")";
        QLog.info("Live ranking registered with Qounters++ {} (text source and template \"XC Live Ranking\")",
                  version);
    } catch (const std::exception& e) {
        gStatus = std::string("failed: ") + e.what();
        QLog.warn("XC.Multiplayer/Qounters disabled: {}", e.what());
    } catch (...) {
        gStatus = "failed";
        QLog.warn("XC.Multiplayer/Qounters disabled: unknown error");
    }
#else
    gStatus = "not built for this game version";
#endif
}

bool QountersIntegration::attached() const noexcept {
#ifdef XC_HAS_QOUNTERS_BRIDGE
    return gAttached;
#else
    return false;
#endif
}

void QountersIntegration::notifyLiveRankingChanged() noexcept {
#ifdef XC_HAS_QOUNTERS_BRIDGE
    if (gAttached && gBridge.liveRankingChanged) gBridge.liveRankingChanged();
#endif
}

std::string QountersIntegration::status() const noexcept {
    try {
        return gStatus;
    } catch (...) {
        return {};
    }
}

std::string QountersIntegration::templateGroupJson([[maybe_unused]] int anchor) const noexcept {
#ifdef XC_HAS_QOUNTERS_BRIDGE
    try {
        if (!gAttached || !gBridge.copyTemplateGroupJson) return {};
        std::string json(kTextBufferBytes, '\0');
        std::size_t length = gBridge.copyTemplateGroupJson(json.data(), json.size(), anchor);
        if (length >= json.size()) {
            json.assign(length + 1, '\0');
            length = gBridge.copyTemplateGroupJson(json.data(), json.size(), anchor);
        }
        json.resize(length < json.size() ? length : json.size() - 1);
        return json;
    } catch (...) {
        return {};
    }
#else
    return {};
#endif
}

}  // namespace xc::quest
