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

        /// <summary>Creates an avatar under <paramref name="parent"/>; null if the look cannot be shown.</summary>
        Task<IAvatarView?> CreateAsync(AvatarLook look, Transform parent);
    }

    /// <summary>One instantiated game avatar.</summary>
    internal interface IAvatarView
    {
        /// <summary>Sets head and hands, local to the parent given at creation.</summary>
        void SetPose(Vector3 headPosition, Quaternion headRotation, Vector3 leftPosition, Quaternion leftRotation, Vector3 rightPosition, Quaternion rightRotation);

        void Destroy();
    }
}
