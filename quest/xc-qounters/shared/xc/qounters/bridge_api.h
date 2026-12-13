#pragma once

// C interface between libxc-core.so and its Qounters++ bridge, libxc-qounters.so.
// Both sides are built from the same commit; the version number only catches a stale bridge.

#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

/// Raised whenever one of the two structs below changes.
#define XC_QOUNTERS_BRIDGE_ABI_VERSION 1u

/// Name of the entry point libxc-qounters.so exports (see XcQountersAttachFn).
#define XC_QOUNTERS_ATTACH_SYMBOL "xc_qounters_attach"

/// Log levels of XcQountersHostApi::log.
enum XcQountersLogLevel {
    XcQountersLogLevel_Info = 0,
    XcQountersLogLevel_Warn = 1,
};

/// What XC Core offers the bridge. Every function is called on the Unity main thread.
typedef struct XcQountersHostApi {
    uint32_t abiVersion;

    /// Copies the live ranking as UTF-8 TextMeshPro rich text into `buffer` (always
    /// zero-terminated when `capacity` > 0) and returns the length of the whole text in
    /// bytes, which may be larger than what fitted. `preview` asks for a sample ranking
    /// (Qounters++ settings); otherwise the text is empty outside of a round.
    size_t (*copyLiveRankingText)(char* buffer, size_t capacity, bool preview);

    /// Writes one line to the XC.Multiplayer log.
    void (*log)(int32_t level, const char* message);
} XcQountersHostApi;

/// What the bridge offers XC Core. Every function must be called on the Unity main thread.
typedef struct XcQountersBridgeApi {
    uint32_t abiVersion;

    /// Makes Qounters++ read the live ranking again for every counter that shows it.
    void (*liveRankingChanged)(void);

    /// Copies the counter group that the "XC Live Ranking" template adds to a preset, as
    /// JSON in the format of the Qounters++ config. Same buffer contract as
    /// XcQountersHostApi::copyLiveRankingText. `anchor` is a Qounters++ anchor index.
    size_t (*copyTemplateGroupJson)(char* buffer, size_t capacity, int32_t anchor);
} XcQountersBridgeApi;

/// Registers the live ranking with Qounters++. `host` must stay valid for the lifetime of
/// the process. Returns false (and changes nothing) when the versions do not match or
/// Qounters++ refuses the registration.
typedef bool (*XcQountersAttachFn)(const XcQountersHostApi* host, XcQountersBridgeApi* bridge);

#ifdef __cplusplus
}
#endif
