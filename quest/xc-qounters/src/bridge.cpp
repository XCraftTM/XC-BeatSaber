// Qounters++ side of the live ranking: a text source, the event that refreshes it and a
// template that adds a ready-made counter. This is the only XC code that links against
// Qounters++ and MetaCore; XC Core loads it only when a verified Qounters++ is installed
// (see quest/xc-core/src/quest/qounters_integration.cpp and docs/features/qounters-live-ranking.md).

#include <cstring>
#include <exception>
#include <string>

#include "UnityEngine/GameObject.hpp"
#include "UnityEngine/UI/HorizontalLayoutGroup.hpp"
#include "bsml/shared/BSML-Lite.hpp"
#include "metacore/shared/events.hpp"
#include "metacore/shared/ui.hpp"
#include "qounters++/shared/api.hpp"
#include "qounters++/shared/events.hpp"
#include "qounters++/shared/options.hpp"
#include "qounters++/shared/sources.hpp"
#include "rapidjson-macros/shared/macros.hpp"
#include "xc/qounters/bridge_api.h"

namespace {

/// Name of the text source, as stored in the user's presets. Never rename it: presets
/// that use the old name would show "Missing text source!".
const std::string kSourceName = "XC Live Ranking";
/// Section and title of the template in the Qounters++ "add counter" list.
const std::string kTemplateSection = "XC";
const std::string kTemplateTitle = "XC Live Ranking";
/// Owner and per-mod id of the MetaCore event that refreshes the source.
const std::string kEventOwner = "xc-core";
constexpr int kRankingChangedModEvent = 0;
/// Font size of the template's text, in Qounters++ HUD units. Just below the
/// labels of the built-in counters (11 to 15): at 7 the rows were too small to
/// read next to them on a Quest 3.
constexpr float kTemplateFontSize = 10.0f;
/// Gap between the template's Cancel and Create buttons, as in the built-in templates.
constexpr float kTemplateButtonSpacing = 3.0f;
/// First guess for the size of the ranking text; longer texts are read a second time.
constexpr std::size_t kTextBufferBytes = 1024;

const XcQountersHostApi* gHost = nullptr;
int gRankingChangedEvent = -1;

/// The source has no options; Qounters++ still stores an options object per counter.
DECLARE_JSON_STRUCT(LiveRankingOptions){};

void logLine(XcQountersLogLevel level, const std::string& message) noexcept {
    if (gHost && gHost->log) gHost->log(level, message.c_str());
}

/// Reads a text through one of the "copy into buffer, return full length" functions.
template <typename Copy>
std::string readText(Copy&& copy) {
    std::string text(kTextBufferBytes, '\0');
    std::size_t length = copy(text.data(), text.size());
    if (length >= text.size()) {
        text.assign(length + 1, '\0');
        length = copy(text.data(), text.size());
    }
    text.resize(length < text.size() ? length : text.size() - 1);
    return text;
}

/// Text source: called by Qounters++ when a counter with it is created and after every
/// ranking change (kRankingChangedModEvent).
std::string liveRankingText(UnparsedJSON /*options*/) {
    try {
        if (!gHost) return {};
        const bool preview = Qounters::API::InSettings();
        return readText([preview](char* buffer, std::size_t capacity) {
            return gHost->copyLiveRankingText(buffer, capacity, preview);
        });
    } catch (...) {
        // A broken ranking must not take the rest of the HUD down with it.
        return {};
    }
}

/// Options UI of the source in the Qounters++ editor: there is nothing to configure.
void liveRankingSourceUi(UnityEngine::GameObject* parent, UnparsedJSON /*options*/) {
    BSML::Lite::CreateText(parent, "Live ranking of the XC multiplayer round. Empty outside of a round.",
                           TMPro::FontStyles::Normal);
}

/// The ranking is wider than a side panel of the HUD, so it grows away from the track:
/// right-aligned on the left panel, left-aligned on the right one, centred elsewhere.
Qounters::Options::Text::Aligns templateAlignment(int anchor) {
    switch (static_cast<Qounters::Options::Group::Anchors>(anchor)) {
        case Qounters::Options::Group::Anchors::Left:
            return Qounters::Options::Text::Aligns::Right;
        case Qounters::Options::Group::Anchors::Right:
            return Qounters::Options::Text::Aligns::Left;
        default:
            return Qounters::Options::Text::Aligns::Center;
    }
}

Qounters::Options::Group makeLiveRankingGroup(int anchor) {
    Qounters::Options::Text text;
    text.Align = static_cast<int>(templateAlignment(anchor));
    text.Size = kTemplateFontSize;
    text.TextSource = kSourceName;
    text.SourceOptions = LiveRankingOptions{};

    Qounters::Options::Group group;
    group.Anchor = anchor;
    group.Position = UnityEngine::Vector2(0.0f, 0.0f);
    auto& component = group.Components.emplace_back();
    component.Type = static_cast<int>(Qounters::Options::Component::Types::Text);
    component.Options = text;
    return group;
}

/// Template UI, shown in the modal of the Qounters++ "add counter" list.
void liveRankingTemplateUi(UnityEngine::GameObject* parent) {
    static int anchor = static_cast<int>(Qounters::Options::Group::Anchors::Left);

    BSML::Lite::AddHoverHint(
        MetaCore::UI::CreateDropdownEnum(parent, "Starting Anchor", anchor, Qounters::Options::AnchorStrings,
                                         [](int value) { anchor = value; }),
        "Select the anchor to create this counter group on");

    auto buttons = BSML::Lite::CreateHorizontalLayoutGroup(parent);
    buttons->set_spacing(kTemplateButtonSpacing);
    BSML::Lite::AddHoverHint(BSML::Lite::CreateUIButton(buttons, "Cancel", Qounters::API::CloseTemplateModal),
                             "Close the menu without creating anything");
    BSML::Lite::AddHoverHint(BSML::Lite::CreateUIButton(buttons, "Create", "ActionButton",
                                                        []() {
                                                            Qounters::API::AddGroup(makeLiveRankingGroup(anchor));
                                                            Qounters::API::CloseTemplateModal();
                                                        }),
                             "Create the live ranking counter and add it to the preset");
}

void liveRankingChanged() {
    try {
        if (gRankingChangedEvent >= 0) MetaCore::Events::Broadcast(gRankingChangedEvent);
    } catch (const std::exception& e) {
        logLine(XcQountersLogLevel_Warn, std::string("Qounters++ refresh failed: ") + e.what());
    } catch (...) {
        logLine(XcQountersLogLevel_Warn, "Qounters++ refresh failed");
    }
}

std::size_t copyTemplateGroupJson(char* buffer, std::size_t capacity, int32_t anchor) {
    std::string json;
    try {
        json = WriteToString(makeLiveRankingGroup(anchor));
    } catch (...) {
        json.clear();
    }
    if (buffer && capacity > 0) {
        const std::size_t copied = json.size() < capacity ? json.size() : capacity - 1;
        std::memcpy(buffer, json.data(), copied);
        buffer[copied] = '\0';
    }
    return json.size();
}

}  // namespace

extern "C" __attribute__((visibility("default"))) bool xc_qounters_attach(const XcQountersHostApi* host,
                                                                          XcQountersBridgeApi* bridge) {
    if (!host || !bridge || gHost) return false;
    if (host->abiVersion != XC_QOUNTERS_BRIDGE_ABI_VERSION || !host->copyLiveRankingText) return false;
    try {
        const int event = MetaCore::Events::RegisterEvent(kEventOwner, kRankingChangedModEvent);
        if (event < 0) return false;

        gHost = host;
        gRankingChangedEvent = event;
        Qounters::Sources::RegisterText(kSourceName, liveRankingText, liveRankingSourceUi);
        Qounters::Events::RegisterToEvent(Qounters::Types::Sources::Text, kSourceName, event);
        Qounters::API::RegisterTemplate(kTemplateSection, kTemplateTitle, liveRankingTemplateUi);

        bridge->abiVersion = XC_QOUNTERS_BRIDGE_ABI_VERSION;
        bridge->liveRankingChanged = liveRankingChanged;
        bridge->copyTemplateGroupJson = copyTemplateGroupJson;
        return true;
    } catch (...) {
        return false;
    }
}
