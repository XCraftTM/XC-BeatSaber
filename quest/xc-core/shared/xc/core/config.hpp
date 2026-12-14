#pragma once

#include <cstdint>
#include <string>
#include <unordered_map>

#include "xc/core/api.hpp"

namespace xc::core {

/// Default public XC server REST base URL (matches PC CoreConfig.DefaultServerUrl).
inline constexpr const char* kDefaultServerUrl = "https://xcbsmp.xcrafttm.dev";

/// Default XC.UI accent theme key (matches PC XcThemePresets.DefaultKey).
inline constexpr const char* kDefaultUiTheme = "bs-blue";

/// Normalizes an accent theme key to one of the 5 supported presets ("bs-blue", "steel-cyan", "saber-red", "emerald", "graphite").
XC_CORE_API std::string normalizeUiTheme(const std::string& rawTheme) noexcept;

/// Persisted XC Core settings (JSON at ModData/com.beatgames.beatsaber/Configs/XC.Core.json).
struct XC_CORE_API CoreConfig {
    std::string serverUrl = kDefaultServerUrl;
    std::string uiTheme = kDefaultUiTheme;
    bool syncVoiceServer = true;
    bool serverUrlMigrated = false;
    std::unordered_map<std::string, bool> enabledModules;

    bool isModuleEnabled(const std::string& moduleId) const noexcept {
        auto it = enabledModules.find(moduleId);
        return it == enabledModules.end() ? true : it->second;
    }
};

/// Loads CoreConfig from disk. Missing or malformed JSON safely falls back to defaults.
XC_CORE_API CoreConfig loadCoreConfig(const std::string& filePath) noexcept;

/// Atomically writes CoreConfig to disk (writes .tmp then renames). Returns true on success.
XC_CORE_API bool saveCoreConfig(const std::string& filePath, const CoreConfig& config) noexcept;

/// Splits a REST URL (e.g. "https://xcbsmp.xcrafttm.dev" or "http://127.0.0.1:5180")
/// into (scheme, host, port). Returns false if invalid.
struct XC_CORE_API ParsedServerUrl {
    std::string scheme;  // "http" or "https"
    std::string host;
    uint16_t httpPort = 443;
    bool hasExplicitPort = false;
};

XC_CORE_API bool parseServerUrl(const std::string& rawUrl, ParsedServerUrl& out) noexcept;

}  // namespace xc::core
