#pragma once

#include <cstddef>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

#include "xc/multiplayer/http_transport.hpp"

namespace xc::quest {

/// Creates an IHttpTransport backed by Quest's native libweb-utils (libcurl + Android CA certs).
std::shared_ptr<xc::multiplayer::IHttpTransport> createWebUtilsHttpTransport() noexcept;

/// Fetches a small binary resource (e.g. BeatSaver cover JPEG) directly into memory (no disk I/O).
std::vector<uint8_t> fetchUrlBytes(const std::string& url,
                                   std::size_t maxBytes = 2 * 1024 * 1024,
                                   int timeoutSec = 10) noexcept;

}  // namespace xc::quest
