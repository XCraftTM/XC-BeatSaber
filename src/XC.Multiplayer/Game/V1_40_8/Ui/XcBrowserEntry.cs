#nullable enable
using XC.Multiplayer.Session;

namespace XC.Multiplayer.Game.V1_40_8.Ui
{
    /// <summary>
    /// One public XC room as the vanilla server browser expects it (INetworkPlayer).
    /// Only the fields the list cell reads are filled; joining runs through XC.
    /// </summary>
    /// <remarks>Verified: 1.40.8 (BGNetCore/INetworkPlayer, Main/GameServerListTableCell.SetData).</remarks>
    internal sealed class XcBrowserEntry : INetworkPlayer
    {
        public XcBrowserEntry(PublicRoom room) => Update(room);

        /// <summary>The XC room behind this entry.</summary>
        public PublicRoom Room { get; private set; } = null!;

        /// <summary>
        /// Takes newer data for the same room. The vanilla list keeps its selection by
        /// reference, so entries are updated instead of replaced.
        /// </summary>
        public void Update(PublicRoom room)
        {
            Room = room;
            userName = room.Phase == "Lobby" ? room.Name : $"{room.Name} · playing";
            configuration = new GameplayServerConfiguration(room.MaxPlayers, DiscoveryPolicy.Public, InvitePolicy.NobodyCanInvite,
                room.IsQuickPlay ? GameplayServerMode.Countdown : GameplayServerMode.Managed,
                room.IsQuickPlay ? SongSelectionMode.Vote : SongSelectionMode.OwnerPicks, GameplayServerControlSettings.All);
            selectionMask = new BeatmapLevelSelectionMask((BeatmapDifficultyMask)(byte)room.Difficulties, GameplayModifierMask.All, SongPackMask.all);
        }

        /// <summary>Text that changes when anything visible changes.</summary>
        public string Signature => $"{Room.Code}|{userName}|{Room.PlayerCount}/{Room.MaxPlayers}|{(int)Room.Difficulties}";

        public string userId => Room.Code;

        public string userName { get; private set; } = string.Empty;

        public bool isMe => false;

        public int currentPartySize => Room.PlayerCount;

        public bool isMyPartyOwner => false;

#if BS_1_44_1
        public IBeatSaberConnectedPlayer connectedPlayer => null!;
#else
        public IConnectedPlayer connectedPlayer => null!;
#endif

        public GameplayServerConfiguration configuration { get; private set; }

        public BeatmapLevelSelectionMask selectionMask { get; private set; }

        public bool canJoin => Room.PlayerCount < Room.MaxPlayers;

        public bool requiresPassword => false;

        public bool isWaitingOnJoin => false;

        public bool canInvite => false;

        public bool isWaitingOnInvite => false;

        public bool canKick => false;

        public bool canLeave => false;

        public bool canBlock => false;

        public bool canUnblock => false;

        public void Join()
        {
        }

        public void Join(string password)
        {
        }

        public void Invite()
        {
        }

        public void Kick()
        {
        }

        public void Leave()
        {
        }

        public void Block()
        {
        }

        public void Unblock()
        {
        }

        public void SendJoinResponse(bool accept)
        {
        }

        public void SendInviteResponse(bool accept)
        {
        }
    }
}
