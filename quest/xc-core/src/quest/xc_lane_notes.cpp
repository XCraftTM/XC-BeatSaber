#include "quest/xc_lane_notes.hpp"

#include <algorithm>
#include <array>
#include <cmath>
#include <exception>
#include <limits>
#include <string>
#include <unordered_set>

#include "GlobalNamespace/BeatmapDataItem.hpp"
#include "GlobalNamespace/ColorNoteVisuals.hpp"
#include "GlobalNamespace/ColorType.hpp"
#include "GlobalNamespace/MaterialPropertyBlockController.hpp"
#include "GlobalNamespace/NoteCutDirection.hpp"
#include "GlobalNamespace/NoteCutDirectionExtensions.hpp"
#include "GlobalNamespace/NoteData.hpp"
#include "GlobalNamespace/NoteLineLayer.hpp"
#include "GlobalNamespace/ObstacleController.hpp"
#include "GlobalNamespace/ObstacleData.hpp"
#include "GlobalNamespace/ParametricBoxFakeGlowController.hpp"
#include "GlobalNamespace/ParametricBoxFrameController.hpp"
#include "GlobalNamespace/StretchableObstacle.hpp"
#include "System/Collections/Generic/LinkedListNode_1.hpp"
#include "System/Collections/Generic/LinkedList_1.hpp"
#include "UnityEngine/Collider.hpp"
#include "UnityEngine/Matrix4x4.hpp"
#include "UnityEngine/Mesh.hpp"
#include "UnityEngine/MeshFilter.hpp"
#include "UnityEngine/MonoBehaviour.hpp"
#include "UnityEngine/Object.hpp"
#include "UnityEngine/PrimitiveType.hpp"
#include "UnityEngine/Quaternion.hpp"
#include "UnityEngine/Renderer.hpp"
#include "UnityEngine/Rendering/ShadowCastingMode.hpp"
#include "UnityEngine/Resources.hpp"
#include "UnityEngine/SceneManagement/Scene.hpp"
#include "UnityEngine/Shader.hpp"
#include "UnityEngine/Time.hpp"
#include "UnityEngine/Vector3.hpp"
#include "UnityEngine/Vector4.hpp"
#include "quest/bs_compat.hpp"
#include "bsml/shared/Helpers/getters.hpp"
#include "custom-types/shared/delegate.hpp"
#include "paper2_scotland2/shared/logger.hpp"

namespace xc::quest {
namespace {

constexpr auto LLog = Paper::ConstLoggerContext("XC.LaneNotes");

// PC PlayerLane.cs constants (1:1).
constexpr float kRailStartMetres = 0.5f;
constexpr float kRailLengthMetres = 16.0f;
constexpr float kRailWidthMetres = 2.4f;
constexpr float kRailEdgeWidthMetres = 0.07f;
constexpr float kRailFloorHeightMetres = 0.01f;
constexpr float kFlashSec = 0.35f;

constexpr UnityEngine::Color kEdgeColor{0.0f, 0.55f, 0.8f, 0.25f};
constexpr UnityEngine::Color kMissColor{1.0f, 0.1f, 0.1f, 0.8f};
constexpr UnityEngine::Color kLeftHitColor{0.9f, 0.25f, 0.3f, 0.6f};
constexpr UnityEngine::Color kRightHitColor{0.2f, 0.5f, 1.0f, 0.6f};

// PC LaneNotes.cs constants (1:1).
constexpr float kLineSpacingMetres = 0.6f;
constexpr float kLayerSpacingMetres = 0.55f;
constexpr float kBottomMetres = 0.5f;
constexpr float kSpeedMetresPerSec = 10.0f;
constexpr float kHitZMetres = 0.9f;
constexpr float kFarZMetres = 16.0f;
constexpr float kPastZMetres = -1.5f;
constexpr float kFallbackSizeMetres = 0.4f;
constexpr float kVanishSec = 0.12f;
constexpr float kUnknownAfterSec = 0.5f;
constexpr float kTimeMatchSec = 0.05f;
constexpr float kFallbackGlow = 0.5f;
constexpr float kWallGlow = 0.15f;
constexpr UnityEngine::Color kMistakeColor{1.0f, 0.1f, 0.1f, 0.8f};
constexpr UnityEngine::Color kFallbackBombColor{0.25f, 0.25f, 0.28f, 0.1f};
constexpr size_t kMaxResultsKept = 512;
constexpr size_t kTrimmedResultsCount = 256;
constexpr float kBackwardSeekThresholdSec = 0.05f;

constexpr const char* kGlyphPrefix = "Glyph:";

template <typename T>
inline T* safeUnityPtr(UnityW<T> w) noexcept {
    return w ? w.ptr() : nullptr;
}

const char* kindName(LaneNoteKind kind) noexcept {
    switch (kind) {
        case LaneNoteKind::Arrow: return "Arrow";
        case LaneNoteKind::Dot: return "Dot";
        case LaneNoteKind::Bomb: return "Bomb";
    }
    return "Note";
}

UnityEngine::Material* createSharedFallbackMaterial() noexcept {
    try {
        static constexpr std::array<const char*, 5> kShaders{
            "Custom/SimpleLit", "Custom/Glowing", "Unlit/Color", "Sprites/Default", "UI/Default"};
        for (const char* name : kShaders) {
            if (auto* shader = safeUnityPtr(UnityEngine::Shader::Find(name))) {
                auto* mat = UnityEngine::Material::New_ctor(shader);
                if (mat) return mat;
            }
        }
        if (auto* uiMat = BSML::Helpers::GetUINoGlowMat()) {
            auto* mat = UnityEngine::Material::New_ctor(uiMat);
            if (mat) return mat;
        }
    } catch (...) {
    }
    return nullptr;
}

void createRailPart(UnityEngine::Transform* parent,
                    const char* name,
                    UnityEngine::Vector3 size,
                    UnityEngine::Vector3 localPos,
                    UnityEngine::Material* mat) noexcept {
    try {
        auto* part = safeUnityPtr(UnityEngine::GameObject::CreatePrimitive(UnityEngine::PrimitiveType::Cube));
        if (!part) return;
        part->set_name(name);
        if (auto* col = part->GetComponent<UnityEngine::Collider*>()) {
            UnityEngine::Object::Destroy(col);
        }
        if (auto* tf = safeUnityPtr(part->get_transform())) {
            tf->SetParent(parent, false);
            tf->set_localScale(size);
            tf->set_localPosition(localPos);
            tf->set_localRotation(UnityEngine::Quaternion::get_identity());
        }
        if (auto* renderer = part->GetComponent<UnityEngine::Renderer*>()) {
            if (mat) {
                renderer->set_sharedMaterial(mat);
            }
        }
    } catch (...) {
    }
}

}  // namespace

// ============================================================================
// LaneNoteVisual
// ============================================================================

void LaneNoteVisual::setColor(UnityEngine::Color color) noexcept {
    try {
        if (!propertyBlock) return;
        auto* block = propertyBlock.ptr();
        for (auto& r : colorRenderers) {
            if (!r.isAlive()) continue;
            r->GetPropertyBlock(block);
            // Unity IL2CPP stripped MaterialPropertyBlock::HasColor on 1.40.8 Quest;
            // unset Color properties return (0, 0, 0, 0), whereas Beat Saber note MPBs carry RGB > 0
            // (with bloom alpha often 0..1), so preserve alpha whenever any component is non-zero.
            const auto existing = block->GetColor(colorPropId);
            const bool hasColor = (existing.r != 0.0f || existing.g != 0.0f ||
                                   existing.b != 0.0f || existing.a != 0.0f);
            const float alpha = hasColor ? existing.a : 1.0f;
            block->SetColor(colorPropId, UnityEngine::Color(color.r, color.g, color.b, alpha));
            r->SetPropertyBlock(block);
        }
    } catch (...) {
    }
}

void LaneWallVisual::setLayout(float width,
                               float height,
                               float length,
                               UnityEngine::Color color,
                               float manualUvOffset) noexcept {
    try {
        if (!stretchable.isAlive()) return;
        if (!initialized ||
            std::abs(width - lastWidth) > 0.001f ||
            std::abs(height - lastHeight) > 0.001f) {
            stretchable->SetAllProperties(width, height, length, color, manualUvOffset);
            initialized = true;
            lastWidth = width;
            lastHeight = height;
            lastLength = length;
            lastOffset = manualUvOffset;
        } else if (std::abs(length - lastLength) > 0.002f ||
                   std::abs(manualUvOffset - lastOffset) > 0.002f) {
            stretchable->SetSizeAndOffset(width, height, length, manualUvOffset);
            lastLength = length;
            lastOffset = manualUvOffset;
        }
    } catch (...) {
    }
}

// ============================================================================
// QuestLaneNoteSource
// ============================================================================

void QuestLaneNoteSource::beginGameplay(GlobalNamespace::IReadonlyBeatmapData* beatmap,
                                        GlobalNamespace::ColorManager* colorManager,
                                        GlobalNamespace::BeatmapObjectManager* objManager) noexcept {
    endGameplay();

    try {
        aliveSentinel_ = std::make_shared<bool>(true);
        colorPropId_ = UnityEngine::Shader::PropertyToID("_Color");
        cutoutPropId_ = UnityEngine::Shader::PropertyToID("_Cutout");

        if (colorManager) {
            colorManager_ = colorManager;
        }
        if (objManager) {
            objManager_ = objManager;
        }

        if (auto* mat = createSharedFallbackMaterial()) {
            fallbackMaterial_ = mat;
        }

        if (beatmap) {
            auto* items = beatmap->get_allBeatmapDataItems();
            if (items) {
                for (auto* node = items->get_First(); node != nullptr; node = node->get_Next()) {
                    auto* item = node->get_Value();
                    if (!item) continue;

                    if (auto noteOpt = il2cpp_utils::try_cast<GlobalNamespace::NoteData>(item);
                        noteOpt.has_value() && noteOpt.value()) {
                        auto* n = noteOpt.value();
                        const auto gameplayType = n->get_gameplayType();
                        if (gameplayType == GlobalNamespace::NoteData_GameplayType::BurstSliderElement) {
                            continue;
                        }

                        LaneNote ln;
                        ln.note.noteTimeSec = n->get_time();
                        ln.note.lineIndex = static_cast<uint8_t>(std::clamp(n->get_lineIndex(), 0, 255));
                        ln.note.lineLayer = static_cast<uint8_t>(
                            std::clamp(static_cast<int>(n->get_noteLineLayer()), 0, 255));
                        const bool isBomb = (gameplayType == GlobalNamespace::NoteData_GameplayType::Bomb);
                        ln.note.color = isBomb
                                            ? static_cast<uint8_t>(255)
                                            : static_cast<uint8_t>(
                                                  std::clamp(static_cast<int>(n->get_colorType()), 0, 255));
                        ln.note.result = xc::protocol::NoteResult::GoodCut;

                        const auto cutDir = n->get_cutDirection();
                        ln.rotationDeg = GlobalNamespace::NoteCutDirectionExtensions::RotationAngle(cutDir) +
                                         n->get_cutDirectionAngleOffset();
                        if (isBomb) {
                            ln.kind = LaneNoteKind::Bomb;
                        } else if (cutDir == GlobalNamespace::NoteCutDirection::Any ||
                                   cutDir == GlobalNamespace::NoteCutDirection::None) {
                            ln.kind = LaneNoteKind::Dot;
                        } else {
                            ln.kind = LaneNoteKind::Arrow;
                        }
                        notes_.push_back(ln);
                    } else if (auto obsOpt = il2cpp_utils::try_cast<GlobalNamespace::ObstacleData>(item);
                               obsOpt.has_value() && obsOpt.value()) {
                        auto* o = obsOpt.value();
                        LaneWall w;
                        w.timeSec = o->get_time();
                        w.durationSec = o->get_duration();
                        w.lineIndex = o->get_lineIndex();
                        w.width = o->get_width();
                        w.lineLayer = static_cast<int32_t>(o->get_lineLayer());
                        w.height = o->get_height();
                        walls_.push_back(w);
                    }
                }
            }
        }

        std::stable_sort(notes_.begin(), notes_.end(),
                         [](const LaneNote& a, const LaneNote& b) { return a.note.noteTimeSec < b.note.noteTimeSec; });
        std::stable_sort(walls_.begin(), walls_.end(),
                         [](const LaneWall& a, const LaneWall& b) { return a.timeSec < b.timeSec; });

        tryCaptureWallTemplateFromPool();

        if (objManager_) {
            std::weak_ptr<bool> weakAlive = aliveSentinel_;
            auto* del = custom_types::MakeDelegate<System::Action_1<UnityW<GlobalNamespace::NoteController>>*>(
                std::function<void(UnityW<GlobalNamespace::NoteController>)>(
                    [this, weakAlive](UnityW<GlobalNamespace::NoteController> noteW) {
                        if (weakAlive.expired()) return;
                        if (auto* note = safeUnityPtr(noteW)) {
                            onNoteStartedJump(note);
                        }
                    }));
            noteJumpDelegate_ = del;
            objManager_->add_noteDidStartJumpEvent(del);

            if (!hasWallTemplate()) {
                auto* obsDel = custom_types::MakeDelegate<System::Action_1<UnityW<GlobalNamespace::ObstacleController>>*>(
                    std::function<void(UnityW<GlobalNamespace::ObstacleController>)>(
                        [this, weakAlive](UnityW<GlobalNamespace::ObstacleController> obsW) {
                            if (weakAlive.expired()) return;
                            if (auto* obs = safeUnityPtr(obsW)) {
                                onObstacleSpawned(obs);
                            }
                        }));
                obstacleSpawnDelegate_ = obsDel;
                objManager_->add_obstacleWasSpawnedEvent(obsDel);
            }
        }

        ready_ = true;
        LLog.info("LaneNoteSource ready: {} notes, {} walls (wallTemplate={}).",
                  notes_.size(), walls_.size(), hasWallTemplate());
    } catch (const std::exception& e) {
        LLog.warn("LaneNoteSource::beginGameplay failed: {}", e.what());
        endGameplay();
    } catch (...) {
        endGameplay();
    }
}

void QuestLaneNoteSource::endGameplay() noexcept {
    ready_ = false;
    aliveSentinel_.reset();
    unsubscribeJumpEvent();
    unsubscribeObstacleEvent();
    objManager_.clear();
    colorManager_.clear();

    for (auto& entry : templates_) {
        entry.blocks.clear();
        entry.root.clear();
    }
    wallTemplate_.clear();

    try {
        if (templateRoot_.isAlive()) {
            UnityEngine::Object::Destroy(templateRoot_.ptr());
        }
    } catch (...) {
    }
    templateRoot_.clear();

    try {
        if (fallbackMaterial_.isAlive()) {
            UnityEngine::Object::Destroy(fallbackMaterial_.ptr());
        }
    } catch (...) {
    }
    fallbackMaterial_.clear();

    notes_.clear();
    walls_.clear();
}

void QuestLaneNoteSource::unsubscribeJumpEvent() noexcept {
    try {
        if (objManager_ && noteJumpDelegate_) {
            objManager_->remove_noteDidStartJumpEvent(noteJumpDelegate_.ptr());
        }
    } catch (...) {
    }
    noteJumpDelegate_.clear();
}

void QuestLaneNoteSource::unsubscribeObstacleEvent() noexcept {
    try {
        if (objManager_ && obstacleSpawnDelegate_) {
            objManager_->remove_obstacleWasSpawnedEvent(obstacleSpawnDelegate_.ptr());
        }
    } catch (...) {
    }
    obstacleSpawnDelegate_.clear();
}

size_t QuestLaneNoteSource::templateCount() const noexcept {
    size_t count = 0;
    for (const auto& entry : templates_) {
        if (entry.root.isAlive()) {
            ++count;
        }
    }
    return count;
}

bool QuestLaneNoteSource::hasTemplate(LaneNoteKind kind) const noexcept {
    const auto idx = static_cast<size_t>(kind);
    return idx < templates_.size() && templates_[idx].root.isAlive();
}

bool QuestLaneNoteSource::hasWallTemplate() const noexcept {
    return wallTemplate_.isAlive();
}

UnityEngine::Color QuestLaneNoteSource::colorFor(uint8_t color) const noexcept {
    try {
        if (colorManager_) {
            return colorManager_->ColorForType(
                color == 0 ? GlobalNamespace::ColorType::ColorA : GlobalNamespace::ColorType::ColorB);
        }
    } catch (...) {
    }
    return color == 0 ? UnityEngine::Color(0.784f, 0.078f, 0.078f, 1.0f)
                      : UnityEngine::Color(0.157f, 0.557f, 0.824f, 1.0f);
}

UnityEngine::Color QuestLaneNoteSource::wallColor() const noexcept {
    try {
        if (colorManager_) {
            return colorManager_->get_obstaclesColor();
        }
    } catch (...) {
    }
    return UnityEngine::Color(1.0f, 0.188f, 0.188f, 1.0f);
}

UnityEngine::Material* QuestLaneNoteSource::fallbackMaterial() const noexcept {
    return fallbackMaterial_.isAlive() ? fallbackMaterial_.ptr() : nullptr;
}

std::unique_ptr<LaneNoteVisual> QuestLaneNoteSource::createVisual(LaneNoteKind kind,
                                                                  UnityEngine::Transform* parent) const noexcept {
    try {
        const auto idx = static_cast<size_t>(kind);
        if (idx >= templates_.size() || !parent) return nullptr;
        const auto& entry = templates_[idx];
        if (!entry.root.isAlive()) return nullptr;

        auto instW = UnityEngine::Object::Instantiate(
            static_cast<UnityEngine::Object*>(entry.root.ptr()), parent, false);
        auto* instObj = safeUnityPtr(instW);
        if (!instObj) return nullptr;
        auto copyOpt = il2cpp_utils::try_cast<UnityEngine::GameObject>(instObj);
        if (!copyOpt.has_value() || !copyOpt.value()) return nullptr;
        auto* copy = copyOpt.value();

        auto* copyTf = safeUnityPtr(copy->get_transform());
        if (!copyTf) {
            UnityEngine::Object::Destroy(copy);
            return nullptr;
        }

        auto visual = std::make_unique<LaneNoteVisual>();
        visual->root = copy;
        visual->transform = copyTf;
        visual->propertyBlock = UnityEngine::MaterialPropertyBlock::New_ctor();
        visual->colorPropId = colorPropId_;

        // Unity does not copy MaterialPropertyBlocks on Instantiate, so re-apply them here.
        auto renderers = copy->GetComponentsInChildren<UnityEngine::MeshRenderer*>(true);
        if (renderers) {
            const int count = static_cast<int>(renderers.size());
            for (int i = 0; i < count; ++i) {
                auto* r = renderers[i];
                if (!r) continue;
                if (i < static_cast<int>(entry.blocks.size()) && entry.blocks[i]) {
                    r->SetPropertyBlock(entry.blocks[i].ptr());
                }
                bool isGlyph = false;
                if (auto n = r->get_name()) {
                    const std::string nameStr = static_cast<std::string>(n);
                    if (nameStr.rfind(kGlyphPrefix, 0) == 0) {
                        isGlyph = true;
                    }
                }
                if (!isGlyph) {
                    visual->colorRenderers.emplace_back(r);
                }
            }
        }

        copy->SetActive(true);
        return visual;
    } catch (const std::exception& e) {
        LLog.warn("createVisual({}) failed: {}", kindName(kind), e.what());
        return nullptr;
    } catch (...) {
        return nullptr;
    }
}

std::unique_ptr<LaneWallVisual> QuestLaneNoteSource::createWallVisual(UnityEngine::Transform* parent) const noexcept {
    try {
        if (!wallTemplate_.isAlive() || !parent) return nullptr;

        auto instW = UnityEngine::Object::Instantiate(
            static_cast<UnityEngine::Object*>(wallTemplate_.ptr()), parent, false);
        auto* instObj = safeUnityPtr(instW);
        if (!instObj) return nullptr;
        auto copyOpt = il2cpp_utils::try_cast<UnityEngine::GameObject>(instObj);
        if (!copyOpt.has_value() || !copyOpt.value()) return nullptr;
        auto* copy = copyOpt.value();

        auto* copyTf = safeUnityPtr(copy->get_transform());
        auto* stretchable = copy->GetComponentInChildren<GlobalNamespace::StretchableObstacle*>(true);
        if (!copyTf || !stretchable) {
            UnityEngine::Object::Destroy(copy);
            return nullptr;
        }

        if (auto renderers = copy->GetComponentsInChildren<UnityEngine::MeshRenderer*>(true)) {
            for (int i = 0; i < static_cast<int>(renderers.size()); ++i) {
                if (auto* r = renderers[i]) {
                    r->SetPropertyBlock(nullptr);
                    r->set_enabled(true);
                }
            }
        }

        copy->SetActive(true);
        auto visual = std::make_unique<LaneWallVisual>();
        visual->root = copy;
        visual->transform = copyTf;
        visual->stretchable = stretchable;
        return visual;
    } catch (const std::exception& e) {
        LLog.warn("createWallVisual failed: {}", e.what());
        return nullptr;
    } catch (...) {
        return nullptr;
    }
}

void QuestLaneNoteSource::tryCaptureWallTemplateFromPool() noexcept {
    try {
        auto all = UnityEngine::Resources::FindObjectsOfTypeAll<GlobalNamespace::ObstacleController*>();
        if (!all) return;
        for (int i = 0; i < static_cast<int>(all.size()); ++i) {
            auto* obs = safeUnityPtr(UnityW<GlobalNamespace::ObstacleController>(all[i]));
            if (!obs) continue;
            auto* go = safeUnityPtr(obs->get_gameObject());
            if (!go || !go->get_scene().IsValid()) continue;
            if (copyWallTemplate(obs)) {
                return;
            }
        }
    } catch (const std::exception& e) {
        LLog.warn("tryCaptureWallTemplateFromPool failed: {}", e.what());
    } catch (...) {
    }
}

void QuestLaneNoteSource::onObstacleSpawned(GlobalNamespace::ObstacleController* obstacle) noexcept {
    if (!ready_ || !obstacle || hasWallTemplate()) return;
    if (copyWallTemplate(obstacle)) {
        unsubscribeObstacleEvent();
    }
}

bool QuestLaneNoteSource::copyWallTemplate(GlobalNamespace::ObstacleController* obstacle) noexcept {
    try {
        if (!obstacle) return false;
        auto* sourceStretchable = safeUnityPtr(obstacle->_stretchableObstacle);
        if (!sourceStretchable) {
            sourceStretchable = obstacle->GetComponentInChildren<GlobalNamespace::StretchableObstacle*>(true);
        }
        if (!sourceStretchable) return false;

        auto* sourceGo = safeUnityPtr(sourceStretchable->get_gameObject());
        if (!sourceGo) return false;

        if (!templateRoot_.isAlive()) {
            auto* tRoot = UnityEngine::GameObject::New_ctor("XC.LaneNoteTemplates");
            if (!tRoot) return false;
            tRoot->SetActive(false);
            templateRoot_ = tRoot;
        }
        auto* templateRootTf = safeUnityPtr(templateRoot_->get_transform());
        if (!templateRootTf) return false;

        // Instantiating under inactive templateRoot_ prevents Awake() on stripped scripts.
        auto instW = UnityEngine::Object::Instantiate(
            static_cast<UnityEngine::Object*>(sourceGo), templateRootTf, false);
        auto* instObj = safeUnityPtr(instW);
        if (!instObj) return false;
        auto copyOpt = il2cpp_utils::try_cast<UnityEngine::GameObject>(instObj);
        if (!copyOpt.has_value() || !copyOpt.value()) return false;
        auto* copy = copyOpt.value();
        copy->set_name("XC.LaneWallTemplate");

        auto* copyTf = safeUnityPtr(copy->get_transform());
        if (!copyTf) {
            UnityEngine::Object::DestroyImmediate(copy);
            return false;
        }
        copyTf->set_localPosition(UnityEngine::Vector3::get_zero());
        copyTf->set_localRotation(UnityEngine::Quaternion::get_identity());
        copyTf->set_localScale(UnityEngine::Vector3::get_one());

        if (auto cols = copy->GetComponentsInChildren<UnityEngine::Collider*>(true)) {
            for (int i = 0; i < static_cast<int>(cols.size()); ++i) {
                if (auto* col = cols[i]) {
                    UnityEngine::Object::DestroyImmediate(col);
                }
            }
        }

        if (auto mbs = copy->GetComponentsInChildren<UnityEngine::MonoBehaviour*>(true)) {
            for (int i = 0; i < static_cast<int>(mbs.size()); ++i) {
                auto* mb = mbs[i];
                if (!mb) continue;
                if (il2cpp_utils::try_cast<GlobalNamespace::StretchableObstacle>(mb).has_value() ||
                    il2cpp_utils::try_cast<GlobalNamespace::ParametricBoxFrameController>(mb).has_value() ||
                    il2cpp_utils::try_cast<GlobalNamespace::ParametricBoxFakeGlowController>(mb).has_value() ||
                    il2cpp_utils::try_cast<GlobalNamespace::MaterialPropertyBlockController>(mb).has_value()) {
                    continue;
                }
                UnityEngine::Object::DestroyImmediate(mb);
            }
        }

        auto* clonedStretchable = copy->GetComponentInChildren<GlobalNamespace::StretchableObstacle*>(true);
        if (!clonedStretchable) {
            UnityEngine::Object::DestroyImmediate(copy);
            return false;
        }

        auto activateChain = [copyTf](UnityEngine::Transform* leaf) {
            if (!leaf) return;
            if (auto* go = safeUnityPtr(leaf->get_gameObject())) {
                go->SetActive(true);
            }
            for (auto* cur = safeUnityPtr(leaf->get_parent()); cur && cur != copyTf; cur = safeUnityPtr(cur->get_parent())) {
                if (auto* go = safeUnityPtr(cur->get_gameObject())) {
                    go->SetActive(true);
                }
                cur->set_localPosition(UnityEngine::Vector3::get_zero());
                cur->set_localRotation(UnityEngine::Quaternion::get_identity());
                cur->set_localScale(UnityEngine::Vector3::get_one());
            }
        };

        activateChain(safeUnityPtr(clonedStretchable->_obstacleCore));
        if (auto* frame = safeUnityPtr(clonedStretchable->_obstacleFrame)) {
            activateChain(safeUnityPtr(frame->get_transform()));
        }
        if (auto* glow = safeUnityPtr(clonedStretchable->_obstacleFakeGlow)) {
            activateChain(safeUnityPtr(glow->get_transform()));
        }

        if (auto renderers = copy->GetComponentsInChildren<UnityEngine::MeshRenderer*>(true)) {
            for (int i = 0; i < static_cast<int>(renderers.size()); ++i) {
                if (auto* r = renderers[i]) {
                    r->set_shadowCastingMode(UnityEngine::Rendering::ShadowCastingMode::Off);
                    r->SetPropertyBlock(nullptr);
                    r->set_enabled(true);
                }
            }
        }

        copy->SetActive(false);
        wallTemplate_ = copy;
        LLog.info("Captured Beat Saber StretchableObstacle template for remote player lanes.");
        return true;
    } catch (const std::exception& e) {
        LLog.warn("copyWallTemplate failed: {}", e.what());
        return false;
    } catch (...) {
        return false;
    }
}

void QuestLaneNoteSource::onNoteStartedJump(GlobalNamespace::NoteController* note) noexcept {
    if (!ready_ || !note) return;

    try {
        auto* data = note->get_noteData();
        if (!data) return;

        std::optional<LaneNoteKind> kind;
        const auto gameplayType = data->get_gameplayType();
        if (gameplayType == GlobalNamespace::NoteData_GameplayType::Bomb) {
            kind = LaneNoteKind::Bomb;
        } else if (gameplayType == GlobalNamespace::NoteData_GameplayType::Normal) {
            const auto cutDir = data->get_cutDirection();
            kind = (cutDir == GlobalNamespace::NoteCutDirection::Any ||
                    cutDir == GlobalNamespace::NoteCutDirection::None)
                       ? LaneNoteKind::Dot
                       : LaneNoteKind::Arrow;
        }

        if (!kind.has_value() || hasTemplate(*kind)) {
            return;
        }

        copyTemplate(note, *kind);
        if (*kind == LaneNoteKind::Arrow && !hasTemplate(LaneNoteKind::Dot)) {
            // Same model, circle instead of arrow.
            copyTemplate(note, LaneNoteKind::Dot);
        } else if (*kind == LaneNoteKind::Dot && !hasTemplate(LaneNoteKind::Arrow)) {
            copyTemplate(note, LaneNoteKind::Arrow);
        }

        if (templateCount() == 3) {
            unsubscribeJumpEvent();
        }
    } catch (const std::exception& e) {
        LLog.warn("Could not copy note model: {}", e.what());
    } catch (...) {
    }
}

bool QuestLaneNoteSource::copyTemplate(GlobalNamespace::NoteController* note, LaneNoteKind kind) noexcept {
    UnityEngine::GameObject* root = nullptr;
    try {
        if (!note) return false;
        auto* reference = safeUnityPtr(note->get_noteTransform());
        if (!reference) return false;

        if (!templateRoot_.isAlive()) {
            auto* tRoot = UnityEngine::GameObject::New_ctor("XC.LaneNoteTemplates");
            if (!tRoot) return false;
            tRoot->SetActive(false);
            templateRoot_ = tRoot;
        }

        auto* templateRootTf = safeUnityPtr(templateRoot_->get_transform());
        if (!templateRootTf) return false;

        root = UnityEngine::GameObject::New_ctor(std::string("XC.LaneNote.") + kindName(kind));
        if (!root) return false;
        auto* rootTf = safeUnityPtr(root->get_transform());
        if (!rootTf) {
            UnityEngine::Object::Destroy(root);
            return false;
        }
        rootTf->SetParent(templateRootTf, false);

        const auto toReference = UnityEngine::Matrix4x4::TRS(
            reference->get_position(),
            reference->get_rotation(),
            UnityEngine::Vector3::get_one()).get_inverse();
        const float lossyX = reference->get_lossyScale().x;
        const float scale = (lossyX > 0.0f) ? lossyX : 1.0f;

        std::unordered_set<UnityEngine::MeshRenderer*> arrows;
        std::unordered_set<UnityEngine::MeshRenderer*> circles;
        if (auto* visuals = note->GetComponentInChildren<GlobalNamespace::ColorNoteVisuals*>(true)) {
            if (auto arrowArr = visuals->_arrowMeshRenderers) {
                for (int i = 0; i < static_cast<int>(arrowArr.size()); ++i) {
                    if (auto* r = safeUnityPtr(arrowArr[i])) {
                        arrows.insert(r);
                    }
                }
            }
            if (auto circleArr = visuals->_circleMeshRenderers) {
                for (int i = 0; i < static_cast<int>(circleArr.size()); ++i) {
                    if (auto* r = safeUnityPtr(circleArr[i])) {
                        circles.insert(r);
                    }
                }
            }
        }

        TemplateEntry entry;
        auto renderers = reference->GetComponentsInChildren<UnityEngine::MeshRenderer*>(true);
        if (renderers) {
            for (int i = 0; i < static_cast<int>(renderers.size()); ++i) {
                auto* renderer = renderers[i];
                if (!renderer) continue;
                auto* filter = renderer->GetComponent<UnityEngine::MeshFilter*>();
                if (!filter) continue;
                auto* sharedMesh = safeUnityPtr(filter->get_sharedMesh());
                if (!sharedMesh) continue;

                const bool isArrow = arrows.count(renderer) > 0;
                const bool isCircle = circles.count(renderer) > 0;
                const bool show = (kind == LaneNoteKind::Bomb) ||
                                  (isArrow ? (kind == LaneNoteKind::Arrow)
                                           : (!isCircle || kind == LaneNoteKind::Dot));
                if (!show || (!renderer->get_enabled() && !isArrow && !isCircle)) {
                    continue;
                }

                auto* rendererTf = safeUnityPtr(renderer->get_transform());
                if (!rendererTf) continue;

                auto local = UnityEngine::Matrix4x4::op_Multiply(
                    toReference, rendererTf->get_localToWorldMatrix());

                std::string partName = (isArrow || isCircle) ? kGlyphPrefix : "";
                if (auto n = renderer->get_name()) {
                    partName += static_cast<std::string>(n);
                }

                auto* part = UnityEngine::GameObject::New_ctor(partName);
                if (!part) continue;
                auto* partTf = safeUnityPtr(part->get_transform());
                if (!partTf) {
                    UnityEngine::Object::Destroy(part);
                    continue;
                }
                partTf->SetParent(rootTf, false);

                const auto col3 = local.GetColumn(3);
                partTf->set_localPosition(UnityEngine::Vector3(col3.x / scale, col3.y / scale, col3.z / scale));
                partTf->set_localRotation(local.get_rotation());
                const auto ls = local.get_lossyScale();
                partTf->set_localScale(UnityEngine::Vector3(ls.x / scale, ls.y / scale, ls.z / scale));

                if (auto* copyFilter = part->AddComponent<UnityEngine::MeshFilter*>()) {
                    copyFilter->set_sharedMesh(sharedMesh);
                }

                if (auto* copyRenderer = part->AddComponent<UnityEngine::MeshRenderer*>()) {
                    auto srcMats = renderer->get_sharedMaterials();
                    if (srcMats) {
                        ArrayW<UnityEngine::Material*> dstMats(static_cast<il2cpp_array_size_t>(srcMats.size()));
                        for (int m = 0; m < static_cast<int>(srcMats.size()); ++m) {
                            dstMats[m] = safeUnityPtr(srcMats[m]);
                        }
                        copyRenderer->set_sharedMaterials(dstMats);
                    }
                    copyRenderer->set_shadowCastingMode(UnityEngine::Rendering::ShadowCastingMode::Off);

                    auto* block = UnityEngine::MaterialPropertyBlock::New_ctor();
                    renderer->GetPropertyBlock(block);
                    block->SetFloat(cutoutPropId_, 0.0f);  // ensure not dissolved
                    copyRenderer->SetPropertyBlock(block);
                    entry.blocks.emplace_back(block);
                }
            }
        }

        if (entry.blocks.empty()) {
            UnityEngine::Object::Destroy(root);
            return false;
        }

        auto& slot = templates_[static_cast<size_t>(kind)];
        slot.blocks = std::move(entry.blocks);
        slot.root = root;
        LLog.info("Captured game note template '{}' ({} mesh parts).", kindName(kind), slot.blocks.size());
        return true;
    } catch (const std::exception& e) {
        LLog.warn("copyTemplate({}) failed: {}", kindName(kind), e.what());
        if (root) {
            try {
                UnityEngine::Object::Destroy(root);
            } catch (...) {
            }
        }
        return false;
    } catch (...) {
        if (root) {
            try {
                UnityEngine::Object::Destroy(root);
            } catch (...) {
            }
        }
        return false;
    }
}

// ============================================================================
// QuestPlayerLane::ShownNote
// ============================================================================

void QuestPlayerLane::ShownNote::setScale(float value) noexcept {
    try {
        if (!transform.isAlive()) return;
        const float s = (visual != nullptr) ? value : (value * kFallbackSizeMetres);
        transform->set_localScale(UnityEngine::Vector3(s, s, s));
    } catch (...) {
    }
}

void QuestPlayerLane::ShownNote::setColor(std::optional<UnityEngine::Color> color) noexcept {
    try {
        if (visual != nullptr) {
            if (color.has_value()) {
                visual->setColor(*color);
            }
        } else if (cubeMaterial.isAlive()) {
            const UnityEngine::Color c = color.value_or(kFallbackBombColor);
            cubeMaterial->set_color(color.has_value()
                                        ? UnityEngine::Color(c.r, c.g, c.b, kFallbackGlow)
                                        : c);
        }
    } catch (...) {
    }
}

void QuestPlayerLane::ShownNote::destroyObjects() noexcept {
    try {
        if (cubeMaterial.isAlive()) {
            UnityEngine::Object::Destroy(cubeMaterial.ptr());
        }
    } catch (...) {
    }
    cubeMaterial.clear();

    try {
        if (object.isAlive()) {
            UnityEngine::Object::Destroy(object.ptr());
        }
    } catch (...) {
    }
    object.clear();
    transform.clear();
    visual.reset();
}

// ============================================================================
// QuestPlayerLane
// ============================================================================

UnityEngine::Color QuestPlayerLane::pulseColorFor(const xc::protocol::NoteEvent& ev) noexcept {
    if (ev.result == xc::protocol::NoteResult::GoodCut) {
        if (ev.color == 0) return kLeftHitColor;
        if (ev.color == 1) return kRightHitColor;
    }
    return kMissColor;
}

UnityEngine::Material* QuestPlayerLane::resolveBaseMaterial() noexcept {
    if (source_) {
        if (auto* m = source_->fallbackMaterial()) {
            return m;
        }
    }
    if (!ownedFallbackMaterial_.isAlive()) {
        if (auto* m = createSharedFallbackMaterial()) {
            ownedFallbackMaterial_ = m;
        }
    }
    return ownedFallbackMaterial_.isAlive() ? ownedFallbackMaterial_.ptr() : nullptr;
}

void QuestPlayerLane::attach(UnityEngine::Transform* avatarRoot, QuestLaneNoteSource* source) noexcept {
    destroy();
    if (!avatarRoot) return;

    try {
        source_ = source;
        auto* baseMat = resolveBaseMaterial();

        auto* laneGo = UnityEngine::GameObject::New_ctor("XC.Lane");
        if (!laneGo) return;
        auto* laneTf = safeUnityPtr(laneGo->get_transform());
        if (!laneTf) {
            UnityEngine::Object::Destroy(laneGo);
            return;
        }
        laneTf->SetParent(avatarRoot, false);
        laneRoot_ = laneGo;

        if (baseMat) {
            if (auto* edgeMat = UnityEngine::Material::New_ctor(baseMat)) {
                edgeMat->set_color(kEdgeColor);
                edgeMaterial_ = edgeMat;
            }
        }

        auto* edgeMatPtr = edgeMaterial_.isAlive() ? edgeMaterial_.ptr() : nullptr;
        const UnityEngine::Vector3 railSize(kRailEdgeWidthMetres, 0.02f, kRailLengthMetres);
        const float railZ = kRailStartMetres + kRailLengthMetres * 0.5f;
        createRailPart(laneTf, "EdgeLeft", railSize,
                       UnityEngine::Vector3(-kRailWidthMetres * 0.5f, kRailFloorHeightMetres, railZ), edgeMatPtr);
        createRailPart(laneTf, "EdgeRight", railSize,
                       UnityEngine::Vector3(kRailWidthMetres * 0.5f, kRailFloorHeightMetres, railZ), edgeMatPtr);

        auto* notesGo = UnityEngine::GameObject::New_ctor("XC.LaneNotes");
        if (notesGo) {
            if (auto* notesTf = safeUnityPtr(notesGo->get_transform())) {
                notesTf->SetParent(laneTf, false);
            }
            notesRoot_ = notesGo;
        }
    } catch (const std::exception& e) {
        LLog.warn("QuestPlayerLane::attach failed: {}", e.what());
        destroy();
    } catch (...) {
        destroy();
    }
}

void QuestPlayerLane::setVisible(bool visible) noexcept {
    try {
        if (laneRoot_.isAlive() && laneRoot_->get_activeSelf() != visible) {
            laneRoot_->SetActive(visible);
        }
    } catch (...) {
    }
}

void QuestPlayerLane::alignWithLocalTrack() noexcept {
    try {
        if (!laneRoot_.isAlive()) return;
        if (auto* tf = safeUnityPtr(laneRoot_->get_transform())) {
            tf->set_rotation(UnityEngine::Quaternion::get_identity());
        }
    } catch (...) {
    }
}

void QuestPlayerLane::pulse(UnityEngine::Color color) noexcept {
    try {
        flashColor_ = color;
        flashUntil_ = UnityEngine::Time::get_unscaledTime() + kFlashSec;
    } catch (...) {
    }
}

void QuestPlayerLane::addNoteEvents(const std::vector<xc::protocol::NoteEvent>& events) noexcept {
    if (events.empty()) return;
    try {
        results_.insert(results_.end(), events.begin(), events.end());
        if (results_.size() > kMaxResultsKept) {
            results_.erase(results_.begin(), results_.begin() + static_cast<std::ptrdiff_t>(results_.size() - kTrimmedResultsCount));
        }
        pulse(pulseColorFor(events.back()));
    } catch (...) {
    }
}

void QuestPlayerLane::update(float songTime, int32_t currentMisses, bool showNotes) noexcept {
    if (!laneRoot_.isAlive()) return;

    try {
        // 1. Update rail flash on new misses or recent note pulses (matches PC PlayerLane.cs).
        const bool newMiss = (lastMisses_ >= 0 && currentMisses > lastMisses_);
        lastMisses_ = currentMisses;
        if (newMiss) {
            pulse(kMissColor);
        }

        if (edgeMaterial_.isAlive()) {
            const float now = UnityEngine::Time::get_unscaledTime();
            const float flash = std::clamp((flashUntil_ - now) / kFlashSec, 0.0f, 1.0f);
            edgeMaterial_->set_color(UnityEngine::Color::Lerp(kEdgeColor, flashColor_, flash));
        }

        // 2. Toggle notes/walls root independently so rails stay visible even when ShowOtherPlayersNotes is off.
        if (!showNotes || !source_ || !source_->isReady()) {
            if (notesRoot_.isAlive() && notesRoot_->get_activeSelf()) {
                notesRoot_->SetActive(false);
            }
            return;
        }
        if (notesRoot_.isAlive() && !notesRoot_->get_activeSelf()) {
            notesRoot_->SetActive(true);
        }

        // 3. Rewind cursors after a backward audio resync so skipped notes/walls reappear cleanly.
        if (songTime + kBackwardSeekThresholdSec < lastTime_) {
            hideAllShown();
            firstNote_ = 0;
            firstWall_ = 0;
        }
        lastTime_ = songTime;

        updateNotes(songTime);
        updateWalls(songTime);
    } catch (...) {
    }
}

void QuestPlayerLane::updateNotes(float songTime) noexcept {
    if (!source_ || !notesRoot_.isAlive()) return;

    const auto& notes = source_->notes();
    constexpr float kLookAhead = (kFarZMetres - kHitZMetres) / kSpeedMetresPerSec;
    constexpr float kLookBack = (kHitZMetres - kPastZMetres) / kSpeedMetresPerSec;

    while (firstNote_ < notes.size() && notes[firstNote_].note.noteTimeSec < songTime - kLookBack) {
        hideNote(firstNote_++);
    }

    for (size_t i = firstNote_; i < notes.size() && notes[i].note.noteTimeSec <= songTime + kLookAhead; ++i) {
        const LaneNote& lane = notes[i];
        const float until = lane.note.noteTimeSec - songTime;  // > 0: still approaching
        const std::optional<xc::protocol::NoteResult> result = (until <= 0.0f) ? resultOf(lane.note) : std::nullopt;
        if (until <= 0.0f &&
            (result == xc::protocol::NoteResult::GoodCut ? (-until > kVanishSec)
                                                         : (!result.has_value() && -until > kUnknownAfterSec))) {
            hideNote(i);
            continue;
        }

        ShownNote* shown = nullptr;
        auto it = shownNotes_.find(i);
        if (it == shownNotes_.end() || !it->second || !it->second->transform.isAlive()) {
            auto created = takeNote(lane.kind);
            if (!created || !created->transform.isAlive()) continue;
            shown = created.get();
            shownNotes_[i] = std::move(created);

            shown->transform->set_localRotation(UnityEngine::Quaternion::Euler(
                0.0f, 0.0f, lane.kind == LaneNoteKind::Bomb ? 0.0f : lane.rotationDeg));
            shown->setColor(lane.kind == LaneNoteKind::Bomb
                                ? std::nullopt
                                : std::optional<UnityEngine::Color>(source_->colorFor(lane.note.color)));
            shown->setScale(1.0f);
        } else {
            shown = it->second.get();
        }

        const int clampedLine = std::clamp<int>(lane.note.lineIndex, 0, 3);
        const int clampedLayer = std::clamp<int>(lane.note.lineLayer, 0, 2);
        shown->transform->set_localPosition(UnityEngine::Vector3(
            (static_cast<float>(clampedLine) - 1.5f) * kLineSpacingMetres,
            kBottomMetres + static_cast<float>(clampedLayer) * kLayerSpacingMetres,
            kHitZMetres + until * kSpeedMetresPerSec));

        if (result == xc::protocol::NoteResult::GoodCut) {
            shown->setScale(std::clamp(1.0f + until / kVanishSec, 0.0f, 1.0f));
        } else if (result.has_value() && !shown->marked &&
                   !(lane.kind == LaneNoteKind::Bomb && shown->visual != nullptr)) {
            shown->marked = true;
            shown->setColor(kMistakeColor);
        }
    }
}

void QuestPlayerLane::updateWalls(float songTime) noexcept {
    if (!source_ || !notesRoot_.isAlive()) return;

    const auto& walls = source_->walls();
    constexpr float kLookAhead = (kFarZMetres - kHitZMetres) / kSpeedMetresPerSec;
    constexpr float kLookBack = (kHitZMetres - kPastZMetres) / kSpeedMetresPerSec;

    while (firstWall_ < walls.size() &&
           walls[firstWall_].timeSec + walls[firstWall_].durationSec < songTime - kLookBack) {
        hideWall(firstWall_++);
    }

    for (size_t i = firstWall_; i < walls.size() && walls[i].timeSec <= songTime + kLookAhead; ++i) {
        const LaneWall& wall = walls[i];
        if (wall.durationSec <= 0.0f || wall.width <= 0 ||
            wall.timeSec + wall.durationSec < songTime - kLookBack) {
            hideWall(i);
            continue;
        }

        WallBox* box = nullptr;
        auto it = shownWalls_.find(i);
        if (it == shownWalls_.end() || !it->second || !it->second->transform.isAlive()) {
            auto created = takeWall();
            if (!created || !created->transform.isAlive()) continue;
            box = created.get();
            shownWalls_[i] = std::move(created);
        } else {
            box = it->second.get();
        }

        // Clipped to the visible part of the lane (1:1 with PC LaneNotes.cs).
        const float rawNearZ = kHitZMetres + (wall.timeSec - songTime) * kSpeedMetresPerSec;
        const float nearZ = std::max(kPastZMetres, rawNearZ);
        const float farZ =
            std::min(kFarZMetres, kHitZMetres + (wall.timeSec + wall.durationSec - songTime) * kSpeedMetresPerSec);
        const int line = std::clamp(wall.lineIndex, 0, 3);
        const int width = std::clamp(wall.width, 1, 4 - line);
        const float bottom = (wall.lineLayer <= 0)
                                 ? 0.0f
                                 : kBottomMetres +
                                       (static_cast<float>(std::clamp(wall.lineLayer, 0, 2)) - 0.5f) *
                                           kLayerSpacingMetres;
        const float height = std::max(0.2f, static_cast<float>(std::min(wall.height, 5)) * kLayerSpacingMetres);
        const float centerX = (static_cast<float>(line) + static_cast<float>(width) * 0.5f - 2.0f) * kLineSpacingMetres;
        const float length = std::max(0.05f, farZ - nearZ);

        if (box->visual) {
            // StretchableObstacle origin is (centerX, bottomY, nearZ).
            box->transform->set_localScale(UnityEngine::Vector3::get_one());
            box->transform->set_localPosition(UnityEngine::Vector3(centerX, bottom, nearZ));
            const float clippedFront = std::max(0.0f, nearZ - rawNearZ);
            const auto wallCol = source_ ? source_->wallColor() : UnityEngine::Color(1.0f, 0.188f, 0.188f, 1.0f);
            box->visual->setLayout(
                static_cast<float>(width) * kLineSpacingMetres * 0.98f,
                height,
                length,
                wallCol,
                clippedFront);
        } else {
            box->transform->set_localScale(UnityEngine::Vector3(
                static_cast<float>(width) * kLineSpacingMetres - 0.05f,
                height,
                length));
            box->transform->set_localPosition(UnityEngine::Vector3(
                centerX,
                bottom + height * 0.5f,
                (nearZ + farZ) * 0.5f));
        }
    }
}

std::optional<xc::protocol::NoteResult> QuestPlayerLane::resultOf(const xc::protocol::NoteEvent& note) const noexcept {
    for (size_t rev = results_.size(); rev > 0; --rev) {
        const auto& r = results_[rev - 1];
        if (std::abs(r.noteTimeSec - note.noteTimeSec) < kTimeMatchSec &&
            r.lineIndex == note.lineIndex &&
            r.lineLayer == note.lineLayer &&
            r.color == note.color) {
            return r.result;
        }
    }
    return std::nullopt;
}

std::unique_ptr<QuestPlayerLane::ShownNote> QuestPlayerLane::takeNote(LaneNoteKind kind) noexcept {
    try {
        auto& pool = notePool_[static_cast<size_t>(kind)];
        while (!pool.empty()) {
            auto pooled = std::move(pool.back());
            pool.pop_back();
            if (!pooled || !pooled->object.isAlive() || !pooled->transform.isAlive()) {
                continue;
            }
            // Drop pre-template fallback cubes once a game model template for this kind is available.
            if (pooled->visual == nullptr && source_ && source_->hasTemplate(kind)) {
                pooled->destroyObjects();
                continue;
            }
            pooled->object->SetActive(true);
            pooled->marked = false;
            return pooled;
        }

        auto* notesTf = notesRoot_.isAlive() ? safeUnityPtr(notesRoot_->get_transform()) : nullptr;
        if (!notesTf) return nullptr;

        if (source_) {
            if (auto visual = source_->createVisual(kind, notesTf)) {
                usesGameModels_ = true;
                auto sn = std::make_unique<ShownNote>();
                sn->kind = kind;
                if (visual->root.isAlive()) sn->object = visual->root.ptr();
                if (visual->transform.isAlive()) sn->transform = visual->transform.ptr();
                sn->visual = std::move(visual);
                return sn;
            }
        }

        // Local level hasn't jumped this note kind yet: use a clean fallback cube.
        auto* cube = safeUnityPtr(UnityEngine::GameObject::CreatePrimitive(UnityEngine::PrimitiveType::Cube));
        if (!cube) return nullptr;
        cube->set_name("Note");
        if (auto* col = cube->GetComponent<UnityEngine::Collider*>()) {
            UnityEngine::Object::Destroy(col);
        }
        auto* cubeTf = safeUnityPtr(cube->get_transform());
        if (!cubeTf) {
            UnityEngine::Object::Destroy(cube);
            return nullptr;
        }
        cubeTf->SetParent(notesTf, false);

        auto sn = std::make_unique<ShownNote>();
        sn->kind = kind;
        sn->object = cube;
        sn->transform = cubeTf;
        if (auto* baseMat = resolveBaseMaterial()) {
            if (auto* cubeMat = UnityEngine::Material::New_ctor(baseMat)) {
                sn->cubeMaterial = cubeMat;
                if (auto* renderer = cube->GetComponent<UnityEngine::Renderer*>()) {
                    renderer->set_sharedMaterial(cubeMat);
                }
            }
        }
        return sn;
    } catch (...) {
        return nullptr;
    }
}

void QuestPlayerLane::hideNote(size_t index) noexcept {
    auto it = shownNotes_.find(index);
    if (it == shownNotes_.end()) return;

    auto shown = std::move(it->second);
    shownNotes_.erase(it);
    if (!shown) return;

    try {
        if (shown->object.isAlive()) {
            shown->object->SetActive(false);
        }
    } catch (...) {
    }

    // Drop fallback cubes once game note models are active (1:1 with PC LaneNotes.cs:258).
    if (shown->visual != nullptr || !usesGameModels_) {
        if (shown->object.isAlive() && shown->transform.isAlive()) {
            notePool_[static_cast<size_t>(shown->kind)].push_back(std::move(shown));
            return;
        }
    }

    shown->destroyObjects();
}

void QuestPlayerLane::hideAllShown() noexcept {
    std::vector<size_t> noteKeys;
    noteKeys.reserve(shownNotes_.size());
    for (const auto& [idx, _] : shownNotes_) {
        noteKeys.push_back(idx);
    }
    for (size_t idx : noteKeys) {
        hideNote(idx);
    }

    std::vector<size_t> wallKeys;
    wallKeys.reserve(shownWalls_.size());
    for (const auto& [idx, _] : shownWalls_) {
        wallKeys.push_back(idx);
    }
    for (size_t idx : wallKeys) {
        hideWall(idx);
    }
}

void QuestPlayerLane::WallBox::destroyObjects() noexcept {
    try {
        if (object.isAlive()) {
            UnityEngine::Object::Destroy(object.ptr());
        }
    } catch (...) {
    }
    visual.reset();
    object.clear();
    transform.clear();
}

std::unique_ptr<QuestPlayerLane::WallBox> QuestPlayerLane::takeWall() noexcept {
    try {
        while (!wallPool_.empty()) {
            auto pooled = std::move(wallPool_.back());
            wallPool_.pop_back();
            if (!pooled || !pooled->object.isAlive() || !pooled->transform.isAlive()) {
                continue;
            }
            if (pooled->visual == nullptr && source_ && source_->hasWallTemplate()) {
                pooled->destroyObjects();
                continue;
            }
            pooled->object->SetActive(true);
            return pooled;
        }

        auto* notesTf = notesRoot_.isAlive() ? safeUnityPtr(notesRoot_->get_transform()) : nullptr;
        if (!notesTf) return nullptr;

        if (source_) {
            if (auto visual = source_->createWallVisual(notesTf)) {
                auto wb = std::make_unique<WallBox>();
                if (visual->root.isAlive()) wb->object = visual->root.ptr();
                if (visual->transform.isAlive()) wb->transform = visual->transform.ptr();
                wb->visual = std::move(visual);
                return wb;
            }
        }

        if (!wallMaterial_.isAlive()) {
            if (auto* baseMat = resolveBaseMaterial()) {
                if (auto* mat = UnityEngine::Material::New_ctor(baseMat)) {
                    const auto c = source_ ? source_->wallColor() : UnityEngine::Color(1.0f, 0.188f, 0.188f, 1.0f);
                    mat->set_color(UnityEngine::Color(c.r, c.g, c.b, kWallGlow));
                    wallMaterial_ = mat;
                }
            }
        }

        auto* box = safeUnityPtr(UnityEngine::GameObject::CreatePrimitive(UnityEngine::PrimitiveType::Cube));
        if (!box) return nullptr;
        box->set_name("Wall");
        if (auto* col = box->GetComponent<UnityEngine::Collider*>()) {
            UnityEngine::Object::Destroy(col);
        }
        auto* boxTf = safeUnityPtr(box->get_transform());
        if (!boxTf) {
            UnityEngine::Object::Destroy(box);
            return nullptr;
        }
        boxTf->SetParent(notesTf, false);
        if (wallMaterial_.isAlive()) {
            if (auto* renderer = box->GetComponent<UnityEngine::Renderer*>()) {
                renderer->set_sharedMaterial(wallMaterial_.ptr());
            }
        }

        auto wb = std::make_unique<WallBox>();
        wb->object = box;
        wb->transform = boxTf;
        return wb;
    } catch (...) {
        return nullptr;
    }
}

void QuestPlayerLane::hideWall(size_t index) noexcept {
    auto it = shownWalls_.find(index);
    if (it == shownWalls_.end()) return;

    auto box = std::move(it->second);
    shownWalls_.erase(it);
    if (!box) return;

    try {
        if (box->object.isAlive()) {
            box->object->SetActive(false);
        }
    } catch (...) {
    }

    if (box->visual != nullptr || !source_ || !source_->hasWallTemplate()) {
        if (box->object.isAlive() && box->transform.isAlive()) {
            wallPool_.push_back(std::move(box));
            return;
        }
    }

    box->destroyObjects();
}

void QuestPlayerLane::destroy() noexcept {
    for (auto& [_, sn] : shownNotes_) {
        if (sn) sn->destroyObjects();
    }
    shownNotes_.clear();

    for (auto& pool : notePool_) {
        for (auto& sn : pool) {
            if (sn) sn->destroyObjects();
        }
        pool.clear();
    }

    shownWalls_.clear();
    wallPool_.clear();

    try {
        if (wallMaterial_.isAlive()) {
            UnityEngine::Object::Destroy(wallMaterial_.ptr());
        }
    } catch (...) {
    }
    wallMaterial_.clear();

    try {
        if (edgeMaterial_.isAlive()) {
            UnityEngine::Object::Destroy(edgeMaterial_.ptr());
        }
    } catch (...) {
    }
    edgeMaterial_.clear();

    try {
        if (ownedFallbackMaterial_.isAlive()) {
            UnityEngine::Object::Destroy(ownedFallbackMaterial_.ptr());
        }
    } catch (...) {
    }
    ownedFallbackMaterial_.clear();

    try {
        if (laneRoot_.isAlive()) {
            UnityEngine::Object::Destroy(laneRoot_.ptr());
        }
    } catch (...) {
    }
    laneRoot_.clear();
    notesRoot_.clear();

    source_ = nullptr;
    results_.clear();
    firstNote_ = 0;
    firstWall_ = 0;
    lastTime_ = -std::numeric_limits<float>::infinity();
    lastMisses_ = -1;
    flashUntil_ = 0.0f;
    flashColor_ = kMissColor;
    usesGameModels_ = false;
}

}  // namespace xc::quest
