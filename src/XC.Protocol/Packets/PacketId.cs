#nullable enable
namespace XC.Protocol.Packets
{
    /// <summary>
    /// Wire ids of all packets. Serialized as ushort.
    /// </summary>
    /// <remarks>
    /// NEVER reuse or renumber a value, even after a packet was removed.
    /// Ranges: 1-19 connection, 20-59 lobby, 60-89 gameplay, 90-99 voice.
    /// Each packet is documented in docs/protocol.md.
    /// </remarks>
    public enum PacketId : ushort
    {
        /// <summary>Client → server: handshake.</summary>
        Hello = 1,

        /// <summary>Server → client: handshake accepted.</summary>
        Welcome = 2,

        /// <summary>Server → client: an error occurred.</summary>
        Error = 3,

        /// <summary>Client → server: clock sync request.</summary>
        Ping = 4,

        /// <summary>Server → client: clock sync answer.</summary>
        Pong = 5,

        /// <summary>Client → server: enabled mods (for room rules, #5).</summary>
        ClientMods = 6,

        /// <summary>Client → server: own avatar look.</summary>
        SetAvatarLook = 7,

        /// <summary>Client → server: join a room by code.</summary>
        JoinRoom = 20,

        /// <summary>Server → client: full room snapshot (after joining).</summary>
        RoomState = 21,

        /// <summary>Server → clients: a player joined.</summary>
        PlayerJoined = 22,

        /// <summary>Server → clients: a player left.</summary>
        PlayerLeft = 23,

        /// <summary>Client → server: leave the current room.</summary>
        LeaveRoom = 24,

        /// <summary>Client → server: own ready state / map availability.</summary>
        SetPlayerState = 25,

        /// <summary>Server → clients: a player's ready state / map availability changed.</summary>
        PlayerStateChanged = 26,

        /// <summary>Host → server request and server → clients confirmation: level selection.</summary>
        SelectLevel = 27,

        /// <summary>Host → server request and server → clients confirmation: room settings.</summary>
        RoomSettings = 28,

        /// <summary>Host → server: remove a player.</summary>
        KickPlayer = 29,

        /// <summary>Host → server: give host rights to another player.</summary>
        TransferHost = 30,

        /// <summary>Server → clients: the host changed.</summary>
        HostChanged = 31,

        /// <summary>Host → server request and server → clients confirmation: room rules (#5).</summary>
        RoomRules = 32,

        /// <summary>Client → server: suggest a level/modifiers to the host.</summary>
        Suggest = 33,

        /// <summary>Server → clients: a player's suggestion.</summary>
        PlayerSuggestion = 34,

        /// <summary>Server → clients: a player's avatar look.</summary>
        PlayerAvatarLook = 35,

        /// <summary>Host → server: give the room a new code.</summary>
        RerollCode = 36,

        /// <summary>Server → clients: the room code changed.</summary>
        RoomCodeChanged = 37,

        /// <summary>Server → clients: Quick Play start countdown started or stopped.</summary>
        RoomCountdown = 38,

        /// <summary>Server → clients: round-trip time of every player in the room.</summary>
        PlayerPings = 39,

        /// <summary>Server → clients: another player now chooses the level.</summary>
        PickerChanged = 40,

        /// <summary>Client → server: own difficulty/modifiers (per-player options).</summary>
        SetPlayerOptions = 41,

        /// <summary>Server → clients: a player's own difficulty/modifiers.</summary>
        PlayerOptions = 42,

        /// <summary>Client → server: map download progress.</summary>
        MapProgress = 43,

        /// <summary>Server → clients: a player's map download progress.</summary>
        PlayerMapProgress = 44,

        /// <summary>Client → server: get a map BeatSaver does not have from another player.</summary>
        RequestMapShare = 45,

        /// <summary>Server → client: the shared map is downloadable (or not available).</summary>
        MapShareStatus = 46,

        /// <summary>Server → client: please upload this map.</summary>
        UploadMapShare = 47,

        /// <summary>Host → server: cancel a pending start countdown or map wait.</summary>
        CancelStart = 48,

        /// <summary>Host → server: permanently ban a player from this room.</summary>
        BanPlayer = 49,

        /// <summary>Participant → server: note events (live replay).</summary>
        NoteEvents = 71,

        /// <summary>Server → clients: a participant's note events.</summary>
        PlayerNoteEvents = 72,

        /// <summary>Host → server: immediately end the running round for everyone.</summary>
        StopRound = 73,

        /// <summary>Host → server: start the round (optionally forced).</summary>
        StartRequest = 60,

        /// <summary>Server → clients: load the level now.</summary>
        LoadLevel = 61,

        /// <summary>Client → server: level loaded (or failed to load).</summary>
        LevelLoaded = 62,

        /// <summary>Server → clients: synchronized start time.</summary>
        LevelStart = 63,

        /// <summary>Client → server: live score.</summary>
        ScoreUpdate = 64,

        /// <summary>Server → clients: another player's live score.</summary>
        PlayerScore = 65,

        /// <summary>Client → server: own final result.</summary>
        LevelFinished = 66,

        /// <summary>Server → clients: round results; the room is back in the lobby.</summary>
        Results = 67,

        /// <summary>Client → server: join the running round mid-song (#6).</summary>
        JoinRound = 68,

        /// <summary>Client → server: own head/hand pose (avatars).</summary>
        PoseUpdate = 69,

        /// <summary>Server → clients: another player's pose.</summary>
        PlayerPose = 70,

        /// <summary>Client → server: join a voice channel by 32-byte key.</summary>
        JoinVoiceChannel = 90,

        /// <summary>Client → server: leave the current voice channel.</summary>
        LeaveVoiceChannel = 91,

        /// <summary>Server → client: full member snapshot of the joined voice channel.</summary>
        VoiceChannelState = 92,

        /// <summary>Server → clients: another peer joined the voice channel.</summary>
        VoicePeerJoined = 93,

        /// <summary>Server → clients: a peer left the voice channel.</summary>
        VoicePeerLeft = 94,

        /// <summary>Client ↔ server: microphone mute state changed.</summary>
        VoiceMuteState = 95,

        /// <summary>Client ↔ server: encoded Opus voice audio frame.</summary>
        VoiceAudio = 96
    }
}
