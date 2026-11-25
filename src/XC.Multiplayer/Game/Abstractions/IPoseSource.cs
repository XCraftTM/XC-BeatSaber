#nullable enable
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>Head and hand transforms of the local player in the current scene (Phase 5).</summary>
    internal interface IPoseSource
    {
        /// <summary>False if the camera or controllers are not available right now.</summary>
        bool TryGetPose(out PlayerPose pose);
    }
}
