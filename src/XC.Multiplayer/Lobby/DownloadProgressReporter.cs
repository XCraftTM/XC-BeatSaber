#nullable enable
using System;
using XC.Multiplayer.Session;

namespace XC.Multiplayer.Lobby
{
    /// <summary>
    /// Passes download progress (0..1, from any thread) to the session in steps of 5 % on the
    /// main thread, so the player list and the server are not flooded.
    /// </summary>
    internal sealed class DownloadProgressReporter : IProgress<float>
    {
        private const int StepPercent = 5;

        private readonly MultiplayerSession _session;
        private int _lastPercent = -StepPercent;

        public DownloadProgressReporter(MultiplayerSession session) => _session = session;

        public void Report(float value)
        {
            int percent = (int)(Math.Max(0f, Math.Min(1f, value)) * 100f);
            if (percent - _lastPercent < StepPercent && percent < 100)
            {
                return;
            }

            _lastPercent = percent;
            _session.RunOnMainThread(() => _session.ReportDownloadProgress(percent));
        }
    }
}
