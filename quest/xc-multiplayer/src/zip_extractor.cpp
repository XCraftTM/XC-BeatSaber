#include "xc/multiplayer/zip_extractor.hpp"

#include <algorithm>
#include <array>
#include <cctype>
#include <chrono>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <sstream>
#include <vector>

#if defined(XC_HAS_LIBZIP)
#if __has_include("zip.h")
#include "zip.h"
#elif __has_include("zip/shared/zip.h")
#include "zip/shared/zip.h"
#else
#error "XC_HAS_LIBZIP is defined but zip.h was not found"
#endif
#endif

#if defined(XC_HAS_ZLIB) || __has_include(<zlib.h>)
#define XC_ZIP_USE_ZLIB 1
#include <zlib.h>
#endif

namespace xc::multiplayer {
namespace {

constexpr size_t kCopyChunkBytes = 64 * 1024;

bool iequals(std::string_view a, std::string_view b) noexcept {
    if (a.size() != b.size()) return false;
    for (size_t i = 0; i < a.size(); ++i) {
        if (std::tolower(static_cast<unsigned char>(a[i])) !=
            std::tolower(static_cast<unsigned char>(b[i]))) {
            return false;
        }
    }
    return true;
}

std::string makeTempDirPath(const std::string& destDir) {
    auto now = std::chrono::steady_clock::now().time_since_epoch().count();
    std::filesystem::path p(destDir);
    std::string base = p.lexically_normal().string();
    while (base.size() > 1 && base.back() == '/') {
        base.pop_back();
    }
    return base + ".tmp-" + std::to_string(static_cast<unsigned long long>(now));
}

bool isAllowedRequirement(std::string_view req) noexcept {
    return iequals(req, "Chroma") ||
           iequals(req, "Noodle Extensions") ||
           iequals(req, "Mapping Extensions");
}

// Minimal recursive JSON scanner to extract all string elements from any "_requirements" or "requirements" arrays.
struct InfoDatScanner {
    const std::string& s;
    std::size_t pos = 0;
    std::vector<std::string> requirements;

    void skipWs() noexcept {
        while (pos < s.size() && std::isspace(static_cast<unsigned char>(s[pos]))) ++pos;
    }

    bool consume(char c) noexcept {
        skipWs();
        if (pos < s.size() && s[pos] == c) {
            ++pos;
            return true;
        }
        return false;
    }

    bool parseString(std::string& out) {
        skipWs();
        if (pos >= s.size() || s[pos] != '"') return false;
        ++pos;
        out.clear();
        while (pos < s.size()) {
            char c = s[pos++];
            if (c == '"') return true;
            if (c == '\\') {
                if (pos >= s.size()) return false;
                char esc = s[pos++];
                switch (esc) {
                    case '"': out.push_back('"'); break;
                    case '\\': out.push_back('\\'); break;
                    case '/': out.push_back('/'); break;
                    case 'b': out.push_back('\b'); break;
                    case 'f': out.push_back('\f'); break;
                    case 'n': out.push_back('\n'); break;
                    case 'r': out.push_back('\r'); break;
                    case 't': out.push_back('\t'); break;
                    case 'u':
                        if (pos + 4 > s.size()) return false;
                        pos += 4;
                        out.push_back('?');
                        break;
                    default:
                        return false;
                }
            } else {
                out.push_back(c);
            }
        }
        return false;
    }

    bool scanValue(int depth, bool collectStrings) {
        if (depth > 32) return false;
        skipWs();
        if (pos >= s.size()) return false;
        char c = s[pos];
        if (c == '"') {
            std::string str;
            if (!parseString(str)) return false;
            if (collectStrings && !str.empty()) {
                requirements.push_back(std::move(str));
            }
            return true;
        }
        if (c == '{') {
            ++pos;
            if (consume('}')) return true;
            while (pos < s.size()) {
                std::string key;
                if (!parseString(key) || !consume(':')) return false;
                bool isReqKey = (key == "_requirements" || key == "requirements");
                if (!scanValue(depth + 1, isReqKey)) return false;
                if (consume('}')) return true;
                if (!consume(',')) return false;
            }
            return false;
        }
        if (c == '[') {
            ++pos;
            if (consume(']')) return true;
            while (pos < s.size()) {
                if (!scanValue(depth + 1, collectStrings)) return false;
                if (consume(']')) return true;
                if (!consume(',')) return false;
            }
            return false;
        }
        // Number / bool / null
        while (pos < s.size() && s[pos] != ',' && s[pos] != '}' && s[pos] != ']' &&
               !std::isspace(static_cast<unsigned char>(s[pos]))) {
            ++pos;
        }
        return true;
    }
};

bool verifySharedMapInfoDat(const std::string& extractedDir, std::string& outError) {
    std::filesystem::path infoPath;
    std::error_code ec;
    for (const auto& entry : std::filesystem::directory_iterator(extractedDir, ec)) {
        if (entry.is_regular_file(ec) && iequals(entry.path().filename().string(), "Info.dat")) {
            infoPath = entry.path();
            break;
        }
    }
    if (infoPath.empty()) {
        outError = "Shared map archive is missing Info.dat";
        return false;
    }

    std::ifstream in(infoPath, std::ios::binary);
    if (!in.is_open()) {
        outError = "Could not open extracted Info.dat";
        return false;
    }
    std::ostringstream ss;
    ss << in.rdbuf();
    std::string content = ss.str();
    if (content.size() > 4 * 1024 * 1024) {
        outError = "Info.dat is unexpectedly large";
        return false;
    }

    InfoDatScanner scanner{content, 0, {}};
    if (!scanner.scanValue(0, false)) {
        outError = "Info.dat contains malformed JSON";
        return false;
    }
    for (const auto& req : scanner.requirements) {
        if (!isAllowedRequirement(req)) {
            outError = "Shared map requires disallowed capability: " + req;
            return false;
        }
    }
    return true;
}

#if !defined(XC_HAS_LIBZIP)

uint16_t readU16Le(const uint8_t* p) noexcept {
    return static_cast<uint16_t>(p[0]) | (static_cast<uint16_t>(p[1]) << 8);
}

uint32_t readU32Le(const uint8_t* p) noexcept {
    return static_cast<uint32_t>(p[0]) |
           (static_cast<uint32_t>(p[1]) << 8) |
           (static_cast<uint32_t>(p[2]) << 16) |
           (static_cast<uint32_t>(p[3]) << 24);
}

void writeU16Le(std::ostream& out, uint16_t v) {
    uint8_t b[2] = {static_cast<uint8_t>(v & 0xFFu), static_cast<uint8_t>((v >> 8) & 0xFFu)};
    out.write(reinterpret_cast<const char*>(b), 2);
}

void writeU32Le(std::ostream& out, uint32_t v) {
    uint8_t b[4] = {
        static_cast<uint8_t>(v & 0xFFu),
        static_cast<uint8_t>((v >> 8) & 0xFFu),
        static_cast<uint8_t>((v >> 16) & 0xFFu),
        static_cast<uint8_t>((v >> 24) & 0xFFu),
    };
    out.write(reinterpret_cast<const char*>(b), 4);
}

uint32_t updateCrc32(uint32_t crc, const uint8_t* data, size_t len) noexcept {
#if defined(XC_ZIP_USE_ZLIB)
    return static_cast<uint32_t>(crc32(crc, data, static_cast<uInt>(len)));
#else
    static std::array<uint32_t, 256> table = [] {
        std::array<uint32_t, 256> t{};
        for (uint32_t i = 0; i < 256; ++i) {
            uint32_t c = i;
            for (int k = 0; k < 8; ++k) {
                c = (c & 1u) ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
            }
            t[i] = c;
        }
        return t;
    }();
    uint32_t c = ~crc;
    for (size_t i = 0; i < len; ++i) {
        c = table[(c ^ data[i]) & 0xFFu] ^ (c >> 8);
    }
    return ~c;
#endif
}

struct CentralDirEntry {
    std::string name;
    uint16_t flags = 0;
    uint16_t method = 0;
    uint32_t crc32 = 0;
    uint32_t compressedSize = 0;
    uint32_t uncompressedSize = 0;
    uint32_t localHeaderOffset = 0;
};

#endif

}  // namespace

bool isSafeZipEntryPath(std::string_view entryPath, bool flatOnly) noexcept {
    if (entryPath.empty() || entryPath.size() > 512) {
        return false;
    }
    // Reject leading slash, trailing slash, backslash, control chars, or Windows drive letters.
    if (entryPath.front() == '/' || entryPath.front() == '\\' || entryPath.back() == '/') {
        return false;
    }
    if (entryPath.size() >= 2 &&
        std::isalpha(static_cast<unsigned char>(entryPath[0])) &&
        entryPath[1] == ':') {
        return false;
    }

    for (unsigned char c : entryPath) {
        if (c < 0x20 || c == 0x7F || c == '\\') {
            return false;
        }
        if (flatOnly && c == '/') {
            return false;
        }
    }

    // Validate each slash-separated segment: reject empty ("a//b"), ".", and "..".
    size_t start = 0;
    while (start <= entryPath.size()) {
        size_t slash = entryPath.find('/', start);
        std::string_view seg = (slash == std::string_view::npos)
            ? entryPath.substr(start)
            : entryPath.substr(start, slash - start);
        if (seg.empty() || seg == "." || seg == "..") {
            return false;
        }
        if (slash == std::string_view::npos) {
            break;
        }
        start = slash + 1;
    }
    return true;
}

bool resolveSafeExtractPath(const std::string& destDir,
                            std::string_view entryPath,
                            std::string& outFullPath,
                            bool flatOnly) noexcept {
    try {
        if (destDir.empty() || !isSafeZipEntryPath(entryPath, flatOnly)) {
            return false;
        }
        std::filesystem::path root = std::filesystem::path(destDir).lexically_normal();
        std::filesystem::path candidate = (root / std::filesystem::path(std::string(entryPath))).lexically_normal();

        // Ensure candidate stays strictly inside root by checking component-wise prefix.
        auto rootIt = root.begin();
        auto candIt = candidate.begin();
        for (; rootIt != root.end(); ++rootIt, ++candIt) {
            if (*rootIt == "." || rootIt->empty()) {
                continue;
            }
            if (candIt == candidate.end() || *candIt != *rootIt) {
                return false;
            }
        }
        if (candIt == candidate.end()) {
            return false;  // Cannot equal root itself.
        }
        for (; candIt != candidate.end(); ++candIt) {
            if (*candIt == "..") {
                return false;
            }
        }

        outFullPath = candidate.string();
        return true;
    } catch (...) {
        return false;
    }
}

bool isAllowedSharedMapFile(std::string_view filename) noexcept {
    auto dot = filename.rfind('.');
    if (dot == std::string_view::npos || dot + 1 >= filename.size()) {
        return false;
    }
    std::string_view ext = filename.substr(dot);
    return iequals(ext, ".dat") ||
           iequals(ext, ".json") ||
           iequals(ext, ".egg") ||
           iequals(ext, ".ogg") ||
           iequals(ext, ".wav") ||
           iequals(ext, ".png") ||
           iequals(ext, ".jpg") ||
           iequals(ext, ".jpeg");
}

ZipResult extractZipToDirectory(const std::string& zipFilePath,
                                const std::string& destDir,
                                const ZipExtractOptions& options) noexcept {
    ZipResult result;
    std::string tempDir;
    auto cleanupTemp = [&]() noexcept {
        if (!tempDir.empty()) {
            std::error_code ec;
            std::filesystem::remove_all(tempDir, ec);
        }
    };

    try {
        if (zipFilePath.empty() || destDir.empty()) {
            result.error = "Empty zipFilePath or destDir";
            return result;
        }

        const bool flatOnly = options.flatOnly || options.enforceSharedMapRules;
        tempDir = makeTempDirPath(destDir);
        std::error_code ec;
        std::filesystem::create_directories(tempDir, ec);
        if (ec) {
            result.error = "Failed to create temporary extraction directory";
            return result;
        }

        std::vector<uint8_t> buffer(kCopyChunkBytes);

#if defined(XC_HAS_LIBZIP)
        int zipErr = 0;
        zip_t* archive = zip_open(zipFilePath.c_str(), ZIP_RDONLY, &zipErr);
        if (!archive) {
            cleanupTemp();
            result.error = "Failed to open ZIP archive (libzip error " + std::to_string(zipErr) + ")";
            return result;
        }

        struct ZipGuard {
            zip_t* z;
            ~ZipGuard() { if (z) zip_close(z); }
        } guard{archive};

        zip_int64_t numEntries = zip_get_num_entries(archive, 0);
        if (numEntries < 0) {
            cleanupTemp();
            result.error = "Invalid ZIP entry count";
            return result;
        }
        if (static_cast<size_t>(numEntries) > options.maxEntries) {
            cleanupTemp();
            result.error = "ZIP archive exceeds maximum entry limit (" + std::to_string(options.maxEntries) + ")";
            return result;
        }

        uint64_t declaredTotal = 0;
        for (zip_int64_t i = 0; i < numEntries; ++i) {
            zip_stat_t st{};
            if (zip_stat_index(archive, static_cast<zip_uint64_t>(i), 0, &st) != 0 || !st.name) {
                cleanupTemp();
                result.error = "Failed reading ZIP entry metadata";
                return result;
            }
            std::string_view name(st.name);
            if (!name.empty() && name.back() == '/') {
                if (flatOnly) {
                    cleanupTemp();
                    result.error = "Archive contains disallowed directory entry: " + std::string(name);
                    return result;
                }
                std::string_view trimmed = name.substr(0, name.size() - 1);
                if (!isSafeZipEntryPath(trimmed, false)) {
                    cleanupTemp();
                    result.error = "Unsafe directory path in ZIP: " + std::string(name);
                    return result;
                }
                continue;
            }

            if (!isSafeZipEntryPath(name, flatOnly)) {
                cleanupTemp();
                result.error = "Unsafe ZIP entry path rejected (Zip-Slip): " + std::string(name);
                return result;
            }
            if (options.enforceSharedMapRules && !isAllowedSharedMapFile(name)) {
                cleanupTemp();
                result.error = "Disallowed file type in shared map archive: " + std::string(name);
                return result;
            }
            if ((st.valid & ZIP_STAT_ENCRYPTION_METHOD) && st.encryption_method != ZIP_EM_NONE) {
                cleanupTemp();
                result.error = "Encrypted ZIP entries are not supported";
                return result;
            }
            if (st.valid & ZIP_STAT_SIZE) {
                if (st.size > options.maxTotalUncompressedBytes ||
                    declaredTotal > options.maxTotalUncompressedBytes - st.size) {
                    cleanupTemp();
                    result.error = "ZIP archive exceeds uncompressed size limit";
                    return result;
                }
                declaredTotal += st.size;
            }
        }

        for (zip_int64_t i = 0; i < numEntries; ++i) {
            zip_stat_t st{};
            if (zip_stat_index(archive, static_cast<zip_uint64_t>(i), 0, &st) != 0 || !st.name) {
                cleanupTemp();
                result.error = "Failed reading ZIP entry metadata";
                return result;
            }
            std::string_view name(st.name);
            if (!name.empty() && name.back() == '/') {
                continue;
            }

            std::string outPath;
            if (!resolveSafeExtractPath(tempDir, name, outPath, flatOnly)) {
                cleanupTemp();
                result.error = "Resolved path escaped target directory: " + std::string(name);
                return result;
            }

            std::filesystem::path outFsPath(outPath);
            if (outFsPath.has_parent_path()) {
                std::filesystem::create_directories(outFsPath.parent_path(), ec);
                if (ec) {
                    cleanupTemp();
                    result.error = "Failed to create output subdirectory";
                    return result;
                }
            }

            zip_file_t* zf = zip_fopen_index(archive, static_cast<zip_uint64_t>(i), 0);
            if (!zf) {
                cleanupTemp();
                result.error = "Failed to open ZIP entry for reading: " + std::string(name);
                return result;
            }

            std::ofstream outFile(outPath, std::ios::binary | std::ios::trunc);
            if (!outFile.is_open()) {
                zip_fclose(zf);
                cleanupTemp();
                result.error = "Failed to create extracted file: " + outPath;
                return result;
            }

            for (;;) {
                zip_int64_t n = zip_fread(zf, buffer.data(), buffer.size());
                if (n < 0) {
                    zip_fclose(zf);
                    cleanupTemp();
                    result.error = "Error reading compressed data from ZIP entry: " + std::string(name);
                    return result;
                }
                if (n == 0) break;

                if (static_cast<uint64_t>(n) > options.maxTotalUncompressedBytes - result.bytesProcessed) {
                    zip_fclose(zf);
                    cleanupTemp();
                    result.error = "ZIP extraction exceeded maximum uncompressed size limit";
                    return result;
                }
                outFile.write(reinterpret_cast<const char*>(buffer.data()), static_cast<std::streamsize>(n));
                if (!outFile.good()) {
                    zip_fclose(zf);
                    cleanupTemp();
                    result.error = "Disk write error while extracting ZIP entry";
                    return result;
                }
                result.bytesProcessed += static_cast<uint64_t>(n);
            }
            zip_fclose(zf);
            ++result.filesProcessed;
        }
#else
        std::ifstream in(zipFilePath, std::ios::binary | std::ios::ate);
        if (!in.is_open()) {
            cleanupTemp();
            result.error = "Failed to open ZIP file: " + zipFilePath;
            return result;
        }
        const std::streamoff fileSizeOff = in.tellg();
        if (fileSizeOff < 22) {
            cleanupTemp();
            result.error = "File is too small to be a valid ZIP archive";
            return result;
        }
        const uint64_t fileSize = static_cast<uint64_t>(fileSizeOff);

        // Locate End of Central Directory (EOCD) in the last 65557 bytes.
        const uint64_t searchLen = std::min<uint64_t>(fileSize, 65557ULL);
        const uint64_t searchStart = fileSize - searchLen;
        std::vector<uint8_t> tail(static_cast<size_t>(searchLen));
        in.seekg(static_cast<std::streamoff>(searchStart), std::ios::beg);
        in.read(reinterpret_cast<char*>(tail.data()), static_cast<std::streamsize>(searchLen));
        if (!in.good()) {
            cleanupTemp();
            result.error = "Failed reading ZIP tail";
            return result;
        }

        int64_t eocdIdx = -1;
        for (int64_t i = static_cast<int64_t>(searchLen) - 22; i >= 0; --i) {
            if (readU32Le(&tail[static_cast<size_t>(i)]) == 0x06054B50u) {
                uint16_t commentLen = readU16Le(&tail[static_cast<size_t>(i) + 20]);
                if (static_cast<uint64_t>(i) + 22ULL + commentLen == searchLen) {
                    eocdIdx = i;
                    break;
                }
            }
        }
        if (eocdIdx < 0) {
            cleanupTemp();
            result.error = "ZIP End of Central Directory not found";
            return result;
        }

        const uint8_t* eocd = &tail[static_cast<size_t>(eocdIdx)];
        uint16_t diskNum = readU16Le(eocd + 4);
        uint16_t cdDiskNum = readU16Le(eocd + 6);
        uint16_t totalEntries = readU16Le(eocd + 10);
        uint32_t cdSize = readU32Le(eocd + 12);
        uint32_t cdOffset = readU32Le(eocd + 16);

        if (diskNum != 0 || cdDiskNum != 0) {
            cleanupTemp();
            result.error = "Multi-disk ZIP archives are not supported";
            return result;
        }
        if (totalEntries > options.maxEntries) {
            cleanupTemp();
            result.error = "ZIP archive exceeds maximum entry limit (" + std::to_string(options.maxEntries) + ")";
            return result;
        }
        if (static_cast<uint64_t>(cdOffset) + static_cast<uint64_t>(cdSize) > fileSize || cdSize > 16u * 1024u * 1024u) {
            cleanupTemp();
            result.error = "ZIP Central Directory out of bounds";
            return result;
        }

        std::vector<uint8_t> cd(cdSize);
        in.seekg(static_cast<std::streamoff>(cdOffset), std::ios::beg);
        in.read(reinterpret_cast<char*>(cd.data()), static_cast<std::streamsize>(cdSize));
        if (!in.good()) {
            cleanupTemp();
            result.error = "Failed reading ZIP Central Directory";
            return result;
        }

        std::vector<CentralDirEntry> entries;
        entries.reserve(totalEntries);
        size_t pos = 0;
        uint64_t declaredTotal = 0;

        for (uint16_t i = 0; i < totalEntries; ++i) {
            if (pos + 46 > cd.size() || readU32Le(&cd[pos]) != 0x02014B50u) {
                cleanupTemp();
                result.error = "Corrupt ZIP Central Directory entry";
                return result;
            }
            CentralDirEntry e;
            e.flags = readU16Le(&cd[pos + 8]);
            e.method = readU16Le(&cd[pos + 10]);
            e.crc32 = readU32Le(&cd[pos + 16]);
            e.compressedSize = readU32Le(&cd[pos + 20]);
            e.uncompressedSize = readU32Le(&cd[pos + 24]);
            uint16_t nameLen = readU16Le(&cd[pos + 28]);
            uint16_t extraLen = readU16Le(&cd[pos + 30]);
            uint16_t commentLen = readU16Le(&cd[pos + 32]);
            e.localHeaderOffset = readU32Le(&cd[pos + 42]);
            pos += 46;
            if (pos + nameLen + extraLen + commentLen > cd.size()) {
                cleanupTemp();
                result.error = "Truncated ZIP Central Directory entry";
                return result;
            }
            e.name.assign(reinterpret_cast<const char*>(&cd[pos]), nameLen);
            pos += nameLen + extraLen + commentLen;

            if (!e.name.empty() && e.name.back() == '/') {
                if (flatOnly) {
                    cleanupTemp();
                    result.error = "Archive contains disallowed directory entry: " + e.name;
                    return result;
                }
                std::string_view trimmed(e.name.data(), e.name.size() - 1);
                if (!isSafeZipEntryPath(trimmed, false)) {
                    cleanupTemp();
                    result.error = "Unsafe directory path in ZIP: " + e.name;
                    return result;
                }
                continue;
            }

            if (!isSafeZipEntryPath(e.name, flatOnly)) {
                cleanupTemp();
                result.error = "Unsafe ZIP entry path rejected (Zip-Slip): " + e.name;
                return result;
            }
            if (options.enforceSharedMapRules && !isAllowedSharedMapFile(e.name)) {
                cleanupTemp();
                result.error = "Disallowed file type in shared map archive: " + e.name;
                return result;
            }
            if ((e.flags & 0x0001u) != 0) {
                cleanupTemp();
                result.error = "Encrypted ZIP entries are not supported";
                return result;
            }
            if (e.method != 0 && e.method != 8) {
                cleanupTemp();
                result.error = "Unsupported ZIP compression method: " + std::to_string(e.method);
                return result;
            }
            if (e.uncompressedSize > options.maxTotalUncompressedBytes ||
                declaredTotal > options.maxTotalUncompressedBytes - e.uncompressedSize) {
                cleanupTemp();
                result.error = "ZIP archive exceeds uncompressed size limit";
                return result;
            }
            declaredTotal += e.uncompressedSize;
            entries.push_back(std::move(e));
        }

        std::vector<uint8_t> inflateOutBuf(kCopyChunkBytes);

        for (const auto& e : entries) {
            if (static_cast<uint64_t>(e.localHeaderOffset) + 30ULL > fileSize) {
                cleanupTemp();
                result.error = "ZIP local header out of bounds";
                return result;
            }
            uint8_t lfh[30];
            in.seekg(static_cast<std::streamoff>(e.localHeaderOffset), std::ios::beg);
            in.read(reinterpret_cast<char*>(lfh), sizeof(lfh));
            if (!in.good() || readU32Le(lfh) != 0x04034B50u) {
                cleanupTemp();
                result.error = "Invalid ZIP local file header";
                return result;
            }
            uint16_t localNameLen = readU16Le(lfh + 26);
            uint16_t localExtraLen = readU16Le(lfh + 28);
            uint64_t dataOffset = static_cast<uint64_t>(e.localHeaderOffset) + 30ULL + localNameLen + localExtraLen;
            if (dataOffset + e.compressedSize > fileSize) {
                cleanupTemp();
                result.error = "ZIP entry data extends past end of file";
                return result;
            }

            std::string outPath;
            if (!resolveSafeExtractPath(tempDir, e.name, outPath, flatOnly)) {
                cleanupTemp();
                result.error = "Resolved path escaped target directory: " + e.name;
                return result;
            }
            std::filesystem::path outFsPath(outPath);
            if (outFsPath.has_parent_path()) {
                std::filesystem::create_directories(outFsPath.parent_path(), ec);
                if (ec) {
                    cleanupTemp();
                    result.error = "Failed to create output subdirectory";
                    return result;
                }
            }

            std::ofstream outFile(outPath, std::ios::binary | std::ios::trunc);
            if (!outFile.is_open()) {
                cleanupTemp();
                result.error = "Failed to create output file: " + outPath;
                return result;
            }

            in.seekg(static_cast<std::streamoff>(dataOffset), std::ios::beg);
            uint32_t runningCrc = 0;
            uint64_t entryWritten = 0;

            if (e.method == 0) {
                // Stored (uncompressed)
                uint64_t remaining = e.compressedSize;
                while (remaining > 0) {
                    size_t toRead = static_cast<size_t>(std::min<uint64_t>(remaining, buffer.size()));
                    in.read(reinterpret_cast<char*>(buffer.data()), static_cast<std::streamsize>(toRead));
                    if (!in.good()) {
                        cleanupTemp();
                        result.error = "Read error on stored ZIP entry: " + e.name;
                        return result;
                    }
                    if (toRead > options.maxTotalUncompressedBytes - result.bytesProcessed) {
                        cleanupTemp();
                        result.error = "ZIP extraction exceeded maximum uncompressed size limit";
                        return result;
                    }
                    runningCrc = updateCrc32(runningCrc, buffer.data(), toRead);
                    outFile.write(reinterpret_cast<const char*>(buffer.data()), static_cast<std::streamsize>(toRead));
                    if (!outFile.good()) {
                        cleanupTemp();
                        result.error = "Write error extracting ZIP entry: " + e.name;
                        return result;
                    }
                    remaining -= toRead;
                    entryWritten += toRead;
                    result.bytesProcessed += toRead;
                }
            } else {
#if defined(XC_ZIP_USE_ZLIB)
                z_stream zs{};
                if (inflateInit2(&zs, -MAX_WBITS) != Z_OK) {
                    cleanupTemp();
                    result.error = "zlib inflateInit2 failed";
                    return result;
                }
                struct InflateGuard {
                    z_stream* s;
                    ~InflateGuard() { inflateEnd(s); }
                } zguard{&zs};

                uint64_t remaining = e.compressedSize;
                int zret = Z_OK;
                while (zret != Z_STREAM_END) {
                    if (zs.avail_in == 0) {
                        if (remaining == 0) {
                            cleanupTemp();
                            result.error = "Truncated deflate stream in ZIP entry: " + e.name;
                            return result;
                        }
                        size_t toRead = static_cast<size_t>(std::min<uint64_t>(remaining, buffer.size()));
                        in.read(reinterpret_cast<char*>(buffer.data()), static_cast<std::streamsize>(toRead));
                        if (!in.good()) {
                            cleanupTemp();
                            result.error = "Read error on deflated ZIP entry: " + e.name;
                            return result;
                        }
                        zs.next_in = buffer.data();
                        zs.avail_in = static_cast<uInt>(toRead);
                        remaining -= toRead;
                    }

                    zs.next_out = inflateOutBuf.data();
                    zs.avail_out = static_cast<uInt>(inflateOutBuf.size());
                    zret = inflate(&zs, Z_NO_FLUSH);
                    if (zret != Z_OK && zret != Z_STREAM_END) {
                        cleanupTemp();
                        result.error = "Deflate decompression error in ZIP entry: " + e.name;
                        return result;
                    }
                    size_t produced = inflateOutBuf.size() - zs.avail_out;
                    if (produced > 0) {
                        if (produced > options.maxTotalUncompressedBytes - result.bytesProcessed) {
                            cleanupTemp();
                            result.error = "ZIP extraction exceeded maximum uncompressed size limit (zip bomb guard)";
                            return result;
                        }
                        runningCrc = updateCrc32(runningCrc, inflateOutBuf.data(), produced);
                        outFile.write(reinterpret_cast<const char*>(inflateOutBuf.data()), static_cast<std::streamsize>(produced));
                        if (!outFile.good()) {
                            cleanupTemp();
                            result.error = "Write error extracting ZIP entry: " + e.name;
                            return result;
                        }
                        entryWritten += produced;
                        result.bytesProcessed += produced;
                    }
                }
#else
                cleanupTemp();
                result.error = "Deflate compression requires libzip or zlib";
                return result;
#endif
            }

            if (runningCrc != e.crc32 || entryWritten != e.uncompressedSize) {
                cleanupTemp();
                result.error = "CRC-32 or size mismatch for ZIP entry: " + e.name;
                return result;
            }
            ++result.filesProcessed;
        }
#endif

        if (options.enforceSharedMapRules) {
            std::string reqErr;
            if (!verifySharedMapInfoDat(tempDir, reqErr)) {
                cleanupTemp();
                result.error = std::move(reqErr);
                return result;
            }
        }

        // Atomic swap into destDir.
        std::filesystem::path target(destDir);
        if (target.has_parent_path()) {
            std::filesystem::create_directories(target.parent_path(), ec);
        }
        if (std::filesystem::exists(target, ec)) {
            std::filesystem::remove_all(target, ec);
        }
        std::filesystem::rename(tempDir, target, ec);
        if (ec) {
            cleanupTemp();
            result.error = "Failed to move extracted map into destination directory";
            return result;
        }

        tempDir.clear();
        result.ok = true;
        return result;
    } catch (const std::exception& ex) {
        cleanupTemp();
        result.error = ex.what();
        return result;
    } catch (...) {
        cleanupTemp();
        result.error = "Unknown error during ZIP extraction";
        return result;
    }
}

ZipResult createMapZip(const std::string& mapDir,
                       const std::string& outZipPath,
                       uint64_t maxTotalBytes) noexcept {
    ZipResult result;
    std::string tmpZipPath;
    auto cleanupTmp = [&]() noexcept {
        if (!tmpZipPath.empty()) {
            std::error_code ec;
            std::filesystem::remove(tmpZipPath, ec);
        }
    };

    try {
        std::error_code ec;
        if (!std::filesystem::is_directory(mapDir, ec)) {
            result.error = "Map directory does not exist: " + mapDir;
            return result;
        }

        std::vector<std::filesystem::path> files;
        uint64_t totalRawBytes = 0;
        for (const auto& entry : std::filesystem::directory_iterator(mapDir, ec)) {
            if (!entry.is_regular_file(ec)) continue;
            std::string filename = entry.path().filename().string();
            if (!isSafeZipEntryPath(filename, true) || !isAllowedSharedMapFile(filename)) {
                continue;
            }
            uint64_t sz = entry.file_size(ec);
            if (ec) continue;
            if (sz > maxTotalBytes || totalRawBytes > maxTotalBytes - sz) {
                result.error = "Map files exceed maximum archive size limit";
                return result;
            }
            totalRawBytes += sz;
            files.push_back(entry.path());
        }

        if (files.empty()) {
            result.error = "No allowed map files found in directory";
            return result;
        }
        std::sort(files.begin(), files.end());

        std::filesystem::path outTarget(outZipPath);
        if (outTarget.has_parent_path()) {
            std::filesystem::create_directories(outTarget.parent_path(), ec);
        }
        tmpZipPath = outZipPath + ".tmp";
        std::filesystem::remove(tmpZipPath, ec);

#if defined(XC_HAS_LIBZIP)
        int zipErr = 0;
        zip_t* archive = zip_open(tmpZipPath.c_str(), ZIP_CREATE | ZIP_TRUNCATE, &zipErr);
        if (!archive) {
            result.error = "Failed to create ZIP archive (libzip error " + std::to_string(zipErr) + ")";
            return result;
        }

        for (const auto& filePath : files) {
            std::string name = filePath.filename().string();
            zip_source_t* src = zip_source_file(archive, filePath.c_str(), 0, -1);
            if (!src) {
                zip_discard(archive);
                cleanupTmp();
                result.error = "Failed to open source file for ZIP: " + name;
                return result;
            }
            if (zip_file_add(archive, name.c_str(), src, ZIP_FL_OVERWRITE | ZIP_FL_ENC_UTF_8) < 0) {
                zip_source_free(src);
                zip_discard(archive);
                cleanupTmp();
                result.error = "Failed to add file to ZIP: " + name;
                return result;
            }
            ++result.filesProcessed;
        }

        if (zip_close(archive) != 0) {
            zip_discard(archive);
            cleanupTmp();
            result.error = "Failed to finalize ZIP archive";
            return result;
        }
        result.bytesProcessed = std::filesystem::file_size(tmpZipPath, ec);
#else
        std::ofstream out(tmpZipPath, std::ios::binary | std::ios::trunc);
        if (!out.is_open()) {
            result.error = "Failed to create output ZIP file: " + tmpZipPath;
            return result;
        }

        struct WrittenEntry {
            std::string name;
            uint16_t method = 0;
            uint32_t crc = 0;
            uint32_t compressedSize = 0;
            uint32_t uncompressedSize = 0;
            uint32_t localOffset = 0;
        };
        std::vector<WrittenEntry> written;
        written.reserve(files.size());
        std::vector<uint8_t> inBuf(kCopyChunkBytes);
#if defined(XC_ZIP_USE_ZLIB)
        std::vector<uint8_t> defBuf(kCopyChunkBytes);
#endif

        for (const auto& filePath : files) {
            std::string name = filePath.filename().string();
            std::ifstream inFile(filePath, std::ios::binary);
            if (!inFile.is_open()) {
                cleanupTmp();
                result.error = "Failed to open input file: " + filePath.string();
                return result;
            }

            WrittenEntry we;
            we.name = name;
            we.localOffset = static_cast<uint32_t>(out.tellp());
#if defined(XC_ZIP_USE_ZLIB)
            we.method = 8;
#else
            we.method = 0;
#endif

            // Write placeholder Local File Header (patched after streaming).
            writeU32Le(out, 0x04034B50u);
            writeU16Le(out, 20);  // version needed
            writeU16Le(out, 0);   // flags
            writeU16Le(out, we.method);
            writeU16Le(out, 0);   // mtime
            writeU16Le(out, 0);   // mdate
            writeU32Le(out, 0);   // crc32 (placeholder)
            writeU32Le(out, 0);   // comp size (placeholder)
            writeU32Le(out, 0);   // uncomp size (placeholder)
            writeU16Le(out, static_cast<uint16_t>(name.size()));
            writeU16Le(out, 0);   // extra len
            out.write(name.data(), static_cast<std::streamsize>(name.size()));

            uint32_t crc = 0;
            uint64_t rawBytes = 0;
            uint64_t compBytes = 0;

#if defined(XC_ZIP_USE_ZLIB)
            z_stream zs{};
            if (deflateInit2(&zs, Z_DEFAULT_COMPRESSION, Z_DEFLATED, -MAX_WBITS, 8, Z_DEFAULT_STRATEGY) != Z_OK) {
                cleanupTmp();
                result.error = "zlib deflateInit2 failed";
                return result;
            }
            struct DeflateGuard {
                z_stream* s;
                ~DeflateGuard() { deflateEnd(s); }
            } dguard{&zs};

            bool eof = false;
            while (!eof) {
                inFile.read(reinterpret_cast<char*>(inBuf.data()), static_cast<std::streamsize>(inBuf.size()));
                std::streamsize got = inFile.gcount();
                eof = inFile.eof();
                if (got > 0) {
                    crc = updateCrc32(crc, inBuf.data(), static_cast<size_t>(got));
                    rawBytes += static_cast<uint64_t>(got);
                }
                zs.next_in = inBuf.data();
                zs.avail_in = static_cast<uInt>(got);
                int flush = eof ? Z_FINISH : Z_NO_FLUSH;
                do {
                    zs.next_out = defBuf.data();
                    zs.avail_out = static_cast<uInt>(defBuf.size());
                    int ret = deflate(&zs, flush);
                    if (ret == Z_STREAM_ERROR) {
                        cleanupTmp();
                        result.error = "zlib deflate error";
                        return result;
                    }
                    size_t have = defBuf.size() - zs.avail_out;
                    if (have > 0) {
                        out.write(reinterpret_cast<const char*>(defBuf.data()), static_cast<std::streamsize>(have));
                        compBytes += have;
                    }
                } while (zs.avail_out == 0);
            }
#else
            while (inFile) {
                inFile.read(reinterpret_cast<char*>(inBuf.data()), static_cast<std::streamsize>(inBuf.size()));
                std::streamsize got = inFile.gcount();
                if (got > 0) {
                    crc = updateCrc32(crc, inBuf.data(), static_cast<size_t>(got));
                    out.write(reinterpret_cast<const char*>(inBuf.data()), got);
                    rawBytes += static_cast<uint64_t>(got);
                    compBytes += static_cast<uint64_t>(got);
                }
            }
#endif
            auto endPos = out.tellp();
            we.crc = crc;
            we.compressedSize = static_cast<uint32_t>(compBytes);
            we.uncompressedSize = static_cast<uint32_t>(rawBytes);

            // Patch CRC + sizes in Local File Header.
            out.seekp(static_cast<std::streamoff>(we.localOffset + 14), std::ios::beg);
            writeU32Le(out, we.crc);
            writeU32Le(out, we.compressedSize);
            writeU32Le(out, we.uncompressedSize);
            out.seekp(endPos, std::ios::beg);

            written.push_back(std::move(we));
            ++result.filesProcessed;
        }

        uint32_t cdStart = static_cast<uint32_t>(out.tellp());
        for (const auto& we : written) {
            writeU32Le(out, 0x02014B50u);
            writeU16Le(out, 20);  // version made by
            writeU16Le(out, 20);  // version needed
            writeU16Le(out, 0);   // flags
            writeU16Le(out, we.method);
            writeU16Le(out, 0);   // mtime
            writeU16Le(out, 0);   // mdate
            writeU32Le(out, we.crc);
            writeU32Le(out, we.compressedSize);
            writeU32Le(out, we.uncompressedSize);
            writeU16Le(out, static_cast<uint16_t>(we.name.size()));
            writeU16Le(out, 0);   // extra
            writeU16Le(out, 0);   // comment
            writeU16Le(out, 0);   // disk start
            writeU16Le(out, 0);   // internal attr
            writeU32Le(out, 0);   // external attr
            writeU32Le(out, we.localOffset);
            out.write(we.name.data(), static_cast<std::streamsize>(we.name.size()));
        }
        uint32_t cdEnd = static_cast<uint32_t>(out.tellp());
        uint32_t cdSize = cdEnd - cdStart;

        // End of Central Directory record.
        writeU32Le(out, 0x06054B50u);
        writeU16Le(out, 0);
        writeU16Le(out, 0);
        writeU16Le(out, static_cast<uint16_t>(written.size()));
        writeU16Le(out, static_cast<uint16_t>(written.size()));
        writeU32Le(out, cdSize);
        writeU32Le(out, cdStart);
        writeU16Le(out, 0);

        out.flush();
        if (!out.good()) {
            cleanupTmp();
            result.error = "Disk write error finalizing ZIP archive";
            return result;
        }
        result.bytesProcessed = static_cast<uint64_t>(out.tellp());
        out.close();
#endif

        if (result.bytesProcessed > maxTotalBytes) {
            cleanupTmp();
            result.error = "Resulting ZIP exceeds maximum archive size";
            return result;
        }

        std::filesystem::rename(tmpZipPath, outTarget, ec);
        if (ec) {
            cleanupTmp();
            result.error = "Failed to move created ZIP into place";
            return result;
        }
        tmpZipPath.clear();
        result.ok = true;
        return result;
    } catch (const std::exception& ex) {
        cleanupTmp();
        result.error = ex.what();
        return result;
    } catch (...) {
        cleanupTmp();
        result.error = "Unknown error creating map ZIP";
        return result;
    }
}

}  // namespace xc::multiplayer
