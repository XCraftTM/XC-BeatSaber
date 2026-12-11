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
    std::lock_guard<std::mutex> lock(configMutex_);
    config_.serverUrl = newUrl;
    if (!configPath_.empty()) {
        return saveCoreConfig(configPath_, config_);
    }
    return true;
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
