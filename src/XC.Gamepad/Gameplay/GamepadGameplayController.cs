#nullable enable
using System;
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
        private const float DefaultSaberZ = 0.42f;
        private const float RestOffsetX = 0.42f;
        private const float RestHeightY = 1.05f;
        private const float StickReachX = 0.62f;
        private const float StickReachY = 0.56f;
        private const float BaseInterpRate = 22f;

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

        private IDisposable? _beatLeaderFpfcToken;
        private bool _isOneSaber;

        private Vector3 _leftPos = new Vector3(-RestOffsetX, RestHeightY, DefaultSaberZ);
        private Quaternion _leftRot = Quaternion.identity;
        private Vector3 _rightPos = new Vector3(RestOffsetX, RestHeightY, DefaultSaberZ);
        private Quaternion _rightRot = Quaternion.identity;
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
            _leftPos = new Vector3(-RestOffsetX, RestHeightY, z);
            _rightPos = new Vector3(RestOffsetX, RestHeightY, z);
            _leftRot = Quaternion.identity;
            _rightRot = Quaternion.identity;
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
            float lerpFactor = 1f - Mathf.Exp(-BaseInterpRate * _runtime.Config.SaberMovementSpeed * dt);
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

            _headOffset = Vector3.Lerp(_headOffset, targetHeadOffset, 1f - Mathf.Exp(-14f * dt));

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

            UpdateHand(
                isLeft: true,
                stick: leftStick,
                songTime: songTime,
                lerpFactor: lerpFactor,
                ref _leftPos,
                ref _leftRot);

            UpdateHand(
                isLeft: false,
                stick: rightStick,
                songTime: songTime,
                lerpFactor: lerpFactor,
                ref _rightPos,
                ref _rightRot);

            // Subtle camera motion follows the midpoint of both sabers slightly for natural depth perception.
            Vector3 headPos = new Vector3(
                _headOffset.x,
                _runtime.Config.CameraHeight + _headOffset.y,
                _runtime.Config.CameraZOffset);
            Quaternion headRot = Quaternion.identity;

            if (_runtime.Config.SubtleCameraMotion)
            {
                Vector3 saberMid = (_leftPos + _rightPos) * 0.5f;
                float swayYaw = Mathf.Clamp(saberMid.x * 4.5f, -5f, 5f);
                float swayPitch = Mathf.Clamp((1.2f - saberMid.y) * 5.0f, -5f, 5f);
                headRot = Quaternion.Euler(swayPitch, swayYaw, 0f);
            }

            _runtime.HeadPosition = headPos;
            _runtime.HeadRotation = headRot;
            _runtime.LeftHandPosition = _leftPos;
            _runtime.LeftHandRotation = _leftRot;
            _runtime.RightHandPosition = _rightPos;
            _runtime.RightHandRotation = _rightRot;
            _runtime.LeftTriggerValue = 0f;
            _runtime.RightTriggerValue = 0f;
            _runtime.MenuScrollValue = Vector2.zero;

            ApplyDesktopCamera(headPos, headRot);
        }

        private void UpdateHand(
            bool isLeft,
            Vector2 stick,
            float songTime,
            float lerpFactor,
            ref Vector3 currentPos,
            ref Quaternion currentRot)
        {
            float baseX = isLeft ? -RestOffsetX : RestOffsetX;
            float baseY = RestHeightY;
            float baseZ = DefaultSaberZ + _runtime.Config.SaberZOffset;

            bool hasInput = stick.sqrMagnitude > 0.0025f;
            Vector3 anchor = new Vector3(baseX, baseY, baseZ);

            // Optional note-assist smoothly guides the saber handle toward the next note of its color.
            if (_runtime.Config.AutoMoveSabers && (!_runtime.Config.OnlyMoveOnInput || hasInput))
            {
                NoteController? nextNote = _noteTracker.GetNextNote(isLeft ? ColorType.ColorA : ColorType.ColorB, songTime);
                if (nextNote != null && nextNote.noteTransform != null)
                {
                    // Convert world note position into local track space (handles 90/360° rotation cleanly).
                    Vector3 noteLocal = nextNote.inverseWorldRotation * nextNote.noteTransform.position;
                    anchor.x = Mathf.Clamp(noteLocal.x, -1.05f, 1.05f);
                    anchor.y = Mathf.Clamp(noteLocal.y + _runtime.Config.NoteAimOffset, 0.72f, 2.05f);
                }
            }

            // Deflecting the stick sweeps the saber through the note along the chosen cut direction.
            Vector3 targetPos = new Vector3(
                Mathf.Clamp(anchor.x + stick.x * StickReachX, -1.25f, 1.25f),
                Mathf.Clamp(anchor.y + stick.y * StickReachY, 0.55f, 2.25f),
                baseZ);

            // Gently nudge away from immediate bombs when idle.
            if (!hasInput)
            {
                Vector2 avoid = _noteTracker.ComputeBombAvoidance(targetPos, songTime);
                targetPos.x = Mathf.Clamp(targetPos.x + avoid.x, -1.25f, 1.25f);
                targetPos.y = Mathf.Clamp(targetPos.y + avoid.y, 0.55f, 2.25f);
            }

            // Build a crisp swing rotation aligned with stick input so Beat Saber registers full directional cuts.
            float swingDeg = 55f + _runtime.Config.AddedSaberSwing;
            float pitch = -stick.y * swingDeg;
            float yaw = stick.x * swingDeg;
            float roll = -stick.x * 20f;
            Quaternion targetRot = hasInput
                ? Quaternion.Euler(pitch, yaw, roll)
                : Quaternion.Euler(12f, isLeft ? 8f : -8f, 0f);

            currentPos = Vector3.Lerp(currentPos, targetPos, lerpFactor);
            currentRot = Quaternion.Slerp(currentRot, targetRot, lerpFactor);
        }

        private void ApplyDesktopCamera(Vector3 headPos, Quaternion headRot) =>
            _cameraBridge.ApplyCamera(_mainCamera, headPos, headRot, _runtime.Config, _settingsManager, isGameplay: true);
    }
}
