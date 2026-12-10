#nullable enable

namespace XC.Voice.Session
{
    /// <summary>Live state of one peer in the current voice channel.</summary>
    internal sealed class VoicePeerState
    {
        public VoicePeerState(int peerId, string displayName, bool isMuted)
        {
            PeerId = peerId;
            DisplayName = displayName;
            IsMuted = isMuted;
        }

        public int PeerId { get; }

        public string DisplayName { get; }

        public bool IsMuted { get; set; }
    }
}
