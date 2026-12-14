#pragma once

#include <cstdint>
#include <functional>
#include <memory>
#include <string>
#include <string_view>
#include <vector>

#include "HMUI/CurvedTextMeshPro.hpp"
#include "HMUI/ImageView.hpp"
#include "HMUI/NoTransitionsButton.hpp"
#include "HMUI/ViewController.hpp"
#include "TMPro/TextAlignmentOptions.hpp"
#include "UnityEngine/Color.hpp"
#include "UnityEngine/GameObject.hpp"
#include "UnityEngine/RectTransform.hpp"
#include "UnityEngine/Sprite.hpp"
#include "UnityEngine/TextAnchor.hpp"
#include "UnityEngine/Transform.hpp"
#include "UnityEngine/UI/HorizontalLayoutGroup.hpp"
#include "UnityEngine/UI/LayoutElement.hpp"
#include "UnityEngine/UI/Slider.hpp"
#include "UnityEngine/UI/VerticalLayoutGroup.hpp"

#include "quest/bs_compat.hpp"
#include "quest/server_health.hpp"
#include "xc/core/error_gate.hpp"

namespace xc::quest::ui {

// ============================================================================
// 1. Spacing, Typography & Theme (1:1 parity with PC XC.UI.Theme)
// ============================================================================

inline constexpr float kSideScreenGutter = 18.0f;

namespace XcSpacing {
inline constexpr float Xs = 1.0f;
inline constexpr float Sm = 2.0f;
inline constexpr float Md = 3.0f;
inline constexpr float Lg = 4.0f;
inline constexpr float Xl = 6.0f;
}  // namespace XcSpacing

enum class XcTextStyle : uint8_t {
    Hero,
    Title,
    Subtitle,
    Label,
    Body,
    Caption,
};

enum class XcRadius : uint8_t {
    Sm,
    Md,
    Lg,
    Pill,
};

enum class XcScreenSide : uint8_t {
    Center,
    Left,
    Right,
};

enum class XcCardVariant : uint8_t {
    Canvas,
    Surface,
    Elevated,
    Outlined,
};

enum class XcButtonVariant : uint8_t {
    Primary,
    Secondary,
    Ghost,
    Danger,
    Success,
};

enum class XcButtonSize : uint8_t {
    Sm,
    Md,
    Lg,
};

enum class XcBadgeVariant : uint8_t {
    Neutral,
    Accent,
    Success,
    Warning,
    Danger,
    Info,
};

enum class XcIconId : uint8_t {
    None = 0,
    Check,
    Close,
    ChevronLeft,
    ChevronRight,
    ChevronUp,
    ChevronDown,
    Plus,
    Minus,
    Gear,
    Play,
    Search,
    Lock,
    Unlock,
    Crown,
    User,
    Users,
    Mic,
    MicOff,
    Info,
    Warning,
    Gamepad,
    Palette,
    Keyboard,
    Trash,
    Copy,
    Sliders,
    Shield,
    Meta,
    Steam,
    Eye,
    Download,
    Refresh,
    Star,
    // Native game icons (with procedural fallback)
    ModNoFail,
    ModFasterSong,
    ModSlowerSong,
    ModSuperFastSong,
    ModDisappearingArrows,
    ModGhostNotes,
    ModNoBombs,
    ModNoWalls,
    ModStrictAngles,
    ModSmallNotes,
    ModProMode,
    ModOneLife,
    ModFourLives,
    ModNoArrows,
    ModZenMode,
    StatDuration,
    StatBpm,
    StatNps,
    StatNotes,
    StatBombs,
    StatObstacles,
    StatNjs,
};

struct XcPalette {
    std::string id;
    std::string name;
    UnityEngine::Color canvas;
    UnityEngine::Color surface;
    UnityEngine::Color surfaceElevated;
    UnityEngine::Color controlBg;
    UnityEngine::Color controlHover;
    UnityEngine::Color controlPressed;
    UnityEngine::Color border;
    UnityEngine::Color borderHighlight;
    UnityEngine::Color accentPrimary;
    UnityEngine::Color accentSecondary;
    UnityEngine::Color textPrimary;
    UnityEngine::Color textSecondary;
    UnityEngine::Color textMuted;
    UnityEngine::Color success;
    UnityEngine::Color warning;
    UnityEngine::Color danger;
    UnityEngine::Color info;
    UnityEngine::Color overlayDim;
};

using XcColorSelector = std::function<UnityEngine::Color(const XcPalette&)>;

UnityEngine::Color hexColor(uint32_t rgba) noexcept;
UnityEngine::Color withAlpha(UnityEngine::Color c, float alpha) noexcept;
float fontSizeFor(XcTextStyle style) noexcept;

namespace XcTheme {
const std::vector<XcPalette>& presets() noexcept;
const XcPalette& find(const std::string& idOrName) noexcept;
const XcPalette& current() noexcept;
void setTheme(const std::string& idOrName) noexcept;
/// Registers a theme callback bound to `owner` (auto-pruned when `owner` is destroyed). Invokes immediately.
void bind(UnityEngine::GameObject* owner, std::function<void(const XcPalette&)> fn) noexcept;
void clearBindings() noexcept;
}  // namespace XcTheme

// ============================================================================
// 2. Procedural SDF Assets & Native Game Icon Cache
// ============================================================================

namespace XcAssets {
UnityEngine::Material* noGlowMaterial() noexcept;
UnityEngine::Sprite* whiteSquare() noexcept;
UnityEngine::Sprite* circleSprite() noexcept;
UnityEngine::Sprite* filledRect(XcRadius radius) noexcept;
UnityEngine::Sprite* outlineRect(XcRadius radius) noexcept;
UnityEngine::Sprite* icon(XcIconId id) noexcept;
void reset() noexcept;
}  // namespace XcAssets

// ============================================================================
// 2b. Native Beat Saber UI Audio (1:1 parity with PC XC.UI.Core.XcUiAudio)
// ============================================================================

namespace XcUiAudio {
/// Plays Beat Saber's native UI button click sound via BasicUIAudioManager / Signal.
void playClick() noexcept;
/// Plays a subtle, rate-limited high-pitched tick when hovering an interactive control.
void playHover() noexcept;
/// Plays a gentle pitch-scaled micro-tick as a slider steps.
void playSliderTick(float normalizedValue) noexcept;
/// Releases cached Unity audio references on game restart.
void reset() noexcept;
}  // namespace XcUiAudio

// ============================================================================
// 3. Low-Level Helpers
// ============================================================================

/// Creates or returns the full-bleed XC.UI root RectTransform on a ViewController,
/// automatically applying `kSideScreenGutter` on Left/Right screens.
UnityEngine::RectTransform* createViewRoot(HMUI::ViewController* vc,
                                           XcScreenSide side = XcScreenSide::Center,
                                           float paddingH = 2.0f,
                                           float paddingV = 2.0f,
                                           float spacing = 1.8f) noexcept;

void setLayoutSize(UnityEngine::GameObject* go,
                   float minW = -1.0f, float prefW = -1.0f, float flexW = -1.0f,
                   float minH = -1.0f, float prefH = -1.0f, float flexH = -1.0f) noexcept;

void stretchToParent(UnityEngine::RectTransform* rt,
                     float padL = 0.0f, float padB = 0.0f, float padR = 0.0f, float padT = 0.0f) noexcept;

/// Attaches or updates a native Beat Saber HoverHint tooltip on `target`.
void setTooltip(UnityEngine::GameObject* target, const std::string& text) noexcept;

/// Sanitizes any text for Beat Saber's Teko SDF font (replaces missing glyphs `●`/`·`/`…` with crisp ASCII).
std::string sanitizeTekoText(std::string_view input);

// ============================================================================
// 4. Layout & Display Components
// ============================================================================

UnityEngine::RectTransform* createVStack(UnityEngine::Transform* parent,
                                         const char* name = "XcVStack",
                                         float spacing = 1.8f,
                                         int padH = 0,
                                         int padV = 0,
                                         UnityEngine::TextAnchor align = UnityEngine::TextAnchor::UpperLeft,
                                         bool expandWidth = true,
                                         bool expandHeight = false) noexcept;

UnityEngine::RectTransform* createHStack(UnityEngine::Transform* parent,
                                         const char* name = "XcHStack",
                                         float spacing = 1.8f,
                                         int padH = 0,
                                         int padV = 0,
                                         UnityEngine::TextAnchor align = UnityEngine::TextAnchor::MiddleLeft,
                                         bool expandWidth = false,
                                         bool expandHeight = false) noexcept;

UnityEngine::GameObject* createSpacer(UnityEngine::Transform* parent, float flexW = 1.0f, float flexH = 0.0f) noexcept;

UnityEngine::GameObject* createDivider(UnityEngine::Transform* parent, float thickness = 0.35f) noexcept;

struct XcCardHandle {
    SafePtrUnity<UnityEngine::GameObject> go;
    SafePtrUnity<UnityEngine::RectTransform> rect;
    SafePtrUnity<HMUI::ImageView> bg;
    SafePtrUnity<HMUI::ImageView> border;
    SafePtrUnity<UnityEngine::UI::VerticalLayoutGroup> vlg;
};

XcCardHandle createCard(UnityEngine::Transform* parent,
                        XcCardVariant variant = XcCardVariant::Surface,
                        XcRadius radius = XcRadius::Md,
                        int padH = 3,
                        int padV = 2,
                        float spacing = 1.5f,
                        const char* name = "XcCard") noexcept;

/// Adds a standard card header row (optional icon + title + optional trailing element slot).
UnityEngine::RectTransform* createCardHeader(UnityEngine::Transform* parent,
                                             const std::string& title,
                                             XcIconId icon = XcIconId::None,
                                             XcTextStyle style = XcTextStyle::Subtitle) noexcept;

HMUI::CurvedTextMeshPro* createText(UnityEngine::Transform* parent,
                                    const std::string& text,
                                    XcTextStyle style = XcTextStyle::Body,
                                    TMPro::TextAlignmentOptions align = TMPro::TextAlignmentOptions::MidlineLeft,
                                    XcColorSelector colorSel = nullptr,
                                    bool wrap = false,
                                    bool bold = false) noexcept;

HMUI::ImageView* createIcon(UnityEngine::Transform* parent,
                            XcIconId id,
                            float size = 3.6f,
                            XcColorSelector colorSel = nullptr) noexcept;

struct XcBadgeHandle {
    SafePtrUnity<UnityEngine::GameObject> go;
    SafePtrUnity<HMUI::ImageView> bg;
    SafePtrUnity<HMUI::ImageView> border;
    SafePtrUnity<HMUI::ImageView> dot;
    SafePtrUnity<HMUI::CurvedTextMeshPro> label;
    XcBadgeVariant variant = XcBadgeVariant::Neutral;
    bool showDot = false;

    void set(const std::string& text, XcBadgeVariant newVariant) noexcept;
    void setTooltip(const std::string& tip) noexcept;
};

std::shared_ptr<XcBadgeHandle> createBadge(UnityEngine::Transform* parent,
                                           const std::string& text,
                                           XcBadgeVariant variant = XcBadgeVariant::Neutral,
                                           bool showDot = false) noexcept;

struct XcProgressBarHandle {
    SafePtrUnity<UnityEngine::GameObject> go;
    SafePtrUnity<HMUI::ImageView> fill;
    SafePtrUnity<UnityEngine::RectTransform> fillRect;
    void setProgress(float ratio) noexcept;
};

std::shared_ptr<XcProgressBarHandle> createProgressBar(UnityEngine::Transform* parent, float height = 1.4f) noexcept;

// ============================================================================
// 5. Interactive Controls
// ============================================================================

struct XcButtonHandle {
    SafePtrUnity<UnityEngine::GameObject> go;
    SafePtrUnity<UnityEngine::RectTransform> rect;
    SafePtrUnity<HMUI::NoTransitionsButton> button;
    SafePtrUnity<HMUI::ImageView> bg;
    SafePtrUnity<HMUI::ImageView> border;
    SafePtrUnity<HMUI::ImageView> iconImg;
    SafePtrUnity<HMUI::CurvedTextMeshPro> label;
    SafePtrUnity<UnityEngine::UI::HorizontalLayoutGroup> layoutGroup;
    int basePadH = 3;
    XcButtonVariant variant = XcButtonVariant::Secondary;
    bool hovered = false;
    bool pressed = false;
    bool interactable = true;

    void setText(const std::string& text) noexcept;
    void setIcon(XcIconId id) noexcept;
    void setVariant(XcButtonVariant v) noexcept;
    void setInteractable(bool enabled) noexcept;
    void setTooltip(const std::string& tip) noexcept;
    void refreshColors(bool instant = false) noexcept;
};

std::shared_ptr<XcButtonHandle> createButton(UnityEngine::Transform* parent,
                                             const std::string& label,
                                             XcButtonVariant variant = XcButtonVariant::Secondary,
                                             XcButtonSize size = XcButtonSize::Md,
                                             XcIconId icon = XcIconId::None,
                                             std::function<void()> onClick = nullptr) noexcept;

struct XcSegmentedTabsHandle {
    SafePtrUnity<UnityEngine::GameObject> go;
    std::vector<std::shared_ptr<XcButtonHandle>> tabs;
    int selectedIndex = 0;
    std::function<void(int)> onSelect;

    void select(int idx, bool notify = true) noexcept;
    void refreshVisuals() noexcept;
};

std::shared_ptr<XcSegmentedTabsHandle> createSegmentedTabs(UnityEngine::Transform* parent,
                                                           const std::vector<std::string>& labels,
                                                           int initialIndex,
                                                           std::function<void(int)> onSelect) noexcept;

struct XcToggleHandle {
    SafePtrUnity<UnityEngine::GameObject> go;
    SafePtrUnity<HMUI::NoTransitionsButton> button;
    SafePtrUnity<HMUI::ImageView> track;
    SafePtrUnity<HMUI::ImageView> border;
    SafePtrUnity<UnityEngine::RectTransform> thumbRect;
    SafePtrUnity<HMUI::ImageView> thumbImg;
    bool value = false;
    bool hovered = false;
    bool pressed = false;
    bool interactable = true;
    std::function<void(bool)> onChange;

    void setValue(bool v, bool notify = false) noexcept;
    void setInteractable(bool enabled) noexcept;
    void refreshVisuals(bool instant = false) noexcept;
};

std::shared_ptr<XcToggleHandle> createToggle(UnityEngine::Transform* parent,
                                             bool initialValue,
                                             std::function<void(bool)> onChange) noexcept;

struct XcSliderHandle {
    SafePtrUnity<UnityEngine::GameObject> go;
    SafePtrUnity<UnityEngine::UI::Slider> slider;
    SafePtrUnity<HMUI::ImageView> fillImg;
    SafePtrUnity<UnityEngine::RectTransform> handleRect;
    SafePtrUnity<HMUI::CurvedTextMeshPro> valueText;
    std::shared_ptr<XcButtonHandle> minusBtn;
    std::shared_ptr<XcButtonHandle> plusBtn;
    float minVal = 0.0f;
    float maxVal = 1.0f;
    float step = 0.1f;
    float value = 0.0f;
    bool hovered = false;
    bool interactable = true;
    bool syncing = false;
    std::function<std::string(float)> formatter;
    std::function<void(float)> onChange;

    void setValue(float v, bool notify = false) noexcept;
    void setInteractable(bool enabled) noexcept;
};

std::shared_ptr<XcSliderHandle> createSlider(UnityEngine::Transform* parent,
                                             float minVal,
                                             float maxVal,
                                             float step,
                                             float initialValue,
                                             std::function<std::string(float)> formatter,
                                             std::function<void(float)> onChange) noexcept;

struct XcChoiceHandle {
    SafePtrUnity<UnityEngine::GameObject> go;
    SafePtrUnity<HMUI::CurvedTextMeshPro> valueText;
    std::shared_ptr<XcButtonHandle> prevBtn;
    std::shared_ptr<XcButtonHandle> nextBtn;
    std::vector<std::string> options;
    int index = 0;
    bool interactable = true;
    std::function<void(int)> onChange;

    void setOptions(const std::vector<std::string>& opts, int idx = 0) noexcept;
    void setIndex(int idx, bool notify = false) noexcept;
    void setInteractable(bool enabled) noexcept;
    void refreshVisuals() noexcept;
};

std::shared_ptr<XcChoiceHandle> createChoice(UnityEngine::Transform* parent,
                                             const std::vector<std::string>& options,
                                             int initialIndex,
                                             std::function<void(int)> onChange) noexcept;

struct XcTextInputHandle {
    SafePtrUnity<UnityEngine::GameObject> go;
    SafePtrUnity<HMUI::NoTransitionsButton> button;
    SafePtrUnity<HMUI::ImageView> bg;
    SafePtrUnity<HMUI::ImageView> border;
    SafePtrUnity<HMUI::CurvedTextMeshPro> valueText;
    std::string value;
    std::string placeholder;
    std::string modalTitle;
    bool hovered = false;
    bool pressed = false;
    bool interactable = true;
    bool uppercaseOnly = false;
    int maxLength = 128;
    std::function<void(const std::string&)> onCommit;

    void setValue(const std::string& v) noexcept;
    void setInteractable(bool enabled) noexcept;
    void refreshVisuals(bool instant = false) noexcept;
};

std::shared_ptr<XcTextInputHandle> createTextInput(UnityEngine::Transform* parent,
                                                   UnityEngine::Transform* modalHostRoot,
                                                   const std::string& placeholder,
                                                   const std::string& initialValue,
                                                   const std::string& modalTitle,
                                                   std::function<void(const std::string&)> onCommit,
                                                   bool uppercaseOnly = false,
                                                   int maxLength = 128) noexcept;

// ============================================================================
// 6. Strict 50:50 Auto-Wrapping Setting Row, Auto-Height ScrollArea & Table
// ============================================================================

/// Creates a strict 50:50 setting row with multi-line wrapped description (zero truncation!).
/// Returns the right-hand control container Transform (place Toggle/Slider/Choice/Input inside it).
UnityEngine::RectTransform* createSettingRow(UnityEngine::Transform* parent,
                                             const std::string& label,
                                             const std::string& description = "") noexcept;

struct XcScrollAreaHandle {
    SafePtrUnity<UnityEngine::GameObject> go;
    SafePtrUnity<UnityEngine::RectTransform> rect;
    SafePtrUnity<UnityEngine::RectTransform> viewport;
    SafePtrUnity<UnityEngine::RectTransform> content;
    SafePtrUnity<UnityEngine::GameObject> railObj;
    SafePtrUnity<UnityEngine::RectTransform> railThumb;
    std::shared_ptr<XcButtonHandle> upBtn;
    std::shared_ptr<XcButtonHandle> downBtn;
    float maxHeight = 52.0f;
    bool autoHeight = true;
    bool railVisible = false;
    bool canScroll = false;
    bool hovered = false;
    float currentPos = 0.0f;
    float destinationPos = 0.0f;
    float lastContentH = -1.0f;
    float lastViewportW = -1.0f;
    float lastViewportH = -1.0f;

    /// Smoothly steps by ~1 row (-1 = up, +1 = down), matching PC XcSmoothScrollDriver.
    void pageStep(int direction) noexcept;
    /// Smoothly scrolls by delta units (+ = up, - = down).
    void scrollBy(float deltaPixels) noexcept;
    void scrollToTop(bool animated = false) noexcept;
    /// Recomputes content height, adjusts auto-height, and updates rail & thumb indicator cleanly.
    void refreshLayout() noexcept;
};

std::shared_ptr<XcScrollAreaHandle> createScrollArea(UnityEngine::Transform* parent,
                                                     float maxHeight = 52.0f,
                                                     bool autoHeight = true,
                                                     float spacing = 1.6f,
                                                     int padH = 2,
                                                     int padV = 1) noexcept;

struct XcTableColumn {
    std::string title;
    float flexWeight = 1.0f;
    TMPro::TextAlignmentOptions align = TMPro::TextAlignmentOptions::MidlineLeft;
    float fixedWidth = 0.0f;
};

struct XcTableHandle {
    SafePtrUnity<UnityEngine::GameObject> go;
    std::shared_ptr<XcScrollAreaHandle> scroll;
    SafePtrUnity<UnityEngine::GameObject> emptyObj;
    SafePtrUnity<HMUI::CurvedTextMeshPro> emptyText;
    std::vector<XcTableColumn> columns;

    void clearRows() noexcept;
    /// Adds a clickable/non-clickable row returning the column container RectTransforms.
    std::vector<UnityEngine::RectTransform*> addRow(float rowHeight = 7.4f,
                                                    std::function<void()> onClick = nullptr,
                                                    bool highlighted = false) noexcept;
    void setEmptyMessage(const std::string& msg) noexcept;
    void finalizeRows(bool hasRows) noexcept;
};

std::shared_ptr<XcTableHandle> createTable(UnityEngine::Transform* parent,
                                           const std::vector<XcTableColumn>& columns,
                                           const std::string& emptyMessage,
                                           float maxBodyHeight = 46.0f) noexcept;

// ============================================================================
// 7. Live Server Health Strip (REST + ENet Dots + Hoverable Info Icon)
// ============================================================================

struct XcServerHealthStripHandle {
    SafePtrUnity<UnityEngine::GameObject> go;
    std::shared_ptr<XcBadgeHandle> restBadge;
    std::shared_ptr<XcBadgeHandle> enetBadge;
    SafePtrUnity<UnityEngine::GameObject> infoHit;
    uint64_t listenerId = 0;

    void update(const ServerHealthSnapshot& snap) noexcept;
    /// Subscribes to ServerHealthMonitor updates (auto-detaches if destroyed).
    void bindLive() noexcept;
    void unbindLive() noexcept;
};

std::shared_ptr<XcServerHealthStripHandle> createServerHealthStrip(
    UnityEngine::Transform* parent,
    const std::string& customTooltip = "") noexcept;

// ============================================================================
// 8. Overlays: Modal, Confirm, Error Modal, VR Keyboard (QWERTZ/QWERTY + !?#)
// ============================================================================

struct XcModalHandle {
    SafePtrUnity<UnityEngine::GameObject> overlayGo;
    SafePtrUnity<UnityEngine::RectTransform> body;
    SafePtrUnity<UnityEngine::RectTransform> footer;
    std::function<void()> onDismiss;

    void close() noexcept;
};

std::shared_ptr<XcModalHandle> createModal(UnityEngine::Transform* hostRoot,
                                           const std::string& title,
                                           float width = 76.0f,
                                           XcIconId icon = XcIconId::None,
                                           bool closeOnBackdropClick = true,
                                           std::function<void()> onDismiss = nullptr) noexcept;

std::shared_ptr<XcModalHandle> showConfirmDialog(UnityEngine::Transform* hostRoot,
                                                 const std::string& title,
                                                 const std::string& message,
                                                 const std::string& confirmLabel,
                                                 std::function<void()> onConfirm,
                                                 bool destructive = false,
                                                 const std::string& cancelLabel = "Cancel") noexcept;

std::shared_ptr<XcModalHandle> showErrorModal(UnityEngine::Transform* hostRoot,
                                              const xc::core::XcErrorNotice& notice,
                                              std::function<void()> onDismiss = nullptr,
                                              const std::string& dismissLabel = "OK") noexcept;

std::shared_ptr<XcModalHandle> showKeyboardModal(UnityEngine::Transform* hostRoot,
                                                 const std::string& title,
                                                 const std::string& initialValue,
                                                 const std::string& placeholder,
                                                 std::function<void(const std::string&)> onSubmit,
                                                 bool uppercaseOnly = false,
                                                 int maxLength = 128) noexcept;

// ============================================================================
// 9. Global Anti-Spam Error Presenter (wraps xc::core::XcErrorGate)
// ============================================================================

namespace XcErrorPresenter {
/// Updates the active XC root transform used to present error modals.
void setActiveHostRoot(UnityEngine::Transform* root) noexcept;
/// Marks whether the player is currently inside a song (queues critical errors until back in menu).
void setInGameplay(bool inGameplay) noexcept;
/// Thread-safe: reports a structured error notice through the anti-spam gate.
void report(const xc::core::XcErrorNotice& notice) noexcept;
/// Resets cooldowns (call on clean room join / reconnect).
void resetCooldowns() noexcept;
/// Resets presenter state cleanly on game restart.
void resetAll() noexcept;
}  // namespace XcErrorPresenter

/// Drives zero-idle-cost XC.UI animations and smooth HMUI-style VR thumbstick scrolling (call per-frame on main thread).
void tickXcUiKitMainThread() noexcept;

/// Clears all XC.UI assets, audio handles, active animations, theme bindings, and error presenter handles on game restart.
void resetXcUiKit() noexcept;

}  // namespace xc::quest::ui
