#nullable enable
using XC.Protocol.Serialization;

namespace XC.Protocol.Models
{
    /// <summary>One participant inside a voice channel.</summary>
    public sealed class VoicePeer
    {
        /// <summary>Encoded size upper bound in bytes.</summary>
        public const int MaxSizeBytes = 4 + 2 + ProtocolInfo.MaxPlayerNameLength * 3 + 1;

        /// <summary>Server-assigned session/peer id.</summary>
        public int PeerId { get; set; }

        /// <summary>Sanitized display name.</summary>
        public string DisplayName { get; set; } = string.Empty;

        /// <summary>True while the peer has muted their microphone.</summary>
        public bool IsMuted { get; set; }

        /// <summary>Writes this model.</summary>
        public void Write(XcWriter writer)
        {
            writer.WriteInt(PeerId);
            writer.WriteString(DisplayName, ProtocolInfo.MaxPlayerNameLength);
            writer.WriteBool(IsMuted);
        }

        /// <summary>Reads a model written by <see cref="Write"/>.</summary>
        public static VoicePeer Read(XcReader reader) => new VoicePeer
        {
            PeerId = reader.ReadInt(),
            DisplayName = reader.ReadString(ProtocolInfo.MaxPlayerNameLength),
            IsMuted = reader.ReadBool(),
        };
    }
}
