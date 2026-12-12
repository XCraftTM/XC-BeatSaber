#nullable enable
using System;
using System.Linq;
using IPA.Utilities;
using SiraUtil.Logging;
using UnityEngine;
using XC.Multiplayer.Game.Abstractions;
using Zenject;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>
    /// Other players' sabers with the game's own saber model (the prefab of the local
    /// sabers, so saber mods apply too), coloured like the local sabers and with a trail.
    /// </summary>
    /// <remarks>
    /// Verified: 1.40.8 (SaberModelContainer._saberModelControllerPrefab and ._saber,
    /// SaberModelController.InitColor(SaberType), SaberTrail.Setup(Color, IBladeMovementData),
    /// SaberMovementData.AddNewData(top, bottom, TimeHelper.time), Saber._saberBladeTopTransform /
    /// _saberBladeBottomTransform). docs/game-hooks.md H8f.
    /// </remarks>
    internal sealed class SaberModels : ISaberModels
    {
        private readonly DiContainer _container;
        private readonly SiraLog _log;
        private bool _searched;
        private SaberModelController? _prefab;
        private Pose _saberInHand = Pose.identity;
        private Vector3 _bottomLocal = Vector3.zero;
        private Vector3 _topLocal = new Vector3(0f, 0f, 1f);

        public SaberModels(DiContainer container, SiraLog log)
        {
            _container = container;
            _log = log;
        }

        public IRemoteSaber? Create(bool left, Transform hand)
        {
            if (!Find())
            {
                return null;
            }

            GameObject? holderObject = null;
            try
            {
                holderObject = new GameObject(left ? "XcSaberL" : "XcSaberR");
                Transform holder = holderObject.transform;
                holder.SetParent(hand, false);
                holder.localPosition = _saberInHand.position;
                holder.localRotation = _saberInHand.rotation;
                SaberModelController? model = _container.InstantiatePrefab(_prefab).GetComponent<SaberModelController>();
                if (model == null)
                {
                    throw new InvalidOperationException("Saber prefab has no SaberModelController.");
                }

                model.gameObject.SetActive(true);
                model.transform.SetParent(holder, false);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.InitColor(left ? SaberType.SaberA : SaberType.SaberB);

                // Custom saber mods (e.g. CustomSabersLite / SiraUtil) may replace the prefab with a
                // shell that only populates meshes inside SaberModelController.Init(parent, saber).
                // Never hide RemoteAvatar's glowing fallback sabers behind an empty/invisible shell!
                if (!HasVisibleMesh(model.gameObject))
                {
                    UnityEngine.Object.Destroy(holderObject);
                    holderObject = null;
                    _log.Warn($"Instantiated saber prefab '{_prefab?.name}' has no visible meshes; keeping glowing fallback saber.");
                    _prefab = null;
                    return null;
                }

#if BS_1_44_1
                return new RemoteSaber(holder, model, left ? SaberType.SaberA : SaberType.SaberB,
                    _container.TryResolve<ColorManager>(), _container.TryResolve<TimeHelper>(), _bottomLocal, _topLocal);
#else
                return new RemoteSaber(holder, model, left ? SaberType.SaberA : SaberType.SaberB,
                    _container.TryResolve<ColorManager>(), _bottomLocal, _topLocal);
#endif
            }
            catch (Exception ex)
            {
                if (holderObject != null)
                {
                    UnityEngine.Object.Destroy(holderObject);
                }

                _log.Warn($"Saber model failed, using the simple saber: {ex.Message}");
                _prefab = null;
                return null;
            }
        }

        private bool Find()
        {
            if (_prefab != null)
            {
                return true;
            }

            if (_searched)
            {
                return false;
            }

            SaberModelContainer? container = Resources.FindObjectsOfTypeAll<SaberModelContainer>().FirstOrDefault(c => c.gameObject.scene.IsValid());
            if (container == null)
            {
                // Gameplay scene may not have spawned SaberModelContainer yet; allow retry on next tick.
                return false;
            }

            _searched = true;
            SaberModelController? candidate = FieldAccessor<SaberModelContainer, SaberModelController>.Get(container, "_saberModelControllerPrefab");
            if (candidate != null && HasMeshAsset(candidate.gameObject))
            {
                _prefab = candidate;
            }
            else
            {
                // If a custom saber mod swapped _saberModelControllerPrefab to an empty SiraUtil shell,
                // prefer the built-in Beat Saber BasicSaberModel prefab which always has real meshes.
                _prefab = Resources.FindObjectsOfTypeAll<SaberModelController>()
                    .FirstOrDefault(c => c != null && !c.gameObject.scene.IsValid() && HasMeshAsset(c.gameObject));
            }

            Saber saber = FieldAccessor<SaberModelContainer, Saber>.Get(container, "_saber");
            if (saber != null)
            {
                Transform t = saber.transform;
                Transform? bottom = FieldAccessor<Saber, Transform>.Get(saber, "_saberBladeBottomTransform");
                Transform? top = FieldAccessor<Saber, Transform>.Get(saber, "_saberBladeTopTransform");
                if (bottom != null && top != null)
                {
                    _bottomLocal = t.InverseTransformPoint(bottom.position);
                    _topLocal = t.InverseTransformPoint(top.position);
                }

                // Where the saber sits in the tracked hand (VRController), e.g. controller offsets.
                VRController? controller = t.GetComponentInParent<VRController>();
                if (controller != null && controller.transform != t)
                {
                    _saberInHand = new Pose(controller.transform.InverseTransformPoint(t.position), Quaternion.Inverse(controller.transform.rotation) * t.rotation);
                }
            }

            _log.Info($"Saber model for other players: {(_prefab != null ? _prefab.name : "fallback glowing bars")}.");
            return _prefab != null;
        }

        private static bool HasMeshAsset(GameObject go) =>
            go.GetComponentsInChildren<MeshFilter>(true).Any(mf => mf != null && mf.sharedMesh != null);

        private static bool HasVisibleMesh(GameObject go) =>
            go.GetComponentsInChildren<MeshFilter>(false).Any(mf =>
                mf != null && mf.sharedMesh != null &&
                mf.GetComponent<Renderer>() is Renderer r && r.enabled);

        private sealed class RemoteSaber : IRemoteSaber
        {
            private readonly Transform _holder;
            private readonly SaberMovementData _movement = new SaberMovementData();
            private readonly Vector3 _bottomLocal;
            private readonly Vector3 _topLocal;
#if BS_1_44_1
            private readonly TimeHelper? _timeHelper;

            public RemoteSaber(Transform holder, SaberModelController model, SaberType type, ColorManager? colors, TimeHelper? timeHelper, Vector3 bottomLocal, Vector3 topLocal)
            {
                _holder = holder;
                _timeHelper = timeHelper;
#else
            public RemoteSaber(Transform holder, SaberModelController model, SaberType type, ColorManager? colors, Vector3 bottomLocal, Vector3 topLocal)
            {
                _holder = holder;
#endif
                _bottomLocal = bottomLocal;
                _topLocal = topLocal;
                Update();
                SaberTrail? trail = FieldAccessor<SaberModelController, SaberTrail>.Get(model, "_saberTrail");
                if (trail != null)
                {
                    Color color = colors != null ? colors.ColorForSaberType(type) : Color.white;
                    trail.Setup(color.linear, _movement);
                }
            }

            public void Update()
            {
                if (_holder != null)
                {
#if BS_1_44_1
                    float now = _timeHelper != null ? _timeHelper.Time : Time.time;
                    _movement.AddNewData(_holder.TransformPoint(_topLocal), _holder.TransformPoint(_bottomLocal), now);
#else
                    _movement.AddNewData(_holder.TransformPoint(_topLocal), _holder.TransformPoint(_bottomLocal), TimeHelper.time);
#endif
                }
            }

            public void SetVisible(bool visible)
            {
                if (_holder != null && _holder.gameObject.activeSelf != visible)
                {
                    _holder.gameObject.SetActive(visible);
                }
            }

            public void Destroy()
            {
                if (_holder != null)
                {
                    UnityEngine.Object.Destroy(_holder.gameObject);
                }
            }
        }
    }
}
