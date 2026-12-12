#nullable enable
namespace XC.Multiplayer.Game.V1_40_8.Ui
{
    /// <summary>
    /// Our room player in the shape of the game's IConnectedPlayer, so the vanilla
    /// player list (GameServerPlayersTableView) can show it.
    /// </summary>
    /// <remarks>Verified: 1.40.8 (IConnectedPlayer in BGNetCore.dll).</remarks>
#if BS_1_44_1
    internal sealed class XcConnectedPlayer : IBeatSaberConnectedPlayer
#else
    internal sealed class XcConnectedPlayer : IConnectedPlayer
#endif
    {
        public XcConnectedPlayer(int playerId, string name, bool isMe, bool isHost, int sortIndex)
        {
            userId = playerId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            userName = name;
            this.isMe = isMe;
            isConnectionOwner = isHost;
            this.sortIndex = sortIndex;
        }

        public bool isMe { get; }

        public string userId { get; }

        public string userName { get; }

        public bool hasValidLatency => false;

        public long currentLatency => 0;

        public bool isConnected => true;

        public DisconnectedReason disconnectedReason => DisconnectedReason.Unknown;

        public bool isConnectionOwner { get; }

        public long offsetSyncTime => 0;

        public int sortIndex { get; }

        public bool isKicked => false;

#if BS_1_44_1
        public string compatibilityVersion => string.Empty;
#endif

        public MultiplayerAvatarsData multiplayerAvatarsData => default;

        public bool HasState(string state) => false;
    }
}
