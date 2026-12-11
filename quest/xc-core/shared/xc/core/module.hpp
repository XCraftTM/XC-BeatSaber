#pragma once

#include <memory>
#include <mutex>
#include <string>
#include <vector>

#include "xc/core/api.hpp"
#include "xc/core/config.hpp"

namespace xc::core {

/// Module contract mirrored from PC XC.Core.Api.IXcModule.
class XC_CORE_API IXcModule {
public:
    virtual ~IXcModule() = default;

    virtual std::string id() const = 0;
    virtual std::string displayName() const = 0;
    virtual std::string version() const = 0;
    virtual std::string description() const = 0;

    /// Short status line shown in the XC Hub (e.g. "Connected · 2 peers · 18 ms").
    virtual std::string statusText() const { return {}; }

    /// Called on the Unity main thread when the module is enabled.
    virtual void onEnable() = 0;

    /// Called on the Unity main thread when the module is disabled.
    virtual void onDisable() = 0;
};

struct XC_CORE_API ModuleSnapshot {
    std::string id;
    std::string displayName;
    std::string version;
    std::string description;
    std::string statusText;
    bool enabled = false;
    bool faulted = false;
    std::string lastError;
};

/// Manages registered XC Quest modules with exception isolation so a bug in one module
/// cannot crash Beat Saber or other XC modules.
class XC_CORE_API ModuleRegistry {
public:
    bool registerModule(std::shared_ptr<IXcModule> module, const CoreConfig& config) noexcept;
    bool setEnabled(const std::string& moduleId, bool enabled) noexcept;
    std::vector<ModuleSnapshot> snapshot() const noexcept;
    void disableAll() noexcept;

private:
    struct Entry {
        std::shared_ptr<IXcModule> module;
        bool enabled = false;
        bool faulted = false;
        std::string lastError;
    };

    mutable std::mutex mutex_;
    std::vector<Entry> entries_;
};

}  // namespace xc::core
