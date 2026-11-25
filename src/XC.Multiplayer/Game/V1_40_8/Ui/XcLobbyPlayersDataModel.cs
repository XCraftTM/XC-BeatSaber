#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;

namespace XC.Multiplayer.Game.V1_40_8.Ui
{
    /// <summary>
    /// Read-only ILobbyPlayersDataModel over our room, for the vanilla player list.
    /// The table only reads it; the "set local player" methods are not used by XC.
    /// </summary>
    /// <remarks>Verified: 1.40.8 (DataModels/ILobbyPlayersDataModel).</remarks>
    internal sealed class XcLobbyPlayersDataModel : ILobbyPlayersDataModel
    {
        private readonly Dictionary<string, ILobbyPlayerData> _players = new Dictionary<string, ILobbyPlayerData>();

        public event Action<string>? didChangeEvent;

        public string localUserId { get; private set; } = string.Empty;

        public string partyOwnerId { get; private set; } = string.Empty;

        public int Count => _players.Count;

        public IEnumerable<string> Keys => _players.Keys;

        public IEnumerable<ILobbyPlayerData> Values => _players.Values;

        // The vanilla model returns null for unknown ids instead of throwing.
        public ILobbyPlayerData this[string key] => _players.TryGetValue(key, out ILobbyPlayerData? data) ? data : null!;

        /// <summary>Replaces the content (called on every room change).</summary>
        public void Set(string localId, string ownerId, IEnumerable<KeyValuePair<string, ILobbyPlayerData>> players)
        {
            localUserId = localId;
            partyOwnerId = ownerId;
            _players.Clear();
            foreach (KeyValuePair<string, ILobbyPlayerData> pair in players)
            {
                _players[pair.Key] = pair.Value;
            }

            didChangeEvent?.Invoke(localId);
        }

        public bool ContainsKey(string key) => _players.ContainsKey(key);

        public bool TryGetValue(string key, out ILobbyPlayerData value) => _players.TryGetValue(key, out value!);

        public IEnumerator<KeyValuePair<string, ILobbyPlayerData>> GetEnumerator() => _players.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public void SetLocalPlayerBeatmapLevel(in BeatmapKey beatmapKey)
        {
        }

        public void ClearLocalPlayerBeatmapLevel()
        {
        }

        public void SetLocalPlayerGameplayModifiers(GameplayModifiers modifiers)
        {
        }

        public void ClearLocalPlayerGameplayModifiers()
        {
        }

        public void SetLocalPlayerIsActive(bool isActive)
        {
        }

        public void SetLocalPlayerIsReady(bool isReady)
        {
        }

        public void SetLocalPlayerIsInLobby(bool isInLobby)
        {
        }

        public void RequestKickPlayer(string kickedUserId)
        {
        }

        public void ClearData() => _players.Clear();

        public void ClearRecommendations()
        {
        }

        public void Activate()
        {
        }

        public void Deactivate()
        {
        }
    }
}
