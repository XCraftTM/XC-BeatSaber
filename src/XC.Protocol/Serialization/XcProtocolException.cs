#nullable enable
using System;

namespace XC.Protocol.Serialization
{
    /// <summary>
    /// Thrown when bytes cannot be decoded into a valid packet (truncated data,
    /// unknown id, value out of range). Receivers drop the packet and may
    /// disconnect the sender.
    /// </summary>
    public sealed class XcProtocolException : Exception
    {
        /// <summary>Creates the exception with a human readable reason.</summary>
        public XcProtocolException(string message) : base(message)
        {
        }
    }
}
