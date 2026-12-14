#include "xc/core/runtime.hpp"

#include <filesystem>

namespace xc::core {

Runtime& Runtime::instance() noexcept {
    static Runtime inst;
    return inst;
}

void Runtime::initialize(std::string configPath) noexcept {
    std::lock_guard<std::mutex> lock(configMutex_);
    configPath_ = std::move(configPath);
    try {
        configDir_ = std::filesystem::path(configPath_).parent_path().string();
    } catch (...) {
        configDir_.clear();
    }
    config_ = loadCoreConfig(configPath_);
    // Persist defaults on first launch so users can inspect/edit XC.Core.json immediately.
    saveCoreConfig(configPath_, config_);
}

CoreConfig Runtime::configSnapshot() const noexcept {
    std::lock_guard<std::mutex> lock(configMutex_);
    return config_;
}

bool Runtime::updateServerUrl(const std::string& newUrl) noexcept {
    ParsedServerUrl parsed;
    if (!parseServerUrl(newUrl, parsed)) {
        return false;
    }
    bool saved = true;
    bool syncVoice = true;
    {
        std::lock_guard<std::mutex> lock(configMutex_);
        config_.serverUrl = newUrl;
        config_.serverUrlMigrated = true;
        syncVoice = config_.syncVoiceServer;
        if (!configPath_.empty()) {
            saved = saveCoreConfig(configPath_, config_);
        }
    }
    std::vector<std::function<void(const std::string&, bool)>> listeners;
    {
        std::lock_guard<std::mutex> lock(listenersMutex_);
        listeners = serverListeners_;
    }
    for (const auto& cb : listeners) {
        if (!cb) continue;
        try {
            cb(newUrl, syncVoice);
        } catch (...) {
        }
    }
    return saved;
}

bool Runtime::setUiTheme(const std::string& themeKey) noexcept {
    std::string normalized = normalizeUiTheme(themeKey);
    bool saved = true;
    bool changed = false;
    {
        std::lock_guard<std::mutex> lock(configMutex_);
        if (config_.uiTheme != normalized) {
            config_.uiTheme = normalized;
            changed = true;
        }
        if (!configPath_.empty()) {
            saved = saveCoreConfig(configPath_, config_);
        }
    }
    if (changed) {
        std::vector<std::function<void(const std::string&)>> listeners;
        {
            std::lock_guard<std::mutex> lock(listenersMutex_);
            listeners = themeListeners_;
        }
        for (const auto& cb : listeners) {
            if (!cb) continue;
            try {
                cb(normalized);
            } catch (...) {
            }
        }
    }
    return saved;
}

bool Runtime::setSyncVoiceServer(bool sync) noexcept {
    bool saved = true;
    std::string url;
    {
        std::lock_guard<std::mutex> lock(configMutex_);
        config_.syncVoiceServer = sync;
        url = config_.serverUrl;
        if (!configPath_.empty()) {
            saved = saveCoreConfig(configPath_, config_);
        }
    }
    std::vector<std::function<void(const std::string&, bool)>> listeners;
    {
        std::lock_guard<std::mutex> lock(listenersMutex_);
        listeners = serverListeners_;
    }
    for (const auto& cb : listeners) {
        if (!cb) continue;
        try {
            cb(url, sync);
        } catch (...) {
        }
    }
    return saved;
}

bool Runtime::seedServerUrlIfUnmigrated(const std::string& legacyUrl) noexcept {
    std::string effectiveUrl;
    bool syncVoice = true;
    bool changed = false;
    {
        std::lock_guard<std::mutex> lock(configMutex_);
        if (config_.serverUrlMigrated) {
            return false;
        }
        config_.serverUrlMigrated = true;
        ParsedServerUrl parsed;
        if (parseServerUrl(legacyUrl, parsed) && !legacyUrl.empty()) {
            if (config_.serverUrl != legacyUrl) {
                config_.serverUrl = legacyUrl;
                changed = true;
            }
        }
        effectiveUrl = config_.serverUrl;
        syncVoice = config_.syncVoiceServer;
        if (!configPath_.empty()) {
            saveCoreConfig(configPath_, config_);
        }
    }
    if (changed) {
        std::vector<std::function<void(const std::string&, bool)>> listeners;
        {
            std::lock_guard<std::mutex> lock(listenersMutex_);
            listeners = serverListeners_;
        }
        for (const auto& cb : listeners) {
            if (!cb) continue;
            try {
                cb(effectiveUrl, syncVoice);
            } catch (...) {
            }
        }
    }
    return changed;
}

void Runtime::addServerConfigListener(std::function<void(const std::string&, bool)> listener) noexcept {
    if (!listener) return;
    std::lock_guard<std::mutex> lock(listenersMutex_);
    serverListeners_.push_back(std::move(listener));
}

void Runtime::addThemeListener(std::function<void(const std::string&)> listener) noexcept {
    if (!listener) return;
    std::lock_guard<std::mutex> lock(listenersMutex_);
    themeListeners_.push_back(std::move(listener));
}

bool Runtime::setModuleEnabled(const std::string& moduleId, bool enabled) noexcept {
    bool ok = modules_.setEnabled(moduleId, enabled);
    std::lock_guard<std::mutex> lock(configMutex_);
    config_.enabledModules[moduleId] = enabled;
    if (!configPath_.empty()) {
        saveCoreConfig(configPath_, config_);
    }
    return ok;
}

bool Runtime::registerModule(std::shared_ptr<IXcModule> module) noexcept {
    CoreConfig cfg = configSnapshot();
    return modules_.registerModule(std::move(module), cfg);
}

std::vector<ModuleSnapshot> Runtime::moduleSnapshots() const noexcept {
    return modules_.snapshot();
}

void Runtime::setMainThreadDispatcher(std::function<void(std::function<void()>)> dispatcher) noexcept {
    std::lock_guard<std::mutex> lock(dispatcherMutex_);
    dispatcher_ = std::move(dispatcher);
}

void Runtime::postToMainThread(std::function<void()> fn) noexcept {
    if (!fn) {
        return;
    }
    std::function<void(std::function<void()>)> disp;
    {
        std::lock_guard<std::mutex> lock(dispatcherMutex_);
        disp = dispatcher_;
    }
    if (disp) {
        try {
            disp(std::move(fn));
            return;
        } catch (...) {
        }
    }
    mainThread_.enqueue(std::move(fn));
}

}  // namespace xc::core
