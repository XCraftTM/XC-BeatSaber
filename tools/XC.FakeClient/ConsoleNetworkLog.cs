#nullable enable
using System;
using XC.Core.Networking;

namespace XC.FakeClient
{
    /// <summary>Writes network logs to the console with a per-bot prefix.</summary>
    internal sealed class ConsoleNetworkLog : IXcNetworkLog
    {
        private static readonly object ConsoleGate = new object();
        private readonly string _prefix;
        private readonly bool _verbose;

        public ConsoleNetworkLog(string prefix, bool verbose)
        {
            _prefix = prefix;
            _verbose = verbose;
        }

        public void Info(string message) => Write("INFO", message);

        public void Warn(string message) => Write("WARN", message);

        public void Debug(string message)
        {
            if (_verbose)
            {
                Write("DEBUG", message);
            }
        }

        private void Write(string level, string message)
        {
            lock (ConsoleGate)
            {
                Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} [{level}] [{_prefix}] {message}");
            }
        }
    }
}
