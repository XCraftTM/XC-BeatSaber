#nullable enable
using System.Linq;
using UnityEngine;
using UnityEngine.XR;
using XC.Multiplayer.Game.Abstractions;
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>
    /// Reads the head (main camera) and hands (VRController, left/right node) of whatever
    /// scene is active. Lives in the app context so it works in menu and levels alike.
    /// </summary>
    /// <remarks>Verified: 1.40.8 (HMLib/VRController: node, position, rotation).</remarks>
    internal sealed class PoseSource : IPoseSource
    {
        private const float LookupIntervalSec = 1f;

        private VRController? _left;
        private VRController? _right;
        private float _nextLookupTime;

        public bool TryGetPose(out PlayerPose pose)
        {
            pose = new PlayerPose();
            Camera? camera = Camera.main;
            if (camera == null)
            {
                return false;
            }

            RefreshControllers();
            pose.Head = ToArray(camera.transform.position, camera.transform.rotation);
            if (_left != null && _left.isActiveAndEnabled)
            {
                pose.LeftHand = ToArray(_left.position, _left.rotation);
            }

            if (_right != null && _right.isActiveAndEnabled)
            {
                pose.RightHand = ToArray(_right.position, _right.rotation);
            }

            return true;
        }

        private void RefreshControllers()
        {
            bool stale = _left == null || _right == null || !_left.isActiveAndEnabled || !_right.isActiveAndEnabled;
            if (!stale || Time.unscaledTime < _nextLookupTime)
            {
                return;
            }

            // Menu and level have their own controllers; only active ones count.
            _nextLookupTime = Time.unscaledTime + LookupIntervalSec;
            VRController[] controllers = Object.FindObjectsOfType<VRController>();
            _left = controllers.FirstOrDefault(c => c.node == XRNode.LeftHand);
            _right = controllers.FirstOrDefault(c => c.node == XRNode.RightHand);
        }

        private static float[] ToArray(Vector3 p, Quaternion r) => new[] { p.x, p.y, p.z, r.x, r.y, r.z, r.w };
    }
}
