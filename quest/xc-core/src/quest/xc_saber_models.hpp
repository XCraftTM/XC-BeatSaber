#pragma once

#include "GlobalNamespace/ColorManager.hpp"
#include "GlobalNamespace/SaberModelController.hpp"
#include "GlobalNamespace/SaberMovementData.hpp"
#include "GlobalNamespace/TimeHelper.hpp"
#include "UnityEngine/GameObject.hpp"
#include "UnityEngine/Quaternion.hpp"
#include "UnityEngine/Transform.hpp"
#include "UnityEngine/Vector3.hpp"
#include "Zenject/DiContainer.hpp"
#include "quest/bs_compat.hpp"

namespace xc::quest {

/// Live remote saber instance backed by Beat Saber's real SaberModelController + SaberTrail.
struct RemoteSaberHandle {
    SafePtrUnity<UnityEngine::GameObject> holder;
    SafePtr<GlobalNamespace::SaberMovementData> movement;
#ifdef XC_BS_1_45_3
    SafePtrUnity<GlobalNamespace::TimeHelper> timeHelper;
#endif
    UnityEngine::Vector3 bottomLocal{0.0f, 0.0f, 0.0f};
    UnityEngine::Vector3 topLocal{0.0f, 0.0f, 1.0f};

    bool isAlive() const noexcept { return holder.isAlive(); }

    /// Feeds the current world-space blade top/bottom positions into SaberMovementData for SaberTrail.
    void update() noexcept;

    /// Shows or hides the saber model holder GameObject.
    void setVisible(bool visible) noexcept;

    /// Destroys the saber holder GameObject and releases all GC handles cleanly.
    void destroy() noexcept;
};

/// 1:1 Quest port of PC XC.Multiplayer SaberModels.cs.
/// Instantiates Beat Saber's real SaberModelController prefab (with ColorManager tinting and
/// SaberTrail) for remote players' hands, falling back cleanly when custom saber mods replace
/// the prefab with an empty shell.
class QuestSaberModels {
public:
    void beginGameplay(Zenject::DiContainer* container, GlobalNamespace::ColorManager* colorManager) noexcept;
    void endGameplay() noexcept;

    /// Returns true & populates `out` if a real Beat Saber saber model instantiated with visible
    /// meshes; returns false so the caller keeps glowing fallback bars.
    bool createSaber(bool left, UnityEngine::Transform* hand, RemoteSaberHandle& out) noexcept;

private:
    bool findPrefab() noexcept;

    SafePtr<Zenject::DiContainer> container_;
    SafePtr<GlobalNamespace::ColorManager> colorManager_;
    SafePtrUnity<GlobalNamespace::SaberModelController> prefab_;
    bool searched_ = false;
    UnityEngine::Vector3 saberInHandPos_{0.0f, 0.0f, 0.0f};
    UnityEngine::Quaternion saberInHandRot_{0.0f, 0.0f, 0.0f, 1.0f};
    UnityEngine::Vector3 bottomLocal_{0.0f, 0.0f, 0.0f};
    UnityEngine::Vector3 topLocal_{0.0f, 0.0f, 1.0f};
};

}  // namespace xc::quest
