#nullable enable
using SiraUtil.Logging;
using XC.Core.Networking;

namespace XC.Voice.Session
{
    /// <summary>Routes <see cref="XcConnection"/> logs to SiraLog.</summary>
    internal sealed class VoiceNetworkLog : IXcNetworkLog
    {
        private readonly SiraLog _log;

        public VoiceNetworkLog(SiraLog log) => _log = log;

        public void Info(string message) => _log.Info(message);

        public void Warn(string message) => _log.Warn(message);

        public void Debug(string message) => _log.Debug(message);
    }
}
