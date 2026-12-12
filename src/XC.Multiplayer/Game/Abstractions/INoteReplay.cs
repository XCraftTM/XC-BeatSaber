#nullable enable
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>Spectating: shows another player's note events on the locally played map.</summary>
    internal interface INoteReplay
    {
        /// <summary>Queues a watched player's note event to dissolve when local song time reaches the note.</summary>
        void Enqueue(NoteEvent noteEvent);

        /// <summary>Applies queued note events whose time has arrived and drops stale events.</summary>
        void Tick(float currentSongTimeSec);

        /// <summary>Clears all pending note events (e.g. when switching the watched player).</summary>
        void Clear();
    }
}
