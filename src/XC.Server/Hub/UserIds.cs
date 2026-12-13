#nullable enable
using System;

namespace XC.Server.Hub
{
    /// <summary>
    /// Tells a real platform user id from what clients send when they could not read one.
    /// </summary>
    /// <remarks>
    /// Clients are expected to send an empty id in that case. Quest clients up to 0.1.0 sent a fixed
    /// placeholder instead, shared by every such headset: treating it as one user made two of them
    /// displace each other (<see cref="XC.Protocol.Models.ErrorCode.Replaced"/>), take each other's
    /// host rights back and be banned together.
    /// </remarks>
    internal static class UserIds
    {
        private static readonly string[] SharedPlaceholders = { "quest-player", "quest-user" };

        /// <summary>True if <paramref name="userId"/> stands for exactly one user.</summary>
        public static bool IsUnique(string userId) =>
            userId.Length > 0 && Array.FindIndex(SharedPlaceholders, p => string.Equals(p, userId, StringComparison.OrdinalIgnoreCase)) < 0;
    }
}
