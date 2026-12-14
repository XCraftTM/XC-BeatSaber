#nullable enable
using System;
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
        private const float DefaultSaberZ = 0.22f;
        private const float RestOffsetX = 0.35f;
        private const float RestHeightY = 1.15f;
        private const float ControllableBaseMoveSpeed = 7.5f;

        private static readonly FieldInfo? NoteJumpStartPosField = AccessTools.Field(typeof(NoteJump), "_startPos");
        private static readonly FieldInfo? NoteJumpEndPosField = AccessTools.Field(typeof(NoteJump), "_endPos");
        private static readonly FieldInfo? NoteJumpGravityField = AccessTools.Field(typeof(NoteJump), "_gravity");
        private static readonly FieldInfo? NoteJumpHalfDurationField = AccessTools.Field(typeof(NoteJump), "_halfJumpDuration");

        private sealed class HandMotionState
        {
            public Vector3 AutoPos;
            public Vector3 PivotPos;
            public Vector3 Position;
            public Quaternion Rotation = Quaternion.identity;
            public float HazardRetractZ;

            public void Reset(Vector3 restPos, float saberZ, float pivotReach)
            {
                AutoPos = new Vector3(restPos.x, restPos.y, 0f);
                PivotPos = new Vector3(0f, 0f, pivotReach);
                Position = new Vector3(restPos.x, restPos.y, saberZ + pivotReach);
                Rotation = Quaternion.identity;
                HazardRetractZ = 0f;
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
            float pivotReach = _runtime.Config.AddedSaberMovement;
            _leftHand.Reset(new Vector3(-RestOffsetX, RestHeightY, 0f), z, pivotReach);
            _rightHand.Reset(new Vector3(RestOffsetX, RestHeightY, 0f), z, pivotReach);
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

            NoteController? nextLeftNote = _noteTracker.GetNextNote(ColorType.ColorA, songTime);
            NoteController? nextRightNote = _noteTracker.GetNextNote(ColorType.ColorB, songTime);

            UpdateHand(isLeft: true, stick: leftStick, songTime: songTime, dt: dt, _leftHand, nextLeftNote, _rightHand, nextRightNote);
            UpdateHand(isLeft: false, stick: rightStick, songTime: songTime, dt: dt, _rightHand, nextRightNote, _leftHand, nextLeftNote);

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
            NoteController? nextNote,
            HandMotionState otherHand,
            NoteController? otherNextNote)
        {
            ColorType color = isLeft ? ColorType.ColorA : ColorType.ColorB;
            float baseX = isLeft ? -RestOffsetX : RestOffsetX;
            Vector3 restAutoPos = new Vector3(baseX, RestHeightY, 0f);
            float baseMoveSpeed = ControllableBaseMoveSpeed * _runtime.Config.SaberMovementSpeed;
            float stickMag = Mathf.Clamp01(stick.magnitude);
            float forwardZ = 1f - stickMag;

            float ownNoteDt = nextNote != null ? (nextNote.noteTime - songTime) : float.PositiveInfinity;
            float otherNoteDt = otherNextNote != null ? (otherNextNote.noteTime - songTime) : float.PositiveInfinity;

            // Default staging entry vector (points away from the note toward the side we swing FROM).
            Vector2 entrySideDir = Vector2.zero;

            if (nextNote != null && nextNote.noteTransform != null && nextNote.noteData != null)
            {
                if (_runtime.Config.AutoMoveSabers)
                {
                    // Compute the TRUE cut-plane position from NoteJump (including vertical jump apex height)
                    // and stage the handle cleanly outside the block's hitbox on the arrow's entry side so the
                    // waiting blade never prematurely touches the block before the player flicks the stick.
                    Vector3 noteLocal = nextNote.inverseWorldRotation * nextNote.noteTransform.position;
                    Vector2 targetXY = ResolveNoteCutPlaneXY(nextNote, noteLocal);
                    NoteData data = nextNote.noteData;

                    if (data.gameplayType != NoteData.GameplayType.BurstSliderElement)
                    {
                        float approachOffset = _runtime.Config.NoteAimOffset;
                        if (data.cutDirection != NoteCutDirection.Any && data.cutDirection != NoteCutDirection.None)
                        {
                            if (!data.cutDirection.IsMainDirection())
                            {
                                approachOffset *= 0.85f;
                            }

                            entrySideDir = -data.cutDirection.Direction();
                            targetXY += entrySideDir * approachOffset;
                        }
                        else
                        {
                            // Dot notes have no required arrow: stage slightly to the hand's natural outer side.
                            entrySideDir = new Vector2(isLeft ? -1f : 1f, 0f);
                            targetXY += entrySideDir * (approachOffset * 0.82f);
                        }
                    }

                    targetXY.x = Mathf.Clamp(targetXY.x, -1.55f, 1.55f);
                    targetXY.y = Mathf.Clamp(targetXY.y, 0.35f, 2.38f);

                    // Smooth distance-weighted glide: starts gently far away and arrives cleanly before impact.
                    float distanceWeight = GamepadMath.ComputeNoteApproachWeight(noteLocal.z);

                    float patternBoost = 1f;
                    if (Mathf.Abs(nextNote.noteTime - _noteTracker.GetLastCutNoteTime(color)) < 0.005f)
                    {
                        patternBoost = 4.5f;
                    }
                    else if (data.gameplayType == NoteData.GameplayType.BurstSliderElement)
                    {
                        patternBoost = 1.5f;
                    }

                    float inputScale = _runtime.Config.OnlyMoveOnInput
                        ? Mathf.Clamp01(stickMag * 2f)
                        : 1f;

                    float autoLerp = GamepadMath.SmoothLerpFactor(
                        baseMoveSpeed * distanceWeight * patternBoost * inputScale,
                        dt);
                    hand.AutoPos = Vector3.Lerp(hand.AutoPos, new Vector3(targetXY.x, targetXY.y, 0f), autoLerp);
                }
                else
                {
                    // Manual mode: stick moves the saber handle smoothly across all 4 lanes and 3 rows.
                    Vector3 manualTarget = new Vector3(
                        Mathf.Clamp(baseX + stick.x * 0.85f, -1.20f, 1.20f),
                        Mathf.Clamp(1.30f + stick.y * 0.72f, 0.60f, 2.10f),
                        0f);
                    float manualLerp = GamepadMath.SmoothLerpFactor(baseMoveSpeed, dt);
                    hand.AutoPos = Vector3.Lerp(hand.AutoPos, manualTarget, manualLerp);
                }
            }
            else if (!_runtime.Config.OnlyMoveOnInput || stickMag > 0.1f)
            {
                // No upcoming note in range: glide calmly back toward neutral rest position.
                float restLerp = GamepadMath.SmoothLerpFactor(baseMoveSpeed * 0.75f, dt);
                hand.AutoPos = Vector3.Lerp(hand.AutoPos, restAutoPos, restLerp);
            }

            // Active hazard & crowding avoidance: dodge bombs, step aside from wrong-color notes,
            // and separate an idle saber if it overlaps the other hand's active swing lane.
            float targetRetractZ = 0f;
            Vector2 hazardDodgeXY = Vector2.zero;
            if (_runtime.Config.AvoidHazards)
            {
                (Vector2 bombXY, float bombRetract) = _noteTracker.ComputeBombAvoidance(hand.AutoPos, songTime, preferLeft: isLeft);
                if (bombXY.sqrMagnitude > 1e-5f || bombRetract > 1e-4f)
                {
                    // Never allow an imminent bomb to sit on the blade; prioritize dodging unless an own-color note is right on beat.
                    float bombAuthority = ownNoteDt < 0.08f ? 0.45f : 1f;
                    hazardDodgeXY += bombXY * bombAuthority;
                    targetRetractZ = Mathf.Max(targetRetractZ, bombRetract * 0.42f * bombAuthority);
                }

                // Step out of the way of imminent opposite-color notes whenever this hand isn't cutting its own note right now.
                if (ownNoteDt > 0.20f)
                {
                    (Vector2 wrongXY, float wrongRetract) = _noteTracker.ComputeWrongColorAvoidance(color, hand.AutoPos, songTime, preferLeft: isLeft);
                    if (wrongXY.sqrMagnitude > 1e-5f || wrongRetract > 1e-4f)
                    {
                        hazardDodgeXY += wrongXY;
                        targetRetractZ = Mathf.Max(targetRetractZ, wrongRetract * 0.30f);
                    }
                }

                // Saber-to-saber separation: if the other hand has an active imminent note and this hand is idle
                // inside its personal space, yield cleanly toward our natural side so Red and Blue don't collide.
                if (otherNoteDt < 0.50f && ownNoteDt > otherNoteDt + 0.12f)
                {
                    Vector2 sep = new Vector2(hand.AutoPos.x - otherHand.AutoPos.x, hand.AutoPos.y - otherHand.AutoPos.y);
                    float sepDist = sep.magnitude;
                    const float MinSaberClearance = 0.52f;
                    if (sepDist < MinSaberClearance)
                    {
                        Vector2 pushDir = sepDist > 0.06f
                            ? (sep / sepDist + new Vector2(isLeft ? -0.70f : 0.70f, -0.15f)).normalized
                            : new Vector2(isLeft ? -1f : 1f, -0.20f).normalized;
                        hazardDodgeXY += pushDir * (MinSaberClearance - sepDist) * 1.15f;
                        targetRetractZ = Mathf.Max(targetRetractZ, 0.24f * (1f - sepDist / MinSaberClearance));
                    }
                }

                if (hazardDodgeXY.sqrMagnitude > 1e-5f)
                {
                    Vector3 safePos = new Vector3(
                        Mathf.Clamp(hand.AutoPos.x + hazardDodgeXY.x, -1.65f, 1.65f),
                        Mathf.Clamp(hand.AutoPos.y + hazardDodgeXY.y, 0.30f, 2.38f),
                        0f);
                    float dodgeLerp = GamepadMath.SmoothLerpFactor(baseMoveSpeed * 3.0f, dt);
                    hand.AutoPos = Vector3.Lerp(hand.AutoPos, safePos, dodgeLerp);
                }
            }

            float retractRate = targetRetractZ > hand.HazardRetractZ ? baseMoveSpeed * 3.2f : baseMoveSpeed * 1.4f;
            hand.HazardRetractZ = Mathf.Lerp(hand.HazardRetractZ, targetRetractZ, GamepadMath.SmoothLerpFactor(retractRate, dt));

            // 3D hemisphere aim vector:
            // - While deflected: blade swings cleanly in stick direction.
            // - While neutral beside an upcoming note: subtle pre-windup tilt toward entrySideDir keeps the
            //   waiting blade clear of the block until the player initiates the cut!
            Vector3 aimDir = new Vector3(stick.x, stick.y, forwardZ);
            if (stickMag < 0.08f && entrySideDir.sqrMagnitude > 0.1f && ownNoteDt < 1.2f)
            {
                float neutralBlend = 1f - stickMag / 0.08f;
                aimDir = new Vector3(
                    entrySideDir.x * 0.30f * neutralBlend,
                    entrySideDir.y * 0.30f * neutralBlend,
                    1f).normalized;
            }
            else if (stickMag < 0.08f && hazardDodgeXY.sqrMagnitude > 0.02f)
            {
                Vector2 dodgeDir = hazardDodgeXY.normalized;
                aimDir = new Vector3(dodgeDir.x * 0.38f, dodgeDir.y * 0.38f, 1f).normalized;
            }

            Quaternion targetRot = aimDir.sqrMagnitude > 1e-4f
                ? Quaternion.LookRotation(aimDir, Vector3.up)
                : Quaternion.identity;

            // Keep neutral pivot slight so staging stays clean; pull decisively into the cut when stick is pushed.
            Vector3 targetPivot = new Vector3(stick.x, stick.y, forwardZ * 0.65f) * _runtime.Config.AddedSaberMovement;

            // Smooth stick pivot & wrist rotation (separately tunable so cuts look fluid and never teleport).
            float pivotLerp = GamepadMath.SmoothLerpFactor(baseMoveSpeed * 2.4f, dt);
            hand.PivotPos = Vector3.Lerp(hand.PivotPos, targetPivot, pivotLerp);

            float rotLerp = GamepadMath.SmoothLerpFactor(_runtime.Config.SaberRotationSpeed, dt);
            hand.Rotation = Quaternion.Slerp(hand.Rotation, targetRot, rotLerp);

            float saberZ = DefaultSaberZ + _runtime.Config.SaberZOffset - hand.HazardRetractZ;
            hand.Position = hand.AutoPos + hand.PivotPos + new Vector3(0f, 0f, saberZ);
        }

        private static Vector2 ResolveNoteCutPlaneXY(NoteController note, Vector3 noteLocal)
        {
            NoteJump? jump = note.GetComponent<NoteJump>();
            if (jump != null
                && NoteJumpStartPosField != null
                && NoteJumpEndPosField != null
                && NoteJumpGravityField != null
                && NoteJumpHalfDurationField != null)
            {
                float halfDur = (float)NoteJumpHalfDurationField.GetValue(jump);
                if (halfDur > 0.01f)
                {
                    Vector3 startPos = (Vector3)NoteJumpStartPosField.GetValue(jump);
                    Vector3 endPos = (Vector3)NoteJumpEndPosField.GetValue(jump);
                    float gravity = (float)NoteJumpGravityField.GetValue(jump);
                    // NoteJump.ManualUpdate at num == halfDur: y = startPos.y + 0.5 * gravity * halfDur^2
                    float apexY = startPos.y + 0.5f * gravity * halfDur * halfDur;
                    if (apexY > 0.4f && apexY < 2.6f)
                    {
                        return new Vector2(endPos.x, apexY);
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
                    NoteLineLayer.Top => 1.90f,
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
