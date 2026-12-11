#pragma once

#include <functional>
#include <memory>
#include <string>
#include <string_view>
#include <vector>

#include "HMUI/CurvedTextMeshPro.hpp"
#include "HMUI/ImageView.hpp"
#include "TMPro/TextMeshProUGUI.hpp"
#include "UnityEngine/Events/UnityAction.hpp"
#include "UnityEngine/GameObject.hpp"
#include "UnityEngine/Object.hpp"
#include "UnityEngine/Transform.hpp"
#include "UnityEngine/UI/Button.hpp"
#include "bsml/shared/BSML.hpp"
#include "bsml/shared/BSML-Lite.hpp"
#include "bsml/shared/BSML/Parsing/BSMLParser.hpp"
#include "custom-types/shared/delegate.hpp"
#include "paper2_scotland2/shared/logger.hpp"

#include "xc/core/config.hpp"
#include "xc/core/runtime.hpp"

namespace xc::quest::ui {

inline constexpr auto UiLog = Paper::ConstLoggerContext("XC.UI");

inline std::shared_ptr<BSML::BSMLParser> parseBsml(std::string_view xml,
                                                   UnityEngine::Transform* parent,
                                                   System::Object* host = nullptr) noexcept {
    try {
        if (!parent) return nullptr;
        return BSML::parse_and_construct(xml, parent, host);
    } catch (const std::exception& e) {
        UiLog.error("BSML parse_and_construct exception: {}", e.what());
        return nullptr;
    } catch (...) {
        UiLog.error("BSML parse_and_construct unknown exception");
        return nullptr;
    }
}

inline UnityEngine::GameObject* findTagged(const std::shared_ptr<BSML::BSMLParser>& parser,
                                           const std::string& tag) noexcept {
    try {
        if (!parser || !parser->parserParams) return nullptr;
        const auto& objs = parser->parserParams->GetObjectsWithTag(tag);
        if (objs.empty()) return nullptr;
        return objs.front();
    } catch (...) {
        return nullptr;
    }
}

template <typename T>
inline T* findTaggedComponent(const std::shared_ptr<BSML::BSMLParser>& parser,
                              const std::string& tag) noexcept {
    try {
        auto* go = findTagged(parser, tag);
        if (!go) return nullptr;
        return go->GetComponent<T*>();
    } catch (...) {
        return nullptr;
    }
}

inline UnityEngine::UI::Button* bindButton(const std::shared_ptr<BSML::BSMLParser>& parser,
                                           const std::string& tag,
                                           std::function<void()> onClick) noexcept {
    try {
        auto* btn = findTaggedComponent<UnityEngine::UI::Button>(parser, tag);
        if (!btn) return nullptr;
        if (onClick) {
            btn->get_onClick()->AddListener(
                custom_types::MakeDelegate<UnityEngine::Events::UnityAction*>(
                    std::function<void()>([fn = std::move(onClick)]() {
                        try {
                            fn();
                        } catch (const std::exception& e) {
                            UiLog.error("Button click exception: {}", e.what());
                        } catch (...) {
                        }
                    })));
        }
        return btn;
    } catch (...) {
        return nullptr;
    }
}

inline void setButtonText(UnityEngine::UI::Button* btn, const std::string& text) noexcept {
    try {
        if (!btn) return;
        BSML::Lite::SetButtonText(btn, text);
    } catch (...) {
    }
}

inline void setActive(UnityEngine::GameObject* go, bool active) noexcept {
    try {
        if (go) go->SetActive(active);
    } catch (...) {
    }
}

inline void clearChildren(UnityEngine::Transform* parent) noexcept {
    try {
        if (!parent) return;
        int count = parent->get_childCount();
        std::vector<UnityEngine::GameObject*> toDestroy;
        toDestroy.reserve(static_cast<std::size_t>(count));
        for (int i = 0; i < count; ++i) {
            auto child = parent->GetChild(i);
            if (child && child->get_gameObject()) {
                toDestroy.push_back(child->get_gameObject());
            }
        }
        for (auto* go : toDestroy) {
            if (go) UnityEngine::Object::Destroy(go);
        }
    } catch (...) {
    }
}

inline std::string escapeXml(std::string_view input) {
    std::string out;
    out.reserve(input.size() + 8);
    for (char c : input) {
        switch (c) {
            case '&': out += "&amp;"; break;
            case '<': out += "&lt;"; break;
            case '>': out += "&gt;"; break;
            case '\'': out += "&apos;"; break;
            case '"': out += "&quot;"; break;
            default: out += c; break;
        }
    }
    return out;
}

struct ServerUrlParts {
    std::string protocol = "https";
    std::string host = "xcbsmp.xcrafttm.dev";
    std::string port;
};

inline ServerUrlParts splitServerUrl(const std::string& url) {
    ServerUrlParts parts;
    xc::core::ParsedServerUrl parsed;
    if (xc::core::parseServerUrl(url, parsed)) {
        parts.protocol = (parsed.scheme == "http") ? "http" : "https";
        parts.host = parsed.host;
        if (parsed.hasExplicitPort && parsed.httpPort != 0) {
            parts.port = std::to_string(parsed.httpPort);
        }
    }
    return parts;
}

inline std::string combineServerUrl(const ServerUrlParts& p) {
    std::string proto = (p.protocol == "http") ? "http" : "https";
    std::string host = p.host;
    while (!host.empty() && (host.front() == ' ' || host.front() == '/')) host.erase(host.begin());
    while (!host.empty() && (host.back() == ' ' || host.back() == '/')) host.pop_back();
    if (host.empty()) host = "xcbsmp.xcrafttm.dev";
    std::string port = p.port;
    while (!port.empty() && port.front() == ' ') port.erase(port.begin());
    while (!port.empty() && port.back() == ' ') port.pop_back();
    if (!port.empty()) {
        return proto + "://" + host + ":" + port;
    }
    return proto + "://" + host;
}

}  // namespace xc::quest::ui
