#pragma once

// Brings in the hook library's header for the game version being built.
#include "quest/bs_compat.hpp"

#ifdef XC_BS_1_45_3

// 1.45.3 builds against the flamingo-based hook library, which keeps track of every hook on a
// method and chains them itself.
#define XC_INSTALL_HOOK(logger, name) INSTALL_HOOK(logger, name)

#else

#include <sys/mman.h>
#include <unistd.h>

#include <cstdint>

#include "xc/core/hook_chain.hpp"

namespace xc::quest {

/// Points the inline hook whose target slot is `slot` at `replacement`. False if the page stays read-only.
inline bool retargetInlineHook(void** slot, void* replacement) noexcept {
    const auto pageSize = static_cast<uintptr_t>(::sysconf(_SC_PAGESIZE));
    auto* page = reinterpret_cast<void*>(reinterpret_cast<uintptr_t>(slot) & ~(pageSize - 1u));
    // Same protection the hook library itself leaves on hooked code pages.
    if (::mprotect(page, pageSize, PROT_READ | PROT_WRITE | PROT_EXEC) != 0) return false;
    // The slot is 8-byte aligned, so this is one store; hooks are installed on the main thread.
    *slot = replacement;
    return true;
}

/// Installs a MAKE_HOOK_MATCH hook like INSTALL_HOOK, but chains onto a hook another mod already
/// placed on the same method instead of relocating that hook's bytes (see hook_chain.hpp): the
/// other mod's hook becomes this hook's original.
template <typename T, typename L>
void installHookSafely(L& logger) {
    const MethodInfo* info = T::getInfo();
    void* code = info ? reinterpret_cast<void*>(info->methodPointer) : nullptr;
    void** slot = xc::core::existingInlineHookTargetSlot(code);
    if (!slot) {
        ::Hooking::InstallHook<T>(logger);
        return;
    }
    void* previous = *slot;
    *T::trampoline() = reinterpret_cast<typename T::funcType>(previous);
    if (retargetInlineHook(slot, reinterpret_cast<void*>(T::hook()))) {
        logger.info("Installing hook: {} chained onto an existing hook at {}", T::name(), fmt::ptr(code));
        return;
    }
    *T::trampoline() = nullptr;
    logger.error("Hook {} not installed: the hooked code page could not be made writable", T::name());
}

}  // namespace xc::quest

/// Drop-in for INSTALL_HOOK(logger, name) with hooks declared by MAKE_HOOK_MATCH.
#define XC_INSTALL_HOOK(logger, name) ::xc::quest::installHookSafely<Hook_##name>(logger)

#endif  // XC_BS_1_45_3
