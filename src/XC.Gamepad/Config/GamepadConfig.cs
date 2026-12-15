#nullable enable

namespace XC.Gamepad.Config
{
    /// <summary>Gameplay control mode when playing on a Windows touchscreen.</summary>
    internal enum TouchGameplayMode
    {
        /// <summary>2-finger direct saber positioning on the playfield + swipe-driven swing rotation.</summary>
        Direct = 0,

        /// <summary>Auto-aim sabers to notes while left/right finger swipes drive directional slashes.</summary>
        Swipe = 1,
    }

    /// <summary>
    /// Persisted user configuration for XC.Gamepad (stored in <c>UserData/XC/XC.Gamepad.json</c>).
    /// </summary>
    internal sealed class GamepadConfig
    {
        public const int DefaultControllerIndex = 1;
        public const float DefaultDeadzone = 0.15f;
        public const float DefaultLookSpeed = 1.0f;
        public const float DefaultRumbleStrength = 0.75f;
        public const float DefaultSaberMovementSpeed = 1.0f;
        public const float DefaultSaberRotationSpeed = 14f;
        public const float DefaultAddedSaberMovement = 0.34f;
        public const float DefaultAddedSaberSwing = 15f;
        public const float DefaultNoteAimOffset = 0.05f;
        public const float DefaultSaberZOffset = 0.15f;
        public const float DefaultCameraHeight = 1.65f;
        public const float DefaultCameraZOffset = -0.55f;
        public const float DefaultCameraFov = 90f;
        public const float DefaultTouchSensitivity = 1.0f;

        /// <summary>Schema revision used for one-time tuning migrations without overwriting user edits.</summary>
        public int TuningVersion { get; set; } = 5;

        /// <summary>1-based XInput controller slot (1..4).</summary>
        public int ControllerIndex { get; set; } = DefaultControllerIndex;

        /// <summary>Enable mouse and keyboard control even when no XInput controller is connected.</summary>
        public bool UseMouseMode { get; set; }

        /// <summary>Enable native Windows multi-touch control (2 fingers = 2 sabers, direct menu tap/drag).</summary>
        public bool EnableTouchControls { get; set; } = true;

        /// <summary>Touchscreen gameplay mode: Direct (2 fingers position &amp; slash sabers) or Swipe (auto-aim + swipe slash).</summary>
        public TouchGameplayMode TouchMode { get; set; } = TouchGameplayMode.Direct;

        /// <summary>In Direct touch mode, gently magnetize sabers toward nearby notes while touching.</summary>
        public bool TouchAutoAim { get; set; }

        /// <summary>Touch swipe rotation &amp; menu drag sensitivity multiplier (0.4..2.5).</summary>
        public float TouchSensitivity { get; set; } = DefaultTouchSensitivity;

        /// <summary>Automatically disable head-in-wall collision while playing on a touchscreen (no triggers needed).</summary>
        public bool TouchDisableWalls { get; set; } = true;

        /// <summary>Radial analog stick deadzone (0.05..0.50).</summary>
        public float Deadzone { get; set; } = DefaultDeadzone;

        /// <summary>Menu look speed multiplier for gamepad sticks.</summary>
        public float JoystickLookSpeed { get; set; } = DefaultLookSpeed;

        /// <summary>Menu look speed multiplier for mouse mode.</summary>
        public float MouseLookSpeed { get; set; } = DefaultLookSpeed;

        /// <summary>Route Beat Saber haptic pulses to XInput controller vibration motors.</summary>
        public bool EnableRumble { get; set; } = true;

        /// <summary>Overall controller vibration scale (0.0..1.0).</summary>
        public float RumbleStrength { get; set; } = DefaultRumbleStrength;

        /// <summary>Automatically guide each saber toward upcoming notes of its color while stick direction cuts.</summary>
        public bool AutoMoveSabers { get; set; } = true;

        /// <summary>When <see cref="AutoMoveSabers"/> is enabled, only track the note while the stick is deflected.</summary>
        public bool OnlyMoveOnInput { get; set; }

        /// <summary>Use LT/RT to lean left/right and both triggers to crouch; disabling turns off head-wall collision.</summary>
        public bool MovePlayerWithTriggers { get; set; } = true;

        /// <summary>Actively dodge bombs, wrong-color notes, and clear idle saber overlap.</summary>
        public bool AvoidHazards { get; set; } = true;

        /// <summary>Keep the saber at its last swing angle on the circular rim instead of springing back to center.</summary>
        public bool HoldSwingDirection { get; set; } = true;

        /// <summary>Saber auto-glide &amp; pivot interpolation speed multiplier (0.2..2.5; 1.0x = Controllable 7.5 base).</summary>
        public float SaberMovementSpeed { get; set; } = DefaultSaberMovementSpeed;

        /// <summary>Saber wrist/blade rotation smoothing rate (5..45; lower = silkier, higher = snappier).</summary>
        public float SaberRotationSpeed { get; set; } = DefaultSaberRotationSpeed;

        /// <summary>Stick-driven 3D pivot swing reach in meters (0.10..0.65; Controllable default 0.35).</summary>
        public float AddedSaberMovement { get; set; } = DefaultAddedSaberMovement;

        /// <summary>Extra swing rotation in degrees added along the stick cut direction (0..45).</summary>
        public float AddedSaberSwing { get; set; } = DefaultAddedSaberSwing;

        /// <summary>Pre-cut approach offset opposite the note's cut arrow in meters (0.00..0.40; Controllable default 0.20).</summary>
        public float NoteAimOffset { get; set; } = DefaultNoteAimOffset;

        /// <summary>Forward/backward offset of saber handles in meters (-0.40..0.40).</summary>
        public float SaberZOffset { get; set; } = DefaultSaberZOffset;

        /// <summary>Virtual camera height in meters (1.20..2.10).</summary>
        public float CameraHeight { get; set; } = DefaultCameraHeight;

        /// <summary>Virtual camera Z offset in meters (-1.20..0.40).</summary>
        public float CameraZOffset { get; set; } = DefaultCameraZOffset;

        /// <summary>Desktop camera vertical field of view in degrees (65..120; 90° vertical ≈ 121° horizontal on 16:9).</summary>
        public float CameraFov { get; set; } = DefaultCameraFov;

        /// <summary>Use Beat Saber's native Smooth Camera with high FOV during gameplay (automatically yields to Camera2 when installed).</summary>
        public bool UseSmoothCamera { get; set; } = true;

        /// <summary>Apply gentle camera sway following saber movement during gameplay.</summary>
        public bool SubtleCameraMotion { get; set; } = true;

        /// <summary>Expose dedicated <c>-XC_Gamepad</c> custom characteristics on custom maps.</summary>
        public bool UseCustomCharacteristic { get; set; } = true;

        /// <summary>Use fair timing-based accuracy scoring and full swing score while in gamepad mode.</summary>
        public bool UseTimingScoring { get; set; } = true;

        /// <summary>
        /// Allows BeatLeader submission ONLY on dedicated <c>-XC_Gamepad</c> custom characteristics.
        /// Standard VR characteristics ALWAYS disable score submission while gamepad mode is active.
        /// </summary>
        public bool AllowCustomLeaderboardUpload { get; set; } = true;

        /// <summary>Clamps every numeric field to a safe range.</summary>
        public void Clamp()
        {
            ControllerIndex = ClampInt(ControllerIndex, 1, 4);
            Deadzone = ClampFloat(Deadzone, 0.05f, 0.50f);
            JoystickLookSpeed = ClampFloat(JoystickLookSpeed, 0.2f, 3.0f);
            MouseLookSpeed = ClampFloat(MouseLookSpeed, 0.2f, 3.0f);
            RumbleStrength = ClampFloat(RumbleStrength, 0f, 1f);
            SaberMovementSpeed = ClampFloat(SaberMovementSpeed, 0.2f, 2.5f);
            SaberRotationSpeed = ClampFloat(SaberRotationSpeed, 5f, 45f);
            AddedSaberMovement = ClampFloat(AddedSaberMovement, 0.12f, 0.55f);
            AddedSaberSwing = ClampFloat(AddedSaberSwing, 0f, 45f);
            NoteAimOffset = ClampFloat(NoteAimOffset, 0.0f, 0.60f);
            SaberZOffset = ClampFloat(SaberZOffset, -0.40f, 0.40f);
            CameraHeight = ClampFloat(CameraHeight, 1.20f, 2.10f);
            CameraZOffset = ClampFloat(CameraZOffset, -1.50f, 0.40f);
            CameraFov = ClampFloat(CameraFov, 60f, 120f);
            TouchSensitivity = ClampFloat(TouchSensitivity, 0.4f, 2.5f);
            if (TouchMode != TouchGameplayMode.Direct && TouchMode != TouchGameplayMode.Swipe)
            {
                TouchMode = TouchGameplayMode.Direct;
            }
        }

        private static int ClampInt(int value, int min, int max) => value < min ? min : (value > max ? max : value);

        private static float ClampFloat(float value, float min, float max) => value < min ? min : (value > max ? max : value);
    }
}
