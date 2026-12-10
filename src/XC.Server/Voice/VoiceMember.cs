#nullable enable
using XC.Protocol.Models;
using XC.Server.Hub;

namespace XC.Server.Voice
{
    /// <summary>One peer currently joined to a <see cref="VoiceChannel"/>.</summary>
    internal sealed class VoiceMember
    {
        public VoiceMember(PlayerSession session, string displayName, bool isMuted)
        {
            Session = session;
            DisplayName = displayName;
            IsMuted = isMuted;
        }

        public PlayerSession Session { get; }

        public int PeerId => Session.SessionId;

        public string DisplayName { get; }

        public bool IsMuted { get; set; }

        public VoicePeer ToVoicePeer() => new VoicePeer
        {
            PeerId = PeerId,
            DisplayName = DisplayName,
            IsMuted = IsMuted,
        };
    }
}
