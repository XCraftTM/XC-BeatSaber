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

            try
            {
                var holder = new GameObject(left ? "XcSaberL" : "XcSaberR").transform;
                holder.SetParent(hand, false);
                holder.localPosition = _saberInHand.position;
                holder.localRotation = _saberInHand.rotation;
                SaberModelController model = _container.InstantiatePrefab(_prefab).GetComponent<SaberModelController>();
                model.transform.SetParent(holder, false);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.InitColor(left ? SaberType.SaberA : SaberType.SaberB);
                return new RemoteSaber(holder, model, left ? SaberType.SaberA : SaberType.SaberB, _container.TryResolve<ColorManager>(), _bottomLocal, _topLocal);
            }
            catch (Exception ex)
            {
                _log.Warn($"Saber model failed, using the simple saber: {ex.Message}");
                _prefab = null;
                return null;
            }
        }

        private bool Find()
        {
            if (_searched)
            {
                return _prefab != null;
            }

            _searched = true;
            SaberModelContainer? container = Resources.FindObjectsOfTypeAll<SaberModelContainer>().FirstOrDefault(c => c.gameObject.scene.IsValid());
            if (container == null)
            {
                return false;
            }

            _prefab = FieldAccessor<SaberModelContainer, SaberModelController>.Get(container, "_saberModelControllerPrefab");
            if (_prefab != null && _prefab.GetType() != typeof(SaberModelController))
            {
                // A saber mod (e.g. CustomSabersLite) replaced the model with its own controller,
                // which only draws after the mod's own setup with a real Saber; a copy stayed
                // invisible. Other players get the game's own model (we do not know their sabers).
                SaberModelController? original = OriginalModel();
                _log.Info($"Saber model replaced by a mod ({_prefab.GetType().Name}); other players use the game's model: {(original != null ? original.name : "not found")}.");
                _prefab = original;
            }

            Saber saber = FieldAccessor<SaberModelContainer, Saber>.Get(container, "_saber");
            if (saber != null)
            {
                Transform t = saber.transform;
                _bottomLocal = t.InverseTransformPoint(FieldAccessor<Saber, Transform>.Get(saber, "_saberBladeBottomTransform").position);
                _topLocal = t.InverseTransformPoint(FieldAccessor<Saber, Transform>.Get(saber, "_saberBladeTopTransform").position);

                // Where the saber sits in the tracked hand (VRController), e.g. controller offsets.
                VRController? controller = t.GetComponentInParent<VRController>();
                if (controller != null && controller.transform != t)
                {
                    _saberInHand = new Pose(controller.transform.InverseTransformPoint(t.position), Quaternion.Inverse(controller.transform.rotation) * t.rotation);
                }
            }

            _log.Info($"Saber model for other players: {(_prefab != null ? _prefab.name : "none")}.");
            return _prefab != null;
        }

        /// <summary>
        /// The game's own saber model: the prefab the game's saber container asset refers to
        /// (mods only swap it in the scene instance), else any unmodified model asset.
        /// </summary>
        private SaberModelController? OriginalModel()
        {
            SaberModelController? fromAsset = Resources.FindObjectsOfTypeAll<SaberModelContainer>()
                .Where(c => !c.gameObject.scene.IsValid())
                .Select(c => FieldAccessor<SaberModelContainer, SaberModelController>.Get(c, "_saberModelControllerPrefab"))
                .FirstOrDefault(m => m != null && m.GetType() == typeof(SaberModelController));
            if (fromAsset != null)
            {
                return fromAsset;
            }

            var candidates = Resources.FindObjectsOfTypeAll<SaberModelController>()
                .Where(m => m.GetType() == typeof(SaberModelController) && !m.gameObject.scene.IsValid()).ToList();
            _log.Info($"Unmodified saber models found: {string.Join(", ", candidates.Select(m => m.name))}.");
            return candidates.FirstOrDefault(m => m.name.IndexOf("Hologram", StringComparison.Ordinal) < 0) ?? candidates.FirstOrDefault();
        }

        private sealed class RemoteSaber : IRemoteSaber
        {
            private readonly Transform _holder;
            private readonly SaberMovementData _movement = new SaberMovementData();
            private readonly Vector3 _bottomLocal;
            private readonly Vector3 _topLocal;

            public RemoteSaber(Transform holder, SaberModelController model, SaberType type, ColorManager? colors, Vector3 bottomLocal, Vector3 topLocal)
            {
                _holder = holder;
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
                    _movement.AddNewData(_holder.TransformPoint(_topLocal), _holder.TransformPoint(_bottomLocal), TimeHelper.time);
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
