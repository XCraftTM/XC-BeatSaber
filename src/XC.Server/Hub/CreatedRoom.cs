#nullable enable
namespace XC.Server.Hub
{
    /// <summary>Result of creating a room: its code and the secret host key.</summary>
    public sealed class CreatedRoom
    {
        /// <summary>Creates the result.</summary>
        public CreatedRoom(string code, string hostKey)
        {
            Code = code;
            HostKey = hostKey;
        }

        /// <summary>Room code to share with friends.</summary>
        public string Code { get; }

        /// <summary>Secret for the creator; presenting it on join grants host rights.</summary>
        public string HostKey { get; }
    }
}
