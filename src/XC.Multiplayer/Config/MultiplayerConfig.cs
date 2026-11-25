#nullable enable
using System.Collections.Generic;
using XC.Protocol.Models;

namespace XC.Multiplayer.Config
{
    /// <summary>Settings of XC Multiplayer, stored in UserData/XC/XC.Multiplayer.json.</summary>
    internal sealed class MultiplayerConfig
    {
        /// <summary>File name (without .json) in the XC config folder.</summary>
        public const string FileName = "XC.Multiplayer";

        /// <summary>REST base URL of the XC server; the UDP host is taken from it.</summary>
        public string ServerUrl { get; set; } = "http://127.0.0.1:5180";

        /// <summary>Live score update rate sent to the server.</summary>
        public int ScoreSendRateHz { get; set; } = 4;

        /// <summary>
        /// When joining mid-song (#6) the level starts this many seconds ahead of the
        /// current position, so loading never makes the player late.
        /// </summary>
        public float JumpInLoadBufferSec { get; set; } = 6f;

        /// <summary>
        /// Others in levels (spectating, avatars, lane notes) are shown this far behind real time,
        /// so their note events have arrived when their notes get there (buffer, #3 stage B).
        /// </summary>
        public float ReplayDelaySec { get; set; } = 0.75f;

        /// <summary>Volume of the round's song in the lobby (#4), 0..1; 0 turns it off.</summary>
        public float LobbyMusicVolume { get; set; } = 0.8f;

        /// <summary>How often the own head/hand pose is sent (avatars, Phase 5).</summary>
        public int PoseSendRateHz { get; set; } = 30;

        /// <summary>Show other players as simple avatars (head, sabers, name).</summary>
        public bool ShowAvatars { get; set; } = true;

        /// <summary>Lanes of the others pulse in note colours on hits (off: only the red miss flash stays off too).</summary>
        public bool ShowOtherPlayersNotes { get; set; } = true;

        /// <summary>The main menu's "Online" button opens XC Multiplayer (instead of vanilla multiplayer).</summary>
        public bool ReplaceOnlineButton { get; set; } = true;

        /// <summary>Last Quick Play difficulty filter (bit mask Easy = 1 … Expert+ = 16, 0 = all).</summary>
        public byte QuickPlayDifficulties { get; set; }

        /// <summary>
        /// The host's last room settings (tab "Multiplayer"); a newly created room starts with
        /// them. Null until the host changed something. <c>IsPublic</c> is not kept: every new
        /// room starts private, so a code is never listed by surprise.
        /// </summary>
        public RoomSettings? RoomDefaults { get; set; }

        /// <summary>The host's last blocked mods (#5), applied to newly created rooms like <see cref="RoomDefaults"/>.</summary>
        public List<string>? RoomForbiddenMods { get; set; }
    }
}
