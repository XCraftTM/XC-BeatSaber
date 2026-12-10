#nullable enable

namespace XC.Voice.Config
{
    /// <summary>Determines when and which voice channel XC.Voice connects to.</summary>
    internal enum VoiceMode
    {
        /// <summary>Always auto-connects to the configured lobby code on game startup (works in menu, solo, and multiplayer).</summary>
        LobbyCode = 0,

        /// <summary>Classic multiplayer-only voice chat: connects only while inside an XC multiplayer room.</summary>
        MultiplayerOnly = 1,

        /// <summary>Uses the configured lobby code outside multiplayer, switches to the room's private channel inside a room, and switches back on leave.</summary>
        AutoSwitch = 2,
    }
}
