#include "xc/core/module.hpp"

#include <exception>

namespace xc::core {

bool ModuleRegistry::registerModule(std::shared_ptr<IXcModule> module, const CoreConfig& config) noexcept {
    if (!module) {
        return false;
    }
    try {
        std::string modId = module->id();
        if (modId.empty()) {
            return false;
        }
        bool shouldEnable = config.isModuleEnabled(modId);

        {
            std::lock_guard<std::mutex> lock(mutex_);
            for (const auto& existing : entries_) {
                if (existing.module->id() == modId) {
                    return false;
                }
            }
            entries_.push_back(Entry{module, false, false, {}});
        }

        if (shouldEnable) {
            setEnabled(modId, true);
        }
        return true;
    } catch (...) {
        return false;
    }
}

bool ModuleRegistry::setEnabled(const std::string& moduleId, bool enabled) noexcept {
    std::shared_ptr<IXcModule> target;
    bool alreadyInState = false;

    {
        std::lock_guard<std::mutex> lock(mutex_);
        for (auto& e : entries_) {
            if (e.module->id() == moduleId) {
                target = e.module;
                alreadyInState = (e.enabled == enabled);
                break;
            }
        }
    }

    if (!target) {
        return false;
    }
    if (alreadyInState) {
        return true;
    }

    std::string err;
    bool faulted = false;
    try {
        if (enabled) {
            target->onEnable();
        } else {
            target->onDisable();
        }
    } catch (const std::exception& ex) {
        faulted = true;
        err = ex.what();
    } catch (...) {
        faulted = true;
        err = "Unknown exception";
    }

    {
        std::lock_guard<std::mutex> lock(mutex_);
        for (auto& e : entries_) {
            if (e.module->id() == moduleId) {
                e.faulted = faulted;
                e.lastError = err;
                e.enabled = faulted ? false : enabled;
                break;
            }
        }
    }
    return !faulted;
}

std::vector<ModuleSnapshot> ModuleRegistry::snapshot() const noexcept {
    std::vector<ModuleSnapshot> out;
    try {
        std::lock_guard<std::mutex> lock(mutex_);
        out.reserve(entries_.size());
        for (const auto& e : entries_) {
            std::string status;
            try { status = e.module->statusText(); } catch (...) {}
            out.push_back(ModuleSnapshot{
                e.module->id(),
                e.module->displayName(),
                e.module->version(),
                e.module->description(),
                std::move(status),
                e.enabled,
                e.faulted,
                e.lastError,
            });
        }
    } catch (...) {
    }
    return out;
}

void ModuleRegistry::disableAll() noexcept {
    std::vector<std::string> ids;
    {
        std::lock_guard<std::mutex> lock(mutex_);
        for (const auto& e : entries_) {
            if (e.enabled) {
                ids.push_back(e.module->id());
            }
        }
    }
    for (auto it = ids.rbegin(); it != ids.rend(); ++it) {
        setEnabled(*it, false);
    }
}

}  // namespace xc::core
