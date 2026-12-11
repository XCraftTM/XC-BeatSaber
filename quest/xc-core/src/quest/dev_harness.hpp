#pragma once

namespace xc::quest {

/// Polls for an optional local ADB test command file
/// (/sdcard/ModData/com.beatgames.beatsaber/XC_TestCmd.txt) every ~250ms.
/// Zero overhead and zero network surface when the file does not exist.
void tickDevHarness() noexcept;

}  // namespace xc::quest
