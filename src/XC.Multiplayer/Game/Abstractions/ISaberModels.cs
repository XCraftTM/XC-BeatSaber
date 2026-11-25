#nullable enable
using UnityEngine;

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>The game's saber models (blade, glow, trail) for other players' hands.</summary>
    internal interface ISaberModels
    {
        /// <summary>
        /// Creates a saber model under <paramref name="hand"/> (the tracked hand of a remote
        /// player, local to their anchor); null where the scene has no sabers (menu).
        /// </summary>
        IRemoteSaber? Create(bool left, Transform hand);
    }

    /// <summary>One remote saber.</summary>
    internal interface IRemoteSaber
    {
        /// <summary>Feeds the trail; call once per frame after the hand moved.</summary>
        void Update();

        void SetVisible(bool visible);

        void Destroy();
    }
}
