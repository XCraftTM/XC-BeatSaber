#nullable enable
using System;
using SiraUtil.Logging;
using XC.Multiplayer.Game.Abstractions;

namespace XC.Multiplayer.Game.V1_40_8
{
    /// <summary>
    /// Holds GameSongController.StartSong until <see cref="Release"/> (see
    /// <see cref="Patches.SongStartPatch"/>). While held the level is fully loaded but
    /// the audio time does not advance, so no notes move.
    /// </summary>
    /// <remarks>Verified: 1.40.8 (docs/game-hooks.md H5).</remarks>
    internal sealed class SongStartGate : ISongStartGate
    {
        private readonly SiraLog _log;
        private bool _armed;
        private bool _releasing;
        private GameSongController? _controller;
        private float _heldOffsetSec;

        public SongStartGate(SiraLog log) => _log = log;

        public event Action? Held;

        public bool IsHolding => _controller != null && !_releasing;

        public void Arm() => _armed = true;

        public void Release(float lateBySec)
        {
            if (_controller == null || _releasing)
            {
                return;
            }

            _releasing = true;
            _armed = false;
            _log.Info($"Releasing song start ({lateBySec * 1000f:F0} ms late).");
            _controller.StartSong(_heldOffsetSec + Math.Max(0f, lateBySec));
        }

        /// <summary>Called by the patch; returns true if the start was held.</summary>
        internal bool TryHold(GameSongController controller, float songTimeOffset)
        {
            if (!_armed || _releasing)
            {
                return false;
            }

            _controller = controller;
            _heldOffsetSec = songTimeOffset;
            _log.Info("Level ready, holding the song for the synchronized start.");
            Held?.Invoke();
            return true;
        }
    }
}
