#nullable enable
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using XC.Core.Config;
using XC.Protocol.Models;

namespace XC.Multiplayer.Config
{
    /// <summary>Spectator camera position relative to the watched player's platform.</summary>
    [JsonConverter(typeof(StringEnumConverter))]
    internal enum SpectateViewMode
    {
        /// <summary>Spectator stands right-rear of the platform looking diagonally forward-left.</summary>
        FromRight = 0,

        /// <summary>Spectator stands left-rear of the platform looking diagonally forward-right.</summary>
        FromLeft = 1,

        /// <summary>Spectator stands behind the platform looking straight forward down the lane.</summary>
        Behind = 2,

        /// <summary>First-person POV inside the watched player's position (head/body hidden, sabers kept).</summary>
        Pov = 3,
    }

    /// <summary>Settings of XC Multiplayer, stored in UserData/XC/XC.Multiplayer.json.</summary>
    internal sealed class MultiplayerConfig
    {
        /// <summary>File name (without .json) in the XC config folder.</summary>
        public const string FileName = "XC.Multiplayer";

        /// <summary>REST base URL of the XC server; the UDP host is taken from it.</summary>
        public string ServerUrl { get; set; } = CoreConfig.DefaultServerUrl;

        /// <summary>Live score update rate sent to the server.</summary>
        public int ScoreSendRateHz { get; set; } = 4;

        /// <summary>
        /// When joining mid-song (#6) the level starts this many seconds ahead of the
        /// current position, so loading never makes the player late.
        /// </summary>
        public float JumpInLoadBufferSec { get; set; } = 1.5f;

        /// <summary>
        /// Others in levels (spectating, avatars, lane notes) are shown this far behind real time,
        /// so their note events have arrived when their notes get there (buffer, #3 stage B).
        /// </summary>
        public float ReplayDelaySec { get; set; } = 0.35f;

        /// <summary>Uniformly shrink and lower the multiplayer menu screens.</summary>
        public bool CompactMenus { get; set; }

        /// <summary>Volume of the round's song in the lobby (#4), 0..1; 0 turns it off.</summary>
        public float LobbyMusicVolume { get; set; } = 0.8f;

        /// <summary>How often the own head/hand pose is sent (avatars, Phase 5).</summary>
        public int PoseSendRateHz { get; set; } = 30;

        /// <summary>Show other players as avatars (head, sabers, name).</summary>
        public bool ShowAvatars { get; set; } = true;

        /// <summary>Personal arena layout during a multiplayer round (Front [default], Lanes, or Gallery).</summary>
        public PlayerLayout ArenaLayout { get; set; } = PlayerLayout.Front;

        /// <summary>Lanes of the others pulse in note colours on hits (off: only the red miss flash stays off too).</summary>
        public bool ShowOtherPlayersNotes { get; set; } = true;

        /// <summary>The main menu's "Online" button opens XC Multiplayer (instead of vanilla multiplayer).</summary>
        public bool ReplaceOnlineButton { get; set; } = true;

        /// <summary>Spectator camera position while watching a round (Right, Left, Back, POV).</summary>
        public SpectateViewMode SpectateView { get; set; } = SpectateViewMode.FromRight;

        /// <summary>Hide all multiplayer avatars while spectating a round.</summary>
        public bool HideSpectateAvatars { get; set; } = false;

        /// <summary>Predefined anchor position for the built-in floating live scoreboard during a round.</summary>
        public LiveRankingPosition LiveRankingPosition { get; set; } = LiveRankingPosition.FarLeft;

        /// <summary>Relative horizontal offset (left/right, in metres, -2.5..+2.5) from the selected scoreboard preset.</summary>
        public float LiveRankingOffsetX { get; set; }

        /// <summary>Relative vertical offset (down/up, in metres, -2.0..+2.0) from the selected scoreboard preset.</summary>
        public float LiveRankingOffsetY { get; set; }

        /// <summary>Relative depth offset (closer/further, in metres, -2.0..+3.0) — also slides Floor presets forward/back.</summary>
        public float LiveRankingOffsetZ { get; set; }

        /// <summary>Relative pitch tilt adjustment in degrees (-45..+45) added to the preset's base tilt.</summary>
        public float LiveRankingTiltDeg { get; set; }

        /// <summary>Uniform scale multiplier for the live scoreboard (0.50..1.60; 1.0 = default).</summary>
        public float LiveRankingScale { get; set; } = 1.0f;

        /// <summary>Last Quick Play difficulty filter (bit mask Easy = 1 … Expert+ = 16, 0 = all).</summary>
        public byte QuickPlayDifficulties { get; set; }

        /// <summary>
        /// The host's last room settings (left MULTIPLAYER tab); applied automatically whenever the
        /// player creates a custom room or becomes host of one. Null until the host changed a setting.
        /// <c>IsPublic</c> and <c>MaxPlayers</c> are never overwritten automatically.
        /// </summary>
        public RoomSettings? RoomDefaults { get; set; }

        /// <summary>
        /// The host's last blocked mod list (#5); applied automatically alongside <see cref="RoomDefaults"/>
        /// when creating a custom room or becoming host. Null until the host edited blocked mods.
        /// </summary>
        public List<string>? RoomForbiddenMods { get; set; }
    }
}
