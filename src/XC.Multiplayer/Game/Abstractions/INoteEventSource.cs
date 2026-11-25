#nullable enable
using System;
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>The local player's note cuts and misses in the running level.</summary>
    internal interface INoteEventSource
    {
        /// <summary>Raised for every cut or missed note (main thread).</summary>
        event Action<NoteEvent>? NoteHappened;
    }
}
