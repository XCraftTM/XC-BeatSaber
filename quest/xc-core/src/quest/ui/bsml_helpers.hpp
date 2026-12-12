#pragma once

#include <functional>
#include <memory>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

#include "GlobalNamespace/BeatmapCharacteristicCollection.hpp"
#include "GlobalNamespace/BeatmapCharacteristicSO.hpp"
#include "GlobalNamespace/BeatmapDifficulty.hpp"
#include "GlobalNamespace/BeatmapKey.hpp"
#ifdef XC_BS_1_45_3
#include "GlobalNamespace/BeatmapCharacteristic.hpp"
#include "GlobalNamespace/BeatmapCharacteristicExtensions.hpp"
#include "GlobalNamespace/GameplayType.hpp"
#endif
#include "GlobalNamespace/GameplayModifiers.hpp"
#include "GlobalNamespace/UIKeyboardManager.hpp"
#include "HMUI/CurvedTextMeshPro.hpp"
#include "HMUI/ImageView.hpp"
#include "HMUI/InputFieldView.hpp"
#include "HMUI/ScrollView.hpp"
#include "HMUI/UIKeyboard.hpp"
#include "TMPro/TextMeshProUGUI.hpp"
#include "UnityEngine/Color.hpp"
#include "UnityEngine/Component.hpp"
#include "UnityEngine/Events/UnityAction.hpp"
#include "UnityEngine/GameObject.hpp"
#include "UnityEngine/Object.hpp"
#include "UnityEngine/RectTransform.hpp"
#include "UnityEngine/Resources.hpp"
#include "UnityEngine/Transform.hpp"
#include "UnityEngine/UI/Button.hpp"
#include "UnityEngine/UI/ContentSizeFitter.hpp"
#include "UnityEngine/UI/LayoutElement.hpp"
#include "UnityEngine/UI/VerticalLayoutGroup.hpp"
#include "UnityEngine/Vector2.hpp"
#include "bsml/shared/BSML.hpp"
#include "bsml/shared/BSML-Lite.hpp"
#include "bsml/shared/BSML/Components/Backgroundable.hpp"
#include "bsml/shared/BSML/Parsing/BSMLParser.hpp"
#include "bsml/shared/Helpers/getters.hpp"
#include "custom-types/shared/delegate.hpp"
#include "paper2_scotland2/shared/logger.hpp"
#include "songcore/shared/SongCore.hpp"

#include "xc/core/config.hpp"
#include "xc/core/runtime.hpp"
#include "xc/protocol/models.hpp"

namespace xc::quest::ui {

inline constexpr auto UiLog = Paper::ConstLoggerContext("XC.UI");

/// Null-safe pointer extraction from UnityW<T> (never throws NullUnityWException under CORDL_RUNTIME_FIELD_NULL_CHECKS).
template <typename T>
inline T* safePtr(UnityW<T> w) noexcept {
    return w ? w.ptr() : nullptr;
}

/// Converts every BSML::Backgroundable under `root` from opaque black into Beat Saber's
/// translucent dark-glass look (matching PC `#00000099`..`#000000B8` panels).
inline void applyGlassBackgrounds(UnityEngine::Transform* root,
                                  float alpha = 0.56f,
                                  UnityEngine::Color tint = UnityEngine::Color(0.03f, 0.05f, 0.09f, 0.56f)) noexcept {
    try {
        if (!root) return;
        tint.a = alpha;
        auto bgs = root->GetComponentsInChildren<BSML::Backgroundable*>(true);
        if (!bgs) return;
        for (int i = 0; i < bgs.size(); ++i) {
            auto* bg = bgs[i];
            if (!bg || !bg->background) continue;
            bg->background->set_color(tint);
            bg->background->set_gradient(false);
        }
    } catch (...) {
    }
}

inline std::shared_ptr<BSML::BSMLParser> parseBsml(std::string_view xml,
                                                   UnityEngine::Transform* parent,
                                                   System::Object* host = nullptr,
                                                   float glassAlpha = 0.56f) noexcept {
    try {
        if (!parent) return nullptr;
        auto parser = BSML::parse_and_construct(xml, parent, host);
        if (glassAlpha > 0.0f) {
            applyGlassBackgrounds(parent, glassAlpha);
        }
        return parser;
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

/// Dismisses any active Beat Saber UIKeyboard attached to `input` (e.g. on Host -> Guest transfer).
inline void dismissInputFieldKeyboard(HMUI::InputFieldView* input) noexcept {
    try {
        if (!input) return;
        bool closed = false;
        if (auto allMgrs = UnityEngine::Resources::FindObjectsOfTypeAll<GlobalNamespace::UIKeyboardManager*>()) {
            for (int i = 0; i < static_cast<int>(allMgrs.size()); ++i) {
                auto* mgr = allMgrs[i];
                if (!mgr) continue;
                if (safePtr(mgr->_selectedInput) == input) {
                    mgr->CloseKeyboard();
                    closed = true;
                }
            }
        }
        if (!closed && input->_hasKeyboardAssigned) {
            if (auto* kb = UnityEngine::Object::FindObjectOfType<HMUI::UIKeyboard*>()) {
                input->DeactivateKeyboard(kb);
            }
        }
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

/// Creates a properly anchored, edge-to-edge BSML ScrollView inside `panelBox`
/// (ZERO negative-margin bleed, ZERO crushed height!) and returns the inner
/// `VerticalLayoutGroup` content Transform to add settings or cards into.
inline UnityEngine::Transform* createBoundedScrollContent(UnityEngine::Transform* panelBox,
                                                          float contentWidth,
                                                          float spacing = 1.2f) noexcept {
    try {
        if (!panelBox) return nullptr;
        auto* contentGo = BSML::Lite::CreateScrollView(panelBox);
        if (!contentGo) return nullptr;

        // Walk up to the direct child of `panelBox` (the BSMLScrollView root) and stretch it
        // cleanly inside `panelBox` with neat padding so nothing bleeds outside the card.
        auto scrollRoot = contentGo->get_transform();
        while (scrollRoot && scrollRoot->get_parent() && scrollRoot->get_parent().ptr() != panelBox) {
            scrollRoot = scrollRoot->get_parent();
        }
        if (scrollRoot) {
            if (auto* rt = scrollRoot->GetComponent<UnityEngine::RectTransform*>()) {
                rt->set_anchorMin(UnityEngine::Vector2(0.0f, 0.0f));
                rt->set_anchorMax(UnityEngine::Vector2(1.0f, 1.0f));
                rt->set_offsetMin(UnityEngine::Vector2(2.0f, 2.0f));
                rt->set_offsetMax(UnityEngine::Vector2(-2.0f, -2.0f));
                rt->set_anchoredPosition(UnityEngine::Vector2(0.0f, 0.0f));
            }
            if (auto* le = scrollRoot->GetComponent<UnityEngine::UI::LayoutElement*>()) {
                le->set_ignoreLayout(false);
            }
        }

        // Configure the inner Content VerticalLayoutGroup + ContentSizeFitter cleanly.
        auto* vlg = contentGo->GetComponent<UnityEngine::UI::VerticalLayoutGroup*>();
        if (vlg) {
            vlg->set_spacing(spacing);
            vlg->set_childControlWidth(true);
            vlg->set_childForceExpandWidth(true);
            vlg->set_childControlHeight(true);
            vlg->set_childForceExpandHeight(false);
        }
        auto* csf = contentGo->GetComponent<UnityEngine::UI::ContentSizeFitter*>();
        if (!csf) csf = contentGo->AddComponent<UnityEngine::UI::ContentSizeFitter*>();
        if (csf) {
            csf->set_verticalFit(UnityEngine::UI::ContentSizeFitter_FitMode::PreferredSize);
        }
        if (auto* crt = contentGo->GetComponent<UnityEngine::RectTransform*>()) {
            crt->set_sizeDelta(UnityEngine::Vector2(contentWidth, 0.0f));
        }

        return contentGo->get_transform().ptr();
    } catch (const std::exception& e) {
        UiLog.error("createBoundedScrollContent exception: {}", e.what());
        return nullptr;
    } catch (...) {
        return nullptr;
    }
}

/// Guarantees every BSML::Lite setting row added to `listContent` has an explicit
/// `LayoutElement` height + `RectTransform` sizeDelta on its direct row container so
/// VerticalLayoutGroup NEVER crushes rows to height 0 (fixes all overlapping settings!).
inline void fixSettingRow(UnityEngine::Component* widget,
                          UnityEngine::Transform* listContent,
                          float rowHeight = 7.6f,
                          float rowWidth = 84.0f) noexcept {
    try {
        if (!widget || !listContent) return;
        auto row = widget->get_transform();
        while (row && row->get_parent() && row->get_parent().ptr() != listContent) {
            row = row->get_parent();
        }
        if (!row) return;
        auto go = row->get_gameObject();
        if (!go) return;

        auto* le = go->GetComponent<UnityEngine::UI::LayoutElement*>();
        if (!le) le = go->AddComponent<UnityEngine::UI::LayoutElement*>();
        if (le) {
            le->set_minHeight(rowHeight);
            le->set_preferredHeight(rowHeight);
            le->set_flexibleHeight(0.0f);
            le->set_minWidth(rowWidth);
            le->set_preferredWidth(rowWidth);
            le->set_flexibleWidth(1.0f);
        }
        if (auto* rt = go->GetComponent<UnityEngine::RectTransform*>()) {
            rt->set_sizeDelta(UnityEngine::Vector2(rowWidth, rowHeight));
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

inline GlobalNamespace::GameplayModifiers* toGameModifiers(xc::protocol::ModifierFlags flags,
                                                           xc::protocol::SongSpeed speed) noexcept {
    using GM = GlobalNamespace::GameplayModifiers;
    using Energy = GlobalNamespace::GameplayModifiers_EnergyType;
    using Obs = GlobalNamespace::GameplayModifiers_EnabledObstacleType;
    using Speed = GlobalNamespace::GameplayModifiers_SongSpeed;

    auto has = [flags](xc::protocol::ModifierFlags bit) {
        return (static_cast<uint32_t>(flags) & static_cast<uint32_t>(bit)) != 0;
    };

    Energy energyType = has(xc::protocol::ModifierFlags::BatteryEnergy) ? Energy::Battery : Energy::Bar;
    Obs obsType = has(xc::protocol::ModifierFlags::NoWalls) ? Obs::NoObstacles : Obs::All;
    Speed gmSpeed = Speed::Normal;
    switch (speed) {
        case xc::protocol::SongSpeed::Slower: gmSpeed = Speed::Slower; break;
        case xc::protocol::SongSpeed::Faster: gmSpeed = Speed::Faster; break;
        case xc::protocol::SongSpeed::SuperFast: gmSpeed = Speed::SuperFast; break;
        case xc::protocol::SongSpeed::Normal:
        default: gmSpeed = Speed::Normal; break;
    }

    return GM::New_ctor(
        energyType,
        has(xc::protocol::ModifierFlags::NoFail),
        has(xc::protocol::ModifierFlags::InstaFail),
        false,
        obsType,
        has(xc::protocol::ModifierFlags::NoBombs),
        false,
        has(xc::protocol::ModifierFlags::StrictAngles),
        has(xc::protocol::ModifierFlags::DisappearingArrows),
        gmSpeed,
        has(xc::protocol::ModifierFlags::NoArrows),
        has(xc::protocol::ModifierFlags::GhostNotes),
        has(xc::protocol::ModifierFlags::ProMode),
        has(xc::protocol::ModifierFlags::ZenMode),
        has(xc::protocol::ModifierFlags::SmallNotes));
}

inline std::pair<xc::protocol::ModifierFlags, xc::protocol::SongSpeed> fromGameModifiers(
    GlobalNamespace::GameplayModifiers* gm) noexcept {
    using MF = xc::protocol::ModifierFlags;
    uint32_t bits = 0;
    xc::protocol::SongSpeed speed = xc::protocol::SongSpeed::Normal;
    if (!gm) return {MF::None, speed};

    auto add = [&bits](MF f) { bits |= static_cast<uint32_t>(f); };
    if (gm->get_energyType() == GlobalNamespace::GameplayModifiers_EnergyType::Battery) add(MF::BatteryEnergy);
    if (gm->get_noFailOn0Energy()) add(MF::NoFail);
    if (gm->get_instaFail()) add(MF::InstaFail);
    if (gm->get_enabledObstacleType() == GlobalNamespace::GameplayModifiers_EnabledObstacleType::NoObstacles) add(MF::NoWalls);
    if (gm->get_noBombs()) add(MF::NoBombs);
    if (gm->get_strictAngles()) add(MF::StrictAngles);
    if (gm->get_disappearingArrows()) add(MF::DisappearingArrows);
    if (gm->get_noArrows()) add(MF::NoArrows);
    if (gm->get_ghostNotes()) add(MF::GhostNotes);
    if (gm->get_proMode()) add(MF::ProMode);
    if (gm->get_zenMode()) add(MF::ZenMode);
    if (gm->get_smallCubes()) add(MF::SmallNotes);

    switch (gm->get_songSpeed()) {
        case GlobalNamespace::GameplayModifiers_SongSpeed::Slower: speed = xc::protocol::SongSpeed::Slower; break;
        case GlobalNamespace::GameplayModifiers_SongSpeed::Faster: speed = xc::protocol::SongSpeed::Faster; break;
        case GlobalNamespace::GameplayModifiers_SongSpeed::SuperFast: speed = xc::protocol::SongSpeed::SuperFast; break;
        default: speed = xc::protocol::SongSpeed::Normal; break;
    }
    return {static_cast<MF>(bits), speed};
}

/// Resolves BOTH built-in Beat Saber characteristics (Standard, OneSaber, NoArrows, 360Degree,
/// 90Degree) AND SongCore custom characteristics (Lawless, Lightshow, etc.).
inline GlobalNamespace::BeatmapCharacteristicSO* findBeatmapCharacteristic(const std::string& serializedName) noexcept {
    try {
        std::string target = serializedName.empty() ? "Standard" : serializedName;

        // 1. Beat Saber's BeatmapCharacteristicCollection (built-in + custom).
        if (auto* container = BSML::Helpers::GetDiContainer()) {
            if (auto* coll = container->TryResolve<GlobalNamespace::BeatmapCharacteristicCollection*>()) {
                auto c = coll->GetBeatmapCharacteristicBySerializedName(target);
                if (c) return c.ptr();
            }
        }

        // 2. SongCore custom characteristics registry.
#ifdef XC_BS_1_45_3
        if (auto sc = SongCore::API::Characteristics::GetCharacteristicBySerializedName(target);
            sc.has_value() && sc->characteristicSO.unchecked_ptr() != nullptr) {
            return sc->characteristicSO.unchecked_ptr();
        }
#else
        if (auto* sc = SongCore::API::Characteristics::GetCharacteristicBySerializedName(target)) {
            return sc;
        }
#endif

        // 3. Universal fallback: scan loaded BeatmapCharacteristicSO assets in memory.
        auto all = UnityEngine::Resources::FindObjectsOfTypeAll<GlobalNamespace::BeatmapCharacteristicSO*>();
        if (all) {
            GlobalNamespace::BeatmapCharacteristicSO* standardFallback = nullptr;
            for (int i = 0; i < all.size(); ++i) {
                auto* c = all[i];
                if (!c || !c->serializedName) continue;
                std::string sn = static_cast<std::string>(c->serializedName);
                if (sn == target) return c;
                if (sn == "Standard") standardFallback = c;
            }
            if (standardFallback) return standardFallback;
        }
    } catch (...) {
    }
    return nullptr;
}

#ifdef XC_BS_1_45_3
inline GlobalNamespace::BeatmapCharacteristic findBeatmapCharacteristicEnum(const std::string& serializedName) noexcept {
    try {
        std::string target = serializedName.empty() ? "Standard" : serializedName;
        GlobalNamespace::BeatmapCharacteristic ch = GlobalNamespace::BeatmapCharacteristic::Standard;
        if (GlobalNamespace::BeatmapCharacteristicExtensions::BeatmapCharacteristicFromSerializedName(
                StringW(target), byref(ch))) {
            return ch;
        }
        if (auto* so = findBeatmapCharacteristic(target)) {
            return GlobalNamespace::BeatmapCharacteristicExtensions::AsEnum(so);
        }
    } catch (...) {
    }
    return GlobalNamespace::BeatmapCharacteristic::Standard;
}
#endif

inline GlobalNamespace::BeatmapKey makeBeatmapKey(const std::string& levelId,
                                                  const std::string& characteristicName,
                                                  GlobalNamespace::BeatmapDifficulty difficulty) noexcept {
    if (levelId.empty()) return GlobalNamespace::BeatmapKey{};
#ifdef XC_BS_1_45_3
    return GlobalNamespace::BeatmapKey(
        findBeatmapCharacteristicEnum(characteristicName),
        difficulty,
        StringW(levelId),
        GlobalNamespace::GameplayType::BeatSaber);
#else
    auto* charSO = findBeatmapCharacteristic(characteristicName);
    if (!charSO) return GlobalNamespace::BeatmapKey{};
    return GlobalNamespace::BeatmapKey(charSO, difficulty, StringW(levelId));
#endif
}

inline GlobalNamespace::BeatmapKey makeBeatmapKey(const StringW& levelId,
                                                  const std::string& characteristicName,
                                                  GlobalNamespace::BeatmapDifficulty difficulty) noexcept {
    if (!levelId) return GlobalNamespace::BeatmapKey{};
#ifdef XC_BS_1_45_3
    return GlobalNamespace::BeatmapKey(
        findBeatmapCharacteristicEnum(characteristicName),
        difficulty,
        levelId,
        GlobalNamespace::GameplayType::BeatSaber);
#else
    auto* charSO = findBeatmapCharacteristic(characteristicName);
    if (!charSO) return GlobalNamespace::BeatmapKey{};
    return GlobalNamespace::BeatmapKey(charSO, difficulty, levelId);
#endif
}

inline std::string beatmapKeyCharacteristicName(GlobalNamespace::BeatmapKey key) noexcept {
    try {
#ifdef XC_BS_1_45_3
        StringW sn = GlobalNamespace::BeatmapCharacteristicExtensions::SerializedName(key.characteristic);
        if (sn) {
            std::string s = static_cast<std::string>(sn);
            if (!s.empty()) return s;
        }
#else
        if (key.beatmapCharacteristic && key.beatmapCharacteristic->serializedName) {
            std::string s = static_cast<std::string>(key.beatmapCharacteristic->serializedName);
            if (!s.empty()) return s;
        }
#endif
    } catch (...) {
    }
    return "Standard";
}

}  // namespace xc::quest::ui
