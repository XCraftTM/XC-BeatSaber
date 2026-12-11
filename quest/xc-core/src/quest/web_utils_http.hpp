#pragma once

#include <memory>

#include "xc/multiplayer/http_transport.hpp"

namespace xc::quest {

/// Creates an IHttpTransport backed by Quest's native libweb-utils (libcurl + Android CA certs).
std::shared_ptr<xc::multiplayer::IHttpTransport> createWebUtilsHttpTransport() noexcept;

}  // namespace xc::quest
