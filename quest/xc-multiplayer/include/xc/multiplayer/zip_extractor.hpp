#pragma once

#include <cstddef>
#include <cstdint>
#include <string>
#include <string_view>

namespace xc::multiplayer {

/// Safety constraints for ZIP archive extraction.
struct ZipExtractOptions {
    /// Maximum number of file entries permitted in the archive.
    size_t maxEntries = 256;

    /// Maximum total uncompressed bytes across all entries (default 150 MB, matching PC SharedMapArchive.MaxUnpackedBytes).
    uint64_t maxTotalUncompressedBytes = 150ULL * 1024 * 1024;

    /// If true, rejects subdirectories (flat archive only).
    bool flatOnly = false;

    /// If true, enforces XC MapShare rules: flat archive, allowed Beat Saber file extensions only,
    /// mandatory Info.dat, and Info.dat requirements limited to Chroma / Noodle Extensions / Mapping Extensions.
    bool enforceSharedMapRules = false;
};

/// Result of a ZIP extraction or creation operation.
struct ZipResult {
    bool ok = false;
    std::string error;
    size_t filesProcessed = 0;
    uint64_t bytesProcessed = 0;

    explicit operator bool() const noexcept { return ok; }
};

/// Checks whether a ZIP entry name is safe against Zip-Slip and path traversal.
/// Rejects empty strings, leading '/' or '\', any '\' separator, '..' or '.' path segments,
/// Windows drive prefixes (e.g. "C:..."), NUL / control characters, and nested paths when `flatOnly` is true.
bool isSafeZipEntryPath(std::string_view entryPath, bool flatOnly = false) noexcept;

/// Validates `entryPath` and joins it under `destDir`, verifying the normalized path cannot escape `destDir`.
bool resolveSafeExtractPath(const std::string& destDir,
                            std::string_view entryPath,
                            std::string& outFullPath,
                            bool flatOnly = false) noexcept;

/// Returns true if `filename` has an extension allowed for XC MapShare
/// (.dat, .json, .egg, .ogg, .wav, .png, .jpg, .jpeg).
bool isAllowedSharedMapFile(std::string_view filename) noexcept;

/// Safely extracts `zipFilePath` into `destDir`, streaming in 64 KB chunks without loading
/// the entire archive into RAM. Extraction is atomic via a sibling temporary directory.
ZipResult extractZipToDirectory(const std::string& zipFilePath,
                                const std::string& destDir,
                                const ZipExtractOptions& options = {}) noexcept;

/// Packs allowed Beat Saber map files (flat) from `mapDir` into `outZipPath` for MapShare upload.
/// Streams files from disk and enforces `maxTotalBytes` (default 60 MB).
ZipResult createMapZip(const std::string& mapDir,
                       const std::string& outZipPath,
                       uint64_t maxTotalBytes = 60ULL * 1024 * 1024) noexcept;

}  // namespace xc::multiplayer
