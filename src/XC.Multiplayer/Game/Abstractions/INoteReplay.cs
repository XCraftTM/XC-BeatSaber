#nullable enable
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>Spectating: shows another player's note events on the locally played map.</summary>
    internal interface INoteReplay
    {
        /// <summary>Removes the matching local note with a cut/dissolve effect (misses: the note flies on).</summary>
        void Apply(NoteEvent noteEvent);
    }
}
