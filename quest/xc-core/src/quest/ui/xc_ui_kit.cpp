#include "quest/ui/xc_ui_kit.hpp"

#include <algorithm>
#include <array>
#include <chrono>
#include <cmath>
#include <list>
#include <mutex>
#include <optional>
#include <unordered_map>

#include "GlobalNamespace/BasicLevelParamsPanel.hpp"
#include "GlobalNamespace/BasicUIAudioManager.hpp"
#include "GlobalNamespace/GameplayModifierInfoListItem.hpp"
#include "GlobalNamespace/GameplayModifierParamsSO.hpp"
#include "GlobalNamespace/GameplayModifiersPanelController.hpp"
#include "GlobalNamespace/GameplayModifierToggle.hpp"
#include "GlobalNamespace/IVRPlatformHelper.hpp"
#include "GlobalNamespace/LevelParamsPanel.hpp"
#ifndef XC_BS_1_45_3
#include "GlobalNamespace/OculusVRHelper.hpp"
#endif
#include "GlobalNamespace/Signal.hpp"
#include "GlobalNamespace/SignalOnUIButtonClick.hpp"
#include "GlobalNamespace/UnityXRHelper.hpp"
#include "HMUI/HoverHint.hpp"
#include "HMUI/HoverHintController.hpp"
#include "HMUI/NoTransitionsButton.hpp"
#include "HMUI/ScrollView.hpp"
#include "System/Action_1.hpp"
#include "TMPro/FontStyles.hpp"
#include "TMPro/TMP_FontAsset.hpp"
#include "TMPro/TextOverflowModes.hpp"
#include "UnityEngine/AudioClip.hpp"
#include "UnityEngine/AudioSource.hpp"
#include "UnityEngine/Color32.hpp"
#include "UnityEngine/EventSystems/BaseEventData.hpp"
#include "UnityEngine/EventSystems/EventTrigger.hpp"
#include "UnityEngine/EventSystems/EventTriggerType.hpp"
#include "UnityEngine/Events/UnityAction.hpp"
#include "UnityEngine/Events/UnityAction_1.hpp"
#include "UnityEngine/FilterMode.hpp"
#include "UnityEngine/Material.hpp"
#include "UnityEngine/Object.hpp"
#include "UnityEngine/Rect.hpp"
#include "UnityEngine/RectOffset.hpp"
#include "UnityEngine/Resources.hpp"
#include "UnityEngine/Shader.hpp"
#include "UnityEngine/SpriteMeshType.hpp"
#include "UnityEngine/Texture2D.hpp"
#include "UnityEngine/TextureFormat.hpp"
#include "UnityEngine/TextureWrapMode.hpp"
#include "UnityEngine/Time.hpp"
#include "UnityEngine/UI/ContentSizeFitter.hpp"
#include "UnityEngine/UI/Image.hpp"
#include "UnityEngine/UI/LayoutRebuilder.hpp"
#include "UnityEngine/UI/RectMask2D.hpp"
#include "UnityEngine/Vector2.hpp"
#include "UnityEngine/Vector3.hpp"
#include "UnityEngine/Vector4.hpp"
#include "bsml/shared/BSML-Lite.hpp"
#include "bsml/shared/Helpers/getters.hpp"
#include "custom-types/shared/delegate.hpp"

#include "quest/ui/bsml_helpers.hpp"
#include "xc/core/runtime.hpp"

namespace xc::quest::ui {

// ============================================================================
// 1. Theme & Palette Implementation
// ============================================================================

UnityEngine::Color hexColor(uint32_t rgba) noexcept {
    float r = static_cast<float>((rgba >> 24) & 0xFFu) / 255.0f;
    float g = static_cast<float>((rgba >> 16) & 0xFFu) / 255.0f;
    float b = static_cast<float>((rgba >> 8) & 0xFFu) / 255.0f;
    float a = static_cast<float>(rgba & 0xFFu) / 255.0f;
    return UnityEngine::Color(r, g, b, a);
}

UnityEngine::Color withAlpha(UnityEngine::Color c, float alpha) noexcept {
    return UnityEngine::Color(c.r, c.g, c.b, alpha);
}

float fontSizeFor(XcTextStyle style) noexcept {
    switch (style) {
        case XcTextStyle::Hero: return 5.6f;
        case XcTextStyle::Title: return 4.7f;
        case XcTextStyle::Subtitle: return 4.1f;
        case XcTextStyle::Label: return 3.7f;
        case XcTextStyle::Body: return 3.45f;
        case XcTextStyle::Caption: return 3.05f;
        default: return 3.45f;
    }
}

namespace {

XcPalette buildSolidTheme(const char* id, const char* name, uint32_t accentHex, uint32_t accentBrightHex) {
    XcPalette p;
    p.id = id;
    p.name = name;
    p.canvas = hexColor(0x0B0D1258u);
    p.surface = hexColor(0x10141E6Bu);
    p.surfaceElevated = hexColor(0x161B26FFu);
    p.controlBg = hexColor(0x1E2434C8u);
    p.controlHover = hexColor(0x2C3346E8u);
    p.controlPressed = hexColor(0x171B26E8u);
    p.border = hexColor(0xFFFFFF28u);
    p.borderHighlight = hexColor(0xFFFFFF58u);
    p.accentPrimary = hexColor(accentHex);
    p.accentSecondary = hexColor(accentBrightHex);
    p.textPrimary = hexColor(0xF5F7FAFFu);
    p.textSecondary = hexColor(0xB8C0CEFFu);
    p.textMuted = hexColor(0x8892A6FFu);
    p.success = hexColor(0x28C77BFFu);
    p.warning = hexColor(0xEAB338FFu);
    p.danger = hexColor(0xE54858FFu);
    p.info = hexColor(0x38BDF8FFu);
    p.overlayDim = hexColor(0x05070BE8u);
    return p;
}

struct ThemeBinding {
    SafePtrUnity<UnityEngine::GameObject> owner;
    std::function<void(const XcPalette&)> fn;
};

int gCurrentThemeIdx = 0;
std::vector<std::shared_ptr<ThemeBinding>> gThemeBindings;

void pruneThemeBindings() {
    gThemeBindings.erase(
        std::remove_if(gThemeBindings.begin(), gThemeBindings.end(),
                       [](const std::shared_ptr<ThemeBinding>& b) {
                           return !b || !b->owner.isAlive() || !b->fn;
                       }),
        gThemeBindings.end());
}

std::string lowerAscii(std::string_view s) {
    std::string out;
    out.reserve(s.size());
    for (unsigned char c : s) out.push_back(static_cast<char>(std::tolower(c)));
    return out;
}

}  // namespace

namespace XcTheme {

const std::vector<XcPalette>& presets() noexcept {
    static const std::vector<XcPalette> kPresets = {
        buildSolidTheme("bs-blue", "Beat Saber Blue", 0x0099F5FFu, 0x38C0FFFFu),
        buildSolidTheme("steel-cyan", "Steel Cyan", 0x00B4CCFFu, 0x3AD8EBFFu),
        buildSolidTheme("saber-red", "Saber Red", 0xE0384EFFu, 0xFF6678FFu),
        buildSolidTheme("emerald", "Emerald", 0x1FB878FFu, 0x4AD99BFFu),
        buildSolidTheme("graphite", "Graphite", 0x6E7B91FFu, 0xD8E0ECFFu),
    };
    return kPresets;
}

const XcPalette& find(const std::string& idOrName) noexcept {
    const auto& list = presets();
    std::string needle = lowerAscii(idOrName);
    for (const auto& p : list) {
        if (lowerAscii(p.id) == needle || lowerAscii(p.name) == needle) {
            return p;
        }
    }
    return list[0];
}

const XcPalette& current() noexcept {
    const auto& list = presets();
    if (gCurrentThemeIdx < 0 || gCurrentThemeIdx >= static_cast<int>(list.size())) {
        gCurrentThemeIdx = 0;
    }
    return list[static_cast<size_t>(gCurrentThemeIdx)];
}

void setTheme(const std::string& idOrName) noexcept {
    const auto& list = presets();
    std::string needle = lowerAscii(idOrName);
    int newIdx = 0;
    for (int i = 0; i < static_cast<int>(list.size()); ++i) {
        if (lowerAscii(list[i].id) == needle || lowerAscii(list[i].name) == needle) {
            newIdx = i;
            break;
        }
    }
    if (newIdx == gCurrentThemeIdx) return;
    gCurrentThemeIdx = newIdx;
    pruneThemeBindings();
    const auto& pal = list[static_cast<size_t>(gCurrentThemeIdx)];
    auto copy = gThemeBindings;
    for (auto& b : copy) {
        if (!b || !b->owner.isAlive() || !b->fn) continue;
        try {
            b->fn(pal);
        } catch (...) {
        }
    }
}

void bind(UnityEngine::GameObject* owner, std::function<void(const XcPalette&)> fn) noexcept {
    if (!owner || !fn) return;
    try {
        fn(current());
    } catch (...) {
    }
    if (gThemeBindings.size() > 256) {
        pruneThemeBindings();
    }
    auto b = std::make_shared<ThemeBinding>();
    b->owner = owner;
    b->fn = std::move(fn);
    gThemeBindings.push_back(std::move(b));
}

void clearBindings() noexcept {
    gThemeBindings.clear();
}

}  // namespace XcTheme

// ============================================================================
// 2. Procedural SDF Assets & Native Game Icons
// ============================================================================

namespace {

SafePtrUnity<UnityEngine::Material> gNoGlowMat;
SafePtrUnity<HMUI::HoverHintController> gHoverHintController;
SafePtrUnity<UnityEngine::Sprite> gWhiteSquare;
SafePtrUnity<UnityEngine::Sprite> gCircleSprite;
std::unordered_map<uint8_t, SafePtrUnity<UnityEngine::Sprite>> gFilledRects;
std::unordered_map<uint8_t, SafePtrUnity<UnityEngine::Sprite>> gOutlineRects;
std::unordered_map<uint8_t, SafePtrUnity<UnityEngine::Sprite>> gIconSprites;
std::unordered_map<uint8_t, SafePtrUnity<UnityEngine::Sprite>> gNativeIconSprites;
bool gNativeModifiersScanned = false;
bool gNativeStatsScanned = false;

inline float clamp01(float v) noexcept { return v < 0.0f ? 0.0f : (v > 1.0f ? 1.0f : v); }

inline float sdfRoundedBox(float px, float py, float bx, float by, float r) noexcept {
    float qx = std::fabs(px) - bx + r;
    float qy = std::fabs(py) - by + r;
    float mx = std::max(qx, 0.0f);
    float my = std::max(qy, 0.0f);
    return std::sqrt(mx * mx + my * my) + std::min(std::max(qx, qy), 0.0f) - r;
}

inline float sdfSegment(float px, float py, float ax, float ay, float bx, float by) noexcept {
    float pax = px - ax, pay = py - ay;
    float bax = bx - ax, bay = by - ay;
    float denom = bax * bax + bay * bay;
    float h = denom > 1e-6f ? clamp01((pax * bax + pay * bay) / denom) : 0.0f;
    float dx = pax - bax * h;
    float dy = pay - bay * h;
    return std::sqrt(dx * dx + dy * dy);
}

inline float sdfCircle(float px, float py, float cx, float cy, float r) noexcept {
    float dx = px - cx, dy = py - cy;
    return std::sqrt(dx * dx + dy * dy) - r;
}

UnityEngine::Sprite* buildSpriteFromAlpha(int size,
                                          const std::vector<uint8_t>& alphaBuf,
                                          float ppu,
                                          UnityEngine::Vector4 border) noexcept {
    try {
        auto* tex = UnityEngine::Texture2D::New_ctor(size, size, UnityEngine::TextureFormat::RGBA32, false);
        if (!tex) return nullptr;
        tex->set_wrapMode(UnityEngine::TextureWrapMode::Clamp);
        tex->set_filterMode(UnityEngine::FilterMode::Bilinear);

        ArrayW<UnityEngine::Color32> pixels(size * size);
        for (int i = 0; i < size * size; ++i) {
            UnityEngine::Color32 c{};
            c.r = 255;
            c.g = 255;
            c.b = 255;
            c.a = alphaBuf[static_cast<size_t>(i)];
            pixels[i] = c;
        }
        tex->SetPixels32(pixels);
        tex->Apply(false, false);

        auto sp = UnityEngine::Sprite::Create(
            tex,
            UnityEngine::Rect(0.0f, 0.0f, static_cast<float>(size), static_cast<float>(size)),
            UnityEngine::Vector2(0.5f, 0.5f),
            ppu,
            0u,
            UnityEngine::SpriteMeshType::FullRect,
            border);
        return sp ? sp.ptr() : nullptr;
    } catch (...) {
        return nullptr;
    }
}

UnityEngine::Sprite* buildRoundedRectSprite(XcRadius radius, bool outlineOnly) noexcept {
    constexpr int kSize = 64;
    float r = 15.0f;
    float borderPx = 20.0f;
    switch (radius) {
        case XcRadius::Sm: r = 9.0f; borderPx = 14.0f; break;
        case XcRadius::Md: r = 15.0f; borderPx = 20.0f; break;
        case XcRadius::Lg: r = 22.0f; borderPx = 26.0f; break;
        case XcRadius::Pill: r = 30.0f; borderPx = 30.0f; break;
    }
    float half = static_cast<float>(kSize) * 0.5f - 1.2f;
    float stroke = 2.8f;
    std::vector<uint8_t> alphas(kSize * kSize, 0);
    for (int y = 0; y < kSize; ++y) {
        for (int x = 0; x < kSize; ++x) {
            float px = static_cast<float>(x) + 0.5f - static_cast<float>(kSize) * 0.5f;
            float py = static_cast<float>(y) + 0.5f - static_cast<float>(kSize) * 0.5f;
            float d = sdfRoundedBox(px, py, half, half, r);
            float a = 0.0f;
            if (outlineOnly) {
                float inner = d + stroke;
                float band = std::max(d, -inner);
                a = 1.0f - clamp01((band + 0.9f) / 1.8f);
            } else {
                a = 1.0f - clamp01((d + 0.9f) / 1.8f);
            }
            alphas[static_cast<size_t>(y * kSize + x)] = static_cast<uint8_t>(std::lround(a * 255.0f));
        }
    }
    // 100 PPU matches PC XcUiAssets.CreateNineSliceRoundedBox & Beat Saber's HMUI Canvas referencePixelsPerUnit!
    return buildSpriteFromAlpha(kSize, alphas, 100.0f, UnityEngine::Vector4(borderPx, borderPx, borderPx, borderPx));
}

float evalIconSdf(XcIconId id, float x, float y) noexcept {
    // Coordinates in [-1, 1], +y is UP. 1:1 port of PC XC.UI.Assets.XcUiAssets.SampleIconAlpha.
    float d = 1.0f;
    auto seg = [&](float ax, float ay, float bx, float by, float r) noexcept {
        return sdfSegment(x, y, ax, ay, bx, by) - r;
    };
    auto rbox = [&](float px, float py, float bx, float by, float r) noexcept {
        return sdfRoundedBox(px, py, bx, by, r);
    };
    auto circ = [&](float cx, float cy, float r) noexcept {
        return sdfCircle(x, y, cx, cy, r);
    };

    switch (id) {
        case XcIconId::Check:
            d = std::min(seg(-0.58f, -0.02f, -0.16f, -0.44f, 0.13f),
                         seg(-0.16f, -0.44f, 0.62f, 0.44f, 0.13f));
            break;
        case XcIconId::Close:
            d = std::min(seg(-0.50f, -0.50f, 0.50f, 0.50f, 0.12f),
                         seg(-0.50f, 0.50f, 0.50f, -0.50f, 0.12f));
            break;
        case XcIconId::ChevronLeft:
            d = std::min(seg(0.25f, 0.55f, -0.32f, 0.0f, 0.12f),
                         seg(-0.32f, 0.0f, 0.25f, -0.55f, 0.12f));
            break;
        case XcIconId::ChevronRight:
            d = std::min(seg(-0.25f, 0.55f, 0.32f, 0.0f, 0.12f),
                         seg(0.32f, 0.0f, -0.25f, -0.55f, 0.12f));
            break;
        case XcIconId::ChevronUp:
            d = std::min(seg(-0.52f, -0.20f, 0.0f, 0.34f, 0.12f),
                         seg(0.0f, 0.34f, 0.52f, -0.20f, 0.12f));
            break;
        case XcIconId::ChevronDown:
            d = std::min(seg(-0.52f, 0.20f, 0.0f, -0.34f, 0.12f),
                         seg(0.0f, -0.34f, 0.52f, 0.20f, 0.12f));
            break;
        case XcIconId::Plus:
            d = std::min(seg(-0.52f, 0.0f, 0.52f, 0.0f, 0.12f),
                         seg(0.0f, -0.52f, 0.0f, 0.52f, 0.12f));
            break;
        case XcIconId::Minus:
            d = seg(-0.52f, 0.0f, 0.52f, 0.0f, 0.12f);
            break;
        case XcIconId::Gear: {
            float r = std::sqrt(x * x + y * y);
            float a = std::atan2(y, x);
            float teeth = 0.62f + 0.15f * std::cos(a * 8.0f);
            float outer = r - teeth;
            float hole = 0.26f - r;
            d = std::max(outer, hole);
            break;
        }
        case XcIconId::Play: {
            float e1 = -x - 0.38f;
            float e2 = (y - 0.52f * (0.55f - x)) / 1.13f;
            float e3 = (-y - 0.52f * (0.55f - x)) / 1.13f;
            d = std::max(e1, std::max(e2, e3)) - 0.06f;
            break;
        }
        case XcIconId::Search: {
            float ring = std::fabs(std::sqrt((x + 0.14f) * (x + 0.14f) + (y - 0.14f) * (y - 0.14f)) - 0.38f) - 0.10f;
            float handle = seg(0.16f, -0.16f, 0.62f, -0.62f, 0.11f);
            d = std::min(ring, handle);
            break;
        }
        case XcIconId::Lock: {
            float body = rbox(x, y + 0.24f, 0.46f, 0.36f, 0.10f);
            float shackle = std::fabs(std::sqrt(x * x + (y - 0.22f) * (y - 0.22f)) - 0.28f) - 0.09f;
            shackle = std::max(shackle, -(y - 0.12f));
            d = std::min(body, shackle);
            break;
        }
        case XcIconId::Unlock: {
            float body = rbox(x, y + 0.20f, 0.48f, 0.36f, 0.10f);
            float shackleOuter = std::sqrt((x - 0.18f) * (x - 0.18f) + (y - 0.22f) * (y - 0.22f)) - 0.34f;
            float shackleInner = std::sqrt((x - 0.18f) * (x - 0.18f) + (y - 0.22f) * (y - 0.22f)) - 0.18f;
            float shackle = std::max(std::max(shackleOuter, -shackleInner), -(y - 0.12f));
            d = std::min(body, shackle);
            break;
        }
        case XcIconId::Crown: {
            float baseBar = rbox(x, y + 0.38f, 0.60f, 0.16f, 0.06f);
            float left = seg(-0.56f, -0.28f, -0.62f, 0.36f, 0.10f);
            float right = seg(0.56f, -0.28f, 0.62f, 0.36f, 0.10f);
            float midL = seg(-0.62f, 0.36f, -0.22f, -0.02f, 0.10f);
            float midR = seg(0.62f, 0.36f, 0.22f, -0.02f, 0.10f);
            float peakL = seg(-0.22f, -0.02f, 0.0f, 0.48f, 0.10f);
            float peakR = seg(0.22f, -0.02f, 0.0f, 0.48f, 0.10f);
            d = std::min(baseBar, std::min(std::min(left, right), std::min(std::min(midL, midR), std::min(peakL, peakR))));
            break;
        }
        case XcIconId::User: {
            float head = circ(0.0f, 0.36f, 0.26f);
            float shoulders = rbox(x, y + 0.38f, 0.54f, 0.30f, 0.26f);
            d = std::min(head, shoulders);
            break;
        }
        case XcIconId::Users: {
            float h1 = circ(-0.24f, 0.34f, 0.23f);
            float s1 = rbox(x + 0.24f, y + 0.40f, 0.40f, 0.24f, 0.20f);
            float h2 = circ(0.32f, 0.30f, 0.19f);
            float s2 = rbox(x - 0.32f, y + 0.42f, 0.32f, 0.20f, 0.16f);
            d = std::min(std::min(h1, s1), std::min(h2, s2));
            break;
        }
        case XcIconId::Mic:
        case XcIconId::MicOff: {
            float capsule = rbox(x, y - 0.18f, 0.22f, 0.40f, 0.20f);
            float cup = std::fabs(std::sqrt(x * x + (y - 0.02f) * (y - 0.02f)) - 0.38f) - 0.07f;
            cup = std::max(cup, y - 0.06f);
            float stem = seg(0.0f, -0.38f, 0.0f, -0.66f, 0.07f);
            float foot = seg(-0.26f, -0.66f, 0.26f, -0.66f, 0.07f);
            d = std::min(std::min(capsule, cup), std::min(stem, foot));
            if (id == XcIconId::MicOff) {
                d = std::min(d, seg(-0.62f, -0.58f, 0.62f, 0.58f, 0.09f));
            }
            break;
        }
        case XcIconId::Info: {
            float ring = std::fabs(std::sqrt(x * x + y * y) - 0.68f) - 0.09f;
            float dot = circ(0.0f, 0.30f, 0.10f);
            float bar = seg(0.0f, 0.06f, 0.0f, -0.36f, 0.09f);
            d = std::min(ring, std::min(dot, bar));
            break;
        }
        case XcIconId::Warning: {
            float e1 = -y - 0.56f;
            float e2 = (x * 0.87f + y * 0.5f) - 0.35f;
            float e3 = (-x * 0.87f + y * 0.5f) - 0.35f;
            float tri = std::max(e1, std::max(e2, e3)) - 0.08f;
            float excl = std::min(seg(0.0f, 0.24f, 0.0f, -0.10f, 0.08f), circ(0.0f, -0.32f, 0.08f));
            d = std::max(tri, -excl);
            break;
        }
        case XcIconId::Gamepad: {
            float bridge = rbox(x, y - 0.08f, 0.50f, 0.28f, 0.16f);
            float leftG = seg(-0.44f, 0.06f, -0.60f, -0.44f, 0.21f);
            float rightG = seg(0.44f, 0.06f, 0.60f, -0.44f, 0.21f);
            float body = std::min(bridge, std::min(leftG, rightG));
            float dpad = std::min(rbox(x + 0.34f, y - 0.08f, 0.14f, 0.045f, 0.02f),
                                  rbox(x + 0.34f, y - 0.08f, 0.045f, 0.14f, 0.02f));
            float btns = std::min(circ(0.34f, 0.18f, 0.06f), circ(0.34f, -0.02f, 0.06f));
            d = std::max(body, -std::min(dpad, btns));
            break;
        }
        case XcIconId::Palette: {
            float disc = circ(0.0f, 0.0f, 0.68f);
            float bite = circ(0.38f, -0.34f, 0.30f);
            float body = std::max(disc, -bite);
            float dots = std::min(
                std::min(circ(-0.26f, 0.22f, 0.10f), circ(0.08f, 0.34f, 0.10f)),
                std::min(circ(-0.30f, -0.14f, 0.10f), circ(0.30f, 0.14f, 0.10f)));
            d = std::max(body, -dots);
            break;
        }
        case XcIconId::Keyboard: {
            float frame = std::fabs(rbox(x, y, 0.72f, 0.44f, 0.10f)) - 0.07f;
            float space = rbox(x, y + 0.22f, 0.36f, 0.06f, 0.02f);
            float row = std::min(
                rbox(x + 0.36f, y - 0.14f, 0.10f, 0.08f, 0.02f),
                std::min(rbox(x, y - 0.14f, 0.10f, 0.08f, 0.02f),
                         rbox(x - 0.36f, y - 0.14f, 0.10f, 0.08f, 0.02f)));
            d = std::min(frame, std::min(space, row));
            break;
        }
        case XcIconId::Trash: {
            float lid = seg(-0.52f, 0.44f, 0.52f, 0.44f, 0.08f);
            float knob = seg(-0.18f, 0.60f, 0.18f, 0.60f, 0.07f);
            float bin = std::fabs(rbox(x, y + 0.12f, 0.38f, 0.44f, 0.06f)) - 0.07f;
            d = std::min(bin, std::min(lid, knob));
            break;
        }
        case XcIconId::Copy: {
            float front = std::fabs(rbox(x - 0.12f, y + 0.12f, 0.38f, 0.44f, 0.08f)) - 0.07f;
            float back = std::fabs(rbox(x + 0.16f, y - 0.16f, 0.38f, 0.44f, 0.08f)) - 0.07f;
            d = std::min(front, back);
            break;
        }
        case XcIconId::Sliders: {
            float l1 = seg(-0.58f, 0.42f, 0.58f, 0.42f, 0.06f);
            float l2 = seg(-0.58f, 0.0f, 0.58f, 0.0f, 0.06f);
            float l3 = seg(-0.58f, -0.42f, 0.58f, -0.42f, 0.06f);
            float k1 = circ(-0.22f, 0.42f, 0.15f);
            float k2 = circ(0.26f, 0.0f, 0.15f);
            float k3 = circ(-0.04f, -0.42f, 0.15f);
            d = std::min(std::min(l1, std::min(l2, l3)), std::min(k1, std::min(k2, k3)));
            break;
        }
        case XcIconId::Shield: {
            float top = rbox(x, y - 0.16f, 0.52f, 0.42f, 0.12f);
            float tip = circ(0.0f, -0.14f, 0.52f);
            d = std::min(top, tip);
            break;
        }
        case XcIconId::Meta: {
            constexpr int kSegments = 28;
            constexpr float kTwoPi = 6.28318530718f;
            float minD = 1.0f;
            float prevX = 0.0f;
            float prevY = 0.0f;
            for (int i = 0; i <= kSegments; ++i) {
                float t = (static_cast<float>(i) / static_cast<float>(kSegments)) * kTwoPi;
                float st = std::sin(t);
                float ct = std::cos(t);
                float cx = 0.74f * st;
                float cy = 0.52f * st * ct - 0.10f * st * st + 0.04f;
                if (i > 0) {
                    minD = std::min(minD, seg(prevX, prevY, cx, cy, 0.115f));
                }
                prevX = cx;
                prevY = cy;
            }
            d = minD;
            break;
        }
        case XcIconId::Steam: {
            float outerR = std::sqrt(x * x + y * y);
            float outerRing = std::fabs(outerR - 0.68f) - 0.095f;
            float entryNotch = seg(-0.78f, -0.02f, -0.46f, -0.16f, 0.13f);
            outerRing = std::max(outerRing, -entryNotch);

            float dUpper = std::sqrt((x - 0.22f) * (x - 0.22f) + (y - 0.18f) * (y - 0.18f));
            float upperWheel = std::max(dUpper - 0.25f, -(dUpper - 0.11f));

            float dLower = std::sqrt((x + 0.14f) * (x + 0.14f) + (y + 0.28f) * (y + 0.28f));
            float lowerJoint = std::max(dLower - 0.19f, -(dLower - 0.085f));

            float crank = seg(0.06f, 0.06f, -0.08f, -0.18f, 0.115f);
            float rod = seg(-0.72f, -0.02f, -0.22f, -0.25f, 0.09f);

            float mech = std::min(std::min(upperWheel, lowerJoint), std::min(crank, rod));
            mech = std::max(mech, -(dUpper - 0.105f));
            mech = std::max(mech, -(dLower - 0.08f));
            d = std::min(outerRing, mech);
            break;
        }
        case XcIconId::Eye: {
            float upperArc = std::sqrt(x * x + (y + 0.52f) * (y + 0.52f)) - 0.90f;
            float lowerArc = std::sqrt(x * x + (y - 0.52f) * (y - 0.52f)) - 0.90f;
            float almond = std::max(upperArc, lowerArc);
            float outline = std::fabs(almond) - 0.085f;
            float pupil = std::sqrt(x * x + y * y) - 0.21f;
            d = std::min(outline, pupil);
            break;
        }
        case XcIconId::Download: {
            float shaft = seg(0.0f, 0.56f, 0.0f, -0.14f, 0.10f);
            float leftWing = seg(-0.34f, 0.14f, 0.0f, -0.20f, 0.10f);
            float rightWing = seg(0.34f, 0.14f, 0.0f, -0.20f, 0.10f);
            float tray = std::min(
                seg(-0.56f, -0.52f, 0.56f, -0.52f, 0.09f),
                std::min(seg(-0.56f, -0.26f, -0.56f, -0.52f, 0.09f),
                         seg(0.56f, -0.26f, 0.56f, -0.52f, 0.09f)));
            d = std::min(std::min(shaft, tray), std::min(leftWing, rightWing));
            break;
        }
        case XcIconId::Refresh: {
            float ring = std::fabs(std::sqrt(x * x + y * y) - 0.56f) - 0.10f;
            if (x > 0.35f && y > 0.35f) ring = 1.0f;
            float head1 = seg(0.28f, 0.66f, 0.56f, 0.34f, 0.09f);
            float head2 = seg(0.56f, 0.34f, 0.22f, 0.28f, 0.09f);
            d = std::min(ring, std::min(head1, head2));
            break;
        }
        case XcIconId::ModNoFail: {
            float top = rbox(x, y - 0.14f, 0.54f, 0.44f, 0.12f);
            float tip = circ(0.0f, -0.14f, 0.54f);
            float shield = std::min(top, tip);
            float outline = std::fabs(shield) - 0.095f;
            float core = seg(-0.20f, -0.02f, 0.22f, 0.18f, 0.075f);
            float core2 = seg(-0.20f, -0.02f, -0.04f, -0.22f, 0.075f);
            d = std::min(outline, std::min(core, core2));
            break;
        }
        case XcIconId::ModFasterSong:
        case XcIconId::ModSuperFastSong: {
            float c1 = std::min(seg(-0.52f, 0.44f, -0.08f, 0.0f, 0.105f),
                                seg(-0.08f, 0.0f, -0.52f, -0.44f, 0.105f));
            float c2 = std::min(seg(0.04f, 0.44f, 0.48f, 0.0f, 0.105f),
                                seg(0.48f, 0.0f, 0.04f, -0.44f, 0.105f));
            d = std::min(c1, c2);
            break;
        }
        case XcIconId::ModSlowerSong: {
            float c1 = std::min(seg(0.52f, 0.44f, 0.08f, 0.0f, 0.105f),
                                seg(0.08f, 0.0f, 0.52f, -0.44f, 0.105f));
            float c2 = std::min(seg(-0.04f, 0.44f, -0.48f, 0.0f, 0.105f),
                                seg(-0.48f, 0.0f, -0.04f, -0.44f, 0.105f));
            d = std::min(c1, c2);
            break;
        }
        case XcIconId::ModDisappearingArrows: {
            float box = std::fabs(rbox(x, y, 0.58f, 0.58f, 0.14f)) - 0.085f;
            float arr = std::min(seg(-0.26f, -0.08f, 0.0f, 0.24f, 0.085f),
                                 seg(0.0f, 0.24f, 0.26f, -0.08f, 0.085f));
            d = std::min(box, arr);
            break;
        }
        case XcIconId::ModGhostNotes: {
            float head = circ(0.0f, 0.16f, 0.46f);
            float body = rbox(x, y + 0.16f, 0.46f, 0.34f, 0.08f);
            float ghost = std::min(head, body);
            float eyeL = circ(-0.17f, 0.16f, 0.10f);
            float eyeR = circ(0.17f, 0.16f, 0.10f);
            d = std::max(ghost, -std::min(eyeL, eyeR));
            break;
        }
        case XcIconId::ModNoBombs: {
            float bomb = circ(0.0f, -0.08f, 0.42f);
            float fuse = seg(0.12f, 0.34f, 0.34f, 0.54f, 0.07f);
            float slash = seg(-0.60f, -0.58f, 0.60f, 0.58f, 0.095f);
            d = std::min(std::min(bomb, fuse), slash);
            break;
        }
        case XcIconId::ModNoWalls: {
            float wall = std::fabs(rbox(x, y, 0.44f, 0.56f, 0.08f)) - 0.085f;
            float slash = seg(-0.60f, -0.58f, 0.60f, 0.58f, 0.095f);
            d = std::min(wall, slash);
            break;
        }
        case XcIconId::StatDuration: {
            float ring = std::fabs(std::sqrt(x * x + y * y) - 0.62f) - 0.09f;
            float hand1 = seg(0.0f, 0.0f, 0.0f, 0.38f, 0.08f);
            float hand2 = seg(0.0f, 0.0f, 0.28f, -0.14f, 0.08f);
            d = std::min(ring, std::min(hand1, hand2));
            break;
        }
        case XcIconId::StatBpm: {
            float e1 = -y - 0.56f;
            float e2 = (x * 0.90f + y * 0.44f) - 0.34f;
            float e3 = (-x * 0.90f + y * 0.44f) - 0.34f;
            float body = std::fabs(std::max(e1, std::max(e2, e3))) - 0.08f;
            float arm = seg(0.0f, -0.44f, 0.36f, 0.46f, 0.08f);
            d = std::min(body, arm);
            break;
        }
        case XcIconId::StatNps: {
            float b1 = seg(0.16f, 0.60f, -0.26f, 0.02f, 0.10f);
            float b2 = seg(-0.26f, 0.02f, 0.26f, -0.02f, 0.10f);
            float b3 = seg(0.26f, -0.02f, -0.16f, -0.60f, 0.10f);
            d = std::min(b1, std::min(b2, b3));
            break;
        }
        case XcIconId::StatNotes: {
            float cube = rbox(x, y, 0.56f, 0.56f, 0.14f);
            float cut = std::min(seg(-0.24f, 0.06f, 0.0f, -0.20f, 0.085f),
                                 seg(0.0f, -0.20f, 0.24f, 0.06f, 0.085f));
            d = std::max(cube, -cut);
            break;
        }
        case XcIconId::StatBombs: {
            float sphere = circ(0.0f, -0.10f, 0.44f);
            float fuse = seg(0.14f, 0.32f, 0.38f, 0.56f, 0.08f);
            d = std::min(sphere, fuse);
            break;
        }
        case XcIconId::StatObstacles: {
            d = std::fabs(rbox(x, y, 0.46f, 0.58f, 0.08f)) - 0.095f;
            break;
        }
        case XcIconId::StatNjs: {
            float line = seg(0.48f, -0.52f, 0.48f, 0.52f, 0.09f);
            float shaft = seg(-0.58f, 0.0f, 0.20f, 0.0f, 0.095f);
            float topW = seg(-0.06f, 0.34f, 0.24f, 0.0f, 0.095f);
            float botW = seg(-0.06f, -0.34f, 0.24f, 0.0f, 0.095f);
            d = std::min(std::min(line, shaft), std::min(topW, botW));
            break;
        }
        case XcIconId::Star: {
            constexpr float kPi = 3.14159265359f;
            constexpr float kSector = (kPi * 2.0f) / 5.0f;
            float angle = std::atan2(y, x);
            float rad = std::sqrt(x * x + y * y);
            float a = angle - kPi * 0.5f;
            float m = std::fmod(a, kSector);
            if (m < 0.0f) m += kSector;
            float local = std::fabs(m - kSector * 0.5f);
            float t = local / (kSector * 0.5f);
            float targetR = 0.31f + (0.72f - 0.31f) * t;
            d = rad - targetR;
            break;
        }
        default:
            d = std::min(std::min(seg(0.0f, 0.60f, 0.60f, 0.0f, 0.10f),
                                  seg(0.60f, 0.0f, 0.0f, -0.60f, 0.10f)),
                         std::min(seg(0.0f, -0.60f, -0.60f, 0.0f, 0.10f),
                                  seg(-0.60f, 0.0f, 0.0f, 0.60f, 0.10f)));
            break;
    }
    return d;
}

UnityEngine::Sprite* buildProceduralIcon(XcIconId id) noexcept {
    constexpr int kSize = 64;
    constexpr float kEdge = 0.045f;
    std::vector<uint8_t> alphas(kSize * kSize, 0);
    for (int y = 0; y < kSize; ++y) {
        float ny = ((static_cast<float>(y) + 0.5f) / static_cast<float>(kSize)) * 2.0f - 1.0f;
        for (int x = 0; x < kSize; ++x) {
            float nx = ((static_cast<float>(x) + 0.5f) / static_cast<float>(kSize)) * 2.0f - 1.0f;
            float d = evalIconSdf(id, nx, ny);
            float a = 1.0f - clamp01((d + kEdge) / (2.0f * kEdge));
            alphas[static_cast<size_t>(y * kSize + x)] = static_cast<uint8_t>(std::lround(a * 255.0f));
        }
    }
    return buildSpriteFromAlpha(kSize, alphas, 100.0f, UnityEngine::Vector4(0, 0, 0, 0));
}

bool isNativeModifierIcon(XcIconId id) noexcept {
    switch (id) {
        case XcIconId::ModNoFail:
        case XcIconId::ModFasterSong:
        case XcIconId::ModSlowerSong:
        case XcIconId::ModSuperFastSong:
        case XcIconId::ModDisappearingArrows:
        case XcIconId::ModGhostNotes:
        case XcIconId::ModNoBombs:
        case XcIconId::ModNoWalls:
        case XcIconId::ModStrictAngles:
        case XcIconId::ModSmallNotes:
        case XcIconId::ModProMode:
        case XcIconId::ModOneLife:
        case XcIconId::ModFourLives:
        case XcIconId::ModNoArrows:
        case XcIconId::ModZenMode:
            return true;
        default:
            return false;
    }
}

bool isNativeStatIcon(XcIconId id) noexcept {
    switch (id) {
        case XcIconId::StatDuration:
        case XcIconId::StatBpm:
        case XcIconId::StatNps:
        case XcIconId::StatNotes:
        case XcIconId::StatBombs:
        case XcIconId::StatObstacles:
            return true;
        default:
            return false;
    }
}

XcIconId mapModifierKey(const std::string& lower) noexcept {
    if (lower.find("no_fail") != std::string::npos || lower.find("nofail") != std::string::npos) return XcIconId::ModNoFail;
    if (lower.find("super_fast") != std::string::npos || lower.find("superfast") != std::string::npos) return XcIconId::ModSuperFastSong;
    if (lower.find("faster_song") != std::string::npos || lower.find("fastersong") != std::string::npos) return XcIconId::ModFasterSong;
    if (lower.find("slower_song") != std::string::npos || lower.find("slowersong") != std::string::npos) return XcIconId::ModSlowerSong;
    if (lower.find("disappearing") != std::string::npos || lower.find("da_modifier") != std::string::npos) return XcIconId::ModDisappearingArrows;
    if (lower.find("ghost_notes") != std::string::npos || lower.find("ghostnotes") != std::string::npos) return XcIconId::ModGhostNotes;
    if (lower.find("no_bombs") != std::string::npos || lower.find("nobombs") != std::string::npos) return XcIconId::ModNoBombs;
    if (lower.find("no_obstacles") != std::string::npos || lower.find("no_walls") != std::string::npos ||
        lower.find("noobstacles") != std::string::npos || lower.find("nowalls") != std::string::npos) return XcIconId::ModNoWalls;
    if (lower.find("strict_angles") != std::string::npos || lower.find("strictangles") != std::string::npos) return XcIconId::ModStrictAngles;
    if (lower.find("small_notes") != std::string::npos || lower.find("smallnotes") != std::string::npos ||
        lower.find("small_cubes") != std::string::npos) return XcIconId::ModSmallNotes;
    if (lower.find("pro_mode") != std::string::npos || lower.find("promode") != std::string::npos) return XcIconId::ModProMode;
    if (lower.find("insta_fail") != std::string::npos || lower.find("instafail") != std::string::npos ||
        lower.find("one_life") != std::string::npos || lower.find("1_life") != std::string::npos ||
        lower.find("1life") != std::string::npos) return XcIconId::ModOneLife;
    if (lower.find("battery_energy") != std::string::npos || lower.find("batteryenergy") != std::string::npos ||
        lower.find("four_lives") != std::string::npos || lower.find("4_lives") != std::string::npos ||
        lower.find("4lives") != std::string::npos) return XcIconId::ModFourLives;
    if (lower.find("no_arrows") != std::string::npos || lower.find("noarrows") != std::string::npos) return XcIconId::ModNoArrows;
    if (lower.find("zen_mode") != std::string::npos || lower.find("zenmode") != std::string::npos) return XcIconId::ModZenMode;
    return XcIconId::None;
}

void storeNativeIcon(XcIconId id, UnityEngine::Sprite* sp) noexcept {
    if (!sp || id == XcIconId::None) return;
    uint8_t key = static_cast<uint8_t>(id);
    if (!gNativeIconSprites[key].isAlive()) {
        gNativeIconSprites[key] = sp;
    }
}

void extractSiblingPanelIcon(TMPro::TextMeshProUGUI* textComp, XcIconId targetId) noexcept {
    if (!textComp) return;
    uint8_t key = static_cast<uint8_t>(targetId);
    if (gNativeIconSprites[key].isAlive()) return;
    try {
        auto tf = textComp->get_transform();
        auto container = tf ? tf->get_parent() : UnityW<UnityEngine::Transform>(nullptr);
        if (!container) return;
        auto* textGo = textComp->get_gameObject().ptr();
        auto imgs = container->GetComponentsInChildren<UnityEngine::UI::Image*>(true);
        if (!imgs) return;
        for (int i = 0; i < static_cast<int>(imgs.size()); ++i) {
            auto* img = imgs[i];
            if (!img || img->get_gameObject().ptr() == textGo) continue;
            auto sp = img->get_sprite();
            if (sp) {
                storeNativeIcon(targetId, sp.ptr());
                return;
            }
        }
    } catch (...) {
    }
}

void scanNativeModifierIconsOnce() noexcept {
    if (gNativeModifiersScanned) return;
    int foundCount = 0;
    try {
        auto params = UnityEngine::Resources::FindObjectsOfTypeAll<GlobalNamespace::GameplayModifierParamsSO*>();
        if (params) {
            for (int i = 0; i < static_cast<int>(params.size()); ++i) {
                auto* so = params[i];
                if (!so) continue;
                auto sp = so->get_icon();
                if (!sp) continue;
                std::string key;
                if (auto lk = so->get_modifierNameLocalizationKey()) key += static_cast<std::string>(lk);
                key += " ";
                if (auto nm = so->get_name()) key += static_cast<std::string>(nm);
                XcIconId mapped = mapModifierKey(lowerAscii(key));
                if (mapped != XcIconId::None) {
                    storeNativeIcon(mapped, sp.ptr());
                    ++foundCount;
                }
            }
        }
        if (foundCount < 10) {
            auto sprites = UnityEngine::Resources::FindObjectsOfTypeAll<UnityEngine::Sprite*>();
            if (sprites) {
                for (int i = 0; i < static_cast<int>(sprites.size()); ++i) {
                    auto* sp = sprites[i];
                    if (!sp || !sp->get_name()) continue;
                    XcIconId mapped = mapModifierKey(lowerAscii(static_cast<std::string>(sp->get_name())));
                    if (mapped != XcIconId::None) {
                        storeNativeIcon(mapped, sp);
                        ++foundCount;
                    }
                }
            }
        }
    } catch (...) {
    }
    if (foundCount > 0) {
        gNativeModifiersScanned = true;
    }
}

void scanNativeStatIconsOnce() noexcept {
    if (gNativeStatsScanned) return;
    try {
        // 1. Extract directly from Beat Saber's own BasicLevelParamsPanel & LevelParamsPanel (1:1 PC parity)
        auto basicPanels = UnityEngine::Resources::FindObjectsOfTypeAll<GlobalNamespace::BasicLevelParamsPanel*>();
        if (basicPanels) {
            for (int i = 0; i < static_cast<int>(basicPanels.size()); ++i) {
                auto* panel = basicPanels[i];
                if (!panel) continue;
                extractSiblingPanelIcon(panel->_durationText.ptr(), XcIconId::StatDuration);
                extractSiblingPanelIcon(panel->_bpmText.ptr(), XcIconId::StatBpm);
            }
        }
        auto levelPanels = UnityEngine::Resources::FindObjectsOfTypeAll<GlobalNamespace::LevelParamsPanel*>();
        if (levelPanels) {
            for (int i = 0; i < static_cast<int>(levelPanels.size()); ++i) {
                auto* panel = levelPanels[i];
                if (!panel) continue;
                extractSiblingPanelIcon(panel->_notesPerSecondText.ptr(), XcIconId::StatNps);
                extractSiblingPanelIcon(panel->_notesCountText.ptr(), XcIconId::StatNotes);
                extractSiblingPanelIcon(panel->_bombsCountText.ptr(), XcIconId::StatBombs);
                extractSiblingPanelIcon(panel->_obstaclesCountText.ptr(), XcIconId::StatObstacles);
            }
        }

        // 2. Fallback: match loaded sprite assets by Beat Saber's standard icon names
        auto hasStat = [](XcIconId id) {
            auto it = gNativeIconSprites.find(static_cast<uint8_t>(id));
            return it != gNativeIconSprites.end() && it->second.isAlive();
        };
        int statCount = (hasStat(XcIconId::StatDuration) ? 1 : 0) + (hasStat(XcIconId::StatBpm) ? 1 : 0) +
                        (hasStat(XcIconId::StatNps) ? 1 : 0) + (hasStat(XcIconId::StatNotes) ? 1 : 0) +
                        (hasStat(XcIconId::StatBombs) ? 1 : 0) + (hasStat(XcIconId::StatObstacles) ? 1 : 0);
        if (statCount < 6) {
            auto sprites = UnityEngine::Resources::FindObjectsOfTypeAll<UnityEngine::Sprite*>();
            if (sprites) {
                for (int i = 0; i < static_cast<int>(sprites.size()); ++i) {
                    auto* sp = sprites[i];
                    if (!sp || !sp->get_name()) continue;
                    std::string n = lowerAscii(static_cast<std::string>(sp->get_name()));
                    if (n == "clockicon" || n.find("durationicon") != std::string::npos) {
                        storeNativeIcon(XcIconId::StatDuration, sp);
                    } else if (n == "metronomeicon" || n == "bpmicon") {
                        storeNativeIcon(XcIconId::StatBpm, sp);
                    } else if (n.find("notespersecond") != std::string::npos || n == "npsicon") {
                        storeNativeIcon(XcIconId::StatNps, sp);
                    } else if (n == "notesicon" || n == "noteicon" || n == "notescounticon") {
                        storeNativeIcon(XcIconId::StatNotes, sp);
                    } else if (n == "bombsicon" || n == "bombicon" || n == "bombscounticon") {
                        storeNativeIcon(XcIconId::StatBombs, sp);
                    } else if (n == "obstaclesicon" || n == "obstacleicon" || n == "wallsicon") {
                        storeNativeIcon(XcIconId::StatObstacles, sp);
                    }
                }
            }
            statCount = (hasStat(XcIconId::StatDuration) ? 1 : 0) + (hasStat(XcIconId::StatBpm) ? 1 : 0) +
                        (hasStat(XcIconId::StatNps) ? 1 : 0) + (hasStat(XcIconId::StatNotes) ? 1 : 0) +
                        (hasStat(XcIconId::StatBombs) ? 1 : 0) + (hasStat(XcIconId::StatObstacles) ? 1 : 0);
        }
        if (statCount >= 6) {
            gNativeStatsScanned = true;
        }
    } catch (...) {
    }
}

HMUI::HoverHintController* getHoverHintController() noexcept {
    if (gHoverHintController.isAlive()) return gHoverHintController.ptr();
    try {
        auto arr = UnityEngine::Resources::FindObjectsOfTypeAll<HMUI::HoverHintController*>();
        if (arr && arr.size() > 0 && arr[0]) {
            gHoverHintController = arr[0];
            return arr[0];
        }
    } catch (...) {
    }
    return nullptr;
}

HMUI::ImageView* addImageView(UnityEngine::GameObject* go,
                              UnityEngine::Sprite* sprite,
                              UnityEngine::Color color,
                              UnityEngine::UI::Image_Type type = UnityEngine::UI::Image_Type::Sliced,
                              bool raycast = false) noexcept {
    try {
        if (!go) return nullptr;
        auto* img = go->AddComponent<HMUI::ImageView*>();
        if (!img) return nullptr;
        if (auto* mat = XcAssets::noGlowMaterial()) {
            img->set_material(mat);
        }
        img->set_sprite(sprite);
        img->set_type(type);
        img->set_color(color);
        img->set_raycastTarget(raycast);
        img->set_gradient(false);
        return img;
    } catch (...) {
        return nullptr;
    }
}

}  // namespace

namespace XcAssets {

UnityEngine::Material* noGlowMaterial() noexcept {
    if (gNoGlowMat.isAlive()) return gNoGlowMat.ptr();
    try {
        auto mats = UnityEngine::Resources::FindObjectsOfTypeAll<UnityEngine::Material*>();
        if (mats) {
            for (int i = 0; i < static_cast<int>(mats.size()); ++i) {
                auto* m = mats[i];
                if (!m || !m->get_name()) continue;
                std::string n = static_cast<std::string>(m->get_name());
                if (n == "UINoGlow") {
                    gNoGlowMat = m;
                    return m;
                }
            }
        }
    } catch (...) {
    }
    return nullptr;
}

UnityEngine::Sprite* whiteSquare() noexcept {
    if (gWhiteSquare.isAlive()) return gWhiteSquare.ptr();
    std::vector<uint8_t> a(16, 255);
    auto* sp = buildSpriteFromAlpha(4, a, 100.0f, UnityEngine::Vector4(0, 0, 0, 0));
    gWhiteSquare = sp;
    return sp;
}

UnityEngine::Sprite* circleSprite() noexcept {
    if (gCircleSprite.isAlive()) return gCircleSprite.ptr();
    constexpr int kSize = 32;
    std::vector<uint8_t> alphas(kSize * kSize, 0);
    for (int y = 0; y < kSize; ++y) {
        for (int x = 0; x < kSize; ++x) {
            float px = static_cast<float>(x) + 0.5f - static_cast<float>(kSize) * 0.5f;
            float py = static_cast<float>(y) + 0.5f - static_cast<float>(kSize) * 0.5f;
            float d = std::sqrt(px * px + py * py) - (static_cast<float>(kSize) * 0.5f - 1.5f);
            alphas[static_cast<size_t>(y * kSize + x)] = static_cast<uint8_t>(std::lround(clamp01(0.5f - d) * 255.0f));
        }
    }
    auto* sp = buildSpriteFromAlpha(kSize, alphas, 100.0f, UnityEngine::Vector4(0, 0, 0, 0));
    gCircleSprite = sp;
    return sp;
}

UnityEngine::Sprite* filledRect(XcRadius radius) noexcept {
    uint8_t key = static_cast<uint8_t>(radius);
    auto it = gFilledRects.find(key);
    if (it != gFilledRects.end() && it->second.isAlive()) return it->second.ptr();
    auto* sp = buildRoundedRectSprite(radius, false);
    gFilledRects[key] = sp;
    return sp;
}

UnityEngine::Sprite* outlineRect(XcRadius radius) noexcept {
    uint8_t key = static_cast<uint8_t>(radius);
    auto it = gOutlineRects.find(key);
    if (it != gOutlineRects.end() && it->second.isAlive()) return it->second.ptr();
    auto* sp = buildRoundedRectSprite(radius, true);
    gOutlineRects[key] = sp;
    return sp;
}

UnityEngine::Sprite* icon(XcIconId id) noexcept {
    if (id == XcIconId::None) return nullptr;
    uint8_t key = static_cast<uint8_t>(id);
    if (isNativeModifierIcon(id)) {
        auto nit = gNativeIconSprites.find(key);
        if (nit != gNativeIconSprites.end() && nit->second.isAlive()) return nit->second.ptr();
        scanNativeModifierIconsOnce();
        nit = gNativeIconSprites.find(key);
        if (nit != gNativeIconSprites.end() && nit->second.isAlive()) return nit->second.ptr();
    } else if (isNativeStatIcon(id)) {
        auto nit = gNativeIconSprites.find(key);
        if (nit != gNativeIconSprites.end() && nit->second.isAlive()) return nit->second.ptr();
        scanNativeStatIconsOnce();
        nit = gNativeIconSprites.find(key);
        if (nit != gNativeIconSprites.end() && nit->second.isAlive()) return nit->second.ptr();
    }
    auto it = gIconSprites.find(key);
    if (it != gIconSprites.end() && it->second.isAlive()) return it->second.ptr();
    auto* sp = buildProceduralIcon(id);
    gIconSprites[key] = sp;
    return sp;
}

void reset() noexcept {
    gNoGlowMat = nullptr;
    gHoverHintController = nullptr;
    gWhiteSquare = nullptr;
    gCircleSprite = nullptr;
    gFilledRects.clear();
    gOutlineRects.clear();
    gIconSprites.clear();
    gNativeIconSprites.clear();
    gNativeModifiersScanned = false;
    gNativeStatsScanned = false;
}

}  // namespace XcAssets

// ============================================================================
// 3. Low-Level Helpers
// ============================================================================

std::string sanitizeTekoText(std::string_view input) {
    std::string out;
    out.reserve(input.size());
    for (size_t i = 0; i < input.size();) {
        unsigned char c = static_cast<unsigned char>(input[i]);
        // Replace UTF-8 bullet U+25CF (E2 97 8F), middle dot U+00B7 (C2 B7), ellipsis U+2026 (E2 80 A6)
        if (i + 2 < input.size() && c == 0xE2 && static_cast<unsigned char>(input[i + 1]) == 0x97 &&
            static_cast<unsigned char>(input[i + 2]) == 0x8F) {
            out += "*";
            i += 3;
        } else if (i + 1 < input.size() && c == 0xC2 && static_cast<unsigned char>(input[i + 1]) == 0xB7) {
            out += "-";
            i += 2;
        } else if (i + 2 < input.size() && c == 0xE2 && static_cast<unsigned char>(input[i + 1]) == 0x80 &&
                   static_cast<unsigned char>(input[i + 2]) == 0xA6) {
            out += "...";
            i += 3;
        } else if (i + 2 < input.size() && c == 0xE2 && static_cast<unsigned char>(input[i + 1]) == 0x80 &&
                   (static_cast<unsigned char>(input[i + 2]) == 0x94 || static_cast<unsigned char>(input[i + 2]) == 0x93)) {
            out += "-";
            i += 3;
        } else {
            out.push_back(static_cast<char>(c));
            ++i;
        }
    }
    return out;
}

void stretchToParent(UnityEngine::RectTransform* rt,
                     float padL, float padB, float padR, float padT) noexcept {
    if (!rt) return;
    rt->set_anchorMin(UnityEngine::Vector2(0.0f, 0.0f));
    rt->set_anchorMax(UnityEngine::Vector2(1.0f, 1.0f));
    rt->set_offsetMin(UnityEngine::Vector2(padL, padB));
    rt->set_offsetMax(UnityEngine::Vector2(-padR, -padT));
    rt->set_localScale(UnityEngine::Vector3(1.0f, 1.0f, 1.0f));
}

void setLayoutSize(UnityEngine::GameObject* go,
                   float minW, float prefW, float flexW,
                   float minH, float prefH, float flexH) noexcept {
    if (!go) return;
    auto* le = go->GetComponent<UnityEngine::UI::LayoutElement*>();
    if (!le) le = go->AddComponent<UnityEngine::UI::LayoutElement*>();
    if (!le) return;
    // Never shrink a single-line TMP_Text below Teko-Medium's ~1.48x line height,
    // otherwise TextOverflowModes::Ellipsis silently drops the entire line.
    if (minH >= 0.0f || prefH >= 0.0f) {
        if (auto* tmp = go->GetComponent<TMPro::TMP_Text*>()) {
            if (!tmp->get_enableWordWrapping()) {
                float minTextH = std::max(3.2f, tmp->get_fontSize() * 1.50f);
                if (minH >= 0.0f) minH = std::max(minH, minTextH);
                if (prefH >= 0.0f) prefH = std::max(prefH, minTextH);
            }
        }
    }
    if (minW >= 0.0f) le->set_minWidth(minW);
    if (prefW >= 0.0f) le->set_preferredWidth(prefW);
    if (flexW >= 0.0f) le->set_flexibleWidth(flexW);
    if (minH >= 0.0f) le->set_minHeight(minH);
    if (prefH >= 0.0f) le->set_preferredHeight(prefH);
    if (flexH >= 0.0f) le->set_flexibleHeight(flexH);
}

void setTooltip(UnityEngine::GameObject* target, const std::string& text) noexcept {
    try {
        if (!target) return;
        auto* hh = target->GetComponent<HMUI::HoverHint*>();
        if (text.empty()) {
            if (hh) hh->set_enabled(false);
            return;
        }
        if (!hh) hh = target->AddComponent<HMUI::HoverHint*>();
        if (!hh) return;
        if (auto* ctrl = getHoverHintController()) {
            hh->_hoverHintController = ctrl;
        }
        hh->set_text(StringW(sanitizeTekoText(text)));
        hh->set_enabled(true);
    } catch (...) {
    }
}

UnityEngine::RectTransform* createViewRoot(HMUI::ViewController* vc,
                                           XcScreenSide side,
                                           float paddingH,
                                           float paddingV,
                                           float spacing) noexcept {
    if (!vc) return nullptr;
    clearChildren(vc->get_transform().ptr());
    auto* go = UnityEngine::GameObject::New_ctor(StringW("XcViewRoot"));
    auto* rt = go->AddComponent<UnityEngine::RectTransform*>();
    rt->SetParent(vc->get_transform().ptr(), false);
    float leftGutter = (side == XcScreenSide::Right) ? kSideScreenGutter : 0.0f;
    float rightGutter = (side == XcScreenSide::Left) ? kSideScreenGutter : 0.0f;
    stretchToParent(rt, leftGutter, 0.0f, rightGutter, 0.0f);

    auto* vlg = go->AddComponent<UnityEngine::UI::VerticalLayoutGroup*>();
    vlg->set_padding(UnityEngine::RectOffset::New_ctor(
        static_cast<int>(paddingH), static_cast<int>(paddingH),
        static_cast<int>(paddingV), static_cast<int>(paddingV)));
    vlg->set_spacing(spacing);
    vlg->set_childAlignment(UnityEngine::TextAnchor::UpperCenter);
    vlg->set_childControlWidth(true);
    vlg->set_childControlHeight(true);
    vlg->set_childForceExpandWidth(true);
    vlg->set_childForceExpandHeight(false);
    return rt;
}

// ============================================================================
// 4. Layout & Display Components
// ============================================================================

UnityEngine::RectTransform* createVStack(UnityEngine::Transform* parent,
                                         const char* name,
                                         float spacing,
                                         int padH,
                                         int padV,
                                         UnityEngine::TextAnchor align,
                                         bool expandWidth,
                                         bool expandHeight) noexcept {
    auto* go = UnityEngine::GameObject::New_ctor(StringW(name ? name : "XcVStack"));
    auto* rt = go->AddComponent<UnityEngine::RectTransform*>();
    if (parent) rt->SetParent(parent, false);
    auto* vlg = go->AddComponent<UnityEngine::UI::VerticalLayoutGroup*>();
    vlg->set_padding(UnityEngine::RectOffset::New_ctor(padH, padH, padV, padV));
    vlg->set_spacing(spacing);
    vlg->set_childAlignment(align);
    vlg->set_childControlWidth(true);
    vlg->set_childControlHeight(true);
    vlg->set_childForceExpandWidth(expandWidth);
    vlg->set_childForceExpandHeight(expandHeight);
    return rt;
}

UnityEngine::RectTransform* createHStack(UnityEngine::Transform* parent,
                                         const char* name,
                                         float spacing,
                                         int padH,
                                         int padV,
                                         UnityEngine::TextAnchor align,
                                         bool expandWidth,
                                         bool expandHeight) noexcept {
    auto* go = UnityEngine::GameObject::New_ctor(StringW(name ? name : "XcHStack"));
    auto* rt = go->AddComponent<UnityEngine::RectTransform*>();
    if (parent) rt->SetParent(parent, false);
    auto* hlg = go->AddComponent<UnityEngine::UI::HorizontalLayoutGroup*>();
    hlg->set_padding(UnityEngine::RectOffset::New_ctor(padH, padH, padV, padV));
    hlg->set_spacing(spacing);
    hlg->set_childAlignment(align);
    hlg->set_childControlWidth(true);
    hlg->set_childControlHeight(true);
    hlg->set_childForceExpandWidth(expandWidth);
    hlg->set_childForceExpandHeight(expandHeight);
    return rt;
}

UnityEngine::GameObject* createSpacer(UnityEngine::Transform* parent, float flexW, float flexH) noexcept {
    auto* go = UnityEngine::GameObject::New_ctor(StringW("XcSpacer"));
    auto* rt = go->AddComponent<UnityEngine::RectTransform*>();
    if (parent) rt->SetParent(parent, false);
    setLayoutSize(go, 0.0f, 0.0f, flexW, 0.0f, 0.0f, flexH);
    return go;
}

UnityEngine::GameObject* createDivider(UnityEngine::Transform* parent, float thickness) noexcept {
    auto* go = UnityEngine::GameObject::New_ctor(StringW("XcDivider"));
    auto* rt = go->AddComponent<UnityEngine::RectTransform*>();
    if (parent) rt->SetParent(parent, false);
    auto* img = addImageView(go, XcAssets::whiteSquare(), XcTheme::current().border, UnityEngine::UI::Image_Type::Simple, false);
    setLayoutSize(go, 0.0f, -1.0f, 1.0f, thickness, thickness, 0.0f);
    SafePtrUnity<HMUI::ImageView> imgSafe(img);
    XcTheme::bind(go, [imgSafe](const XcPalette& p) {
        if (imgSafe.isAlive()) imgSafe->set_color(p.border);
    });
    return go;
}

XcCardHandle createCard(UnityEngine::Transform* parent,
                        XcCardVariant variant,
                        XcRadius radius,
                        int padH,
                        int padV,
                        float spacing,
                        const char* name) noexcept {
    XcCardHandle h;
    auto* go = UnityEngine::GameObject::New_ctor(StringW(name ? name : "XcCard"));
    auto* rt = go->AddComponent<UnityEngine::RectTransform*>();
    if (parent) rt->SetParent(parent, false);

    auto* bg = addImageView(go, XcAssets::filledRect(radius), UnityEngine::Color(0, 0, 0, 0),
                            UnityEngine::UI::Image_Type::Sliced, variant == XcCardVariant::Elevated);
    if (bg) bg->set_pixelsPerUnitMultiplier(1.0f);

    // Subtle hairline outline overlay (ignoreLayout so it wraps exact card bounds)
    auto* borderGo = UnityEngine::GameObject::New_ctor(StringW("Border"));
    auto* borderRt = borderGo->AddComponent<UnityEngine::RectTransform*>();
    borderRt->SetParent(rt, false);
    stretchToParent(borderRt);
    auto* borderLe = borderGo->AddComponent<UnityEngine::UI::LayoutElement*>();
    borderLe->set_ignoreLayout(true);
    auto* border = addImageView(borderGo, XcAssets::outlineRect(radius), XcTheme::current().border,
                                UnityEngine::UI::Image_Type::Sliced, false);

    auto* vlg = go->AddComponent<UnityEngine::UI::VerticalLayoutGroup*>();
    vlg->set_padding(UnityEngine::RectOffset::New_ctor(padH, padH, padV, padV));
    vlg->set_spacing(spacing);
    vlg->set_childAlignment(UnityEngine::TextAnchor::UpperLeft);
    vlg->set_childControlWidth(true);
    vlg->set_childControlHeight(true);
    vlg->set_childForceExpandWidth(true);
    vlg->set_childForceExpandHeight(false);

    h.go = go;
    h.rect = rt;
    h.bg = bg;
    h.border = border;
    h.vlg = vlg;

    SafePtrUnity<HMUI::ImageView> bgSafe(bg);
    SafePtrUnity<HMUI::ImageView> borderSafe(border);
    XcTheme::bind(go, [bgSafe, borderSafe, variant](const XcPalette& p) {
        if (bgSafe.isAlive()) {
            switch (variant) {
                case XcCardVariant::Canvas: bgSafe->set_color(p.canvas); break;
                case XcCardVariant::Surface: bgSafe->set_color(p.surface); break;
                case XcCardVariant::Elevated: bgSafe->set_color(p.surfaceElevated); break;
                case XcCardVariant::Outlined: bgSafe->set_color(withAlpha(p.surface, 0.25f)); break;
            }
        }
        if (borderSafe.isAlive()) {
            borderSafe->set_color(variant == XcCardVariant::Elevated ? p.borderHighlight : p.border);
        }
    });
    return h;
}

UnityEngine::RectTransform* createCardHeader(UnityEngine::Transform* parent,
                                             const std::string& title,
                                             XcIconId icon,
                                             XcTextStyle style) noexcept {
    auto* row = createHStack(parent, "CardHeader", 1.8f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
    setLayoutSize(row->get_gameObject().ptr(), -1.0f, -1.0f, 1.0f, 5.4f, 5.4f, 0.0f);
    if (icon != XcIconId::None) {
        createIcon(row, icon, 3.8f, [](const XcPalette& p) { return p.accentSecondary; });
    }
    auto* t = createText(row, title, style, TMPro::TextAlignmentOptions::MidlineLeft,
                         [](const XcPalette& p) { return p.textPrimary; }, false, true);
    if (t) setLayoutSize(t->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 0.0f);
    return row;
}

HMUI::CurvedTextMeshPro* createText(UnityEngine::Transform* parent,
                                    const std::string& text,
                                    XcTextStyle style,
                                    TMPro::TextAlignmentOptions align,
                                    XcColorSelector colorSel,
                                    bool wrap,
                                    bool bold) noexcept {
    try {
        float fSize = fontSizeFor(style);
        auto* t = BSML::Lite::CreateText(parent, StringW(sanitizeTekoText(text)), fSize);
        if (!t) return nullptr;
        t->set_alignment(align);
        t->set_enableWordWrapping(wrap);
        t->set_overflowMode(wrap ? TMPro::TextOverflowModes::Overflow : TMPro::TextOverflowModes::Ellipsis);
        t->set_raycastTarget(false);
        if (bold) {
            t->set_fontStyle(TMPro::FontStyles::Bold);
        }
        // Teko-Medium SDF has ~1.45 line-height ratio; guarantee >= 1.48x height on single-line labels
        // so TextOverflowModes::Ellipsis never collapses a line to empty inside Vertical/HorizontalLayoutGroup.
        float lineHeight = std::max(3.2f, fSize * 1.48f);
        if (auto* rt = safePtr(t->get_rectTransform())) {
            rt->set_sizeDelta(UnityEngine::Vector2(40.0f, wrap ? lineHeight * 2.0f : lineHeight));
        }
        if (!wrap) {
            setLayoutSize(t->get_gameObject().ptr(), -1.0f, -1.0f, -1.0f, lineHeight, lineHeight, 0.0f);
        }
        auto sel = colorSel ? std::move(colorSel) : XcColorSelector([](const XcPalette& p) { return p.textPrimary; });
        SafePtrUnity<HMUI::CurvedTextMeshPro> tSafe(t);
        XcTheme::bind(t->get_gameObject().ptr(), [tSafe, sel](const XcPalette& p) {
            if (tSafe.isAlive()) tSafe->set_color(sel(p));
        });
        return t;
    } catch (...) {
        return nullptr;
    }
}

HMUI::ImageView* createIcon(UnityEngine::Transform* parent,
                            XcIconId id,
                            float size,
                            XcColorSelector colorSel) noexcept {
    auto* go = UnityEngine::GameObject::New_ctor(StringW("XcIcon"));
    auto* rt = go->AddComponent<UnityEngine::RectTransform*>();
    if (parent) rt->SetParent(parent, false);
    auto sel = colorSel ? std::move(colorSel) : XcColorSelector([](const XcPalette& p) { return p.textPrimary; });
    auto* img = addImageView(go, XcAssets::icon(id), sel(XcTheme::current()), UnityEngine::UI::Image_Type::Simple, false);
    if (img) img->set_preserveAspect(true);
    setLayoutSize(go, size, size, 0.0f, size, size, 0.0f);
    SafePtrUnity<HMUI::ImageView> imgSafe(img);
    XcTheme::bind(go, [imgSafe, sel](const XcPalette& p) {
        if (imgSafe.isAlive()) imgSafe->set_color(sel(p));
    });
    return img;
}

namespace {
UnityEngine::Color badgeAccentColor(XcBadgeVariant v, const XcPalette& p) noexcept {
    switch (v) {
        case XcBadgeVariant::Accent: return p.accentPrimary;
        case XcBadgeVariant::Success: return p.success;
        case XcBadgeVariant::Warning: return p.warning;
        case XcBadgeVariant::Danger: return p.danger;
        case XcBadgeVariant::Info: return p.info;
        case XcBadgeVariant::Neutral:
        default: return p.textSecondary;
    }
}
}  // namespace

void XcBadgeHandle::set(const std::string& text, XcBadgeVariant newVariant) noexcept {
    variant = newVariant;
    if (label.isAlive()) {
        label->set_text(StringW(sanitizeTekoText(text)));
    }
    const auto& p = XcTheme::current();
    auto accent = badgeAccentColor(variant, p);
    if (bg.isAlive()) {
        bg->set_color(variant == XcBadgeVariant::Neutral ? withAlpha(p.controlBg, 0.72f) : withAlpha(accent, 0.22f));
    }
    if (border.isAlive()) {
        border->set_color(variant == XcBadgeVariant::Neutral ? p.border : withAlpha(accent, 0.65f));
    }
    if (dot.isAlive()) {
        dot->set_color(accent);
    }
    if (label.isAlive()) {
        label->set_color(variant == XcBadgeVariant::Neutral ? p.textSecondary : p.textPrimary);
    }
}

void XcBadgeHandle::setTooltip(const std::string& tip) noexcept {
    if (go.isAlive()) {
        xc::quest::ui::setTooltip(go.ptr(), tip);
    }
}

std::shared_ptr<XcBadgeHandle> createBadge(UnityEngine::Transform* parent,
                                           const std::string& text,
                                           XcBadgeVariant variant,
                                           bool showDot) noexcept {
    auto h = std::make_shared<XcBadgeHandle>();
    h->variant = variant;
    h->showDot = showDot;

    auto* go = UnityEngine::GameObject::New_ctor(StringW("XcBadge"));
    auto* rt = go->AddComponent<UnityEngine::RectTransform*>();
    if (parent) rt->SetParent(parent, false);
    h->go = go;

    auto* bg = addImageView(go, XcAssets::filledRect(XcRadius::Pill), UnityEngine::Color(0, 0, 0, 0),
                            UnityEngine::UI::Image_Type::Sliced, true);
    h->bg = bg;

    auto* borderGo = UnityEngine::GameObject::New_ctor(StringW("Border"));
    auto* borderRt = borderGo->AddComponent<UnityEngine::RectTransform*>();
    borderRt->SetParent(rt, false);
    stretchToParent(borderRt);
    auto* bLe = borderGo->AddComponent<UnityEngine::UI::LayoutElement*>();
    bLe->set_ignoreLayout(true);
    h->border = addImageView(borderGo, XcAssets::outlineRect(XcRadius::Pill), UnityEngine::Color(1, 1, 1, 0.2f),
                             UnityEngine::UI::Image_Type::Sliced, false);

    auto* hlg = go->AddComponent<UnityEngine::UI::HorizontalLayoutGroup*>();
    hlg->set_padding(UnityEngine::RectOffset::New_ctor(2, 2, 0, 0));
    hlg->set_spacing(1.1f);
    hlg->set_childAlignment(UnityEngine::TextAnchor::MiddleCenter);
    hlg->set_childControlWidth(true);
    hlg->set_childControlHeight(true);
    hlg->set_childForceExpandWidth(false);
    hlg->set_childForceExpandHeight(false);

    auto* csf = go->AddComponent<UnityEngine::UI::ContentSizeFitter*>();
    csf->set_horizontalFit(UnityEngine::UI::ContentSizeFitter_FitMode::PreferredSize);
    csf->set_verticalFit(UnityEngine::UI::ContentSizeFitter_FitMode::Unconstrained);
    setLayoutSize(go, -1.0f, -1.0f, 0.0f, 5.0f, 5.0f, 0.0f);

    if (showDot) {
        auto* dotGo = UnityEngine::GameObject::New_ctor(StringW("Dot"));
        auto* dotRt = dotGo->AddComponent<UnityEngine::RectTransform*>();
        dotRt->SetParent(rt, false);
        h->dot = addImageView(dotGo, XcAssets::circleSprite(), UnityEngine::Color(1, 1, 1, 1),
                              UnityEngine::UI::Image_Type::Simple, false);
        setLayoutSize(dotGo, 1.8f, 1.8f, 0.0f, 1.8f, 1.8f, 0.0f);
    }

    h->label = createText(rt, text, XcTextStyle::Caption, TMPro::TextAlignmentOptions::Center, nullptr, false, true);
    if (h->label.isAlive()) {
        h->label->set_overflowMode(TMPro::TextOverflowModes::Overflow);
    }
    h->set(text, variant);

    std::weak_ptr<XcBadgeHandle> weak(h);
    XcTheme::bind(go, [weak](const XcPalette&) {
        if (auto ptr = weak.lock()) {
            if (ptr->label.isAlive()) {
                ptr->set(static_cast<std::string>(ptr->label->get_text()), ptr->variant);
            }
        }
    });
    return h;
}

void XcProgressBarHandle::setProgress(float ratio) noexcept {
    ratio = clamp01(ratio);
    if (fillRect.isAlive()) {
        fillRect->set_anchorMax(UnityEngine::Vector2(ratio, 1.0f));
    }
}

std::shared_ptr<XcProgressBarHandle> createProgressBar(UnityEngine::Transform* parent, float height) noexcept {
    auto h = std::make_shared<XcProgressBarHandle>();
    auto* go = UnityEngine::GameObject::New_ctor(StringW("XcProgressBar"));
    auto* rt = go->AddComponent<UnityEngine::RectTransform*>();
    if (parent) rt->SetParent(parent, false);
    h->go = go;
    setLayoutSize(go, 0.0f, -1.0f, 1.0f, height, height, 0.0f);

    auto* track = addImageView(go, XcAssets::filledRect(XcRadius::Pill), XcTheme::current().controlBg,
                               UnityEngine::UI::Image_Type::Sliced, false);

    auto* fillGo = UnityEngine::GameObject::New_ctor(StringW("Fill"));
    auto* fillRt = fillGo->AddComponent<UnityEngine::RectTransform*>();
    fillRt->SetParent(rt, false);
    fillRt->set_anchorMin(UnityEngine::Vector2(0.0f, 0.0f));
    fillRt->set_anchorMax(UnityEngine::Vector2(0.0f, 1.0f));
    fillRt->set_offsetMin(UnityEngine::Vector2(0.0f, 0.0f));
    fillRt->set_offsetMax(UnityEngine::Vector2(0.0f, 0.0f));
    h->fillRect = fillRt;
    h->fill = addImageView(fillGo, XcAssets::filledRect(XcRadius::Pill), XcTheme::current().accentPrimary,
                           UnityEngine::UI::Image_Type::Sliced, false);

    SafePtrUnity<HMUI::ImageView> trackSafe(track);
    SafePtrUnity<HMUI::ImageView> fillSafe(h->fill.ptr());
    XcTheme::bind(go, [trackSafe, fillSafe](const XcPalette& p) {
        if (trackSafe.isAlive()) trackSafe->set_color(p.controlBg);
        if (fillSafe.isAlive()) fillSafe->set_color(p.accentPrimary);
    });
    return h;
}

// ============================================================================
// 5. Native Beat Saber UI Audio & Zero-Idle-Cost Motion Engine
// ============================================================================

namespace XcUiAudio {
namespace {
constexpr float kHoverCooldownSeconds = 0.055f;
constexpr float kSliderTickCooldownSeconds = 0.045f;
constexpr float kRetryResolveIntervalSeconds = 1.5f;

SafePtrUnity<GlobalNamespace::Signal> gClickSignal;
SafePtrUnity<UnityEngine::AudioSource> gHoverSource;
SafePtrUnity<UnityEngine::AudioClip> gHoverClip;
float gLastResolveAttempt = -10.0f;
float gLastHoverTime = -10.0f;
float gLastSliderTickTime = -10.0f;

void createHoverSource(UnityEngine::AudioSource* templateSrc) noexcept {
    if (gHoverSource.isAlive()) return;
    try {
        auto* go = UnityEngine::GameObject::New_ctor(StringW("XcUiHoverAudioSource"));
        UnityEngine::Object::DontDestroyOnLoad(go);
        auto* src = go->AddComponent<UnityEngine::AudioSource*>();
        if (!src) return;
        src->set_playOnAwake(false);
        src->set_loop(false);
        src->set_spatialBlend(0.0f);
        src->set_ignoreListenerPause(true);
        if (templateSrc) {
            src->set_outputAudioMixerGroup(templateSrc->get_outputAudioMixerGroup());
            src->set_volume(templateSrc->get_volume());
        }
        gHoverSource = src;
    } catch (...) {
    }
}

void ensureResolved() noexcept {
    if (gClickSignal.isAlive() && gHoverSource.isAlive() && gHoverClip.isAlive()) {
        return;
    }

    float now = UnityEngine::Time::get_unscaledTime();
    if (now - gLastResolveAttempt < kRetryResolveIntervalSeconds) {
        return;
    }
    gLastResolveAttempt = now;

    try {
        auto managers = UnityEngine::Resources::FindObjectsOfTypeAll<GlobalNamespace::BasicUIAudioManager*>();
        if (managers) {
            for (auto* mgr : managers) {
                if (!mgr) continue;

                if (!gClickSignal.isAlive() && mgr->_buttonClickEvents && mgr->_buttonClickEvents.size() > 0) {
                    if (auto* sig = safePtr(mgr->_buttonClickEvents[0])) {
                        gClickSignal = sig;
                    }
                }
                if (!gHoverClip.isAlive() && mgr->_clickSounds && mgr->_clickSounds.size() > 0) {
                    if (auto* clip = safePtr(mgr->_clickSounds[0])) {
                        gHoverClip = clip;
                    }
                }
                if (!gHoverSource.isAlive()) {
                    UnityEngine::AudioSource* tpl = nullptr;
#ifdef XC_BS_1_45_3
                    if (mgr->_audioSources && mgr->_audioSources.size() > 0) {
                        tpl = safePtr(mgr->_audioSources[0]);
                    }
#else
                    tpl = safePtr(mgr->_audioSource);
#endif
                    createHoverSource(tpl);
                }

                if (gClickSignal.isAlive() && gHoverClip.isAlive() && gHoverSource.isAlive()) {
                    return;
                }
            }
        }

        if (!gClickSignal.isAlive()) {
            auto senders = UnityEngine::Resources::FindObjectsOfTypeAll<GlobalNamespace::SignalOnUIButtonClick*>();
            if (senders) {
                for (auto* s : senders) {
                    if (!s) continue;
                    if (auto* sig = safePtr(s->_buttonClickedSignal)) {
                        gClickSignal = sig;
                        break;
                    }
                }
            }
        }
    } catch (...) {
        // Cosmetic audio feedback must never disrupt UI interaction.
    }
}
}  // namespace

void playClick() noexcept {
    try {
        ensureResolved();
        if (gClickSignal.isAlive()) {
            gClickSignal->Raise();
            return;
        }
        if (gHoverSource.isAlive() && gHoverClip.isAlive()) {
            gHoverSource->set_pitch(1.0f);
            gHoverSource->PlayOneShot(gHoverClip.ptr(), 0.75f);
        }
    } catch (...) {
    }
}

void playHover() noexcept {
    try {
        float now = UnityEngine::Time::get_unscaledTime();
        if (now - gLastHoverTime < kHoverCooldownSeconds) return;
        ensureResolved();
        if (!gHoverSource.isAlive() || !gHoverClip.isAlive()) return;
        gLastHoverTime = now;
        gHoverSource->set_pitch(1.48f);
        gHoverSource->PlayOneShot(gHoverClip.ptr(), 0.20f);
    } catch (...) {
    }
}

void playSliderTick(float normalizedValue) noexcept {
    try {
        float now = UnityEngine::Time::get_unscaledTime();
        if (now - gLastSliderTickTime < kSliderTickCooldownSeconds) return;
        ensureResolved();
        if (!gHoverSource.isAlive() || !gHoverClip.isAlive()) return;
        gLastSliderTickTime = now;
        gHoverSource->set_pitch(1.12f + std::clamp(normalizedValue, 0.0f, 1.0f) * 0.45f);
        gHoverSource->PlayOneShot(gHoverClip.ptr(), 0.16f);
    } catch (...) {
    }
}

void reset() noexcept {
    gClickSignal = nullptr;
    gHoverSource = nullptr;
    gHoverClip = nullptr;
    gLastResolveAttempt = -10.0f;
    gLastHoverTime = -10.0f;
    gLastSliderTickTime = -10.0f;
}
}  // namespace XcUiAudio

namespace {

inline UnityEngine::Color lerpColor(const UnityEngine::Color& a, const UnityEngine::Color& b, float t) noexcept {
    return UnityEngine::Color(
        a.r + (b.r - a.r) * t,
        a.g + (b.g - a.g) * t,
        a.b + (b.b - a.b) * t,
        a.a + (b.a - a.a) * t);
}

inline float colorDistSq(const UnityEngine::Color& a, const UnityEngine::Color& b) noexcept {
    float dr = a.r - b.r;
    float dg = a.g - b.g;
    float db = a.b - b.b;
    float da = a.a - b.a;
    return dr * dr + dg * dg + db * db + da * da;
}

struct VisualAnimEntry {
    SafePtrUnity<UnityEngine::GameObject> owner;
    SafePtrUnity<HMUI::ImageView> bg;
    SafePtrUnity<HMUI::ImageView> border;
    SafePtrUnity<UnityEngine::Transform> scaleTarget;
    UnityEngine::Color targetBg{0, 0, 0, 0};
    UnityEngine::Color targetBorder{0, 0, 0, 0};
    float targetScale = 1.0f;
    bool hasBg = false;
    bool hasBorder = false;
    bool animateScale = false;
};

struct ToggleAnimEntry {
    SafePtrUnity<UnityEngine::GameObject> owner;
    SafePtrUnity<UnityEngine::RectTransform> thumbRect;
    SafePtrUnity<HMUI::ImageView> track;
    SafePtrUnity<HMUI::ImageView> border;
    float offX = -2.85f;
    float onX = 2.85f;
    float currentProgress = 0.0f;
    float targetProgress = 0.0f;
    float currentScale = 1.0f;
    float targetScale = 1.0f;
    UnityEngine::Color targetTrack{0, 0, 0, 0};
    UnityEngine::Color targetBorder{0, 0, 0, 0};
};

struct ScaleAnimEntry {
    SafePtrUnity<UnityEngine::GameObject> owner;
    SafePtrUnity<UnityEngine::Transform> target;
    float currentScale = 1.0f;
    float targetScale = 1.0f;
};

struct ModalEntranceEntry {
    SafePtrUnity<UnityEngine::GameObject> overlayGo;
    SafePtrUnity<HMUI::ImageView> backdrop;
    SafePtrUnity<UnityEngine::Transform> dialog;
    UnityEngine::Color targetBackdrop{0, 0, 0, 0.7f};
    float elapsed = 0.0f;
};

std::list<VisualAnimEntry> gVisualAnims;
std::list<ToggleAnimEntry> gToggleAnims;
std::list<ScaleAnimEntry> gScaleAnims;
std::list<ModalEntranceEntry> gModalEntrances;
std::vector<std::weak_ptr<XcScrollAreaHandle>> gScrollAreas;

SafePtrUnity<UnityEngine::Object> gPlatformHelperOwner;
GlobalNamespace::IVRPlatformHelper* gPlatformHelper = nullptr;
float gLastPlatformLookupTime = -10.0f;

GlobalNamespace::IVRPlatformHelper* resolvePlatformHelper() noexcept {
    if (gPlatformHelper != nullptr) {
        if (gPlatformHelperOwner.isAlive()) {
            return gPlatformHelper;
        }
        gPlatformHelper = nullptr;
        gPlatformHelperOwner = nullptr;
    }

    float now = UnityEngine::Time::get_unscaledTime();
    if (now - gLastPlatformLookupTime < 1.5f) {
        return nullptr;
    }
    gLastPlatformLookupTime = now;

    try {
        auto scrollViews = UnityEngine::Resources::FindObjectsOfTypeAll<HMUI::ScrollView*>();
        if (scrollViews) {
            for (auto* sv : scrollViews) {
                if (!sv) continue;
                if (sv->_platformHelper != nullptr) {
                    gPlatformHelperOwner = sv;
                    gPlatformHelper = sv->_platformHelper;
                    return gPlatformHelper;
                }
            }
        }

        auto xrHelpers = UnityEngine::Resources::FindObjectsOfTypeAll<GlobalNamespace::UnityXRHelper*>();
        if (xrHelpers && xrHelpers.size() > 0) {
            if (auto* xr = xrHelpers[0]) {
                gPlatformHelperOwner = xr;
                gPlatformHelper = reinterpret_cast<GlobalNamespace::IVRPlatformHelper*>(xr);
                return gPlatformHelper;
            }
        }
#ifndef XC_BS_1_45_3
        auto oculusHelpers = UnityEngine::Resources::FindObjectsOfTypeAll<GlobalNamespace::OculusVRHelper*>();
        if (oculusHelpers && oculusHelpers.size() > 0) {
            if (auto* oc = oculusHelpers[0]) {
                gPlatformHelperOwner = oc;
                gPlatformHelper = reinterpret_cast<GlobalNamespace::IVRPlatformHelper*>(oc);
                return gPlatformHelper;
            }
        }
#endif
    } catch (...) {
    }
    return nullptr;
}

void animateVisual(UnityEngine::GameObject* owner,
                   HMUI::ImageView* bg,
                   bool hasBg,
                   UnityEngine::Color targetBg,
                   HMUI::ImageView* border,
                   bool hasBorder,
                   UnityEngine::Color targetBorder,
                   bool animateScale,
                   float targetScale,
                   bool instant) noexcept {
    if (!owner) return;
    bool active = owner->get_activeInHierarchy();
    if (instant || !active) {
        if (hasBg && bg) bg->set_color(targetBg);
        if (hasBorder && border) border->set_color(targetBorder);
        if (animateScale) {
            owner->get_transform()->set_localScale(UnityEngine::Vector3(targetScale, targetScale, 1.0f));
        }
        gVisualAnims.remove_if([owner](const VisualAnimEntry& e) {
            return !e.owner.isAlive() || e.owner.ptr() == owner;
        });
        return;
    }

    for (auto& e : gVisualAnims) {
        if (e.owner.isAlive() && e.owner.ptr() == owner) {
            e.bg = bg;
            e.border = border;
            e.scaleTarget = owner->get_transform();
            e.targetBg = targetBg;
            e.targetBorder = targetBorder;
            e.targetScale = targetScale;
            e.hasBg = hasBg;
            e.hasBorder = hasBorder;
            e.animateScale = animateScale;
            return;
        }
    }

    auto& e = gVisualAnims.emplace_back();
    e.owner = owner;
    e.bg = bg;
    e.border = border;
    e.scaleTarget = owner->get_transform();
    e.targetBg = targetBg;
    e.targetBorder = targetBorder;
    e.targetScale = targetScale;
    e.hasBg = hasBg;
    e.hasBorder = hasBorder;
    e.animateScale = animateScale;
}

void animateToggle(UnityEngine::GameObject* owner,
                   UnityEngine::RectTransform* thumbRect,
                   HMUI::ImageView* track,
                   HMUI::ImageView* border,
                   bool isOn,
                   UnityEngine::Color targetTrack,
                   UnityEngine::Color targetBorder,
                   float targetScale,
                   bool instant) noexcept {
    constexpr float kOffX = -2.85f;
    constexpr float kOnX = 2.85f;
    if (!owner) return;
    float targetProg = isOn ? 1.0f : 0.0f;
    bool active = owner->get_activeInHierarchy();

    if (instant || !active) {
        if (track) track->set_color(targetTrack);
        if (border) border->set_color(targetBorder);
        if (thumbRect) {
            float x = kOffX + (kOnX - kOffX) * targetProg;
            thumbRect->set_anchoredPosition(UnityEngine::Vector2(x, 0.0f));
            thumbRect->set_localScale(UnityEngine::Vector3(targetScale, targetScale, 1.0f));
        }
        gToggleAnims.remove_if([owner](const ToggleAnimEntry& e) {
            return !e.owner.isAlive() || e.owner.ptr() == owner;
        });
        return;
    }

    for (auto& e : gToggleAnims) {
        if (e.owner.isAlive() && e.owner.ptr() == owner) {
            e.thumbRect = thumbRect;
            e.track = track;
            e.border = border;
            e.targetProgress = targetProg;
            e.targetScale = targetScale;
            e.targetTrack = targetTrack;
            e.targetBorder = targetBorder;
            return;
        }
    }

    auto& e = gToggleAnims.emplace_back();
    e.owner = owner;
    e.thumbRect = thumbRect;
    e.track = track;
    e.border = border;
    e.offX = kOffX;
    e.onX = kOnX;
    if (thumbRect) {
        float curX = thumbRect->get_anchoredPosition().x;
        e.currentProgress = std::clamp((curX - kOffX) / (kOnX - kOffX), 0.0f, 1.0f);
        e.currentScale = thumbRect->get_localScale().x;
    } else {
        e.currentProgress = targetProg;
        e.currentScale = targetScale;
    }
    e.targetProgress = targetProg;
    e.targetScale = targetScale;
    e.targetTrack = targetTrack;
    e.targetBorder = targetBorder;
}

void animateScale(UnityEngine::GameObject* owner, UnityEngine::Transform* target, float targetScale, bool instant) noexcept {
    if (!owner || !target) return;
    if (instant || !owner->get_activeInHierarchy()) {
        target->set_localScale(UnityEngine::Vector3(targetScale, targetScale, 1.0f));
        gScaleAnims.remove_if([owner](const ScaleAnimEntry& e) {
            return !e.owner.isAlive() || e.owner.ptr() == owner;
        });
        return;
    }
    for (auto& e : gScaleAnims) {
        if (e.owner.isAlive() && e.owner.ptr() == owner) {
            e.target = target;
            e.targetScale = targetScale;
            return;
        }
    }
    auto& e = gScaleAnims.emplace_back();
    e.owner = owner;
    e.target = target;
    e.currentScale = target->get_localScale().x;
    e.targetScale = targetScale;
}

void startModalEntrance(UnityEngine::GameObject* overlayGo,
                        HMUI::ImageView* backdrop,
                        UnityEngine::Transform* dialog,
                        UnityEngine::Color targetBackdrop) noexcept {
    if (!overlayGo || !backdrop || !dialog) return;
    backdrop->set_color(UnityEngine::Color(targetBackdrop.r, targetBackdrop.g, targetBackdrop.b, 0.0f));
    dialog->set_localScale(UnityEngine::Vector3(0.93f, 0.93f, 1.0f));

    auto& e = gModalEntrances.emplace_back();
    e.overlayGo = overlayGo;
    e.backdrop = backdrop;
    e.dialog = dialog;
    e.targetBackdrop = targetBackdrop;
    e.elapsed = 0.0f;
}

void updateModalEntranceTargetBackdrop(UnityEngine::GameObject* overlayGo, UnityEngine::Color targetBackdrop) noexcept {
    for (auto& e : gModalEntrances) {
        if (e.overlayGo.isAlive() && e.overlayGo.ptr() == overlayGo) {
            e.targetBackdrop = targetBackdrop;
            return;
        }
    }
}

void addPointerHoverTrigger(UnityEngine::GameObject* go,
                            std::function<void()> onEnter,
                            std::function<void()> onExit) noexcept {
    if (!go) return;
    auto* trigger = go->GetComponent<UnityEngine::EventSystems::EventTrigger*>();
    if (!trigger) {
        trigger = go->AddComponent<UnityEngine::EventSystems::EventTrigger*>();
    }
    if (!trigger) return;
    auto* list = trigger->get_triggers();
    if (!list) return;

    if (onEnter) {
        auto* entry = UnityEngine::EventSystems::EventTrigger_Entry::New_ctor();
        entry->eventID = UnityEngine::EventSystems::EventTriggerType::PointerEnter;
        entry->callback->AddListener(
            custom_types::MakeDelegate<UnityEngine::Events::UnityAction_1<UnityEngine::EventSystems::BaseEventData*>*>(
                std::function<void(UnityEngine::EventSystems::BaseEventData*)>(
                    [fn = std::move(onEnter)](UnityEngine::EventSystems::BaseEventData*) {
                        try {
                            fn();
                        } catch (...) {
                        }
                    })));
        list->Add(entry);
    }
    if (onExit) {
        auto* entry = UnityEngine::EventSystems::EventTrigger_Entry::New_ctor();
        entry->eventID = UnityEngine::EventSystems::EventTriggerType::PointerExit;
        entry->callback->AddListener(
            custom_types::MakeDelegate<UnityEngine::Events::UnityAction_1<UnityEngine::EventSystems::BaseEventData*>*>(
                std::function<void(UnityEngine::EventSystems::BaseEventData*)>(
                    [fn = std::move(onExit)](UnityEngine::EventSystems::BaseEventData*) {
                        try {
                            fn();
                        } catch (...) {
                        }
                    })));
        list->Add(entry);
    }
}

}  // namespace

// ============================================================================
// 5b. Interactive Controls
// ============================================================================

void XcButtonHandle::refreshColors(bool instant) noexcept {
    const auto& p = XcTheme::current();
    UnityEngine::Color fillColor = p.controlBg;
    UnityEngine::Color borderColor = p.border;
    UnityEngine::Color fgColor = p.textPrimary;

    switch (variant) {
        case XcButtonVariant::Primary:
            fillColor = pressed ? withAlpha(p.accentPrimary, 0.72f)
                                : (hovered ? p.accentSecondary : p.accentPrimary);
            borderColor = hovered ? p.borderHighlight : withAlpha(p.accentSecondary, 0.65f);
            fgColor = p.textPrimary;
            break;
        case XcButtonVariant::Danger:
            fillColor = pressed ? withAlpha(p.danger, 0.72f)
                                : (hovered ? withAlpha(p.danger, 0.95f) : withAlpha(p.danger, 0.80f));
            borderColor = withAlpha(p.danger, 0.90f);
            fgColor = p.textPrimary;
            break;
        case XcButtonVariant::Success:
            fillColor = pressed ? withAlpha(p.success, 0.72f)
                                : (hovered ? withAlpha(p.success, 0.95f) : withAlpha(p.success, 0.82f));
            borderColor = withAlpha(p.success, 0.90f);
            fgColor = p.textPrimary;
            break;
        case XcButtonVariant::Ghost:
            fillColor = pressed ? p.controlPressed : (hovered ? withAlpha(p.controlHover, 0.75f) : UnityEngine::Color(0, 0, 0, 0));
            borderColor = hovered ? p.border : UnityEngine::Color(0, 0, 0, 0);
            fgColor = hovered ? p.textPrimary : p.textSecondary;
            break;
        case XcButtonVariant::Secondary:
        default:
            fillColor = pressed ? p.controlPressed : (hovered ? p.controlHover : p.controlBg);
            borderColor = hovered ? p.borderHighlight : p.border;
            fgColor = p.textPrimary;
            break;
    }

    float scale = 1.0f;
    if (!interactable) {
        fillColor.a *= 0.45f;
        borderColor.a *= 0.45f;
        fgColor = p.textMuted;
    } else if (pressed) {
        scale = 0.97f;
    } else if (hovered) {
        scale = 1.022f;
    }

    if (go.isAlive()) {
        animateVisual(go.ptr(),
                      bg.isAlive() ? bg.ptr() : nullptr, bg.isAlive(), fillColor,
                      border.isAlive() ? border.ptr() : nullptr, border.isAlive(), borderColor,
                      true, scale, instant);
    }
    if (label.isAlive()) label->set_color(fgColor);
    if (iconImg.isAlive()) iconImg->set_color(fgColor);
}

void XcButtonHandle::setText(const std::string& text) noexcept {
    if (label.isAlive()) {
        label->set_text(StringW(sanitizeTekoText(text)));
        label->get_gameObject()->SetActive(!text.empty());
    }
    if (layoutGroup.isAlive()) {
        int ph = text.empty() ? 0 : basePadH;
        layoutGroup->set_padding(UnityEngine::RectOffset::New_ctor(ph, ph, 0, 0));
        layoutGroup->set_spacing(text.empty() ? 0.0f : 1.4f);
    }
}

void XcButtonHandle::setIcon(XcIconId id) noexcept {
    if (iconImg.isAlive()) {
        if (id == XcIconId::None) {
            iconImg->get_gameObject()->SetActive(false);
        } else {
            iconImg->set_sprite(XcAssets::icon(id));
            iconImg->get_gameObject()->SetActive(true);
        }
    }
}

void XcButtonHandle::setVariant(XcButtonVariant v) noexcept {
    variant = v;
    refreshColors();
}

void XcButtonHandle::setInteractable(bool enabled) noexcept {
    interactable = enabled;
    if (button.isAlive()) button->set_interactable(enabled);
    refreshColors();
}

void XcButtonHandle::setTooltip(const std::string& tip) noexcept {
    if (go.isAlive()) xc::quest::ui::setTooltip(go.ptr(), tip);
}

std::shared_ptr<XcButtonHandle> createButton(UnityEngine::Transform* parent,
                                             const std::string& label,
                                             XcButtonVariant variant,
                                             XcButtonSize size,
                                             XcIconId icon,
                                             std::function<void()> onClick) noexcept {
    auto h = std::make_shared<XcButtonHandle>();
    h->variant = variant;

    auto* go = UnityEngine::GameObject::New_ctor(StringW("XcButton"));
    auto* rt = go->AddComponent<UnityEngine::RectTransform*>();
    if (parent) rt->SetParent(parent, false);
    h->go = go;
    h->rect = rt;

    float height = 7.4f;
    float fontSz = 3.55f;
    float iconSz = 3.4f;
    int padH = 3;
    switch (size) {
        case XcButtonSize::Sm: height = 6.0f; fontSz = 3.15f; iconSz = 2.9f; padH = 2; break;
        case XcButtonSize::Lg: height = 8.8f; fontSz = 4.0f; iconSz = 3.9f; padH = 4; break;
        case XcButtonSize::Md:
        default: break;
    }

    h->bg = addImageView(go, XcAssets::filledRect(XcRadius::Sm), UnityEngine::Color(0, 0, 0, 0),
                         UnityEngine::UI::Image_Type::Sliced, true);

    auto* borderGo = UnityEngine::GameObject::New_ctor(StringW("Border"));
    auto* borderRt = borderGo->AddComponent<UnityEngine::RectTransform*>();
    borderRt->SetParent(rt, false);
    stretchToParent(borderRt);
    auto* bLe = borderGo->AddComponent<UnityEngine::UI::LayoutElement*>();
    bLe->set_ignoreLayout(true);
    h->border = addImageView(borderGo, XcAssets::outlineRect(XcRadius::Sm), UnityEngine::Color(1, 1, 1, 0.2f),
                             UnityEngine::UI::Image_Type::Sliced, false);

    auto* hlg = go->AddComponent<UnityEngine::UI::HorizontalLayoutGroup*>();
    h->layoutGroup = hlg;
    h->basePadH = padH;
    const bool iconOnly = label.empty();
    const int effPadH = iconOnly ? 0 : padH;
    hlg->set_padding(UnityEngine::RectOffset::New_ctor(effPadH, effPadH, 0, 0));
    hlg->set_spacing(iconOnly ? 0.0f : 1.4f);
    hlg->set_childAlignment(UnityEngine::TextAnchor::MiddleCenter);
    hlg->set_childControlWidth(true);
    hlg->set_childControlHeight(true);
    hlg->set_childForceExpandWidth(false);
    hlg->set_childForceExpandHeight(false);

    setLayoutSize(go, 6.0f, -1.0f, 0.0f, height, height, 0.0f);

    // Icon slot (always allocated so setIcon works dynamically)
    auto* icGo = UnityEngine::GameObject::New_ctor(StringW("Icon"));
    auto* icRt = icGo->AddComponent<UnityEngine::RectTransform*>();
    icRt->SetParent(rt, false);
    h->iconImg = addImageView(icGo, icon != XcIconId::None ? XcAssets::icon(icon) : nullptr,
                              UnityEngine::Color(1, 1, 1, 1), UnityEngine::UI::Image_Type::Simple, false);
    if (h->iconImg.isAlive()) h->iconImg->set_preserveAspect(true);
    setLayoutSize(icGo, iconSz, iconSz, 0.0f, iconSz, iconSz, 0.0f);
    icGo->SetActive(icon != XcIconId::None);

    // Label slot
    auto* txt = BSML::Lite::CreateText(rt, StringW(sanitizeTekoText(label)), fontSz);
    if (txt) {
        txt->set_alignment(TMPro::TextAlignmentOptions::Center);
        txt->set_enableWordWrapping(false);
        txt->set_overflowMode(TMPro::TextOverflowModes::Ellipsis);
        txt->set_raycastTarget(false);
        txt->set_fontStyle(TMPro::FontStyles::Bold);
        txt->get_gameObject()->SetActive(!label.empty());
        h->label = txt;
    }

    auto* btn = go->AddComponent<HMUI::NoTransitionsButton*>();
    h->button = btn;
    if (btn && h->bg.isAlive()) {
        btn->set_targetGraphic(h->bg.ptr());
    }

    std::weak_ptr<XcButtonHandle> weak(h);
    if (btn) {
        btn->add_selectionStateDidChangeEvent(
            custom_types::MakeDelegate<System::Action_1<HMUI::NoTransitionsButton_SelectionState>*>(
                std::function<void(HMUI::NoTransitionsButton_SelectionState)>(
                    [weak](HMUI::NoTransitionsButton_SelectionState st) {
                        if (auto ptr = weak.lock()) {
                            bool wasHovered = ptr->hovered;
                            ptr->hovered = (st == HMUI::NoTransitionsButton_SelectionState::Highlighted);
                            ptr->pressed = (st == HMUI::NoTransitionsButton_SelectionState::Pressed);
                            if (ptr->hovered && !wasHovered && ptr->interactable) {
                                XcUiAudio::playHover();
                            }
                            ptr->refreshColors(false);
                        }
                    })));
        if (onClick) {
            btn->get_onClick()->AddListener(
                custom_types::MakeDelegate<UnityEngine::Events::UnityAction*>(
                    std::function<void()>([weak, fn = std::move(onClick)]() {
                        if (auto ptr = weak.lock()) {
                            if (!ptr->interactable) return;
                        }
                        XcUiAudio::playClick();
                        try {
                            fn();
                        } catch (const std::exception& e) {
                            UiLog.error("XcButton click error: {}", e.what());
                        } catch (...) {
                        }
                    })));
        }
    }

    XcTheme::bind(go, [weak](const XcPalette&) {
        if (auto ptr = weak.lock()) ptr->refreshColors(true);
    });
    h->refreshColors(true);
    return h;
}

void XcSegmentedTabsHandle::refreshVisuals() noexcept {
    for (int i = 0; i < static_cast<int>(tabs.size()); ++i) {
        if (!tabs[static_cast<size_t>(i)]) continue;
        tabs[static_cast<size_t>(i)]->setVariant(i == selectedIndex ? XcButtonVariant::Primary : XcButtonVariant::Ghost);
    }
}

void XcSegmentedTabsHandle::select(int idx, bool notify) noexcept {
    if (tabs.empty()) return;
    idx = std::clamp(idx, 0, static_cast<int>(tabs.size()) - 1);
    selectedIndex = idx;
    refreshVisuals();
    if (notify && onSelect) {
        try {
            onSelect(idx);
        } catch (...) {
        }
    }
}

std::shared_ptr<XcSegmentedTabsHandle> createSegmentedTabs(UnityEngine::Transform* parent,
                                                           const std::vector<std::string>& labels,
                                                           int initialIndex,
                                                           std::function<void(int)> onSelect) noexcept {
    auto h = std::make_shared<XcSegmentedTabsHandle>();
    h->selectedIndex = initialIndex;
    h->onSelect = std::move(onSelect);

    auto* go = UnityEngine::GameObject::New_ctor(StringW("XcSegmentedTabs"));
    auto* rt = go->AddComponent<UnityEngine::RectTransform*>();
    if (parent) rt->SetParent(parent, false);
    h->go = go;

    auto* bg = addImageView(go, XcAssets::filledRect(XcRadius::Sm), XcTheme::current().canvas,
                            UnityEngine::UI::Image_Type::Sliced, false);
    auto* borderGo = UnityEngine::GameObject::New_ctor(StringW("Border"));
    auto* borderRt = borderGo->AddComponent<UnityEngine::RectTransform*>();
    borderRt->SetParent(rt, false);
    stretchToParent(borderRt);
    borderGo->AddComponent<UnityEngine::UI::LayoutElement*>()->set_ignoreLayout(true);
    auto* border = addImageView(borderGo, XcAssets::outlineRect(XcRadius::Sm), XcTheme::current().border,
                                UnityEngine::UI::Image_Type::Sliced, false);

    auto* hlg = go->AddComponent<UnityEngine::UI::HorizontalLayoutGroup*>();
    hlg->set_padding(UnityEngine::RectOffset::New_ctor(1, 1, 1, 1));
    hlg->set_spacing(1.0f);
    hlg->set_childAlignment(UnityEngine::TextAnchor::MiddleCenter);
    hlg->set_childControlWidth(true);
    hlg->set_childControlHeight(true);
    hlg->set_childForceExpandWidth(true);
    hlg->set_childForceExpandHeight(true);
    setLayoutSize(go, 0.0f, -1.0f, 1.0f, 6.4f, 6.4f, 0.0f);

    std::weak_ptr<XcSegmentedTabsHandle> weak(h);
    for (int i = 0; i < static_cast<int>(labels.size()); ++i) {
        auto btn = createButton(rt, labels[static_cast<size_t>(i)],
                                i == initialIndex ? XcButtonVariant::Primary : XcButtonVariant::Ghost,
                                XcButtonSize::Sm, XcIconId::None,
                                [weak, i]() {
                                    if (auto ptr = weak.lock()) ptr->select(i, true);
                                });
        setLayoutSize(btn->go.ptr(), 0.0f, -1.0f, 1.0f, 5.2f, 5.2f, 0.0f);
        h->tabs.push_back(std::move(btn));
    }

    SafePtrUnity<HMUI::ImageView> bgSafe(bg);
    SafePtrUnity<HMUI::ImageView> borderSafe(border);
    XcTheme::bind(go, [bgSafe, borderSafe](const XcPalette& p) {
        if (bgSafe.isAlive()) bgSafe->set_color(p.canvas);
        if (borderSafe.isAlive()) borderSafe->set_color(p.border);
    });
    return h;
}

void XcToggleHandle::refreshVisuals(bool instant) noexcept {
    const auto& p = XcTheme::current();
    UnityEngine::Color tc = value ? (hovered ? p.accentSecondary : p.accentPrimary)
                                  : (hovered ? p.controlHover : p.controlBg);
    UnityEngine::Color bc = value ? p.accentSecondary : (hovered ? p.borderHighlight : p.border);
    UnityEngine::Color knob = p.textPrimary;
    float thumbScale = 1.0f;
    if (!interactable) {
        tc.a *= 0.45f;
        bc.a *= 0.45f;
        knob = p.textMuted;
    } else if (pressed) {
        thumbScale = 0.90f;
    } else if (hovered) {
        thumbScale = 1.10f;
    }

    if (thumbImg.isAlive()) thumbImg->set_color(knob);
    if (go.isAlive()) {
        animateToggle(go.ptr(),
                      thumbRect.isAlive() ? thumbRect.ptr() : nullptr,
                      track.isAlive() ? track.ptr() : nullptr,
                      border.isAlive() ? border.ptr() : nullptr,
                      value, tc, bc, thumbScale, instant);
    }
}

void XcToggleHandle::setValue(bool v, bool notify) noexcept {
    value = v;
    refreshVisuals(false);
    if (notify && onChange) {
        try {
            onChange(value);
        } catch (...) {
        }
    }
}

void XcToggleHandle::setInteractable(bool enabled) noexcept {
    interactable = enabled;
    if (button.isAlive()) button->set_interactable(enabled);
    refreshVisuals(false);
}

std::shared_ptr<XcToggleHandle> createToggle(UnityEngine::Transform* parent,
                                             bool initialValue,
                                             std::function<void(bool)> onChange) noexcept {
    auto h = std::make_shared<XcToggleHandle>();
    h->value = initialValue;
    h->onChange = std::move(onChange);

    auto* go = UnityEngine::GameObject::New_ctor(StringW("XcToggle"));
    auto* rt = go->AddComponent<UnityEngine::RectTransform*>();
    if (parent) rt->SetParent(parent, false);
    h->go = go;
    setLayoutSize(go, 11.4f, 11.4f, 0.0f, 5.6f, 5.6f, 0.0f);

    h->track = addImageView(go, XcAssets::filledRect(XcRadius::Pill), XcTheme::current().controlBg,
                            UnityEngine::UI::Image_Type::Sliced, true);

    auto* borderGo = UnityEngine::GameObject::New_ctor(StringW("Border"));
    auto* borderRt = borderGo->AddComponent<UnityEngine::RectTransform*>();
    borderRt->SetParent(rt, false);
    stretchToParent(borderRt);
    h->border = addImageView(borderGo, XcAssets::outlineRect(XcRadius::Pill), XcTheme::current().border,
                             UnityEngine::UI::Image_Type::Sliced, false);

    auto* thumbGo = UnityEngine::GameObject::New_ctor(StringW("Thumb"));
    auto* thumbRt = thumbGo->AddComponent<UnityEngine::RectTransform*>();
    thumbRt->SetParent(rt, false);
    thumbRt->set_anchorMin(UnityEngine::Vector2(0.5f, 0.5f));
    thumbRt->set_anchorMax(UnityEngine::Vector2(0.5f, 0.5f));
    thumbRt->set_sizeDelta(UnityEngine::Vector2(4.0f, 4.0f));
    h->thumbRect = thumbRt;
    h->thumbImg = addImageView(thumbGo, XcAssets::circleSprite(), XcTheme::current().textPrimary,
                               UnityEngine::UI::Image_Type::Simple, false);

    auto* btn = go->AddComponent<HMUI::NoTransitionsButton*>();
    h->button = btn;
    if (btn && h->track.isAlive()) btn->set_targetGraphic(h->track.ptr());

    std::weak_ptr<XcToggleHandle> weak(h);
    if (btn) {
        btn->add_selectionStateDidChangeEvent(
            custom_types::MakeDelegate<System::Action_1<HMUI::NoTransitionsButton_SelectionState>*>(
                std::function<void(HMUI::NoTransitionsButton_SelectionState)>(
                    [weak](HMUI::NoTransitionsButton_SelectionState st) {
                        if (auto ptr = weak.lock()) {
                            bool wasHovered = ptr->hovered;
                            ptr->hovered = (st == HMUI::NoTransitionsButton_SelectionState::Highlighted);
                            ptr->pressed = (st == HMUI::NoTransitionsButton_SelectionState::Pressed);
                            if (ptr->hovered && !wasHovered && ptr->interactable) {
                                XcUiAudio::playHover();
                            }
                            ptr->refreshVisuals(false);
                        }
                    })));
        btn->get_onClick()->AddListener(
            custom_types::MakeDelegate<UnityEngine::Events::UnityAction*>(
                std::function<void()>([weak]() {
                    if (auto ptr = weak.lock()) {
                        if (!ptr->interactable) return;
                        XcUiAudio::playClick();
                        ptr->setValue(!ptr->value, true);
                    }
                })));
    }

    XcTheme::bind(go, [weak](const XcPalette&) {
        if (auto ptr = weak.lock()) ptr->refreshVisuals(true);
    });
    h->refreshVisuals(true);
    return h;
}

void XcSliderHandle::setValue(float v, bool notify) noexcept {
    if (step > 0.0f) {
        v = std::round((v - minVal) / step) * step + minVal;
    }
    v = std::clamp(v, minVal, maxVal);
    value = v;
    syncing = true;
    if (slider.isAlive()) slider->set_value(value);
    syncing = false;
    if (valueText.isAlive()) {
        std::string txt = formatter ? formatter(value) : std::to_string(static_cast<int>(std::lround(value)));
        valueText->set_text(StringW(sanitizeTekoText(txt)));
    }
    if (notify && onChange) {
        try {
            onChange(value);
        } catch (...) {
        }
    }
}

void XcSliderHandle::setInteractable(bool enabled) noexcept {
    interactable = enabled;
    if (slider.isAlive()) slider->set_interactable(enabled);
    if (minusBtn) minusBtn->setInteractable(enabled);
    if (plusBtn) plusBtn->setInteractable(enabled);
}

std::shared_ptr<XcSliderHandle> createSlider(UnityEngine::Transform* parent,
                                             float minVal,
                                             float maxVal,
                                             float step,
                                             float initialValue,
                                             std::function<std::string(float)> formatter,
                                             std::function<void(float)> onChange) noexcept {
    auto h = std::make_shared<XcSliderHandle>();
    h->minVal = minVal;
    h->maxVal = maxVal;
    h->step = step > 0.0f ? step : 0.05f;
    h->formatter = std::move(formatter);
    h->onChange = std::move(onChange);

    auto* row = createHStack(parent, "XcSlider", 1.2f, 0, 0, UnityEngine::TextAnchor::MiddleRight, false, false);
    h->go = row->get_gameObject().ptr();
    setLayoutSize(h->go.ptr(), 0.0f, -1.0f, 1.0f, 6.2f, 6.2f, 0.0f);

    std::weak_ptr<XcSliderHandle> weak(h);
    h->minusBtn = createButton(row, "", XcButtonVariant::Ghost, XcButtonSize::Sm, XcIconId::Minus,
                               [weak]() {
                                   if (auto ptr = weak.lock()) ptr->setValue(ptr->value - ptr->step, true);
                               });
    setLayoutSize(h->minusBtn->go.ptr(), 5.0f, 5.0f, 0.0f, 5.4f, 5.4f, 0.0f);

    // Track with Unity Slider for smooth laser drag too
    auto* trackGo = UnityEngine::GameObject::New_ctor(StringW("Track"));
    auto* trackRt = trackGo->AddComponent<UnityEngine::RectTransform*>();
    trackRt->SetParent(row, false);
    setLayoutSize(trackGo, 14.0f, -1.0f, 1.0f, 5.4f, 5.4f, 0.0f);

    auto* bgBarGo = UnityEngine::GameObject::New_ctor(StringW("BgBar"));
    auto* bgBarRt = bgBarGo->AddComponent<UnityEngine::RectTransform*>();
    bgBarRt->SetParent(trackRt, false);
    bgBarRt->set_anchorMin(UnityEngine::Vector2(0.0f, 0.5f));
    bgBarRt->set_anchorMax(UnityEngine::Vector2(1.0f, 0.5f));
    bgBarRt->set_offsetMin(UnityEngine::Vector2(0.0f, -0.9f));
    bgBarRt->set_offsetMax(UnityEngine::Vector2(0.0f, 0.9f));
    auto* bgImg = addImageView(bgBarGo, XcAssets::filledRect(XcRadius::Pill), XcTheme::current().controlBg,
                               UnityEngine::UI::Image_Type::Sliced, true);

    auto* fillAreaGo = UnityEngine::GameObject::New_ctor(StringW("FillArea"));
    auto* fillAreaRt = fillAreaGo->AddComponent<UnityEngine::RectTransform*>();
    fillAreaRt->SetParent(trackRt, false);
    fillAreaRt->set_anchorMin(UnityEngine::Vector2(0.0f, 0.5f));
    fillAreaRt->set_anchorMax(UnityEngine::Vector2(1.0f, 0.5f));
    fillAreaRt->set_offsetMin(UnityEngine::Vector2(0.0f, -0.9f));
    fillAreaRt->set_offsetMax(UnityEngine::Vector2(0.0f, 0.9f));

    auto* fillGo = UnityEngine::GameObject::New_ctor(StringW("Fill"));
    auto* fillRt = fillGo->AddComponent<UnityEngine::RectTransform*>();
    fillRt->SetParent(fillAreaRt, false);
    stretchToParent(fillRt);
    h->fillImg = addImageView(fillGo, XcAssets::filledRect(XcRadius::Pill), XcTheme::current().accentPrimary,
                              UnityEngine::UI::Image_Type::Sliced, false);

    // Vertically centered 3.6-tall slide area so Unity UI.Slider (which sets anchorMin.y=0, anchorMax.y=1
    // on handleRect) renders an exact 3.6x3.6 circular knob instead of stretching it vertically!
    auto* handleAreaGo = UnityEngine::GameObject::New_ctor(StringW("HandleArea"));
    auto* handleAreaRt = handleAreaGo->AddComponent<UnityEngine::RectTransform*>();
    handleAreaRt->SetParent(trackRt, false);
    handleAreaRt->set_anchorMin(UnityEngine::Vector2(0.0f, 0.5f));
    handleAreaRt->set_anchorMax(UnityEngine::Vector2(1.0f, 0.5f));
    handleAreaRt->set_offsetMin(UnityEngine::Vector2(1.8f, -1.8f));
    handleAreaRt->set_offsetMax(UnityEngine::Vector2(-1.8f, 1.8f));

    auto* handleGo = UnityEngine::GameObject::New_ctor(StringW("Handle"));
    auto* handleRt = handleGo->AddComponent<UnityEngine::RectTransform*>();
    handleRt->SetParent(handleAreaRt, false);
    handleRt->set_sizeDelta(UnityEngine::Vector2(3.6f, 0.0f));
    h->handleRect = handleRt;
    auto* handleImg = addImageView(handleGo, XcAssets::circleSprite(), XcTheme::current().textPrimary,
                                   UnityEngine::UI::Image_Type::Simple, true);
    if (handleImg) handleImg->set_preserveAspect(true);

    auto* sl = trackGo->AddComponent<UnityEngine::UI::Slider*>();
    h->slider = sl;
    if (sl) {
        sl->set_fillRect(fillRt);
        sl->set_handleRect(handleRt);
        sl->set_targetGraphic(handleImg);
        sl->set_minValue(minVal);
        sl->set_maxValue(maxVal);
        sl->get_onValueChanged()->AddListener(
            custom_types::MakeDelegate<UnityEngine::Events::UnityAction_1<float>*>(
                std::function<void(float)>([weak](float nv) {
                    if (auto ptr = weak.lock()) {
                        if (ptr->syncing) return;
                        float prev = ptr->value;
                        ptr->setValue(nv, true);
                        if (std::fabs(ptr->value - prev) > 1e-4f) {
                            float span = std::max(1e-5f, ptr->maxVal - ptr->minVal);
                            XcUiAudio::playSliderTick((ptr->value - ptr->minVal) / span);
                        }
                    }
                })));
    }
    addPointerHoverTrigger(
        trackGo,
        [weak]() {
            if (auto ptr = weak.lock()) {
                if (!ptr->interactable) return;
                if (!ptr->hovered) {
                    ptr->hovered = true;
                    XcUiAudio::playHover();
                    if (ptr->go.isAlive() && ptr->handleRect.isAlive()) {
                        animateScale(ptr->go.ptr(), ptr->handleRect.ptr(), 1.18f, false);
                    }
                }
            }
        },
        [weak]() {
            if (auto ptr = weak.lock()) {
                ptr->hovered = false;
                if (ptr->go.isAlive() && ptr->handleRect.isAlive()) {
                    animateScale(ptr->go.ptr(), ptr->handleRect.ptr(), 1.0f, false);
                }
            }
        });

    h->plusBtn = createButton(row, "", XcButtonVariant::Ghost, XcButtonSize::Sm, XcIconId::Plus,
                              [weak]() {
                                  if (auto ptr = weak.lock()) ptr->setValue(ptr->value + ptr->step, true);
                              });
    setLayoutSize(h->plusBtn->go.ptr(), 5.0f, 5.0f, 0.0f, 5.4f, 5.4f, 0.0f);

    h->valueText = createText(row, "", XcTextStyle::Caption, TMPro::TextAlignmentOptions::MidlineRight,
                              [](const XcPalette& p) { return p.textPrimary; }, false, true);
    if (h->valueText.isAlive()) {
        setLayoutSize(h->valueText->get_gameObject().ptr(), 9.5f, 9.5f, 0.0f, 5.6f, 5.6f, 0.0f);
    }

    SafePtrUnity<HMUI::ImageView> bgSafe(bgImg);
    SafePtrUnity<HMUI::ImageView> fillSafe(h->fillImg.ptr());
    SafePtrUnity<HMUI::ImageView> handleSafe(handleImg);
    XcTheme::bind(h->go.ptr(), [bgSafe, fillSafe, handleSafe](const XcPalette& p) {
        if (bgSafe.isAlive()) bgSafe->set_color(p.controlBg);
        if (fillSafe.isAlive()) fillSafe->set_color(p.accentPrimary);
        if (handleSafe.isAlive()) handleSafe->set_color(p.textPrimary);
    });

    h->setValue(initialValue, false);
    return h;
}

void XcChoiceHandle::refreshVisuals() noexcept {
    if (valueText.isAlive()) {
        std::string txt = (!options.empty() && index >= 0 && index < static_cast<int>(options.size()))
                              ? options[static_cast<size_t>(index)]
                              : "-";
        valueText->set_text(StringW(sanitizeTekoText(txt)));
        valueText->set_color(interactable ? XcTheme::current().textPrimary : XcTheme::current().textMuted);
    }
    if (prevBtn) prevBtn->setInteractable(interactable && options.size() > 1);
    if (nextBtn) nextBtn->setInteractable(interactable && options.size() > 1);
}

void XcChoiceHandle::setOptions(const std::vector<std::string>& opts, int idx) noexcept {
    options = opts;
    index = opts.empty() ? 0 : std::clamp(idx, 0, static_cast<int>(opts.size()) - 1);
    refreshVisuals();
}

void XcChoiceHandle::setIndex(int idx, bool notify) noexcept {
    if (options.empty()) return;
    int sz = static_cast<int>(options.size());
    index = ((idx % sz) + sz) % sz;
    refreshVisuals();
    if (notify && onChange) {
        try {
            onChange(index);
        } catch (...) {
        }
    }
}

void XcChoiceHandle::setInteractable(bool enabled) noexcept {
    interactable = enabled;
    refreshVisuals();
}

std::shared_ptr<XcChoiceHandle> createChoice(UnityEngine::Transform* parent,
                                             const std::vector<std::string>& options,
                                             int initialIndex,
                                             std::function<void(int)> onChange) noexcept {
    auto h = std::make_shared<XcChoiceHandle>();
    h->options = options;
    h->index = options.empty() ? 0 : std::clamp(initialIndex, 0, static_cast<int>(options.size()) - 1);
    h->onChange = std::move(onChange);

    auto* row = createHStack(parent, "XcChoice", 1.0f, 1, 0, UnityEngine::TextAnchor::MiddleCenter, false, false);
    h->go = row->get_gameObject().ptr();
    setLayoutSize(h->go.ptr(), 0.0f, -1.0f, 1.0f, 6.4f, 6.4f, 0.0f);

    auto* bg = addImageView(h->go.ptr(), XcAssets::filledRect(XcRadius::Sm), XcTheme::current().controlBg,
                            UnityEngine::UI::Image_Type::Sliced, false);
    auto* borderGo = UnityEngine::GameObject::New_ctor(StringW("Border"));
    auto* borderRt = borderGo->AddComponent<UnityEngine::RectTransform*>();
    borderRt->SetParent(row, false);
    stretchToParent(borderRt);
    borderGo->AddComponent<UnityEngine::UI::LayoutElement*>()->set_ignoreLayout(true);
    auto* border = addImageView(borderGo, XcAssets::outlineRect(XcRadius::Sm), XcTheme::current().border,
                                UnityEngine::UI::Image_Type::Sliced, false);

    std::weak_ptr<XcChoiceHandle> weak(h);
    h->prevBtn = createButton(row, "", XcButtonVariant::Ghost, XcButtonSize::Sm, XcIconId::ChevronLeft,
                              [weak]() {
                                  if (auto ptr = weak.lock()) ptr->setIndex(ptr->index - 1, true);
                              });
    setLayoutSize(h->prevBtn->go.ptr(), 5.4f, 5.4f, 0.0f, 5.4f, 5.4f, 0.0f);

    h->valueText = createText(row, "", XcTextStyle::Body, TMPro::TextAlignmentOptions::Center,
                              [](const XcPalette& p) { return p.textPrimary; }, false, true);
    if (h->valueText.isAlive()) {
        setLayoutSize(h->valueText->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 5.4f, 5.4f, 0.0f);
    }

    h->nextBtn = createButton(row, "", XcButtonVariant::Ghost, XcButtonSize::Sm, XcIconId::ChevronRight,
                              [weak]() {
                                  if (auto ptr = weak.lock()) ptr->setIndex(ptr->index + 1, true);
                              });
    setLayoutSize(h->nextBtn->go.ptr(), 5.4f, 5.4f, 0.0f, 5.4f, 5.4f, 0.0f);

    SafePtrUnity<HMUI::ImageView> bgSafe(bg);
    SafePtrUnity<HMUI::ImageView> borderSafe(border);
    XcTheme::bind(h->go.ptr(), [weak, bgSafe, borderSafe](const XcPalette& p) {
        if (bgSafe.isAlive()) bgSafe->set_color(p.controlBg);
        if (borderSafe.isAlive()) borderSafe->set_color(p.border);
        if (auto ptr = weak.lock()) ptr->refreshVisuals();
    });
    h->refreshVisuals();
    return h;
}

void XcTextInputHandle::refreshVisuals(bool instant) noexcept {
    const auto& p = XcTheme::current();
    UnityEngine::Color bgCol = !interactable ? withAlpha(p.controlBg, 0.45f)
                                             : (pressed ? p.controlPressed : (hovered ? p.controlHover : p.controlBg));
    UnityEngine::Color bdCol = (!interactable) ? withAlpha(p.border, 0.45f)
                                               : (hovered ? p.borderHighlight : p.border);
    if (go.isAlive()) {
        animateVisual(go.ptr(),
                      bg.isAlive() ? bg.ptr() : nullptr, bg.isAlive(), bgCol,
                      border.isAlive() ? border.ptr() : nullptr, border.isAlive(), bdCol,
                      false, 1.0f, instant);
    }
    if (valueText.isAlive()) {
        bool empty = value.empty();
        valueText->set_text(StringW(sanitizeTekoText(empty ? placeholder : value)));
        valueText->set_color(empty ? p.textMuted : (interactable ? p.textPrimary : p.textMuted));
    }
}

void XcTextInputHandle::setValue(const std::string& v) noexcept {
    value = v;
    refreshVisuals(true);
}

void XcTextInputHandle::setInteractable(bool enabled) noexcept {
    interactable = enabled;
    if (button.isAlive()) button->set_interactable(enabled);
    refreshVisuals(false);
}

std::shared_ptr<XcTextInputHandle> createTextInput(UnityEngine::Transform* parent,
                                                   UnityEngine::Transform* modalHostRoot,
                                                   const std::string& placeholder,
                                                   const std::string& initialValue,
                                                   const std::string& modalTitle,
                                                   std::function<void(const std::string&)> onCommit,
                                                   bool uppercaseOnly,
                                                   int maxLength) noexcept {
    auto h = std::make_shared<XcTextInputHandle>();
    h->value = initialValue;
    h->placeholder = placeholder;
    h->modalTitle = modalTitle;
    h->uppercaseOnly = uppercaseOnly;
    h->maxLength = maxLength;
    h->onCommit = std::move(onCommit);

    auto* go = UnityEngine::GameObject::New_ctor(StringW("XcTextInput"));
    auto* rt = go->AddComponent<UnityEngine::RectTransform*>();
    if (parent) rt->SetParent(parent, false);
    h->go = go;
    setLayoutSize(go, 0.0f, -1.0f, 1.0f, 6.4f, 6.4f, 0.0f);

    h->bg = addImageView(go, XcAssets::filledRect(XcRadius::Sm), XcTheme::current().controlBg,
                         UnityEngine::UI::Image_Type::Sliced, true);
    auto* borderGo = UnityEngine::GameObject::New_ctor(StringW("Border"));
    auto* borderRt = borderGo->AddComponent<UnityEngine::RectTransform*>();
    borderRt->SetParent(rt, false);
    stretchToParent(borderRt);
    borderGo->AddComponent<UnityEngine::UI::LayoutElement*>()->set_ignoreLayout(true);
    h->border = addImageView(borderGo, XcAssets::outlineRect(XcRadius::Sm), XcTheme::current().border,
                             UnityEngine::UI::Image_Type::Sliced, false);

    auto* hlg = go->AddComponent<UnityEngine::UI::HorizontalLayoutGroup*>();
    hlg->set_padding(UnityEngine::RectOffset::New_ctor(2, 2, 0, 0));
    hlg->set_spacing(1.2f);
    hlg->set_childAlignment(UnityEngine::TextAnchor::MiddleLeft);
    hlg->set_childControlWidth(true);
    hlg->set_childControlHeight(true);
    hlg->set_childForceExpandWidth(false);
    hlg->set_childForceExpandHeight(false);

    h->valueText = createText(rt, "", XcTextStyle::Body, TMPro::TextAlignmentOptions::MidlineLeft, nullptr, false, false);
    if (h->valueText.isAlive()) {
        setLayoutSize(h->valueText->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 5.4f, 5.4f, 0.0f);
    }
    createIcon(rt, XcIconId::Keyboard, 3.0f, [](const XcPalette& p) { return p.textSecondary; });

    auto* btn = go->AddComponent<HMUI::NoTransitionsButton*>();
    h->button = btn;
    if (btn && h->bg.isAlive()) btn->set_targetGraphic(h->bg.ptr());

    SafePtrUnity<UnityEngine::Transform> hostSafe(modalHostRoot);
    std::weak_ptr<XcTextInputHandle> weak(h);
    if (btn) {
        btn->add_selectionStateDidChangeEvent(
            custom_types::MakeDelegate<System::Action_1<HMUI::NoTransitionsButton_SelectionState>*>(
                std::function<void(HMUI::NoTransitionsButton_SelectionState)>(
                    [weak](HMUI::NoTransitionsButton_SelectionState st) {
                        if (auto ptr = weak.lock()) {
                            bool wasHovered = ptr->hovered;
                            ptr->hovered = (st == HMUI::NoTransitionsButton_SelectionState::Highlighted);
                            ptr->pressed = (st == HMUI::NoTransitionsButton_SelectionState::Pressed);
                            if (ptr->hovered && !wasHovered && ptr->interactable) {
                                XcUiAudio::playHover();
                            }
                            ptr->refreshVisuals(false);
                        }
                    })));
        btn->get_onClick()->AddListener(
            custom_types::MakeDelegate<UnityEngine::Events::UnityAction*>(
                std::function<void()>([weak, hostSafe]() {
                    auto ptr = weak.lock();
                    if (!ptr || !ptr->interactable || !hostSafe.isAlive()) return;
                    XcUiAudio::playClick();
                    showKeyboardModal(
                        hostSafe.ptr(),
                        ptr->modalTitle,
                        ptr->value,
                        ptr->placeholder,
                        [weak](const std::string& submitted) {
                            if (auto p2 = weak.lock()) {
                                p2->setValue(submitted);
                                if (p2->onCommit) {
                                    try {
                                        p2->onCommit(submitted);
                                    } catch (...) {
                                    }
                                }
                            }
                        },
                        ptr->uppercaseOnly,
                        ptr->maxLength);
                })));
    }

    XcTheme::bind(go, [weak](const XcPalette&) {
        if (auto ptr = weak.lock()) ptr->refreshVisuals(true);
    });
    h->refreshVisuals(true);
    return h;
}

// ============================================================================
// 6. Strict 50:50 Auto-Wrapping Setting Row, Auto-Height ScrollArea & Table
// ============================================================================

UnityEngine::RectTransform* createSettingRow(UnityEngine::Transform* parent,
                                             const std::string& label,
                                             const std::string& description) noexcept {
    auto* row = createHStack(parent, "XcSettingRow", 2.0f, 2, 1, UnityEngine::TextAnchor::MiddleLeft, false, false);
    auto* rowGo = row->get_gameObject().ptr();
    setLayoutSize(rowGo, 0.0f, -1.0f, 1.0f, description.empty() ? 6.4f : 8.4f, -1.0f, 0.0f);

    // Subtle hover/row separation background
    auto* bg = addImageView(rowGo, XcAssets::filledRect(XcRadius::Sm), withAlpha(XcTheme::current().surface, 0.42f),
                            UnityEngine::UI::Image_Type::Sliced, false);
    SafePtrUnity<HMUI::ImageView> bgSafe(bg);
    XcTheme::bind(rowGo, [bgSafe](const XcPalette& p) {
        if (bgSafe.isAlive()) bgSafe->set_color(withAlpha(p.surface, 0.42f));
    });

    // Left column: label + multi-line wrapped description (ZERO truncation!)
    auto* leftCol = createVStack(row, "LabelCol", 0.25f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, true, false);
    setLayoutSize(leftCol->get_gameObject().ptr(), 0.0f, 0.0f, 1.15f, -1.0f, -1.0f, 0.0f);

    auto* lbl = createText(leftCol, label, XcTextStyle::Label, TMPro::TextAlignmentOptions::MidlineLeft,
                           [](const XcPalette& p) { return p.textPrimary; }, true, true);
    if (lbl) setLayoutSize(lbl->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 0.0f);

    if (!description.empty()) {
        auto* desc = createText(leftCol, description, XcTextStyle::Caption, TMPro::TextAlignmentOptions::TopLeft,
                                [](const XcPalette& p) { return p.textSecondary; }, true, false);
        if (desc) {
            setLayoutSize(desc->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 0.0f);
        }
    }

    // Right column: control slot
    auto* rightCol = createHStack(row, "ControlCol", 1.2f, 0, 0, UnityEngine::TextAnchor::MiddleRight, false, false);
    setLayoutSize(rightCol->get_gameObject().ptr(), 0.0f, 0.0f, 0.85f, -1.0f, -1.0f, 0.0f);
    return rightCol;
}

namespace {
// 1:1 parity with PC XC.UI.Layout.XcScrollArea.XcSmoothScrollDriver:
constexpr float kScrollSmoothRate = 10.0f;
constexpr float kJoystickScrollSpeed = 22.0f;
constexpr float kSingleRowStepUnits = 10.5f;
constexpr float kScrollVerticalChrome = 2.0f;

float getScrollableSize(const XcScrollAreaHandle& h) noexcept {
    if (!h.content.isAlive() || !h.viewport.isAlive()) return 0.0f;
    float contentH = h.content->get_rect().get_height();
    float viewH = h.viewport->get_rect().get_height();
    if (viewH <= 0.1f) viewH = h.maxHeight;
    return std::max(0.0f, contentH - viewH);
}

void applyScrollVisuals(XcScrollAreaHandle& h) noexcept {
    float maxScroll = getScrollableSize(h);
    bool scrollable = maxScroll > 0.25f;
    if (h.content.isAlive()) {
        h.content->set_anchoredPosition(UnityEngine::Vector2(0.0f, h.currentPos));
    }
    if (h.upBtn) h.upBtn->setInteractable(scrollable && h.destinationPos > 0.25f);
    if (h.downBtn) h.downBtn->setInteractable(scrollable && h.destinationPos < maxScroll - 0.25f);

    if (h.railThumb.isAlive() && h.content.isAlive() && h.viewport.isAlive()) {
        float contentH = std::max(0.1f, h.content->get_rect().get_height());
        float viewH = h.viewport->get_rect().get_height();
        if (viewH <= 0.1f) viewH = h.maxHeight;
        float pageRatio = scrollable ? std::clamp(viewH / contentH, 0.14f, 1.0f) : 1.0f;
        float progress = scrollable ? clamp01(h.currentPos / maxScroll) : 0.0f;
        float topAnchor = 1.0f - progress * (1.0f - pageRatio);
        float bottomAnchor = clamp01(topAnchor - pageRatio);
        h.railThumb->set_anchorMin(UnityEngine::Vector2(0.0f, bottomAnchor));
        h.railThumb->set_anchorMax(UnityEngine::Vector2(1.0f, topAnchor));
        h.railThumb->set_offsetMin(UnityEngine::Vector2(0.0f, 0.0f));
        h.railThumb->set_offsetMax(UnityEngine::Vector2(0.0f, 0.0f));
    }
}

void syncScrollLayout(XcScrollAreaHandle& h, bool forceRebuild) noexcept {
    if (!h.go.isAlive() || !h.content.isAlive() || !h.viewport.isAlive()) return;
    if (forceRebuild) {
        UnityEngine::UI::LayoutRebuilder::ForceRebuildLayoutImmediate(h.content.ptr());
    }
    float contentH = h.content->get_rect().get_height();
    float viewportW = h.viewport->get_rect().get_width();
    float viewportH = h.viewport->get_rect().get_height();
    if (contentH <= 0.1f) return;

    if (!forceRebuild
        && std::fabs(contentH - h.lastContentH) < 0.2f
        && std::fabs(viewportW - h.lastViewportW) < 0.2f
        && std::fabs(viewportH - h.lastViewportH) < 0.2f) {
        return;
    }

    h.lastContentH = contentH;
    h.lastViewportW = viewportW;
    h.lastViewportH = viewportH;

    float neededTotalH = contentH + kScrollVerticalChrome;
    float effectiveLimit = h.autoHeight ? h.maxHeight : ((viewportH > 0.1f ? viewportH : h.maxHeight) + kScrollVerticalChrome);

    // Small hysteresis prevents rail oscillation when text wraps by one line on width change.
    bool wantScroll = h.railVisible
                          ? (neededTotalH > effectiveLimit - 1.8f)
                          : (neededTotalH > effectiveLimit + 0.5f);

    h.canScroll = wantScroll;
    bool changed = false;

    if (wantScroll != h.railVisible) {
        h.railVisible = wantScroll;
        if (h.railObj.isAlive()) {
            h.railObj->SetActive(wantScroll);
        }
        changed = true;
    }

    if (h.autoHeight) {
        float targetH = wantScroll ? h.maxHeight : std::clamp(neededTotalH, 10.0f, h.maxHeight);
        setLayoutSize(h.go.ptr(), 0.0f, -1.0f, 1.0f, targetH, targetH, 0.0f);
        changed = true;
    }

    float maxScroll = getScrollableSize(h);
    h.destinationPos = std::clamp(h.destinationPos, 0.0f, maxScroll);
    h.currentPos = std::clamp(h.currentPos, 0.0f, maxScroll);
    applyScrollVisuals(h);

    if (changed) {
        auto* parentTr = safePtr(h.rect->get_parent());
        auto* parentRt = parentTr ? il2cpp_utils::try_cast<UnityEngine::RectTransform>(parentTr).value_or(nullptr) : nullptr;
        UnityEngine::UI::LayoutRebuilder::MarkLayoutForRebuild(parentRt ? parentRt : h.rect.ptr());
    }
}
}  // namespace

void XcScrollAreaHandle::pageStep(int direction) noexcept {
    if (!canScroll || !viewport.isAlive()) return;
    float viewH = viewport->get_rect().get_height();
    if (viewH <= 0.1f) viewH = maxHeight;
    float step = std::min(kSingleRowStepUnits, std::max(6.0f, viewH * 0.45f));
    float maxScroll = getScrollableSize(*this);
    destinationPos = std::clamp(destinationPos + static_cast<float>(direction) * step, 0.0f, maxScroll);
    applyScrollVisuals(*this);
}

void XcScrollAreaHandle::scrollBy(float deltaPixels) noexcept {
    if (!canScroll) return;
    float maxScroll = getScrollableSize(*this);
    // Preserve positive = up, negative = down convention while gliding smoothly.
    destinationPos = std::clamp(destinationPos - deltaPixels, 0.0f, maxScroll);
    applyScrollVisuals(*this);
}

void XcScrollAreaHandle::scrollToTop(bool animated) noexcept {
    destinationPos = 0.0f;
    if (!animated) {
        currentPos = 0.0f;
    }
    applyScrollVisuals(*this);
}

void XcScrollAreaHandle::refreshLayout() noexcept {
    try {
        lastContentH = -1.0f;
        syncScrollLayout(*this, true);
    } catch (...) {
    }
}

std::shared_ptr<XcScrollAreaHandle> createScrollArea(UnityEngine::Transform* parent,
                                                     float maxHeight,
                                                     bool autoHeight,
                                                     float spacing,
                                                     int padH,
                                                     int padV) noexcept {
    auto h = std::make_shared<XcScrollAreaHandle>();
    h->maxHeight = maxHeight;
    h->autoHeight = autoHeight;

    auto* root = createHStack(parent, "XcScrollArea", 1.2f, 0, 0, UnityEngine::TextAnchor::UpperLeft, false, true);
    h->go = root->get_gameObject().ptr();
    h->rect = root;
    setLayoutSize(h->go.ptr(), 0.0f, -1.0f, 1.0f, std::min(maxHeight, 10.0f), maxHeight, autoHeight ? 0.0f : 1.0f);

    // Masked viewport (no Unity ScrollRect — vanilla HMUI.ScrollView-faithful smooth driver!)
    auto* vpGo = UnityEngine::GameObject::New_ctor(StringW("Viewport"));
    auto* vpRt = vpGo->AddComponent<UnityEngine::RectTransform*>();
    vpRt->SetParent(root, false);
    setLayoutSize(vpGo, 0.0f, -1.0f, 1.0f, 0.0f, -1.0f, 1.0f);
    vpGo->AddComponent<UnityEngine::UI::RectMask2D*>();
    // Transparent raycast target so VR laser hover activates thumbstick scrolling over empty areas too.
    addImageView(vpGo, XcAssets::whiteSquare(), UnityEngine::Color(0, 0, 0, 0), UnityEngine::UI::Image_Type::Simple, true);
    h->viewport = vpRt;

    auto* contentRt = createVStack(vpRt, "Content", spacing, padH, padV, UnityEngine::TextAnchor::UpperLeft, true, false);
    contentRt->set_anchorMin(UnityEngine::Vector2(0.0f, 1.0f));
    contentRt->set_anchorMax(UnityEngine::Vector2(1.0f, 1.0f));
    contentRt->set_pivot(UnityEngine::Vector2(0.5f, 1.0f));
    contentRt->set_anchoredPosition(UnityEngine::Vector2(0.0f, 0.0f));
    contentRt->set_sizeDelta(UnityEngine::Vector2(0.0f, 0.0f));
    auto* csf = contentRt->get_gameObject()->AddComponent<UnityEngine::UI::ContentSizeFitter*>();
    csf->set_verticalFit(UnityEngine::UI::ContentSizeFitter_FitMode::PreferredSize);
    h->content = contentRt;

    // Subtle right-hand VR scroll rail (single-row up/down buttons + live thumb), auto-hidden when content fits!
    auto* railRt = createVStack(root, "ScrollRail", 1.0f, 0, 0, UnityEngine::TextAnchor::MiddleCenter, false, false);
    h->railObj = railRt->get_gameObject().ptr();
    setLayoutSize(h->railObj.ptr(), 5.5f, 5.5f, 0.0f, 0.0f, -1.0f, 1.0f);

    std::weak_ptr<XcScrollAreaHandle> weak(h);
    h->upBtn = createButton(railRt, "", XcButtonVariant::Ghost, XcButtonSize::Sm, XcIconId::ChevronUp,
                            [weak]() {
                                if (auto ptr = weak.lock()) ptr->pageStep(-1);
                            });
    setLayoutSize(h->upBtn->go.ptr(), 5.5f, 5.5f, 0.0f, 6.2f, 6.2f, 0.0f);

    auto* trackGo = UnityEngine::GameObject::New_ctor(StringW("RailTrack"));
    auto* trackRt = trackGo->AddComponent<UnityEngine::RectTransform*>();
    trackRt->SetParent(railRt, false);
    setLayoutSize(trackGo, 1.3f, 1.3f, 0.0f, 4.0f, -1.0f, 1.0f);
    auto* trackImg = addImageView(trackGo, XcAssets::filledRect(XcRadius::Pill), withAlpha(XcTheme::current().controlBg, 0.72f),
                                  UnityEngine::UI::Image_Type::Sliced, false);

    auto* thumbGo = UnityEngine::GameObject::New_ctor(StringW("RailThumb"));
    auto* thumbRt = thumbGo->AddComponent<UnityEngine::RectTransform*>();
    thumbRt->SetParent(trackRt, false);
    thumbRt->set_anchorMin(UnityEngine::Vector2(0.0f, 0.0f));
    thumbRt->set_anchorMax(UnityEngine::Vector2(1.0f, 1.0f));
    thumbRt->set_offsetMin(UnityEngine::Vector2(0.0f, 0.0f));
    thumbRt->set_offsetMax(UnityEngine::Vector2(0.0f, 0.0f));
    auto* thumbImg = addImageView(thumbGo, XcAssets::filledRect(XcRadius::Pill), withAlpha(XcTheme::current().accentSecondary, 0.80f),
                                  UnityEngine::UI::Image_Type::Sliced, false);
    h->railThumb = thumbRt;

    h->downBtn = createButton(railRt, "", XcButtonVariant::Ghost, XcButtonSize::Sm, XcIconId::ChevronDown,
                              [weak]() {
                                  if (auto ptr = weak.lock()) ptr->pageStep(1);
                              });
    setLayoutSize(h->downBtn->go.ptr(), 5.5f, 5.5f, 0.0f, 6.2f, 6.2f, 0.0f);

    addPointerHoverTrigger(
        h->go.ptr(),
        [weak]() {
            if (auto ptr = weak.lock()) ptr->hovered = true;
        },
        [weak]() {
            if (auto ptr = weak.lock()) ptr->hovered = false;
        });

    SafePtrUnity<HMUI::ImageView> trackSafe(trackImg);
    SafePtrUnity<HMUI::ImageView> thumbSafe(thumbImg);
    XcTheme::bind(h->go.ptr(), [trackSafe, thumbSafe](const XcPalette& p) {
        if (trackSafe.isAlive()) trackSafe->set_color(withAlpha(p.controlBg, 0.72f));
        if (thumbSafe.isAlive()) thumbSafe->set_color(withAlpha(p.accentSecondary, 0.80f));
    });

    h->railObj->SetActive(false);
    gScrollAreas.push_back(weak);
    return h;
}

void XcTableHandle::clearRows() noexcept {
    if (scroll && scroll->content.isAlive()) {
        clearChildren(scroll->content.ptr());
    }
}

std::vector<UnityEngine::RectTransform*> XcTableHandle::addRow(float rowHeight,
                                                               std::function<void()> onClick,
                                                               bool highlighted) noexcept {
    std::vector<UnityEngine::RectTransform*> cols;
    if (!scroll || !scroll->content.isAlive()) return cols;

    auto* rowRt = createHStack(scroll->content.ptr(), "XcTableRow", 1.5f, 2, 1,
                               UnityEngine::TextAnchor::MiddleLeft, false, false);
    auto* rowGo = rowRt->get_gameObject().ptr();
    setLayoutSize(rowGo, 0.0f, -1.0f, 1.0f, rowHeight, rowHeight, 0.0f);

    auto* bg = addImageView(rowGo, XcAssets::filledRect(XcRadius::Sm),
                            highlighted ? withAlpha(XcTheme::current().accentPrimary, 0.22f)
                                        : withAlpha(XcTheme::current().controlBg, 0.58f),
                            UnityEngine::UI::Image_Type::Sliced, onClick != nullptr);

    SafePtrUnity<UnityEngine::GameObject> rowSafe(rowGo);
    SafePtrUnity<HMUI::ImageView> bgSafe(bg);
    if (onClick) {
        auto* btn = rowGo->AddComponent<HMUI::NoTransitionsButton*>();
        if (btn) {
            btn->set_targetGraphic(bg);
            auto prevHovered = std::make_shared<bool>(false);
            btn->add_selectionStateDidChangeEvent(
                custom_types::MakeDelegate<System::Action_1<HMUI::NoTransitionsButton_SelectionState>*>(
                    std::function<void(HMUI::NoTransitionsButton_SelectionState)>(
                        [rowSafe, bgSafe, highlighted, prevHovered](HMUI::NoTransitionsButton_SelectionState st) {
                            if (!rowSafe.isAlive() || !bgSafe.isAlive()) return;
                            const auto& p = XcTheme::current();
                            bool isHovered = (st == HMUI::NoTransitionsButton_SelectionState::Highlighted);
                            if (isHovered && !(*prevHovered)) {
                                XcUiAudio::playHover();
                            }
                            *prevHovered = isHovered;
                            UnityEngine::Color target = highlighted ? withAlpha(p.accentPrimary, 0.22f)
                                                                    : withAlpha(p.controlBg, 0.58f);
                            if (isHovered) {
                                target = p.controlHover;
                            } else if (st == HMUI::NoTransitionsButton_SelectionState::Pressed) {
                                target = p.controlPressed;
                            }
                            animateVisual(rowSafe.ptr(), bgSafe.ptr(), true, target, nullptr, false, {}, false, 1.0f, false);
                        })));
            btn->get_onClick()->AddListener(
                custom_types::MakeDelegate<UnityEngine::Events::UnityAction*>(
                    std::function<void()>([fn = std::move(onClick)]() {
                        XcUiAudio::playClick();
                        try {
                            fn();
                        } catch (...) {
                        }
                    })));
        }
    }

    XcTheme::bind(rowGo, [bgSafe, highlighted](const XcPalette& p) {
        if (bgSafe.isAlive()) {
            bgSafe->set_color(highlighted ? withAlpha(p.accentPrimary, 0.22f)
                                          : withAlpha(p.controlBg, 0.58f));
        }
    });

    cols.reserve(columns.size());
    for (const auto& c : columns) {
        UnityEngine::TextAnchor anchor = UnityEngine::TextAnchor::MiddleLeft;
        if (c.align == TMPro::TextAlignmentOptions::MidlineRight || c.align == TMPro::TextAlignmentOptions::Right) {
            anchor = UnityEngine::TextAnchor::MiddleRight;
        } else if (c.align == TMPro::TextAlignmentOptions::Center || c.align == TMPro::TextAlignmentOptions::Midline) {
            anchor = UnityEngine::TextAnchor::MiddleCenter;
        }
        auto* cell = createHStack(rowRt, "Cell", 1.0f, 0, 0, anchor, false, false);
        if (c.fixedWidth > 0.0f) {
            setLayoutSize(cell->get_gameObject().ptr(), c.fixedWidth, c.fixedWidth, 0.0f, rowHeight - 1.2f, rowHeight - 1.2f, 0.0f);
        } else {
            setLayoutSize(cell->get_gameObject().ptr(), 0.0f, 0.0f, c.flexWeight, rowHeight - 1.2f, rowHeight - 1.2f, 0.0f);
        }
        cols.push_back(cell);
    }
    return cols;
}

void XcTableHandle::setEmptyMessage(const std::string& msg) noexcept {
    if (emptyText.isAlive()) {
        emptyText->set_text(StringW(sanitizeTekoText(msg)));
    }
}

void XcTableHandle::finalizeRows(bool hasRows) noexcept {
    if (emptyObj.isAlive()) {
        emptyObj->SetActive(!hasRows);
    }
    if (scroll) {
        scroll->refreshLayout();
    }
}

std::shared_ptr<XcTableHandle> createTable(UnityEngine::Transform* parent,
                                           const std::vector<XcTableColumn>& columns,
                                           const std::string& emptyMessage,
                                           float maxBodyHeight) noexcept {
    auto h = std::make_shared<XcTableHandle>();
    h->columns = columns;

    auto card = createCard(parent, XcCardVariant::Surface, XcRadius::Md, 2, 2, 1.0f, "XcTable");
    h->go = card.go.ptr();
    setLayoutSize(card.go.ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 1.0f);

    // Sticky header bar (subtle rounded strip matching PC XcTable._headerBg)
    auto* hdr = createHStack(card.rect.ptr(), "TableHeader", 1.5f, 2, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
    auto* hdrGo = hdr->get_gameObject().ptr();
    setLayoutSize(hdrGo, 0.0f, -1.0f, 1.0f, 5.2f, 5.2f, 0.0f);
    auto* hdrBg = addImageView(hdrGo, XcAssets::filledRect(XcRadius::Sm), withAlpha(XcTheme::current().controlBg, 0.72f),
                               UnityEngine::UI::Image_Type::Sliced, false);
    SafePtrUnity<HMUI::ImageView> hdrBgSafe(hdrBg);
    XcTheme::bind(hdrGo, [hdrBgSafe](const XcPalette& p) {
        if (hdrBgSafe.isAlive()) hdrBgSafe->set_color(withAlpha(p.controlBg, 0.72f));
    });
    for (const auto& c : columns) {
        auto* t = createText(hdr, c.title, XcTextStyle::Caption, c.align,
                             [](const XcPalette& p) { return p.textMuted; }, false, true);
        if (t) {
            if (c.fixedWidth > 0.0f) {
                setLayoutSize(t->get_gameObject().ptr(), c.fixedWidth, c.fixedWidth, 0.0f, 4.6f, 4.6f, 0.0f);
            } else {
                setLayoutSize(t->get_gameObject().ptr(), 0.0f, 0.0f, c.flexWeight, 4.6f, 4.6f, 0.0f);
            }
        }
    }

    // Empty state (wrapped with clean top padding, never top-clipped!)
    auto* emptyRt = createVStack(card.rect.ptr(), "EmptyState", 1.0f, 4, 4, UnityEngine::TextAnchor::MiddleCenter, true, false);
    h->emptyObj = emptyRt->get_gameObject().ptr();
    setLayoutSize(h->emptyObj.ptr(), 0.0f, -1.0f, 1.0f, 12.0f, -1.0f, 0.0f);
    h->emptyText = createText(emptyRt, emptyMessage, XcTextStyle::Body, TMPro::TextAlignmentOptions::Center,
                              [](const XcPalette& p) { return p.textSecondary; }, true, false);
    if (h->emptyText.isAlive()) {
        setLayoutSize(h->emptyText->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 0.0f);
    }

    h->scroll = createScrollArea(card.rect.ptr(), maxBodyHeight, false, 1.2f, 0, 1);
    return h;
}

// ============================================================================
// 7. Live Server Health Strip
// ============================================================================

namespace {
constexpr const char* kDefaultHealthInfoTooltip =
    "REST (HTTP/HTTPS): Room list, lobby creation, map sharing & server info.\n"
    "ENet (UDP): Real-time multiplayer gameplay sync & live voice chat.\n"
    "Checked automatically every 12 seconds while this screen is open.";

XcBadgeVariant variantForHealth(EndpointHealth h) noexcept {
    switch (h) {
        case EndpointHealth::Online: return XcBadgeVariant::Success;
        case EndpointHealth::Offline: return XcBadgeVariant::Danger;
        case EndpointHealth::Checking:
        default: return XcBadgeVariant::Warning;
    }
}
}  // namespace

void XcServerHealthStripHandle::update(const ServerHealthSnapshot& snap) noexcept {
    if (restBadge) {
        std::string lbl = "REST...";
        if (snap.restState == EndpointHealth::Online) {
            lbl = snap.restMs >= 0 ? ("REST " + std::to_string(snap.restMs) + "ms") : "REST";
        } else if (snap.restState == EndpointHealth::Offline) {
            lbl = "REST";
        }
        restBadge->set(lbl, variantForHealth(snap.restState));
        restBadge->setTooltip("REST (HTTP/HTTPS): " + snap.restDetail);
    }
    if (enetBadge) {
        std::string lbl = "ENet...";
        if (snap.enetState == EndpointHealth::Online) {
            lbl = snap.enetMs >= 0 ? ("ENet " + std::to_string(snap.enetMs) + "ms") : "ENet";
        } else if (snap.enetState == EndpointHealth::Offline) {
            lbl = "ENet";
        }
        enetBadge->set(lbl, variantForHealth(snap.enetState));
        enetBadge->setTooltip("ENet (UDP): " + snap.enetDetail);
    }
}

void XcServerHealthStripHandle::bindLive() noexcept {
    unbindLive();
    update(ServerHealthMonitor::instance().snapshot());
    SafePtrUnity<UnityEngine::GameObject> goSafe(go.ptr());
    auto selfWeak = std::weak_ptr<XcServerHealthStripHandle>{};
    // Capture handle fields safely via raw SafePtrUnity inside lambda
    auto rest = restBadge;
    auto enet = enetBadge;
    listenerId = ServerHealthMonitor::instance().addListener(
        [goSafe, rest, enet](const ServerHealthSnapshot& snap) {
            if (!goSafe.isAlive()) return;
            if (rest) {
                std::string lbl = "REST...";
                if (snap.restState == EndpointHealth::Online) {
                    lbl = snap.restMs >= 0 ? ("REST " + std::to_string(snap.restMs) + "ms") : "REST";
                } else if (snap.restState == EndpointHealth::Offline) {
                    lbl = "REST";
                }
                rest->set(lbl, variantForHealth(snap.restState));
                rest->setTooltip("REST (HTTP/HTTPS): " + snap.restDetail);
            }
            if (enet) {
                std::string lbl = "ENet...";
                if (snap.enetState == EndpointHealth::Online) {
                    lbl = snap.enetMs >= 0 ? ("ENet " + std::to_string(snap.enetMs) + "ms") : "ENet";
                } else if (snap.enetState == EndpointHealth::Offline) {
                    lbl = "ENet";
                }
                enet->set(lbl, variantForHealth(snap.enetState));
                enet->setTooltip("ENet (UDP): " + snap.enetDetail);
            }
        });
}

void XcServerHealthStripHandle::unbindLive() noexcept {
    if (listenerId != 0) {
        ServerHealthMonitor::instance().removeListener(listenerId);
        listenerId = 0;
    }
}

std::shared_ptr<XcServerHealthStripHandle> createServerHealthStrip(
    UnityEngine::Transform* parent,
    const std::string& customTooltip) noexcept {
    auto h = std::make_shared<XcServerHealthStripHandle>();
    auto* row = createHStack(parent, "XcServerHealthStrip", 1.2f, 0, 0,
                             UnityEngine::TextAnchor::MiddleRight, false, false);
    h->go = row->get_gameObject().ptr();
    setLayoutSize(h->go.ptr(), -1.0f, -1.0f, 0.0f, 5.0f, 5.0f, 0.0f);

    h->restBadge = createBadge(row, "REST...", XcBadgeVariant::Warning, true);
    h->enetBadge = createBadge(row, "ENet...", XcBadgeVariant::Warning, true);

    auto* infoRow = createHStack(row, "HealthInfoHint", 0.0f, 0, 0, UnityEngine::TextAnchor::MiddleCenter, false, false);
    h->infoHit = infoRow->get_gameObject().ptr();
    setLayoutSize(h->infoHit.ptr(), 4.6f, 4.6f, 0.0f, 4.6f, 4.6f, 0.0f);
    // Invisible raycast target so HoverHint triggers reliably in VR
    addImageView(h->infoHit.ptr(), XcAssets::whiteSquare(), UnityEngine::Color(0, 0, 0, 0),
                 UnityEngine::UI::Image_Type::Simple, true);
    createIcon(infoRow, XcIconId::Info, 3.3f, [](const XcPalette& p) { return p.textSecondary; });
    setTooltip(h->infoHit.ptr(), customTooltip.empty() ? kDefaultHealthInfoTooltip : customTooltip);

    h->bindLive();
    return h;
}

// ============================================================================
// 8. Overlays: Modal, Confirm, Error Modal, VR Keyboard
// ============================================================================

void XcModalHandle::close() noexcept {
    auto cb = std::move(onDismiss);
    onDismiss = nullptr;
    if (overlayGo.isAlive()) {
        UnityEngine::Object::Destroy(overlayGo.ptr());
        overlayGo = nullptr;
    }
    if (cb) {
        try {
            cb();
        } catch (...) {
        }
    }
}

std::shared_ptr<XcModalHandle> createModal(UnityEngine::Transform* hostRoot,
                                           const std::string& title,
                                           float width,
                                           XcIconId icon,
                                           bool closeOnBackdropClick,
                                           std::function<void()> onDismiss) noexcept {
    auto h = std::make_shared<XcModalHandle>();
    h->onDismiss = std::move(onDismiss);
    if (!hostRoot) return h;

    auto* overlayGo = UnityEngine::GameObject::New_ctor(StringW("XcModalOverlay"));
    auto* overlayRt = overlayGo->AddComponent<UnityEngine::RectTransform*>();
    overlayRt->SetParent(hostRoot, false);
    stretchToParent(overlayRt);
    overlayGo->AddComponent<UnityEngine::UI::LayoutElement*>()->set_ignoreLayout(true);
    overlayRt->SetAsLastSibling();
    h->overlayGo = overlayGo;

    auto* backdrop = addImageView(overlayGo, XcAssets::whiteSquare(), XcTheme::current().overlayDim,
                                  UnityEngine::UI::Image_Type::Simple, true);
    SafePtrUnity<UnityEngine::GameObject> overlaySafe(overlayGo);
    SafePtrUnity<HMUI::ImageView> bdSafe(backdrop);
    XcTheme::bind(overlayGo, [overlaySafe, bdSafe](const XcPalette& p) {
        if (overlaySafe.isAlive()) {
            updateModalEntranceTargetBackdrop(overlaySafe.ptr(), p.overlayDim);
        }
        if (bdSafe.isAlive()) bdSafe->set_color(p.overlayDim);
    });

    std::weak_ptr<XcModalHandle> weak(h);
    if (closeOnBackdropClick) {
        auto* bgBtn = overlayGo->AddComponent<HMUI::NoTransitionsButton*>();
        if (bgBtn) {
            bgBtn->set_targetGraphic(backdrop);
            bgBtn->get_onClick()->AddListener(
                custom_types::MakeDelegate<UnityEngine::Events::UnityAction*>(
                    std::function<void()>([weak]() {
                        XcUiAudio::playClick();
                        if (auto ptr = weak.lock()) ptr->close();
                    })));
        }
    }

    auto* centerVlg = overlayGo->AddComponent<UnityEngine::UI::VerticalLayoutGroup*>();
    centerVlg->set_childAlignment(UnityEngine::TextAnchor::MiddleCenter);
    centerVlg->set_childControlWidth(true);
    centerVlg->set_childControlHeight(true);
    centerVlg->set_childForceExpandWidth(false);
    centerVlg->set_childForceExpandHeight(false);

    auto dialog = createCard(overlayRt, XcCardVariant::Elevated, XcRadius::Lg, 4, 3, 2.0f, "XcModalDialog");
    setLayoutSize(dialog.go.ptr(), width, width, 0.0f, -1.0f, -1.0f, 0.0f);
    auto* dialogCsf = dialog.go->AddComponent<UnityEngine::UI::ContentSizeFitter*>();
    dialogCsf->set_verticalFit(UnityEngine::UI::ContentSizeFitter_FitMode::PreferredSize);

    // Subtle ease-out pop-in matching PC XcModalEntranceAnimator (0.14s cubic ease-out, 0.93 -> 1.0).
    startModalEntrance(overlayGo, backdrop, dialog.rect.ptr(), XcTheme::current().overlayDim);

    auto* hdr = createCardHeader(dialog.rect.ptr(), title, icon, XcTextStyle::Title);
    auto closeBtn = createButton(hdr, "", XcButtonVariant::Ghost, XcButtonSize::Sm, XcIconId::Close,
                                 [weak]() {
                                     if (auto ptr = weak.lock()) ptr->close();
                                 });
    setLayoutSize(closeBtn->go.ptr(), 5.5f, 5.5f, 0.0f, 5.5f, 5.5f, 0.0f);

    createDivider(dialog.rect.ptr(), 0.35f);

    h->body = createVStack(dialog.rect.ptr(), "ModalBody", 2.0f, 0, 0, UnityEngine::TextAnchor::UpperLeft, true, false);
    setLayoutSize(h->body->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 0.0f);

    h->footer = createHStack(dialog.rect.ptr(), "ModalFooter", 2.0f, 0, 0, UnityEngine::TextAnchor::MiddleRight, false, false);
    setLayoutSize(h->footer->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 7.6f, 7.6f, 0.0f);

    return h;
}

std::shared_ptr<XcModalHandle> showConfirmDialog(UnityEngine::Transform* hostRoot,
                                                 const std::string& title,
                                                 const std::string& message,
                                                 const std::string& confirmLabel,
                                                 std::function<void()> onConfirm,
                                                 bool destructive,
                                                 const std::string& cancelLabel) noexcept {
    auto modal = createModal(hostRoot, title, 72.0f, destructive ? XcIconId::Warning : XcIconId::Info, true);
    if (!modal || !modal->body.isAlive()) return modal;

    auto* msg = createText(modal->body.ptr(), message, XcTextStyle::Body, TMPro::TextAlignmentOptions::TopLeft,
                           [](const XcPalette& p) { return p.textPrimary; }, true, false);
    if (msg) setLayoutSize(msg->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 0.0f);

    createSpacer(modal->footer.ptr(), 1.0f, 0.0f);
    std::weak_ptr<XcModalHandle> weak(modal);
    auto cancelBtn = createButton(modal->footer.ptr(), cancelLabel, XcButtonVariant::Secondary, XcButtonSize::Md,
                                  XcIconId::None, [weak]() {
                                      if (auto ptr = weak.lock()) ptr->close();
                                  });
    setLayoutSize(cancelBtn->go.ptr(), 22.0f, 22.0f, 0.0f, 7.4f, 7.4f, 0.0f);

    auto confirmBtn = createButton(modal->footer.ptr(), confirmLabel,
                                   destructive ? XcButtonVariant::Danger : XcButtonVariant::Primary,
                                   XcButtonSize::Md,
                                   destructive ? XcIconId::Warning : XcIconId::Check,
                                   [weak, cb = std::move(onConfirm)]() {
                                       if (auto ptr = weak.lock()) ptr->close();
                                       if (cb) {
                                           try {
                                               cb();
                                           } catch (...) {
                                           }
                                       }
                                   });
    setLayoutSize(confirmBtn->go.ptr(), 26.0f, 26.0f, 0.0f, 7.4f, 7.4f, 0.0f);
    return modal;
}

std::shared_ptr<XcModalHandle> showErrorModal(UnityEngine::Transform* hostRoot,
                                              const xc::core::XcErrorNotice& notice,
                                              std::function<void()> onDismiss,
                                              const std::string& dismissLabel) noexcept {
    auto modal = createModal(hostRoot, notice.title.empty() ? "Error" : notice.title, 82.0f,
                             XcIconId::Warning, true, std::move(onDismiss));
    if (!modal || !modal->body.isAlive()) return modal;

    auto* metaRow = createHStack(modal->body.ptr(), "ErrorMeta", 1.6f, 0, 0, UnityEngine::TextAnchor::MiddleLeft, false, false);
    setLayoutSize(metaRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 5.0f, 5.0f, 0.0f);
    createBadge(metaRow, notice.code.empty() ? xc::core::XcErrorCode::kUnexpected : notice.code, XcBadgeVariant::Danger, true);
    createText(metaRow, "Error details", XcTextStyle::Caption, TMPro::TextAlignmentOptions::MidlineLeft,
               [](const XcPalette& p) { return p.textMuted; }, false, false);

    auto* msg = createText(modal->body.ptr(), notice.message, XcTextStyle::Body, TMPro::TextAlignmentOptions::TopLeft,
                           [](const XcPalette& p) { return p.textPrimary; }, true, false);
    if (msg) setLayoutSize(msg->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 0.0f);

    if (!notice.hint.empty()) {
        auto hintCard = createCard(modal->body.ptr(), XcCardVariant::Outlined, XcRadius::Sm, 3, 2, 1.0f, "HintCard");
        setLayoutSize(hintCard.go.ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 0.0f);
        auto* ht = createText(hintCard.rect.ptr(), notice.hint, XcTextStyle::Caption, TMPro::TextAlignmentOptions::TopLeft,
                              [](const XcPalette& p) { return p.textSecondary; }, true, false);
        if (ht) setLayoutSize(ht->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, -1.0f, -1.0f, 0.0f);
    }

    createSpacer(modal->footer.ptr(), 1.0f, 0.0f);
    std::weak_ptr<XcModalHandle> weak(modal);
    auto okBtn = createButton(modal->footer.ptr(), dismissLabel, XcButtonVariant::Primary, XcButtonSize::Md,
                              XcIconId::Check, [weak]() {
                                  if (auto ptr = weak.lock()) ptr->close();
                              });
    setLayoutSize(okBtn->go.ptr(), 24.0f, 24.0f, 0.0f, 7.4f, 7.4f, 0.0f);
    return modal;
}

std::shared_ptr<XcModalHandle> showKeyboardModal(UnityEngine::Transform* hostRoot,
                                                 const std::string& title,
                                                 const std::string& initialValue,
                                                 const std::string& placeholder,
                                                 std::function<void(const std::string&)> onSubmit,
                                                 bool uppercaseOnly,
                                                 int maxLength) noexcept {
    auto modal = createModal(hostRoot, title.empty() ? "Enter Text" : title, 108.0f, XcIconId::Keyboard, true);
    if (!modal || !modal->body.isAlive()) return modal;

    struct KbState {
        std::string buffer;
        bool qwertz = true;
        bool shift = false;
        bool symbols = false;
        bool uppercaseOnly = false;
        int maxLen = 128;
        std::string placeholder;
        SafePtrUnity<HMUI::CurvedTextMeshPro> display;
        SafePtrUnity<UnityEngine::RectTransform> keysContainer;
        std::shared_ptr<XcButtonHandle> shiftBtn;
        std::shared_ptr<XcButtonHandle> symBtn;
        std::shared_ptr<XcButtonHandle> layoutBtn;
    };
    auto st = std::make_shared<KbState>();
    st->buffer = initialValue;
    st->uppercaseOnly = uppercaseOnly;
    st->shift = uppercaseOnly;
    st->maxLen = maxLength > 0 ? maxLength : 128;
    st->placeholder = placeholder;

    auto displayCard = createCard(modal->body.ptr(), XcCardVariant::Canvas, XcRadius::Sm, 3, 2, 0.0f, "KbDisplay");
    setLayoutSize(displayCard.go.ptr(), 0.0f, -1.0f, 1.0f, 8.2f, 8.2f, 0.0f);
    st->display = createText(displayCard.rect.ptr(), "", XcTextStyle::Subtitle, TMPro::TextAlignmentOptions::MidlineLeft,
                             [](const XcPalette& p) { return p.textPrimary; }, false, true);

    auto* keysRoot = createVStack(modal->body.ptr(), "KbKeys", 1.1f, 0, 0, UnityEngine::TextAnchor::MiddleCenter, true, false);
    st->keysContainer = keysRoot;

    auto updateDisplay = [st]() {
        if (!st->display.isAlive()) return;
        const auto& p = XcTheme::current();
        if (st->buffer.empty()) {
            st->display->set_text(StringW(sanitizeTekoText(st->placeholder)));
            st->display->set_color(p.textMuted);
        } else {
            st->display->set_text(StringW(st->buffer + "_"));
            st->display->set_color(p.textPrimary);
        }
    };

    auto rebuildKeys = std::make_shared<std::function<void()>>();
    *rebuildKeys = [st, updateDisplay, rebuildKeys]() {
        if (!st->keysContainer.isAlive()) return;
        clearChildren(st->keysContainer.ptr());

        std::vector<std::vector<std::string>> rows;
        if (st->symbols) {
            rows = {
                {"1", "2", "3", "4", "5", "6", "7", "8", "9", "0"},
                {":", "/", ".", "-", "_", "?", "&", "=", "+", "@"},
                {"#", "!", "(", ")", "[", "]", ",", ";", "~", "*"},
            };
        } else {
            rows.push_back({"1", "2", "3", "4", "5", "6", "7", "8", "9", "0"});
            if (st->qwertz) {
                rows.push_back({"q", "w", "e", "r", "t", "z", "u", "i", "o", "p", "ue"});
                rows.push_back({"a", "s", "d", "f", "g", "h", "j", "k", "l", "oe", "ae"});
                rows.push_back({"y", "x", "c", "v", "b", "n", "m", ".", "-", "/"});
            } else {
                rows.push_back({"q", "w", "e", "r", "t", "y", "u", "i", "o", "p"});
                rows.push_back({"a", "s", "d", "f", "g", "h", "j", "k", "l", ":"});
                rows.push_back({"z", "x", "c", "v", "b", "n", "m", ".", "-", "/"});
            }
        }

        auto toKeyLabel = [st](const std::string& raw) -> std::string {
            if (raw == "ae") return (st->shift || st->uppercaseOnly) ? "AE" : "ae";
            if (raw == "oe") return (st->shift || st->uppercaseOnly) ? "OE" : "oe";
            if (raw == "ue") return (st->shift || st->uppercaseOnly) ? "UE" : "ue";
            if (raw.size() == 1 && std::isalpha(static_cast<unsigned char>(raw[0])) && (st->shift || st->uppercaseOnly)) {
                return std::string(1, static_cast<char>(std::toupper(static_cast<unsigned char>(raw[0]))));
            }
            return raw;
        };

        for (const auto& r : rows) {
            auto* rowRt = createHStack(st->keysContainer.ptr(), "KbRow", 0.9f, 0, 0,
                                       UnityEngine::TextAnchor::MiddleCenter, false, false);
            setLayoutSize(rowRt->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 6.8f, 6.8f, 0.0f);
            for (const auto& rawKey : r) {
                std::string emit = toKeyLabel(rawKey);
                auto btn = createButton(rowRt, emit, XcButtonVariant::Secondary, XcButtonSize::Sm, XcIconId::None,
                                        [st, emit, updateDisplay]() {
                                            if (static_cast<int>(st->buffer.size() + emit.size()) <= st->maxLen) {
                                                st->buffer += emit;
                                                updateDisplay();
                                            }
                                        });
                setLayoutSize(btn->go.ptr(), 7.4f, 8.2f, 1.0f, 6.6f, 6.6f, 0.0f);
            }
        }

        // Bottom control row: Shift | !?# | QWERTZ/QWERTY | Space | Backspace | Clear
        auto* ctrlRow = createHStack(st->keysContainer.ptr(), "KbCtrlRow", 1.1f, 0, 0,
                                     UnityEngine::TextAnchor::MiddleCenter, false, false);
        setLayoutSize(ctrlRow->get_gameObject().ptr(), 0.0f, -1.0f, 1.0f, 7.0f, 7.0f, 0.0f);

        auto shiftBtn = createButton(ctrlRow, "SHIFT",
                                     (st->shift || st->uppercaseOnly) ? XcButtonVariant::Primary : XcButtonVariant::Secondary,
                                     XcButtonSize::Sm, XcIconId::None,
                                     [st, rebuildKeys]() {
                                         if (st->uppercaseOnly) return;
                                         st->shift = !st->shift;
                                         (*rebuildKeys)();
                                     });
        setLayoutSize(shiftBtn->go.ptr(), 13.0f, 13.0f, 0.0f, 6.6f, 6.6f, 0.0f);

        auto symBtn = createButton(ctrlRow, st->symbols ? "ABC" : "!?#",
                                   st->symbols ? XcButtonVariant::Primary : XcButtonVariant::Secondary,
                                   XcButtonSize::Sm, XcIconId::None,
                                   [st, rebuildKeys]() {
                                       st->symbols = !st->symbols;
                                       (*rebuildKeys)();
                                   });
        setLayoutSize(symBtn->go.ptr(), 11.0f, 11.0f, 0.0f, 6.6f, 6.6f, 0.0f);

        auto layoutBtn = createButton(ctrlRow, st->qwertz ? "QWERTZ" : "QWERTY",
                                      XcButtonVariant::Secondary, XcButtonSize::Sm, XcIconId::None,
                                      [st, rebuildKeys]() {
                                          st->qwertz = !st->qwertz;
                                          (*rebuildKeys)();
                                      });
        setLayoutSize(layoutBtn->go.ptr(), 15.0f, 15.0f, 0.0f, 6.6f, 6.6f, 0.0f);

        auto spaceBtn = createButton(ctrlRow, "SPACE", XcButtonVariant::Secondary, XcButtonSize::Sm, XcIconId::None,
                                     [st, updateDisplay]() {
                                         if (!st->uppercaseOnly && static_cast<int>(st->buffer.size()) < st->maxLen) {
                                             st->buffer.push_back(' ');
                                             updateDisplay();
                                         }
                                     });
        setLayoutSize(spaceBtn->go.ptr(), 16.0f, -1.0f, 1.0f, 6.6f, 6.6f, 0.0f);

        auto bkspBtn = createButton(ctrlRow, "DEL", XcButtonVariant::Secondary, XcButtonSize::Sm, XcIconId::ChevronLeft,
                                    [st, updateDisplay]() {
                                        if (!st->buffer.empty()) {
                                            st->buffer.pop_back();
                                            updateDisplay();
                                        }
                                    });
        setLayoutSize(bkspBtn->go.ptr(), 13.0f, 13.0f, 0.0f, 6.6f, 6.6f, 0.0f);

        auto clrBtn = createButton(ctrlRow, "CLR", XcButtonVariant::Danger, XcButtonSize::Sm, XcIconId::Trash,
                                   [st, updateDisplay]() {
                                       st->buffer.clear();
                                       updateDisplay();
                                   });
        setLayoutSize(clrBtn->go.ptr(), 12.0f, 12.0f, 0.0f, 6.6f, 6.6f, 0.0f);
    };

    updateDisplay();
    (*rebuildKeys)();

    // Footer: Cancel + Apply
    createSpacer(modal->footer.ptr(), 1.0f, 0.0f);
    std::weak_ptr<XcModalHandle> weak(modal);
    auto cancelBtn = createButton(modal->footer.ptr(), "Cancel", XcButtonVariant::Secondary, XcButtonSize::Md,
                                  XcIconId::None, [weak]() {
                                      if (auto ptr = weak.lock()) ptr->close();
                                  });
    setLayoutSize(cancelBtn->go.ptr(), 22.0f, 22.0f, 0.0f, 7.4f, 7.4f, 0.0f);

    auto applyBtn = createButton(modal->footer.ptr(), "Apply", XcButtonVariant::Primary, XcButtonSize::Md,
                                 XcIconId::Check, [weak, st, cb = std::move(onSubmit)]() {
                                     std::string out = st->buffer;
                                     if (auto ptr = weak.lock()) ptr->close();
                                     if (cb) {
                                         try {
                                             cb(out);
                                         } catch (...) {
                                         }
                                     }
                                 });
    setLayoutSize(applyBtn->go.ptr(), 24.0f, 24.0f, 0.0f, 7.4f, 7.4f, 0.0f);
    return modal;
}

// ============================================================================
// 9. Global Anti-Spam Error Presenter
// ============================================================================

namespace XcErrorPresenter {
namespace {
std::mutex gErrMutex;
xc::core::XcErrorGate gErrorGate(20.0, 8.0);
SafePtrUnity<UnityEngine::Transform> gActiveHostRoot;
std::shared_ptr<XcModalHandle> gActiveErrorModal;
std::optional<xc::core::XcErrorNotice> gQueuedNotice;
bool gInGameplay = false;
auto gStartTime = std::chrono::steady_clock::now();

double nowSeconds() noexcept {
    return std::chrono::duration<double>(std::chrono::steady_clock::now() - gStartTime).count();
}

void showOnMainThread(const xc::core::XcErrorNotice& notice) noexcept {
    bool allowed = false;
    {
        std::lock_guard<std::mutex> lock(gErrMutex);
        if (gInGameplay) {
            if (notice.critical) gQueuedNotice = notice;
            return;
        }
        if (!gActiveHostRoot.isAlive()) {
            if (notice.critical) gQueuedNotice = notice;
            return;
        }
        allowed = gErrorGate.tryAcquire(notice.code, nowSeconds(), notice.critical);
    }
    if (!allowed) return;

    auto modal = showErrorModal(gActiveHostRoot.ptr(), notice, []() {
        std::lock_guard<std::mutex> lock(gErrMutex);
        gErrorGate.releaseModal();
        gActiveErrorModal.reset();
    });
    std::lock_guard<std::mutex> lock(gErrMutex);
    gActiveErrorModal = std::move(modal);
}

void tryFlushQueued() noexcept {
    std::optional<xc::core::XcErrorNotice> pending;
    {
        std::lock_guard<std::mutex> lock(gErrMutex);
        if (gInGameplay || !gActiveHostRoot.isAlive() || !gQueuedNotice.has_value()) return;
        pending = std::move(gQueuedNotice);
        gQueuedNotice.reset();
    }
    if (pending.has_value()) {
        showOnMainThread(*pending);
    }
}
}  // namespace

void setActiveHostRoot(UnityEngine::Transform* root) noexcept {
    {
        std::lock_guard<std::mutex> lock(gErrMutex);
        gActiveHostRoot = root;
    }
    tryFlushQueued();
}

void setInGameplay(bool inGameplay) noexcept {
    {
        std::lock_guard<std::mutex> lock(gErrMutex);
        gInGameplay = inGameplay;
    }
    if (!inGameplay) {
        xc::core::Runtime::instance().postToMainThread([]() { tryFlushQueued(); });
    }
}

void report(const xc::core::XcErrorNotice& notice) noexcept {
    xc::core::Runtime::instance().postToMainThread([notice]() { showOnMainThread(notice); });
}

void resetCooldowns() noexcept {
    std::lock_guard<std::mutex> lock(gErrMutex);
    gErrorGate.reset();
    gQueuedNotice.reset();
}

void resetAll() noexcept {
    std::lock_guard<std::mutex> lock(gErrMutex);
    gErrorGate.reset();
    gActiveHostRoot = nullptr;
    gActiveErrorModal.reset();
    gQueuedNotice.reset();
    gInGameplay = false;
}

}  // namespace XcErrorPresenter

void tickXcUiKitMainThread() noexcept {
    try {
        float dt = std::min(UnityEngine::Time::get_unscaledDeltaTime(), 0.05f);
        if (dt <= 0.0f) return;

        // 1. Visual color/border/scale transitions (0 CPU when idle — active list is empty)
        if (!gVisualAnims.empty()) {
            float colorT = 1.0f - std::exp(-18.0f * dt);
            float scaleT = 1.0f - std::exp(-22.0f * dt);
            constexpr float kColorEpsSq = 0.002f * 0.002f;
            constexpr float kScaleEps = 0.0008f;

            for (auto it = gVisualAnims.begin(); it != gVisualAnims.end();) {
                auto& e = *it;
                if (!e.owner.isAlive()) {
                    it = gVisualAnims.erase(it);
                    continue;
                }
                if (!e.owner->get_activeInHierarchy()) {
                    if (e.hasBg && e.bg.isAlive()) e.bg->set_color(e.targetBg);
                    if (e.hasBorder && e.border.isAlive()) e.border->set_color(e.targetBorder);
                    if (e.animateScale && e.scaleTarget.isAlive()) {
                        e.scaleTarget->set_localScale(UnityEngine::Vector3(e.targetScale, e.targetScale, 1.0f));
                    }
                    it = gVisualAnims.erase(it);
                    continue;
                }

                bool stillMoving = false;
                if (e.hasBg && e.bg.isAlive()) {
                    UnityEngine::Color next = lerpColor(e.bg->get_color(), e.targetBg, colorT);
                    if (colorDistSq(next, e.targetBg) <= kColorEpsSq) {
                        e.bg->set_color(e.targetBg);
                    } else {
                        e.bg->set_color(next);
                        stillMoving = true;
                    }
                }
                if (e.hasBorder && e.border.isAlive()) {
                    UnityEngine::Color next = lerpColor(e.border->get_color(), e.targetBorder, colorT);
                    if (colorDistSq(next, e.targetBorder) <= kColorEpsSq) {
                        e.border->set_color(e.targetBorder);
                    } else {
                        e.border->set_color(next);
                        stillMoving = true;
                    }
                }
                if (e.animateScale && e.scaleTarget.isAlive()) {
                    float cur = e.scaleTarget->get_localScale().x;
                    float next = cur + (e.targetScale - cur) * scaleT;
                    if (std::fabs(next - e.targetScale) <= kScaleEps) {
                        e.scaleTarget->set_localScale(UnityEngine::Vector3(e.targetScale, e.targetScale, 1.0f));
                    } else {
                        e.scaleTarget->set_localScale(UnityEngine::Vector3(next, next, 1.0f));
                        stillMoving = true;
                    }
                }

                if (!stillMoving) {
                    it = gVisualAnims.erase(it);
                } else {
                    ++it;
                }
            }
        }

        // 2. Toggle switch sliding thumb + track/border color transitions
        if (!gToggleAnims.empty()) {
            float slideT = 1.0f - std::exp(-22.0f * dt);
            float colorT = 1.0f - std::exp(-18.0f * dt);
            for (auto it = gToggleAnims.begin(); it != gToggleAnims.end();) {
                auto& e = *it;
                if (!e.owner.isAlive()) {
                    it = gToggleAnims.erase(it);
                    continue;
                }
                if (!e.owner->get_activeInHierarchy()) {
                    if (e.track.isAlive()) e.track->set_color(e.targetTrack);
                    if (e.border.isAlive()) e.border->set_color(e.targetBorder);
                    if (e.thumbRect.isAlive()) {
                        float x = e.offX + (e.onX - e.offX) * e.targetProgress;
                        e.thumbRect->set_anchoredPosition(UnityEngine::Vector2(x, 0.0f));
                        e.thumbRect->set_localScale(UnityEngine::Vector3(e.targetScale, e.targetScale, 1.0f));
                    }
                    it = gToggleAnims.erase(it);
                    continue;
                }

                bool moving = false;
                if (std::fabs(e.currentProgress - e.targetProgress) > 0.002f) {
                    e.currentProgress += (e.targetProgress - e.currentProgress) * slideT;
                    moving = true;
                } else {
                    e.currentProgress = e.targetProgress;
                }
                if (std::fabs(e.currentScale - e.targetScale) > 0.002f) {
                    e.currentScale += (e.targetScale - e.currentScale) * slideT;
                    moving = true;
                } else {
                    e.currentScale = e.targetScale;
                }
                if (e.thumbRect.isAlive()) {
                    float x = e.offX + (e.onX - e.offX) * e.currentProgress;
                    e.thumbRect->set_anchoredPosition(UnityEngine::Vector2(x, 0.0f));
                    e.thumbRect->set_localScale(UnityEngine::Vector3(e.currentScale, e.currentScale, 1.0f));
                }
                if (e.track.isAlive()) {
                    UnityEngine::Color next = lerpColor(e.track->get_color(), e.targetTrack, colorT);
                    if (colorDistSq(next, e.targetTrack) > 0.00001f) {
                        e.track->set_color(next);
                        moving = true;
                    } else {
                        e.track->set_color(e.targetTrack);
                    }
                }
                if (e.border.isAlive()) {
                    UnityEngine::Color next = lerpColor(e.border->get_color(), e.targetBorder, colorT);
                    if (colorDistSq(next, e.targetBorder) > 0.00001f) {
                        e.border->set_color(next);
                        moving = true;
                    } else {
                        e.border->set_color(e.targetBorder);
                    }
                }

                if (!moving) {
                    it = gToggleAnims.erase(it);
                } else {
                    ++it;
                }
            }
        }

        // 3. Slider knob scale animations
        if (!gScaleAnims.empty()) {
            float t = 1.0f - std::exp(-24.0f * dt);
            for (auto it = gScaleAnims.begin(); it != gScaleAnims.end();) {
                auto& e = *it;
                if (!e.owner.isAlive() || !e.target.isAlive()) {
                    it = gScaleAnims.erase(it);
                    continue;
                }
                if (!e.owner->get_activeInHierarchy() || std::fabs(e.currentScale - e.targetScale) <= 0.002f) {
                    e.target->set_localScale(UnityEngine::Vector3(e.targetScale, e.targetScale, 1.0f));
                    it = gScaleAnims.erase(it);
                    continue;
                }
                e.currentScale += (e.targetScale - e.currentScale) * t;
                e.target->set_localScale(UnityEngine::Vector3(e.currentScale, e.currentScale, 1.0f));
                ++it;
            }
        }

        // 4. Modal pop-in entrance animations (0.14s cubic ease-out)
        if (!gModalEntrances.empty()) {
            constexpr float kModalDuration = 0.14f;
            for (auto it = gModalEntrances.begin(); it != gModalEntrances.end();) {
                auto& e = *it;
                if (!e.overlayGo.isAlive()) {
                    it = gModalEntrances.erase(it);
                    continue;
                }
                e.elapsed += dt;
                float u = std::clamp(e.elapsed / kModalDuration, 0.0f, 1.0f);
                float inv = 1.0f - u;
                float eased = 1.0f - inv * inv * inv;
                if (e.backdrop.isAlive()) {
                    e.backdrop->set_color(UnityEngine::Color(
                        e.targetBackdrop.r, e.targetBackdrop.g, e.targetBackdrop.b, e.targetBackdrop.a * eased));
                }
                if (e.dialog.isAlive()) {
                    float s = 0.93f + (1.0f - 0.93f) * eased;
                    e.dialog->set_localScale(UnityEngine::Vector3(s, s, 1.0f));
                }
                if (u >= 1.0f) {
                    it = gModalEntrances.erase(it);
                } else {
                    ++it;
                }
            }
        }

        // 5. Smooth HMUI.ScrollView-faithful scroll areas (VR thumbstick + smooth easing + auto-height)
        if (!gScrollAreas.empty()) {
            float smoothT = 1.0f - std::exp(-kScrollSmoothRate * dt);
            bool queriedAxis = false;
            float stickY = 0.0f;

            for (size_t i = 0; i < gScrollAreas.size();) {
                auto ptr = gScrollAreas[i].lock();
                if (!ptr || !ptr->go.isAlive()) {
                    gScrollAreas.erase(gScrollAreas.begin() + static_cast<ptrdiff_t>(i));
                    continue;
                }
                ++i;

                if (!ptr->go->get_activeInHierarchy()) {
                    ptr->hovered = false;
                    continue;
                }

                syncScrollLayout(*ptr, false);

                if (!ptr->canScroll) continue;

                if (ptr->hovered) {
                    if (!queriedAxis) {
                        queriedAxis = true;
                        if (auto* helper = resolvePlatformHelper()) {
                            auto axis = helper->GetAnyJoystickMaxAxis();
                            stickY = axis.y;
                        }
                    }
                    if (std::fabs(stickY) > 0.04f) {
                        float maxScroll = getScrollableSize(*ptr);
                        ptr->destinationPos = std::clamp(ptr->destinationPos - stickY * dt * kJoystickScrollSpeed, 0.0f, maxScroll);
                        applyScrollVisuals(*ptr);
                    }
                }

                float diff = ptr->destinationPos - ptr->currentPos;
                if (std::fabs(diff) > 0.02f) {
                    ptr->currentPos += diff * smoothT;
                    if (std::fabs(ptr->destinationPos - ptr->currentPos) <= 0.04f) {
                        ptr->currentPos = ptr->destinationPos;
                    }
                    applyScrollVisuals(*ptr);
                }
            }
        }
    } catch (...) {
    }
}

void resetXcUiKit() noexcept {
    gVisualAnims.clear();
    gToggleAnims.clear();
    gScaleAnims.clear();
    gModalEntrances.clear();
    gScrollAreas.clear();
    gPlatformHelperOwner = nullptr;
    gPlatformHelper = nullptr;
    gLastPlatformLookupTime = -10.0f;
    XcUiAudio::reset();
    XcErrorPresenter::resetAll();
    XcTheme::clearBindings();
    XcAssets::reset();
}

}  // namespace xc::quest::ui
