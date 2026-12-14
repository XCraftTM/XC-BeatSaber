#nullable enable
using HarmonyLib;
using UnityEngine;
using UnityEngine.XR;
using XC.Gamepad.Core;

namespace XC.Gamepad.Patches
{
    /// <summary>
    /// Feeds virtual head/hand poses, menu triggers, scroll input, pause buttons, and rumble
    /// through <see cref="DevicelessVRHelper"/> when running without a VR headset.
    /// Completely inert in VR because real headsets never use <see cref="DevicelessVRHelper"/>.
    /// </summary>
    [HarmonyPatch(typeof(DevicelessVRHelper))]
    internal static class DevicelessVrPatches
    {
        [HarmonyPatch(nameof(DevicelessVRHelper.GetNodePose))]
        [HarmonyPrefix]
        private static bool GetNodePosePrefix(XRNode nodeType, out Vector3 pos, out Quaternion rot, ref bool __result)
        {
            GamepadRuntime? runtime = GamepadRuntime.Current;
            if (runtime == null || !runtime.IsActive || !runtime.OverridePoses)
            {
                pos = Vector3.zero;
                rot = Quaternion.identity;
                return true;
            }

            switch (nodeType)
            {
                case XRNode.Head:
                case XRNode.CenterEye:
                    pos = runtime.HeadPosition;
                    rot = runtime.HeadRotation;
                    __result = true;
                    return false;
                case XRNode.LeftHand:
                    pos = runtime.LeftHandPosition;
                    rot = runtime.LeftHandRotation;
                    __result = true;
                    return false;
                case XRNode.RightHand:
                    pos = runtime.RightHandPosition;
                    rot = runtime.RightHandRotation;
                    __result = true;
                    return false;
                default:
                    pos = Vector3.zero;
                    rot = Quaternion.identity;
                    return true;
            }
        }

        [HarmonyPatch(nameof(DevicelessVRHelper.GetTriggerValue))]
        [HarmonyPrefix]
        private static bool GetTriggerValuePrefix(XRNode node, ref float __result)
        {
            GamepadRuntime? runtime = GamepadRuntime.Current;
            if (runtime == null || !runtime.IsActive || !runtime.OverridePoses)
            {
                return true;
            }

            __result = node == XRNode.LeftHand ? runtime.LeftTriggerValue : runtime.RightTriggerValue;
            return false;
        }

        [HarmonyPatch(nameof(DevicelessVRHelper.GetThumbstickValue))]
        [HarmonyPrefix]
        private static bool GetThumbstickValuePrefix(ref Vector2 __result)
        {
            GamepadRuntime? runtime = GamepadRuntime.Current;
            if (runtime == null || !runtime.IsActive || !runtime.OverridePoses)
            {
                return true;
            }

            __result = runtime.MenuScrollValue;
            return false;
        }

        [HarmonyPatch(nameof(DevicelessVRHelper.GetAnyJoystickMaxAxis))]
        [HarmonyPrefix]
        private static bool GetAnyJoystickMaxAxisPrefix(ref Vector2 __result)
        {
            GamepadRuntime? runtime = GamepadRuntime.Current;
            if (runtime == null || !runtime.IsActive || !runtime.OverridePoses)
            {
                return true;
            }

            __result = runtime.MenuScrollValue;
            return false;
        }

        [HarmonyPatch(nameof(DevicelessVRHelper.GetMenuButton))]
        [HarmonyPrefix]
        private static bool GetMenuButtonPrefix(ref bool __result)
        {
            GamepadRuntime? runtime = GamepadRuntime.Current;
            if (runtime == null || !runtime.IsActive || !runtime.IsInGameplay)
            {
                return true;
            }

            __result = runtime.PauseButtonHeld;
            return false;
        }

        [HarmonyPatch(nameof(DevicelessVRHelper.GetMenuButtonDown))]
        [HarmonyPrefix]
        private static bool GetMenuButtonDownPrefix(ref bool __result)
        {
            GamepadRuntime? runtime = GamepadRuntime.Current;
            if (runtime == null || !runtime.IsActive || !runtime.IsInGameplay)
            {
                return true;
            }

            __result = runtime.PauseButtonDown;
            return false;
        }

        [HarmonyPatch(nameof(DevicelessVRHelper.TriggerHapticPulse))]
        [HarmonyPostfix]
        private static void TriggerHapticPulsePostfix(XRNode node, float duration, float strength)
        {
            GamepadRuntime? runtime = GamepadRuntime.Current;
            if (runtime != null && runtime.IsActive)
            {
                runtime.TriggerHaptic(node, duration, strength);
            }
        }

        [HarmonyPatch(nameof(DevicelessVRHelper.StopHaptics))]
        [HarmonyPostfix]
        private static void StopHapticsPostfix(XRNode node)
        {
            GamepadRuntime? runtime = GamepadRuntime.Current;
            if (runtime != null && runtime.IsActive)
            {
                runtime.StopHaptic(node);
            }
        }
    }
}
