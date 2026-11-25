#nullable enable
namespace XC.Core.Networking
{
    /// <summary>
    /// Logging used by <see cref="XcConnection"/>. In the game it is backed by
    /// SiraLog, in XC.FakeClient by the console.
    /// </summary>
    public interface IXcNetworkLog
    {
        /// <summary>Lifecycle information.</summary>
        void Info(string message);

        /// <summary>Unexpected but handled.</summary>
        void Warn(string message);

        /// <summary>Details for debugging.</summary>
        void Debug(string message);
    }
}
