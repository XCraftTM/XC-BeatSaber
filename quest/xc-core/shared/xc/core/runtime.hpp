#pragma once

#include <functional>
#include <mutex>
#include <string>

#include "xc/core/api.hpp"
#include "xc/core/config.hpp"
#include "xc/core/main_thread_queue.hpp"
#include "xc/core/module.hpp"
#include "xc/core/room_context.hpp"

namespace xc::core {

/// Singleton runtime shared by XC Quest modules (xc-multiplayer, xc-voice).
/// All methods are exception-safe.
class XC_CORE_API Runtime {
public:
    static Runtime& instance() noexcept;

    void initialize(std::string configPath) noexcept;

    CoreConfig configSnapshot() const noexcept;
    bool updateServerUrl(const std::string& newUrl) noexcept;
    bool setUiTheme(const std::string& themeKey) noexcept;
    bool setSyncVoiceServer(bool sync) noexcept;
    /// One-time migration from legacy XC.Multiplayer.json ServerUrl into shared XC.Core.json
    /// so existing custom server URLs are preserved when MP <-> Voice sync is enabled.
    bool seedServerUrlIfUnmigrated(const std::string& legacyUrl) noexcept;

    /// Subscribe to shared server URL / Voice-sync changes (called on caller thread; callbacks must be safe).
    void addServerConfigListener(std::function<void(const std::string& serverUrl, bool syncVoice)> listener) noexcept;
    /// Subscribe to UI accent theme changes.
    void addThemeListener(std::function<void(const std::string& themeKey)> listener) noexcept;

    bool setModuleEnabled(const std::string& moduleId, bool enabled) noexcept;
    bool registerModule(std::shared_ptr<IXcModule> module) noexcept;
    std::vector<ModuleSnapshot> moduleSnapshots() const noexcept;

    MainThreadQueue& mainThread() noexcept { return mainThread_; }
    RoomContext& roomContext() noexcept { return roomContext_; }
    const std::string& configDirectory() const noexcept { return configDir_; }

    /// Schedules a callback on the Unity main thread (backed by BSML::MainThreadScheduler on Quest).
    void postToMainThread(std::function<void()> fn) noexcept;

    /// Installs the platform main-thread dispatcher (called once by xc-core late_load).
    void setMainThreadDispatcher(std::function<void(std::function<void()>)> dispatcher) noexcept;

private:
    Runtime() = default;

    mutable std::mutex configMutex_;
    std::string configPath_;
    std::string configDir_;
    CoreConfig config_;
    ModuleRegistry modules_;
    MainThreadQueue mainThread_;
    RoomContext roomContext_;

    mutable std::mutex listenersMutex_;
    std::vector<std::function<void(const std::string&, bool)>> serverListeners_;
    std::vector<std::function<void(const std::string&)>> themeListeners_;

    mutable std::mutex dispatcherMutex_;
    std::function<void(std::function<void()>)> dispatcher_;
};

}  // namespace xc::core
