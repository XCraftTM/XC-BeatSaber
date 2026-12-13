#pragma once

#include <cstdint>

namespace xc::core {

/// AArch64 instruction words an inline hook (beatsaber-hook's And64InlineHook) writes over the
/// start of a hooked function: an optional alignment NOP, then a jump through x17 to the 64-bit
/// address stored right behind it.
inline constexpr uint32_t kA64Nop = 0xd503201fu;
inline constexpr uint32_t kA64LoadX17FromNextLiteral = 0x58000051u;  // LDR X17, #0x8
inline constexpr uint32_t kA64BranchX17 = 0xd61f0220u;              // BR X17

/// Returns the slot holding the jump target of an inline hook already installed at `code`,
/// or nullptr when the function still starts with its own instructions.
///
/// Hooking an already hooked function the usual way relocates the first hook's bytes as if they
/// were instructions. Its 64-bit target is data, and when its low word happens to decode as a
/// PC-relative load (depends on where the other mod was mapped), the relocation reads through a
/// bogus address and the game dies during start-up. With the slot known, a second hook can be
/// chained by swapping the target instead, without relocating anything.
inline void** existingInlineHookTargetSlot(void* code) noexcept {
    if (!code) return nullptr;
    auto* words = static_cast<uint32_t*>(code);
    if (words[0] == kA64Nop) ++words;
    if (words[0] != kA64LoadX17FromNextLiteral || words[1] != kA64BranchX17) return nullptr;
    auto* slot = words + 2;
    // The installer pads with the NOP so that the address is 8-byte aligned; anything else is not its work.
    if ((reinterpret_cast<uintptr_t>(slot) & 7u) != 0u) return nullptr;
    return reinterpret_cast<void**>(slot);
}

}  // namespace xc::core
