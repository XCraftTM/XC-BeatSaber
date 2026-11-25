#nullable enable
namespace XC.Server.Time
{
    /// <summary>
    /// The server clock all clients synchronize to. Abstracted so tests can control time.
    /// </summary>
    public interface IServerClock
    {
        /// <summary>Current server time in milliseconds (Unix epoch based, monotonic).</summary>
        long NowMs { get; }
    }
}
