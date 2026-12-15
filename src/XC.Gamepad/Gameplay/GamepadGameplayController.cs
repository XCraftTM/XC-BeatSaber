#nullable enable
using System;
using System.Reflection;
using HarmonyLib;
using SiraUtil.Submissions;
using UnityEngine;
using XC.Gamepad.CameraControl;
using XC.Gamepad.Config;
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
        // ±88° gives a full 176° swing arc — comfortably exceeding Beat Saber's 100° pre-swing + 60° post-swing (160°) requirement.
        private const float MaxSwingAngleDeg = 88f;

        private static readonly FieldInfo? NoteJumpStartPosField = AccessTools.Field(typeof(NoteJump), "_startPos");
        private static readonly FieldInfo? NoteJumpEndPosField = AccessTools.Field(typeof(NoteJump), "_endPos");
        private static readonly FieldInfo? NoteJumpGravityField = AccessTools.Field(typeof(NoteJump), "_gravity");
        private static readonly FieldInfo? NoteJumpHalfDurationField = AccessTools.Field(typeof(NoteJump), "_halfJumpDuration");

        private sealed class HandMotionState
        {
            public Vector3 AutoPos;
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

        private IDisposable? _beatLeaderFpfcToken;
        private bool _isOneSaber;

        private Vector3 _headOffset = Vector3.zero;
        private float _pauseYaw;
        private float _pausePitch;
        private Vector2 _mouseSaberCursor;
        private Vector3 _lastPauseTouchDir = Vector3.forward;
        private bool _hasPauseTouchDir;
        private bool _wasPaused;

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
            _hasPauseTouchDir = false;
            _wasPaused = false;
            _runtime.ResetTouchHands();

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
                if (!_wasPaused)
                {
                    _wasPaused = true;
                    _hasPauseTouchDir = false;
                    _runtime.ResetTouchHands();
                }

                UpdatePausePointer(input);
                return;
            }

            if (_wasPaused)
            {
                _wasPaused = false;
                _runtime.ResetTouchHands();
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

            bool touchSelect = false;
            bool touchRecent = _runtime.WasTouchActiveRecently(0.5f);
            if (_runtime.Config.EnableTouchControls && input.HasPrimaryTouch && input.PrimaryTouch.IsActive)
            {
                Camera? cam = _mainCamera != null ? _mainCamera.camera : Camera.main;
                if (cam != null)
                {
                    Ray ray = cam.ScreenPointToRay(new Vector3(input.PrimaryTouch.U * Screen.width, input.PrimaryTouch.V * Screen.height, 0f));
                    if (ray.direction.sqrMagnitude > 1e-4f)
                    {
                        _lastPauseTouchDir = ray.direction.normalized;
                        _hasPauseTouchDir = true;
                        touchSelect = true;
                    }
                }
            }

            if (_hasPauseTouchDir && touchRecent)
            {
                _runtime.RightHandPosition = headPos + (_lastPauseTouchDir * 0.25f);
                _runtime.RightHandRotation = Quaternion.LookRotation(_lastPauseTouchDir, Vector3.up);
            }
            else
            {
                _runtime.RightHandPosition = headPos + (rot * new Vector3(0.08f, -0.14f, 0.25f));
                _runtime.RightHandRotation = rot;
            }

            _runtime.LeftHandPosition = new Vector3(0f, -100f, 0f);
            _runtime.LeftHandRotation = Quaternion.identity;
            bool mouseSelect = !touchRecent && Application.isFocused && input.MouseLeftHeld;
            _runtime.RightTriggerValue = (input.MenuSelectHeld || mouseSelect || touchSelect) ? 1f : 0f;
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
            if (_runtime.Config.MovePlayerWithTriggers && !(_runtime.IsUsingTouch && _runtime.Config.TouchDisableWalls))
            {
                (float ox, float oy) = GamepadMath.ComputeTriggerHeadOffset(lt, rt);
                targetHeadOffset = new Vector3(ox, oy, 0f);
            }

            _headOffset = Vector3.Lerp(_headOffset, targetHeadOffset, GamepadMath.SmoothLerpFactor(12f, dt));

            // Derive per-hand stick vectors (supports dual-stick gamepad, 2-finger Windows touchscreen, and mouse fallback).
            Vector2 leftStick = input.LeftStick;
            Vector2 rightStick = input.RightStick;
            bool touchEnabled = _runtime.Config.EnableTouchControls;
            bool touchRecent = _runtime.WasTouchActiveRecently(0.55f);

            bool hasLeftTouch = touchEnabled && input.HasLeftTouch;
            bool hasRightTouch = touchEnabled && input.HasRightTouch;

            // In Swipe touch mode, finger swipe velocity drives the directional stick swing directly.
            if (touchEnabled && _runtime.Config.TouchMode == TouchGameplayMode.Swipe)
            {
                if (hasLeftTouch)
                {
                    (bool swiped, float ax, float ay) = GamepadMath.ComputeTouchSwipeAim(
                        input.LeftTouch.DeltaU, input.LeftTouch.DeltaV, dt, _runtime.Config.TouchSensitivity);
                    if (swiped)
                    {
                        leftStick = new Vector2(ax, ay);
                    }
                }

                if (hasRightTouch)
                {
                    (bool swiped, float ax, float ay) = GamepadMath.ComputeTouchSwipeAim(
                        input.RightTouch.DeltaU, input.RightTouch.DeltaV, dt, _runtime.Config.TouchSensitivity);
                    if (swiped)
                    {
                        rightStick = new Vector2(ax, ay);
                    }
                }
            }

            if (!touchRecent && (!input.IsControllerConnected || _runtime.Config.UseMouseMode))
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

            bool directTouchMode = touchEnabled && _runtime.Config.TouchMode == TouchGameplayMode.Direct;
            UpdateHand(
                isLeft: true,
                stick: leftStick,
                songTime: songTime,
                dt: dt,
                _leftHand,
                nextLeftNote,
                _rightHand,
                nextRightNote,
                hasDirectTouch: directTouchMode && hasLeftTouch,
                directTouch: input.LeftTouch);
            UpdateHand(
                isLeft: false,
                stick: rightStick,
                songTime: songTime,
                dt: dt,
                _rightHand,
                nextRightNote,
                _leftHand,
                nextLeftNote,
                hasDirectTouch: directTouchMode && hasRightTouch,
                directTouch: input.RightTouch);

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
            NoteController? otherNextNote,
            bool hasDirectTouch = false,
            TouchContact directTouch = default)
        {
            ColorType color = isLeft ? ColorType.ColorA : ColorType.ColorB;
            float baseX = isLeft ? -RestOffsetX : RestOffsetX;
            Vector3 restAutoPos = new Vector3(baseX, RestHeightY, 0f);
            float baseMoveSpeed = ControllableBaseMoveSpeed * _runtime.Config.SaberMovementSpeed;

            // In Direct 2-finger touchscreen mode, finger swipe velocity drives the saber's swing rotation
            // while the finger's screen coordinate directly positions the saber on the Beat Saber cut plane.
            if (hasDirectTouch)
            {
                (bool swiped, float ax, float ay) = GamepadMath.ComputeTouchSwipeAim(
                    directTouch.DeltaU,
                    directTouch.DeltaV,
                    dt,
                    _runtime.Config.TouchSensitivity,
                    minSpeed: 0.22f);
                if (swiped)
                {
                    stick = new Vector2(ax, ay);
                }
            }

            float stickMag = Mathf.Clamp01(stick.magnitude);

            float ownNoteDt = nextNote != null ? (nextNote.noteTime - songTime) : float.PositiveInfinity;
            float otherNoteDt = otherNextNote != null ? (otherNextNote.noteTime - songTime) : float.PositiveInfinity;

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

            // Compute a SINGLE unified AutoPos target + single smooth glide rate so AutoPos always moves
            // fluidly without ever fighting a second high-speed dodge lerp.
            Vector3 desiredAutoPos = hand.AutoPos;
            float glideRate = baseMoveSpeed * 0.70f;

            if (hasDirectTouch)
            {
                Vector2 touchXY = ProjectTouchToCutPlane(directTouch);
                if (_runtime.Config.TouchAutoAim && nextNote != null && nextNote.noteTransform != null && nextNote.noteData != null)
                {
                    Vector3 noteLocal = nextNote.inverseWorldRotation * nextNote.noteTransform.position;
                    Vector2 noteXY = ResolveNoteCutPlaneXY(nextNote, noteLocal);
                    if (Vector2.Distance(touchXY, noteXY) < 0.65f)
                    {
                        touchXY = Vector2.Lerp(touchXY, noteXY, 0.45f);
                    }
                }

                desiredAutoPos = new Vector3(
                    Mathf.Clamp(touchXY.x, -1.45f, 1.45f),
                    Mathf.Clamp(touchXY.y, 0.55f, 2.20f),
                    0f);
                glideRate = Mathf.Max(baseMoveSpeed * 2.8f, 18f);
            }
            else if (nextNote != null && nextNote.noteTransform != null && nextNote.noteData != null)
            {
                if (_runtime.Config.AutoMoveSabers)
                {
                    Vector3 noteLocal = nextNote.inverseWorldRotation * nextNote.noteTransform.position;
                    Vector2 targetXY = ResolveNoteCutPlaneXY(nextNote, noteLocal);
                    NoteData data = nextNote.noteData;

                    if (data.gameplayType != NoteData.GameplayType.BurstSliderElement
                        && data.cutDirection != NoteCutDirection.Any
                        && data.cutDirection != NoteCutDirection.None
                        && _runtime.Config.NoteAimOffset > 0.001f)
                    {
                        float approachOffset = _runtime.Config.NoteAimOffset;
                        if (!data.cutDirection.IsMainDirection())
                        {
                            approachOffset *= 0.80f;
                        }

                        targetXY -= data.cutDirection.Direction() * approachOffset;
                    }

                    desiredAutoPos = new Vector3(targetXY.x, targetXY.y, 0f);

                    float distanceWeight = GamepadMath.ComputeNoteApproachWeight(noteLocal.z);
                    float patternBoost = 1f;
                    if (Mathf.Abs(nextNote.noteTime - _noteTracker.GetLastCutNoteTime(color)) < 0.005f)
                    {
                        patternBoost = 3.5f;
                    }
                    else if (data.gameplayType == NoteData.GameplayType.BurstSliderElement)
                    {
                        patternBoost = 1.4f;
                    }

                    float inputScale = _runtime.Config.OnlyMoveOnInput
                        ? Mathf.Clamp01(stickMag * 2f)
                        : 1f;

                    glideRate = baseMoveSpeed * distanceWeight * patternBoost * inputScale;
                }
                else
                {
                    desiredAutoPos = new Vector3(
                        Mathf.Clamp(baseX + targetAim.x * 0.75f, -1.20f, 1.20f),
                        Mathf.Clamp(1.30f + targetAim.y * 0.62f, 0.65f, 2.05f),
                        0f);
                    glideRate = baseMoveSpeed;
                }
            }
            else if (!_runtime.Config.OnlyMoveOnInput || stickMag > 0.1f)
            {
                desiredAutoPos = restAutoPos;
                glideRate = baseMoveSpeed * 0.65f;
            }
            else
            {
                glideRate = 0f;
            }

            // Blend bomb avoidance, wrong-color clearance, and natural left/right shoulder spacing smoothly
            // into the SAME desired target so movement stays 100% silky and never snaps.
            float targetRetractZ = 0f;
            Vector2 dodgeOffset = Vector2.zero;
            if (!hasDirectTouch && _runtime.Config.AvoidHazards)
            {
                (Vector2 bombXY, float bombRetract) = _noteTracker.ComputeBombAvoidance(hand.AutoPos, songTime, preferLeft: isLeft);
                if (bombXY.sqrMagnitude > 1e-5f || bombRetract > 1e-4f)
                {
                    float bombAuthority = ownNoteDt < 0.08f ? 0.45f : 1f;
                    dodgeOffset += bombXY * bombAuthority;
                    targetRetractZ = Mathf.Max(targetRetractZ, bombRetract * 0.40f * bombAuthority);
                    glideRate = Mathf.Max(glideRate, baseMoveSpeed * 1.65f);
                }

                if (ownNoteDt > 0.22f)
                {
                    (Vector2 wrongXY, float wrongRetract) = _noteTracker.ComputeWrongColorAvoidance(color, hand.AutoPos, songTime, preferLeft: isLeft);
                    if (wrongXY.sqrMagnitude > 1e-5f || wrongRetract > 1e-4f)
                    {
                        dodgeOffset += wrongXY * 0.85f;
                        targetRetractZ = Mathf.Max(targetRetractZ, wrongRetract * 0.26f);
                        glideRate = Mathf.Max(glideRate, baseMoveSpeed * 1.25f);
                    }
                }

                // Keep natural shoulder separation so Red and Blue never collapse onto the exact same X axis.
                const float MinHorizontalGap = 0.36f;
                float otherRefX = otherHand.AutoPos.x;
                float dx = desiredAutoPos.x - otherRefX;
                bool tooCloseY = Mathf.Abs(desiredAutoPos.y - otherHand.AutoPos.y) < 0.65f;
                bool otherIsMoreUrgent = otherNoteDt + 0.10f < ownNoteDt;
                if (tooCloseY && Mathf.Abs(dx) < MinHorizontalGap)
                {
                    float pushShare = otherIsMoreUrgent ? 1.0f : 0.5f;
                    float homeSign = isLeft ? -1f : 1f;
                    float needed = (MinHorizontalGap - Mathf.Abs(dx)) * pushShare;
                    dodgeOffset.x += homeSign * needed;
                    if (otherIsMoreUrgent)
                    {
                        targetRetractZ = Mathf.Max(targetRetractZ, 0.20f);
                    }

                    glideRate = Mathf.Max(glideRate, baseMoveSpeed * 0.95f);
                }
            }

            Vector3 finalTarget = new Vector3(
                Mathf.Clamp(desiredAutoPos.x + dodgeOffset.x, -1.50f, 1.50f),
                Mathf.Clamp(desiredAutoPos.y + dodgeOffset.y, 0.50f, 2.25f),
                0f);

            if (glideRate > 1e-4f)
            {
                hand.AutoPos = Vector3.Lerp(hand.AutoPos, finalTarget, GamepadMath.SmoothLerpFactor(glideRate, dt));
            }

            float retractRate = targetRetractZ > hand.HazardRetractZ ? baseMoveSpeed * 1.8f : baseMoveSpeed * 1.1f;
            hand.HazardRetractZ = Mathf.Lerp(hand.HazardRetractZ, targetRetractZ, GamepadMath.SmoothLerpFactor(retractRate, dt));

            // Critically-damped S-curve rotational smoothing along pitch/yaw/roll axes:
            // - Smooth ease-in builds a clean 100° pre-swing without jerky frame-1 teleporting.
            // - Angular speed peaks right as the blade crosses 0° through the note hitbox for reliable contact.
            // - Smooth critically-damped deceleration finishes the full 60°+ follow-through with zero overshoot.
            float targetPitch = -targetAim.y * MaxSwingAngleDeg;
            float targetYaw = targetAim.x * MaxSwingAngleDeg;
            float targetRoll = -targetAim.x * 16f;

            float safeDt = Mathf.Min(dt, 0.05f);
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

        private Vector2 ProjectTouchToCutPlane(TouchContact touch)
        {
            Camera? cam = _mainCamera != null ? _mainCamera.camera : Camera.main;
            if (cam != null && Screen.width > 0 && Screen.height > 0)
            {
                Ray ray = cam.ScreenPointToRay(new Vector3(touch.U * Screen.width, touch.V * Screen.height, 0f));
                float cutPlaneZ = DefaultSaberZ + _runtime.Config.SaberZOffset + 0.45f;
                if (Mathf.Abs(ray.direction.z) > 0.05f)
                {
                    float t = (cutPlaneZ - ray.origin.z) / ray.direction.z;
                    if (t > 0.05f && t < 8.0f)
                    {
                        Vector3 hit = ray.origin + ray.direction * t;
                        return new Vector2(hit.x, hit.y);
                    }
                }
            }

            (float fx, float fy) = GamepadMath.MapTouchToPlayfieldXY(touch.U, touch.V);
            return new Vector2(fx, fy);
        }

        private void ApplyDesktopCamera(Vector3 headPos, Quaternion headRot) =>
            _cameraBridge.ApplyCamera(_mainCamera, headPos, headRot, _runtime.Config, _settingsManager, isGameplay: true);
    }
}
