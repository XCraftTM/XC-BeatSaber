#include "quest/xc_saber_models.hpp"

#include <exception>
#include <string>

#include "GlobalNamespace/ColorManager.hpp"
#include "GlobalNamespace/IBladeMovementData.hpp"
#include "GlobalNamespace/Saber.hpp"
#include "GlobalNamespace/SaberModelContainer.hpp"
#include "GlobalNamespace/SaberModelController.hpp"
#include "GlobalNamespace/SaberMovementData.hpp"
#include "GlobalNamespace/SaberTrail.hpp"
#include "GlobalNamespace/SaberTrailRenderer.hpp"
#include "GlobalNamespace/SaberType.hpp"
#include "GlobalNamespace/SetSaberFakeGlowColor.hpp"
#include "GlobalNamespace/SetSaberGlowColor.hpp"
#include "GlobalNamespace/TimeHelper.hpp"
#include "GlobalNamespace/VRController.hpp"
#include "UnityEngine/Color.hpp"
#include "UnityEngine/GameObject.hpp"
#include "UnityEngine/Mesh.hpp"
#include "UnityEngine/MeshFilter.hpp"
#include "UnityEngine/Object.hpp"
#include "UnityEngine/Quaternion.hpp"
#include "UnityEngine/Renderer.hpp"
#include "UnityEngine/Resources.hpp"
#include "UnityEngine/SceneManagement/Scene.hpp"
#include "UnityEngine/Time.hpp"
#include "UnityEngine/Transform.hpp"
#include "UnityEngine/Vector3.hpp"
#include "Zenject/DiContainer.hpp"
#include "quest/bs_compat.hpp"
#include "paper2_scotland2/shared/logger.hpp"

namespace xc::quest {
namespace {

constexpr auto SLog = Paper::ConstLoggerContext("XC.SaberModels");

template <typename T>
inline T* safeUnityPtr(UnityW<T> w) noexcept {
    return w ? w.ptr() : nullptr;
}

bool hasMeshAsset(UnityEngine::GameObject* go) noexcept {
    try {
        if (!go) return false;
        auto filters = go->GetComponentsInChildren<UnityEngine::MeshFilter*>(true);
        if (!filters) return false;
        for (int i = 0; i < static_cast<int>(filters.size()); ++i) {
            auto* mf = filters[i];
            if (!mf) continue;
            if (safeUnityPtr(mf->get_sharedMesh()) != nullptr) {
                return true;
            }
        }
    } catch (...) {
    }
    return false;
}

bool hasVisibleMesh(UnityEngine::GameObject* go) noexcept {
    try {
        if (!go) return false;
        auto filters = go->GetComponentsInChildren<UnityEngine::MeshFilter*>(false);
        if (!filters) return false;
        for (int i = 0; i < static_cast<int>(filters.size()); ++i) {
            auto* mf = filters[i];
            if (!mf || safeUnityPtr(mf->get_sharedMesh()) == nullptr) continue;
            auto* r = mf->GetComponent<UnityEngine::Renderer*>();
            if (r && r->get_enabled()) {
                return true;
            }
        }
    } catch (...) {
    }
    return false;
}

void injectColorManagerDefensive(GlobalNamespace::SaberModelController* model,
                                 GlobalNamespace::ColorManager* cm) noexcept {
    if (!model || !cm) return;
    try {
        if (!model->_colorManager) {
            model->_colorManager = cm;
        }
        if (auto glowArr = model->_setSaberGlowColors) {
            for (int i = 0; i < static_cast<int>(glowArr.size()); ++i) {
                if (auto* g = safeUnityPtr(glowArr[i])) {
                    if (!g->_colorManager) g->_colorManager = cm;
                }
            }
        }
        if (auto fakeArr = model->_setSaberFakeGlowColors) {
            for (int i = 0; i < static_cast<int>(fakeArr.size()); ++i) {
                if (auto* fg = safeUnityPtr(fakeArr[i])) {
                    if (!fg->_colorManager) fg->_colorManager = cm;
                }
            }
        }
        if (auto* go = safeUnityPtr(model->get_gameObject())) {
            if (auto childGlows = go->GetComponentsInChildren<GlobalNamespace::SetSaberGlowColor*>(true)) {
                for (int i = 0; i < static_cast<int>(childGlows.size()); ++i) {
                    if (auto* g = childGlows[i]) {
                        if (!g->_colorManager) g->_colorManager = cm;
                    }
                }
            }
            if (auto childFakes = go->GetComponentsInChildren<GlobalNamespace::SetSaberFakeGlowColor*>(true)) {
                for (int i = 0; i < static_cast<int>(childFakes.size()); ++i) {
                    if (auto* fg = childFakes[i]) {
                        if (!fg->_colorManager) fg->_colorManager = cm;
                    }
                }
            }
        }
    } catch (...) {
    }
}

}  // namespace

void RemoteSaberHandle::update() noexcept {
    try {
        if (!holder.isAlive() || !movement) return;
        auto* t = safeUnityPtr(holder->get_transform());
        if (!t) return;
        float nowTime = 0.0f;
#ifdef XC_BS_1_45_3
        nowTime = timeHelper.isAlive() ? timeHelper->get_Time() : UnityEngine::Time::get_time();
#else
        nowTime = GlobalNamespace::TimeHelper::get_time();
#endif
        movement->AddNewData(
            t->TransformPoint(topLocal),
            t->TransformPoint(bottomLocal),
            nowTime);
    } catch (...) {
    }
}

void RemoteSaberHandle::setVisible(bool visible) noexcept {
    try {
        if (!holder.isAlive()) return;
        if (holder->get_activeSelf() != visible) {
            holder->SetActive(visible);
        }
    } catch (...) {
    }
}

void RemoteSaberHandle::destroy() noexcept {
    try {
        if (holder.isAlive()) {
            // Explicitly disable SaberTrail and destroy its scene-root SaberTrailRenderer before
            // destroying holder so SaberTrail::LateUpdate can never call UpdateMesh on a dead renderer
            // (which triggers NoodleExtensions' Hook_SaberTrailRenderer_UpdateMesh abort during scene unload).
            auto trails = holder->GetComponentsInChildren<GlobalNamespace::SaberTrail*>(true);
            if (trails) {
                for (int i = 0; i < static_cast<int>(trails.size()); ++i) {
                    auto* trail = trails[i];
                    if (!trail) continue;
                    trail->set_enabled(false);
                    if (auto* tr = safeUnityPtr(trail->_trailRenderer)) {
                        if (auto* trGo = safeUnityPtr(tr->get_gameObject())) {
                            UnityEngine::Object::Destroy(trGo);
                        }
                    }
                    trail->_trailRenderer = nullptr;
                }
            }
            holder->SetActive(false);
            UnityEngine::Object::Destroy(holder.ptr());
        }
    } catch (...) {
    }
    holder.clear();
    movement.clear();
#ifdef XC_BS_1_45_3
    timeHelper.clear();
#endif
}

void QuestSaberModels::beginGameplay(Zenject::DiContainer* container,
                                     GlobalNamespace::ColorManager* colorManager) noexcept {
    endGameplay();
    try {
        if (container) {
            container_ = container;
        }
        if (colorManager) {
            colorManager_ = colorManager;
        } else if (container) {
            if (auto* resolved = container->TryResolve<GlobalNamespace::ColorManager*>()) {
                colorManager_ = resolved;
            }
        }
    } catch (...) {
    }
}

void QuestSaberModels::endGameplay() noexcept {
    container_.clear();
    colorManager_.clear();
    prefab_.clear();
    searched_ = false;
    saberInHandPos_ = UnityEngine::Vector3(0.0f, 0.0f, 0.0f);
    saberInHandRot_ = UnityEngine::Quaternion(0.0f, 0.0f, 0.0f, 1.0f);
    bottomLocal_ = UnityEngine::Vector3(0.0f, 0.0f, 0.0f);
    topLocal_ = UnityEngine::Vector3(0.0f, 0.0f, 1.0f);
}

bool QuestSaberModels::findPrefab() noexcept {
    if (prefab_.isAlive()) {
        return true;
    }
    if (searched_) {
        return false;
    }

    try {
        GlobalNamespace::SaberModelContainer* foundContainer = nullptr;
        auto containers = UnityEngine::Resources::FindObjectsOfTypeAll<GlobalNamespace::SaberModelContainer*>();
        if (containers) {
            for (int i = 0; i < static_cast<int>(containers.size()); ++i) {
                auto* c = containers[i];
                if (!c) continue;
                auto* go = safeUnityPtr(c->get_gameObject());
                if (go && go->get_scene().IsValid()) {
                    foundContainer = c;
                    break;
                }
            }
        }

        if (!foundContainer) {
            // Gameplay scene may not have spawned SaberModelContainer yet; retry next frame.
            return false;
        }

        searched_ = true;

        if (!container_ && foundContainer->_container) {
            container_ = foundContainer->_container;
        }
        if (!colorManager_ && container_) {
            try {
                if (auto* resolved = container_->TryResolve<GlobalNamespace::ColorManager*>()) {
                    colorManager_ = resolved;
                }
            } catch (...) {
            }
        }

        GlobalNamespace::SaberModelController* resolvedPrefab = nullptr;
        if (auto* candidate = safeUnityPtr(foundContainer->_saberModelControllerPrefab)) {
            if (auto* candGo = safeUnityPtr(candidate->get_gameObject()); candGo && hasMeshAsset(candGo)) {
                resolvedPrefab = candidate;
            }
        }

        if (!resolvedPrefab) {
            // If Qosmetics / custom saber mod swapped _saberModelControllerPrefab to an empty shell,
            // prefer Beat Saber's built-in BasicSaberModel asset which always has real meshes.
            auto allModels = UnityEngine::Resources::FindObjectsOfTypeAll<GlobalNamespace::SaberModelController*>();
            if (allModels) {
                for (int i = 0; i < static_cast<int>(allModels.size()); ++i) {
                    auto* c = allModels[i];
                    if (!c) continue;
                    auto* go = safeUnityPtr(c->get_gameObject());
                    if (go && !go->get_scene().IsValid() && hasMeshAsset(go)) {
                        resolvedPrefab = c;
                        break;
                    }
                }
            }
        }

        if (resolvedPrefab) {
            prefab_ = resolvedPrefab;
        }

        if (auto* saber = safeUnityPtr(foundContainer->_saber)) {
            if (auto* t = safeUnityPtr(saber->get_transform())) {
                auto* bottom = safeUnityPtr(saber->_saberBladeBottomTransform);
                auto* top = safeUnityPtr(saber->_saberBladeTopTransform);
                if (bottom && top) {
                    bottomLocal_ = t->InverseTransformPoint(bottom->get_position());
                    topLocal_ = t->InverseTransformPoint(top->get_position());
                }

                // Capture where the saber sits inside the tracked VRController (controller offsets).
                if (auto* controller = t->GetComponentInParent<GlobalNamespace::VRController*>()) {
                    auto* ctrlTf = safeUnityPtr(controller->get_transform());
                    if (ctrlTf && ctrlTf != t) {
                        saberInHandPos_ = ctrlTf->InverseTransformPoint(t->get_position());
                        saberInHandRot_ = UnityEngine::Quaternion::op_Multiply(
                            UnityEngine::Quaternion::Inverse(ctrlTf->get_rotation()),
                            t->get_rotation());
                    }
                }
            }
        }

        std::string prefabName = "fallback glowing bars";
        if (prefab_.isAlive()) {
            if (auto n = prefab_->get_name()) {
                prefabName = static_cast<std::string>(n);
            } else {
                prefabName = "SaberModelController";
            }
        }
        SLog.info("Saber model for other players: {}.", prefabName);
        return prefab_.isAlive();
    } catch (const std::exception& e) {
        SLog.warn("findPrefab failed: {}", e.what());
        searched_ = true;
        prefab_.clear();
        return false;
    } catch (...) {
        searched_ = true;
        prefab_.clear();
        return false;
    }
}

bool QuestSaberModels::createSaber(bool left, UnityEngine::Transform* hand, RemoteSaberHandle& out) noexcept {
    out.destroy();
    if (!hand || !findPrefab()) {
        return false;
    }

    UnityEngine::GameObject* holderGo = nullptr;
    UnityEngine::GameObject* instGo = nullptr;
    bool parentedToHolder = false;

    auto cleanupOnFail = [&]() noexcept {
        try {
            if (instGo && !parentedToHolder) {
                UnityEngine::Object::Destroy(instGo);
            }
            if (holderGo) {
                UnityEngine::Object::Destroy(holderGo);
            }
        } catch (...) {
        }
        instGo = nullptr;
        holderGo = nullptr;
    };

    try {
        holderGo = UnityEngine::GameObject::New_ctor(left ? "XcSaberL" : "XcSaberR");
        if (!holderGo) return false;
        auto* holderTf = safeUnityPtr(holderGo->get_transform());
        if (!holderTf) {
            cleanupOnFail();
            return false;
        }
        holderTf->SetParent(hand, false);
        holderTf->set_localPosition(saberInHandPos_);
        holderTf->set_localRotation(saberInHandRot_);

        auto* prefabPtr = prefab_.ptr();
        if (container_) {
            try {
                instGo = safeUnityPtr(container_->InstantiatePrefab(static_cast<UnityEngine::Object*>(prefabPtr)));
            } catch (const std::exception& e) {
                SLog.warn("DiContainer::InstantiatePrefab failed, falling back to Object::Instantiate: {}", e.what());
                instGo = nullptr;
            } catch (...) {
                instGo = nullptr;
            }
        }

        if (!instGo) {
            auto* prefabGo = safeUnityPtr(prefabPtr->get_gameObject());
            if (!prefabGo) {
                cleanupOnFail();
                prefab_.clear();
                return false;
            }
            auto rawInst = UnityEngine::Object::Instantiate(static_cast<UnityEngine::Object*>(prefabGo));
            if (auto* objPtr = safeUnityPtr(rawInst)) {
                if (auto castOpt = il2cpp_utils::try_cast<UnityEngine::GameObject>(objPtr); castOpt.has_value()) {
                    instGo = castOpt.value();
                }
            }
        }

        if (!instGo) {
            cleanupOnFail();
            prefab_.clear();
            return false;
        }

        auto* model = instGo->GetComponent<GlobalNamespace::SaberModelController*>();
        if (!model) {
            SLog.warn("Instantiated saber prefab has no SaberModelController; keeping fallback saber.");
            cleanupOnFail();
            prefab_.clear();
            return false;
        }

        GlobalNamespace::ColorManager* cm = colorManager_ ? colorManager_.ptr() : nullptr;
        if (!cm && container_) {
            try {
                cm = container_->TryResolve<GlobalNamespace::ColorManager*>();
                if (cm) colorManager_ = cm;
            } catch (...) {
            }
        }
        if (!cm && model->_colorManager) {
            cm = model->_colorManager;
            colorManager_ = cm;
        }

        // Defensively populate _colorManager on model and all SetSaberGlowColor / SetSaberFakeGlowColor
        // children so InitColor never throws even if Object::Instantiate fallback ran.
        injectColorManagerDefensive(model, cm);

        instGo->SetActive(true);
        if (auto* modelTf = safeUnityPtr(model->get_transform())) {
            modelTf->SetParent(holderTf, false);
            parentedToHolder = true;
            modelTf->set_localPosition(UnityEngine::Vector3::get_zero());
            modelTf->set_localRotation(UnityEngine::Quaternion::get_identity());
        } else {
            cleanupOnFail();
            prefab_.clear();
            return false;
        }

        const auto saberType = left ? GlobalNamespace::SaberType::SaberA : GlobalNamespace::SaberType::SaberB;
        if (model->_colorManager) {
            model->InitColor(saberType);
        }

        // Never hide remote avatars' glowing fallback sabers behind an empty/invisible custom saber shell.
        if (!hasVisibleMesh(instGo)) {
            std::string nameStr;
            if (auto n = prefabPtr->get_name()) nameStr = static_cast<std::string>(n);
            SLog.warn("Instantiated saber prefab '{}' has no visible meshes; keeping glowing fallback saber.", nameStr);
            cleanupOnFail();
            prefab_.clear();
            return false;
        }

        auto* movement = GlobalNamespace::SaberMovementData::New_ctor();
        out.holder = holderGo;
        out.movement = movement;
#ifdef XC_BS_1_45_3
        GlobalNamespace::TimeHelper* th = nullptr;
        if (auto* cont = container_.ptr()) {
            th = cont->TryResolve<GlobalNamespace::TimeHelper*>();
        }
        if (!th) {
            auto allTh = UnityEngine::Resources::FindObjectsOfTypeAll<GlobalNamespace::TimeHelper*>();
            if (allTh && allTh.size() > 0) th = allTh[0];
        }
        out.timeHelper = th;
#endif
        out.bottomLocal = bottomLocal_;
        out.topLocal = topLocal_;
        out.update();

        if (auto* trail = safeUnityPtr(model->_saberTrail)) {
            UnityEngine::Color col = cm
                                         ? cm->ColorForSaberType(saberType)
                                         : (left ? UnityEngine::Color(0.784f, 0.078f, 0.078f, 1.0f)
                                                 : UnityEngine::Color(0.157f, 0.557f, 0.824f, 1.0f));
#ifdef XC_BS_1_45_3
            trail->Setup(col.get_linear(), movement->i___GlobalNamespace__IBladeMovementData(), saberType);
#else
            trail->Setup(col.get_linear(), movement->i___GlobalNamespace__IBladeMovementData());
#endif
        }

        return true;
    } catch (const std::exception& e) {
        SLog.warn("Saber model failed, using fallback saber: {}", e.what());
        cleanupOnFail();
        out.destroy();
        prefab_.clear();
        return false;
    } catch (...) {
        cleanupOnFail();
        out.destroy();
        prefab_.clear();
        return false;
    }
}

}  // namespace xc::quest
