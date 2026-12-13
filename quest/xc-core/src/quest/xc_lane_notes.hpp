#pragma once

#include <array>
#include <cstddef>
#include <cstdint>
#include <limits>
#include <memory>
#include <optional>
#include <unordered_map>
#include <vector>

#include "GlobalNamespace/BeatmapObjectManager.hpp"
#include "GlobalNamespace/ColorManager.hpp"
#include "GlobalNamespace/IReadonlyBeatmapData.hpp"
#include "GlobalNamespace/NoteController.hpp"
#include "GlobalNamespace/ObstacleController.hpp"
#include "GlobalNamespace/StretchableObstacle.hpp"
#include "System/Action_1.hpp"
#include "UnityEngine/Color.hpp"
#include "UnityEngine/GameObject.hpp"
#include "UnityEngine/Material.hpp"
#include "UnityEngine/MaterialPropertyBlock.hpp"
#include "UnityEngine/MeshRenderer.hpp"
#include "UnityEngine/Transform.hpp"
#include "quest/bs_compat.hpp"
#include "xc/protocol/models.hpp"

namespace xc::quest {

/// How a remote lane note looks (1:1 with PC XC.Multiplayer LaneNoteKind).
enum class LaneNoteKind : uint8_t {
    Arrow = 0,
    Dot = 1,
    Bomb = 2,
};

/// A beatmap note prepared for remote players' lanes.
struct LaneNote {
    xc::protocol::NoteEvent note;
    float rotationDeg = 0.0f;
    LaneNoteKind kind = LaneNoteKind::Arrow;
};

/// A beatmap obstacle/wall prepared for remote players' lanes.
struct LaneWall {
    float timeSec = 0.0f;
    float durationSec = 0.0f;
    int32_t lineIndex = 0;
    int32_t width = 0;
    int32_t lineLayer = 0;
    int32_t height = 0;
};

/// Instantiated mesh-only copy of Beat Saber's own note model for a remote player's lane.
struct LaneNoteVisual {
    SafePtrUnity<UnityEngine::GameObject> root;
    SafePtrUnity<UnityEngine::Transform> transform;
    std::vector<SafePtrUnity<UnityEngine::MeshRenderer>> colorRenderers;
    SafePtr<UnityEngine::MaterialPropertyBlock> propertyBlock;
    int32_t colorPropId = 0;

    /// Colors all non-glyph body renderers via MaterialPropertyBlock while keeping glyph renderers intact.
    void setColor(UnityEngine::Color color) noexcept;
};

/// Instantiated copy of Beat Saber's own StretchableObstacle visual (translucent core + neon frame + glow).
struct LaneWallVisual {
    SafePtrUnity<UnityEngine::GameObject> root;
    SafePtrUnity<UnityEngine::Transform> transform;
    SafePtrUnity<GlobalNamespace::StretchableObstacle> stretchable;
    bool initialized = false;
    float lastWidth = 0.0f;
    float lastHeight = 0.0f;
    float lastLength = 0.0f;
    float lastOffset = 0.0f;

    /// Updates dimensions, colour and UV scroll offset (origin at centerX, bottomY, nearZ).
    void setLayout(float width, float height, float length, UnityEngine::Color color, float manualUvOffset) noexcept;
};

/// 1:1 Quest port of PC XC.Multiplayer LaneNoteSource.cs.
/// Reads beatmap notes/walls, provides ColorManager colors, and clones Beat Saber's own
/// Arrow/Dot/Bomb note models and StretchableObstacle wall model.
class QuestLaneNoteSource {
public:
    void beginGameplay(GlobalNamespace::IReadonlyBeatmapData* beatmap,
                       GlobalNamespace::ColorManager* colorManager,
                       GlobalNamespace::BeatmapObjectManager* objManager) noexcept;
    void endGameplay() noexcept;
    bool isReady() const noexcept { return ready_; }

    const std::vector<LaneNote>& notes() const noexcept { return notes_; }
    const std::vector<LaneWall>& walls() const noexcept { return walls_; }

    UnityEngine::Color colorFor(uint8_t color) const noexcept;
    UnityEngine::Color wallColor() const noexcept;
    UnityEngine::Material* fallbackMaterial() const noexcept;

    bool hasTemplate(LaneNoteKind kind) const noexcept;
    bool hasWallTemplate() const noexcept;
    std::unique_ptr<LaneNoteVisual> createVisual(LaneNoteKind kind, UnityEngine::Transform* parent) const noexcept;
    std::unique_ptr<LaneWallVisual> createWallVisual(UnityEngine::Transform* parent) const noexcept;

private:
    struct TemplateEntry {
        SafePtrUnity<UnityEngine::GameObject> root;
        std::vector<SafePtr<UnityEngine::MaterialPropertyBlock>> blocks;
    };

    void onNoteStartedJump(GlobalNamespace::NoteController* note) noexcept;
    void onObstacleSpawned(GlobalNamespace::ObstacleController* obstacle) noexcept;
    bool copyTemplate(GlobalNamespace::NoteController* note, LaneNoteKind kind) noexcept;
    void tryCaptureWallTemplateFromPool() noexcept;
    bool copyWallTemplate(GlobalNamespace::ObstacleController* obstacle) noexcept;
    void unsubscribeJumpEvent() noexcept;
    void unsubscribeObstacleEvent() noexcept;
    size_t templateCount() const noexcept;

    bool ready_ = false;
    int32_t colorPropId_ = 0;
    int32_t cutoutPropId_ = 0;

    std::shared_ptr<bool> aliveSentinel_;
    SafePtr<GlobalNamespace::ColorManager> colorManager_;
    SafePtr<GlobalNamespace::BeatmapObjectManager> objManager_;
    SafePtr<System::Action_1<UnityW<GlobalNamespace::NoteController>>> noteJumpDelegate_;
    SafePtr<System::Action_1<UnityW<GlobalNamespace::ObstacleController>>> obstacleSpawnDelegate_;
    SafePtrUnity<UnityEngine::GameObject> templateRoot_;
    SafePtrUnity<UnityEngine::GameObject> wallTemplate_;
    SafePtrUnity<UnityEngine::Material> fallbackMaterial_;

    std::array<TemplateEntry, 3> templates_{};
    std::vector<LaneNote> notes_;
    std::vector<LaneWall> walls_;
};

/// 1:1 Quest port of PC XC.Multiplayer PlayerLane.cs + LaneNotes.cs.
/// Renders the two glowing lane rails (flashing on hits & misses) plus pooled 3D notes and walls
/// flying down the remote player's lane in sync with song time and incoming NoteEvents.
class QuestPlayerLane {
public:
    void attach(UnityEngine::Transform* avatarRoot, QuestLaneNoteSource* source) noexcept;
    void setVisible(bool visible) noexcept;
    void addNoteEvents(const std::vector<xc::protocol::NoteEvent>& events) noexcept;
    void update(float songTime, int32_t currentMisses, bool showNotes) noexcept;
    void alignWithLocalTrack() noexcept;
    void destroy() noexcept;

    bool isAttached() const noexcept { return laneRoot_.isAlive(); }
    bool usesGameModels() const noexcept { return usesGameModels_; }

    static UnityEngine::Color pulseColorFor(const xc::protocol::NoteEvent& ev) noexcept;

private:
    struct ShownNote {
        LaneNoteKind kind = LaneNoteKind::Arrow;
        std::unique_ptr<LaneNoteVisual> visual;
        SafePtrUnity<UnityEngine::Material> cubeMaterial;
        SafePtrUnity<UnityEngine::GameObject> object;
        SafePtrUnity<UnityEngine::Transform> transform;
        bool marked = false;

        void setScale(float value) noexcept;
        void setColor(std::optional<UnityEngine::Color> color) noexcept;
        void destroyObjects() noexcept;
    };

    struct WallBox {
        std::unique_ptr<LaneWallVisual> visual;
        SafePtrUnity<UnityEngine::GameObject> object;
        SafePtrUnity<UnityEngine::Transform> transform;

        void destroyObjects() noexcept;
    };

    void pulse(UnityEngine::Color color) noexcept;
    void updateNotes(float songTime) noexcept;
    void updateWalls(float songTime) noexcept;
    std::optional<xc::protocol::NoteResult> resultOf(const xc::protocol::NoteEvent& note) const noexcept;
    std::unique_ptr<ShownNote> takeNote(LaneNoteKind kind) noexcept;
    void hideNote(size_t index) noexcept;
    void hideAllShown() noexcept;
    std::unique_ptr<WallBox> takeWall() noexcept;
    void hideWall(size_t index) noexcept;
    UnityEngine::Material* resolveBaseMaterial() noexcept;

    QuestLaneNoteSource* source_ = nullptr;
    SafePtrUnity<UnityEngine::GameObject> laneRoot_;
    SafePtrUnity<UnityEngine::GameObject> notesRoot_;
    SafePtrUnity<UnityEngine::Material> edgeMaterial_;
    SafePtrUnity<UnityEngine::Material> wallMaterial_;
    SafePtrUnity<UnityEngine::Material> ownedFallbackMaterial_;

    float flashUntil_ = 0.0f;
    UnityEngine::Color flashColor_{1.0f, 0.1f, 0.1f, 0.8f};
    int32_t lastMisses_ = -1;

    std::unordered_map<size_t, std::unique_ptr<ShownNote>> shownNotes_;
    std::unordered_map<size_t, std::unique_ptr<WallBox>> shownWalls_;
    std::array<std::vector<std::unique_ptr<ShownNote>>, 3> notePool_;
    std::vector<std::unique_ptr<WallBox>> wallPool_;
    std::vector<xc::protocol::NoteEvent> results_;

    size_t firstNote_ = 0;
    size_t firstWall_ = 0;
    float lastTime_ = -std::numeric_limits<float>::infinity();
    bool usesGameModels_ = false;
};

}  // namespace xc::quest
