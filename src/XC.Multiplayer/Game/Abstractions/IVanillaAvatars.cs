#nullable enable
using System;
using System.Threading.Tasks;
using UnityEngine;
using XC.Protocol.Models;

namespace XC.Multiplayer.Game.Abstractions
{
    /// <summary>The game's own avatars (vanilla multiplayer look), created from an <see cref="AvatarLook"/>.</summary>
    internal interface IVanillaAvatars
    {
        /// <summary>True once the game's avatar system is known (after the menu was shown once).</summary>
        bool IsAvailable { get; }

        /// <summary>Reads the local player's own avatar look (as customized in the game).</summary>
        Task<AvatarLook?> GetLocalLookAsync();

        /// <summary>Raised when the local player edited their avatar.</summary>
        event Action? LocalLookChanged;

        /// <summary>
        /// A random game avatar look, the same on every client for the same <paramref name="seed"/>
        /// (players without avatar data, e.g. test bots or other clients); null if unavailable.
        /// </summary>
        Task<AvatarLook?> CreateRandomLookAsync(int seed);

        /// <summary>True if this client has an avatar system for at least one entry of <paramref name="look"/>.</summary>
        bool CanShow(AvatarLook look);

        /// <summary>Creates an avatar under <paramref name="parent"/>; null if the look cannot be shown.</summary>
        Task<IAvatarView?> CreateAsync(AvatarLook look, Transform parent);
    }

    /// <summary>One instantiated game avatar.</summary>
    internal interface IAvatarView
    {
        /// <summary>Sets head and hands, local to the parent given at creation.</summary>
        void SetPose(Vector3 headPosition, Quaternion headRotation, Vector3 leftPosition, Quaternion leftRotation, Vector3 rightPosition, Quaternion rightRotation);

        /// <summary>
        /// Replaces the shown look in place. Ignored when <paramref name="look"/> has no entry for
        /// the avatar system this avatar was created with.
        /// </summary>
        void SetLook(AvatarLook look);

        /// <summary>Shows or hides the game avatar visual (used to hide head/body in POV spectating).</summary>
        void SetVisible(bool visible);

        void Destroy();
    }
}
