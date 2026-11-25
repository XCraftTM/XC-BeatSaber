#nullable enable
using SiraUtil.Affinity;
using XC.Core.Api;

namespace XC.Multiplayer.Game.V1_40_8.Patches
{
    /// <summary>
    /// Lets <see cref="SongStartGate"/> hold the song start of a multiplayer round.
    /// </summary>
    /// <remarks>
    /// Target   : GameSongController.StartSong(float songTimeOffset)  (docs/game-hooks.md#h5-song-zeit)
    /// Kind     : Prefix
    /// Purpose  : Synchronized start (MVP round): every player starts the song at the server's start time.
    /// Verified : 1.40.8
    /// On update: StandardLevelGameplayManager must still call StartSong once after the audio is loaded.
    /// </remarks>
    internal sealed class SongStartPatch : IAffinity
    {
        private readonly SongStartGate _gate;
        private readonly IXcModuleState<MultiplayerModule> _state;

        public SongStartPatch(SongStartGate gate, IXcModuleState<MultiplayerModule> state)
        {
            _gate = gate;
            _state = state;
        }

        [AffinityPrefix]
        [AffinityPatch(typeof(GameSongController), nameof(GameSongController.StartSong))]
        private bool BeforeStartSong(GameSongController __instance, float songTimeOffset)
        {
            // Returning false skips the original StartSong; the gate calls it again later.
            return !_state.IsEnabled || !_gate.TryHold(__instance, songTimeOffset);
        }
    }
}
