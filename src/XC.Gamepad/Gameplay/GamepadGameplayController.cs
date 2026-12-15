#nullable enable
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SiraUtil.Submissions;
using UnityEngine;
using XC.Gamepad.CameraControl;
using XC.Gamepad.Core;
using XC.Gamepad.Input;
using XC.Gamepad.Math;
using XC.Gamepad.Patches;
using Zenject;
using IPALogger = IPA.Logging.Logger;

namespace XC.Gamepad.Gameplay
{
    /// <summary>
    /// Gameplay driver for XC.Gamepad:
    /// - Enforces strict score submission safety (never leaks Gamepad plays to VR leaderboards).
    /// - Drives left/right sabers via dual analog sticks (with optional note-assist and bomb avoidance)
    ///   or mouse + keyboard mode.
    /// - Supports trigger lean/crouch wall dodging, subtle camera sway, 90/360° track rotation,
    ///   and pause-menu pointer navigation.
    /// </summary>
    internal sealed class GamepadGameplayController : IInitializable, ITickable, IDisposable
    {
        private const string SubmissionSource = "XC.Gamepad";
        private const float DefaultSaberZ = 0.30f;
        private const float RestOffsetX = 0.42f;
        private const float RestHeightY = 1.15f;
        private const float ControllableBaseMoveSpeed = 7.5f;
        // Hard linear velocity ceiling (at 1.0x movement speed) so AutoPos glides silkily and can NEVER jump/teleport.
        private const float BaseMaxAutoPosMetersPerSec = 8.5f;
        // ±88° gives a full 176° swing arc — comfortably exceeding Beat Saber's 100° pre-swing + 60° post-swing (160°) requirement.
        private const float MaxSwingAngleDeg = 88f;

        private static readonly FieldInfo? NoteMovementField = AccessTools.Field(typeof(NoteController), "_noteMovement");
        private static readonly FieldInfo? NoteMovementJumpField = AccessTools.Field(typeof(NoteMovement), "_jump");
        private static readonly FieldInfo? NoteJumpStartOffsetField = AccessTools.Field(typeof(NoteJump), "_startOffset");
        private static readonly FieldInfo? NoteJumpEndOffsetField = AccessTools.Field(typeof(NoteJump), "_endOffset");
        private static readonly FieldInfo? NoteJumpGravityBaseField = AccessTools.Field(typeof(NoteJump), "_gravityBase");
        private static readonly FieldInfo? NoteJumpMovementProviderField = AccessTools.Field(typeof(NoteJump), "_variableMovementDataProvider");

        private sealed class HandMotionState
        {
            public Vector3 AutoPos;
            public float LockedClusterTime = float.NegativeInfinity;
            public Vector2 LockedClusterTarget;
            public Vector2 HeldAim;
            public float CurrentPitch;
            public float CurrentYaw;
            public float CurrentRoll;
            public float PitchVelocity;
            public float YawVelocity;
            public float RollVelocity;
            public Vector3 Position;
            public Quaternion Rotation = Quaternion.identity;
            public float HazardRetractZ;

            public void Reset(bool isLeft, Vector3 restPos, float saberZ, float armRadius)
            {
                AutoPos = new Vector3(restPos.x, restPos.y, 0f);
                LockedClusterTime = float.NegativeInfinity;
                LockedClusterTarget = new Vector2(restPos.x, restPos.y);
                // Relaxed natural downward ready stance (like real VR players waiting for the first note).
                HeldAim = new Vector2(isLeft ? -0.18f : 0.18f, -0.75f);
                CurrentPitch = -HeldAim.y * MaxSwingAngleDeg;
                CurrentYaw = HeldAim.x * MaxSwingAngleDeg;
                CurrentRoll = -HeldAim.x * 16f;
                PitchVelocity = 0f;
                YawVelocity = 0f;
                RollVelocity = 0f;
                Rotation = Quaternion.Euler(CurrentPitch, CurrentYaw, CurrentRoll);
                HazardRetractZ = 0f;

                Vector3 pivot = new Vector3(AutoPos.x, AutoPos.y, saberZ - armRadius);
                Position = pivot + (Rotation * new Vector3(0f, 0f, armRadius));
            }
        }

        private readonly GamepadRuntime _runtime;
        private readonly NoteTracker _noteTracker;
        private readonly GameplayCoreSceneSetupData _setupData;
        private readonly AudioTimeSyncController _audioTimeSync;
        private readonly MainCamera _mainCamera;
        private readonly IGamePause? _gamePause;
        private readonly Submission? _submission;
        private readonly SettingsManager? _settingsManager;
        private readonly IPALogger _logger;
        private readonly GamepadCameraBridge _cameraBridge = new GamepadCameraBridge();
        private readonly HandMotionState _leftHand = new HandMotionState();
        private readonly HandMotionState _rightHand = new HandMotionState();
        private readonly List<NoteController> _leftClusterBuffer = new List<NoteController>(8);
        private readonly List<NoteController> _rightClusterBuffer = new List<NoteController>(8);
        private readonly List<GamepadNoteTarget> _targetBuffer = new List<GamepadNoteTarget>(8);

        private IDisposable? _beatLeaderFpfcToken;
        private bool _isOneSaber;

        private Vector3 _headOffset = Vector3.zero;
        private float _pauseYaw;
        private float _pausePitch;
        private Vector2 _mouseSaberCursor;

        public GamepadGameplayController(
            GamepadRuntime runtime,
            NoteTracker noteTracker,
            GameplayCoreSceneSetupData setupData,
            AudioTimeSyncController audioTimeSync,
            MainCamera mainCamera,
            [InjectOptional] IGamePause? gamePause,
            [InjectOptional] Submission? submission,
            [InjectOptional] SettingsManager? settingsManager,
            IPALogger logger)
        {
            _runtime = runtime;
            _noteTracker = noteTracker;
            _setupData = setupData;
            _audioTimeSync = audioTimeSync;
            _mainCamera = mainCamera;
            _gamePause = gamePause;
            _submission = submission;
            _settingsManager = settingsManager;
            _logger = logger;
        }

        public void Initialize()
        {
            string? charName = _setupData.beatmapKey.beatmapCharacteristic?.serializedName;
            bool isCustomGamepadChar = GamepadMath.IsGamepadCharacteristicName(charName);
            bool active = _runtime.IsActive;

            _isOneSaber = !string.IsNullOrEmpty(charName)
                && charName!.IndexOf("OneSaber", StringComparison.OrdinalIgnoreCase) >= 0;

            ApplySubmissionPolicy(active, isCustomGamepadChar, charName ?? "Unknown");

            if (!active)
            {
                return;
            }

            _runtime.IsInGameplay = true;
            _runtime.IsGameplayPaused = false;
            _runtime.OverridePoses = true;

            _cameraBridge.SuspendFpfcAndEnableControllers(_mainCamera);

            float z = DefaultSaberZ + _runtime.Config.SaberZOffset;
            float armRadius = _runtime.Config.AddedSaberMovement;
            _leftHand.Reset(isLeft: true, new Vector3(-RestOffsetX, RestHeightY, 0f), z, armRadius);
            _rightHand.Reset(isLeft: false, new Vector3(RestOffsetX, RestHeightY, 0f), z, armRadius);
            _headOffset = Vector3.zero;
            _pauseYaw = 0f;
            _pausePitch = 0f;
            _mouseSaberCursor = Vector2.zero;

            _logger.Info($"XC.Gamepad gameplay started (characteristic={charName}, oneSaber={_isOneSaber}, controller={_runtime.ActiveControllerLabel}, camera={GamepadCameraBridge.DescribeCameraPipeline(_runtime.Config)}).");
        }

        public void Tick()
        {
            if (!_runtime.IsActive)
            {
                return;
            }

            _cameraBridge.EnsureControllersEnabled();
            GamepadSnapshot input = _runtime.Snapshot;
            bool paused = _gamePause != null && _gamePause.isPaused;
            _runtime.IsGameplayPaused = paused;
            _runtime.OverridePoses = true;
            _runtime.PauseButtonHeld = input.PauseHeld;
            _runtime.PauseButtonDown = input.PauseDown;

            if (paused)
            {
                UpdatePausePointer(input);
                return;
            }

            UpdateGameplayPoses(input);
        }

        public void Dispose()
        {
            _runtime.IsInGameplay = false;
            _runtime.IsGameplayPaused = false;
            _runtime.OverridePoses = false;
            _runtime.PauseButtonHeld = false;
            _runtime.PauseButtonDown = false;
            _runtime.StopAllHaptics();

            _beatLeaderFpfcToken?.Dispose();
            _beatLeaderFpfcToken = null;
            _cameraBridge.Dispose();
        }

        private void ApplySubmissionPolicy(bool isGamepadActive, bool isCustomGamepadChar, string charName)
        {
            bool shouldBlock = GamepadMath.ShouldBlockScoreSubmission(
                isGamepadActive,
                isCustomGamepadChar,
                _runtime.Config.AllowCustomLeaderboardUpload);

            if (shouldBlock)
            {
                string reason = isGamepadActive
                    ? (isCustomGamepadChar
                        ? "Custom -XC_Gamepad leaderboard upload is disabled in XC.Gamepad settings."
                        : $"XC.Gamepad active on non-gamepad characteristic '{charName}'.")
                    : $"Playing custom '{charName}' characteristic with a VR headset.";
                _submission?.DisableScoreSubmission(SubmissionSource, reason);
                _logger.Info($"XC.Gamepad: score submission disabled ({reason})");
            }
            else if (isGamepadActive && isCustomGamepadChar)
            {
                // Dedicated -XC_Gamepad custom characteristic leaderboard upload (VR boards remain strictly blocked).
                _beatLeaderFpfcToken = BeatLeaderCompatPatch.TemporarilyClearForceFpfc();
                _logger.Info($"XC.Gamepad: custom BeatLeader leaderboard upload enabled for '{charName}'.");
            }
        }

        private void UpdatePausePointer(GamepadSnapshot input)
        {
            float dt = Time.unscaledDeltaTime;
            Vector2 stick = input.RightStick.sqrMagnitude >= input.LeftStick.sqrMagnitude
                ? input.RightStick
                : input.LeftStick;

            _pauseYaw = Mathf.Clamp(_pauseYaw + stick.x * 105f * _runtime.Config.JoystickLookSpeed * dt, -90f, 90f);
            _pausePitch = Mathf.Clamp(_pausePitch - stick.y * 105f * _runtime.Config.JoystickLookSpeed * dt, -55f, 55f);

            if (Application.isFocused)
            {
                _pauseYaw = Mathf.Clamp(_pauseYaw + input.MouseDelta.x * 0.18f * _runtime.Config.MouseLookSpeed, -90f, 90f);
                _pausePitch = Mathf.Clamp(_pausePitch - input.MouseDelta.y * 0.18f * _runtime.Config.MouseLookSpeed, -55f, 55f);
            }

            Quaternion rot = Quaternion.Euler(_pausePitch, _pauseYaw, 0f);
            Vector3 headPos = new Vector3(0f, _runtime.Config.CameraHeight, _runtime.Config.CameraZOffset);
            _runtime.HeadPosition = headPos;
            _runtime.HeadRotation = rot;
            _runtime.RightHandPosition = headPos + (rot * new Vector3(0.08f, -0.14f, 0.25f));
            _runtime.RightHandRotation = rot;
            _runtime.LeftHandPosition = new Vector3(0f, -100f, 0f);
            _runtime.LeftHandRotation = Quaternion.identity;
            _runtime.RightTriggerValue = (input.MenuSelectHeld || (Application.isFocused && input.MouseLeftHeld)) ? 1f : 0f;
            _runtime.LeftTriggerValue = 0f;
            _runtime.MenuScrollValue = Vector2.zero;

            ApplyDesktopCamera(headPos, rot);
        }

        private void UpdateGameplayPoses(GamepadSnapshot input)
        {
            float dt = Time.deltaTime;
            float songTime = _audioTimeSync != null ? _audioTimeSync.songTime : 0f;

            // Head lean & crouch from triggers (or Q/E/C keys).
            float lt = input.LeftTrigger;
            float rt = input.RightTrigger;
            if (input.KeyboardLeanLeft)
            {
                lt = 1f;
            }

            if (input.KeyboardLeanRight)
            {
                rt = 1f;
            }

            if (input.KeyboardCrouch)
            {
                lt = 1f;
                rt = 1f;
            }

            Vector3 targetHeadOffset = Vector3.zero;
            if (_runtime.Config.MovePlayerWithTriggers)
            {
                (float ox, float oy) = GamepadMath.ComputeTriggerHeadOffset(lt, rt);
                targetHeadOffset = new Vector3(ox, oy, 0f);
            }

            _headOffset = Vector3.Lerp(_headOffset, targetHeadOffset, GamepadMath.SmoothLerpFactor(12f, dt));

            // Derive per-hand stick vectors (supports dual-stick gamepad AND mouse fallback).
            Vector2 leftStick = input.LeftStick;
            Vector2 rightStick = input.RightStick;

            if (!input.IsControllerConnected || _runtime.Config.UseMouseMode)
            {
                _mouseSaberCursor.x = Mathf.Clamp(_mouseSaberCursor.x + input.MouseDelta.x * 0.005f * _runtime.Config.MouseLookSpeed, -1f, 1f);
                _mouseSaberCursor.y = Mathf.Clamp(_mouseSaberCursor.y + input.MouseDelta.y * 0.005f * _runtime.Config.MouseLookSpeed, -1f, 1f);

                if (input.MouseLeftHeld && !input.MouseRightHeld)
                {
                    leftStick = _mouseSaberCursor;
                }
                else
                {
                    rightStick = _mouseSaberCursor;
                    if (!_isOneSaber && input.MouseLeftHeld && input.MouseRightHeld)
                    {
                        leftStick = _mouseSaberCursor;
                    }
                }
            }

            float leftNoteDt = _noteTracker.GetNextNoteCluster(ColorType.ColorA, songTime, _leftClusterBuffer, out NoteController? leftFollowNote);
            float rightNoteDt = _noteTracker.GetNextNoteCluster(ColorType.ColorB, songTime, _rightClusterBuffer, out NoteController? rightFollowNote);

            UpdateHand(
                isLeft: true,
                stick: leftStick,
                songTime: songTime,
                dt: dt,
                hand: _leftHand,
                clusterNotes: _leftClusterBuffer,
                followNote: leftFollowNote,
                ownNoteDt: leftNoteDt,
                otherHand: _rightHand,
                otherNoteDt: rightNoteDt);

            UpdateHand(
                isLeft: false,
                stick: rightStick,
                songTime: songTime,
                dt: dt,
                hand: _rightHand,
                clusterNotes: _rightClusterBuffer,
                followNote: rightFollowNote,
                ownNoteDt: rightNoteDt,
                otherHand: _leftHand,
                otherNoteDt: leftNoteDt);

            // Subtle camera motion follows the midpoint of both sabers slightly for natural depth perception.
            Vector3 headPos = new Vector3(
                _headOffset.x,
                _runtime.Config.CameraHeight + _headOffset.y,
                _runtime.Config.CameraZOffset);
            Quaternion headRot = Quaternion.identity;

            if (_runtime.Config.SubtleCameraMotion)
            {
                Vector3 saberMid = (_leftHand.Position + _rightHand.Position) * 0.5f;
                float swayYaw = Mathf.Clamp(saberMid.x * 4.5f, -5f, 5f);
                float swayPitch = Mathf.Clamp((1.15f - saberMid.y) * 4.5f, -5f, 5f);
                headRot = Quaternion.Euler(swayPitch, swayYaw, 0f);
            }

            _runtime.HeadPosition = headPos;
            _runtime.HeadRotation = headRot;
            _runtime.LeftHandPosition = _leftHand.Position;
            _runtime.LeftHandRotation = _leftHand.Rotation;
            _runtime.RightHandPosition = _rightHand.Position;
            _runtime.RightHandRotation = _rightHand.Rotation;
            _runtime.LeftTriggerValue = 0f;
            _runtime.RightTriggerValue = 0f;
            _runtime.MenuScrollValue = Vector2.zero;

            ApplyDesktopCamera(headPos, headRot);
        }

        private void UpdateHand(
            bool isLeft,
            Vector2 stick,
            float songTime,
            float dt,
            HandMotionState hand,
            List<NoteController> clusterNotes,
            NoteController? followNote,
            float ownNoteDt,
            HandMotionState otherHand,
            float otherNoteDt)
        {
            // In One-Saber mode, park the unused left saber cleanly out of the way so it never interferes.
            if (isLeft && _isOneSaber)
            {
                hand.AutoPos = new Vector3(-0.95f, 0.85f, 0f);
                hand.LockedClusterTime = float.NegativeInfinity;
                hand.Rotation = Quaternion.Euler(70f, -20f, 0f);
                hand.Position = new Vector3(-0.95f, 0.85f, -0.25f);
                return;
            }

            ColorType color = isLeft ? ColorType.ColorA : ColorType.ColorB;
            float baseX = isLeft ? -RestOffsetX : RestOffsetX;
            Vector3 restAutoPos = new Vector3(baseX, RestHeightY, 0f);
            float baseMoveSpeed = ControllableBaseMoveSpeed * _runtime.Config.SaberMovementSpeed;
            float stickMag = Mathf.Clamp01(stick.magnitude);
            float safeDt = Mathf.Min(dt, 0.05f);

            // Update circular rim aim vector:
            // When HoldSwingDirection is ON, releasing the stick stays near the outer rim (~94%, ~83°)
            // instead of snapping back to dead center (0, 0), so the very next swing starts with a full
            // 100°+ pre-swing and finishes with a full 60°+ follow-through.
            Vector2 targetAim;
            if (_runtime.Config.HoldSwingDirection)
            {
                if (stickMag > 0.08f)
                {
                    hand.HeldAim = stick;
                }
                else
                {
                    float heldMag = hand.HeldAim.magnitude;
                    if (heldMag > 0.94f)
                    {
                        hand.HeldAim = hand.HeldAim.normalized * Mathf.Lerp(heldMag, 0.94f, GamepadMath.SmoothLerpFactor(5f, dt));
                    }
                    else if (heldMag < 0.60f)
                    {
                        Vector2 dir = heldMag > 0.02f ? hand.HeldAim / heldMag : new Vector2(isLeft ? -0.22f : 0.22f, -0.97f);
                        hand.HeldAim = dir * 0.78f;
                    }
                }

                targetAim = hand.HeldAim;
            }
            else
            {
                hand.HeldAim = stick;
                targetAim = stick;
            }

            // Compute a single unified, pattern-aware AutoPos target covering single notes, vertical stacks,
            // 3-block towers, windows, horizontal/diagonal doubles, chains, and inline sliders.
            Vector3 desiredAutoPos = hand.AutoPos;
            bool shouldMoveAutoPos = true;
            bool isUrgentPattern = false;
            float effectiveNoteDt = ownNoteDt;

            if (clusterNotes.Count > 0)
            {
                if (_runtime.Config.AutoMoveSabers)
                {
                    float clusterTime = clusterNotes[0].noteTime;
                    bool sameLockedBeat = Mathf.Abs(clusterTime - hand.LockedClusterTime) <= 0.018f;

                    // If we already locked a single-sweep stack/tower/window midpoint for this exact beat,
                    // hold steady on that midpoint until ALL blocks at this beat are cleared (zero mid-swing jump!).
                    if (sameLockedBeat)
                    {
                        desiredAutoPos = new Vector3(hand.LockedClusterTarget.x, hand.LockedClusterTarget.y, 0f);
                    }
                    else
                    {
                        hand.LockedClusterTime = float.NegativeInfinity;
                        _targetBuffer.Clear();
                        for (int i = 0; i < clusterNotes.Count; i++)
                        {
                            if (TryBuildNoteTarget(clusterNotes[i], out GamepadNoteTarget t))
                            {
                                _targetBuffer.Add(t);
                            }
                        }

                        GamepadNoteTarget? followTarget = null;
                        if (followNote != null && TryBuildNoteTarget(followNote, out GamepadNoteTarget ft))
                        {
                            followTarget = ft;
                        }

                        if (_targetBuffer.Count > 0)
                        {
                            GamepadAutoAimResult aim = GamepadMath.ComputeClusterAutoTarget(
                                _targetBuffer,
                                followTarget,
                                hand.AutoPos.x,
                                hand.AutoPos.y,
                                _runtime.Config.NoteAimOffset);

                            desiredAutoPos = new Vector3(aim.TargetX, aim.TargetY, 0f);
                            if (aim.LockClusterUntilCleared)
                            {
                                hand.LockedClusterTime = clusterTime;
                                hand.LockedClusterTarget = new Vector2(aim.TargetX, aim.TargetY);
                            }

                            bool justCutSameBeat = Mathf.Abs(clusterTime - _noteTracker.GetLastCutNoteTime(color)) < 0.018f;
                            isUrgentPattern = aim.IsUrgentFollowThrough || justCutSameBeat;
                        }
                    }

                    if (_runtime.Config.OnlyMoveOnInput && stickMag <= 0.08f)
                    {
                        shouldMoveAutoPos = false;
                    }
                }
                else
                {
                    hand.LockedClusterTime = float.NegativeInfinity;
                    desiredAutoPos = new Vector3(
                        Mathf.Clamp(baseX + targetAim.x * 0.75f, -1.20f, 1.20f),
                        Mathf.Clamp(1.30f + targetAim.y * 0.62f, 0.65f, 2.05f),
                        0f);
                    effectiveNoteDt = 0.25f;
                }
            }
            else if (!_runtime.Config.OnlyMoveOnInput || stickMag > 0.1f)
            {
                hand.LockedClusterTime = float.NegativeInfinity;
                desiredAutoPos = restAutoPos;
                effectiveNoteDt = 0.90f;
            }
            else
            {
                hand.LockedClusterTime = float.NegativeInfinity;
                shouldMoveAutoPos = false;
            }

            // Minimal, calm hazard clearance (primarily Z-retraction; NO hand-to-hand sideways shoving
            // and NO sudden panic speed boosts that cause sabers to jump around!).
            float targetRetractZ = 0f;
            Vector2 dodgeOffset = Vector2.zero;
            if (_runtime.Config.AvoidHazards)
            {
                (Vector2 bombXY, float bombRetract) = _noteTracker.ComputeBombAvoidance(desiredAutoPos, songTime, preferLeft: isLeft);
                if (bombXY.sqrMagnitude > 1e-5f || bombRetract > 1e-4f)
                {
                    float xyAuthority = ownNoteDt < 0.12f ? 0.30f : 0.85f;
                    dodgeOffset += bombXY * xyAuthority;
                    targetRetractZ = Mathf.Max(targetRetractZ, bombRetract * 0.36f);
                }

                // Only gently pull back an idle hand when a wrong-color note is right on top of it.
                if (ownNoteDt > 0.45f)
                {
                    float idleWeight = Mathf.Clamp01((ownNoteDt - 0.45f) / 0.25f);
                    (Vector2 wrongXY, float wrongRetract) = _noteTracker.ComputeWrongColorAvoidance(color, desiredAutoPos, songTime, preferLeft: isLeft);
                    if (wrongXY.sqrMagnitude > 1e-5f || wrongRetract > 1e-4f)
                    {
                        dodgeOffset += wrongXY * idleWeight;
                        targetRetractZ = Mathf.Max(targetRetractZ, wrongRetract * 0.22f * idleWeight);
                    }
                }
            }

            Vector3 finalTarget = new Vector3(
                Mathf.Clamp(desiredAutoPos.x + dodgeOffset.x, -1.45f, 1.45f),
                Mathf.Clamp(desiredAutoPos.y + dodgeOffset.y, 0.55f, 2.20f),
                0f);

            // Silky, zero-overshoot exponential glide with a hard linear speed ceiling:
            // Starts drifting early as notes spawn, glides cleanly into the cut plane "kurz vor knapp",
            // and can NEVER overshoot, sling, or teleport.
            if (shouldMoveAutoPos && safeDt > 1e-5f)
            {
                float inputScale = _runtime.Config.OnlyMoveOnInput
                    ? Mathf.Clamp(stickMag * 1.5f, 0.35f, 1.25f)
                    : 1f;
                float speedSetting = _runtime.Config.SaberMovementSpeed * inputScale;
                float glideRate = GamepadMath.ComputeAutoPosGlideRate(effectiveNoteDt, speedSetting, isUrgentPattern);
                float maxSpeed = BaseMaxAutoPosMetersPerSec * Mathf.Clamp(speedSetting, 0.3f, 2.5f);

                (float nx, float ny) = GamepadMath.StepSmoothCappedPosition(
                    hand.AutoPos.x,
                    hand.AutoPos.y,
                    finalTarget.x,
                    finalTarget.y,
                    glideRate,
                    maxSpeed,
                    safeDt);
                hand.AutoPos.x = nx;
                hand.AutoPos.y = ny;
            }

            float retractRate = targetRetractZ > hand.HazardRetractZ ? baseMoveSpeed * 1.15f : baseMoveSpeed * 0.85f;
            hand.HazardRetractZ = Mathf.Lerp(hand.HazardRetractZ, targetRetractZ, GamepadMath.SmoothLerpFactor(retractRate, dt));

            // Critically-damped S-curve rotational smoothing along pitch/yaw/roll axes:
            // - Smooth ease-in builds a clean 100° pre-swing without jerky frame-1 teleporting.
            // - Angular speed peaks right as the blade crosses 0° through the note hitbox for reliable contact.
            // - Smooth critically-damped deceleration finishes the full 60°+ follow-through with zero overshoot.
            float targetPitch = -targetAim.y * MaxSwingAngleDeg;
            float targetYaw = targetAim.x * MaxSwingAngleDeg;
            float targetRoll = -targetAim.x * 16f;

            if (safeDt > 1e-5f)
            {
                float rotSmoothTime = GamepadMath.ComputeRotationSmoothTime(_runtime.Config.SaberRotationSpeed);
                hand.CurrentPitch = Mathf.SmoothDamp(hand.CurrentPitch, targetPitch, ref hand.PitchVelocity, rotSmoothTime, float.PositiveInfinity, safeDt);
                hand.CurrentYaw = Mathf.SmoothDamp(hand.CurrentYaw, targetYaw, ref hand.YawVelocity, rotSmoothTime, float.PositiveInfinity, safeDt);
                hand.CurrentRoll = Mathf.SmoothDamp(hand.CurrentRoll, targetRoll, ref hand.RollVelocity, rotSmoothTime, float.PositiveInfinity, safeDt);
            }

            hand.Rotation = Quaternion.Euler(hand.CurrentPitch, hand.CurrentYaw, hand.CurrentRoll);

            // True ball-joint / pendulum arm arc:
            // Pivot sits behind the handle by armRadius along -Z, so the handle orbits smoothly on a
            // spherical dome (extending forward through the cut plane mid-swing and arcing naturally back
            // at the perimeter during wind-up & follow-through).
            float armRadius = _runtime.Config.AddedSaberMovement;
            float saberMidZ = DefaultSaberZ + _runtime.Config.SaberZOffset - hand.HazardRetractZ;
            Vector3 pivotCenter = new Vector3(hand.AutoPos.x, hand.AutoPos.y, saberMidZ - armRadius);
            hand.Position = pivotCenter + (hand.Rotation * new Vector3(0f, 0f, armRadius));
        }

        private static bool TryBuildNoteTarget(NoteController note, out GamepadNoteTarget target)
        {
            target = default;
            if (note == null || note.noteTransform == null || note.noteData == null)
            {
                return false;
            }

            Vector3 noteLocal = note.inverseWorldRotation * note.noteTransform.position;
            Vector2 cutXY = ResolveNoteCutPlaneXY(note, noteLocal);
            NoteData data = note.noteData;
            bool hasCutDir = data.cutDirection != NoteCutDirection.Any && data.cutDirection != NoteCutDirection.None;
            Vector2 dir = hasCutDir ? data.cutDirection.Direction() : Vector2.zero;
            bool isDiag = hasCutDir && !data.cutDirection.IsMainDirection();
            bool isChainHead = data.gameplayType == NoteData.GameplayType.BurstSliderHead;
            bool isChainElem = data.gameplayType == NoteData.GameplayType.BurstSliderElement;

            target = new GamepadNoteTarget(
                time: note.noteTime,
                x: cutXY.x,
                y: cutXY.y,
                z: noteLocal.z,
                cutDirX: dir.x,
                cutDirY: dir.y,
                hasCutDirection: hasCutDir,
                isDiagonal: isDiag,
                isChainHead: isChainHead,
                isChainElement: isChainElem);
            return true;
        }

        private static Vector2 ResolveNoteCutPlaneXY(NoteController note, Vector3 noteLocal)
        {
            NoteJump? jump = null;
            if (NoteMovementField != null && NoteMovementJumpField != null)
            {
                object? movement = NoteMovementField.GetValue(note);
                if (movement != null)
                {
                    jump = NoteMovementJumpField.GetValue(movement) as NoteJump;
                }
            }

            if (jump == null)
            {
                jump = note.GetComponent<NoteJump>() ?? note.GetComponentInChildren<NoteJump>();
            }

            if (jump != null
                && NoteJumpStartOffsetField != null
                && NoteJumpEndOffsetField != null
                && NoteJumpGravityBaseField != null
                && NoteJumpMovementProviderField != null)
            {
                // Compute directly from NoteJump.Init fields (_startOffset, _endOffset, _gravityBase)
                // plus _variableMovementDataProvider so recycled pooled notes NEVER expose stale
                // _startPos/_endPos/_gravity values during NoteFloorMovement!
                if (NoteJumpMovementProviderField.GetValue(jump) is IVariableMovementDataProvider provider)
                {
                    float halfDur = provider.halfJumpDuration;
                    if (halfDur > 0.01f)
                    {
                        Vector3 startOffset = (Vector3)NoteJumpStartOffsetField.GetValue(jump);
                        Vector3 endOffset = (Vector3)NoteJumpEndOffsetField.GetValue(jump);
                        float gravityBase = (float)NoteJumpGravityBaseField.GetValue(jump);
                        float gravity = provider.CalculateCurrentNoteJumpGravity(gravityBase);

                        Vector3 startPos = provider.moveEndPosition + startOffset;
                        Vector3 endPos = provider.jumpEndPosition + endOffset;
                        float apexY = startPos.y + 0.5f * gravity * halfDur * halfDur;

                        if (apexY > 0.35f && apexY < 2.65f)
                        {
                            float targetX = (noteLocal.z < 3.5f && Mathf.Abs(noteLocal.x - endPos.x) > 0.35f)
                                ? noteLocal.x
                                : endPos.x;
                            return new Vector2(targetX, apexY);
                        }
                    }
                }
            }

            // Fallback: standard Beat Saber grid coordinates if NoteJump has not initialized yet.
            NoteData? data = note.noteData;
            if (data != null)
            {
                float gridX = (data.lineIndex - 1.5f) * 0.6f;
                float gridY = data.noteLineLayer switch
                {
                    NoteLineLayer.Base => 0.85f,
                    NoteLineLayer.Upper => 1.40f,
                    NoteLineLayer.Top => 1.95f,
                    _ => noteLocal.y,
                };
                return new Vector2(gridX, gridY);
            }

            return new Vector2(noteLocal.x, noteLocal.y);
        }

        private void ApplyDesktopCamera(Vector3 headPos, Quaternion headRot) =>
            _cameraBridge.ApplyCamera(_mainCamera, headPos, headRot, _runtime.Config, _settingsManager, isGameplay: true);
    }
}
